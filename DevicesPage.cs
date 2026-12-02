using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using Krypton.Toolkit;

namespace CSLittleHelper;

/// <summary>
/// Devices page - lists computers/devices associated with the user.
/// </summary>
internal sealed class DevicesPage : Panel
{
    private readonly Func<Dictionary<string, string>?> _getCurrentUser;
    private readonly Func<string?> _getCurrentUserAccount;
    private readonly Action<string> _setStatus;

    internal readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Search for a user to view their devices.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    public DevicesPage(Func<Dictionary<string, string>?> getCurrentUser, Func<string?> getCurrentUserAccount, Action<string> setStatus)
    {
        _getCurrentUser = getCurrentUser;
        _getCurrentUserAccount = getCurrentUserAccount;
        _setStatus = setStatus;

        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
    }

    private void Build()
    {
        var mainLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Top toolbar
        var toolbarCard = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(0, 2, 0, 8) };

        var refreshButton = new ModernButton { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, AutoSizeToContent = false, Width = 118, Margin = new Padding(8, 0, 0, 0) };
        refreshButton.Click += async (_, _) => await LoadDevicesAsync();

        var searchButton = new ModernButton { Text = "Search computers", Kind = ButtonKind.Secondary, Glyph = Theme.GlyphComputer, AutoSizeToContent = false, Width = 172, Margin = new Padding(0) };
        searchButton.Click += (_, _) => SearchUserComputers();

        toolbarCard.Controls.Add(PageToolbar.Create("Devices", refreshButton, searchButton));
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Device", HeaderText = "Device Name", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Type", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "OS", HeaderText = "Operating System", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastLogon", HeaderText = "Last Logon", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Description", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        gridCard.Controls.Add(_grid);
        var empty = EmptyState.Create(Theme.GlyphDevices, "No devices listed", "Search for a user to list their registered devices.");
        gridCard.Controls.Add(empty);
        empty.BringToFront();
        _grid.RowsAdded += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        _grid.RowsRemoved += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        mainLayout.Controls.Add(gridCard, 0, 1);

        // Status bar
        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        mainLayout.Controls.Add(statusPanel, 0, 2);

        Controls.Add(mainLayout);
    }

    public Task LoadDevicesAsync()
    {
        var user = _getCurrentUser?.Invoke();
        if (user is null)
        {
            _setStatus("Search for a user first.");
            return Task.CompletedTask;
        }

        _setStatus("Loading devices...");
        _grid.Rows.Clear();

        try
        {
            var account = _getCurrentUserAccount?.Invoke() ?? "unknown";
            _statusLabel.Text = $"No assigned-device source is configured for {account}. Use Computers to search the directory.";
            _setStatus("Device assignment lookup is not configured; search the directory from Computers.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load devices: {ex.Message}");
        }

        return Task.CompletedTask;
    }

    private void SearchUserComputers()
    {
        _setStatus("Use 'Computers' in the left nav to search for computers by name.");
    }
}
