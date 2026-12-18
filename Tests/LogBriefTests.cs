namespace CSLittleHelper.Tests;

public class LogBriefTests
{
    private const string ErrorLine = "<![LOG[GetAppGroupAssignment failed with (0x87d00215).]LOG]!><time=\"17:01:41.491-60\" date=\"12-17-2026\" component=\"CCMEXEC\" context=\"\" type=\"3\" thread=\"580\" file=\"agent.cpp:1894\">";
    private const string WarningLine = "<![LOG[Failed to read policy, will retry later.]LOG]!><time=\"08:15:02.100+60\" date=\"12-18-2026\" component=\"PolicyAgent\" context=\"\" type=\"2\" thread=\"12\" file=\"policy.cpp:9\">";

    [Fact]
    public void ParseIssue_CcmLine_UsesEmbeddedTypeAndNormalizesDate()
    {
        var error = LogBriefReport.ParseIssue("CcmExec.log", ErrorLine);
        error.LogName.Should().Be("CcmExec.log");
        error.Severity.Should().Be("ERROR");
        error.Time.Should().Be("2026-12-17 17:01:41");
        error.Component.Should().Be("CCMEXEC");
        error.Message.Should().Be("GetAppGroupAssignment failed with (0x87d00215).");

        var warning = LogBriefReport.ParseIssue("PolicyAgent.log", WarningLine);
        warning.Severity.Should().Be("WARNING");
        warning.Time.Should().Be("2026-12-18 08:15:02");
        warning.Component.Should().Be("PolicyAgent");
    }

    [Fact]
    public void ParseIssue_NonCcmLine_FallsBackToMessageWords()
    {
        var failure = LogBriefReport.ParseIssue("ccmsetup.log", "Install failed with code 5");
        failure.Severity.Should().Be("ERROR");
        failure.Time.Should().BeEmpty();
        failure.Component.Should().BeEmpty();
        failure.Message.Should().Be("Install failed with code 5");

        var warning = LogBriefReport.ParseIssue("ccmsetup.log", "Waiting for another installation");
        warning.Severity.Should().Be("WARNING");
    }

    [Fact]
    public void Build_CollapsesRepeatsPerLogAndKeepsSeverity()
    {
        var issues = new List<LogBriefIssue>
        {
            new("CcmExec.log", "2026-12-17 17:01:41", "CCMEXEC", "ERROR", "GetAppGroupAssignment failed with (0x87d00215)."),
            new("CcmExec.log", "2026-12-17 17:01:42", "CCMEXEC", "ERROR", "GetAppGroupAssignment failed with (0x87d00215)."),
            new("CcmExec.log", "2026-12-17 17:01:50", "CCMEXEC", "ERROR", "GetAppGroupAssignment failed with (0x87d00215)."),
            new("CcmExec.log", "2026-12-17 16:00:00", "CCMEXEC", "WARNING", "GetAppGroupAssignment failed with (0x87d00215)."),
            new("CAS.log", "2026-12-17 17:05:00", "CAS", "ERROR", "GetAppGroupAssignment failed with (0x87d00215)."),
            new("ScanAgent.log", "2026-12-17 09:00:00", "ScanAgent", "WARNING", "Scan failed, will retry."),
        };

        var report = LogBriefReport.Build("pc01", "Current account", DateTimeOffset.Now, issues);

        report.RawIssueCount.Should().Be(6);
        report.UniqueCount.Should().Be(3);
        report.ErrorCount.Should().Be(2);
        report.WarningCount.Should().Be(1);
        report.LogCount.Should().Be(3);
        report.CollapsedDuplicateCount.Should().Be(3);

        // Errors first, then alphabetically by log; duplicates pick the latest time and highest severity.
        report.Groups.Select(group => group.LogName).Should().Equal("CAS.log", "CcmExec.log", "ScanAgent.log");
        var ccm = report.Groups[1];
        ccm.Severity.Should().Be("ERROR");
        ccm.Count.Should().Be(4);
        ccm.LastSeen.Should().Be("2026-12-17 17:01:50");
        report.Groups[0].Count.Should().Be(1);
    }

    [Fact]
    public void BuildAiBrief_IncludesPromptSummaryAndCollapsedIssues()
    {
        var issues = new List<LogBriefIssue>
        {
            new("CcmExec.log", "2026-12-17 17:01:41", "CCMEXEC", "ERROR", "GetAppGroupAssignment failed with (0x87d00215)."),
            new("CcmExec.log", "2026-12-17 17:01:42", "CCMEXEC", "ERROR", "GetAppGroupAssignment failed with (0x87d00215)."),
        };
        var report = LogBriefReport.Build("pc01", "Current Windows account · WinRM 5985 HTTP",
            new DateTimeOffset(2026, 12, 18, 14, 55, 0, TimeSpan.FromHours(1)), issues);

        var brief = report.BuildAiBrief();

        brief.Should().StartWith("You are a senior Windows and Configuration Manager support engineer.");
        brief.Should().Contain("CS LITTLE HELPER - LOG BRIEF");
        brief.Should().Contain("Computer   : pc01");
        brief.Should().Contain("Collected  : 2026-12-18 14:55:00 +01:00");
        brief.Should().Contain("1 unique issue(s) from 1 log(s) - 1 error(s), 0 warning(s); 2 raw line(s), 1 duplicate(s) collapsed.");
        brief.Should().Contain("=== CcmExec.log (1 unique issue(s)) ===");
        brief.Should().Contain("[ERROR] 2026-12-17 17:01:42 [CCMEXEC] GetAppGroupAssignment failed with (0x87d00215). x2");
        brief.Split("GetAppGroupAssignment failed with (0x87d00215). x2").Length.Should().Be(2);
    }

    [Fact]
    public void BuildTextReport_WithNoIssues_SaysNothingFound()
    {
        var report = LogBriefReport.Build("pc01", "Current account", DateTimeOffset.Now, []);

        report.UniqueCount.Should().Be(0);
        report.BuildTextReport().Should().Contain("No errors or warnings were found in the scanned log tails.");
        report.BuildTextReport().Should().Contain("0 unique issue(s) from 0 log(s)");
        report.BuildAiBrief().Should().Contain("You are a senior Windows");
    }

    [Fact]
    public void Filter_MatchesLogSeverityComponentMessageAndTime()
    {
        var report = LogBriefReport.Build("pc01", "Current account", DateTimeOffset.Now,
        [
            new("CcmExec.log", "2026-12-17 17:01:41", "CCMEXEC", "ERROR", "GetAppGroupAssignment failed."),
            new("ScanAgent.log", "2026-12-17 09:00:00", "ScanAgent", "WARNING", "Scan failed, will retry."),
        ]);

        LogBriefReport.Filter(report.Groups, "").Should().HaveCount(2);
        LogBriefReport.Filter(report.Groups, "  ").Should().HaveCount(2);
        LogBriefReport.Filter(report.Groups, "warning").Should().ContainSingle(group => group.LogName == "ScanAgent.log");
        LogBriefReport.Filter(report.Groups, "ccmexec").Should().ContainSingle(group => group.Severity == "ERROR");
        LogBriefReport.Filter(report.Groups, "retry").Should().ContainSingle();
        LogBriefReport.Filter(report.Groups, "2026-12-17 09:00").Should().ContainSingle();
        LogBriefReport.Filter(report.Groups, "no-such-term").Should().BeEmpty();
    }

    [Fact]
    public void FormatIssue_AddsCountAndComponentOnlyWhenPresent()
    {
        var repeated = new LogIssueGroup("CcmExec.log", "ERROR", "2026-12-17 17:01:41", "CCMEXEC", "Boom", 5);
        LogBriefReport.FormatIssue(repeated).Should().Be("[ERROR] 2026-12-17 17:01:41 [CCMEXEC] Boom x5");

        var single = new LogIssueGroup("ccmsetup.log", "WARNING", string.Empty, string.Empty, "Waiting", 1);
        LogBriefReport.FormatIssue(single).Should().Be("[WARNING] Waiting");
    }

    [Fact]
    public void ScanResult_BuildSummary_FormatsCountsAndEmptyResult()
    {
        var issues = new List<LogBriefIssue>
        {
            new("CcmExec.log", "2026-12-17 17:01:41", "CCMEXEC", "ERROR", "A"),
            new("CcmExec.log", "2026-12-17 17:01:42", "CCMEXEC", "ERROR", "A"),
            new("ScanAgent.log", "2026-12-17 09:00:00", "ScanAgent", "WARNING", "B"),
        };
        var report = LogBriefReport.Build("pc01", "Current account", DateTimeOffset.Now, issues);
        var scan = new LogBriefScanResult(report, 22, TimeSpan.FromSeconds(2.5));

        scan.BuildSummary().Should().Be("1 error(s), 1 warning(s) — 2 unique issue(s) from 2 of 22 scanned log(s) (3 raw lines, 1 duplicates collapsed)");

        var empty = new LogBriefScanResult(
            LogBriefReport.Build("pc01", "Current account", DateTimeOffset.Now, []),
            22,
            TimeSpan.FromSeconds(1));
        empty.BuildSummary().Should().Be("No errors or warnings found in 22 scanned log(s)");
    }

    [Fact]
    public void ParseLines_SkipsEmptyMarkers()
    {
        var excerpts = new List<ClientLogExcerpt>
        {
            new("CcmExec.log", []),
            new("PolicyAgent.log", [WarningLine, string.Empty, "   "]),
        };

        var issues = LogBriefService.ParseLines(excerpts);

        issues.Should().ContainSingle();
        issues[0].LogName.Should().Be("PolicyAgent.log");
        issues[0].Severity.Should().Be("WARNING");
    }
}
