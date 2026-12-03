namespace CSLittleHelper;

/// <summary>
/// Client health page (Zander-style Client Health / CCMEval view).
/// Shows read-only health details for the selected computer and can run CCMEval.
/// </summary>
internal sealed class ClientHealthPage : Panel
{
    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly AuditService _auditService;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _runCheck = new() { Text = "Run health check", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 160, Height = Theme.ButtonHeight };
    private readonly ModernButton _runCcmEval = new() { Text = "Run CCMEval", Glyph = Theme.GlyphPlay, Width = 130, Height = Theme.ButtonHeight };
    private readonly ModernButton _copyReport = new() { Text = "Copy report", Glyph = Theme.GlyphCopy, Width = 120, Height = Theme.ButtonHeight, Enabled = false };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Select a computer, then run the health check.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly List<ClientHealthEntry> _entries = [];
    private CancellationTokenSource? _cts;

    public ClientHealthPage(Func<ConfigMgrClientService> getService, Func<string?> getCurrentComputer, Action<string> setStatus, AuditService auditService)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;
        _auditService = auditService;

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
            RowCount = 4,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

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
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 432));

        var title = new Label
        {
            Text = "Client health",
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
        _runCheck.Margin = new Padding(0, 0, 8, 0);
        _runCcmEval.Margin = new Padding(0, 0, 8, 0);
        _copyReport.Margin = new Padding(0);
        buttons.Controls.AddRange([_runCheck, _runCcmEval, _copyReport]);

        toolbarLayout.Controls.Add(title, 0, 0);
        toolbarLayout.Controls.Add(buttons, 1, 0);
        toolbar.Controls.Add(toolbarLayout);
        layout.Controls.Add(toolbar, 0, 0);

        _targetLabel.Dock = DockStyle.Fill;
        _targetLabel.AutoSize = false;
        _targetLabel.TextAlign = ContentAlignment.MiddleLeft;
        _targetLabel.Margin = new Padding(4, 0, 0, 0);
        _targetLabel.Text = "No computer selected.";
        layout.Controls.Add(_targetLabel, 0, 1);

        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Field",
            HeaderText = "Check",
            FillWeight = 30,
            SortMode = DataGridViewColumnSortMode.Automatic,
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Value",
            HeaderText = "Result",
            FillWeight = 70,
            SortMode = DataGridViewColumnSortMode.Automatic,
        });
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
        _grid.ReadOnly = true;
        gridCard.Controls.Add(_grid);
        layout.Controls.Add(gridCard, 0, 2);

        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 3);

        _runCheck.Click += async (_, _) => await RunHealthCheckAsync();
        _runCcmEval.Click += async (_, _) => await RunCcmEvalAsync();
        _copyReport.Click += (_, _) => CopyReport();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";

        if (string.IsNullOrWhiteSpace(computerName))
        {
            _entries.Clear();
            _grid.Rows.Clear();
            _copyReport.Enabled = false;
            _statusLabel.Text = "Select a computer, then run the health check.";
        }
    }

    private async Task RunHealthCheckAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _runCheck.Enabled = false;
        _runCcmEval.Enabled = false;
        _statusLabel.Text = $"Reading client health from {computer}…";
        _setStatus($"Reading client health from {computer}…");

        try
        {
            var service = _getService();
            var entries = await Task.Run(() => service.ReadClientHealth(computer), ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _entries.Clear();
            _entries.AddRange(entries);
            DisplayEntries();

            var problems = entries.Count(IsProblem);
            var warnings = entries.Count(IsWarning);
            _statusLabel.Text = problems == 0 && warnings == 0
                ? $"{entries.Count} health checks read from {computer} — no problems found."
                : $"{entries.Count} checks read from {computer}: {problems} problem(s), {warnings} warning(s).";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not read client health: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _runCheck.Enabled = true;
            _runCcmEval.Enabled = true;
        }
    }

    private async Task RunCcmEvalAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Run CCMEval on {computer}?\n\n" +
            "This starts the Configuration Manager health evaluation on the target. " +
            "It can take several minutes and may re-run inventory and evaluation cycles.",
            "Run CCMEval",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);

        if (confirm != DialogResult.Yes)
        {
            _statusLabel.Text = "CCMEval cancelled.";
            return;
        }

        _runCheck.Enabled = false;
        _runCcmEval.Enabled = false;
        _statusLabel.Text = $"Running CCMEval on {computer}…";
        _setStatus($"Running CCMEval on {computer}…");

        try
        {
            var service = _getService();
            var result = await Task.Run(() => service.RunClientHealthEvaluation(computer));
            _auditService.Record(
                "CCMEval",
                computer,
                computer,
                Environment.UserName,
                Environment.MachineName,
                result);
            _statusLabel.Text = $"{result} Re-running the health check in a moment…";
            _setStatus(_statusLabel.Text);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"CCMEval failed: {ex.Message}";
            _setStatus(_statusLabel.Text);
            return;
        }
        finally
        {
            _runCheck.Enabled = true;
            _runCcmEval.Enabled = true;
        }

        await RunHealthCheckAsync();
    }

    private void DisplayEntries()
    {
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var entry in _entries)
        {
            var index = _grid.Rows.Add(entry.Field, entry.Value);
            var row = _grid.Rows[index];
            if (IsProblem(entry))
            {
                row.DefaultCellStyle.ForeColor = Theme.ScaniaRed;
            }
            else if (IsWarning(entry))
            {
                row.DefaultCellStyle.ForeColor = Theme.Warning;
            }
        }

        _grid.ResumeLayout();
        _copyReport.Enabled = _entries.Count > 0;
    }

    private static bool IsProblem(ClientHealthEntry entry) =>
        entry.Value.Contains("not found", StringComparison.OrdinalIgnoreCase)
        || entry.Value.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
        || entry.Value.Contains("denied", StringComparison.OrdinalIgnoreCase)
        || entry.Value.Contains("no report", StringComparison.OrdinalIgnoreCase)
        || entry.Value.Contains("no record", StringComparison.OrdinalIgnoreCase)
        || entry.Value.Contains("failed", StringComparison.OrdinalIgnoreCase);

    private static bool IsWarning(ClientHealthEntry entry) =>
        entry.Value.StartsWith("Yes", StringComparison.OrdinalIgnoreCase)
        || entry.Value.Contains("pending", StringComparison.OrdinalIgnoreCase);

    private void CopyReport()
    {
        if (_entries.Count == 0)
        {
            return;
        }

        var computer = _getCurrentComputer() ?? "unknown";
        var lines = new List<string> { $"Client health — {computer} ({DateTime.Now:yyyy-MM-dd HH:mm})", string.Empty };
        lines.AddRange(_entries.Select(entry => $"{entry.Field}: {entry.Value}"));
        Clipboard.SetText(string.Join(Environment.NewLine, lines));
        _statusLabel.Text = "Health report copied to the clipboard.";
    }
}
