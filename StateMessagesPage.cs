namespace CSLittleHelper;

/// <summary>
/// State messages page (Zander-style client state messages): the most recent
/// CCM_StateMsg entries with friendly topic and state names, plus full details.
/// </summary>
internal sealed class StateMessagesPage : Panel
{
    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _refresh = new() { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _copy = new() { Text = "Copy", Glyph = Theme.GlyphCopy, Width = 90, Height = Theme.ButtonHeight, Enabled = false };
    private readonly CheckBox _problemsOnly = new() { Text = "Problems only", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly TextBox _filter = new() { PlaceholderText = "Filter topic, state or details…", Width = 300 };
    private readonly BufferedGrid _grid = new();
    private readonly TextBox _details = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        WordWrap = true,
        ScrollBars = ScrollBars.Vertical,
        BorderStyle = BorderStyle.None,
        BackColor = Theme.LogBack,
        ForeColor = Theme.LogText,
        Font = Theme.Mono,
    };
    private readonly Label _statusLabel = new() { Text = "Select a computer, then load its state messages.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private List<ClientStateMessage> _messages = [];
    private CancellationTokenSource? _cts;

    public StateMessagesPage(Func<ConfigMgrClientService> getService, Func<string?> getCurrentComputer, Action<string> setStatus)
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
            RowCount = 6,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        var toolbar = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 10, 16, 10) };
        var toolbarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
        };
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));

        var title = new Label
        {
            Text = "State messages",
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

        var options = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        _problemsOnly.Margin = new Padding(12, 9, 0, 0);
        options.Controls.Add(_problemsOnly);

        toolbarLayout.Controls.Add(title, 0, 0);
        toolbarLayout.Controls.Add(buttons, 1, 0);
        toolbarLayout.Controls.Add(options, 2, 0);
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
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Time", HeaderText = "Time", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Topic", HeaderText = "Topic", FillWeight = 17, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "State", HeaderText = "State", FillWeight = 17, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Details", HeaderText = "Details", FillWeight = 40, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Sent", HeaderText = "Sent", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.ReadOnly = true;
        _grid.SelectionChanged += (_, _) => ShowSelectedDetails();
        gridCard.Controls.Add(_grid);
        layout.Controls.Add(gridCard, 0, 3);

        var detailsFrame = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.ControlRadius,
            FillColor = Theme.LogBack,
            BorderColor = Theme.LogBorder,
            DrawBorder = true,
            Padding = new Padding(10, 8, 6, 8),
            Margin = new Padding(0),
        };
        detailsFrame.Controls.Add(_details);
        layout.Controls.Add(detailsFrame, 0, 4);

        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 5);

        _refresh.Click += async (_, _) => await LoadAsync();
        _copy.Click += (_, _) => CopySelected();
        _problemsOnly.CheckedChanged += (_, _) => DisplayMessages();
        _filter.TextChanged += (_, _) => DisplayMessages();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _messages = [];
        _grid.Rows.Clear();
        _details.Clear();
        _copy.Enabled = false;

        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then load its state messages."
            : "Refresh to read the most recent state messages.";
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
        _statusLabel.Text = $"Reading state messages from {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var service = _getService();
            var messages = await Task.Run(() => service.ReadStateMessages(computer), ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _messages = messages.ToList();
            DisplayMessages();

            var problems = _messages.Count(message => IsProblem(message));
            _statusLabel.Text = _messages.Count == 0
                ? $"No state messages are stored on {computer}."
                : $"{_messages.Count} state message(s) on {computer}: {problems} problem(s).";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not read state messages: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _refresh.Enabled = true;
        }
    }

    private void DisplayMessages()
    {
        var filter = _filter.Text.Trim();
        var problemsOnly = _problemsOnly.Checked;
        var visible = _messages
            .Where(message => !problemsOnly || IsProblem(message))
            .Where(message => filter.Length == 0 ||
                TopicName(message.TopicType).Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                StateName(message.TopicType, message.StateId).Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                message.Details.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                message.TopicId.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var message in visible)
        {
            var details = message.Details.Replace('\r', ' ').Replace('\n', ' ');
            if (details.Length > 160)
            {
                details = details[..160] + "…";
            }

            var index = _grid.Rows.Add(
                message.Time,
                TopicName(message.TopicType),
                StateName(message.TopicType, message.StateId),
                details,
                message.Sent ? "Yes" : "No");
            if (IsProblem(message))
            {
                _grid.Rows[index].DefaultCellStyle.ForeColor = Theme.ScaniaRed;
            }
            else if (IsWarning(message))
            {
                _grid.Rows[index].DefaultCellStyle.ForeColor = Theme.Warning;
            }
        }

        _grid.ResumeLayout();
        _copy.Enabled = _grid.Rows.Count > 0;
        ShowSelectedDetails();

        if (filter.Length > 0 || problemsOnly)
        {
            _statusLabel.Text = $"{visible.Count} of {_messages.Count} message(s) shown.";
        }
    }

    private void ShowSelectedDetails()
    {
        var message = SelectedMessage();
        if (message is null)
        {
            _details.Clear();
            return;
        }

        _details.Text =
            $"Time:       {message.Time}" + Environment.NewLine +
            $"Topic:      {TopicName(message.TopicType)} ({message.TopicType})" + Environment.NewLine +
            $"State:      {StateName(message.TopicType, message.StateId)} ({message.StateId})" + Environment.NewLine +
            $"Topic ID:   {message.TopicId}" + Environment.NewLine +
            $"Sent:       {(message.Sent ? "Yes" : "No")}" + Environment.NewLine +
            Environment.NewLine +
            message.Details;
        _details.SelectionStart = 0;
        _details.ScrollToCaret();
    }

    private ClientStateMessage? SelectedMessage()
    {
        if (_grid.CurrentRow is null || _grid.CurrentRow.Index < 0)
        {
            return null;
        }

        var time = Convert.ToString(_grid.CurrentRow.Cells["Time"].Value) ?? string.Empty;
        var topic = Convert.ToString(_grid.CurrentRow.Cells["Topic"].Value) ?? string.Empty;
        var state = Convert.ToString(_grid.CurrentRow.Cells["State"].Value) ?? string.Empty;
        return _messages.FirstOrDefault(message =>
            message.Time == time &&
            TopicName(message.TopicType) == topic &&
            StateName(message.TopicType, message.StateId) == state);
    }

    private void CopySelected()
    {
        if (_details.TextLength == 0)
        {
            return;
        }

        Clipboard.SetText(_details.Text);
        _statusLabel.Text = "State message copied to the clipboard.";
    }

    private static bool IsProblem(ClientStateMessage message)
    {
        var state = StateName(message.TopicType, message.StateId);
        return state.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
               state.Contains("error", StringComparison.OrdinalIgnoreCase) ||
               state.Contains("non-compliant", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWarning(ClientStateMessage message)
    {
        var state = StateName(message.TopicType, message.StateId);
        return state.Contains("pending", StringComparison.OrdinalIgnoreCase) ||
               state.Contains("waiting", StringComparison.OrdinalIgnoreCase) ||
               state.Contains("retry", StringComparison.OrdinalIgnoreCase) ||
               state.Contains("conflict", StringComparison.OrdinalIgnoreCase) ||
               state.Contains("unknown", StringComparison.OrdinalIgnoreCase);
    }

    private static string TopicName(int topicType) => topicType switch
    {
        100 => "Client framework",
        300 => "Update compliance",
        301 => "Update enforcement",
        302 => "Update evaluation",
        400 => "Update detection",
        401 => "CI compliance",
        402 => "CI enforcement",
        500 => "Update detection",
        501 => "Update scan",
        700 => "Resync",
        701 => "Heartbeat",
        702 => "CKD update",
        800 => "Client deployment",
        801 => "Device client deployment",
        810 => "Co-management",
        820 => "Windows Update for Business",
        1000 => "Client framework",
        1700 => "Application",
        1702 => "Application enforcement",
        5000 => "Certificate enrollment",
        _ => $"Topic {topicType}",
    };

    private static string StateName(int topicType, int stateId) => (topicType, stateId) switch
    {
        (300, 1) => "Compliant",
        (300, 2) => "Non-compliant",
        (300, 3) => "Conflict detected",
        (301, 1) => "Installing updates",
        (301, 2) => "Waiting for restart",
        (301, 3) => "Waiting for another installation",
        (301, 4) => "Successfully installed updates",
        (301, 5) => "Pending system restart",
        (301, 6) => "Failed to install updates",
        (301, 7) => "Downloading updates",
        (301, 8) => "Downloaded updates",
        (301, 9) => "Failed to download updates",
        (301, 10) => "Waiting for maintenance window",
        (302, 1) => "Evaluation activated",
        (302, 2) => "Evaluation succeeded",
        (302, 3) => "Evaluation failed",
        (400, 1) => "Not required",
        (400, 2) => "Not detected",
        (400, 3) => "Detected",
        (401, 1) => "Compliant",
        (401, 2) => "Non-compliant",
        (401, 3) => "Conflict detected",
        (401, 4) => "Error",
        (401, 5) => "Not applicable",
        (401, 6) => "Not detected",
        (401, 7) => "Enforced",
        (402, 1) => "Enforcement started",
        (402, 2) => "Waiting for content",
        (402, 3) => "Waiting for another installation",
        (402, 4) => "Waiting for maintenance window",
        (402, 5) => "Restart required before install",
        (402, 6) => "General failure",
        (402, 7) => "Pending installation",
        (402, 8) => "Installing",
        (402, 9) => "Pending system restart",
        (402, 10) => "Successfully installed",
        (402, 11) => "Failed to install",
        (402, 12) => "Downloading",
        (402, 13) => "Downloaded",
        (402, 14) => "Failed to download",
        (500, 1) => "Update not required",
        (500, 2) => "Update required",
        (500, 3) => "Update installed",
        (501, 1) => "Scan waiting for catalog",
        (501, 2) => "Scan running",
        (501, 3) => "Scan complete",
        (501, 4) => "Scan pending retry",
        (501, 5) => "Scan failed",
        (501, 6) => "Scan completed with errors",
        (800, 100) => "Client deployment started",
        (800, 400) => "Client deployment succeeded",
        (800, 401) => "Deployment succeeded, reboot required",
        (800, 500) => "Client assignment started",
        (800, 700) => "Client assignment succeeded",
        (1702, 1000) => "Configuration item succeeded",
        (1702, 2000) => "Configuration item in progress",
        (1702, 3000) => "Requirements not met",
        (1702, 5000) => "Configuration item error",
        _ => $"State {stateId}",
    };
}
