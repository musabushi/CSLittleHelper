namespace CSLittleHelper;

/// <summary>
/// Microsoft Defender page: protection status, signature age, exclusions and the
/// recent threat detection history of the selected computer.
/// </summary>
internal sealed class DefenderPage : Panel
{
    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _refresh = new() { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _copy = new() { Text = "Copy report", Glyph = Theme.GlyphCopy, Width = 120, Height = Theme.ButtonHeight, Enabled = false };
    private readonly BufferedGrid _status = new();
    private readonly BufferedGrid _detections = new();
    private readonly Label _statusTitle = new() { Text = "Protection status", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true };
    private readonly Label _detectionsTitle = new() { Text = "Recent detections", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true };
    private readonly Label _statusLabel = new() { Text = "Select a computer, then load its Defender status.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private DefenderReport? _report;
    private CancellationTokenSource? _cts;

    public DefenderPage(Func<ConfigMgrClientService> getService, Func<string?> getCurrentComputer, Action<string> setStatus)
    {
        _getService = getService;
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
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 256));

        var title = new Label
        {
            Text = "Microsoft Defender",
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
        _copy.Margin = new Padding(0);
        buttons.Controls.AddRange([_refresh, _copy]);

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

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BackColor = Theme.Page,
            Margin = new Padding(0),
        };
        split.SizeChanged += (_, _) =>
        {
            if (split.Height > 300)
            {
                var distance = Math.Max(160, Math.Min(340, split.Height / 2));
                if (split.SplitterDistance != distance)
                {
                    split.SplitterDistance = distance;
                }
            }
        };

        var statusCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 10, 10), Margin = new Padding(0) };
        var statusLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        statusLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        statusLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _statusTitle.Margin = new Padding(2, 0, 0, 4);
        statusLayout.Controls.Add(_statusTitle, 0, 0);

        _status.Dock = DockStyle.Fill;
        _status.Columns.Add(new DataGridViewTextBoxColumn { Name = "Field", HeaderText = "Check", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _status.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Result", FillWeight = 70, SortMode = DataGridViewColumnSortMode.Automatic });
        _status.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                CopyCell(_status, e.RowIndex, "Value");
            }
        };
        statusLayout.Controls.Add(_status, 0, 1);
        statusCard.Controls.Add(statusLayout);
        split.Panel1.Controls.Add(statusCard);

        var detectionsCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 10, 10), Margin = new Padding(0) };
        var detectionsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        detectionsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        detectionsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _detectionsTitle.Margin = new Padding(2, 0, 0, 4);
        detectionsLayout.Controls.Add(_detectionsTitle, 0, 0);

        _detections.Dock = DockStyle.Fill;
        _detections.Columns.Add(new DataGridViewTextBoxColumn { Name = "Time", HeaderText = "Detected", FillWeight = 16, SortMode = DataGridViewColumnSortMode.Automatic });
        _detections.Columns.Add(new DataGridViewTextBoxColumn { Name = "Threat", HeaderText = "Threat", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _detections.Columns.Add(new DataGridViewTextBoxColumn { Name = "Severity", HeaderText = "Severity", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _detections.Columns.Add(new DataGridViewTextBoxColumn { Name = "Action", HeaderText = "Action", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _detections.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _detections.Columns.Add(new DataGridViewTextBoxColumn { Name = "Resource", HeaderText = "Resource", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
        _detections.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                CopyCell(_detections, e.RowIndex, "Resource");
            }
        };
        detectionsLayout.Controls.Add(_detections, 0, 1);
        detectionsCard.Controls.Add(detectionsLayout);
        split.Panel2.Controls.Add(detectionsCard);

        layout.Controls.Add(split, 0, 2);

        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 3);

        _refresh.Click += async (_, _) => await LoadAsync();
        _copy.Click += (_, _) => CopyReport();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _report = null;
        _status.Rows.Clear();
        _detections.Rows.Clear();
        _copy.Enabled = false;

        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then load its Defender status."
            : "Refresh to read Microsoft Defender status and detections.";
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
        _copy.Enabled = false;
        _statusLabel.Text = $"Reading Microsoft Defender from {computer}.";
        _setStatus(_statusLabel.Text);

        try
        {
            var service = _getService();
            var report = await Task.Run(() => service.ReadDefenderStatus(computer), ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _report = report;
            DisplayStatus();
            DisplayDetections();

            var problems = report.Status.Count(entry => IsProblem(entry.Health));
            _statusLabel.Text = $"{report.Status.Count} check(s) on {computer}: {problems} warning(s), {report.Detections.Count} detection(s).";
            if (report.Status.Count > 0 && report.Status[0].Field == "Defender provider")
            {
                _statusLabel.Text += " Defender status was not available on the target.";
            }

            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not read Microsoft Defender: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _refresh.Enabled = true;
            _copy.Enabled = _report is not null;
        }
    }

    private void DisplayStatus()
    {
        _status.SuspendLayout();
        _status.Rows.Clear();
        if (_report is not null)
        {
            foreach (var entry in _report.Status)
            {
                var index = _status.Rows.Add(entry.Field, entry.Value);
                var color = HealthColor(entry.Health);
                if (color.HasValue)
                {
                    _status.Rows[index].DefaultCellStyle.ForeColor = color.Value;
                }
            }
        }

        _status.ResumeLayout();
        _statusTitle.Text = $"Protection status ({_report?.Status.Count ?? 0})";
    }

    private void DisplayDetections()
    {
        _detections.SuspendLayout();
        _detections.Rows.Clear();
        if (_report is not null)
        {
            foreach (var detection in _report.Detections)
            {
                var index = _detections.Rows.Add(
                    detection.Time.Length == 0 ? "-" : detection.Time,
                    detection.Threat,
                    detection.Severity,
                    detection.Action,
                    detection.Status,
                    detection.Resource);
                if (detection.Severity is "High" or "Severe")
                {
                    _detections.Rows[index].DefaultCellStyle.ForeColor = Theme.Danger;
                }
                else if (detection.Severity == "Moderate")
                {
                    _detections.Rows[index].DefaultCellStyle.ForeColor = Theme.Warning;
                }
            }
        }

        _detections.ResumeLayout();
        _detectionsTitle.Text = _report is null || _report.Detections.Count == 0
            ? "Recent detections (none)"
            : $"Recent detections ({_report.Detections.Count})";
    }

    private static bool IsProblem(string health) =>
        health is "Bad" or "Warning";

    private static Color? HealthColor(string health) => health switch
    {
        "Bad" => Theme.Danger,
        "Warning" => Theme.Warning,
        _ => null,
    };

    private void CopyCell(BufferedGrid grid, int rowIndex, string columnName)
    {
        var value = Convert.ToString(grid.Rows[rowIndex].Cells[columnName].Value) ?? string.Empty;
        if (value.Length == 0)
        {
            return;
        }

        Clipboard.SetText(value);
        _statusLabel.Text = $"{columnName} copied to the clipboard.";
    }

    private void CopyReport()
    {
        if (_report is null)
        {
            return;
        }

        var computer = _getCurrentComputer();
        var lines = new List<string>
        {
            $"Microsoft Defender - {computer}",
            $"Captured {DateTime.Now:yyyy-MM-dd HH:mm}",
            string.Empty,
            "Protection status",
        };
        lines.AddRange(_report.Status.Select(entry => $"{entry.Field}\t{entry.Value}"));
        lines.Add(string.Empty);
        lines.Add($"Recent detections ({_report.Detections.Count})");
        lines.AddRange(_report.Detections.Select(detection =>
            $"{detection.Time}\t{detection.Threat}\t{detection.Severity}\t{detection.Action}\t{detection.Status}\t{detection.Resource}"));

        Clipboard.SetText(string.Join(Environment.NewLine, lines));
        _statusLabel.Text = "Defender report copied to the clipboard.";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }

        base.Dispose(disposing);
    }
}
