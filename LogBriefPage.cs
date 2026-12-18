using System.Globalization;

namespace CSLittleHelper;

/// <summary>
/// Log brief page: scans the key Configuration Manager client logs on the selected
/// computer, collapses repeated errors and warnings into one row each and offers
/// copies for a ticket or an AI assistant.
/// </summary>
internal sealed class LogBriefPage : Panel
{
    private readonly Func<ClientCenterConnectionSettings> _getConnection;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _scan = new() { Text = "Scan logs", Kind = ButtonKind.Primary, Glyph = Theme.GlyphPlay, Width = 130, Height = Theme.ButtonHeight };
    private readonly ModernButton _copyAi = new() { Text = "Copy AI brief", Glyph = Theme.GlyphCopy, Width = 140, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _copyReport = new() { Text = "Copy report", Glyph = Theme.GlyphCopy, Width = 130, Height = Theme.ButtonHeight, Enabled = false };
    private readonly Label _summaryLabel = new()
    {
        Text = "No scan yet. Scan a computer's client logs for errors and warnings.",
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Font = Theme.BodyStrong,
        ForeColor = Theme.TextSecondary,
        AutoEllipsis = true,
    };
    private readonly TextBox _filter = new() { PlaceholderText = "Filter log, severity or message…", Width = 300, Enabled = false };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new()
    {
        Text = "Select a computer, then scan its client logs.",
        AutoSize = true,
        ForeColor = Theme.TextSecondary,
        Font = Theme.Small,
    };

    private CancellationTokenSource? _cts;
    private LogBriefScanResult? _lastScan;
    private List<LogIssueGroup> _visibleGroups = [];
    private string _scanStatus = string.Empty;

    public LogBriefPage(Func<ClientCenterConnectionSettings> getConnection, Func<string?> getCurrentComputer, Action<string> setStatus)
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
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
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
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 424));

        var title = new Label
        {
            Text = "Log brief",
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
        _scan.Margin = new Padding(0, 0, 8, 0);
        _copyAi.Margin = new Padding(0, 0, 8, 0);
        _copyReport.Margin = new Padding(0);
        buttons.Controls.AddRange([_scan, _copyAi, _copyReport]);

        toolbarLayout.Controls.Add(title, 0, 0);
        toolbarLayout.Controls.Add(buttons, 1, 0);
        toolbar.Controls.Add(toolbarLayout);
        layout.Controls.Add(toolbar, 0, 0);

        // Summary banner
        var summaryCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 10, 16, 10) };
        summaryCard.Controls.Add(_summaryLabel);
        layout.Controls.Add(summaryCard, 0, 1);

        // Target label and filter
        var targetRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Page,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 316));
        _targetLabel.Dock = DockStyle.Fill;
        _targetLabel.AutoSize = false;
        _targetLabel.TextAlign = ContentAlignment.MiddleLeft;
        _targetLabel.Margin = new Padding(4, 0, 0, 0);
        _targetLabel.Text = "No computer selected.";
        _filter.Dock = DockStyle.Fill;
        _filter.Font = Theme.Body;
        _filter.Margin = new Padding(0, 5, 0, 3);
        targetRow.Controls.Add(_targetLabel, 0, 0);
        targetRow.Controls.Add(_filter, 1, 0);
        layout.Controls.Add(targetRow, 0, 2);

        // Results grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Severity", HeaderText = "Severity", FillWeight = 9, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Log", HeaderText = "Log", FillWeight = 17, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Count", HeaderText = "Count", FillWeight = 7, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastSeen", HeaderText = "Last seen", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Component", HeaderText = "Component", FillWeight = 13, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Message", HeaderText = "Message", FillWeight = 39, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _visibleGroups.Count)
            {
                return;
            }

            var group = _visibleGroups[e.RowIndex];
            if (TryCopy(LogBriefReport.FormatIssue(group)))
            {
                _statusLabel.Text = $"Copied the {group.LogName} issue to the clipboard.";
            }
        };
        gridCard.Controls.Add(_grid);

        var empty = EmptyState.Create(
            Theme.GlyphChart,
            "No log issues to show",
            "Select a computer and click Scan logs to collect errors and warnings from the key Configuration Manager client logs. Repeated lines are collapsed.");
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

        _scan.Click += async (_, _) => await ScanAsync();
        _copyAi.Click += (_, _) => CopyAiBrief();
        _copyReport.Click += (_, _) => CopyReport();
        _filter.TextChanged += (_, _) => Display();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _lastScan = null;
        _visibleGroups = [];
        _scanStatus = string.Empty;
        _filter.Text = string.Empty;
        _filter.Enabled = false;
        _grid.Rows.Clear();
        _copyAi.Enabled = false;
        _copyReport.Enabled = false;
        _summaryLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No scan yet. Search for a computer first."
            : $"No scan yet for {computerName}. Click Scan logs to collect errors and warnings from its client logs.";
        _summaryLabel.ForeColor = Theme.TextSecondary;

        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then scan its client logs."
            : $"Scan logs to read the last {LogBriefService.DefaultScanLines.ToString("N0", CultureInfo.InvariantCulture)} lines of each key client log and collapse repeated issues.";
    }

    private async Task ScanAsync()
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

        _lastScan = null;
        _visibleGroups = [];
        _scanStatus = string.Empty;
        _filter.Text = string.Empty;
        _filter.Enabled = false;
        _grid.Rows.Clear();
        _scan.Enabled = false;
        _copyAi.Enabled = false;
        _copyReport.Enabled = false;
        _summaryLabel.Text = $"Scanning the client logs on {computer}…";
        _summaryLabel.ForeColor = Theme.TextSecondary;
        _statusLabel.Text = $"Scanning client logs on {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var connection = _getConnection();
            var service = new LogBriefService(connection, computer);
            var progress = new Progress<string>(message =>
            {
                if (!ct.IsCancellationRequested)
                {
                    _statusLabel.Text = $"{message} ({computer})";
                    _setStatus(_statusLabel.Text);
                }
            });

            var result = await Task.Run(() => service.Run(progress, ct), ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _lastScan = result;
            _filter.Enabled = true;
            Display();

            var seconds = result.Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
            var summary = result.BuildSummary();
            _summaryLabel.Text = $"{summary} — {seconds} s";
            _summaryLabel.ForeColor = result.Report.ErrorCount > 0
                ? Theme.Danger
                : result.Report.WarningCount > 0 ? Theme.Warning : Theme.Success;
            _scanStatus = $"{summary}. Scanned {result.ScannedLogCount} log(s) from {computer} in {seconds} s.";
            _statusLabel.Text = _scanStatus;
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Log brief scan cancelled.";
        }
        catch (Exception ex)
        {
            _summaryLabel.Text = "The log brief scan could not be completed.";
            _summaryLabel.ForeColor = Theme.Danger;
            _statusLabel.Text = $"Could not scan the client logs: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _scan.Enabled = true;
            _copyAi.Enabled = _lastScan is not null;
            _copyReport.Enabled = _lastScan is not null;
        }
    }

    private void Display()
    {
        if (_lastScan is null)
        {
            return;
        }

        var filter = _filter.Text.Trim();
        _visibleGroups = LogBriefReport.Filter(_lastScan.Report.Groups, filter).ToList();

        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var group in _visibleGroups)
        {
            var index = _grid.Rows.Add(
                group.Severity,
                group.LogName,
                group.Count.ToString(CultureInfo.InvariantCulture),
                group.LastSeen,
                group.Component,
                group.Message);
            var row = _grid.Rows[index];
            var color = group.Severity == "ERROR" ? Theme.Danger : Theme.Warning;
            row.Cells["Severity"].Style.ForeColor = color;
            row.Cells["Severity"].Style.Font = Theme.BodyStrong;
            if (group.Severity == "ERROR")
            {
                row.Cells["Message"].Style.ForeColor = Theme.Danger;
            }
        }

        _grid.ResumeLayout();

        if (filter.Length > 0)
        {
            _statusLabel.Text = $"{_visibleGroups.Count} of {_lastScan.Report.UniqueCount} issue(s) match \"{filter}\".";
        }
        else if (_scanStatus.Length > 0)
        {
            _statusLabel.Text = _scanStatus;
        }
    }

    private void CopyReport()
    {
        if (_lastScan is null)
        {
            return;
        }

        if (TryCopy(_lastScan.Report.BuildTextReport()))
        {
            _statusLabel.Text = "Copied the log brief report to the clipboard.";
            _setStatus(_statusLabel.Text);
        }
    }

    private void CopyAiBrief()
    {
        if (_lastScan is null)
        {
            return;
        }

        if (TryCopy(_lastScan.Report.BuildAiBrief()))
        {
            _statusLabel.Text = "Copied the AI-ready log brief to the clipboard.";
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
