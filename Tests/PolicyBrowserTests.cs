namespace CSLittleHelper.Tests;

public class PolicyBrowserTests
{
    private static ClientPolicyAgentSettings SampleAgent() => new(
        "SMS:CM1",
        "BITS",
        BatchDownload: true,
        "150",
        UserPolicyPolling: false,
        UserPolicyOnInternet: false,
        "86400",
        "2");

    private static List<ClientPolicyAssignment> SampleAssignments() =>
    [
        new("Application", "MyCompass Offline Player_Install", "{A1}", 2, "MyCompass Offline Player; MyCompass Tools", "2026-06-29 21:00", string.Empty),
        new("Software updates", "SU - Monthly Rollup", "{U1}", 1, "All Workstations", "2026-12-01 00:00", "2026-12-20 00:00"),
        new("Software updates", "SU - Defender Platform", "{U2}", 0, string.Empty, string.Empty, string.Empty),
        new("Compliance baseline", "UEFI CA 2023 Baseline", "{B1}", 1, "UEFI CA 2023", "2026-06-29 19:45", string.Empty),
    ];

    [Fact]
    public void Assignment_DisplayTargetsAndKindLabels()
    {
        var assignments = SampleAssignments();
        assignments[0].DisplayTargets.Should().Be("MyCompass Offline Player; MyCompass Tools");
        assignments[0].KindLabel.Should().Be("APPLICATION");

        assignments[2].DisplayTargets.Should().Be("—");
        assignments[1].KindLabel.Should().Be("SOFTWARE UPDATES");

        var countOnly = new ClientPolicyAssignment("Application", "X", "{X}", 3, string.Empty, string.Empty, string.Empty);
        countOnly.DisplayTargets.Should().Be("3 item(s)");

        assignments[3].KindLabel.Should().Be("COMPLIANCE BASELINE");
        new ClientPolicyAssignment("Other", "X", "{X}", 0, string.Empty, string.Empty, string.Empty).KindLabel.Should().Be("Other");
    }

    [Fact]
    public void Agent_DescribeIncludesSettings()
    {
        var text = SampleAgent().Describe();

        text.Should().Contain("authority SMS:CM1");
        text.Should().Contain("download BITS");
        text.Should().Contain("batch download (150/batch)");
        text.Should().Contain("user policy polling off");
        text.Should().Contain("user policy over internet off");
        text.Should().Contain("policy expires after 86400 s");
        text.Should().Contain("actual config delay 2 s");
    }

    [Fact]
    public void Agent_DescribeSingleDownloadAndPollingOn()
    {
        var agent = new ClientPolicyAgentSettings("SMS:SRV", "HTTP", false, "10", true, true, string.Empty, string.Empty);
        var text = agent.Describe();

        text.Should().Contain("download HTTP");
        text.Should().Contain("single download");
        text.Should().NotContain("batch");
        text.Should().Contain("user policy polling on");
        text.Should().Contain("user policy over internet on");
        text.Should().NotContain("expires");
    }

    [Fact]
    public void SummarizeAssignments_CountsByKind()
    {
        PolicyBrowserPage.SummarizeAssignments(SampleAssignments())
            .Should().Be("4 assignment(s): 1 application(s), 1 compliance baseline(s), 2 software updates(s)");
        PolicyBrowserPage.SummarizeAssignments([]).Should().Be("0 assignment(s)");
    }

    [Fact]
    public void BuildReportText_GroupsAssignmentsAndIncludesAgent()
    {
        var captured = new DateTime(2026, 12, 17, 13, 45, 0);
        var text = PolicyBrowserPage.BuildReportText("pc01.domain.local", SampleAgent(), SampleAssignments(), captured);

        text.Should().Contain("Policy & collections — pc01.domain.local");
        text.Should().Contain("Captured 2026-12-17 13:45");
        text.Should().Contain("Policy agent : authority SMS:CM1");
        text.Should().Contain("Assignments  : 4 assignment(s): 1 application(s), 1 compliance baseline(s), 2 software updates(s)");
        text.Should().Contain("== APPLICATION (1) ==");
        text.Should().Contain("== COMPLIANCE BASELINE (1) ==");
        text.Should().Contain("== SOFTWARE UPDATES (2) ==");
        text.Should().Contain("- MyCompass Offline Player_Install");
        text.Should().Contain("Targets : MyCompass Offline Player; MyCompass Tools (2 item(s))");
        text.Should().Contain("ID      : {A1}");
        text.Should().Contain("Start   : 2026-06-29 21:00");
        text.Should().Contain("Deadline: 2026-12-20 00:00");
        text.Should().NotContain("Deadline: " + Environment.NewLine);
    }

    [Fact]
    public void BuildReportText_WithoutAgentOrAssignments()
    {
        var text = PolicyBrowserPage.BuildReportText("pc02", null, [], new DateTime(2026, 1, 2, 3, 4, 0));

        text.Should().Contain("Policy agent : not available");
        text.Should().Contain("Assignments  : 0 assignment(s)");
        text.Should().NotContain("==");
    }
}
