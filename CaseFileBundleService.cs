using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CSLittleHelper;

/// <summary>Which optional sections a case file bundle should include.</summary>
internal sealed record CaseFileOptions(
    bool DeviceSnapshot = true,
    bool ClientHealth = true,
    bool InstalledSoftware = true,
    bool SoftwareDistribution = true,
    bool ClientSettings = true,
    bool ComplianceAndState = true,
    bool ClientLogs = true);

/// <summary>One row in the page's result list: a bundled file or a failed section.</summary>
internal sealed record CaseFileEntry(string Section, string FileName, int Rows, bool Ok, string Detail);

internal sealed record CaseFileBundleResult(
    string ZipPath,
    long ZipBytes,
    int FileCount,
    IReadOnlyList<CaseFileEntry> Entries,
    IReadOnlyList<string> Warnings,
    TimeSpan Duration);

/// <summary>A finished file ready to be written into the bundle archive.</summary>
internal sealed record CaseFileFile(string Section, string RelativePath, int Rows, string Content);

internal static class CaseFileCsv
{
    public static string Escape(string? value)
    {
        value ??= string.Empty;
        return value.IndexOfAny([',', '"', '\r', '\n']) < 0
            ? value
            : $"\"{value.Replace("\"", "\"\"")}\"";
    }

    public static string Build(IReadOnlyList<string> headers, IEnumerable<string?[]> rows)
    {
        var builder = new StringBuilder();
        builder.AppendLine(string.Join(',', headers.Select(Escape)));
        foreach (var row in rows)
        {
            builder.AppendLine(string.Join(',', row.Select(Escape)));
        }

        return builder.ToString();
    }
}

/// <summary>Writes the collected files to a zip with UTF-8 (BOM) entries.</summary>
internal static class CaseFileArchive
{
    public static void WriteZip(string zipPath, string rootDirectoryName, IReadOnlyList<CaseFileFile> files)
    {
        using var stream = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var file in files)
        {
            var entryName = $"{rootDirectoryName}/{file.RelativePath.Replace('\\', '/')}";
            var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            writer.Write(file.Content);
        }
    }
}

/// <summary>
/// Builds a support case file for the selected computer: device snapshot, client info,
/// health, software inventory, software distribution, client settings, compliance/state
/// and key client logs, bundled into one zip. Every section is read-only and best-effort,
/// so one unreachable provider produces a warning row instead of losing the whole bundle.
/// </summary>
internal sealed class CaseFileBundleService(ConfigMgrClientService client)
{
    /// <summary>Client logs captured in full tail form. Missing logs are skipped.</summary>
    public static readonly string[] KeyLogs =
    [
        "CcmExec.log",
        "PolicyAgent.log",
        "PolicyEvaluator.log",
        "AppDiscovery.log",
        "AppEnforce.log",
        "AppGroupEvaluation.log",
        "CAS.log",
        "ContentTransferManager.log",
        "DataTransferService.log",
        "UpdatesDeployment.log",
        "WUAHandler.log",
        "ScanAgent.log",
        "StateMessage.log",
        "InventoryAgent.log",
        "InventoryProvider.log",
        "dcmagent.log",
        "CIAgent.log",
        "ExecMgr.log",
        "LocationServices.log",
        "ClientIDManagerStartup.log",
        "ccmsetup.log",
    ];

    private const int LogTailLines = 1000;
    private const int ExcerptScanLines = 500;
    private const int ExcerptLinesPerLog = 40;

    public CaseFileBundleResult Create(
        string computerName,
        CaseFileOptions options,
        string outputDirectory,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(computerName))
        {
            throw new ArgumentException("A computer name is required.", nameof(computerName));
        }

        var host = computerName.Trim().TrimEnd('.');
        var started = Environment.TickCount64;
        var collectedAt = DateTimeOffset.Now;
        var files = new List<CaseFileFile>();
        var entries = new List<CaseFileEntry>();
        var warnings = new List<string>();

        void Report(string message) => progress?.Report(message);

        void AddFile(string section, string relativePath, int rows, string content, string? detail = null)
        {
            files.Add(new CaseFileFile(section, relativePath, rows, content));
            entries.Add(new CaseFileEntry(section, relativePath, rows, true, detail ?? (rows > 0 ? $"{rows} row(s)" : "No rows")));
        }

        void AddFailure(string section, Exception exception)
        {
            var message = exception.Message;
            entries.Add(new CaseFileEntry(section, "—", 0, false, message));
            warnings.Add($"{section}: {message}");
        }

        void CheckCancelled() => ct.ThrowIfCancellationRequested();

        // ---- Device snapshot ----
        if (options.DeviceSnapshot)
        {
            CheckCancelled();
            Report("Reading device snapshot…");
            try
            {
                var snapshot = client.ReadDeviceSnapshot(host);
                AddFile("Device snapshot", "device-info.csv", snapshot.Count,
                    CaseFileCsv.Build(["Field", "Value"], snapshot.Select(entry => new string?[] { entry.Field, entry.Value })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Device snapshot", ex);
            }
        }

        // ---- Client info (always included) ----
        CheckCancelled();
        Report("Reading client info…");
        try
        {
            var info = client.ReadClient(host);
            string?[][] rows =
            [
                ["Computer", info.ComputerName],
                ["ConfigMgr service (CcmExec)", info.ServiceState],
                ["Service start mode", info.ServiceStartMode],
                ["Client version", info.ClientVersion],
                ["Assigned site", info.AssignedSite],
                ["Automatic site assignment", info.AutomaticSiteAssignment],
                ["Notes", info.StatusDetails],
            ];
            AddFile("Client info", "client-info.csv", rows.Length, CaseFileCsv.Build(["Field", "Value"], rows));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AddFailure("Client info", ex);
        }

        // ---- Client health ----
        if (options.ClientHealth)
        {
            CheckCancelled();
            Report("Reading client health…");
            try
            {
                var health = client.ReadClientHealth(host);
                AddFile("Client health", "client-health.csv", health.Count,
                    CaseFileCsv.Build(["Field", "Value"], health.Select(entry => new string?[] { entry.Field, entry.Value })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Client health", ex);
            }
        }

        // ---- Installed software ----
        if (options.InstalledSoftware)
        {
            CheckCancelled();
            Report("Reading installed software…");
            try
            {
                var software = client.ReadInstalledSoftware(host);
                AddFile("Installed software", "installed-software.csv", software.Count,
                    CaseFileCsv.Build(
                        ["Name", "Version", "Publisher", "InstallDate", "Architecture"],
                        software.Select(item => new string?[] { item.Name, item.Version, item.Publisher, item.InstallDate, item.Architecture })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Installed software", ex);
            }
        }

        // ---- Software distribution ----
        if (options.SoftwareDistribution)
        {
            CheckCancelled();
            Report("Reading applications…");
            try
            {
                var applications = client.ReadApplications(host);
                AddFile("Software distribution", "applications.csv", applications.Count,
                    CaseFileCsv.Build(
                        ["Name", "Id", "Revision", "InstallState", "ApplicabilityState", "ResolvedState", "AllowedActions",
                         "InProgressActions", "LastEvaluation", "LastInstall", "MachineTarget", "EnforcePreference", "DeploymentReport"],
                        applications.Select(app => new string?[]
                        {
                            app.Name, app.Id, app.Revision, app.InstallState, app.ApplicabilityState, app.ResolvedState,
                            app.AllowedActions, app.InProgressActions, app.LastEvaluation, app.LastInstall,
                            app.MachineTarget, app.EnforcePreference, app.DeploymentReport,
                        })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Applications", ex);
            }

            CheckCancelled();
            Report("Reading deployments…");
            try
            {
                var deployments = client.ReadDeployments(host);
                AddFile("Software distribution", "deployments.csv", deployments.Count,
                    CaseFileCsv.Build(
                        ["AdvertisementId", "PackageId", "ProgramId", "Name", "Manufacturer", "Version", "CommandLine",
                         "Mandatory", "ActiveTime", "ExpirationTime", "UserLogonRequirement"],
                        deployments.Select(dep => new string?[]
                        {
                            dep.AdvertisementId, dep.PackageId, dep.ProgramId, dep.Name, dep.Manufacturer, dep.Version,
                            dep.CommandLine, dep.Mandatory, dep.ActiveTime, dep.ExpirationTime, dep.UserLogonRequirement,
                        })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Deployments", ex);
            }

            CheckCancelled();
            Report("Reading execution history…");
            try
            {
                var history = client.ReadExecutionHistory(host);
                AddFile("Software distribution", "execution-history.csv", history.Count,
                    CaseFileCsv.Build(
                        ["RunStartTime", "State", "ProgramId", "PackageId", "User", "ResultCode", "ResultReason"],
                        history.Select(item => new string?[]
                        {
                            item.RunStartTime, item.State, item.ProgramId, item.PackageId, item.User, item.ResultCode, item.ResultReason,
                        })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Execution history", ex);
            }
        }

        // ---- Client settings ----
        if (options.ClientSettings)
        {
            CheckCancelled();
            Report("Reading client components…");
            try
            {
                var components = client.ReadClientComponents(host);
                AddFile("Client settings", "client-components.csv", components.Count,
                    CaseFileCsv.Build(
                        ["Name", "DisplayName", "Version", "Enabled"],
                        components.Select(item => new string?[] { item.Name, item.DisplayName, item.Version, item.Enabled })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Client components", ex);
            }

            CheckCancelled();
            Report("Reading collection variables…");
            try
            {
                var variables = client.ReadCollectionVariables(host);
                AddFile("Client settings", "collection-variables.csv", variables.Count,
                    CaseFileCsv.Build(
                        ["Name", "Value", "Kind"],
                        variables.Select(item => new string?[] { item.Name, item.Value, item.IsSecret ? "Secret (masked)" : "Text" })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Collection variables", ex);
            }
        }

        // ---- Compliance and state ----
        if (options.ComplianceAndState)
        {
            CheckCancelled();
            Report("Reading compliance baselines…");
            try
            {
                var baselines = client.ReadComplianceBaselines(host);
                AddFile("Compliance & state", "compliance-baselines.csv", baselines.Count,
                    CaseFileCsv.Build(
                        ["DisplayName", "Name", "Version", "Compliance", "LastEvaluation", "Target"],
                        baselines.Select(item => new string?[] { item.DisplayName, item.Name, item.Version, item.Compliance, item.LastEvaluation, item.Target })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Compliance baselines", ex);
            }

            CheckCancelled();
            Report("Reading state messages…");
            try
            {
                var messages = client.ReadStateMessages(host);
                AddFile("Compliance & state", "state-messages.csv", messages.Count,
                    CaseFileCsv.Build(
                        ["Time", "TopicType", "StateId", "TopicId", "Details", "Sent"],
                        messages.Select(item => new string?[]
                        {
                            item.Time,
                            item.TopicType.ToString(CultureInfo.InvariantCulture),
                            item.StateId.ToString(CultureInfo.InvariantCulture),
                            item.TopicId,
                            item.Details,
                            item.Sent ? "Yes" : "No",
                        })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("State messages", ex);
            }
        }

        // ---- Client logs ----
        if (options.ClientLogs)
        {
            CheckCancelled();
            Report("Listing client logs…");
            try
            {
                var logList = client.ListClientLogs(host);
                AddFile("Client logs", "client-logs-index.csv", logList.Count,
                    CaseFileCsv.Build(
                        ["Name", "SizeBytes", "Size", "Modified"],
                        logList.Select(item => new string?[]
                        {
                            item.Name,
                            item.SizeBytes.ToString(CultureInfo.InvariantCulture),
                            item.SizeText,
                            item.ModifiedText,
                        })));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Client log list", ex);
            }

            CheckCancelled();
            Report("Scanning logs for errors and warnings…");
            try
            {
                var excerpts = client.ReadClientLogExcerpts(host, ExcerptScanLines, ExcerptLinesPerLog);
                var builder = new StringBuilder();
                builder.AppendLine($"Errors and warnings — last {ExcerptScanLines} lines of key client logs, up to {ExcerptLinesPerLog} lines per log");
                builder.AppendLine($"Generated {collectedAt:yyyy-MM-dd HH:mm:ss}");
                builder.AppendLine();
                var total = 0;
                foreach (var excerpt in excerpts)
                {
                    builder.AppendLine($"=== {excerpt.LogName} ({excerpt.Lines.Count} line(s)) ===");
                    foreach (var line in excerpt.Lines)
                    {
                        builder.AppendLine(line);
                    }
                    builder.AppendLine();
                    total += excerpt.Lines.Count;
                }

                if (excerpts.Count == 0)
                {
                    builder.AppendLine("No error or warning lines were found in the scanned logs.");
                }

                AddFile("Client logs", "errors-and-warnings.txt", total, builder.ToString(),
                    total > 0 ? $"{total} line(s) from {excerpts.Count} log(s)" : "No error or warning lines found");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Error and warning digest", ex);
            }

            CheckCancelled();
            Report("Collecting key client logs…");
            try
            {
                var tails = client.ReadClientLogFiles(host, KeyLogs, LogTailLines);
                foreach (var tail in tails)
                {
                    AddFile("Client logs", $"logs/{tail.LogName}", tail.Lines.Count,
                        string.Join(Environment.NewLine, tail.Lines),
                        tail.Lines.Count > 0 ? $"{tail.Lines.Count} line(s)" : "Empty log");
                }

                if (tails.Count == 0)
                {
                    entries.Add(new CaseFileEntry("Client logs", "logs/", 0, true, "No matching key logs were found on the target"));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AddFailure("Key client logs", ex);
            }
        }

        // ---- Summary (always included) ----
        var summary = new StringBuilder();
        summary.AppendLine("CS Little Helper — case file bundle");
        summary.AppendLine("===================================");
        summary.AppendLine($"Computer: {host}");
        summary.AppendLine($"Collected: {collectedAt:yyyy-MM-dd HH:mm:ss zzz}");
        summary.AppendLine($"Collected by: {Environment.UserName} on {Environment.MachineName}");
        summary.AppendLine($"Tool version: {typeof(CaseFileBundleService).Assembly.GetName().Version?.ToString() ?? "unknown"}");
        summary.AppendLine();
        summary.AppendLine("Sections requested:");
        summary.AppendLine("  - Client info (always included)");
        if (options.DeviceSnapshot) summary.AppendLine("  - Device snapshot");
        if (options.ClientHealth) summary.AppendLine("  - Client health");
        if (options.InstalledSoftware) summary.AppendLine("  - Installed software");
        if (options.SoftwareDistribution) summary.AppendLine("  - Software distribution");
        if (options.ClientSettings) summary.AppendLine("  - Client settings");
        if (options.ComplianceAndState) summary.AppendLine("  - Compliance & state");
        if (options.ClientLogs) summary.AppendLine("  - Client logs");
        summary.AppendLine();
        summary.AppendLine("Contents:");
        foreach (var entry in entries.Where(entry => entry.Ok))
        {
            summary.AppendLine($"  {entry.FileName}  —  {entry.Section}: {entry.Detail}");
        }

        if (warnings.Count > 0)
        {
            summary.AppendLine();
            summary.AppendLine("Warnings (sections that could not be read):");
            foreach (var warning in warnings)
            {
                summary.AppendLine($"  ! {warning}");
            }
        }

        summary.AppendLine();
        summary.AppendLine("Notes:");
        summary.AppendLine("  - Reading is read-only; nothing on the target was changed.");
        summary.AppendLine("  - Policy secrets and credential-like collection variables are masked at the source.");

        files.Insert(0, new CaseFileFile("Summary", "summary.txt", 0, summary.ToString()));
        entries.Insert(0, new CaseFileEntry("Summary", "summary.txt", 0, true, warnings.Count > 0 ? $"{warnings.Count} warning(s)" : "All sections collected"));

        // ---- Write the archive ----
        CheckCancelled();
        Report("Writing zip archive…");
        Directory.CreateDirectory(outputDirectory);
        var baseName = $"{SanitizeFilePart(host)}-casefile-{collectedAt:yyyyMMdd-HHmmss}";
        var zipPath = Path.Combine(outputDirectory, baseName + ".zip");
        var suffix = 2;
        while (File.Exists(zipPath))
        {
            zipPath = Path.Combine(outputDirectory, $"{baseName}-{suffix}.zip");
            suffix++;
        }

        var tempZip = zipPath + ".tmp";
        try
        {
            CaseFileArchive.WriteZip(tempZip, baseName, files);
            File.Move(tempZip, zipPath);
        }
        finally
        {
            if (File.Exists(tempZip))
            {
                File.Delete(tempZip);
            }
        }

        var duration = TimeSpan.FromMilliseconds(Environment.TickCount64 - started);
        return new CaseFileBundleResult(
            zipPath,
            new FileInfo(zipPath).Length,
            files.Count,
            entries,
            warnings,
            duration);
    }

    private static string SanitizeFilePart(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(invalid.Contains(character) || char.IsWhiteSpace(character) ? '_' : character);
        }

        var result = builder.ToString().Trim('_', '.');
        return result.Length == 0 ? "computer" : result;
    }
}
