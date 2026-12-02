using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Windows Services management - view, start/stop, change startup type.
/// </summary>
internal sealed class ServicesManagementControl : Panel
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly BufferedGrid _servicesGrid = new();
    private readonly ModernButton _refreshBtn = new() { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 100, Height = 32 };
    private readonly ModernButton _startBtn = new() { Text = "Start", Glyph = Theme.GlyphPlay, Width = 80, Height = 32 };
    private readonly ModernButton _stopBtn = new() { Text = "Stop", Kind = ButtonKind.Danger, Glyph = Theme.GlyphStop, Width = 80, Height = 32 };
    private readonly ModernButton _restartBtn = new() { Text = "Restart", Glyph = Theme.GlyphRefresh, Width = 80, Height = 32 };
    private readonly ModernButton _autoBtn = new() { Text = "Auto", Width = 70, Height = 32 };
    private readonly ModernButton _manualBtn = new() { Text = "Manual", Width = 70, Height = 32 };
    private readonly ModernButton _disabledBtn = new() { Text = "Disabled", Width = 70, Height = 32 };
    private readonly CheckBox _cmOnlyCheck = new() { Text = "CM Services Only", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly Label _statusLabel = new() { Text = "Ready", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    public ServicesManagementControl(ClientCenterConnectionSettings connection, Func<string?> getCurrentComputer, Action<string> setStatus)
    {
        _connection = connection;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;

        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
    }

    private void Build()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Page };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

        // Toolbar
        var toolbarCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(12, 8, 12, 8) };
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface };
        _refreshBtn.Click += async (_, _) => await LoadServicesAsync();
        _startBtn.Click += async (_, _) => await ChangeServiceStateAsync("Start");
        _stopBtn.Click += async (_, _) => await ChangeServiceStateAsync("Stop");
        _restartBtn.Click += async (_, _) => await ChangeServiceStateAsync("Restart");
        _autoBtn.Click += async (_, _) => await ChangeStartupTypeAsync("Auto");
        _manualBtn.Click += async (_, _) => await ChangeStartupTypeAsync("Manual");
        _disabledBtn.Click += async (_, _) => await ChangeStartupTypeAsync("Disabled");
        _cmOnlyCheck.CheckedChanged += async (_, _) => await LoadServicesAsync();
        toolbar.Controls.AddRange([_refreshBtn, _startBtn, _stopBtn, _restartBtn, _autoBtn, _manualBtn, _disabledBtn, _cmOnlyCheck]);
        toolbarCard.Controls.Add(toolbar);
        layout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(2) };
        gridCard.Controls.Add(_servicesGrid);
        layout.Controls.Add(gridCard, 0, 1);

        // Status bar
        var statusBar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, BackColor = Theme.Surface, Padding = new Padding(12, 4, 8, 4) };
        statusBar.Controls.Add(_statusLabel);
        layout.Controls.Add(statusBar, 0, 2);

        Controls.Add(layout);

        // Setup grid columns
        _servicesGrid.Columns.Add("Name", "Service Name");
        _servicesGrid.Columns.Add("DisplayName", "Display Name");
        _servicesGrid.Columns.Add("Status", "Status");
        _servicesGrid.Columns.Add("StartMode", "Startup Type");
        _servicesGrid.Columns.Add("Description", "Description");
        _servicesGrid.Columns[0].FillWeight = 18;
        _servicesGrid.Columns[1].FillWeight = 22;
        _servicesGrid.Columns[2].FillWeight = 12;
        _servicesGrid.Columns[3].FillWeight = 12;
        _servicesGrid.Columns[4].FillWeight = 36;
    }

    private async Task LoadServicesAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _setStatus("Select a computer first.");
            return;
        }

        _refreshBtn.Enabled = false;
        _setStatus("Loading services...");
        _servicesGrid.Rows.Clear();

        try
        {
            await WithBusyAsync(async () =>
            {
                var connection = _connection;
                var services = await Task.Run(() => new ConfigMgrClientService(connection).ReadServices(computer, _cmOnlyCheck.Checked));
                
                _servicesGrid.SuspendLayout();
                foreach (var svc in services.OrderBy(s => s.DisplayName))
                {
                    var rowIndex = _servicesGrid.Rows.Add(
                        svc.Name,
                        svc.DisplayName,
                        svc.Status,
                        svc.StartMode,
                        svc.Description
                    );
                    // Highlight CM services
                    if (IsCmService(svc.Name))
                    {
                        _servicesGrid.Rows[rowIndex].DefaultCellStyle.BackColor = Theme.WarningSoft;
                        _servicesGrid.Rows[rowIndex].DefaultCellStyle.ForeColor = Theme.Text;
                    }
                }

                _servicesGrid.ResumeLayout();

                _statusLabel.Text = $"Loaded {services.Count} service(s).";
            });
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
        finally
        {
            _refreshBtn.Enabled = true;
        }
    }

    private static bool IsCmService(string name) => name.StartsWith("ccm", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("sms", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("wuauserv", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("bits", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("winmgmt", StringComparison.OrdinalIgnoreCase);

    private async Task ChangeServiceStateAsync(string action)
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer) || _servicesGrid.SelectedRows.Count == 0)
        {
            return;
        }

        var serviceNames = _servicesGrid.SelectedRows.Cast<DataGridViewRow>()
            .Select(r => r.Cells["Name"].Value?.ToString()!)
            .Where(s => !string.IsNullOrEmpty(s))
            .ToList();

        if (serviceNames.Count == 0)
        {
            return;
        }

        var verb = action.ToLowerInvariant();
        var confirm = MessageBox.Show(this, $"{action} {serviceNames.Count} service(s)?", $"Confirm {action}", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        SetActionButtonsEnabled(false);
        _setStatus($"{action}ing {serviceNames.Count} service(s)...");

        try
        {
            await WithBusyAsync(async () =>
            {
                var connection = _connection;
                var results = new List<string>();
                foreach (var name in serviceNames)
                {
                    var success = await Task.Run(() => new ConfigMgrClientService(connection).ControlService(computer, name, action));
                    results.Add(success ? $"{name}: {action}ed" : $"{name}: Failed");
                }

                _statusLabel.Text = string.Join("; ", results);
                await LoadServicesAsync();
            });
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
        finally
        {
            SetActionButtonsEnabled(true);
        }
    }

    private async Task ChangeStartupTypeAsync(string startType)
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer) || _servicesGrid.SelectedRows.Count == 0)
        {
            return;
        }

        var serviceNames = _servicesGrid.SelectedRows.Cast<DataGridViewRow>()
            .Select(r => r.Cells["Name"].Value?.ToString()!)
            .Where(s => !string.IsNullOrEmpty(s))
            .ToList();

        if (serviceNames.Count == 0)
        {
            return;
        }

        var confirm = MessageBox.Show(this, $"Set startup type to {startType} for {serviceNames.Count} service(s)?", "Confirm Startup Type Change", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        SetActionButtonsEnabled(false);
        _setStatus($"Setting startup type to {startType}...");

        try
        {
            await WithBusyAsync(async () =>
            {
                var connection = _connection;
                var results = new List<string>();
                foreach (var name in serviceNames)
                {
                    var success = await Task.Run(() => new ConfigMgrClientService(connection).SetServiceStartupType(computer, name, startType));
                    results.Add(success ? $"{name}: {startType}" : $"{name}: Failed");
                }

                _statusLabel.Text = string.Join("; ", results);
                await LoadServicesAsync();
            });
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
        finally
        {
            SetActionButtonsEnabled(true);
        }
    }

    private void SetActionButtonsEnabled(bool enabled)
    {
        _startBtn.Enabled = enabled;
        _stopBtn.Enabled = enabled;
        _restartBtn.Enabled = enabled;
        _autoBtn.Enabled = enabled;
        _manualBtn.Enabled = enabled;
        _disabledBtn.Enabled = enabled;
    }

    private async Task WithBusyAsync(Func<Task> work)
    {
        try { await work(); }
        catch (Exception ex) { _statusLabel.Text = $"Error: {ex.Message}"; }
    }
}