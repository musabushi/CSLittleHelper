using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using Krypton.Toolkit;

namespace CSLittleHelper;

/// <summary>
/// Access page - displays user access rights and permissions.
/// </summary>
internal sealed class AccessPage : Panel
{
    private readonly Func<Dictionary<string, string>?> _getCurrentUser;
    private readonly Func<string?> _getCurrentUserAccount;
    private readonly Action<string> _setStatus;

    internal readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Search for a user to view access rights.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    public AccessPage(Func<Dictionary<string, string>?> getCurrentUser, Func<string?> getCurrentUserAccount, Action<string> setStatus)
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
        refreshButton.Click += async (_, _) => await LoadAccessAsync();

        var copyButton = new ModernButton { Text = "Copy all", Kind = ButtonKind.Ghost, Glyph = Theme.GlyphCopy, AutoSizeToContent = false, Width = 118, Margin = new Padding(0) };
        copyButton.Click += (_, _) => CopyAccessDetails();

        toolbarCard.Controls.Add(PageToolbar.Create("Access rights", refreshButton, copyButton));
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Category", HeaderText = "Category", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Property", HeaderText = "Property", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Value", FillWeight = 50, SortMode = DataGridViewColumnSortMode.Automatic });
        gridCard.Controls.Add(_grid);
        var empty = EmptyState.Create(Theme.GlyphLock, "No access data", "Search for a user to review their group access.");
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

    public async Task LoadAccessAsync()
    {
        var user = _getCurrentUser?.Invoke();
        if (user is null)
        {
            _setStatus("Search for a user first.");
            return;
        }

        _setStatus("Loading access rights...");
        _grid.Rows.Clear();

        try
        {
            // Account status
            _grid.Rows.Add("Account", "Enabled", user.GetValueOrDefault("Enabled", "\u2014"));
            _grid.Rows.Add("Account", "Locked", user.GetValueOrDefault("AccountLocked", "\u2014"));
            _grid.Rows.Add("Account", "Password Never Expires", user.GetValueOrDefault("PasswordNeverExpires", "\u2014"));
            _grid.Rows.Add("Account", "Password Expired", user.GetValueOrDefault("PasswordExpired", "\u2014"));

            // Password policies
            _grid.Rows.Add("Password", "Last Set", user.GetValueOrDefault("PasswordLastSet", "\u2014"));
            _grid.Rows.Add("Password", "Expires", user.GetValueOrDefault("PasswordExpires", "\u2014"));
            _grid.Rows.Add("Password", "Never Expires", user.GetValueOrDefault("PasswordNeverExpires", "\u2014"));

            // Logon info
            _grid.Rows.Add("Logon", "Last Logon", user.GetValueOrDefault("LastLogon", "\u2014"));
            _grid.Rows.Add("Logon", "Last Logoff", user.GetValueOrDefault("LastLogoff", "\u2014"));
            _grid.Rows.Add("Logon", "Last Bad Password", user.GetValueOrDefault("BadPasswordTime", "\u2014"));
            _grid.Rows.Add("Logon", "Bad Password Count", user.GetValueOrDefault("BadPwdCount", "\u2014"));

            // Account lifecycle
            _grid.Rows.Add("Lifecycle", "Created", user.GetValueOrDefault("Created", "\u2014"));
            _grid.Rows.Add("Lifecycle", "Modified", user.GetValueOrDefault("Modified", "\u2014"));
            _grid.Rows.Add("Lifecycle", "Account Expires", user.GetValueOrDefault("AccountExpires", "\u2014"));

            // Permissions (groups)
            if (user.TryGetValue("DirectGroupsRaw", out var groupsRaw))
            {
                var groups = groupsRaw.Split('|', StringSplitOptions.RemoveEmptyEntries);
                foreach (var g in groups.OrderBy(x => x))
                {
                    _grid.Rows.Add("Group Membership", g, "Member");
                }
            }

            // Admin flags
            _grid.Rows.Add("Admin", "Admin Count", user.GetValueOrDefault("AdminCount", "\u2014"));
            _grid.Rows.Add("Admin", "Is Deleted", user.GetValueOrDefault("IsDeleted", "\u2014"));

            _statusLabel.Text = $"Access rights loaded for {_getCurrentUserAccount?.Invoke() ?? "unknown"}.";
            _setStatus($"Access rights loaded for {_getCurrentUserAccount?.Invoke() ?? "unknown"}.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load access: {ex.Message}");
        }
    }

    private void CopyAccessDetails()
    {
        var sb = new System.Text.StringBuilder();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            sb.AppendLine($"{row.Cells[0].Value}\t{row.Cells[1].Value}\t{row.Cells[2].Value}");
        }

        Clipboard.SetText(sb.ToString());
        _setStatus("Access details copied to clipboard.");
    }
}