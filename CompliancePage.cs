namespace CSLittleHelper;

/// <summary>
/// Compliance page (Zander-style DCM view): deployed configuration baselines,
/// their last compliance state, and a confirmed evaluation trigger.
/// </summary>
internal sealed class CompliancePage : Panel
{
    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly AuditService _auditService;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _refresh = new() { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _evaluateSelected = new() { Text = "Evaluate selected…", Glyph = Theme.GlyphPlay, Width = 170, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _evaluateAll = new() { Text = "Evaluate all…", Glyph = Theme.GlyphPlay, Width = 140, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _copy = new() { Text = "Copy", Glyph = Theme.GlyphCopy, Width = 90, Height = Theme.ButtonHeight, Enabled = false };
    private readonly TextBox _filter = new() { PlaceholderText = "Filter baselines…", Width = 260 };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Select a computer, then load the deployed baselines.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private List<ClientBaseline> _baselines = [];
    private CancellationTokenSource? _cts;

    public CompliancePage(Func<ConfigMgrClientService> getService, Func<string?> getCurrentComputer, Action<string> setStatus, AuditService auditService)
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
            RowCount = 5,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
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
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 536));

        var title = new Label
        {
            Text = "Compliance",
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
        _refresh.Margin = new Padding(0, 0, 8, 0);
        _evaluateSelected.Margin = new Padding(0, 0, 8, 0);
        _evaluateAll.Margin = new Padding(0, 0, 8, 0);
        _copy.Margin = new Padding(0);
        buttons.Controls.AddRange([_refresh, _evaluateSelected, _evaluateAll, _copy]);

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

        var filterBar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 3, 4, 3) };
        _filter.Dock = DockStyle.Left;
        _filter.Font = Theme.Body;
        filterBar.Controls.Add(_filter);
        layout.Controls.Add(filterBar, 0, 2);

        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Baseline", HeaderText = "Baseline", FillWeight = 46, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Target", HeaderText = "Target", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "State", HeaderText = "Compliance", FillWeight = 16, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Version", HeaderText = "Version", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastEvaluation", HeaderText = "Last evaluated", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.ReadOnly = true;
        _grid.SelectionChanged += (_, _) => UpdateSelectionButtons();
        gridCard.Controls.Add(_grid);
        layout.Controls.Add(gridCard, 0, 3);

        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 4);

        _refresh.Click += async (_, _) => await LoadAsync();
        _evaluateSelected.Click += async (_, _) => await EvaluateAsync(SelectedBaseline()?.DisplayName, "selected baseline");
        _evaluateAll.Click += async (_, _) => await EvaluateAsync(null, "all baselines");
        _copy.Click += (_, _) => CopyReport();
        _filter.TextChanged += (_, _) => DisplayBaselines();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _baselines = [];
        _grid.Rows.Clear();
        _copy.Enabled = false;
        UpdateSelectionButtons();

        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then load the deployed baselines."
            : "Refresh to read the deployed configuration baselines.";
    }

    private async Task LoadAsync()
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

        _refresh.Enabled = false;
        _evaluateAll.Enabled = false;
        _evaluateSelected.Enabled = false;
        _statusLabel.Text = $"Reading compliance baselines from {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var service = _getService();
            var baselines = await Task.Run(() => service.ReadComplianceBaselines(computer), ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _baselines = baselines.ToList();
            DisplayBaselines();

            var problems = _baselines.Count(baseline => IsProblem(baseline.Compliance));
            _statusLabel.Text = _baselines.Count == 0
                ? $"No configuration baselines are deployed to {computer}."
                : $"{_baselines.Count} baseline(s) on {computer}: {problems} non-compliant or in error.";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not read compliance baselines: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _refresh.Enabled = true;
            _evaluateAll.Enabled = _baselines.Count > 0;
            UpdateSelectionButtons();
        }
    }

    private void DisplayBaselines()
    {
        var filter = _filter.Text.Trim();
        var visible = string.IsNullOrEmpty(filter)
            ? _baselines
            : _baselines
                .Where(baseline =>
                    baseline.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    baseline.Compliance.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    baseline.Target.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .ToList();

        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var baseline in visible)
        {
            var index = _grid.Rows.Add(
                baseline.DisplayName.Length == 0 ? baseline.Name : baseline.DisplayName,
                baseline.Target,
                baseline.Compliance,
                baseline.Version,
                baseline.LastEvaluation.Length == 0 ? "—" : baseline.LastEvaluation);
            if (IsProblem(baseline.Compliance))
            {
                _grid.Rows[index].DefaultCellStyle.ForeColor = Theme.ScaniaRed;
            }
            else if (IsWarning(baseline.Compliance))
            {
                _grid.Rows[index].DefaultCellStyle.ForeColor = Theme.Warning;
            }
        }

        _grid.ResumeLayout();
        _copy.Enabled = _baselines.Count > 0;
        if (!string.IsNullOrEmpty(filter))
        {
            _statusLabel.Text = $"{visible.Count} of {_baselines.Count} baseline(s) match \"{filter}\".";
        }
    }

    private async Task EvaluateAsync(string? baselineName, string scope)
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Request a compliance evaluation of {scope} on {computer}?\n\n" +
            "This starts the settings management agent on the target. It can re-run " +
            "detection and remediation scripts defined in the baseline.",
            "Evaluate compliance",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);

        if (confirm != DialogResult.Yes)
        {
            _statusLabel.Text = "Compliance evaluation cancelled.";
            return;
        }

        _refresh.Enabled = false;
        _evaluateAll.Enabled = false;
        _evaluateSelected.Enabled = false;
        _statusLabel.Text = $"Requesting baseline evaluation on {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var service = _getService();
            var result = await Task.Run(() => service.EvaluateComplianceBaselines(computer, baselineName));
            _auditService.Record(
                "Baseline evaluation",
                computer,
                computer,
                Environment.UserName,
                Environment.MachineName,
                $"{scope}: {result}");
            _statusLabel.Text = result;
            _setStatus(result);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Compliance evaluation failed: {ex.Message}";
            _setStatus(_statusLabel.Text);
            return;
        }
        finally
        {
            _refresh.Enabled = true;
            _evaluateAll.Enabled = _baselines.Count > 0;
            UpdateSelectionButtons();
        }

        await LoadAsync();
    }

    private ClientBaseline? SelectedBaseline()
    {
        if (_grid.CurrentRow is null || _grid.CurrentRow.Index < 0)
        {
            return null;
        }

        var name = Convert.ToString(_grid.CurrentRow.Cells["Baseline"].Value) ?? string.Empty;
        return _baselines.FirstOrDefault(baseline =>
            string.Equals(baseline.DisplayName.Length == 0 ? baseline.Name : baseline.DisplayName, name, StringComparison.OrdinalIgnoreCase));
    }

    private void UpdateSelectionButtons()
    {
        _evaluateSelected.Enabled = _baselines.Count > 0 && _grid.Rows.Count > 0 && _grid.CurrentRow is not null;
    }

    private void CopyReport()
    {
        if (_baselines.Count == 0)
        {
            return;
        }

        var lines = new List<string>
        {
            $"Compliance baselines — {_getCurrentComputer()}",
            $"Captured {DateTime.Now:yyyy-MM-dd HH:mm}",
            string.Empty,
        };
        lines.AddRange(_baselines.Select(baseline =>
            $"{baseline.DisplayName}\t{baseline.Target}\t{baseline.Compliance}\t{baseline.LastEvaluation}"));

        Clipboard.SetText(string.Join(Environment.NewLine, lines));
        _statusLabel.Text = "Compliance report copied to the clipboard.";
    }

    private static bool IsProblem(string compliance) =>
        compliance.Contains("non-compliant", StringComparison.OrdinalIgnoreCase) ||
        compliance.Contains("error", StringComparison.OrdinalIgnoreCase);

    private static bool IsWarning(string compliance) =>
        compliance.Contains("conflict", StringComparison.OrdinalIgnoreCase) ||
        compliance.Contains("unknown", StringComparison.OrdinalIgnoreCase) ||
        compliance.Contains("not evaluated", StringComparison.OrdinalIgnoreCase);
}
