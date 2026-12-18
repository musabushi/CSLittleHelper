namespace CSLittleHelper.Tests;

public class WinRmReadinessTests
{
    [Fact]
    public void Report_CountsStatusesAndBuildsTextReport()
    {
        var report = new ReadinessReport(
            "pc01.domain.local",
            "Current Windows account · WinRM 5985 HTTP",
            new DateTimeOffset(2026, 12, 17, 13, 0, 0, TimeSpan.FromHours(1)),
            [
                new ReadinessCheck("Ports", "WinRM HTTP (TCP 5985)", ReadinessStatus.Pass, "TCP 5985 accepts connections (HTTP).", string.Empty),
                new ReadinessCheck("Ports", "RPC (TCP 135)", ReadinessStatus.Warning, "TCP 135 did not answer within 3 seconds.", "Allow TCP 135."),
                new ReadinessCheck("Session", "PowerShell over WinRM", ReadinessStatus.Blocker, "Access denied.", "Use an admin account."),
            ],
            TimeSpan.FromSeconds(2.5));

        report.Ready.Should().BeFalse();
        report.Passed.Should().Be(1);
        report.Warnings.Should().Be(1);
        report.Blockers.Should().Be(1);

        var text = report.BuildTextReport();
        text.Should().Contain("Computer   : pc01.domain.local");
        text.Should().Contain("Current Windows account · WinRM 5985 HTTP");
        text.Should().Contain("NOT READY - 1 blocker(s), 1 warning(s), 1 passed");
        text.Should().Contain("[READY] Ports / WinRM HTTP (TCP 5985)");
        text.Should().Contain("[WARNING] Ports / RPC (TCP 135)");
        text.Should().Contain("[BLOCKER] Session / PowerShell over WinRM");
        text.Should().Contain("Fix: Allow TCP 135.");
        text.Should().Contain("Fix: Use an admin account.");
    }

    [Fact]
    public void Report_WithoutBlockers_IsReady()
    {
        var report = new ReadinessReport(
            "pc01",
            "Current Windows account · WinRM 5985 HTTP",
            DateTimeOffset.Now,
            [new ReadinessCheck("Network", "DNS resolution", ReadinessStatus.Pass, "Resolved.", string.Empty)],
            TimeSpan.FromSeconds(0.4));

        report.Ready.Should().BeTrue();
        report.BuildTextReport().Should().Contain("READY - 0 blocker(s), 0 warning(s), 1 passed");
    }

    [Fact]
    public void StatusLabel_MapsEveryStatus()
    {
        ReadinessReport.StatusLabel(ReadinessStatus.Pass).Should().Be("READY");
        ReadinessReport.StatusLabel(ReadinessStatus.Warning).Should().Be("WARNING");
        ReadinessReport.StatusLabel(ReadinessStatus.Blocker).Should().Be("BLOCKER");
    }

    [Fact]
    public void ClockSkew_WithinTolerance_Passes()
    {
        var local = new DateTimeOffset(2026, 12, 17, 13, 0, 0, TimeSpan.Zero);
        var check = WinRmReadinessService.EvaluateClockSkew(local.AddSeconds(30), local);

        check.Status.Should().Be(ReadinessStatus.Pass);
        check.Detail.Should().Contain("within 30 seconds");
        check.Fix.Should().BeEmpty();
    }

    [Fact]
    public void ClockSkew_AheadBeyondTolerance_WarnsWithDirection()
    {
        var local = new DateTimeOffset(2026, 12, 17, 13, 0, 0, TimeSpan.Zero);
        var check = WinRmReadinessService.EvaluateClockSkew(local.AddMinutes(10.5), local);

        check.Status.Should().Be(ReadinessStatus.Warning);
        check.Detail.Should().Contain("10.5 min ahead of this PC");
        check.Fix.Should().Contain("w32tm /resync");
    }

    [Fact]
    public void ClockSkew_BehindBeyondTolerance_WarnsWithDirection()
    {
        var local = new DateTimeOffset(2026, 12, 17, 13, 0, 0, TimeSpan.Zero);
        var check = WinRmReadinessService.EvaluateClockSkew(local.AddHours(-2), local);

        check.Status.Should().Be(ReadinessStatus.Warning);
        check.Detail.Should().Contain("120 min behind this PC");
    }

    [Fact]
    public void Administrator_IsPassOrWarning()
    {
        var admin = WinRmReadinessService.EvaluateAdministrator("GLOBAL\\admin1", true, "pc01");
        admin.Status.Should().Be(ReadinessStatus.Pass);
        admin.Detail.Should().Contain("GLOBAL\\admin1");
        admin.Detail.Should().Contain("Administrators");

        var standard = WinRmReadinessService.EvaluateAdministrator("GLOBAL\\user1", false, "pc01");
        standard.Status.Should().Be(ReadinessStatus.Warning);
        standard.Detail.Should().Contain("not a local administrator");
        standard.Fix.Should().Contain("Connection settings");
    }

    [Fact]
    public void WinRmService_RunningPasses_StoppedBlocks()
    {
        var running = WinRmReadinessService.EvaluateWinRmService(CreateCim(winRmOk: true, winRmState: "Running"));
        running.Status.Should().Be(ReadinessStatus.Pass);
        running.Detail.Should().Contain("Running (Automatic)");

        var stopped = WinRmReadinessService.EvaluateWinRmService(CreateCim(winRmOk: true, winRmState: "Stopped"));
        stopped.Status.Should().Be(ReadinessStatus.Blocker);
        stopped.Detail.Should().Contain("Stopped");
        stopped.Fix.Should().Contain("Set-Service WinRM");

        var unavailable = WinRmReadinessService.EvaluateWinRmService(CreateCim(winRmOk: false, winRmError: "Access denied."));
        unavailable.Status.Should().Be(ReadinessStatus.Warning);
        unavailable.Detail.Should().Contain("Access denied.");
    }

    [Fact]
    public void CcmExecService_RunningPasses_StoppedOrUnavailableWarns()
    {
        var running = WinRmReadinessService.EvaluateCcmExecService(CreateCim(ccmExecState: "Running"));
        running.Status.Should().Be(ReadinessStatus.Pass);
        running.Detail.Should().Contain("Running (Automatic)");

        var stopped = WinRmReadinessService.EvaluateCcmExecService(CreateCim(ccmExecState: "Stopped"));
        stopped.Status.Should().Be(ReadinessStatus.Warning);
        stopped.Detail.Should().Contain("Stopped");
        stopped.Fix.Should().Contain("CcmExec");

        var unavailable = WinRmReadinessService.EvaluateCcmExecService(CreateCim(ccmExecOk: false, ccmExecError: "Not found."));
        unavailable.Status.Should().Be(ReadinessStatus.Warning);
        unavailable.Detail.Should().Contain("Not found.");
    }

    [Fact]
    public void Constructor_ValidatesArguments()
    {
        var act = () => new WinRmReadinessService(null!, "pc01");
        act.Should().Throw<ArgumentNullException>();

        using var connection = new ClientCenterConnectionSettings(null, null, 5985, false);
        var blank = () => new WinRmReadinessService(connection, "  ");
        blank.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ShellAccess_CimWorksWithAccessDenied_ExplainsEndpointPermissions()
    {
        var current = WinRmReadinessService.EvaluateShellAccess(true, "Åtkomst nekad.", "GLOBAL\\user1", usingConfiguredAccount: false);
        current.Status.Should().Be(ReadinessStatus.Blocker);
        current.Detail.Should().Contain("CIM reached the target");
        current.Detail.Should().Contain("GLOBAL\\user1");
        current.Fix.Should().Contain("Remote Management Users");
        current.Fix.Should().Contain("Connection settings");
        current.Fix.Should().Contain("LocalAccountTokenFilterPolicy");

        var configured = WinRmReadinessService.EvaluateShellAccess(true, "Access is denied", "GLOBAL\\admin1", usingConfiguredAccount: true);
        configured.Status.Should().Be(ReadinessStatus.Blocker);
        configured.Fix.Should().Contain("Add GLOBAL\\admin1 to 'Remote Management Users'");
        configured.Fix.Should().Contain("Enable-PSRemoting");
    }

    [Fact]
    public void ShellAccess_CimWorksOtherError_PointsAtPowerShellEndpoint()
    {
        var check = WinRmReadinessService.EvaluateShellAccess(true, "The shell operation failed.", "GLOBAL\\user1", usingConfiguredAccount: false);

        check.Status.Should().Be(ReadinessStatus.Blocker);
        check.Detail.Should().Contain("CIM/WSMan access works");
        check.Detail.Should().Contain("The shell operation failed.");
        check.Fix.Should().Contain("Enable-PSRemoting -Force");
    }

    [Fact]
    public void ShellAccess_BothFail_PointsAtTransportOrSignIn()
    {
        var check = WinRmReadinessService.EvaluateShellAccess(false, "Åtkomst nekad.", "GLOBAL\\user1", usingConfiguredAccount: false);

        check.Status.Should().Be(ReadinessStatus.Blocker);
        check.Detail.Should().Contain("access denied");
        check.Detail.Should().Contain("transport or sign-in problem");
        check.Fix.Should().Contain("Kerberos time sync");
    }

    [Fact]
    public void RemoteUac_LocalAccountWarnsUnlessPolicyIsOne()
    {
        var enabled = WinRmReadinessService.EvaluateRemoteUac(CreateCim(), localAccount: false);
        enabled.Status.Should().Be(ReadinessStatus.Pass);
        enabled.Detail.Should().Contain("domain account");

        var missing = WinRmReadinessService.EvaluateRemoteUac(CreateCimWithUac(ok: true, value: "Not set"), localAccount: true);
        missing.Status.Should().Be(ReadinessStatus.Warning);
        missing.Detail.Should().Contain("not set");
        missing.Fix.Should().Contain("LocalAccountTokenFilterPolicy");

        var zero = WinRmReadinessService.EvaluateRemoteUac(CreateCimWithUac(ok: true, value: "0"), localAccount: true);
        zero.Status.Should().Be(ReadinessStatus.Warning);
        zero.Detail.Should().Contain("is 0");

        var one = WinRmReadinessService.EvaluateRemoteUac(CreateCimWithUac(ok: true, value: "1"), localAccount: true);
        one.Status.Should().Be(ReadinessStatus.Pass);
        one.Detail.Should().Contain("LocalAccountTokenFilterPolicy=1");

        var failed = WinRmReadinessService.EvaluateRemoteUac(CreateCimWithUac(ok: false, value: string.Empty, error: "Access denied."), localAccount: true);
        failed.Status.Should().Be(ReadinessStatus.Warning);
        failed.Detail.Should().Contain("Access denied.");
        failed.Fix.Should().Contain("reg query");
    }

    [Fact]
    public void LocalAccountDetection_ComparesAccountDomainToTarget()
    {
        WinRmReadinessService.IsLocalAccountName($"{Environment.MachineName}\\admin", "pc01.domain.local").Should().BeTrue();
        WinRmReadinessService.IsLocalAccountName("pc01\\admin", "pc01.domain.local").Should().BeTrue();
        WinRmReadinessService.IsLocalAccountName("GLOBAL\\mbu4qp", "pc01.domain.local").Should().BeFalse();
        WinRmReadinessService.IsLocalAccountName("admin@pc01.scania.com", "pc01.scania.com").Should().BeTrue();
        WinRmReadinessService.IsLocalAccountName("admin", "pc01").Should().BeFalse();
    }

    [Fact]
    public void DescribeRemoteFailure_RecognizesLocalizedAccessDeniedAndTimeouts()
    {
        const string hint = "unreachable hint";
        WinRmReadinessService.DescribeRemoteFailure("Connecting to remote server pc01 failed: Åtkomst nekad.", hint)
            .Should().StartWith("Access denied");
        WinRmReadinessService.DescribeRemoteFailure("Access is denied.", hint).Should().StartWith("Access denied");
        WinRmReadinessService.DescribeRemoteFailure("WSMan connection timed out", hint).Should().Be(hint);
        WinRmReadinessService.DescribeRemoteFailure("Something odd happened", hint).Should().Contain("Something odd happened");
    }

    [Fact]
    public void AiBrief_IncludesPromptAndReadinessReport()
    {
        var report = new ReadinessReport(
            "pc01.domain.local",
            "GLOBAL\\admin1 · WinRM 5985 HTTP",
            DateTimeOffset.Now,
            [new ReadinessCheck("Session", "PowerShell shell access", ReadinessStatus.Blocker, "Access denied.", "Add to Remote Management Users.")],
            TimeSpan.FromSeconds(1));

        var brief = report.BuildAiBrief();
        brief.Should().Contain("Diagnose the remote PowerShell readiness report");
        brief.Should().Contain("give exact commands");
        brief.Should().Contain("CS LITTLE HELPER - WINRM READINESS");
        brief.Should().Contain("[BLOCKER] Session / PowerShell shell access");
        brief.Should().Contain("Add to Remote Management Users.");
    }

    private static CimAccessProbe CreateCimWithUac(bool ok, string value, string error = "") =>
        new(
            true,
            "Microsoft Windows 11 Enterprise 10.0.26100 (build 26100)",
            string.Empty,
            true,
            "ABC",
            string.Empty,
            true,
            "Running",
            "Automatic",
            string.Empty,
            true,
            "Running",
            "Automatic",
            string.Empty,
            ok,
            value,
            error);

    private static CimAccessProbe CreateCim(
        bool operatingSystemOk = true,
        bool configMgrOk = true,
        bool winRmOk = true,
        string winRmState = "Running",
        string winRmError = "",
        bool ccmExecOk = true,
        string ccmExecState = "Running",
        string ccmExecError = "") =>
        new(
            operatingSystemOk,
            "Microsoft Windows 11 Enterprise 10.0.26100 (build 26100)",
            operatingSystemOk ? string.Empty : "Access denied.",
            configMgrOk,
            configMgrOk ? "ABC" : string.Empty,
            configMgrOk ? string.Empty : "The Configuration Manager WMI namespace was not found; the client may not be installed.",
            winRmOk,
            winRmState,
            "Automatic",
            winRmError,
            ccmExecOk,
            ccmExecState,
            "Automatic",
            ccmExecError);
}
