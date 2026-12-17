using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;

namespace CSLittleHelper;

internal enum ReadinessStatus
{
    Pass,
    Warning,
    Blocker,
}

internal sealed record ReadinessCheck(
    string Category,
    string Check,
    ReadinessStatus Status,
    string Detail,
    string Fix);

internal sealed record ReadinessReport(
    string ComputerName,
    string Connection,
    DateTimeOffset CheckedAt,
    IReadOnlyList<ReadinessCheck> Checks,
    TimeSpan Duration)
{
    public int Passed => Checks.Count(check => check.Status == ReadinessStatus.Pass);

    public int Warnings => Checks.Count(check => check.Status == ReadinessStatus.Warning);

    public int Blockers => Checks.Count(check => check.Status == ReadinessStatus.Blocker);

    public bool Ready => Blockers == 0;

    public static string StatusLabel(ReadinessStatus status) => status switch
    {
        ReadinessStatus.Pass => "READY",
        ReadinessStatus.Warning => "WARNING",
        _ => "BLOCKER",
    };

    /// <summary>Plain-text report for pasting into a ticket or an email.</summary>
    public string BuildTextReport()
    {
        var builder = new StringBuilder();
        builder.AppendLine("CS LITTLE HELPER - WINRM READINESS");
        builder.AppendLine($"Computer   : {ComputerName}");
        builder.AppendLine($"Connection : {Connection}");
        builder.AppendLine($"Checked    : {CheckedAt:yyyy-MM-dd HH:mm:ss zzz}");
        builder.AppendLine($"Result     : {(Ready ? "READY" : "NOT READY")} - {Blockers} blocker(s), {Warnings} warning(s), {Passed} passed in {Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");
        builder.AppendLine();

        foreach (var check in Checks)
        {
            builder.AppendLine($"[{StatusLabel(check.Status)}] {check.Category} / {check.Check}");
            builder.AppendLine($"    {check.Detail}");
            if (!string.IsNullOrWhiteSpace(check.Fix))
            {
                builder.AppendLine($"    Fix: {check.Fix}");
            }
        }

        return builder.ToString();
    }
}

/// <summary>
/// Read-only preflight that explains what blocks remote support work on a target:
/// DNS, ICMP, WinRM/RPC/SMB/RDP ports, the PowerShell session and account rights,
/// clock skew, CIM/WMI namespaces and the WinRM/CcmExec services. Every check is
/// best-effort, so one failing probe still produces the rest of the report.
/// </summary>
internal sealed class WinRmReadinessService
{
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(5);
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;

    public WinRmReadinessService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = string.IsNullOrWhiteSpace(computerName)
            ? throw new ArgumentException("A computer name is required.", nameof(computerName))
            : computerName.Trim();
    }

    public async Task<ReadinessReport> RunAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var checks = new List<ReadinessCheck>();
        var stopwatch = Stopwatch.StartNew();
        var target = _computerName.TrimEnd('.');
        var port = _connection.Port;
        var portLabel = _connection.UseSsl ? "HTTPS" : "HTTP";

        using var network = new NetworkDiagnosticsService(_connection, target);
        var client = new ConfigMgrClientService(_connection);

        // ---- Network ----------------------------------------------------------
        progress?.Report("Resolving the computer name…");
        ct.ThrowIfCancellationRequested();
        var dns = await network.DnsLookupAsync(ct);
        if (dns.Success)
        {
            var addresses = dns.Addresses.Count > 0
                ? string.Join(", ", dns.Addresses.Take(3))
                : dns.HostName ?? target;
            checks.Add(new ReadinessCheck("Network", "DNS resolution", ReadinessStatus.Pass,
                $"{target} resolves to {addresses}.", string.Empty));
        }
        else
        {
            var reason = string.IsNullOrWhiteSpace(dns.Error) ? "the name did not resolve" : Collapse(dns.Error);
            checks.Add(new ReadinessCheck("Network", "DNS resolution", ReadinessStatus.Blocker,
                $"The target name could not be resolved: {reason}.",
                "Check the computer name and its DNS record (A/AAAA). If DNS is correct, try the IP address in Connection settings."));
        }

        progress?.Report("Pinging the target…");
        ct.ThrowIfCancellationRequested();
        checks.Add(await ProbePingAsync(target, ct));

        // ---- TCP ports --------------------------------------------------------
        progress?.Report($"Testing the WinRM port {port}…");
        ct.ThrowIfCancellationRequested();
        var winrmPort = await network.TestPortAsync(port, 4000, ct);
        if (winrmPort.Success)
        {
            checks.Add(new ReadinessCheck("Ports", $"WinRM {portLabel} (TCP {port})", ReadinessStatus.Pass,
                $"TCP {port} accepts connections ({portLabel}).", string.Empty));
        }
        else
        {
            var reason = string.IsNullOrWhiteSpace(winrmPort.Error) ? string.Empty : $" ({Collapse(winrmPort.Error)})";
            checks.Add(new ReadinessCheck("Ports", $"WinRM {portLabel} (TCP {port})", ReadinessStatus.Blocker,
                $"TCP {port} did not accept a connection within 4 seconds{reason}.",
                $"Allow TCP {port} ({portLabel}) in the target's firewall and verify the WinRM listener exists: winrm enumerate winrm/config/listener."));

            var alternatePort = _connection.UseSsl ? 5985 : 5986;
            var alternateLabel = _connection.UseSsl ? "HTTP" : "HTTPS";
            var alternate = await network.TestPortAsync(alternatePort, 2000, ct);
            if (alternate.Success)
            {
                checks.Add(new ReadinessCheck("Ports", $"Alternate WinRM port (TCP {alternatePort})", ReadinessStatus.Warning,
                    $"TCP {alternatePort} ({alternateLabel}) accepts connections, but this connection is configured for TCP {port} ({portLabel}).",
                    $"Open Connection settings and switch to WinRM {alternateLabel} on port {alternatePort}, or enable the listener on port {port}."));
            }
        }

        progress?.Report("Testing RPC, SMB and RDP ports…");
        var extraPorts = new (int Port, string Name, string Impact, string Fix)[]
        {
            (135, "RPC (TCP 135)",
                "Remote WMI/DCOM, Computer Management, Event Viewer and service control need RPC 135 plus dynamic RPC ports.",
                "Allow TCP 135 and the dynamic RPC range in the firewall, or use the WinRM-based pages instead."),
            (445, "SMB (TCP 445)",
                "Remote registry, remote file browsing and UNC shares (C$, CCM$) need SMB 445.",
                "Allow TCP 445 in the target's firewall (File and Printer Sharing rules)."),
            (3389, "Remote Desktop (TCP 3389)",
                "The Remote Desktop launcher will not connect while TCP 3389 is closed.",
                "Enable Remote Desktop on the target and allow TCP 3389 in the firewall."),
        };

        foreach (var (extraPort, name, impact, fix) in extraPorts)
        {
            ct.ThrowIfCancellationRequested();
            var result = await network.TestPortAsync(extraPort, 3000, ct);
            if (result.Success)
            {
                checks.Add(new ReadinessCheck("Ports", name, ReadinessStatus.Pass,
                    $"TCP {extraPort} accepts connections.", string.Empty));
            }
            else
            {
                checks.Add(new ReadinessCheck("Ports", name, ReadinessStatus.Warning,
                    $"TCP {extraPort} did not answer within 3 seconds. {impact}", fix));
            }
        }

        // ---- Remote PowerShell session ---------------------------------------
        progress?.Report("Opening a remote PowerShell session…");
        ct.ThrowIfCancellationRequested();
        RemoteSessionProbe? session = null;
        var sessionFailure = string.Empty;
        try
        {
            session = await Task.Run(() => client.ProbeRemoteSession(target), ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            sessionFailure = DescribeRemoteFailure(ex.Message,
                $"WinRM did not answer on TCP {port}. The target may be offline, WinRM may be stopped, or the firewall may block the port.");
        }

        if (session is null)
        {
            checks.Add(new ReadinessCheck("Session", "PowerShell over WinRM", ReadinessStatus.Blocker,
                $"A remote PowerShell session could not be opened: {sessionFailure}",
                $"Verify WinRM is enabled on the target (Enable-PSRemoting -Force), the account is in 'Remote Management Users' (Administrators for admin actions), and TCP {port} is allowed. For HTTPS, confirm the certificate matches the computer name."));
        }
        else
        {
            var identity = string.IsNullOrWhiteSpace(session.ComputerName) ? target : session.ComputerName;
            var version = string.IsNullOrWhiteSpace(session.PowerShellVersion) ? string.Empty : $" (PowerShell {session.PowerShellVersion})";
            checks.Add(new ReadinessCheck("Session", "PowerShell over WinRM", ReadinessStatus.Pass,
                $"Session opened on {identity} as {session.UserName}{version}.", string.Empty));

            checks.Add(EvaluateAdministrator(session.UserName, session.IsAdministrator, identity));

            if (DateTimeOffset.TryParse(session.LocalTime, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var targetTime))
            {
                checks.Add(EvaluateClockSkew(targetTime, DateTimeOffset.Now));
            }
        }

        // ---- CIM / WMI --------------------------------------------------------
        progress?.Report("Testing CIM / WMI access…");
        ct.ThrowIfCancellationRequested();
        CimAccessProbe? cim = null;
        var cimFailure = string.Empty;
        try
        {
            cim = await Task.Run(() => client.ProbeCimAccess(target), ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            cimFailure = DescribeRemoteFailure(ex.Message, "The CIM session could not be opened.");
        }

        if (cim is null)
        {
            checks.Add(new ReadinessCheck("CIM / WMI", "CIM session", ReadinessStatus.Blocker,
                cimFailure,
                "Verify the account can connect over WinRM and the Windows Management Instrumentation service is running on the target."));
        }
        else
        {
            if (cim.OperatingSystemOk)
            {
                checks.Add(new ReadinessCheck("CIM / WMI", "Operating system (root\\cimv2)", ReadinessStatus.Pass,
                    cim.OperatingSystem, string.Empty));
            }
            else
            {
                checks.Add(new ReadinessCheck("CIM / WMI", "Operating system (root\\cimv2)", ReadinessStatus.Blocker,
                    cim.OperatingSystemError,
                    "Verify the account can read root\\cimv2 over WinRM and the Windows Management Instrumentation service is running."));
            }

            if (cim.ConfigMgrOk)
            {
                checks.Add(new ReadinessCheck("CIM / WMI", "Configuration Manager (root\\ccm)", ReadinessStatus.Pass,
                    $"Namespace reachable; assigned site {cim.AssignedSite}.", string.Empty));
            }
            else
            {
                checks.Add(new ReadinessCheck("CIM / WMI", "Configuration Manager (root\\ccm)", ReadinessStatus.Blocker,
                    cim.ConfigMgrError,
                    "The Configuration Manager client may be missing or its WMI provider is not registered. Reinstall it from the Client agent page."));
            }

            checks.Add(EvaluateWinRmService(cim));
            checks.Add(EvaluateCcmExecService(cim));
        }

        stopwatch.Stop();
        progress?.Report("Readiness checks complete.");
        return new ReadinessReport(target, _connection.Description, DateTimeOffset.Now, checks, stopwatch.Elapsed);
    }

    internal static ReadinessCheck EvaluateAdministrator(string userName, bool isAdministrator, string computerName)
    {
        var account = string.IsNullOrWhiteSpace(userName) ? "The signed-in account" : userName;
        return isAdministrator
            ? new ReadinessCheck("Session", "Administrator rights", ReadinessStatus.Pass,
                $"{account} is a member of the local Administrators group on {computerName}.", string.Empty)
            : new ReadinessCheck("Session", "Administrator rights", ReadinessStatus.Warning,
                $"{account} is not a local administrator on {computerName}.",
                "Use Connection settings to sign in with an admin account for policy cycles, service control, cache, registry and software actions. Read-only queries may still work.");
    }

    internal static ReadinessCheck EvaluateClockSkew(DateTimeOffset targetTime, DateTimeOffset localTime)
    {
        var skew = targetTime - localTime;
        var magnitude = skew.Duration();
        if (magnitude <= ClockTolerance)
        {
            var within = magnitude.TotalSeconds < 1
                ? "1 second"
                : $"{magnitude.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} seconds";
            return new ReadinessCheck("Session", "Clock skew", ReadinessStatus.Pass,
                $"The target clock is within {within} of this PC.", string.Empty);
        }

        var direction = skew > TimeSpan.Zero ? "ahead of" : "behind";
        return new ReadinessCheck("Session", "Clock skew", ReadinessStatus.Warning,
            $"The target clock is {FormatSkew(magnitude)} {direction} this PC.",
            "Sync time on the target (w32tm /resync or check the domain time source); Kerberos/Negotiate sign-in fails above 5 minutes of skew.");
    }

    internal static ReadinessCheck EvaluateWinRmService(CimAccessProbe cim)
    {
        if (!cim.WinRmServiceOk)
        {
            return new ReadinessCheck("Services", "WinRM service", ReadinessStatus.Warning,
                $"Could not read the WinRM service state: {cim.WinRmServiceError}",
                "Verify Win32_Service can be queried in root\\cimv2 on the target.");
        }

        if (string.Equals(cim.WinRmServiceState, "Running", StringComparison.OrdinalIgnoreCase))
        {
            return new ReadinessCheck("Services", "WinRM service", ReadinessStatus.Pass,
                $"WinRM service is Running ({cim.WinRmStartMode}).", string.Empty);
        }

        return new ReadinessCheck("Services", "WinRM service", ReadinessStatus.Blocker,
            $"WinRM service is {cim.WinRmServiceState} ({cim.WinRmStartMode}).",
            "Set the WinRM service to start automatically on the target: Set-Service WinRM -StartupType Automatic; Start-Service WinRM.");
    }

    internal static ReadinessCheck EvaluateCcmExecService(CimAccessProbe cim)
    {
        if (!cim.CcmExecServiceOk)
        {
            return new ReadinessCheck("Services", "CcmExec service", ReadinessStatus.Warning,
                $"Could not read the CcmExec service state: {cim.CcmExecServiceError}",
                "Verify Win32_Service can be queried in root\\cimv2 on the target.");
        }

        if (string.Equals(cim.CcmExecServiceState, "Running", StringComparison.OrdinalIgnoreCase))
        {
            return new ReadinessCheck("Services", "CcmExec service", ReadinessStatus.Pass,
                $"CcmExec service is Running ({cim.CcmExecStartMode}).", string.Empty);
        }

        return new ReadinessCheck("Services", "CcmExec service", ReadinessStatus.Warning,
            $"CcmExec service is {cim.CcmExecServiceState} ({cim.CcmExecStartMode}).",
            "Start the SMS Agent Host (CcmExec) service on the target or repair the client from the Client agent page.");
    }

    private static async Task<ReadinessCheck> ProbePingAsync(string target, CancellationToken ct)
    {
        try
        {
            using var pinger = new Ping();
            ct.ThrowIfCancellationRequested();
            var reply = await pinger.SendPingAsync(target, 2000);
            if (reply.Status == IPStatus.Success)
            {
                return new ReadinessCheck("Network", "ICMP ping", ReadinessStatus.Pass,
                    $"Reply from {reply.Address} in {reply.RoundtripTime} ms.", string.Empty);
            }

            return new ReadinessCheck("Network", "ICMP ping", ReadinessStatus.Warning,
                $"No usable ping reply ({reply.Status}).",
                "ICMP echo is often blocked by the firewall and does not block WinRM by itself; rely on the TCP port checks.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new ReadinessCheck("Network", "ICMP ping", ReadinessStatus.Warning,
                $"Ping could not be sent: {Shorten(Collapse(ex.Message), 200)}",
                "ICMP echo is often blocked by the firewall and does not block WinRM by itself; rely on the TCP port checks.");
        }
    }

    private static string DescribeRemoteFailure(string message, string unreachableHint)
    {
        var text = Collapse(message);
        if (text.Contains("access is denied", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("access denied", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("0x80070005", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("unauthorized", StringComparison.OrdinalIgnoreCase))
        {
            return "Access denied. Verify the account's remote WinRM permissions and that it is in 'Remote Management Users' or Administrators.";
        }

        if (text.Contains("cannot complete the operation", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("timed out", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("refused", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("cannot connect", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("no such host", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("0x8007274c", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("0x800706ba", StringComparison.OrdinalIgnoreCase))
        {
            return unreachableHint;
        }

        return Shorten(text, 320);
    }

    private static string FormatSkew(TimeSpan magnitude) =>
        magnitude.TotalMinutes >= 1
            ? $"{magnitude.TotalMinutes.ToString("0.#", CultureInfo.InvariantCulture)} min"
            : $"{magnitude.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s";

    private static string Collapse(string? text) =>
        Regex.Replace(text ?? string.Empty, @"\s+", " ").Trim();

    private static string Shorten(string text, int max) =>
        text.Length <= max ? text : text[..(max - 1)] + "…";
}
