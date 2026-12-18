using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CSLittleHelper;

/// <summary>One error or warning line extracted from a Configuration Manager log.</summary>
internal sealed record LogBriefIssue(
    string LogName,
    string Time,
    string Component,
    string Severity,
    string Message);

/// <summary>A repeated issue collapsed into one row with its latest timestamp and count.</summary>
internal sealed record LogIssueGroup(
    string LogName,
    string Severity,
    string LastSeen,
    string Component,
    string Message,
    int Count);

/// <summary>
/// Groups duplicate log errors/warnings and builds the AI-ready troubleshooting brief.
/// Pure formatting/parsing so it can be unit tested without a remote session.
/// </summary>
internal sealed class LogBriefReport
{
    private static readonly Regex LogLinePattern = new(
        "^<!\\[LOG\\[(?<message>.*?)\\]LOG\\]!><time=\"(?<time>[^\"]*)\" date=\"(?<date>[^\"]*)\" component=\"(?<component>[^\"]*)\"",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex TypePattern = new(
        "\\btype=\"(?<type>[0-9]+)\"",
        RegexOptions.Compiled);

    private static readonly Regex ErrorWordPattern = new(
        "(?i)(error|fail|fatal|exception)",
        RegexOptions.Compiled);

    public LogBriefReport(
        string computer,
        string connection,
        DateTimeOffset collectedAt,
        IReadOnlyList<LogBriefIssue> rawIssues,
        IReadOnlyList<LogIssueGroup> groups)
    {
        Computer = computer;
        Connection = connection;
        CollectedAt = collectedAt;
        RawIssueCount = rawIssues.Count;
        Groups = groups;
    }

    public string Computer { get; }

    public string Connection { get; }

    public DateTimeOffset CollectedAt { get; }

    /// <summary>Number of raw error/warning lines found before duplicate collapsing.</summary>
    public int RawIssueCount { get; }

    /// <summary>Collapsed issues, errors first and then newest first within each log.</summary>
    public IReadOnlyList<LogIssueGroup> Groups { get; }

    public int UniqueCount => Groups.Count;

    public int ErrorCount => Groups.Count(group => group.Severity == "ERROR");

    public int WarningCount => Groups.Count(group => group.Severity == "WARNING");

    public int CollapsedDuplicateCount => Math.Max(0, RawIssueCount - Groups.Count);

    public int LogCount => Groups.Select(group => group.LogName).Distinct(StringComparer.OrdinalIgnoreCase).Count();

    /// <summary>Groups raw issues by log and message, keeping the latest timestamp and count.</summary>
    public static LogBriefReport Build(
        string computer,
        string connection,
        DateTimeOffset collectedAt,
        IReadOnlyList<LogBriefIssue> rawIssues)
    {
        var groups = rawIssues
            .GroupBy(issue => (Log: issue.LogName.ToUpperInvariant(), Message: Collapse(issue.Message)), TupleComparer.Instance)
            .Select(group =>
            {
                var ordered = group
                    .OrderByDescending(issue => issue.Time, StringComparer.Ordinal)
                    .ThenByDescending(issue => issue.Severity, StringComparer.Ordinal)
                    .ToList();
                var latest = ordered[0];
                var severity = group.Any(issue => issue.Severity == "ERROR") ? "ERROR" : "WARNING";
                return new LogIssueGroup(
                    latest.LogName,
                    severity,
                    latest.Time,
                    latest.Component,
                    latest.Message,
                    group.Count());
            })
            .OrderBy(group => group.Severity == "ERROR" ? 0 : 1)
            .ThenBy(group => group.LogName, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(group => group.LastSeen, StringComparer.Ordinal)
            .ToList();

        return new LogBriefReport(computer, connection, collectedAt, rawIssues, groups);
    }

    /// <summary>
    /// Parses one raw CCM log line (<c>&lt;![LOG[...]LOG]!&gt;...</c>). Lines that do not
    /// match the CCM format are kept as-is so unusual log formats still reach the brief.
    /// </summary>
    public static LogBriefIssue ParseIssue(string logName, string rawLine)
    {
        var line = (rawLine ?? string.Empty).TrimEnd('\r', '\n');
        var name = (logName ?? string.Empty).Trim();
        var match = LogLinePattern.Match(line);
        if (!match.Success)
        {
            return new LogBriefIssue(name, string.Empty, string.Empty, InferSeverity(line, null), line.Trim());
        }

        var message = match.Groups["message"].Value.Trim();
        var date = NormalizeLogDate(match.Groups["date"].Value);
        var time = match.Groups["time"].Value;
        if (time.Length > 8)
        {
            time = time[..8];
        }

        var stamp = date.Length > 0 && time.Length > 0 ? $"{date} {time}" : date.Length > 0 ? date : time;
        var component = match.Groups["component"].Value.Trim();
        int? type = null;
        var typeMatch = TypePattern.Match(line);
        if (typeMatch.Success && int.TryParse(typeMatch.Groups["type"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedType))
        {
            type = parsedType;
        }

        return new LogBriefIssue(name, stamp, component, InferSeverity(message, type), message);
    }

    /// <summary>Groups collapsed issues by log and severity for the page grid and report.</summary>
    public static IReadOnlyList<LogIssueGroup> Filter(IReadOnlyList<LogIssueGroup> groups, string? filter)
    {
        var term = filter?.Trim();
        if (string.IsNullOrEmpty(term))
        {
            return groups;
        }

        return groups
            .Where(group =>
                group.LogName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                group.Severity.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                group.Component.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                group.Message.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                group.LastSeen.Contains(term, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>Plain-text brief for pasting into a ticket or an email.</summary>
    public string BuildTextReport()
    {
        var builder = new StringBuilder();
        builder.AppendLine("CS LITTLE HELPER - LOG BRIEF");
        builder.AppendLine($"Computer   : {Computer}");
        builder.AppendLine($"Connection : {Connection}");
        builder.AppendLine($"Collected  : {CollectedAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}");
        builder.AppendLine($"Summary    : {UniqueCount} unique issue(s) from {LogCount} log(s) - {ErrorCount} error(s), {WarningCount} warning(s); {RawIssueCount} raw line(s), {CollapsedDuplicateCount} duplicate(s) collapsed.");
        builder.AppendLine();

        if (Groups.Count == 0)
        {
            builder.AppendLine("No errors or warnings were found in the scanned log tails.");
            return builder.ToString();
        }

        foreach (var log in Groups
            .GroupBy(group => group.LogName)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            builder.AppendLine($"=== {log.Key} ({log.Count()} unique issue(s)) ===");
            foreach (var issue in log
                .OrderBy(group => group.Severity == "ERROR" ? 0 : 1)
                .ThenByDescending(group => group.LastSeen, StringComparer.Ordinal))
            {
                builder.AppendLine(FormatIssue(issue));
            }

            builder.AppendLine();
        }

        return builder.ToString();
    }

    /// <summary>Builds a ready-to-paste prompt for an AI assistant.</summary>
    public string BuildAiBrief()
    {
        var builder = new StringBuilder();
        builder.AppendLine("You are a senior Windows and Configuration Manager support engineer. Below is a log brief collected from one PC.");
        builder.AppendLine("Identify the most likely root cause(s), cite the log lines that support your conclusion, and give exact PowerShell or Configuration Manager steps to verify and fix the problem. Repeated lines are collapsed as xN with the latest timestamp; prioritize ERROR lines.");
        builder.AppendLine();
        builder.Append(BuildTextReport());
        return builder.ToString();
    }

    /// <summary>One compact issue line for the copied brief and ticket text.</summary>
    public static string FormatIssue(LogIssueGroup issue)
    {
        var count = issue.Count > 1 ? $" x{issue.Count}" : string.Empty;
        var stamp = issue.LastSeen.Length > 0 ? $"{issue.LastSeen} " : string.Empty;
        var component = issue.Component.Length > 0 ? $"[{issue.Component}] " : string.Empty;
        return $"[{issue.Severity}] {stamp}{component}{issue.Message}{count}";
    }

    private static string InferSeverity(string text, int? type)
    {
        if (type == 3)
        {
            return "ERROR";
        }

        if (type == 2)
        {
            return "WARNING";
        }

        return ErrorWordPattern.IsMatch(text ?? string.Empty) ? "ERROR" : "WARNING";
    }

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

    private static string Collapse(string text) =>
        Regex.Replace(text ?? string.Empty, @"\s+", " ").Trim();

    private sealed class TupleComparer : IEqualityComparer<(string Log, string Message)>
    {
        public static readonly TupleComparer Instance = new();

        public bool Equals((string Log, string Message) x, (string Log, string Message) y) =>
            string.Equals(x.Log, y.Log, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Message, y.Message, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Log, string Message) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Log),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Message));
    }
}
