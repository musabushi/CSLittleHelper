namespace CSLittleHelper;

/// <summary>
/// Client agent page (Zander-style Agent Components + Collection Variables):
/// installed client components with their policy-enabled state, the collection
/// variables delivered to the client, and a confirmed client reinstall.
/// </summary>
internal sealed class ClientAgentPage : Panel
{
    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly AuditService _auditService;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _refresh = new() { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _reinstall = new() { Text = "Reinstall client…", Glyph = Theme.GlyphPlay, Width = 160, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _copy = new() { Text = "Copy", Glyph = Theme.GlyphCopy, Width = 90, Height = Theme.ButtonHeight, Enabled = false };
    private readonly BufferedGrid _components = new();
    private readonly BufferedGrid _variables = new();
    private readonly Label _componentsTitle = new() { Text = "Components", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true };
    private readonly Label _variablesTitle = new() { Text = "Collection variables", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true };
    private readonly Label _statusLabel = new() { Text = "Select a computer, then load the client agent details.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private List<ClientComponent> _componentRows = [];
    private List<ClientCollectionVariable> _variableRows = [];
    private CancellationTokenSource? _cts;

    public ClientAgentPage(Func<ConfigMgrClientService> getService, Func<string?> getCurrentComputer, Action<string> setStatus, AuditService auditService)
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
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 386));

        var title = new Label
        {
            Text = "Client agent",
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
        _reinstall.Margin = new Padding(0, 0, 8, 0);
        _copy.Margin = new Padding(0);
        buttons.Controls.AddRange([_refresh, _reinstall, _copy]);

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
                var distance = Math.Max(160, Math.Min(320, split.Height / 2));
                if (split.SplitterDistance != distance)
                {
                    split.SplitterDistance = distance;
                }
            }
        };

        // Components
        var componentsCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 10, 10), Margin = new Padding(0) };
        var componentsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        componentsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        componentsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _componentsTitle.Margin = new Padding(2, 0, 0, 4);
        componentsLayout.Controls.Add(_componentsTitle, 0, 0);

        _components.Dock = DockStyle.Fill;
        _components.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Component", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _components.Columns.Add(new DataGridViewTextBoxColumn { Name = "DisplayName", HeaderText = "Display name", FillWeight = 40, SortMode = DataGridViewColumnSortMode.Automatic });
        _components.Columns.Add(new DataGridViewTextBoxColumn { Name = "Version", HeaderText = "Version", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _components.Columns.Add(new DataGridViewTextBoxColumn { Name = "Enabled", HeaderText = "Enabled", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _components.ReadOnly = true;
        _components.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                CopyCell(_components, e.RowIndex, "Name");
            }
        };
        componentsLayout.Controls.Add(_components, 0, 1);
        componentsCard.Controls.Add(componentsLayout);
        split.Panel1.Controls.Add(componentsCard);

        // Collection variables
        var variablesCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 10, 10), Margin = new Padding(0) };
        var variablesLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        variablesLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        variablesLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _variablesTitle.Margin = new Padding(2, 0, 0, 4);
        variablesLayout.Controls.Add(_variablesTitle, 0, 0);

        _variables.Dock = DockStyle.Fill;
        _variables.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Variable", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _variables.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Value", FillWeight = 70, SortMode = DataGridViewColumnSortMode.Automatic });
        _variables.ReadOnly = true;
        _variables.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                CopyCell(_variables, e.RowIndex, "Value");
            }
        };
        variablesLayout.Controls.Add(_variables, 0, 1);
        variablesCard.Controls.Add(variablesLayout);
        split.Panel2.Controls.Add(variablesCard);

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
        _reinstall.Click += async (_, _) => await ReinstallAsync();
        _copy.Click += (_, _) => CopyReport();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _componentRows = [];
        _variableRows = [];
        _components.Rows.Clear();
        _variables.Rows.Clear();
        _copy.Enabled = false;
        _reinstall.Enabled = !string.IsNullOrWhiteSpace(computerName);

        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then load the client agent details."
            : "Refresh to read the installed components and collection variables.";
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
        _reinstall.Enabled = false;
        _statusLabel.Text = $"Reading the client agent from {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var service = _getService();
            var componentsTask = Task.Run(() => service.ReadClientComponents(computer), ct);
            var variablesTask = Task.Run(() => service.ReadCollectionVariables(computer), ct);

            var components = await componentsTask;
            var variables = await variablesTask;
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _componentRows = components.ToList();
            _variableRows = variables.ToList();
            DisplayComponents();
            DisplayVariables();

            _copy.Enabled = _componentRows.Count > 0 || _variableRows.Count > 0;
            _statusLabel.Text = $"{_componentRows.Count} component(s), {_variableRows.Count} collection variable(s) read from {computer}.";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not read the client agent: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _refresh.Enabled = true;
            _reinstall.Enabled = !string.IsNullOrWhiteSpace(_getCurrentComputer());
        }
    }

    private void DisplayComponents()
    {
        _components.SuspendLayout();
        _components.Rows.Clear();
        foreach (var component in _componentRows)
        {
            var index = _components.Rows.Add(
                component.Name,
                component.DisplayName,
                component.Version,
                component.Enabled);
            if (string.Equals(component.Enabled, "No", StringComparison.OrdinalIgnoreCase))
            {
                _components.Rows[index].DefaultCellStyle.ForeColor = Theme.Warning;
            }
        }

        _components.ResumeLayout();
        _componentsTitle.Text = $"Components ({_componentRows.Count})";
    }

    private void DisplayVariables()
    {
        _variables.SuspendLayout();
        _variables.Rows.Clear();
        foreach (var variable in _variableRows)
        {
            var index = _variables.Rows.Add(variable.Name, variable.Value);
            if (variable.IsSecret)
            {
                _variables.Rows[index].DefaultCellStyle.ForeColor = Theme.TextSecondary;
            }
        }

        _variables.ResumeLayout();
        _variablesTitle.Text = $"Collection variables ({_variableRows.Count})";
    }

    private async Task ReinstallAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            return;
        }

        var siteCode = PromptDialog.Show(
            this,
            "Reinstall Configuration Manager client",
            "Optional site code (three characters). Leave blank to reuse the last installation parameters.");
        if (siteCode is null)
        {
            _statusLabel.Text = "Client reinstall cancelled.";
            return;
        }

        siteCode = siteCode.Trim();
        if (siteCode.Length > 0 && siteCode.Length != 3)
        {
            _statusLabel.Text = "A site code must be exactly three characters.";
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Run ccmsetup /forceinstall on {computer}?\n\n" +
            "The Configuration Manager client is reinstalled from the bootstrap already on the target " +
            "(the ccmsetup folder under %windir%). The client service restarts, which can interrupt running deployments." +
            (siteCode.Length > 0 ? $"\n\nSite code: {siteCode.ToUpperInvariant()}" : "\n\nNo site code given: the last installation parameters are reused."),
            "Reinstall client",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (confirm != DialogResult.Yes)
        {
            _statusLabel.Text = "Client reinstall cancelled.";
            return;
        }

        _refresh.Enabled = false;
        _reinstall.Enabled = false;
        _statusLabel.Text = $"Starting ccmsetup on {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var service = _getService();
            var result = await Task.Run(() => service.RepairClient(computer, siteCode.Length > 0 ? siteCode : null));
            _auditService.Record(
                "Client reinstall",
                computer,
                computer,
                Environment.UserName,
                Environment.MachineName,
                result);
            _statusLabel.Text = result;
            _setStatus(result);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Client reinstall failed: {ex.Message}";
            _setStatus(_statusLabel.Text);
            return;
        }
        finally
        {
            _refresh.Enabled = true;
            _reinstall.Enabled = !string.IsNullOrWhiteSpace(_getCurrentComputer());
        }

        await LoadAsync();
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
        if (_componentRows.Count == 0 && _variableRows.Count == 0)
        {
            return;
        }

        var computer = _getCurrentComputer();
        var lines = new List<string>
        {
            $"Client agent — {computer}",
            $"Captured {DateTime.Now:yyyy-MM-dd HH:mm}",
            string.Empty,
            $"Components ({_componentRows.Count})",
        };
        lines.AddRange(_componentRows.Select(component =>
            $"{component.Name}\t{component.DisplayName}\t{component.Version}\tEnabled: {(component.Enabled.Length == 0 ? "unknown" : component.Enabled)}"));
        lines.Add(string.Empty);
        lines.Add($"Collection variables ({_variableRows.Count})");
        lines.AddRange(_variableRows.Select(variable => $"{variable.Name}\t{variable.Value}"));

        Clipboard.SetText(string.Join(Environment.NewLine, lines));
        _statusLabel.Text = "Client agent report copied to the clipboard.";
    }
}
