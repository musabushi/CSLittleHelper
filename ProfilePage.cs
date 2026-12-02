using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using Krypton.Toolkit;

namespace CSLittleHelper;

/// <summary>
/// User Profile page - displays directory user details.
/// </summary>
internal sealed class ProfilePage : Panel
{
    private readonly Action<string> _setStatus;
    private readonly Func<Dictionary<string, string>?> _getCurrentUser;
    private readonly Func<string?> _getCurrentUserAccount;

    internal readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Search for a user to view profile.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    public ProfilePage(Func<Dictionary<string, string>?> getCurrentUser, Func<string?> getCurrentUserAccount, Action<string> setStatus)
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

        var refreshButton = new ModernButton { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, AutoSizeToContent = false, Width = 118, Margin = new Padding(0) };
        refreshButton.Click += async (_, _) => await LoadProfileAsync();

        toolbarCard.Controls.Add(PageToolbar.Create("Directory record", refreshButton));
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Property", HeaderText = "Property", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Value", FillWeight = 70, SortMode = DataGridViewColumnSortMode.Automatic });
        gridCard.Controls.Add(_grid);
        var empty = EmptyState.Create(Theme.GlyphPerson, "No profile loaded", "Search for a user to see their directory record.");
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

    public async Task LoadProfileAsync()
    {
        var user = _getCurrentUser?.Invoke();
        if (user is null)
        {
            _setStatus("Search for a user first.");
            return;
        }

        _setStatus("Loading profile...");
        _grid.Rows.Clear();

        try
        {
            var fields = new[]
            {
                "DisplayName", "GivenName", "Surname", "UserPrincipalName", "SamAccountName",
                "Email", "Phone", "Mobile", "Department", "Title", "Company",
                "Manager", "Office", "StreetAddress", "City", "State", "PostalCode", "Country",
                "Enabled", "AccountLocked", "PasswordNeverExpires", "PasswordExpired",
                "LastLogon", "LastLogoff", "PasswordLastSet", "PasswordExpires",
                "AccountExpires", "Created", "Modified", "DistinguishedName",
            };

            foreach (var field in fields)
            {
                var value = user.GetValueOrDefault(field, "\u2014");
                _grid.Rows.Add(field, value);
            }

            _statusLabel.Text = $"Profile loaded for {_getCurrentUserAccount?.Invoke() ?? "unknown"}.";
            _setStatus($"Profile loaded for {_getCurrentUserAccount?.Invoke() ?? "unknown"}.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load profile: {ex.Message}");
        }
    }
}