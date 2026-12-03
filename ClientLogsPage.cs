namespace CSLittleHelper;

/// <summary>
/// Full Configuration Manager log viewer (Zander-style): pick any log in CCM\Logs,
/// read the tail, filter lines, follow changes and copy/save the output.
/// </summary>
internal sealed class ClientLogsPage : Panel
{
    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly ComboBox _logCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly NumericUpDown _lineCount = new() { Minimum = 25, Maximum = 5000, Increment = 25, Value = 300, Width = 80 };
    private readonly CheckBox _problemsOnly = new() { Text = "Errors and warnings only", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly CheckBox _follow = new() { Text = "Auto-refresh", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly TextBox _filter = new() { PlaceholderText = "Filter lines…", Width = 220 };
    private readonly ModernButton _refreshList = new() { Text = "Refresh list", Glyph = Theme.GlyphRefresh, Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _read = new() { Text = "Read log", Kind = ButtonKind.Primary, Glyph = Theme.GlyphDocument, Width = 110, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _copy = new() { Text = "Copy", Glyph = Theme.GlyphCopy, Width = 90, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _save = new() { Text = "Save…", Glyph = Theme.GlyphSave, Width = 90, Height = Theme.ButtonHeight, Enabled = false };
    private readonly RichTextBox _output = new()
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
    };
    private readonly Label _statusLabel = new() { Text = "Select a computer and read its client logs.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly System.Windows.Forms.Timer _followTimer = new() { Interval = 10000 };

    private List<ConfigMgrClientLog> _logs = [];
    private List<string> _logLines = [];
    private CancellationTokenSource? _cts;
    private bool _loading;

    public ClientLogsPage(Func<ConfigMgrClientService> getService, Func<string?> getCurrentComputer, Action<string> setStatus)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;

        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
        _followTimer.Tick += async (_, _) => await FollowAsync();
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
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));

        var toolbar = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 10, 16, 10) };
        var toolbarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 6,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
        };
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 236));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 320));

        var logLabel = new Label
        {
            Text = "Log",
            Dock = DockStyle.Fill,
            Font = Theme.Body,
            ForeColor = Theme.Text,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
        };
        _logCombo.Dock = DockStyle.Fill;
        _logCombo.Font = Theme.Body;
        _logCombo.Margin = new Padding(0, 6, 16, 6);

        var linesPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        linesPanel.Controls.Add(new Label
        {
            Text = "Lines",
            AutoSize = true,
            Margin = new Padding(0, 8, 6, 0),
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
        });
        _lineCount.Margin = new Padding(0, 5, 0, 0);
        linesPanel.Controls.Add(_lineCount);

        var options = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        _problemsOnly.Margin = new Padding(0, 9, 0, 0);
        _follow.Margin = new Padding(16, 9, 0, 0);
        options.Controls.AddRange([_problemsOnly, _follow]);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        _refreshList.Margin = new Padding(0, 2, 8, 0);
        _read.Margin = new Padding(0, 2, 8, 0);
        _copy.Margin = new Padding(0, 2, 8, 0);
        _save.Margin = new Padding(0, 2, 0, 0);
        buttons.Controls.AddRange([_refreshList, _read, _copy, _save]);

        toolbarLayout.Controls.Add(logLabel, 0, 0);
        toolbarLayout.Controls.Add(_logCombo, 1, 0);
        toolbarLayout.Controls.Add(linesPanel, 2, 0);
        toolbarLayout.Controls.Add(options, 3, 0);
        toolbarLayout.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface }, 4, 0);
        toolbarLayout.Controls.Add(buttons, 5, 0);
        toolbar.Controls.Add(toolbarLayout);
        layout.Controls.Add(toolbar, 0, 0);

        var filterBar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 4) };
        _filter.Dock = DockStyle.Left;
        _filter.Font = Theme.Body;
        filterBar.Controls.Add(_filter);
        layout.Controls.Add(filterBar, 0, 1);

        var logFrame = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.ControlRadius,
            FillColor = Theme.LogBack,
            BorderColor = Theme.LogBorder,
            DrawBorder = true,
            Padding = new Padding(10, 8, 6, 8),
            Margin = new Padding(0),
        };
        logFrame.Controls.Add(_output);
        layout.Controls.Add(logFrame, 0, 2);

        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 3);

        _refreshList.Click += async (_, _) => await LoadLogListAsync();
        _read.Click += async (_, _) => await ReadLogAsync();
        _copy.Click += (_, _) => CopyOutput();
        _save.Click += (_, _) => SaveOutput();
        _filter.TextChanged += (_, _) => DisplayLines();
        _follow.CheckedChanged += (_, _) => UpdateFollowTimer();
        _logCombo.SelectedIndexChanged += (_, _) =>
        {
            _read.Enabled = _logCombo.SelectedIndex >= 0;
            UpdateFollowTimer();
        };

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _followTimer.Stop();
        _logs = [];
        _logLines = [];
        _logCombo.Items.Clear();
        _output.Clear();
        _copy.Enabled = false;
        _save.Enabled = false;
        _read.Enabled = false;

        if (string.IsNullOrWhiteSpace(computerName))
        {
            _statusLabel.Text = "Select a computer and read its client logs.";
        }
        else
        {
            _statusLabel.Text = $"Target: {computerName}. Load the log list to begin.";
        }
    }

    private async Task LoadLogListAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            return;
        }

        _refreshList.Enabled = false;
        _statusLabel.Text = $"Loading log list from {computer}…";
        _setStatus(_statusLabel.Text);
        try
        {
            var service = _getService();
            var logs = await Task.Run(() => service.ListClientLogs(computer));
            _logs = logs.ToList();

            var current = SelectedLog()?.Name;
            _logCombo.BeginUpdate();
            _logCombo.Items.Clear();
            foreach (var log in _logs)
            {
                _logCombo.Items.Add($"{log.Name}  ·  {log.SizeText}  ·  {log.ModifiedText}");
            }

            if (!string.IsNullOrEmpty(current))
            {
                var index = _logs.FindIndex(log => string.Equals(log.Name, current, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    _logCombo.SelectedIndex = index;
                }
            }

            if (_logCombo.SelectedIndex < 0 && _logCombo.Items.Count > 0)
            {
                _logCombo.SelectedIndex = 0;
            }

            _logCombo.EndUpdate();
            _statusLabel.Text = $"Loaded {_logs.Count} log files from {computer}.";
            _setStatus(_statusLabel.Text);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not list logs: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _refreshList.Enabled = true;
        }
    }

    private async Task ReadLogAsync(bool quiet = false)
    {
        var computer = _getCurrentComputer();
        var log = SelectedLog();
        if (string.IsNullOrWhiteSpace(computer) || log is null)
        {
            _statusLabel.Text = "Select a computer and a log first.";
            return;
        }

        if (_loading)
        {
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _loading = true;
        _read.Enabled = false;
        if (!quiet)
        {
            _statusLabel.Text = $"Reading {log.Name} from {computer}…";
            _setStatus(_statusLabel.Text);
        }

        try
        {
            var service = _getService();
            var problemsOnly = _problemsOnly.Checked;
            var count = (int)_lineCount.Value;
            var lines = await Task.Run(() => service.ReadClientLogTail(computer, log.Name, count, problemsOnly), ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _logLines = lines.ToList();
            var caretAtEnd = _output.SelectionStart >= _output.TextLength - 2;
            DisplayLines(caretAtEnd);
            _loading = false;
            _statusLabel.Text = $"{log.Name}: {_logLines.Count} line(s) from {computer} ({log.SizeText}, modified {log.ModifiedText}).";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not read {log.Name}: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _loading = false;
            _read.Enabled = true;
        }
    }

    private void DisplayLines(bool scrollToEnd = false)
    {
        var filter = _filter.Text.Trim();
        var visible = string.IsNullOrEmpty(filter)
            ? _logLines
            : _logLines.Where(line => line.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        _output.SuspendLayout();
        _output.Text = string.Join(Environment.NewLine, visible);
        _output.ResumeLayout();

        if (scrollToEnd || _output.TextLength < 20000)
        {
            _output.SelectionStart = _output.TextLength;
            _output.ScrollToCaret();
        }

        _copy.Enabled = _output.TextLength > 0;
        _save.Enabled = _output.TextLength > 0;

        if (!string.IsNullOrEmpty(filter))
        {
            _statusLabel.Text = $"{visible.Count} of {_logLines.Count} line(s) match \"{filter}\".";
        }
    }

    private async Task FollowAsync()
    {
        if (!_follow.Checked || _loading)
        {
            return;
        }

        await ReadLogAsync(quiet: true);
    }

    private void UpdateFollowTimer()
    {
        if (_follow.Checked && _logCombo.SelectedIndex >= 0)
        {
            _followTimer.Start();
        }
        else
        {
            _followTimer.Stop();
        }
    }

    private ConfigMgrClientLog? SelectedLog()
    {
        var index = _logCombo.SelectedIndex;
        return index >= 0 && index < _logs.Count ? _logs[index] : null;
    }

    private void CopyOutput()
    {
        if (_output.TextLength == 0)
        {
            return;
        }

        Clipboard.SetText(_output.Text);
        _statusLabel.Text = "Log excerpt copied to the clipboard.";
    }

    private void SaveOutput()
    {
        if (_output.TextLength == 0)
        {
            return;
        }

        var log = SelectedLog();
        using var dialog = new SaveFileDialog
        {
            Title = "Save log excerpt",
            FileName = log?.Name ?? "ccm-log.txt",
            Filter = "Log files (*.log;*.txt)|*.log;*.txt|All files (*.*)|*.*",
            DefaultExt = "log",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            System.IO.File.WriteAllText(dialog.FileName, _output.Text);
            _statusLabel.Text = $"Saved to {dialog.FileName}.";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not save the log: {ex.Message}";
        }
    }
}
