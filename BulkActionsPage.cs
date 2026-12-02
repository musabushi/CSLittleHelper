using Krypton.Toolkit;

namespace CSLittleHelper;

/// <summary>
/// Runs a confirmed action against several directory objects or Configuration
/// Manager clients at once. Every target is processed sequentially so a single
/// unreachable client cannot stall the whole batch, and each attempt is written
/// to the audit log.
/// </summary>
internal sealed class BulkActionsPage : Panel
{
    private enum BulkKind { Users, Computers }

    private readonly Func<string, DirectoryService> _directoryFactory;
    private readonly Func<string> _serverProvider;
    private readonly Func<ClientCenterConnectionSettings> _connectionProvider;
    private readonly AuditService _auditService;
    private readonly Action<string> _setStatus;

    private readonly TextBox _search = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.FixedSingle,
        Font = Theme.BodyMedium,
        BackColor = Theme.Surface,
        ForeColor = Theme.Text,
        PlaceholderText = "Search users or computers (at least 2 characters)",
    };

    private readonly SegmentedControl _kindSwitch = new("Users", "Computers");
    private readonly ModernButton _searchButton = new() { Text = "Search", Glyph = Theme.GlyphSearch, Kind = ButtonKind.Primary, AutoSizeToContent = false, Width = 116 };
    private readonly ModernButton _selectAll = new() { Text = "Select all", Kind = ButtonKind.Ghost };
    private readonly ModernButton _selectNone = new() { Text = "Clear selection", Kind = ButtonKind.Ghost };
    private readonly ComboBox _action = new()
    {
        Width = 250,
        DropDownStyle = ComboBoxStyle.DropDownList,
        Font = Theme.BodyMedium,
        BackColor = Theme.Surface,
        ForeColor = Theme.Text,
        FlatStyle = FlatStyle.Flat,
    };

    private readonly ModernButton _run = new() { Text = "Run action", Kind = ButtonKind.Primary, Enabled = false };
    private readonly ModernButton _stop = new() { Text = "Stop", Kind = ButtonKind.Danger, Enabled = false };
    private readonly Label _summary = new()
    {
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Font = Theme.CaptionStrong,
        ForeColor = Theme.TextSecondary,
        Text = "Search to load targets.",
    };

    private readonly Label _statusLine = new()
    {
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Font = Theme.Small,
        ForeColor = Theme.TextSecondary,
        Text = "Bulk actions run one target at a time. Up to 200 results are loaded per search.",
    };

    private readonly BufferedGrid _grid = new();
    private readonly ProgressBar _progress = new()
    {
        Dock = DockStyle.Fill,
        Height = 8,
        Style = ProgressBarStyle.Continuous,
        Visible = false,
    };

    private BulkKind _lastKind = BulkKind.Users;
    private bool _busy;
    private volatile bool _stopRequested;

    public BulkActionsPage(
        Func<string, DirectoryService> directoryFactory,
        Func<string> serverProvider,
        Func<ClientCenterConnectionSettings> connectionProvider,
        AuditService auditService,
        Action<string> setStatus)
    {
        _directoryFactory = directoryFactory;
        _serverProvider = serverProvider;
        _connectionProvider = connectionProvider;
        _auditService = auditService;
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
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

        layout.Controls.Add(BuildSearchBar(), 0, 0);
        layout.Controls.Add(BuildActionBar(), 0, 1);
        layout.Controls.Add(BuildGridCard(), 0, 2);
        layout.Controls.Add(BuildFooter(), 0, 3);
        Controls.Add(layout);

        _kindSwitch.SelectedIndexChanged += (_, _) =>
        {
            // Results from the other object type cannot be acted on, so clear
            // them instead of risking a user DN being treated as a host name.
            if (!_busy)
            {
                ClearResults();
            }

            UpdateActions();
        };
        _searchButton.Click += async (_, _) => await SearchAsync();
        _search.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            e.SuppressKeyPress = true;
            await SearchAsync();
        };
        _selectAll.Click += (_, _) => SetAllChecked(true);
        _selectNone.Click += (_, _) => SetAllChecked(false);
        _run.Click += async (_, _) => await RunAsync();
        _stop.Click += (_, _) =>
        {
            _stopRequested = true;
            _statusLine.Text = "Stopping after the current target…";
        };
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell)
            {
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _grid.CellValueChanged += (_, _) => UpdateSelectionState();
        _grid.CellContentClick += (_, _) => UpdateSelectionState();
    }

    private Control BuildSearchBar()
    {
        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = Theme.Page,
            Margin = new Padding(0),
            Padding = new Padding(0, 2, 0, 10),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _search.Margin = new Padding(0, 0, Theme.SpacingSm, 0);
        _kindSwitch.Margin = new Padding(0, 0, Theme.SpacingSm, 0);
        _searchButton.Margin = new Padding(0, 0, Theme.SpacingSm, 0);
        _selectAll.Margin = new Padding(0, 0, 4, 0);
        _selectNone.Margin = new Padding(0);

        host.Controls.Add(_search, 0, 0);
        host.Controls.Add(_kindSwitch, 1, 0);
        host.Controls.Add(_searchButton, 2, 0);
        host.Controls.Add(_selectAll, 3, 0);
        host.Controls.Add(_selectNone, 4, 0);
        return host;
    }

    private Control BuildActionBar()
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            FillColor = Theme.Surface,
            BorderColor = Theme.Border,
            Radius = Theme.RadiusMd,
            Padding = new Padding(12, 0, 12, 0),
            Margin = new Padding(0, 0, 0, 10),
        };

        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var label = new Label
        {
            Text = "ACTION",
            AutoSize = true,
            Font = Theme.CaptionStrong,
            ForeColor = Theme.TextMuted,
            Margin = new Padding(0, 0, 10, 0),
            Anchor = AnchorStyles.Left,
        };

        _action.Margin = new Padding(0, 0, Theme.SpacingSm, 0);
        _action.Anchor = AnchorStyles.Left;
        _run.Margin = new Padding(0, 0, Theme.SpacingSm, 0);
        _stop.Margin = new Padding(0, 0, Theme.SpacingSm, 0);

        host.Controls.Add(label, 0, 0);
        host.Controls.Add(_action, 1, 0);
        host.Controls.Add(_run, 2, 0);
        host.Controls.Add(_stop, 3, 0);
        host.Controls.Add(_summary, 4, 0);

        card.Controls.Add(host);
        UpdateActions();
        return card;
    }

    private Control BuildGridCard()
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            FillColor = Theme.Surface,
            BorderColor = Theme.Border,
            Radius = Theme.CardRadius,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };

        _grid.ReadOnly = false;
        _grid.MultiSelect = false;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Select",
            HeaderText = string.Empty,
            Width = 44,
            FillWeight = 4,
            ReadOnly = false,
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "Name",
            FillWeight = 26,
            ReadOnly = true,
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Account",
            HeaderText = "Account",
            FillWeight = 18,
            ReadOnly = true,
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Details",
            HeaderText = "Details",
            FillWeight = 34,
            ReadOnly = true,
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Result",
            HeaderText = "Result",
            FillWeight = 30,
            ReadOnly = true,
        });

        card.Controls.Add(_grid);
        var empty = EmptyState.Create(Theme.GlyphBulk, "No bulk targets loaded",
            "Search for users or computers, tick the rows you want, then choose an action.");
        card.Controls.Add(empty);
        empty.BringToFront();
        _grid.RowsAdded += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        _grid.RowsRemoved += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        return card;
    }

    private Control BuildFooter()
    {
        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Page,
            Margin = new Padding(0),
            Padding = new Padding(0, 2, 0, 0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _statusLine.AutoEllipsis = true;
        _statusLine.Margin = new Padding(4, 0, 0, 0);
        _progress.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _progress.Margin = new Padding(Theme.SpacingSm, 0, 0, 0);

        host.Controls.Add(_statusLine, 0, 0);
        host.Controls.Add(_progress, 1, 0);
        return host;
    }

    private async Task SearchAsync()
    {
        if (_busy)
        {
            return;
        }

        var text = _search.Text.Trim();
        if (text.Length < 2)
        {
            _statusLine.Text = "Enter at least two characters to search.";
            _search.Focus();
            return;
        }

        var kind = _kindSwitch.SelectedIndex == 1 ? BulkKind.Computers : BulkKind.Users;
        var server = _serverProvider();
        SetBusy(true);
        _statusLine.Text = $"Searching {server}…";
        try
        {
            var service = _directoryFactory(server);
            var choices = await Task.Run(() => kind == BulkKind.Computers
                ? service.SearchComputers(text, 0, 200)
                : service.SearchUsers(text, 0, 200));

            _lastKind = kind;
            _grid.Rows.Clear();
            foreach (var choice in choices)
            {
                var index = _grid.Rows.Add(false, choice.Name, choice.Account, choice.Details, string.Empty);
                _grid.Rows[index].Tag = choice;
            }

            UpdateActions();
            UpdateSelectionState();
            _statusLine.Text = choices.Count == 0
                ? $"No {kind.ToString().ToLowerInvariant()} matches found in {server}."
                : $"Loaded {choices.Count} {kind.ToString().ToLowerInvariant()} from {server}. Tick the rows to include.";
            _setStatus(_statusLine.Text);
        }
        catch (Exception ex)
        {
            _statusLine.Text = $"Search failed: {ex.Message}";
            _setStatus(_statusLine.Text);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void UpdateActions()
    {
        var kind = _kindSwitch.SelectedIndex == 1 ? BulkKind.Computers : BulkKind.Users;
        _action.Items.Clear();
        if (kind == BulkKind.Computers)
        {
            _action.Items.AddRange(
            [
                "GPUpdate",
                "Request machine policy",
                "Evaluate machine policy",
                "Hardware inventory",
                "Software update scan",
                "Ping"
            ]);
        }
        else
        {
            _action.Items.AddRange(
            [
                "Unlock account",
                "Enable account",
                "Disable account"
            ]);
        }

        _action.SelectedIndex = 0;
        UpdateSelectionState();
    }

    private void ClearResults()
    {
        _grid.Rows.Clear();
        _summary.Text = "Search to load targets.";
        _statusLine.Text = "Bulk actions run one target at a time. Up to 200 results are loaded per search.";
        UpdateSelectionState();
    }

    private void SetAllChecked(bool value)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            row.Cells["Select"].Value = value;
        }

        UpdateSelectionState();
    }

    private List<(DataGridViewRow Row, DirectoryChoice Choice)> SelectedTargets()
    {
        var selected = new List<(DataGridViewRow, DirectoryChoice)>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DirectoryChoice choice)
            {
                continue;
            }

            if (row.Cells["Select"].Value is true)
            {
                selected.Add((row, choice));
            }
        }

        return selected;
    }

    private void UpdateSelectionState()
    {
        if (_busy)
        {
            return;
        }

        var count = SelectedTargets().Count;
        _run.Enabled = count > 0 && _action.SelectedItem is not null;
        _summary.Text = count == 0
            ? $"{_grid.Rows.Count} result(s), none selected"
            : $"{count} of {_grid.Rows.Count} selected";
    }

    private async Task RunAsync()
    {
        if (_busy)
        {
            return;
        }

        var targets = SelectedTargets();
        if (targets.Count == 0)
        {
            _statusLine.Text = "Select at least one target first.";
            return;
        }

        var action = _action.SelectedItem?.ToString();
        if (string.IsNullOrWhiteSpace(action))
        {
            return;
        }

        var kind = _lastKind;
        var noun = kind == BulkKind.Computers ? "computer" : "user";
        var warning = action.Equals("Disable account", StringComparison.OrdinalIgnoreCase)
            ? $"{Environment.NewLine}{Environment.NewLine}This disables {targets.Count} account(s) immediately."
            : string.Empty;

        var answer = MessageBox.Show(
            this,
            $"Run \"{action}\" on {targets.Count} {noun}(s)?{Environment.NewLine}{Environment.NewLine}" +
            string.Join(Environment.NewLine, targets.Take(8).Select(t => $"• {t.Choice.Name}")) +
            (targets.Count > 8 ? $"{Environment.NewLine}• …and {targets.Count - 8} more" : string.Empty) +
            warning +
            $"{Environment.NewLine}{Environment.NewLine}Each attempt is written to the audit log.",
            "Confirm bulk action", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            _stopRequested = false;
            _run.Enabled = true;
            return;
        }

        _stopRequested = false;
        SetBusy(true);
        _progress.Visible = true;
        _progress.Minimum = 0;
        _progress.Maximum = targets.Count;
        _progress.Value = 0;

        ConfigMgrClientService? clientService = kind == BulkKind.Computers
            ? new ConfigMgrClientService(_connectionProvider())
            : null;
        DirectoryService? directoryService = kind == BulkKind.Users
            ? _directoryFactory(_serverProvider())
            : null;

        var succeeded = 0;
        var failed = 0;
        var stopped = false;

        for (var index = 0; index < targets.Count; index++)
        {
            if (_stopRequested)
            {
                stopped = true;
                break;
            }

            var (row, choice) = targets[index];
            row.Cells["Result"].Value = "Running…";
            _summary.Text = $"{index + 1} / {targets.Count} · {choice.Name}";
            _statusLine.Text = $"{action}: {choice.Name}";
            try { _grid.FirstDisplayedScrollingRowIndex = Math.Max(0, row.Index); }
            catch (InvalidOperationException)
            {
                // The row may no longer be available while the grid updates its view.
            }
            Application.DoEvents();

            try
            {
                var result = await Task.Run(() => Execute(kind, action, choice, clientService, directoryService));
                row.Cells["Result"].Value = $"OK · {Shorten(result)}";
                row.Cells["Result"].ToolTipText = result;
                succeeded++;
                RecordAudit(action, choice, "success", result);
            }
            catch (Exception ex)
            {
                var message = ex.InnerException?.Message ?? ex.Message;
                row.Cells["Result"].Value = $"Failed · {Shorten(message)}";
                row.Cells["Result"].ToolTipText = message;
                failed++;
                RecordAudit(action, choice, "failed", message);
            }

            _progress.Value = Math.Min(_progress.Maximum, index + 1);
        }

        _summary.Text = stopped
            ? $"Stopped · {succeeded} succeeded, {failed} failed"
            : $"Finished · {succeeded} succeeded, {failed} failed";
        _statusLine.Text = _summary.Text;
        _setStatus($"Bulk {action}: {succeeded} succeeded, {failed} failed.");

        SetBusy(false);
        _progress.Visible = false;
        _run.Enabled = SelectedTargets().Count > 0;
    }

    private static string Execute(BulkKind kind, string action, DirectoryChoice choice,
        ConfigMgrClientService? clientService, DirectoryService? directoryService)
    {
        if (kind == BulkKind.Users)
        {
            var directory = directoryService ?? throw new InvalidOperationException("Active Directory is not available.");
            switch (action)
            {
                case "Unlock account":
                    directory.UnlockAccount(choice.DistinguishedName);
                    return "Account unlocked";
                case "Enable account":
                    directory.SetAccountEnabled(choice.DistinguishedName, true);
                    return "Account enabled";
                case "Disable account":
                    directory.SetAccountEnabled(choice.DistinguishedName, false);
                    return "Account disabled";
                default:
                    throw new InvalidOperationException($"Unknown user action: {action}");
            }
        }

        var service = clientService ?? throw new InvalidOperationException("Configuration Manager client is not available.");
        return action switch
        {
            "GPUpdate" => service.RunGpUpdateComputer(choice.Name),
            "Request machine policy" => FormatClientResult(service.RequestMachinePolicy(choice.Name), "Machine policy requested"),
            "Evaluate machine policy" => FormatClientResult(service.EvaluateMachinePolicy(choice.Name), "Machine policy evaluated"),
            "Hardware inventory" => FormatClientResult(
                service.TriggerSchedule(choice.Name, ConfigMgrClientService.HardwareInventorySchedule), "Hardware inventory triggered"),
            "Software update scan" => FormatClientResult(
                service.TriggerSchedule(choice.Name, ConfigMgrClientService.SoftwareUpdateScanSchedule), "Software update scan triggered"),
            "Ping" => service.PingComputer(choice.Name),
            _ => throw new InvalidOperationException($"Unknown computer action: {action}"),
        };
    }

    private static string FormatClientResult(uint? result, string success) =>
        result is null ? success : $"{success} (result {result})";

    private void RecordAudit(string action, DirectoryChoice choice, string outcome, string details)
    {
        try
        {
            _auditService.Record(
                action: $"Bulk{action.Replace(" ", string.Empty)}",
                targetAccount: string.IsNullOrWhiteSpace(choice.Account) ? choice.Name : choice.Account,
                targetDn: choice.DistinguishedName,
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"{outcome}: {details}");
        }
        catch
        {
            // Audit failures must never stop a bulk run; AuditService already logs them.
        }
    }

    private static string Shorten(string value)
    {
        var singleLine = value.Replace(Environment.NewLine, " ").Trim();
        return singleLine.Length <= 120 ? singleLine : singleLine[..117] + "…";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _search.Enabled = !busy;
        _kindSwitch.Enabled = !busy;
        _searchButton.Enabled = !busy;
        _selectAll.Enabled = !busy;
        _selectNone.Enabled = !busy;
        _action.Enabled = !busy;
        _stop.Enabled = busy;
        _run.Enabled = !busy && SelectedTargets().Count > 0;
    }
}
