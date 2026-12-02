using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using CSLittleHelper.Services;
using Krypton.Toolkit;
using Microsoft.Extensions.DependencyInjection;

namespace CSLittleHelper;

/// <summary>
/// Account page - displays directory account details and group memberships.
/// </summary>
internal sealed class AccountPage : Panel
{
    private readonly Func<Dictionary<string, string>?> _getCurrentUser;
    private readonly Func<string?> _getCurrentUserAccount;
    private readonly Action<string> _setStatus;
    private readonly IServiceProvider _serviceProvider;
    private readonly AuditService _auditService;
    private readonly IIncidentService? _incidentService;

    internal readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Search for a user to view account details.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    // Write-action buttons (enabled/disabled based on account state)
    private ModernButton? _enableButton;
    private ModernButton? _disableButton;
    private ModernButton? _unlockButton;
    private ModernButton? _serviceNowButton;

    public AccountPage(Func<Dictionary<string, string>?> getCurrentUser, Func<string?> getCurrentUserAccount, Action<string> setStatus, IServiceProvider serviceProvider, AuditService auditService)
    {
        _getCurrentUser = getCurrentUser;
        _getCurrentUserAccount = getCurrentUserAccount;
        _setStatus = setStatus;
        _serviceProvider = serviceProvider;
        _auditService = auditService;

        try
        {
            _incidentService = serviceProvider.GetService<IIncidentService>();
        }
        catch
        {
            _incidentService = null;
        }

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
        refreshButton.Click += async (_, _) => await LoadAccountAsync();

        var copyButton = new ModernButton { Text = "Copy all", Kind = ButtonKind.Ghost, Glyph = Theme.GlyphCopy, AutoSizeToContent = false, Width = 118, Margin = new Padding(0) };
        copyButton.Click += (_, _) => CopyAccountDetails();

        // Write-action guards - confirmation required before account changes
        _enableButton = new ModernButton { Text = "Enable account", Kind = ButtonKind.Secondary, Glyph = Theme.GlyphCheck, AutoSizeToContent = false, Width = 120, Margin = new Padding(8, 0, 0, 0), Enabled = false };
        _enableButton.Click += async (_, _) => await ConfirmAndSetAccountEnabled(true);

        _disableButton = new ModernButton { Text = "Disable account", Kind = ButtonKind.Danger, Glyph = Theme.GlyphLock, AutoSizeToContent = false, Width = 120, Margin = new Padding(0), Enabled = false };
        _disableButton.Click += async (_, _) => await ConfirmAndSetAccountEnabled(false);

        _unlockButton = new ModernButton { Text = "Unlock account", Kind = ButtonKind.Secondary, Glyph = Theme.GlyphUnlock, AutoSizeToContent = false, Width = 120, Margin = new Padding(0), Enabled = false };
        _unlockButton.Click += async (_, _) => await ConfirmAndUnlockAccount();

        _serviceNowButton = new ModernButton { Text = "ServiceNow ticket", Kind = ButtonKind.Secondary, Glyph = Theme.GlyphDocument, AutoSizeToContent = false, Width = 130, Margin = new Padding(8, 0, 0, 0), Enabled = false };
        _serviceNowButton.Click += async (_, _) => await CreateServiceNowTicketAsync();

        toolbarCard.Controls.Add(PageToolbar.Create("Account actions", refreshButton, copyButton, _enableButton, _disableButton, _unlockButton, _serviceNowButton));
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Property", HeaderText = "Property", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Value", FillWeight = 70, SortMode = DataGridViewColumnSortMode.Automatic });
        gridCard.Controls.Add(_grid);
        var empty = EmptyState.Create(Theme.GlyphAccount, "No account data", "Search for a user to review account status.");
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

    public async Task LoadAccountAsync()
    {
        var user = _getCurrentUser?.Invoke();
        if (user is null)
        {
            _setStatus("Search for a user first.");
            return;
        }

        _setStatus("Loading account details...");
        _grid.Rows.Clear();

        try
        {
            var fields = new[]
            {
                "Account", "DisplayName", "UserPrincipalName", "SamAccountName", "Email",
                "Enabled", "AccountLocked", "PasswordNeverExpires", "PasswordExpired",
                "PasswordLastSet", "PasswordExpires", "LastLogon", "LastLogoff",
                "AccountExpires", "Created", "Modified", "DistinguishedName",
                "SID", "GUID", "ObjectClass", "ObjectCategory",
            };

            foreach (var field in fields)
            {
                var value = user.GetValueOrDefault(field, "\u2014");
                _grid.Rows.Add(field, value);
            }

            // Add group memberships
            if (user.TryGetValue("DirectGroupsRaw", out var groupsRaw))
            {
                var groups = groupsRaw.Split('|', StringSplitOptions.RemoveEmptyEntries);
                foreach (var g in groups.OrderBy(x => x))
                {
                    _grid.Rows.Add("Group", g);
                }
            }

            _statusLabel.Text = $"Account loaded for {_getCurrentUserAccount?.Invoke() ?? "unknown"}.";
            _setStatus($"Account loaded for {_getCurrentUserAccount?.Invoke() ?? "unknown"}.");
            UpdateActionButtonStates();
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load account: {ex.Message}");
        }
    }

    private void CopyAccountDetails()
    {
        var sb = new System.Text.StringBuilder();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            sb.AppendLine($"{row.Cells[0].Value}\t{row.Cells[1].Value}");
        }

        Clipboard.SetText(sb.ToString());
        _setStatus("Account details copied to clipboard.");
    }

    // ---- Write-action guards ------------------------------------------------

    /// <summary>
    /// Shows a confirmation dialog before enabling/disabling an account.
    /// Records the action to the audit log on success.
    /// </summary>
    private async Task ConfirmAndSetAccountEnabled(bool enable)
    {
        var user = _getCurrentUser?.Invoke();
        if (user is null)
        {
            return;
        }

        var accountName = user.GetValueOrDefault("User ID", user.GetValueOrDefault("Name", "unknown"));
        var dn = user.GetValueOrDefault("DistinguishedName", string.Empty);
        var actionWord = enable ? "enable" : "disable";

        var confirm = MessageBox.Show(
            this,
            $"Are you sure you want to {actionWord} the account \"{accountName}\"?\n\nThis action will be recorded in the audit log.",
            $"Confirm {actionWord} account",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _setStatus($"{actionWord}ing account {accountName}...");

        try
        {
            var service = _serviceProvider.GetRequiredService<Func<string, DirectoryService>>()(user.GetValueOrDefault("Server", "GLOBAL"));
            await Task.Run(() => service.SetAccountEnabled(dn, enable));

            _auditService.Record(
                action: enable ? "AccountEnabled" : "AccountDisabled",
                targetAccount: accountName,
                targetDn: dn,
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"{actionWord} account via CS Little Helper");

            _setStatus($"Account {accountName} {(enable ? "enabled" : "disabled")}.");
            await LoadAccountAsync();
        }
        catch (Exception ex)
        {
            _auditService.Record(
                action: enable ? "AccountEnableFailed" : "AccountDisableFailed",
                targetAccount: accountName,
                targetDn: dn,
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"Failed ({ex.GetType().Name}) via CS Little Helper");
            _setStatus($"Failed to {actionWord} account: {ex.Message}");
            MessageBox.Show(this, ex.Message, $"Failed to {actionWord} account", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Shows a confirmation dialog before unlocking an account.
    /// Records the action to the audit log on success.
    /// </summary>
    private async Task ConfirmAndUnlockAccount()
    {
        var user = _getCurrentUser?.Invoke();
        if (user is null)
        {
            return;
        }

        var accountName = user.GetValueOrDefault("User ID", user.GetValueOrDefault("Name", "unknown"));
        var dn = user.GetValueOrDefault("DistinguishedName", string.Empty);

        var confirm = MessageBox.Show(
            this,
            $"Are you sure you want to unlock the account \"{accountName}\"?\n\nThis action will be recorded in the audit log.",
            "Confirm unlock account",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _setStatus($"Unlocking account {accountName}...");

        try
        {
            var service = _serviceProvider.GetRequiredService<Func<string, DirectoryService>>()(user.GetValueOrDefault("Server", "GLOBAL"));
            await Task.Run(() => service.UnlockAccount(dn));

            _auditService.Record(
                action: "AccountUnlocked",
                targetAccount: accountName,
                targetDn: dn,
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: "Unlocked account via CS Little Helper");

            _setStatus($"Account {accountName} unlocked.");
            await LoadAccountAsync();
        }
        catch (Exception ex)
        {
            _auditService.Record(
                action: "AccountUnlockFailed",
                targetAccount: accountName,
                targetDn: dn,
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"Failed ({ex.GetType().Name}) via CS Little Helper");
            _setStatus($"Failed to unlock account: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Failed to unlock account", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Creates a ServiceNow incident for the loaded account. Requires confirmation
    /// and writes an audit entry on success.
    /// </summary>
    private async Task CreateServiceNowTicketAsync()
    {
        if (_incidentService is null)
        {
            _setStatus("ServiceNow integration is not configured.");
            return;
        }

        var user = _getCurrentUser?.Invoke();
        if (user is null)
        {
            return;
        }

        var accountName = user.GetValueOrDefault("User ID", user.GetValueOrDefault("Name", "unknown"));
        var computerName = user.GetValueOrDefault("Computer", string.Empty);
        var dn = user.GetValueOrDefault("DistinguishedName", string.Empty);

        var confirm = MessageBox.Show(
            this,
            $"Create a ServiceNow incident for \"{accountName}\"?\n\nThis action will be recorded in the audit log.",
            "Confirm ServiceNow ticket",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _setStatus("Creating ServiceNow incident...");

        try
        {
            var ticket = await _incidentService.CreateTicketAsync(
                targetAccount: accountName,
                targetComputer: computerName,
                summary: "Account investigation",
                details: $"Created from CS Little Helper account page for {accountName}. DN: {dn}");

            _setStatus($"ServiceNow ticket {ticket.Number} created.");
        }
        catch (Exception ex)
        {
            _setStatus($"ServiceNow error: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Failed to create ServiceNow ticket", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Updates write-action button enabled states based on the loaded account.
    /// </summary>
    private void UpdateActionButtonStates()
    {
        var user = _getCurrentUser?.Invoke();

        if (user is null)
        {
            _enableButton?.Enabled = false;
            _disableButton?.Enabled = false;
            _unlockButton?.Enabled = false;
            _serviceNowButton?.Enabled = false;
            return;
        }

        var isEnabled = user.GetValueOrDefault("Enabled", "No").Equals("Yes", StringComparison.OrdinalIgnoreCase);
        var isLocked = user.GetValueOrDefault("AccountLocked", "No").Equals("Yes", StringComparison.OrdinalIgnoreCase);

        _enableButton?.Enabled = !isEnabled;
        _disableButton?.Enabled = isEnabled;
        _unlockButton?.Enabled = isLocked;
        _serviceNowButton?.Enabled = _incidentService is not null;
    }
}
