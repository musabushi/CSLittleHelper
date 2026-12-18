using System.Globalization;

namespace CSLittleHelper;

/// <summary>
/// WinRM readiness page: runs a read-only preflight against the selected computer
/// and shows, per check, what works, what is at risk and what blocks remote work.
/// </summary>
internal sealed class WinRmReadinessPage : Panel
{
    private readonly Func<ClientCenterConnectionSettings> _getConnection;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _run = new() { Text = "Run checks", Kind = ButtonKind.Primary, Glyph = Theme.GlyphPlay, Width = 140, Height = Theme.ButtonHeight };
    private readonly ModernButton _copyReport = new() { Text = "Copy report", Glyph = Theme.GlyphCopy, Width = 130, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _copyAi = new() { Text = "Copy AI brief", Glyph = Theme.GlyphCopy, Width = 140, Height = Theme.ButtonHeight, Enabled = false };
    private readonly Label _summaryLabel = new()
    {
        Text = "No checks run yet. Run checks to see what blocks remote work on the selected computer.",
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Font = Theme.BodyStrong,
        ForeColor = Theme.TextSecondary,
        AutoEllipsis = true,
    };

    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new()
    {
        Text = "Select a computer, then run the WinRM readiness checks.",
        AutoSize = true,
        ForeColor = Theme.TextSecondary,
        Font = Theme.Small,
    };

    private CancellationTokenSource? _cts;
    private ReadinessReport? _lastReport;

    public WinRmReadinessPage(Func<ClientCenterConnectionSettings> getConnection, Func<string?> getCurrentComputer, Action<string> setStatus)
    {
        _getConnection = getConnection;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;

        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
    }

    private void Build()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Toolbar
        var toolbar = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 10, 16, 10) };
        var toolbarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
        };
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 442));

        var title = new Label
        {
            Text = "WinRM readiness",
            Font = Theme.Heading,
            ForeColor = Theme.Text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        _run.Margin = new Padding(0, 0, 8, 0);
        _copyReport.Margin = new Padding(0, 0, 8, 0);
        _copyAi.Margin = new Padding(0);
        buttons.Controls.AddRange([_run, _copyReport, _copyAi]);

        toolbarLayout.Controls.Add(title, 0, 0);
        toolbarLayout.Controls.Add(buttons, 1, 0);
        toolbar.Controls.Add(toolbarLayout);
        layout.Controls.Add(toolbar, 0, 0);

        // Summary banner
        var summaryCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 10, 16, 10) };
        summaryCard.Controls.Add(_summaryLabel);
        layout.Controls.Add(summaryCard, 0, 1);

        // Target label
        _targetLabel.Dock = DockStyle.Fill;
        _targetLabel.AutoSize = false;
        _targetLabel.TextAlign = ContentAlignment.MiddleLeft;
        _targetLabel.Margin = new Padding(4, 0, 0, 0);
        _targetLabel.Text = "No computer selected.";
        layout.Controls.Add(_targetLabel, 0, 2);

        // Results grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Category", HeaderText = "Category", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Check", HeaderText = "Check", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", FillWeight = 9, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Detail", HeaderText = "Detail", FillWeight = 32, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Fix", HeaderText = "How to fix", FillWeight = 38, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            var row = _grid.Rows[e.RowIndex];
            var check = row.Cells["Check"].Value?.ToString() ?? string.Empty;
            var status = row.Cells["Status"].Value?.ToString() ?? string.Empty;
            var detail = row.Cells["Detail"].Value?.ToString() ?? string.Empty;
            var fix = row.Cells["Fix"].Value?.ToString() ?? string.Empty;
            var text = $"[{status}] {check}: {detail}";
            if (!string.IsNullOrWhiteSpace(fix))
            {
                text += $"{Environment.NewLine}Fix: {fix}";
            }

            if (TryCopy(text))
            {
                _statusLabel.Text = $"Copied '{check}' to the clipboard.";
            }
        };
        gridCard.Controls.Add(_grid);

        var empty = EmptyState.Create(
            Theme.GlyphNetwork,
            "No checks run yet",
            "Select a computer and click Run checks to see what blocks WinRM, WMI, SMB and RPC work.");
        gridCard.Controls.Add(empty);
        empty.BringToFront();
        _grid.RowsAdded += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        _grid.RowsRemoved += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        layout.Controls.Add(gridCard, 0, 3);

        // Status bar
        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 4);

        _run.Click += async (_, _) => await RunChecksAsync();
        _copyReport.Click += (_, _) => CopyReport();
        _copyAi.Click += (_, _) => CopyAiBrief();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _lastReport = null;
        _grid.Rows.Clear();
        _copyReport.Enabled = false;
        _copyAi.Enabled = false;
        _summaryLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No checks run yet. Search for a computer first."
            : $"No checks run yet for {computerName}. Click Run checks to see what blocks remote work.";
        _summaryLabel.ForeColor = Theme.TextSecondary;

        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then run the WinRM readiness checks."
            : "Run checks to test DNS, ports, WinRM sign-in, CIM/WMI access and client services.";
    }

    private async Task RunChecksAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            _setStatus(_statusLabel.Text);
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _lastReport = null;
        _grid.Rows.Clear();
        _run.Enabled = false;
        _copyReport.Enabled = false;
        _copyAi.Enabled = false;
        _summaryLabel.Text = $"Checking {computer}…";
        _summaryLabel.ForeColor = Theme.TextSecondary;
        _statusLabel.Text = $"Checking {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var connection = _getConnection();
            var progress = new Progress<string>(message =>
            {
                if (!ct.IsCancellationRequested)
                {
                    _statusLabel.Text = $"{message} ({computer})";
                    _setStatus(_statusLabel.Text);
                }
            });

            var report = await new WinRmReadinessService(connection, computer).RunAsync(progress, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _lastReport = report;
            Display(report);

            var summary = report.Blockers > 0
                ? $"Not ready — {report.Blockers} blocker(s), {report.Warnings} warning(s), {report.Passed} passed."
                : report.Warnings > 0
                    ? $"Ready with warnings — {report.Warnings} warning(s), {report.Passed} passed."
                    : $"Ready — all {report.Passed} checks passed.";
            _summaryLabel.Text = $"{summary} ({report.Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s)";
            _summaryLabel.ForeColor = report.Blockers > 0
                ? Theme.Danger
                : report.Warnings > 0 ? Theme.Warning : Theme.Success;
            _statusLabel.Text = $"{summary} Checked {report.CheckedAt.ToLocalTime():HH:mm:ss} over {report.Connection}.";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "WinRM readiness checks cancelled.";
        }
        catch (Exception ex)
        {
            _summaryLabel.Text = "The readiness checks could not be completed.";
            _summaryLabel.ForeColor = Theme.Danger;
            _statusLabel.Text = $"Could not run the readiness checks: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _run.Enabled = true;
            _copyReport.Enabled = _lastReport is not null;
            _copyAi.Enabled = _lastReport is not null;
        }
    }

    private void Display(ReadinessReport report)
    {
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var check in report.Checks)
        {
            var index = _grid.Rows.Add(
                check.Category,
                check.Check,
                ReadinessReport.StatusLabel(check.Status),
                check.Detail,
                check.Fix);
            var row = _grid.Rows[index];
            var color = check.Status switch
            {
                ReadinessStatus.Pass => Theme.Success,
                ReadinessStatus.Warning => Theme.Warning,
                _ => Theme.Danger,
            };
            row.Cells["Status"].Style.ForeColor = color;
            row.Cells["Status"].Style.Font = Theme.BodyStrong;
            if (check.Status != ReadinessStatus.Pass)
            {
                row.Cells["Detail"].Style.ForeColor = color;
                row.Cells["Fix"].Style.ForeColor = color;
            }
        }

        _grid.ResumeLayout();
    }

    private void CopyReport()
    {
        if (_lastReport is null)
        {
            return;
        }

        if (TryCopy(_lastReport.BuildTextReport()))
        {
            _statusLabel.Text = "Copied the readiness report to the clipboard.";
            _setStatus(_statusLabel.Text);
        }
    }

    private void CopyAiBrief()
    {
        if (_lastReport is null)
        {
            return;
        }

        if (TryCopy(_lastReport.BuildAiBrief()))
        {
            _statusLabel.Text = "Copied the AI-ready readiness brief to the clipboard.";
            _setStatus(_statusLabel.Text);
        }
    }

    private bool TryCopy(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not copy to the clipboard: {ex.Message}";
            return false;
        }
    }
}
