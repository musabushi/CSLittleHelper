using Microsoft.Management.Infrastructure;
using Microsoft.Management.Infrastructure.Options;
using System.Diagnostics;
using System.Globalization;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text.RegularExpressions;
using Serilog;

namespace CSLittleHelper;

internal sealed record ConfigMgrClientInfo(
    string ComputerName,
    string ServiceState,
    string ServiceStartMode,
    string ClientVersion,
    string AssignedSite,
    string AutomaticSiteAssignment,
    string StatusDetails);

internal sealed record InstalledSoftwareItem(
    string Name,
    string Version,
    string Publisher,
    string InstallDate,
    string Architecture);

internal sealed record ClientHealthEntry(string Field, string Value);

internal sealed record ClientLogExcerpt(string LogName, IReadOnlyList<string> Lines);

internal sealed record DeviceSnapshotEntry(string Field, string Value);

internal sealed record RemoteSessionProbe(
    string ComputerName,
    string UserName,
    bool IsAdministrator,
    string PowerShellVersion,
    string LocalTime);

internal sealed record CimAccessProbe(
    bool OperatingSystemOk,
    string OperatingSystem,
    string OperatingSystemError,
    bool ConfigMgrOk,
    string AssignedSite,
    string ConfigMgrError,
    bool WinRmServiceOk,
    string WinRmServiceState,
    string WinRmStartMode,
    string WinRmServiceError,
    bool CcmExecServiceOk,
    string CcmExecServiceState,
    string CcmExecStartMode,
    string CcmExecServiceError,
    bool LocalAccountTokenFilterOk = false,
    string LocalAccountTokenFilterValue = "",
    string LocalAccountTokenFilterError = "");

internal sealed record ClientComponent(string Name, string DisplayName, string Version, string Enabled);

internal sealed record ClientCollectionVariable(string Name, string Value, bool IsSecret);

internal sealed record ClientBaseline(string DisplayName, string Name, string Version, string Compliance, string LastEvaluation, string Target);

internal sealed record ClientStateMessage(string Time, int TopicType, int StateId, string TopicId, string Details, bool Sent);

internal sealed record ClientPolicyAssignment(
    string Kind,
    string AssignmentName,
    string AssignmentId,
    int TargetCount,
    string Targets,
    string StartTime,
    string Deadline)
{
    /// <summary>Display text for the assigned CIs: names when the client provides them, else the count.</summary>
    public string DisplayTargets => TargetCount <= 0
        ? "—"
        : Targets.Length > 0 ? Targets : $"{TargetCount} item(s)";

    public string KindLabel => Kind switch
    {
        "Software updates" => "SOFTWARE UPDATES",
        "Compliance baseline" => "COMPLIANCE BASELINE",
        "Application" => "APPLICATION",
        _ => Kind,
    };
}

internal sealed record ClientPolicyAgentSettings(
    string AuthorityName,
    string DownloadMethod,
    bool BatchDownload,
    string DownloadsPerBatch,
    bool UserPolicyPolling,
    bool UserPolicyOnInternet,
    string TimeUntilExpire,
    string TimeUntilUpdateActualConfig)
{
    public string Describe()
    {
        var parts = new List<string>();
        if (AuthorityName.Length > 0)
        {
            parts.Add($"authority {AuthorityName}");
        }

        if (DownloadMethod.Length > 0)
        {
            parts.Add($"download {DownloadMethod}");
        }

        parts.Add(BatchDownload ? $"batch download ({DownloadsPerBatch}/batch)" : "single download");
        parts.Add(UserPolicyPolling ? "user policy polling on" : "user policy polling off");
        parts.Add(UserPolicyOnInternet ? "user policy over internet on" : "user policy over internet off");
        if (TimeUntilExpire.Length > 0)
        {
            parts.Add($"policy expires after {TimeUntilExpire} s");
        }

        if (TimeUntilUpdateActualConfig.Length > 0)
        {
            parts.Add($"actual config delay {TimeUntilUpdateActualConfig} s");
        }

        return string.Join(" · ", parts);
    }
}

internal sealed record DefenderStatusEntry(string Field, string Value, string Health);

internal sealed record DefenderDetection(string Time, string Threat, string Severity, string Action, string Status, string Resource);

internal sealed record DefenderReport(IReadOnlyList<DefenderStatusEntry> Status, IReadOnlyList<DefenderDetection> Detections);

internal sealed record PowerScheme(string Guid, string Name, bool Active);

internal sealed record PowerReport(
    string ActiveScheme,
    string ActiveGuid,
    string Uptime,
    string LastBoot,
    string Battery,
    string FastStartup,
    IReadOnlyList<string> WakeArmedDevices,
    string SleepBlockers,
    string WakeTimers,
    string LastWake,
    IReadOnlyList<PowerScheme> Schemes);

internal sealed record ConfigMgrClientLog(string Name, string SizeText, string ModifiedText, long SizeBytes)
{
    public override string ToString() => $"{Name}  ({SizeText}, {ModifiedText})";
}

internal sealed record ClientDeployment(
    string AdvertisementId,
    string PackageId,
    string ProgramId,
    string Name,
    string Manufacturer,
    string Version,
    string CommandLine,
    string Mandatory,
    string ActiveTime,
    string ExpirationTime,
    string UserLogonRequirement);

internal sealed record ClientApplication(
    string Name,
    string Id,
    string Revision,
    string InstallState,
    string ApplicabilityState,
    string ResolvedState,
    string AllowedActions,
    string InProgressActions,
    string LastEvaluation,
    string LastInstall,
    string MachineTarget,
    string EnforcePreference,
    string DeploymentReport);

internal sealed record ClientExecutionHistory(
    string RunStartTime,
    string State,
    string ProgramId,
    string PackageId,
    string User,
    string ResultCode,
    string ResultReason);

/// <summary>
/// Reads Configuration Manager client status over CIM/WSMan and invokes explicitly confirmed
/// client actions in a remote Windows PowerShell runspace. Credentials are held in memory only.
/// </summary>
internal sealed class ConfigMgrClientService(ClientCenterConnectionSettings connection)
{
    public const string HardwareInventorySchedule = "{00000000-0000-0000-0000-000000000001}";
    public const string DiscoveryDataRecordSchedule = "{00000000-0000-0000-0000-000000000103}";
    public const string RequestUserPolicySchedule = "{00000000-0000-0000-0000-000000000026}";
    public const string EvaluateUserPolicySchedule = "{00000000-0000-0000-0000-000000000027}";
    public const string SoftwareUpdateEvaluationSchedule = "{00000000-0000-0000-0000-000000000108}";
    public const string SoftwareUpdateScanSchedule = "{00000000-0000-0000-0000-000000000113}";
    public const string ApplicationEvaluationSchedule = "{00000000-0000-0000-0000-000000000123}";

    public ConfigMgrClientInfo ReadClient(string computerName)
    {
        var host = NormalizeHost(computerName);
        LogHelper.Debug("Reading ConfigMgr client info for {Computer}", host);
        using var session = Connect(host);
        var serviceState = "Unavailable";
        var serviceStartMode = "—";
        var details = new List<string>();

        try
        {
            using var services = session.QueryInstances(@"root\cimv2", "WQL",
                "SELECT State, StartMode FROM Win32_Service WHERE Name='CcmExec'").GetEnumerator();
            if (!services.MoveNext())
            {
                serviceState = "Not found";
                serviceStartMode = "—";
            }
            else
            {
                using var service = services.Current;
                serviceState = ReadString(service, "State", "Unknown");
                serviceStartMode = ReadString(service, "StartMode", "Unknown");
            }
        }
        catch (Exception ex)
        {
            details.Add($"Service query: {FriendlyError(ex)}");
        }

        var clientVersion = "Unavailable";
        var assignedSite = "Unavailable";
        var automaticAssignment = "Unavailable";
        try
        {
            using var clients = session.QueryInstances(@"root\ccm", "WQL",
                "SELECT ClientVersion, EnableAutoAssignment FROM SMS_Client").GetEnumerator();
            if (!clients.MoveNext())
            {
                clientVersion = "No client instance found";
                automaticAssignment = "—";
            }
            else
            {
                using var client = clients.Current;
                clientVersion = ReadString(client, "ClientVersion", "Unknown");
                automaticAssignment = ReadBoolean(client, "EnableAutoAssignment");
            }

        }
        catch (Exception ex)
        {
            details.Add($"Configuration Manager query: {FriendlyError(ex)}");
        }

        try
        {
            // GetAssignedSite is a client-provider method. Query the read-only SMS_Authority
            // instance instead, because this provider rejects that method over some WSMan paths.
            using var authorities = session.QueryInstances(@"root\ccm", "WQL",
                "SELECT Name FROM SMS_Authority").GetEnumerator();
            if (authorities.MoveNext())
            {
                using var authority = authorities.Current;
                var authorityName = ReadString(authority, "Name", "Unknown");
                assignedSite = authorityName.StartsWith("SMS:", StringComparison.OrdinalIgnoreCase)
                    ? authorityName[4..]
                    : authorityName;
            }
            else
            {
                assignedSite = "No site authority found";
            }
        }
        catch (Exception ex)
        {
            details.Add($"Assigned site query: {FriendlyError(ex)}");
        }

        var statusDetails = details.Count == 0
            ? "Read-only client details retrieved."
            : string.Join(Environment.NewLine, details);

        return new ConfigMgrClientInfo(host, serviceState, serviceStartMode, clientVersion,
            assignedSite, automaticAssignment, statusDetails);
    }

    public uint? RequestMachinePolicy(string computerName) => InvokeClientMethod(
        computerName,
        "RequestMachinePolicy", flags: 0u);

    public uint? EvaluateMachinePolicy(string computerName) => InvokeClientMethod(
        computerName,
        "EvaluateMachinePolicy");

    public uint? TriggerSchedule(string computerName, string scheduleId) => InvokeClientMethod(
        computerName,
        "TriggerSchedule", scheduleId: scheduleId);

    // ---- Additional Client Actions (Schedule IDs from SMS_Client) ----

    public uint? HardwareInventory(string computerName, bool full = false) => TriggerSchedule(
        computerName,
        full ? "{00000000-0000-0000-0000-000000000001}" : "{00000000-0000-0000-0000-000000000002}");

    public uint? DataDiscovery(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000003}");

    public uint? SoftwareUpdateScan(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000108}");

    public uint? SoftwareUpdateEvaluation(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000103}");

    public uint? ApplicationDeploymentEvaluation(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000101}");

    public uint? MachinePolicyRequest(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000021}");

    public uint? MachinePolicyEvaluate(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000022}");

    public uint? MachinePolicyCleanup(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000025}");

    public uint? MachinePolicyValidate(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000026}");

    public uint? UserPolicyRequest(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000023}");

    public uint? UserPolicyEvaluate(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000024}");

    public uint? UserPolicyCleanup(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000027}");

    public uint? UserPolicyValidate(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000028}");

    public uint? IDMIFCollection(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000004}");

    public uint? FileCollection(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000005}");

    public uint? SWMeteringUsageReport(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000113}");

    public uint? MSISourceListUpdate(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000114}");

    public uint? AMTProvisionCycle(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000007}");

    public uint? AppManUserPolicyAction(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000030}");

    public uint? AppManMachinePolicyAction(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000031}");

    public uint? AppManGlobalEvaluation(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000032}");

    public uint? PowerManagerSummarizer(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000104}");

    public uint? ClientMachineAuthentication(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000009}");

    public uint? ClearProxySettingsCache(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000010}");

    public uint? RefreshLocationServices(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000011}");

    public uint? TimeoutLocationServices(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000012}");

    public uint? PeerDPStatusReporting(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000013}");

    public uint? PeerDPPackageCheck(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000014}");

    public uint? RefreshDefaultMP(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000015}");

    public uint? CertificateMaintenance(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000016}");

    public uint? StateSystemPolicyCleanup(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000017}");

    public uint? StateSystemPolicyBulkSendHigh(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000018}");

    public uint? StateSystemPolicyBulkSendLow(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000019}");

    public uint? SendUnsentStateMessages(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000020}");

    public uint? ExternalEventDetection(string computerName) => TriggerSchedule(
        computerName,
        "{00000000-0000-0000-0000-000000000029}");

    public uint? ResetPolicy(string computerName) => InvokeClientMethod(
        computerName,
        "ResetPolicy", flags: 1u);

    public IReadOnlyList<InstalledSoftwareItem> ReadInstalledSoftware(string computerName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, InstalledSoftwareScript);
        return output
            .Select(item => new InstalledSoftwareItem(
                ReadOutputString(item, "Name"),
                ReadOutputString(item, "Version"),
                ReadOutputString(item, "Publisher"),
                ReadOutputString(item, "InstallDate"),
                ReadOutputString(item, "Architecture")))
            .Where(item => !string.IsNullOrWhiteSpace(item.Name))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Version, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Collects read-only client health details. Each item is best-effort: a failing check is
    /// reported in its own row instead of failing the whole read.
    /// </summary>
    public IReadOnlyList<ClientHealthEntry> ReadClientHealth(string computerName)
    {
        var host = NormalizeHost(computerName);
        try
        {
            var output = InvokeRemotePowerShell(host, ClientHealthScript);
            var entries = output
                .Select(item => new ClientHealthEntry(ReadOutputString(item, "Field"), ReadOutputString(item, "Value")))
                .Where(entry => entry.Field.Length > 0 && entry.Value.Length > 0)
                .ToList();
            return entries.Count == 0
                ? [new ClientHealthEntry("Client health", "The client returned no health details.")]
                : entries;
        }
        catch (Exception ex)
        {
            return [new ClientHealthEntry("Client health", $"Unavailable: {ex.Message}")];
        }
    }

    /// <summary>
    /// Runs CCMEval.exe on the target and waits for it to finish. This is a write action:
    /// the caller must confirm and audit it before calling.
    /// </summary>
    public string RunClientHealthEvaluation(string computerName, int timeoutSeconds = 300)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, RunCCMEvalScript, Math.Clamp(timeoutSeconds, 30, 1800));
        return output
            .Select(item => Convert.ToString(item.BaseObject) ?? string.Empty)
            .FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))
            ?? "CCMEval finished.";
    }

    /// <summary>
    /// Reinstalls the Configuration Manager client with the cached ccmsetup bootstrap.
    /// This is a write action: the caller must confirm and audit it before calling.
    /// </summary>
    public string RepairClient(string computerName, string? siteCode = null, int timeoutSeconds = 900)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, RepairClientScript, siteCode ?? string.Empty,
            Math.Clamp(timeoutSeconds, 60, 3600));
        return output
            .Select(item => Convert.ToString(item.BaseObject) ?? string.Empty)
            .FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))
            ?? "ccmsetup was started on the target.";
    }

    /// <summary>Reads the installed client components and whether each one is enabled by policy.</summary>
    public IReadOnlyList<ClientComponent> ReadClientComponents(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), ClientComponentsScript);
        return output
            .Select(item => new ClientComponent(
                ReadOutputString(item, "Name"),
                ReadOutputString(item, "DisplayName"),
                ReadOutputString(item, "Version"),
                ReadOutputString(item, "Enabled")))
            .Where(component => component.Name.Length > 0)
            .OrderBy(component => component.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Reads the collection variables that policy delivered to the client. Encrypted policy
    /// secrets are reported as encrypted; decrypting them needs the local SYSTEM account.
    /// </summary>
    public IReadOnlyList<ClientCollectionVariable> ReadCollectionVariables(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), CollectionVariablesScript);
        return output
            .Select(item => new ClientCollectionVariable(
                ReadOutputString(item, "Name"),
                ReadOutputString(item, "Value"),
                ReadOutputString(item, "Kind") == "Secret"))
            .Where(variable => variable.Name.Length > 0)
            .OrderBy(variable => variable.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Reads the policy assignments that reached the client (applications, software updates
    /// and compliance baselines) from the client's policy store. Collection names live on the
    /// site server; the client receives the assignments those collections target at it.
    /// </summary>
    public IReadOnlyList<ClientPolicyAssignment> ReadPolicyAssignments(string computerName)
    {
        var host = NormalizeHost(computerName);
        LogHelper.Debug("Reading ConfigMgr policy assignments for {Computer}", host);
        var output = InvokeRemotePowerShell(host, PolicyAssignmentsScript);
        return output
            .Select(item => new ClientPolicyAssignment(
                ReadOutputString(item, "Kind"),
                ReadOutputString(item, "AssignmentName"),
                ReadOutputString(item, "AssignmentId"),
                int.TryParse(ReadOutputString(item, "TargetCount"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : 0,
                ReadOutputString(item, "Targets"),
                ReadOutputString(item, "StartTime"),
                ReadOutputString(item, "Deadline")))
            .Where(assignment => assignment.Kind.Length > 0 && (assignment.AssignmentName.Length > 0 || assignment.AssignmentId.Length > 0))
            .OrderBy(assignment => assignment.Kind, StringComparer.OrdinalIgnoreCase)
            .ThenBy(assignment => assignment.AssignmentName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Reads the client's policy agent configuration (authority, download method, polling).</summary>
    public ClientPolicyAgentSettings ReadPolicyAgent(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), PolicyAgentScript);
        var item = output.FirstOrDefault()
            ?? throw new InvalidOperationException("The policy agent configuration was not returned.");
        return new ClientPolicyAgentSettings(
            ReadOutputString(item, "AuthorityName"),
            ReadOutputString(item, "DownloadMethod"),
            string.Equals(ReadOutputString(item, "DownloadByBatch"), "True", StringComparison.OrdinalIgnoreCase),
            ReadOutputString(item, "DownloadsPerBatch"),
            string.Equals(ReadOutputString(item, "UserPolicyPolling"), "True", StringComparison.OrdinalIgnoreCase),
            string.Equals(ReadOutputString(item, "UserPolicyOnInternet"), "True", StringComparison.OrdinalIgnoreCase),
            ReadOutputString(item, "TimeUntilExpire"),
            ReadOutputString(item, "TimeUntilUpdateActualConfig"));
    }

    /// <summary>Reads the configuration baselines deployed to the client and their last compliance state.</summary>
    public IReadOnlyList<ClientBaseline> ReadComplianceBaselines(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), ComplianceBaselinesScript);
        return output
            .Select(item => new ClientBaseline(
                ReadOutputString(item, "DisplayName"),
                ReadOutputString(item, "Name"),
                ReadOutputString(item, "Version"),
                ReadOutputString(item, "Compliance"),
                ReadOutputString(item, "LastEvaluation"),
                ReadOutputString(item, "Target")))
            .Where(baseline => baseline.DisplayName.Length > 0 || baseline.Name.Length > 0)
            .OrderBy(baseline => baseline.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Asks the client to re-evaluate deployed baselines. This is a write action:
    /// the caller must confirm and audit it before calling.
    /// </summary>
    public string EvaluateComplianceBaselines(string computerName, string? baselineName = null)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), EvaluateBaselinesScript,
            baselineName ?? string.Empty);
        return output
            .Select(item => Convert.ToString(item.BaseObject) ?? string.Empty)
            .FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))
            ?? "Baseline evaluation requested.";
    }

    /// <summary>Reads the most recent state messages stored on the client.</summary>
    public IReadOnlyList<ClientStateMessage> ReadStateMessages(string computerName, int count = 200)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), StateMessagesScript,
            Math.Clamp(count, 25, 2000));
        return output
            .Select(item => new ClientStateMessage(
                ReadOutputString(item, "Time"),
                int.TryParse(ReadOutputString(item, "TopicType"), out var topic) ? topic : 0,
                int.TryParse(ReadOutputString(item, "StateId"), out var state) ? state : 0,
                ReadOutputString(item, "TopicId"),
                ReadOutputString(item, "Details"),
                ReadOutputString(item, "Sent") == "Yes"))
            .ToList();
    }

    /// <summary>
    /// Reads Microsoft Defender protection status and the recent threat detection
    /// history. The Defender WMI provider is read directly on the target.
    /// </summary>
    public DefenderReport ReadDefenderStatus(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), DefenderStatusScript);

        var status = output
            .Where(item => ReadOutputString(item, "Kind") == "Status")
            .Select(item => new DefenderStatusEntry(
                ReadOutputString(item, "Field"),
                ReadOutputString(item, "Value"),
                ReadOutputString(item, "Health")))
            .Where(entry => entry.Field.Length > 0)
            .ToList();

        var detections = output
            .Where(item => ReadOutputString(item, "Kind") == "Detection")
            .Select(item => new DefenderDetection(
                ReadOutputString(item, "Time"),
                ReadOutputString(item, "Threat"),
                ReadOutputString(item, "Severity"),
                ReadOutputString(item, "Action"),
                ReadOutputString(item, "Status"),
                ReadOutputString(item, "Resource")))
            .ToList();

        if (status.Count == 0 && detections.Count == 0)
        {
            throw new InvalidOperationException("The target did not return any Microsoft Defender information.");
        }

        return new DefenderReport(status, detections);
    }

    /// <summary>
    /// Reads the active power scheme, available schemes, wake-armed devices,
    /// wake timers, sleep blockers and the last wake source.
    /// </summary>
    public PowerReport ReadPowerState(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), PowerStateScript);

        var report = output.FirstOrDefault(item => ReadOutputString(item, "Kind") == "Report")
            ?? throw new InvalidOperationException("The target did not return any power information.");

        var schemes = output
            .Where(item => ReadOutputString(item, "Kind") == "Scheme")
            .Select(item => new PowerScheme(
                ReadOutputString(item, "Guid"),
                ReadOutputString(item, "Name"),
                ReadOutputString(item, "Active") == "Yes"))
            .Where(scheme => scheme.Guid.Length > 0)
            .ToList();

        var wakeArmed = ReadOutputString(report, "WakeArmed");
        var wakeDevices = wakeArmed.Length == 0
            ? Array.Empty<string>()
            : wakeArmed.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return new PowerReport(
            ReadOutputString(report, "ActiveScheme"),
            ReadOutputString(report, "ActiveGuid"),
            ReadOutputString(report, "Uptime"),
            ReadOutputString(report, "LastBoot"),
            ReadOutputString(report, "Battery"),
            ReadOutputString(report, "FastStartup"),
            wakeDevices,
            ReadOutputString(report, "SleepBlockers"),
            ReadOutputString(report, "WakeTimers"),
            ReadOutputString(report, "LastWake"),
            schemes);
    }

    /// <summary>
    /// Reads the classic software distribution deployments that policy delivered to
    /// the client (programs with their advertisement, package and command line).
    /// </summary>
    public IReadOnlyList<ClientDeployment> ReadDeployments(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), DeploymentsScript);
        return output
            .Select(item => new ClientDeployment(
                ReadOutputString(item, "AdvertisementId"),
                ReadOutputString(item, "PackageId"),
                ReadOutputString(item, "ProgramId"),
                ReadOutputString(item, "Name"),
                ReadOutputString(item, "Manufacturer"),
                ReadOutputString(item, "Version"),
                ReadOutputString(item, "CommandLine"),
                ReadOutputString(item, "Mandatory"),
                ReadOutputString(item, "ActiveTime"),
                ReadOutputString(item, "ExpirationTime"),
                ReadOutputString(item, "UserLogon")))
            .Where(deployment => deployment.ProgramId.Length > 0 || deployment.AdvertisementId.Length > 0)
            .OrderBy(deployment => deployment.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Reads the applications the client knows about and their current state.</summary>
    public IReadOnlyList<ClientApplication> ReadApplications(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), ApplicationsScript);
        return output
            .Select(item => new ClientApplication(
                ReadOutputString(item, "Name"),
                ReadOutputString(item, "Id"),
                ReadOutputString(item, "Revision"),
                ReadOutputString(item, "InstallState"),
                ReadOutputString(item, "Applicability"),
                ReadOutputString(item, "Resolved"),
                ReadOutputString(item, "AllowedActions"),
                ReadOutputString(item, "InProgress"),
                ReadOutputString(item, "LastEval"),
                ReadOutputString(item, "LastInstall"),
                ReadOutputString(item, "MachineTarget"),
                ReadOutputString(item, "EnforcePreference"),
                ReadOutputString(item, "DeploymentReport")))
            .Where(application => application.Name.Length > 0 || application.Id.Length > 0)
            .OrderBy(application => application.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Reads the client's software distribution execution history.</summary>
    public IReadOnlyList<ClientExecutionHistory> ReadExecutionHistory(string computerName, int count = 200)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), ExecutionHistoryScript,
            Math.Clamp(count, 25, 2000));
        return output
            .Select(item => new ClientExecutionHistory(
                ReadOutputString(item, "RunStartTime"),
                ReadOutputString(item, "State"),
                ReadOutputString(item, "ProgramId"),
                ReadOutputString(item, "PackageId"),
                ReadOutputString(item, "User"),
                ReadOutputString(item, "ResultCode"),
                ReadOutputString(item, "ResultReason")))
            .ToList();
    }

    /// <summary>
    /// Starts an application action (install, uninstall, repair or content download)
    /// through the Configuration Manager client. This is a write action: the caller
    /// must confirm and audit it before calling.
    /// </summary>
    public string RunApplicationAction(
        string computerName,
        string action,
        string applicationId,
        string revision,
        bool machineTarget,
        bool rebootIfNeeded = false,
        string priority = "Normal")
    {
        if (string.IsNullOrWhiteSpace(applicationId))
        {
            throw new InvalidOperationException("The application id is required.");
        }

        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, ApplicationActionScript,
            action,
            applicationId,
            revision ?? string.Empty,
            machineTarget,
            rebootIfNeeded,
            priority);
        var result = output.FirstOrDefault();
        if (result is null)
        {
            return $"The client accepted the {action} request for {applicationId}.";
        }

        var returnValue = ReadOutputString(result, "ReturnValue");
        var jobId = ReadOutputString(result, "JobId");
        var message = $"The client accepted the {action} request for {applicationId} (return code {returnValue}).";
        return jobId.Length == 0 ? message : $"{message} Job id: {jobId}";
    }

    /// <summary>Lists the client's CCM\Logs folder. Log names are validated before any read.</summary>
    public IReadOnlyList<ConfigMgrClientLog> ListClientLogs(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), ClientLogListScript);
        return output
            .Select(item => new ConfigMgrClientLog(
                ReadOutputString(item, "Name"),
                ReadOutputString(item, "SizeText"),
                ReadOutputString(item, "Modified"),
                long.TryParse(ReadOutputString(item, "Size"), out var size) ? size : 0))
            .Where(log => IsValidLogName(log.Name))
            .ToList();
    }

    /// <summary>Reads the last lines of one client log and reformats the ConfigMgr log markup.</summary>
    public IReadOnlyList<string> ReadClientLogTail(string computerName, string logName, int lines, bool problemsOnly)
    {
        if (!IsValidLogName(logName))
        {
            throw new ArgumentException("Select a Configuration Manager log file from the list.", nameof(logName));
        }

        var output = InvokeRemotePowerShell(NormalizeHost(computerName), ClientLogTailScript,
            logName, Math.Clamp(lines, 25, 5000), problemsOnly);
        return output
            .Select(item => Convert.ToString(item.BaseObject) ?? string.Empty)
            .Where(line => line.Length > 0)
            .Select(FormatClientLogLine)
            .ToList();
    }

    /// <summary>
    /// Opens a remote PowerShell session to the target and reports who the connection
    /// authenticated as, whether that account is a local administrator and the target clock.
    /// Throws the connection exception when WinRM or authentication fails.
    /// </summary>
    public RemoteSessionProbe ProbeRemoteSession(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), RemoteSessionProbeScript);
        var item = output.FirstOrDefault()
            ?? throw new InvalidOperationException("The remote session returned no probe result.");
        return new RemoteSessionProbe(
            ReadOutputString(item, "ComputerName"),
            ReadOutputString(item, "UserName"),
            ReadOutputString(item, "IsAdministrator") == "True",
            ReadOutputString(item, "PowerShellVersion"),
            ReadOutputString(item, "LocalTime"));
    }

    /// <summary>
    /// Opens a CIM/WSMan session (the read-only stack Client Center uses) and probes the
    /// Windows and Configuration Manager namespaces plus the WinRM and CcmExec services.
    /// Individual probe failures are reported in the result; only a failed session throws.
    /// </summary>
    public CimAccessProbe ProbeCimAccess(string computerName)
    {
        var host = NormalizeHost(computerName);
        using var session = Connect(host);

        var osCaption = string.Empty;
        var osError = string.Empty;
        try
        {
            using var instances = session.QueryInstances(@"root\cimv2", "WQL",
                "SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem").GetEnumerator();
            if (instances.MoveNext())
            {
                using var os = instances.Current;
                var caption = ReadString(os, "Caption", string.Empty).Trim();
                var version = ReadString(os, "Version", string.Empty).Trim();
                var build = ReadString(os, "BuildNumber", string.Empty).Trim();
                osCaption = $"{caption} {version}".Trim();
                if (build.Length > 0)
                {
                    osCaption = $"{osCaption} (build {build})";
                }
            }
            else
            {
                osError = "No Win32_OperatingSystem instance was returned.";
            }
        }
        catch (Exception ex)
        {
            osError = FriendlyError(ex);
        }

        var assignedSite = string.Empty;
        var ccmError = string.Empty;
        try
        {
            using var authorities = session.QueryInstances(@"root\ccm", "WQL",
                "SELECT Name FROM SMS_Authority").GetEnumerator();
            if (authorities.MoveNext())
            {
                using var authority = authorities.Current;
                var authorityName = ReadString(authority, "Name", string.Empty).Trim();
                assignedSite = authorityName.StartsWith("SMS:", StringComparison.OrdinalIgnoreCase)
                    ? authorityName[4..]
                    : authorityName;
            }
            else
            {
                ccmError = "No SMS_Authority instance was returned; the client is not assigned to a site.";
            }
        }
        catch (Exception ex)
        {
            ccmError = FriendlyError(ex);
        }

        var winRm = ProbeService(session, "WinRM");
        var ccmExec = ProbeService(session, "CcmExec");
        var uac = ProbeLocalAccountTokenFilterPolicy(session);

        return new CimAccessProbe(
            osCaption.Length > 0,
            osCaption,
            osError,
            assignedSite.Length > 0,
            assignedSite,
            ccmError,
            winRm.Ok,
            winRm.State,
            winRm.StartMode,
            winRm.Error,
            ccmExec.Ok,
            ccmExec.State,
            ccmExec.StartMode,
            ccmExec.Error,
            uac.Ok,
            uac.Value,
            uac.Error);
    }

    /// <summary>
    /// Reads the target's LocalAccountTokenFilterPolicy (remote UAC) from the registry over
    /// the CIM/WSMan session. Local administrator accounts get a filtered token over the
    /// network unless this policy is 1, which blocks WinRM shell access.
    /// </summary>
    private static (bool Ok, string Value, string Error) ProbeLocalAccountTokenFilterPolicy(CimSession session)
    {
        try
        {
            var parameters = new CimMethodParametersCollection
            {
                CimMethodParameter.Create("hDefKey", 0x80000002u, CimType.UInt32, CimFlags.In),
                CimMethodParameter.Create("sSubKeyName", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", CimType.String, CimFlags.In),
                CimMethodParameter.Create("sValueName", "LocalAccountTokenFilterPolicy", CimType.String, CimFlags.In),
            };
            using var result = session.InvokeMethod(@"root\default", "StdRegProv", "GetDWORDValue", parameters);
            var returnValue = Convert.ToUInt32(result.ReturnValue, CultureInfo.InvariantCulture);
            if (returnValue == 2)
            {
                return (true, "Not set", string.Empty);
            }

            if (returnValue != 0)
            {
                return (false, string.Empty, $"Registry read returned {returnValue}.");
            }

            var value = Convert.ToUInt32(result.OutParameters["uValue"].Value, CultureInfo.InvariantCulture);
            return (true, value.ToString(CultureInfo.InvariantCulture), string.Empty);
        }
        catch (Exception ex)
        {
            return (false, string.Empty, FriendlyError(ex));
        }
    }

    private static (bool Ok, string State, string StartMode, string Error) ProbeService(CimSession session, string serviceName)
    {
        try
        {
            using var services = session.QueryInstances(@"root\cimv2", "WQL",
                $"SELECT State, StartMode FROM Win32_Service WHERE Name='{serviceName}'").GetEnumerator();
            if (!services.MoveNext())
            {
                return (false, string.Empty, string.Empty, $"{serviceName} service was not found.");
            }

            using var service = services.Current;
            return (true, ReadString(service, "State", "Unknown"), ReadString(service, "StartMode", "Unknown"), string.Empty);
        }
        catch (Exception ex)
        {
            return (false, string.Empty, string.Empty, FriendlyError(ex));
        }
    }

    /// <summary>
    /// Reads a hardware, operating-system and network snapshot from the target for a case
    /// file. Each field is best-effort, so one failing query does not hide the others.
    /// </summary>
    public IReadOnlyList<DeviceSnapshotEntry> ReadDeviceSnapshot(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), DeviceSnapshotScript);
        return output
            .Select(item => new DeviceSnapshotEntry(
                ReadOutputString(item, "Field"),
                ReadOutputString(item, "Value")))
            .Where(entry => entry.Field.Length > 0)
            .ToList();
    }

    /// <summary>
    /// Reads a short excerpt of error and warning lines from the most useful client logs.
    /// One remote call covers every log so a case file does not open a runspace per file.
    /// </summary>
    public IReadOnlyList<ClientLogExcerpt> ReadClientLogExcerpts(string computerName, int linesPerLog, int maxLinesPerLog)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), ClientLogExcerptScript,
            Math.Clamp(linesPerLog, 50, 1000), Math.Clamp(maxLinesPerLog, 5, 100));
        return GroupClientLogLines(output);
    }

    /// <summary>
    /// Reads raw error/warning lines from the key client logs for the log brief in
    /// one remote call. Lines stay in CCM log format so the brief can classify them
    /// by their embedded type and collapse duplicates; one empty excerpt is returned
    /// for every existing log that was scanned but had no matching lines.
    /// </summary>
    public IReadOnlyList<ClientLogExcerpt> ReadLogBriefLines(string computerName, int scanLines, int maxLinesPerLog)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), LogBriefScript,
            Math.Clamp(scanLines, 100, 5000), Math.Clamp(maxLinesPerLog, 50, 1000));
        return GroupClientLogLines(output, format: false);
    }

    /// <summary>
    /// Reads the tails of several client logs in a single remote runspace. Missing or
    /// invalid log names are skipped instead of failing the whole batch.
    /// </summary>
    public IReadOnlyList<ClientLogExcerpt> ReadClientLogFiles(string computerName, IEnumerable<string> logNames, int linesPerLog = 1000)
    {
        var names = logNames
            .Where(IsValidLogName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (names.Count == 0)
        {
            return [];
        }

        var output = InvokeRemotePowerShell(NormalizeHost(computerName), ClientLogBatchScript,
            string.Join('|', names), Math.Clamp(linesPerLog, 25, 5000));
        return GroupClientLogLines(output);
    }

    private static IReadOnlyList<ClientLogExcerpt> GroupClientLogLines(PSObject[] output, bool format = true)
    {
        var order = new List<string>();
        var grouped = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in output)
        {
            var name = ReadOutputString(item, "LogName");
            if (name.Length == 0)
            {
                continue;
            }

            if (!grouped.TryGetValue(name, out var lines))
            {
                lines = [];
                grouped[name] = lines;
                order.Add(name);
            }

            var raw = ReadOutputString(item, "Line");
            var line = format ? FormatClientLogLine(raw) : raw;
            if (line.Length > 0)
            {
                lines.Add(line);
            }
        }

        return order.Select(name => new ClientLogExcerpt(name, grouped[name])).ToList();
    }

    public string RunGpUpdateComputer(string computerName)
    {
        var output = InvokeRemotePowerShell(NormalizeHost(computerName), GpUpdateScript);
        var lines = output
            .Select(item => Convert.ToString(item.BaseObject))
            .Where(line => !string.IsNullOrWhiteSpace(line));
        var result = string.Join(Environment.NewLine, lines);
        return string.IsNullOrWhiteSpace(result)
            ? "gpupdate.exe completed successfully (exit code 0)."
            : result;
    }

    private uint? InvokeClientMethod(string computerName, string methodName,
        uint? flags = null, string? scheduleId = null)
    {
        var argument = scheduleId is null
            ? $"{methodName}"
            : $"{methodName} (schedule {scheduleId})";
        var host = NormalizeHost(computerName);
        PSObject[] output;
        try
        {
            output = InvokeRemotePowerShell(host, InvokeClientMethodScript,
                methodName, scheduleId ?? string.Empty, flags ?? 0u);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"{argument} failed on {host}: {ex.Message}", ex);
        }

        if (output.Length == 0 || output[^1].BaseObject is null)
        {
            return null;
        }

        try
        {
            return Convert.ToUInt32(output[^1].BaseObject);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"{argument} returned an unrecognized result: {ex.Message}", ex);
        }
    }

    private PSObject[] InvokeRemotePowerShell(string computerName, string script, params object[] arguments)
    {
        using var password = connection.CopyPassword();
        var connectionInfo = CreatePowerShellConnectionInfo(computerName, password);
        using var runspace = RunspaceFactory.CreateRunspace(connectionInfo);
        runspace.Open();

        using var powerShell = PowerShell.Create();
        powerShell.Runspace = runspace;
        powerShell.AddScript(script);
        foreach (var argument in arguments)
        {
            powerShell.AddArgument(argument);
        }

        var output = powerShell.Invoke();
        if (powerShell.HadErrors)
        {
            var error = string.Join(
                Environment.NewLine,
                powerShell.Streams.Error.Select(record => record.Exception?.Message ?? record.ToString()));
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error)
                ? "The remote PowerShell action failed."
                : error);
        }

        return output.ToArray();
    }

    // Run the ConfigMgr WMI provider method inside Windows PowerShell on the target. The
    // provider may reject InvokeMethod sent directly through a CIM/WSMan session (0x8004101e).
    // Arguments are passed as remoting parameters, never interpolated into the script text.
    private const string InvokeClientMethodScript = """
        param([string]$MethodName, [string]$ScheduleId, [uint32]$Flags)
        $ErrorActionPreference = 'Stop'
        $client = [wmiclass]'root\ccm:SMS_Client'
        switch ($MethodName) {
            'RequestMachinePolicy' { $result = $client.RequestMachinePolicy($Flags) }
            'EvaluateMachinePolicy' { $result = $client.EvaluateMachinePolicy() }
            'TriggerSchedule' { $result = $client.TriggerSchedule($ScheduleId) }
            default { throw "Unsupported Configuration Manager action: $MethodName" }
        }
        if ($null -eq $result) { return }
        if ($result.PSObject.Properties['ReturnValue']) { return [uint32]$result.ReturnValue }
        return [uint32]$result
        """;

    private const string GpUpdateScript = """
        $ErrorActionPreference = 'Stop'
        $gpupdate = Join-Path $env:SystemRoot 'System32\gpupdate.exe'
        if (-not (Test-Path -LiteralPath $gpupdate)) { throw 'gpupdate.exe was not found on the target.' }
        $lines = @(& $gpupdate /target:computer /force /wait:600 2>&1 | ForEach-Object { "$($_)" })
        $exitCode = $LASTEXITCODE
        if ($exitCode -ne 0) {
            throw "gpupdate.exe exited with code $exitCode. $($lines -join ' ')"
        }
        if ($lines.Count -eq 0) { 'GPUpdate completed successfully (exit code 0).' }
        else { $lines }
        """;

    // Read the machine-wide uninstall registry entries directly on the target. This is
    // read-only and avoids Win32_Product, which can trigger Windows Installer repairs.
    private const string InstalledSoftwareScript = """
        $ErrorActionPreference = 'Stop'
        $uninstallPaths = @(
            @{ Path = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*'; Architecture = '64-bit' },
            @{ Path = 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*'; Architecture = '32-bit' }
        )
        foreach ($source in $uninstallPaths) {
            Get-ItemProperty -Path $source.Path -ErrorAction SilentlyContinue |
                Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_.DisplayName) -and [string]$_.SystemComponent -ne '1' } |
                ForEach-Object {
                    $installDate = [string]$_.InstallDate
                    if ($installDate -match '^\d{8}$') {
                        try { $installDate = [datetime]::ParseExact($installDate, 'yyyyMMdd', $null).ToString('yyyy-MM-dd') }
                        catch { }
                    }
                    [pscustomobject]@{
                        Name = [string]$_.DisplayName
                        Version = [string]$_.DisplayVersion
                        Publisher = [string]$_.Publisher
                        InstallDate = $installDate
                        Architecture = $source.Architecture
                    }
                }
        }
        """;

    // Read-only client diagnostics. Every section is best-effort so one failing check does
    // not hide the others. Nothing here changes client state.
    private const string ClientHealthScript = """
        $ErrorActionPreference = 'Stop'
        $rows = New-Object System.Collections.Generic.List[object]

        function Add-Row([string]$Field, [string]$Value) {
            $rows.Add([pscustomobject]@{ Field = $Field; Value = $Value })
        }

        function Format-Size([double]$Bytes) {
            if ($Bytes -ge 1GB) { return ('{0:N1} GB' -f ($Bytes / 1GB)) }
            if ($Bytes -ge 1MB) { return ('{0:N1} MB' -f ($Bytes / 1MB)) }
            if ($Bytes -ge 1KB) { return ('{0:N1} KB' -f ($Bytes / 1KB)) }
            return ('{0:N0} B' -f $Bytes)
        }

        try {
            $utility = [wmiclass]'root\ccm\ClientSDK:CCM_ClientUtilities'
            $state = $utility.DetermineIfRebootPending()
            if ($null -ne $state) {
                $pending = $false
                $hard = $false
                $pendingProperty = $state.PSObject.Properties['RebootPending']
                $hardProperty = $state.PSObject.Properties['IsHardRebootPending']
                if ($null -ne $pendingProperty) { $pending = [bool]$pendingProperty.Value }
                if ($null -ne $hardProperty) { $hard = [bool]$hardProperty.Value }
                if ($pending) {
                    if ($hard) { Add-Row 'Pending reboot' 'Yes (hard reboot pending)' }
                    else { Add-Row 'Pending reboot' 'Yes' }
                }
                else { Add-Row 'Pending reboot' 'No' }
            }
        }
        catch {
            $reasons = @()
            if (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') { $reasons += 'component servicing' }
            if (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\WindowsUpdate\Auto Update\RebootRequired') { $reasons += 'Windows Update' }
            try {
                $rename = (Get-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -Name PendingFileRenameOperations -ErrorAction Stop).PendingFileRenameOperations
                if ($null -ne $rename -and @($rename).Count -gt 0) { $reasons += 'pending file rename' }
            }
            catch { }
            if ($reasons.Count -gt 0) { Add-Row 'Pending reboot' ('Yes (' + ($reasons -join ', ') + ')') }
            else { Add-Row 'Pending reboot' 'No' }
        }

        try {
            $process = Get-CimInstance -ClassName Win32_Process -Filter "Name='CcmExec.exe'" -ErrorAction Stop | Select-Object -First 1
            if ($null -eq $process) {
                Add-Row 'CcmExec process' 'Process not found (service may be stopped)'
            }
            else {
                $started = $process.CreationDate
                if ($null -eq $started) {
                    Add-Row 'CcmExec process' 'Start time unavailable'
                }
                else {
                    $uptime = (Get-Date) - $started
                    Add-Row 'CcmExec process' ('Running since {0:yyyy-MM-dd HH:mm} ({1:N0} h {2:N0} min)' -f $started, [math]::Floor($uptime.TotalHours), $uptime.Minutes)
                }
            }
        }
        catch {
            Add-Row 'CcmExec process' ('Unavailable: ' + $_.Exception.Message)
        }

        $schedules = [ordered]@{
            '{00000000-0000-0000-0000-000000000001}' = 'Hardware inventory'
            '{00000000-0000-0000-0000-000000000002}' = 'Software inventory'
            '{00000000-0000-0000-0000-000000000010}' = 'File collection'
            '{00000000-0000-0000-0000-000000000103}' = 'Discovery data record (DDR)'
        }
        function Format-Stamp($Value) {
            if ($null -eq $Value) { return $null }
            try {
                $stamp = [datetime]$Value
                if ($stamp.Year -le 1970) { return $null }
                return $stamp.ToString('yyyy-MM-dd HH:mm')
            }
            catch { return $null }
        }
        try {
            $statuses = @(Get-CimInstance -Namespace 'root\ccm\InvAgt' -ClassName InventoryActionStatus -ErrorAction Stop)
            foreach ($id in $schedules.Keys) {
                $entry = $statuses | Where-Object { [string]$_.InventoryActionID -eq $id } | Select-Object -First 1
                if ($null -eq $entry) {
                    Add-Row $schedules[$id] 'No record (cycle has not run on this client)'
                    continue
                }
                $started = Format-Stamp $entry.LastCycleStartedDate
                $reported = Format-Stamp $entry.LastReportDate
                $parts = @()
                if ($null -ne $started) { $parts += 'started ' + $started }
                if ($null -ne $reported) { $parts += 'last report ' + $reported }
                elseif ($null -ne $started) { $parts += 'no report received' }
                if ($parts.Count -eq 0) { $parts += 'cycle recorded, no report time' }
                Add-Row $schedules[$id] ($parts -join '; ')
            }
        }
        catch {
            Add-Row 'Inventory cycles' ('Unavailable: ' + $_.Exception.Message)
        }

        try {
            $candidates = @(
                (Join-Path $env:windir 'ccmcache'),
                (Join-Path $env:windir 'CCM\Cache')
            )
            $cachePath = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
            if ($null -eq $cachePath) {
                Add-Row 'Client cache' 'Cache folder not found'
            }
            else {
                try {
                    $cacheInfo = New-Object System.IO.DirectoryInfo -ArgumentList $cachePath
                    $files = $cacheInfo.GetFiles('*', [System.IO.SearchOption]::AllDirectories)
                    $total = ($files | Measure-Object -Property Length -Sum).Sum
                    if ($null -eq $total) { $total = 0 }
                    $items = @($cacheInfo.GetDirectories()).Count
                    Add-Row 'Client cache' ('{0:N0} item(s), {1} in {2}' -f $items, (Format-Size $total), $cachePath)
                }
                catch {
                    $message = $_.Exception.Message
                    if ($message -match 'denied') {
                        $message = 'Access denied. Reading the cache size needs local administrator rights on the target.'
                    }
                    Add-Row 'Client cache' ($cachePath + ' — ' + $message)
                }
            }
        }
        catch {
            Add-Row 'Client cache' ('Unavailable: ' + $_.Exception.Message)
        }

        try {
            $disk = Get-CimInstance -ClassName Win32_LogicalDisk -ErrorAction Stop | Where-Object { $_.DeviceID -eq $env:SystemDrive } | Select-Object -First 1
            if ($null -ne $disk) {
                Add-Row 'System drive' ('{0} {1:N1} GB free of {2:N1} GB' -f $disk.DeviceID, ($disk.FreeSpace / 1GB), ($disk.Size / 1GB))
            }
        }
        catch {
            Add-Row 'System drive' ('Unavailable: ' + $_.Exception.Message)
        }

        if ($rows.Count -eq 0) { Add-Row 'Client health' 'The client returned no health details.' }
        $rows
        """;

    private const string RunCCMEvalScript = """
        param([int]$TimeoutSeconds)
        $ErrorActionPreference = 'Stop'
        $exe = Join-Path $env:windir 'ccm\ccmeval.exe'
        if (-not (Test-Path -LiteralPath $exe)) {
            throw 'CCMEval.exe was not found. The Configuration Manager client may not be installed.'
        }
        $process = Start-Process -FilePath $exe -PassThru -WindowStyle Hidden
        if ($null -eq $process) {
            throw 'CCMEval did not start on the target.'
        }
        if ($process.WaitForExit($TimeoutSeconds * 1000)) {
            'CCMEval completed with exit code {0}.' -f $process.ExitCode
        }
        else {
            'CCMEval is still running after {0} seconds; it will finish in the background.' -f $TimeoutSeconds
        }
        """;

    private const string RepairClientScript = """
        param([string]$SiteCode, [int]$TimeoutSeconds)
        $ErrorActionPreference = 'Stop'
        $exe = Join-Path $env:windir 'ccmsetup\ccmsetup.exe'
        if (-not (Test-Path -LiteralPath $exe)) {
            throw 'ccmsetup.exe was not found in %windir%\ccmsetup. The client source must be present on the target before it can be reinstalled.'
        }
        $arguments = @('/forceinstall', '/nocrlcheck')
        if (-not [string]::IsNullOrWhiteSpace($SiteCode)) {
            if ($SiteCode -notmatch '^[A-Za-z0-9]{3}$') {
                throw 'The site code must be exactly three letters or digits.'
            }
            $arguments += ('SMSSITECODE=' + $SiteCode.ToUpperInvariant())
        }
        $process = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru -WindowStyle Hidden
        if ($null -eq $process) { throw 'ccmsetup did not start on the target.' }
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            return ('ccmsetup is still running after {0} seconds. It continues in the background; follow CCM\Logs\ccmsetup.log on the target.' -f $TimeoutSeconds)
        }
        if ($process.ExitCode -eq 0) {
            return 'ccmsetup finished with exit code 0. Follow CCM\Logs\ccmsetup.log on the target for the result.'
        }
        return ('ccmsetup finished with exit code {0}. Check CCM\Logs\ccmsetup.log on the target.' -f $process.ExitCode)
        """;

    private const string ClientComponentsScript = """
        $ErrorActionPreference = 'Stop'
        $enabled = @{}
        try {
            Get-WmiObject -Namespace 'root\ccm\Policy\Machine\ActualConfig' -Query 'SELECT ComponentName, Enabled FROM CCM_ComponentClientConfig' -ErrorAction Stop |
                ForEach-Object {
                    if (-not [string]::IsNullOrWhiteSpace([string]$_.ComponentName)) {
                        $enabled[[string]$_.ComponentName] = [bool]$_.Enabled
                    }
                }
        }
        catch { }
        $components = @(Get-WmiObject -Namespace 'root\ccm' -Class CCM_InstalledComponent -ErrorAction Stop)
        foreach ($component in $components) {
            $name = [string]$component.Name
            $state = ''
            if ($enabled.ContainsKey($name)) {
                if ($enabled[$name]) { $state = 'Yes' } else { $state = 'No' }
            }
            [pscustomobject]@{
                Name = $name
                DisplayName = [string]$component.DisplayName
                Version = [string]$component.Version
                Enabled = $state
            }
        }
        """;

    private const string CollectionVariablesScript = """
        $ErrorActionPreference = 'Stop'
        $variables = @(Get-WmiObject -Namespace 'root\ccm\Policy\Machine\ActualConfig' -Class CCM_CollectionVariable -ErrorAction Stop)
        foreach ($variable in $variables) {
            $name = [string]$variable.Name
            if ([string]::IsNullOrWhiteSpace($name)) { continue }
            $raw = [string]$variable.Value
            $kind = 'Text'
            $value = $raw.Trim()
            if ($raw -match '(?i)<PolicySecret') {
                $kind = 'Secret'
                $value = '(encrypted policy secret — needs the local SYSTEM account to decrypt)'
            }
            elseif ($name -match '(?i)(password|secret|token|credential|privatekey|apikey)') {
                $value = '********'
            }
            if ([string]::IsNullOrWhiteSpace($value)) { $value = '(empty)' }
            [pscustomobject]@{
                Name = $name
                Value = $value
                Kind = $kind
            }
        }
        """;

    private const string PolicyAssignmentsScript = """
        $ErrorActionPreference = 'Stop'
        $namespace = 'root\ccm\Policy\Machine'
        $rows = New-Object System.Collections.Generic.List[object]
        $failures = New-Object System.Collections.Generic.List[string]

        function Convert-PolicyDate([object]$value) {
            $text = [string]$value
            if ([string]::IsNullOrWhiteSpace($text)) { return '' }
            try {
                if ($text -match '^\d{14}\.') {
                    return [System.Management.ManagementDateTimeConverter]::ToDateTime($text).ToString('yyyy-MM-dd HH:mm')
                }
            } catch { }
            $parsed = [datetime]::MinValue
            if ([datetime]::TryParse($text, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$parsed)) {
                return $parsed.ToString('yyyy-MM-dd HH:mm')
            }
            return $text
        }

        function Add-PolicyAssignments([string]$class, [string]$kind) {
            try {
                $items = @(Get-WmiObject -Namespace $namespace -Class $class -ErrorAction Stop)
                foreach ($item in $items) {
                    $xml = [string]$item.AssignedCIs
                    $names = @([regex]::Matches($xml, '<DisplayName>([^<]*)</DisplayName>') |
                        ForEach-Object { $_.Groups[1].Value.Trim() } |
                        Where-Object { $_ } |
                        Select-Object -Unique)
                    $count = [regex]::Matches($xml, '<CI>').Count
                    if ($count -eq 0) { $count = $names.Count }
                    $targets = ''
                    if ($names.Count -gt 0) {
                        $shown = @($names | Select-Object -First 2)
                        $targets = $shown -join '; '
                        if ($names.Count -gt $shown.Count) {
                            $targets += " (+$($names.Count - $shown.Count) more)"
                        }
                    }
                    $rows.Add([pscustomobject]@{
                        Kind = $kind
                        AssignmentName = [string]$item.AssignmentName
                        AssignmentId = [string]$item.AssignmentID
                        TargetCount = [int]$count
                        Targets = $targets
                        StartTime = Convert-PolicyDate $item.StartTime
                        Deadline = Convert-PolicyDate $item.EnforcementDeadline
                    })
                }
            } catch {
                $failures.Add("${kind}: $($_.Exception.Message)")
            }
        }

        Add-PolicyAssignments 'CCM_ApplicationCIAssignment' 'Application'
        Add-PolicyAssignments 'CCM_UpdateCIAssignment' 'Software updates'
        Add-PolicyAssignments 'CCM_DCMCIAssignment' 'Compliance baseline'

        if ($rows.Count -eq 0 -and $failures.Count -gt 0) {
            throw ("Could not read policy assignments from ${namespace}: " + ($failures -join ' | '))
        }

        $rows | Sort-Object Kind, AssignmentName
        """;

    private const string PolicyAgentScript = """
        $ErrorActionPreference = 'Stop'
        $agent = @(Get-WmiObject -Namespace 'root\ccm\Policy\Machine' -Class CCM_PolicyAgent_Configuration -ErrorAction Stop) | Select-Object -First 1
        if ($null -eq $agent) {
            throw 'No CCM_PolicyAgent_Configuration instance was found on the client.'
        }
        [pscustomobject]@{
            AuthorityName = [string]$agent.AuthorityName
            DownloadMethod = [string]$agent.PolicyDownloadMethod
            DownloadByBatch = [bool]$agent.PolicyDownloadByBatch
            DownloadsPerBatch = [string]$agent.PolicyDownloadsPerBatch
            UserPolicyPolling = [bool]$agent.PolicyEnableUserPolicyPolling
            UserPolicyOnInternet = [bool]$agent.PolicyEnableUserPolicyOnInternet
            TimeUntilExpire = [string]$agent.PolicyTimeUntilExpire
            TimeUntilUpdateActualConfig = [string]$agent.PolicyTimeUntilUpdateActualConfig
        }
        """;

    private const string ComplianceBaselinesScript = """
        $ErrorActionPreference = 'Stop'
        $labels = @{
            0 = 'Unknown'
            1 = 'Compliant'
            2 = 'Non-compliant'
            3 = 'Conflict'
            4 = 'Error'
            5 = 'Not applicable'
        }
        Get-WmiObject -Namespace 'root\ccm\dcm' -Class SMS_DesiredConfiguration -ErrorAction Stop |
            Where-Object { $_.PolicyType -ne 1 } |
            ForEach-Object {
                $status = $null
                try { if ($null -ne $_.LastComplianceStatus) { $status = [int]$_.LastComplianceStatus } } catch { }
                $compliance = 'Not evaluated'
                if ($null -ne $status) {
                    if ($labels.ContainsKey($status)) { $compliance = $labels[$status] }
                    else { $compliance = 'State ' + $status }
                }
                $evaluated = ''
                try { if ($_.LastEvalTime) { $evaluated = ([datetime]$_.LastEvalTime).ToString('yyyy-MM-dd HH:mm') } }
                catch { $evaluated = [string]$_.LastEvalTime }
                [pscustomobject]@{
                    DisplayName = [string]$_.DisplayName
                    Name = [string]$_.Name
                    Version = [string]$_.Version
                    Compliance = $compliance
                    LastEvaluation = $evaluated
                    Target = $(if ($_.IsMachineTarget) { 'Device' } else { 'User' })
                }
            }
        """;

    private const string EvaluateBaselinesScript = """
        param([string]$BaselineName)
        $ErrorActionPreference = 'Stop'
        $class = [wmiclass]'root\ccm\dcm:SMS_DesiredConfiguration'
        $baselines = @(Get-WmiObject -Namespace 'root\ccm\dcm' -Class SMS_DesiredConfiguration -ErrorAction Stop |
            Where-Object { $_.PolicyType -ne 1 })
        if (-not [string]::IsNullOrWhiteSpace($BaselineName)) {
            $baselines = @($baselines | Where-Object { [string]$_.DisplayName -eq $BaselineName })
        }
        if ($baselines.Count -eq 0) { return 'No matching baselines are deployed to this client.' }
        $triggered = 0
        $failed = @()
        foreach ($baseline in $baselines) {
            try {
                $class.TriggerEvaluation($baseline.Name, $baseline.Version, $true, $baseline.IsMachineTarget, $baseline.PolicyType) | Out-Null
                $triggered++
            }
            catch {
                try {
                    $class.TriggerEvaluation($baseline.Name, $baseline.Version) | Out-Null
                    $triggered++
                }
                catch {
                    $failed += ('{0}: {1}' -f $baseline.DisplayName, $_.Exception.Message)
                }
            }
        }
        $message = 'Requested evaluation for {0} of {1} baseline(s).' -f $triggered, $baselines.Count
        if ($failed.Count -gt 0) { $message += ' Failed: ' + ($failed -join '; ') }
        $message
        """;

    private const string StateMessagesScript = """
        param([int]$Count)
        $ErrorActionPreference = 'Stop'
        Get-WmiObject -Namespace 'root\ccm\statemsg' -Class CCM_StateMsg -ErrorAction Stop |
            ForEach-Object {
                $time = ''
                try { if ($_.MessageTime) { $time = ([datetime]$_.MessageTime).ToString('yyyy-MM-dd HH:mm:ss') } } catch { }
                $details = [string]$_.StateDetails
                [pscustomobject]@{
                    Time = $time
                    TopicType = [int]$_.TopicType
                    StateId = [int]$_.StateID
                    TopicId = [string]$_.TopicID
                    Details = $details
                    Sent = $(if ($_.MessageSent) { 'Yes' } else { 'No' })
                }
            } |
            Sort-Object Time -Descending |
            Select-Object -First $Count
        """;

    private const string DefenderStatusScript = """
        $ErrorActionPreference = 'Stop'
        function Format-Bool($value) {
            if ($null -eq $value) { return 'Unknown' }
            if ([bool]$value) { return 'Yes' }
            return 'No'
        }
        function Write-Status([string]$field, [string]$value, [string]$health) {
            [pscustomobject]@{ Kind = 'Status'; Field = $field; Value = $value; Health = $health }
        }
        $status = $null
        $preferences = $null
        try {
            $status = Get-WmiObject -Namespace 'root\Microsoft\Windows\Defender' -Class MSFT_MpComputerStatus -ErrorAction Stop
        }
        catch {
            try { $status = Get-CimInstance -Namespace 'root/Microsoft/Windows/Defender' -ClassName MSFT_MpComputerStatus -ErrorAction Stop } catch { }
        }
        try {
            $preferences = Get-WmiObject -Namespace 'root\Microsoft\Windows\Defender' -Class MSFT_MpPreference -ErrorAction Stop
        }
        catch {
            try { $preferences = Get-CimInstance -Namespace 'root/Microsoft/Windows/Defender' -ClassName MSFT_MpPreference -ErrorAction Stop } catch { }
        }
        if ($null -eq $status) {
            Write-Status 'Defender provider' 'Microsoft Defender status could not be read on this target. The machine may use third-party antivirus, or the Defender WMI provider is unavailable.' 'Warning'
        }
        else {
            $antivirus = [bool]$status.AntivirusEnabled
            $realTime = [bool]$status.RealTimeProtectionEnabled
            Write-Status 'Antivirus' (Format-Bool $status.AntivirusEnabled) $(if ($antivirus) { 'Good' } else { 'Warning' })
            Write-Status 'Real-time protection' (Format-Bool $status.RealTimeProtectionEnabled) $(if ($realTime) { 'Good' } else { 'Warning' })
            Write-Status 'Behavior monitoring' (Format-Bool $status.BehaviorMonitorEnabled) $(if ($status.BehaviorMonitorEnabled) { 'Good' } else { 'Warning' })
            Write-Status 'Network inspection' (Format-Bool $status.NISEnabled) 'Info'
            Write-Status 'Tamper protection' (Format-Bool $status.IsTamperProtected) $(if ($null -eq $status.IsTamperProtected) { 'Info' } elseif ($status.IsTamperProtected) { 'Good' } else { 'Warning' })
            Write-Status 'Service' (Format-Bool $status.AMServiceEnabled) $(if ($status.AMServiceEnabled) { 'Good' } else { 'Warning' })
            $mode = [string]$status.AMRunningMode
            if ([string]::IsNullOrWhiteSpace($mode)) { $mode = 'Unknown' }
            Write-Status 'Running mode' $mode $(if ($mode -eq 'Normal') { 'Good' } else { 'Info' })
            $platform = [string]$status.AMProductVersion
            if ([string]::IsNullOrWhiteSpace($platform)) { $platform = 'Unknown' }
            Write-Status 'Platform version' $platform 'Info'
            $engine = [string]$status.AMEngineVersion
            if ([string]::IsNullOrWhiteSpace($engine)) { $engine = 'Unknown' }
            Write-Status 'Engine version' $engine 'Info'
            $signature = [string]$status.AntivirusSignatureVersion
            if ([string]::IsNullOrWhiteSpace($signature)) { $signature = 'Unknown' }
            Write-Status 'Security intelligence' $signature 'Info'
            $signatureUpdated = $null
            try { if ($status.AntivirusSignatureLastUpdated) { $signatureUpdated = [datetime]$status.AntivirusSignatureLastUpdated } } catch { }
            if ($null -eq $signatureUpdated) {
                Write-Status 'Signatures updated' 'Unknown' 'Warning'
            }
            else {
                $signatureDays = [int][math]::Floor(((Get-Date) - $signatureUpdated).TotalDays)
                $signatureHealth = 'Good'
                if ($signatureDays -gt 7) { $signatureHealth = 'Bad' }
                elseif ($signatureDays -gt 3) { $signatureHealth = 'Warning' }
                Write-Status 'Signatures updated' ($signatureUpdated.ToString('yyyy-MM-dd HH:mm') + " ($signatureDays day(s) ago)") $signatureHealth
            }
            $lastQuick = 'Never'
            try {
                if ($status.QuickScanEndTime) { $lastQuick = ([datetime]$status.QuickScanEndTime).ToString('yyyy-MM-dd HH:mm') }
                elseif ($status.QuickScanStartTime) { $lastQuick = 'Started ' + ([datetime]$status.QuickScanStartTime).ToString('yyyy-MM-dd HH:mm') }
            }
            catch { $lastQuick = 'Unknown' }
            $quickOverdue = [bool]$status.QuickScanOverdue
            if ($quickOverdue) { $lastQuick += ' (overdue)' }
            Write-Status 'Last quick scan' $lastQuick $(if ($quickOverdue) { 'Warning' } else { 'Info' })
            $lastFull = 'Never'
            try {
                if ($status.FullScanEndTime) { $lastFull = ([datetime]$status.FullScanEndTime).ToString('yyyy-MM-dd HH:mm') }
                elseif ($status.FullScanStartTime) { $lastFull = 'Started ' + ([datetime]$status.FullScanStartTime).ToString('yyyy-MM-dd HH:mm') }
            }
            catch { $lastFull = 'Unknown' }
            $fullOverdue = [bool]$status.FullScanOverdue
            if ($fullOverdue) { $lastFull += ' (overdue)' }
            Write-Status 'Last full scan' $lastFull $(if ($fullOverdue) { 'Warning' } else { 'Info' })
            $rebootRequired = [bool]$status.RebootRequired
            Write-Status 'Reboot required' (Format-Bool $status.RebootRequired) $(if ($rebootRequired) { 'Warning' } else { 'Good' })
        }
        if ($null -ne $preferences) {
            $maps = $preferences.MAPSReporting
            if ($null -eq $maps) {
                Write-Status 'Cloud-delivered protection' 'Unknown' 'Info'
            }
            else {
                $mapsValue = [int]$maps
                $mapsText = switch ($mapsValue) {
                    0 { 'Disabled' }
                    1 { 'Basic' }
                    2 { 'Advanced' }
                    default { 'Unknown' }
                }
                Write-Status 'Cloud-delivered protection' $mapsText $(if ($mapsValue -ge 1) { 'Good' } else { 'Warning' })
            }
            foreach ($entry in @(
                @{ Label = 'Path exclusions'; Items = $preferences.ExclusionPath },
                @{ Label = 'Extension exclusions'; Items = $preferences.ExclusionExtension },
                @{ Label = 'Process exclusions'; Items = $preferences.ExclusionProcess })) {
                $items = @($entry.Items | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) } | ForEach-Object { [string]$_ })
                if ($items.Count -eq 0) { Write-Status $entry.Label 'None' 'Good' }
                else { Write-Status $entry.Label ($items -join '; ') 'Info' }
            }
        }
        $severityLabels = @{ 0 = 'Unknown'; 1 = 'Low'; 2 = 'Moderate'; 4 = 'High'; 5 = 'Severe' }
        $statusLabels = @{ 0 = 'Unknown'; 1 = 'Detected'; 2 = 'Cleaned'; 3 = 'Quarantined'; 4 = 'Removed'; 5 = 'Allowed'; 6 = 'Blocked' }
        $actionLabels = @{ 0 = 'Unknown'; 1 = 'Clean'; 2 = 'Quarantine'; 3 = 'Remove'; 4 = 'Allow'; 5 = 'User defined'; 6 = 'No action'; 7 = 'Block' }
        $threatNames = @{}
        try {
            Get-WmiObject -Namespace 'root\Microsoft\Windows\Defender' -Class MSFT_MpThreat -ErrorAction Stop | ForEach-Object {
                $threatId = [string]$_.ThreatID
                if (-not [string]::IsNullOrWhiteSpace($threatId)) { $threatNames[$threatId] = [string]$_.ThreatName }
            }
        }
        catch {
            try {
                Get-CimInstance -Namespace 'root/Microsoft/Windows/Defender' -ClassName MSFT_MpThreat -ErrorAction Stop | ForEach-Object {
                    $threatId = [string]$_.ThreatID
                    if (-not [string]::IsNullOrWhiteSpace($threatId)) { $threatNames[$threatId] = [string]$_.ThreatName }
                }
            }
            catch { }
        }
        try {
            $detections = @(Get-WmiObject -Namespace 'root\Microsoft\Windows\Defender' -Class MSFT_MpThreatDetection -ErrorAction Stop)
            if ($detections.Count -eq 0) {
                try { $detections = @(Get-CimInstance -Namespace 'root/Microsoft/Windows/Defender' -ClassName MSFT_MpThreatDetection -ErrorAction Stop) } catch { }
            }
            $detections |
                Sort-Object -Property InitialDetectionTime -Descending |
                Select-Object -First 100 |
                ForEach-Object {
                    $detected = ''
                    try { if ($_.InitialDetectionTime) { $detected = ([datetime]$_.InitialDetectionTime).ToString('yyyy-MM-dd HH:mm:ss') } } catch { }
                    $threatId = [string]$_.ThreatID
                    $threatName = $threatId
                    if ($threatNames.ContainsKey($threatId) -and -not [string]::IsNullOrWhiteSpace($threatNames[$threatId])) { $threatName = $threatNames[$threatId] }
                    $severity = $severityLabels[[int]$_.ThreatSeverityID]
                    if ([string]::IsNullOrWhiteSpace($severity)) { $severity = 'Severity ' + [string]$_.ThreatSeverityID }
                    $state = $statusLabels[[int]$_.ThreatStatusID]
                    if ([string]::IsNullOrWhiteSpace($state)) { $state = 'Status ' + [string]$_.ThreatStatusID }
                    $action = $actionLabels[[int]$_.CleaningActionID]
                    if ([string]::IsNullOrWhiteSpace($action)) { $action = 'Action ' + [string]$_.CleaningActionID }
                    [pscustomobject]@{
                        Kind = 'Detection'
                        Time = $detected
                        Threat = $threatName
                        Severity = $severity
                        Action = $action
                        Status = $state
                        Resource = (@($_.Resources) -join '; ')
                    }
                }
        }
        catch {
            Write-Status 'Detection history' ('Could not read the Defender detection history: ' + $_.Exception.Message) 'Warning'
        }
        """;

    private const string PowerStateScript = """
        $ErrorActionPreference = 'Stop'
        function Invoke-PowerCfg([string[]]$Arguments) {
            $exe = Join-Path $env:SystemRoot 'System32\powercfg.exe'
            if (-not (Test-Path -LiteralPath $exe)) { return 'powercfg.exe was not found on the target.' }
            try {
                $lines = @(& $exe @Arguments 2>&1 | ForEach-Object { "$($_)" })
                if ($lines.Count -eq 0) { return '(no output)' }
                return (($lines | Select-Object -First 200) -join "`r`n").Trim()
            }
            catch {
                return ('powercfg failed: ' + $_.Exception.Message)
            }
        }
        $schemePattern = '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}'
        $activeText = Invoke-PowerCfg @('/getactivescheme')
        $activeGuid = ''
        $activeMatch = [regex]::Match($activeText, $schemePattern)
        if ($activeMatch.Success) { $activeGuid = $activeMatch.Value }
        $activeName = $activeText
        if ($activeGuid.Length -gt 0) {
            $rest = $activeText.Substring($activeText.IndexOf($activeGuid) + $activeGuid.Length).Trim()
            $nameMatch = [regex]::Match($rest, '\(([^)]+)\)')
            if ($nameMatch.Success) { $activeName = $nameMatch.Groups[1].Value.Trim() }
        }
        $schemesText = Invoke-PowerCfg @('/list')
        foreach ($line in ($schemesText -split "\r?\n")) {
            $schemeMatch = [regex]::Match($line, $schemePattern)
            if (-not $schemeMatch.Success) { continue }
            $guid = $schemeMatch.Value
            $rest = $line.Substring($schemeMatch.Index + $schemeMatch.Length).Trim()
            $name = $rest
            $nameMatch = [regex]::Match($rest, '\(([^)]+)\)')
            if ($nameMatch.Success) { $name = $nameMatch.Groups[1].Value.Trim() }
            if ([string]::IsNullOrWhiteSpace($name)) { $name = $guid }
            $isActive = $guid -eq $activeGuid
            if ($rest -match '\*') { $isActive = $true }
            [pscustomobject]@{
                Kind = 'Scheme'
                Guid = $guid
                Name = $name
                Active = $(if ($isActive) { 'Yes' } else { 'No' })
            }
        }
        $wakeText = Invoke-PowerCfg @('/devicequery', 'wake_armed')
        $wakeDevices = @($wakeText -split "\r?\n" | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' -and $_ -ne '(no output)' })
        $sleepBlockers = Invoke-PowerCfg @('/requests')
        $wakeTimers = Invoke-PowerCfg @('/waketimers')
        $lastWake = Invoke-PowerCfg @('/lastwake')
        $uptime = 'Unknown'
        $lastBoot = 'Unknown'
        try {
            $os = Get-WmiObject -Class Win32_OperatingSystem -ErrorAction Stop
            if ($null -ne $os) {
                $boot = $os.ConvertToDateTime($os.LastBootUpTime)
                $span = (Get-Date) - $boot
                $lastBoot = $boot.ToString('yyyy-MM-dd HH:mm')
                $uptime = '{0}d {1}h {2}m' -f [int][math]::Floor($span.TotalDays), $span.Hours, $span.Minutes
            }
        }
        catch { }
        $battery = 'No battery detected (desktop or virtual machine).'
        try {
            $batteries = @(Get-WmiObject -Class Win32_Battery -ErrorAction Stop)
            if ($batteries.Count -gt 0) {
                $batteryState = @{ 1 = 'Other'; 2 = 'Unknown'; 3 = 'Fully charged'; 4 = 'Low'; 5 = 'Critical'; 6 = 'Charging'; 7 = 'Charging and high'; 8 = 'Charging and low'; 9 = 'Charging and critical'; 10 = 'Undefined'; 11 = 'Partially charged' }
                $stateText = $batteryState[[int]$batteries[0].BatteryStatus]
                if ([string]::IsNullOrWhiteSpace($stateText)) { $stateText = 'State ' + [string]$batteries[0].BatteryStatus }
                $battery = '{0}% ({1})' -f $batteries[0].EstimatedChargeRemaining, $stateText
            }
        }
        catch { }
        $fastStartup = 'Not configured'
        try {
            $hiberboot = (Get-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' -Name 'HiberbootEnabled' -ErrorAction Stop).HiberbootEnabled
            if ($hiberboot -eq 1) { $fastStartup = 'Enabled' } else { $fastStartup = 'Disabled' }
        }
        catch { }
        [pscustomobject]@{
            Kind = 'Report'
            ActiveScheme = $activeName
            ActiveGuid = $activeGuid
            Uptime = $uptime
            LastBoot = $lastBoot
            Battery = $battery
            FastStartup = $fastStartup
            WakeArmed = ($wakeDevices -join '; ')
            SleepBlockers = $sleepBlockers
            WakeTimers = $wakeTimers
            LastWake = $lastWake
        }
        """;

    // Read the classic software distribution deployments from the policy store.
    // The client exposes them as CCM_SoftwareDistribution in the actual config.
    private const string DeploymentsScript = """
        $ErrorActionPreference = 'Stop'
        function Convert-ConfigMgrTime($value) {
            if ($null -eq $value) { return '' }
            if ($value -is [datetime]) { return $value.ToString('yyyy-MM-dd HH:mm') }
            $text = [string]$value
            if ($text -match '^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})') {
                return "$($Matches[1])-$($Matches[2])-$($Matches[3]) $($Matches[4]):$($Matches[5])"
            }
            return $text
        }
        $items = @(Get-CimInstance -Namespace 'root\ccm\policy\machine\actualconfig' -ClassName CCM_SoftwareDistribution -ErrorAction SilentlyContinue)
        foreach ($item in $items) {
            [pscustomobject]@{
                AdvertisementId = [string]$item.ADV_AdvertisementID
                PackageId = [string]$item.PKG_PackageID
                ProgramId = [string]$item.PRG_ProgramID
                Name = [string]$item.PKG_Name
                Manufacturer = [string]$item.PKG_Manufacturer
                Version = [string]$item.PKG_version
                CommandLine = [string]$item.PRG_CommandLine
                Mandatory = if ($item.ADV_MandatoryAssignments) { 'Yes' } else { 'No' }
                ActiveTime = Convert-ConfigMgrTime $item.ADV_ActiveTime
                ExpirationTime = Convert-ConfigMgrTime $item.ADV_ExpirationTime
                UserLogon = [string]$item.PRG_PRF_UserLogonRequirement
            }
        }
        """;

    // Read the applications from the client software deployment SDK.
    private const string ApplicationsScript = """
        $ErrorActionPreference = 'Stop'
        function Convert-ConfigMgrTime($value) {
            if ($null -eq $value) { return '' }
            if ($value -is [datetime]) { return $value.ToString('yyyy-MM-dd HH:mm') }
            $text = [string]$value
            if ($text -match '^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})') {
                return "$($Matches[1])-$($Matches[2])-$($Matches[3]) $($Matches[4]):$($Matches[5])"
            }
            return $text
        }
        $items = @(Get-CimInstance -Namespace 'root\ccm\ClientSDK' -ClassName CCM_Application -ErrorAction SilentlyContinue)
        foreach ($item in $items) {
            [pscustomobject]@{
                Name = [string]$item.Name
                Id = [string]$item.Id
                Revision = [string]$item.Revision
                InstallState = [string]$item.InstallState
                Applicability = [string]$item.ApplicabilityState
                Resolved = [string]$item.ResolvedState
                AllowedActions = (@($item.AllowedActions) -join ', ')
                InProgress = (@($item.InProgressActions) -join ', ')
                LastEval = Convert-ConfigMgrTime $item.LastEvalTime
                LastInstall = Convert-ConfigMgrTime $item.LastInstallTime
                MachineTarget = if ($item.IsMachineTarget) { 'Yes' } else { 'No' }
                EnforcePreference = [string]$item.EnforcePreference
                DeploymentReport = [string]$item.DeploymentReport
            }
        }
        """;

    // Read the software distribution execution history from the client registry.
    private const string ExecutionHistoryScript = """
        param([int]$Count = 200)
        $ErrorActionPreference = 'Stop'
        function Convert-ConfigMgrTime($value) {
            if ($null -eq $value) { return '' }
            if ($value -is [datetime]) { return $value.ToString('yyyy-MM-dd HH:mm') }
            $text = [string]$value
            if ($text -match '^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})') {
                return "$($Matches[1])-$($Matches[2])-$($Matches[3]) $($Matches[4]):$($Matches[5])"
            }
            return $text
        }
        $roots = @(
            'HKLM:\SOFTWARE\Microsoft\SMS\Client\Client Components\Software Distribution\Execution History',
            'HKLM:\SOFTWARE\WOW6432Node\Microsoft\SMS\Client\Client Components\Software Distribution\Execution History'
        )
        $rows = @()
        foreach ($root in $roots) {
            if (-not (Test-Path -LiteralPath $root)) { continue }
            $keys = @(Get-ChildItem -LiteralPath $root -Recurse -ErrorAction SilentlyContinue)
            foreach ($key in $keys) {
                $values = Get-ItemProperty -LiteralPath $key.PSPath -ErrorAction SilentlyContinue
                if ($null -eq $values) { continue }
                if ($null -eq $values.PSObject.Properties['_ProgramID']) { continue }
                $parts = $key.Name -split '\\'
                $programId = if ($parts.Count -ge 1) { $parts[$parts.Count - 1] } else { '' }
                $packageId = if ($parts.Count -ge 2) { $parts[$parts.Count - 2] } else { '' }
                $user = if ($parts.Count -ge 3) { $parts[$parts.Count - 3] } else { '' }
                $code = ''
                if ($null -ne $values.PSObject.Properties['SuccessOrFailureCode']) { $code = [string]$values.SuccessOrFailureCode }
                $reason = ''
                if ($null -ne $values.PSObject.Properties['SuccessOrFailureReason']) { $reason = [string]$values.SuccessOrFailureReason }
                $rows += [pscustomobject]@{
                    RunStartTime = Convert-ConfigMgrTime $values._RunStartTime
                    State = [string]$values._State
                    ProgramId = [string]$values._ProgramID
                    PackageId = $packageId
                    User = $user
                    ResultCode = $code
                    ResultReason = $reason
                }
            }
        }
        $rows | Sort-Object RunStartTime -Descending | Select-Object -First $Count
        """;

    // Start an application action on the client. The method parameters follow the
    // CCM_Application MOF: Id, Revision, IsMachineTarget, EnforcePreference,
    // Priority and IsRebootIfNeeded. Enforce preference 0 means immediate.
    private const string ApplicationActionScript = """
        param(
            [string]$Action,
            [string]$ApplicationId,
            [string]$Revision,
            [bool]$IsMachineTarget,
            [bool]$RebootIfNeeded,
            [string]$Priority
        )
        $ErrorActionPreference = 'Stop'
        if ([string]::IsNullOrWhiteSpace($Priority)) { $Priority = 'Normal' }
        $class = [wmiclass]'root\ccm\ClientSDK:CCM_Application'
        switch ($Action) {
            'Install' { $result = $class.Install($ApplicationId, $Revision, $IsMachineTarget, 0, $Priority, $RebootIfNeeded) }
            'Uninstall' { $result = $class.Uninstall($ApplicationId, $Revision, $IsMachineTarget, 0, $Priority, $RebootIfNeeded) }
            'Repair' { $result = $class.Repair($ApplicationId, $Revision, $IsMachineTarget, 0, $Priority, $RebootIfNeeded) }
            'DownloadContents' { $result = $class.DownloadContents($ApplicationId, $IsMachineTarget, $Priority, $Revision) }
            default { throw "Unsupported application action: $Action" }
        }
        $returnValue = 0
        $jobId = ''
        if ($null -ne $result -and $null -ne $result.PSObject.Properties['ReturnValue']) {
            $returnValue = [int]$result.ReturnValue
        }
        if ($null -ne $result -and $null -ne $result.PSObject.Properties['JobId']) {
            $jobId = [string]$result.JobId
        }
        if ($returnValue -ne 0) {
            throw "The client refused the $Action request (return code $returnValue)."
        }
        [pscustomobject]@{
            Action = $Action
            ApplicationId = $ApplicationId
            ReturnValue = $returnValue
            JobId = $jobId
        }
        """;

    private const string ClientLogListScript = """
        $ErrorActionPreference = 'Stop'
        $logPath = Join-Path $env:windir 'CCM\Logs'
        if (-not (Test-Path -LiteralPath $logPath)) {
            throw 'The Configuration Manager log folder (CCM\Logs) was not found on the target.'
        }
        Get-ChildItem -LiteralPath $logPath -Filter '*.log' -File -ErrorAction SilentlyContinue |
            Sort-Object Name |
            ForEach-Object {
                $size = $_.Length
                if ($size -ge 1MB) { $sizeText = ('{0:N1} MB' -f ($size / 1MB)) }
                elseif ($size -ge 1KB) { $sizeText = ('{0:N1} KB' -f ($size / 1KB)) }
                else { $sizeText = ('{0:N0} B' -f $size) }
                [pscustomobject]@{
                    Name = $_.Name
                    Size = $size
                    SizeText = $sizeText
                    Modified = $_.LastWriteTime.ToString('yyyy-MM-dd HH:mm')
                }
            }
        """;

    private const string ClientLogTailScript = """
        param([string]$LogName, [int]$Lines, [bool]$ProblemsOnly)
        $ErrorActionPreference = 'Stop'
        if ($LogName -notmatch '^[A-Za-z0-9._-]+\.log$') {
            throw ('Invalid log name: ' + $LogName)
        }
        $logPath = Join-Path (Join-Path $env:windir 'CCM\Logs') $LogName
        if (-not (Test-Path -LiteralPath $logPath)) { throw ('Log file not found: ' + $LogName) }
        $tail = @(Get-Content -LiteralPath $logPath -Tail $Lines -ErrorAction Stop)
        if ($ProblemsOnly) {
            $tail = @($tail | Where-Object { $_ -match '(?i)(error|fail|warning|fatal|exception)' })
        }
        if ($tail.Count -eq 0) { return }
        $tail
        """;

    // Read the tails of several logs in one remote call. Names are validated and
    // missing files are skipped so a case file never fails because one log is absent.
    private const string ClientLogBatchScript = """
        param([string]$LogNames, [int]$Lines)
        $ErrorActionPreference = 'Stop'
        $logPath = Join-Path $env:windir 'CCM\Logs'
        if (-not (Test-Path -LiteralPath $logPath)) { return }
        foreach ($name in ($LogNames -split '\|')) {
            if ([string]::IsNullOrWhiteSpace($name)) { continue }
            if ($name -notmatch '^[A-Za-z0-9._-]+\.log$') { continue }
            $path = Join-Path $logPath $name
            if (-not (Test-Path -LiteralPath $path)) { continue }
            try { $tail = @(Get-Content -LiteralPath $path -Tail $Lines -ErrorAction Stop) }
            catch { continue }
            if ($tail.Count -eq 0) {
                [pscustomobject]@{ LogName = $name; Line = '(log file is empty)' }
                continue
            }
            foreach ($line in $tail) {
                [pscustomobject]@{ LogName = $name; Line = $line }
            }
        }
        """;

    // Probe the remote PowerShell session used by WinRM actions. Read-only.
    private const string RemoteSessionProbeScript = """
        $ErrorActionPreference = 'Stop'
        $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
        $principal = New-Object Security.Principal.WindowsPrincipal($identity)
        $isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
        [pscustomobject]@{
            ComputerName = [string]$env:COMPUTERNAME
            UserName = [string]$identity.Name
            IsAdministrator = [bool]$isAdmin
            PowerShellVersion = [string]$PSVersionTable.PSVersion
            LocalTime = (Get-Date).ToString('o')
        }
        """;

    // Read-only device snapshot used by the case file bundle. Each field is
    // collected independently so a missing provider or permission does not hide
    // the rest of the snapshot.
    private const string DeviceSnapshotScript = """
        $ErrorActionPreference = 'Stop'
        $rows = New-Object System.Collections.Generic.List[object]
        function Add-Info([string]$Field, [string]$Value) {
            if ($null -eq $Value) { $Value = '' }
            $rows.Add([pscustomobject]@{ Field = $Field; Value = $Value.Trim() })
        }
        try {
            $cs = Get-CimInstance -ClassName Win32_ComputerSystem -ErrorAction Stop | Select-Object -First 1
            if ($null -ne $cs) {
                Add-Info 'Computer name' ([string]$cs.Name)
                if ($cs.PartOfDomain) { Add-Info 'Domain' ([string]$cs.Domain) }
                else { Add-Info 'Workgroup' ([string]$cs.Domain) }
                Add-Info 'Manufacturer' ([string]$cs.Manufacturer)
                Add-Info 'Model' ([string]$cs.Model)
                if ($cs.TotalPhysicalMemory) { Add-Info 'Total memory' ('{0:N1} GB' -f ($cs.TotalPhysicalMemory / 1GB)) }
                Add-Info 'Logged-on user' ([string]$cs.UserName)
            }
        }
        catch { Add-Info 'Computer system' ('Unavailable: ' + $_.Exception.Message) }
        try {
            $bios = Get-CimInstance -ClassName Win32_BIOS -ErrorAction Stop | Select-Object -First 1
            if ($null -ne $bios) { Add-Info 'Serial number' ([string]$bios.SerialNumber) }
        }
        catch { Add-Info 'Serial number' ('Unavailable: ' + $_.Exception.Message) }
        try {
            $os = Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction Stop | Select-Object -First 1
            if ($null -ne $os) {
                Add-Info 'Operating system' ([string]$os.Caption)
                Add-Info 'OS version' ('{0} (build {1})' -f $os.Version, $os.BuildNumber)
                Add-Info 'Architecture' ([string]$os.OSArchitecture)
                if ($os.LastBootUpTime) {
                    $boot = [datetime]$os.LastBootUpTime
                    $span = (Get-Date) - $boot
                    Add-Info 'Last boot' ($boot.ToString('yyyy-MM-dd HH:mm'))
                    Add-Info 'Uptime' ('{0}d {1}h {2}m' -f [int][math]::Floor($span.TotalDays), $span.Hours, $span.Minutes)
                }
                if ($os.TotalVisibleMemorySize -and $os.FreePhysicalMemory) {
                    Add-Info 'Free memory' ('{0:N1} GB of {1:N1} GB' -f (($os.FreePhysicalMemory * 1KB) / 1GB), (($os.TotalVisibleMemorySize * 1KB) / 1GB))
                }
            }
        }
        catch { Add-Info 'Operating system' ('Unavailable: ' + $_.Exception.Message) }
        try {
            $disks = @(Get-CimInstance -ClassName Win32_LogicalDisk -Filter 'DriveType=3' -ErrorAction Stop)
            foreach ($disk in $disks) {
                if ($null -ne $disk.Size -and $disk.Size -gt 0) {
                    Add-Info ('Disk ' + $disk.DeviceID) ('{0:N1} GB free of {1:N1} GB' -f ($disk.FreeSpace / 1GB), ($disk.Size / 1GB))
                }
            }
        }
        catch { Add-Info 'Disks' ('Unavailable: ' + $_.Exception.Message) }
        try {
            $adapters = @(Get-CimInstance -ClassName Win32_NetworkAdapterConfiguration -Filter 'IPEnabled=True' -ErrorAction Stop)
            foreach ($adapter in $adapters) {
                $label = ([string]$adapter.Description).Trim()
                if ([string]::IsNullOrWhiteSpace($label)) { $label = 'Network adapter' }
                $ips = @($adapter.IPAddress | Where-Object { $_ -and ([string]$_).IndexOf(':') -lt 0 })
                if ($ips.Count -gt 0) { Add-Info ('IPv4 — ' + $label) ($ips -join ', ') }
                $mac = ([string]$adapter.MACAddress).Trim()
                if (-not [string]::IsNullOrWhiteSpace($mac)) { Add-Info ('MAC — ' + $label) $mac }
                $gateway = @($adapter.DefaultIPGateway | Where-Object { $_ -and ([string]$_).IndexOf(':') -lt 0 })
                if ($gateway.Count -gt 0) { Add-Info ('Gateway — ' + $label) ($gateway -join ', ') }
                $dns = @($adapter.DNSServerSearchOrder | Where-Object { $_ -and ([string]$_).IndexOf(':') -lt 0 })
                if ($dns.Count -gt 0) { Add-Info ('DNS — ' + $label) ($dns -join ', ') }
                if ($adapter.DHCPEnabled) {
                    $dhcp = ([string]$adapter.DHCPServer).Trim()
                    if (-not [string]::IsNullOrWhiteSpace($dhcp)) { Add-Info ('DHCP server — ' + $label) $dhcp }
                }
            }
        }
        catch { Add-Info 'Network adapters' ('Unavailable: ' + $_.Exception.Message) }
        try { Add-Info 'Time zone' ([System.TimeZoneInfo]::Local.DisplayName) } catch { }
        if ($rows.Count -eq 0) { Add-Info 'Device snapshot' 'The target returned no device details.' }
        $rows
        """;

    // A fixed set of logs worth excerpting for a case file. Missing files are skipped.
    private const string ClientLogExcerptScript = """
        param([int]$Lines, [int]$MaxPerLog)
        $logPath = Join-Path $env:windir 'CCM\Logs'
        $names = @(
            'CcmExec.log',
            'PolicyAgent.log',
            'InventoryAgent.log',
            'AppEnforce.log',
            'AppDiscovery.log',
            'WUAHandler.log',
            'UpdatesDeployment.log',
            'LocationServices.log',
            'ClientIDManagerStartup.log',
            'ExecMgr.log'
        )
        $pattern = '(?i)(error|fail|warning|fatal|exception)'
        foreach ($name in $names) {
            $path = Join-Path $logPath $name
            if (-not (Test-Path -LiteralPath $path)) { continue }
            try {
                $matches = @(Get-Content -LiteralPath $path -Tail $Lines -ErrorAction Stop | Where-Object { $_ -match $pattern })
            }
            catch { continue }
            if ($matches.Count -eq 0) { continue }
            foreach ($line in ($matches | Select-Object -Last $MaxPerLog)) {
                [pscustomobject]@{ LogName = $name; Line = $line }
            }
        }
        """;

    // Scans the tails of the key client logs for errors and warnings for the log brief.
    // CCM-formatted lines are selected by their embedded type (2 = warning, 3 = error);
    // other formats fall back to matching error words. An empty marker row is emitted
    // for every existing log so the page can report how many logs were scanned.
    private const string LogBriefScript = """
        param([int]$Lines, [int]$MaxPerLog)
        $logPath = Join-Path $env:windir 'CCM\Logs'
        $names = @(
            'CcmExec.log',
            'PolicyAgent.log',
            'PolicyEvaluator.log',
            'AppDiscovery.log',
            'AppEnforce.log',
            'AppGroupEvaluation.log',
            'AppIntentEval.log',
            'CAS.log',
            'ContentTransferManager.log',
            'DataTransferService.log',
            'UpdatesDeployment.log',
            'WUAHandler.log',
            'ScanAgent.log',
            'StateMessage.log',
            'InventoryAgent.log',
            'InventoryProvider.log',
            'dcmagent.log',
            'CIAgent.log',
            'ExecMgr.log',
            'LocationServices.log',
            'ClientIDManagerStartup.log',
            'ccmsetup.log'
        )
        $wordPattern = '(?i)(error|fail|warning|fatal|exception)'
        foreach ($name in $names) {
            $path = Join-Path $logPath $name
            if (-not (Test-Path -LiteralPath $path)) { continue }
            try {
                $tail = @(Get-Content -LiteralPath $path -Tail $Lines -ErrorAction Stop)
            }
            catch { continue }
            [pscustomobject]@{ LogName = $name; Line = '' }
            $hits = New-Object System.Collections.Generic.List[string]
            $pending = $null
            foreach ($line in $tail) {
                if ($line -match '^<!\[LOG\[') {
                    if ($line -match '\]LOG\]!><time=') {
                        $hits.Add($line)
                    }
                    else {
                        $pending = $line
                    }
                }
                elseif ($null -ne $pending) {
                    $pending = $pending + ' ' + $line
                    if ($line -match '\]LOG\]!><time=') {
                        $hits.Add($pending)
                        $pending = $null
                    }
                }
                elseif ($line -notmatch '\]LOG\]!><time=') {
                    $hits.Add($line)
                }
            }
            $filtered = @($hits | Where-Object {
                if ($_ -match 'component="') { $_ -match 'type="[23]"' } else { $_ -match $wordPattern }
            })
            if ($filtered.Count -eq 0) { continue }
            foreach ($line in ($filtered | Select-Object -Last $MaxPerLog)) {
                [pscustomobject]@{ LogName = $name; Line = ($line -replace '\s+', ' ').Trim() }
            }
        }
        """;

    // <![LOG[message]LOG]!><time="09:41:12.123+060" date="11-18-2026" component="CcmExec" ...>
    private static readonly Regex ClientLogLinePattern = new(
        "^<!\\[LOG\\[(?<message>.*?)\\]LOG\\]!><time=\"(?<time>[^\"]*)\" date=\"(?<date>[^\"]*)\" component=\"(?<component>[^\"]*)\"",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static bool IsValidLogName(string name) =>
        name.Length > 4 &&
        name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) &&
        name.All(character => char.IsLetterOrDigit(character) || character is '.' or '_' or '-');

    private static string FormatClientLogLine(string line)
    {
        var match = ClientLogLinePattern.Match(line);
        if (!match.Success)
        {
            return line;
        }

        var date = NormalizeLogDate(match.Groups["date"].Value);
        var time = match.Groups["time"].Value;
        var stamp = time.Length >= 8 ? time[..8] : time;
        if (date.Length > 0 && stamp.Length > 0)
        {
            stamp = $"{date} {stamp}";
        }

        var component = match.Groups["component"].Value;
        var message = match.Groups["message"].Value.Trim();
        return component.Length == 0 ? $"{stamp}  {message}" : $"{stamp}  {component,-20}  {message}";
    }

    // The client writes month-day-year; show it as year-month-day instead.
    private static string NormalizeLogDate(string date)
    {
        foreach (var format in (string[])["MM-dd-yyyy", "M-d-yyyy"])
        {
            if (DateTime.TryParseExact(date, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
        }

        return date;
    }

    private static string ReadOutputString(PSObject source, string propertyName) =>
        Convert.ToString(source.Properties[propertyName]?.Value)?.Trim() ?? string.Empty;

    private WSManConnectionInfo CreatePowerShellConnectionInfo(string computerName, SecureString? password)
    {
        var scheme = connection.UseSsl ? "https" : "http";
        var shellUri = "http://schemas.microsoft.com/powershell/Microsoft.PowerShell";
        WSManConnectionInfo info;

        if (connection.UserName is not null)
        {
            var credential = new PSCredential(connection.UserName, password
                ?? throw new InvalidOperationException("Enter the password for the selected account."));
            info = new WSManConnectionInfo(connection.UseSsl, computerName, connection.Port,
                "/wsman", shellUri, credential);
        }
        else
        {
            var uri = new UriBuilder(scheme, computerName, connection.Port, "/wsman").Uri;
            info = new WSManConnectionInfo(uri);
        }

        info.AuthenticationMechanism = AuthenticationMechanism.Negotiate;
        info.OpenTimeout = 20_000;
        info.OperationTimeout = 60_000;
        return info;
    }

    private CimSession Connect(string computerName)
    {
        using var options = new WSManSessionOptions
        {
            DestinationPort = checked((uint)connection.Port),
            UseSsl = connection.UseSsl,
            Timeout = TimeSpan.FromSeconds(20),
        };

        if (connection.UserName is not null)
        {
            var separator = connection.UserName.IndexOf('\\');
            if (separator <= 0 || separator == connection.UserName.Length - 1)
            {
                throw new InvalidOperationException("Enter the account as DOMAIN\\username, for example GLOBAL\\adminname.");
            }

            using var password = connection.CopyPassword()
                ?? throw new InvalidOperationException("Enter the password for the selected account.");
            var credential = new CimCredential(
                PasswordAuthenticationMechanism.Negotiate,
                connection.UserName[..separator], connection.UserName[(separator + 1)..], password);
            options.AddDestinationCredentials(credential);
        }

        return CimSession.Create(computerName, options);
    }

    private static string NormalizeHost(string computerName)
    {
        var host = computerName.Trim().TrimEnd('.');
        if (host.Length == 0)
        {
            throw new ArgumentException("A computer name is required.", nameof(computerName));
        }

        return host;
    }

    private static string ReadString(CimInstance source, string property, string fallback)
    {
        var text = Convert.ToString(source.CimInstanceProperties[property]?.Value);
        return string.IsNullOrWhiteSpace(text) ? fallback : text;
    }

    private static string ReadBoolean(CimInstance source, string property)
    {
        var value = source.CimInstanceProperties[property]?.Value;
        if (value is bool boolean)
        {
            return boolean ? "Enabled" : "Disabled";
        }

        if (!bool.TryParse(Convert.ToString(value), out var parsed))
        {
            return "Unknown";
        }

        return parsed ? "Enabled" : "Disabled";
    }

    private static string FriendlyError(Exception exception)
    {
        var message = exception.Message;
        if (message.Contains("access denied", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("0x80070005", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("unauthorized", StringComparison.OrdinalIgnoreCase))
        {
            return "Access denied. Verify the account's remote WMI/WinRM permissions.";
        }

        if (message.Contains("invalid namespace", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            return "The Configuration Manager WMI namespace was not found; the client may not be installed.";
        }

        if (message.Contains("refused", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("timed out", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("cannot connect", StringComparison.OrdinalIgnoreCase))
        {
            return "The computer could not be reached over WinRM. Verify the target, network, and WinRM listener.";
        }

        return message;
    }

    // ---- Cache Management ----

    /// <summary>
    /// Represents a cached content item in the ConfigMgr client cache.
    /// </summary>
    public sealed class ClientCacheItem
    {
        public string PackageID { get; }

        public string ContentID { get; }

        public string Version { get; }

        public long SizeBytes { get; }

        public string Location { get; }

        public string LastReferenced { get; }

        public int ReferenceCount { get; }

        public ClientCacheItem(string packageID, string contentID, string version, long sizeBytes, string location, string lastReferenced, int referenceCount)
        {
            PackageID = packageID;
            ContentID = contentID;
            Version = version;
            SizeBytes = sizeBytes;
            Location = location;
            LastReferenced = lastReferenced;
            ReferenceCount = referenceCount;
        }
    }

    /// <summary>
    /// Reads the ConfigMgr client cache (CCM_CacheContent) from the target machine.
    /// </summary>
    public IReadOnlyList<ClientCacheItem> ReadClientCache(string computerName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, ClientCacheScript);
        return output
            .Select(item => new ClientCacheItem(
                ReadOutputString(item, "PackageID"),
                ReadOutputString(item, "ContentID"),
                ReadOutputString(item, "Version"),
                long.TryParse(ReadOutputString(item, "Size"), out var sz) ? sz : 0,
                ReadOutputString(item, "Location"),
                ReadOutputString(item, "LastReferenced"),
                int.TryParse(ReadOutputString(item, "ReferenceCount"), out var rc) ? rc : 0))
            .Where(item => !string.IsNullOrWhiteSpace(item.PackageID))
            .ToList();
    }

    /// <summary>
    /// Cleans up orphaned cache items (content no longer referenced by any package).
    /// </summary>
    public string CleanupOrphanedCache(string computerName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, CleanupOrphanedCacheScript);
        return string.Join(Environment.NewLine, output.Select(o => o.BaseObject?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>
    /// Deletes a specific cache item by PackageID and ContentID.
    /// </summary>
    public bool DeleteCacheItem(string computerName, string packageId, string contentId)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, DeleteCacheItemScript, packageId, contentId);
        var result = output.FirstOrDefault()?.BaseObject?.ToString();
        return string.Equals(result, "True", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(result, "Success", StringComparison.OrdinalIgnoreCase);
    }

    // PowerShell scripts for cache management
    private const string ClientCacheScript = """
        $ErrorActionPreference = 'Stop'
        $cache = Get-WmiObject -Namespace 'root\ccm\SoftMgmtAgent' -Class 'CacheContent' -ErrorAction SilentlyContinue
        if ($cache) {
            $cache | Select-Object PackageID, ContentID, Version, Size, Location, LastReferenced, ReferenceCount
        }
        """;

    private const string CleanupOrphanedCacheScript = """
        $ErrorActionPreference = 'Stop'
        try {
            $cache = [wmiclass]'root\ccm\SoftMgmtAgent:CacheContent'
            $result = $cache.CleanupOrphanedContent()
            $result.ReturnValue
        } catch {
            $_.Exception.Message
        }
        """;

    private const string DeleteCacheItemScript = """
        param([string]$PackageID, [string]$ContentID)
        $ErrorActionPreference = 'Stop'
        try {
            $cache = [wmiclass]'root\ccm\SoftMgmtAgent:CacheContent'
            $result = $cache.DeleteContent($PackageID, $ContentID)
            $result.ReturnValue
        } catch {
            $_.Exception.Message
        }
        """;

    // ---- Services Management ----

    /// <summary>
    /// Represents a Windows service on the target machine.
    /// </summary>
    public sealed class ServiceInfo
    {
        public string Name { get; }

        public string DisplayName { get; }

        public string Status { get; }

        public string StartMode { get; }

        public string Description { get; }

        public ServiceInfo(string name, string displayName, string status, string startMode, string description)
        {
            Name = name;
            DisplayName = displayName;
            Status = status;
            StartMode = startMode;
            Description = description;
        }
    }

    /// <summary>
    /// Reads Windows services from the target machine via Win32_Service.
    /// </summary>
    public IReadOnlyList<ServiceInfo> ReadServices(string computerName, bool cmOnly = false)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, ReadServicesScript);
        var services = output
            .Select(item => new ServiceInfo(
                ReadOutputString(item, "Name"),
                ReadOutputString(item, "DisplayName"),
                ReadOutputString(item, "State"),
                ReadOutputString(item, "StartMode"),
                ReadOutputString(item, "Description")))
            .Where(s => !string.IsNullOrWhiteSpace(s.Name))
            .ToList();

        if (cmOnly)
        {
            services = services.Where(s => IsCmService(s.Name)).ToList();
        }

        return services;
    }

    private static bool IsCmService(string name) => name.StartsWith("ccm", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("sms", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("wuauserv", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("bits", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("winmgmt", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Controls a Windows service (Start, Stop, Restart).
    /// </summary>
    public bool ControlService(string computerName, string serviceName, string action)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, ControlServiceScript, serviceName, action);
        var result = output.FirstOrDefault()?.BaseObject?.ToString();
        return string.Equals(result, "True", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(result, "Success", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Sets the startup type of a Windows service (Auto, Manual, Disabled).
    /// </summary>
    public bool SetServiceStartupType(string computerName, string serviceName, string startType)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, SetServiceStartupScript, serviceName, startType);
        var result = output.FirstOrDefault()?.BaseObject?.ToString();
        return string.Equals(result, "True", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(result, "Success", StringComparison.OrdinalIgnoreCase);
    }

    // PowerShell scripts for services management
    private const string ReadServicesScript = """
        $ErrorActionPreference = 'Stop'
        Get-CimInstance -ClassName Win32_Service | Select-Object Name, DisplayName, State, StartMode, Description
        """;

    private const string ControlServiceScript = """
        param([string]$ServiceName, [string]$Action)
        $ErrorActionPreference = 'Stop'
        $svc = Get-Service -Name $ServiceName -ErrorAction Stop
        try {
            if ($Action -eq 'Start') { $svc.Start(); $svc.WaitForStatus('Running', '00:00:30') }
            elseif ($Action -eq 'Stop') { $svc.Stop(); $svc.WaitForStatus('Stopped', '00:00:30') }
            elseif ($Action -eq 'Restart') { $svc.Stop(); $svc.WaitForStatus('Stopped', '00:00:30'); $svc.Start(); $svc.WaitForStatus('Running', '00:00:30') }
            'True'
        } catch { $_.Exception.Message }
        """;

    private const string SetServiceStartupScript = """
        param([string]$ServiceName, [string]$StartType)
        $ErrorActionPreference = 'Stop'
        try {
            Set-Service -Name $ServiceName -StartupType $StartType -ErrorAction Stop
            'True'
        } catch { $_.Exception.Message }
        """;

    // ---- System Actions ----

    /// <summary>
    /// Restarts the target computer.
    /// </summary>
    public string RestartComputer(string computerName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, RestartComputerScript);
        return string.Join(Environment.NewLine, output.Select(o => o.BaseObject?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>
    /// Shuts down the target computer.
    /// </summary>
    public string ShutdownComputer(string computerName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, ShutdownComputerScript);
        return string.Join(Environment.NewLine, output.Select(o => o.BaseObject?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>
    /// Logs off all users on the target computer.
    /// </summary>
    public string LogoffUsers(string computerName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, LogoffUsersScript);
        return string.Join(Environment.NewLine, output.Select(o => o.BaseObject?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>
    /// Launches Windows Remote Assistance (msra.exe) to offer remote assistance to the target computer.
    /// Requires local administrator rights on the target and Remote Assistance enabled.
    /// </summary>
    public string OfferRemoteAssistance(string computerName)
    {
        var host = NormalizeHost(computerName);
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "msra.exe",
                Arguments = $"/offerRA {host}",
                UseShellExecute = true,
                Verb = "runas",
            };
            Process.Start(psi);
            return $"Remote Assistance offered to {host}.";
        }
        catch (Exception ex)
        {
            return $"Failed to offer Remote Assistance to {host}: {ex.Message}";
        }
    }

    /// <summary>
    /// Locks all user sessions on the target computer.
    /// </summary>
    public string LockSessions(string computerName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, LockSessionsScript);
        return string.Join(Environment.NewLine, output.Select(o => o.BaseObject?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>
    /// Pings the target computer.
    /// </summary>
    public string PingComputer(string computerName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, PingComputerScript, host);
        return string.Join(Environment.NewLine, output.Select(o => o.BaseObject?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    // PowerShell scripts for system actions
    private const string RestartComputerScript = """
        $ErrorActionPreference = 'Stop'
        try {
            Restart-Computer -Force -ErrorAction Stop
            'Restart initiated successfully'
        } catch { $_.Exception.Message }
        """;

    private const string ShutdownComputerScript = """
        $ErrorActionPreference = 'Stop'
        try {
            Stop-Computer -Force -ErrorAction Stop
            'Shutdown initiated successfully'
        } catch { $_.Exception.Message }
        """;

    private const string LogoffUsersScript = """
        $ErrorActionPreference = 'Stop'
        try {
            (quser) | Where-Object { $_ -notlike '*USERNAME*' } | ForEach-Object {
                $sessionId = $_.Substring(43, 2).Trim()
                if ($sessionId -match '^\d+$') { logoff $sessionId }
            }
            'Logoff commands sent'
        } catch { $_.Exception.Message }
        """;

    private const string LockSessionsScript = """
        $ErrorActionPreference = 'Stop'
        try {
            (Get-Process).SessionId | Select-Object -Unique | ForEach-Object {
                tsdiscon.exe $_
            }
            'Lock commands sent'
        } catch { $_.Exception.Message }
        """;

    private const string PingComputerScript = """
        param([string]$Target)
        $ErrorActionPreference = 'Stop'
        try {
            $ping = New-Object System.Net.NetworkInformation.Ping
            $reply = $ping.Send($Target, 5000)
            if ($reply.Status -eq 'Success') {
                "Host: $($reply.Address)`
        RoundTrip: $($reply.RoundtripTime) ms`
        TTL: $($reply.Options.Ttl)`
        Buffer: $($reply.Buffer.Length) bytes"
            } else {
                "Ping failed: $($reply.Status)"
            }
        } catch { $_.Exception.Message }
        """;

    // ---- CCM Cache Management ----

    /// <summary>
    /// Clears the entire ConfigMgr client cache (CCMCache folder contents).
    /// Requires local administrator rights on the target.
    /// </summary>
    public string ClearClientCache(string computerName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, ClearClientCacheScript);
        return string.Join(Environment.NewLine, output.Select(o => o.BaseObject?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>
    /// Uninstalls a program from the target by its exact DisplayName.
    /// Uses Win32_Product which may trigger a consistency check - use with caution.
    /// </summary>
    public string UninstallProgram(string computerName, string programName)
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, UninstallProgramScript, programName);
        return string.Join(Environment.NewLine, output.Select(o => o.BaseObject?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>
    /// Installs a program on the target from an installer path.
    /// The installer path must be accessible from the target machine.
    /// </summary>
    public string InstallProgram(string computerName, string installerPath, string arguments = "")
    {
        var host = NormalizeHost(computerName);
        var output = InvokeRemotePowerShell(host, InstallProgramScript, installerPath, arguments);
        return string.Join(Environment.NewLine, output.Select(o => o.BaseObject?.ToString()).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    // PowerShell scripts for cache management and program install/uninstall
    private const string ClearClientCacheScript = """
        $ErrorActionPreference = 'Stop'
        try {
            $cachePath = Join-Path $env:windir 'ccmcache'
            if (-not (Test-Path -LiteralPath $cachePath)) {
                $cachePath = Join-Path $env:windir 'CCM\Cache'
            }
            if (Test-Path -LiteralPath $cachePath) {
                Get-ChildItem -LiteralPath $cachePath -Recurse -Force -ErrorAction SilentlyContinue |
                    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
                'CCM cache cleared successfully.'
            }
            else {
                'CCM cache folder not found.'
            }
        } catch {
            'Failed to clear CCM cache: ' + $_.Exception.Message
        }
        """;

    private const string UninstallProgramScript = """
        param([string]$ProgramName)
        $ErrorActionPreference = 'Stop'
        try {
            $app = Get-WmiObject -Class Win32_Product -Filter "Name = '$ProgramName'" -ErrorAction Stop
            if ($null -eq $app) {
                "Program '$ProgramName' not found in installed software."
            }
            else {
                $result = $app.Uninstall()
                if ($result.ReturnValue -eq 0) {
                    "Program '$ProgramName' uninstalled successfully."
                }
                else {
                    "Failed to uninstall '$ProgramName'. Return code: $($result.ReturnValue)"
                }
            }
        } catch {
            "Failed to uninstall '$ProgramName': " + $_.Exception.Message
        }
        """;

    private const string InstallProgramScript = """
        param([string]$InstallerPath, [string]$Arguments)
        $ErrorActionPreference = 'Stop'
        try {
            if (-not (Test-Path -LiteralPath $InstallerPath)) {
                "Installer not found at: $InstallerPath"
            }
            else {
                $process = Start-Process -FilePath $InstallerPath -ArgumentList $Arguments -Wait -PassThru -ErrorAction Stop
                if ($process.ExitCode -eq 0) {
                    "Program installed successfully."
                }
                else {
                    "Program installation completed with exit code: $($process.ExitCode)"
                }
            }
        } catch {
            "Failed to install program: " + $_.Exception.Message
        }
        """;
}
