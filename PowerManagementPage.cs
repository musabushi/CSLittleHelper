namespace CSLittleHelper;

/// <summary>
/// Power management page: the active power scheme, available schemes, wake-armed
/// devices, wake timers, sleep blockers and the last wake source of the selected
/// computer. The powercfg output is shown as read-only evidence.
/// </summary>
internal sealed class PowerManagementPage : Panel
{
    private static readonly Color SectionColor = Color.FromArgb(178, 172, 255);
    private static readonly Color WarningColor = Color.FromArgb(255, 200, 120);
    private static readonly Color DangerColor = Color.FromArgb(255, 150, 140);

    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _refresh = new() { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _copy = new() { Text = "Copy report", Glyph = Theme.GlyphCopy, Width = 120, Height = Theme.ButtonHeight, Enabled = false };
    private readonly BufferedGrid _schemes = new();
    private readonly Label _schemesTitle = new() { Text = "Power schemes", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true };
    private readonly Label _detailsTitle = new() { Text = "Wake, sleep and power state", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true };
    private readonly RichTextBox _details = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        WordWrap = false,
        DetectUrls = false,
        HideSelection = false,
        ScrollBars = RichTextBoxScrollBars.Both,
        BorderStyle = BorderStyle.None,
        BackColor = Theme.LogBack,
        ForeColor = Theme.LogText,
        Font = Theme.Mono,
        Margin = new Padding(0),
    };
    private readonly Label _statusLabel = new() { Text = "Select a computer, then read its power state.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private readonly Font _sectionFont;
    private PowerReport? _report;
    private CancellationTokenSource? _cts;

    public PowerManagementPage(Func<ConfigMgrClientService> getService, Func<string?> getCurrentComputer, Action<string> setStatus)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;
        _sectionFont = new Font(Theme.Mono, FontStyle.Bold);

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
            Text = "Power management",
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
                var distance = Math.Max(130, Math.Min(280, split.Height / 3));
                if (split.SplitterDistance != distance)
                {
                    split.SplitterDistance = distance;
                }
            }
        };

        var schemesCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 10, 10), Margin = new Padding(0) };
        var schemesLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        schemesLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        schemesLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _schemesTitle.Margin = new Padding(2, 0, 0, 4);
        schemesLayout.Controls.Add(_schemesTitle, 0, 0);

        _schemes.Dock = DockStyle.Fill;
        _schemes.Columns.Add(new DataGridViewTextBoxColumn { Name = "Active", HeaderText = "Active", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _schemes.Columns.Add(new DataGridViewTextBoxColumn { Name = "Scheme", HeaderText = "Power scheme", FillWeight = 55, SortMode = DataGridViewColumnSortMode.Automatic });
        _schemes.Columns.Add(new DataGridViewTextBoxColumn { Name = "Guid", HeaderText = "GUID", FillWeight = 35, SortMode = DataGridViewColumnSortMode.Automatic });
        _schemes.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                CopyCell(_schemes, e.RowIndex, "Scheme");
            }
        };
        schemesLayout.Controls.Add(_schemes, 0, 1);
        schemesCard.Controls.Add(schemesLayout);
        split.Panel1.Controls.Add(schemesCard);

        var detailsCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 10, 10), Margin = new Padding(0) };
        var detailsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        detailsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        detailsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _detailsTitle.Margin = new Padding(2, 0, 0, 4);
        detailsLayout.Controls.Add(_detailsTitle, 0, 0);
        detailsLayout.Controls.Add(_details, 0, 1);
        detailsCard.Controls.Add(detailsLayout);
        split.Panel2.Controls.Add(detailsCard);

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
        _schemes.Rows.Clear();
        _details.Clear();
        _copy.Enabled = false;

        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then read its power state."
            : "Refresh to read the active scheme, wake timers and sleep blockers.";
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
        _statusLabel.Text = $"Reading power state from {computer}.";
        _setStatus(_statusLabel.Text);

        try
        {
            var service = _getService();
            var report = await Task.Run(() => service.ReadPowerState(computer), ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _report = report;
            DisplaySchemes();
            DisplayDetails();

            _copy.Enabled = true;
            _statusLabel.Text =
                $"Active scheme: {report.ActiveScheme}. {report.WakeArmedDevices.Count} wake-armed device(s), " +
                $"{report.Schemes.Count} power scheme(s) on {computer}.";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not read the power state: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _refresh.Enabled = true;
        }
    }

    private void DisplaySchemes()
    {
        _schemes.SuspendLayout();
        _schemes.Rows.Clear();
        if (_report is not null)
        {
            foreach (var scheme in _report.Schemes)
            {
                var index = _schemes.Rows.Add(scheme.Active ? "Yes" : string.Empty, scheme.Name, scheme.Guid);
                if (scheme.Active)
                {
                    _schemes.Rows[index].DefaultCellStyle.ForeColor = Theme.Accent;
                    _schemes.Rows[index].DefaultCellStyle.Font = Theme.BodyStrong;
                }
            }
        }

        _schemes.ResumeLayout();
        _schemesTitle.Text = $"Power schemes ({_report?.Schemes.Count ?? 0})";
    }

    private void DisplayDetails()
    {
        _details.Clear();
        if (_report is null)
        {
            return;
        }

        AppendSection("SYSTEM");
        var active = string.IsNullOrWhiteSpace(_report.ActiveGuid)
            ? _report.ActiveScheme
            : $"{_report.ActiveScheme} ({_report.ActiveGuid})";
        AppendLine($"  Active scheme       {active}");
        AppendLine($"  Uptime              {_report.Uptime}");
        AppendLine($"  Last boot           {_report.LastBoot}");
        AppendLine($"  Battery             {_report.Battery}");
        AppendLine($"  Fast startup        {_report.FastStartup}");
        AppendLine(string.Empty);

        AppendSection($"WAKE-ARMED DEVICES ({_report.WakeArmedDevices.Count})");
        if (_report.WakeArmedDevices.Count == 0)
        {
            AppendLine("  No wake-armed devices.");
        }
        else
        {
            foreach (var device in _report.WakeArmedDevices)
            {
                AppendLine($"  {device}");
            }
        }

        AppendLine(string.Empty);
        AppendSection("SLEEP BLOCKERS - powercfg /requests");
        AppendBlock(_report.SleepBlockers);

        AppendLine(string.Empty);
        AppendSection("WAKE TIMERS - powercfg /waketimers");
        AppendBlock(_report.WakeTimers);

        AppendLine(string.Empty);
        AppendSection("LAST WAKE - powercfg /lastwake");
        AppendBlock(_report.LastWake);
    }

    private void AppendSection(string text)
    {
        _details.SelectionStart = _details.TextLength;
        _details.SelectionLength = 0;
        _details.SelectionColor = SectionColor;
        _details.SelectionFont = _sectionFont;
        _details.AppendText(text + Environment.NewLine);
        _details.SelectionFont = _details.Font;
        _details.SelectionColor = Theme.LogText;
        _details.ScrollToCaret();
    }

    private void AppendBlock(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            AppendLine("  (no output)");
            return;
        }

        var color = Theme.LogText;
        if (text.Contains("0x490", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Access is denied", StringComparison.OrdinalIgnoreCase))
        {
            color = WarningColor;
        }
        else if (text.Contains("failed", StringComparison.OrdinalIgnoreCase))
        {
            color = DangerColor;
        }

        foreach (var line in text.Split('\n'))
        {
            AppendLine("  " + line.TrimEnd('\r'), color);
        }
    }

    private void AppendLine(string text, Color? color = null)
    {
        _details.SelectionStart = _details.TextLength;
        _details.SelectionLength = 0;
        _details.SelectionColor = color ?? Theme.LogText;
        _details.AppendText(text + Environment.NewLine);
        _details.ScrollToCaret();
    }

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
            $"Power management - {computer}",
            $"Captured {DateTime.Now:yyyy-MM-dd HH:mm}",
            string.Empty,
            "Power schemes",
        };
        lines.AddRange(_report.Schemes.Select(scheme =>
            $"{(scheme.Active ? "*" : " ")} {scheme.Name}\t{scheme.Guid}"));
        lines.Add(string.Empty);
        lines.Add("SYSTEM");
        lines.Add($"  Active scheme       {_report.ActiveScheme} ({_report.ActiveGuid})");
        lines.Add($"  Uptime              {_report.Uptime}");
        lines.Add($"  Last boot           {_report.LastBoot}");
        lines.Add($"  Battery             {_report.Battery}");
        lines.Add($"  Fast startup        {_report.FastStartup}");
        lines.Add(string.Empty);
        lines.Add($"WAKE-ARMED DEVICES ({_report.WakeArmedDevices.Count})");
        if (_report.WakeArmedDevices.Count == 0)
        {
            lines.Add("  No wake-armed devices.");
        }
        else
        {
            lines.AddRange(_report.WakeArmedDevices.Select(device => $"  {device}"));
        }
        lines.Add(string.Empty);
        lines.Add("SLEEP BLOCKERS - powercfg /requests");
        lines.Add(_report.SleepBlockers);
        lines.Add(string.Empty);
        lines.Add("WAKE TIMERS - powercfg /waketimers");
        lines.Add(_report.WakeTimers);
        lines.Add(string.Empty);
        lines.Add("LAST WAKE - powercfg /lastwake");
        lines.Add(_report.LastWake);

        Clipboard.SetText(string.Join(Environment.NewLine, lines));
        _statusLabel.Text = "Power report copied to the clipboard.";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _sectionFont.Dispose();
        }

        base.Dispose(disposing);
    }
}
