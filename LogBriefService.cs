using System.Diagnostics;
using System.Globalization;

namespace CSLittleHelper;

/// <summary>One completed log brief scan: the collapsed report, how many logs were read and how long it took.</summary>
internal sealed record LogBriefScanResult(LogBriefReport Report, int ScannedLogCount, TimeSpan Duration)
{
    public string BuildSummary()
    {
        if (Report.UniqueCount == 0)
        {
            return $"No errors or warnings found in {ScannedLogCount} scanned log(s)";
        }

        var scanned = ScannedLogCount > 0
            ? $"{Report.LogCount} of {ScannedLogCount} scanned log(s)"
            : $"{Report.LogCount} log(s)";
        return $"{Report.ErrorCount} error(s), {Report.WarningCount} warning(s) — {Report.UniqueCount} unique issue(s) from {scanned} ({Report.RawIssueCount} raw lines, {Report.CollapsedDuplicateCount} duplicates collapsed)";
    }
}

/// <summary>
/// Read-only log brief: scans the tails of the key Configuration Manager client logs
/// for errors and warnings in one remote call, then collapses repeated lines and lets
/// the page show or copy an AI-ready brief.
/// </summary>
internal sealed class LogBriefService
{
    public const int DefaultScanLines = 1500;
    public const int DefaultMaxLinesPerLog = 400;

    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;

    public LogBriefService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = string.IsNullOrWhiteSpace(computerName)
            ? throw new ArgumentException("A computer name is required.", nameof(computerName))
            : computerName.Trim();
    }

    /// <summary>Parses raw remote log lines into brief issues, skipping empty markers.</summary>
    public static IReadOnlyList<LogBriefIssue> ParseLines(IReadOnlyList<ClientLogExcerpt> excerpts)
    {
        var issues = new List<LogBriefIssue>();
        foreach (var excerpt in excerpts)
        {
            foreach (var line in excerpt.Lines)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    issues.Add(LogBriefReport.ParseIssue(excerpt.LogName, line));
                }
            }
        }

        return issues;
    }

    public LogBriefScanResult Run(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var target = _computerName.TrimEnd('.');
        var client = new ConfigMgrClientService(_connection);

        progress?.Report("Scanning client logs for errors and warnings…");
        ct.ThrowIfCancellationRequested();
        var excerpts = client.ReadLogBriefLines(target, DefaultScanLines, DefaultMaxLinesPerLog);
        ct.ThrowIfCancellationRequested();

        progress?.Report("Grouping repeated issues…");
        var issues = ParseLines(excerpts);
        var report = LogBriefReport.Build(target, _connection.Description, DateTimeOffset.Now, issues);
        stopwatch.Stop();
        return new LogBriefScanResult(report, excerpts.Count, stopwatch.Elapsed);
    }
}
