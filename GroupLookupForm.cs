using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using Krypton.Toolkit;
using Microsoft.Extensions.DependencyInjection;

namespace CSLittleHelper;

internal sealed class GroupLookupForm : Form
{
    private readonly DirectoryService _service;
    private readonly IReadOnlyList<DirectoryChoice> _groups;
    private readonly string _groupQuery;
    private readonly int _groupPage;
    private readonly bool _hasMoreGroups;
    private readonly IServiceProvider _serviceProvider;
    private readonly AuditService _auditService;
    private readonly ListBox _groupList = new()
    {
        Dock = DockStyle.Fill,
        IntegralHeight = false,
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Surface,
        ForeColor = Theme.Text,
        Font = Theme.BodyMedium,
    };

    private readonly TextBox _filter = new()
    {
        Dock = DockStyle.Fill,
        PlaceholderText = "Filter direct members",
        BorderStyle = BorderStyle.FixedSingle,
        Font = Theme.BodyMedium,
        BackColor = Theme.Surface,
        ForeColor = Theme.Text,
    };

    private readonly BufferedGrid _members = new();
    private readonly Label _status = new()
    {
        Dock = DockStyle.Fill,
        Text = "Select a group to view direct members.",
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = Theme.TextSecondary,
        Font = Theme.Small,
        AutoEllipsis = true,
    };

    private List<DirectoryChoice> _currentMembers = [];
    private ModernButton? _groupPrevButton;
    private ModernButton? _groupNextButton;
    private Label? _groupPageLabel;

    public GroupLookupForm(DirectoryService service, IReadOnlyList<DirectoryChoice> groups, string groupQuery, int groupPage, bool hasMoreGroups, IServiceProvider serviceProvider, AuditService auditService)
    {
        _service = service;
        _groups = groups;
        _groupQuery = groupQuery;
        _groupPage = groupPage;
        _hasMoreGroups = hasMoreGroups;
        _serviceProvider = serviceProvider;
        _auditService = auditService;
        Text = "Search directory groups";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(900, 600);
        Size = new Size(1080, 700);
        Font = Theme.Body;
        BackColor = Theme.Page;
        DoubleBuffered = true;
        Build();
        _filter.TextChanged += (_, _) => FillMembers();
        _groupList.SelectedIndexChanged += async (_, _) => await LoadMembersAsync();
    }

    private void Build()
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 330,
            SplitterWidth = 12,
            FixedPanel = FixedPanel.Panel1,
            BackColor = Theme.Page,
            Padding = new Padding(16),
        };

        var left = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(14, 12, 10, 12),
        };
        var leftLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        var leftHeading = new Label
        {
            Text = "Matching groups",
            Dock = DockStyle.Fill,
            Font = Theme.BodyStrong,
            ForeColor = Theme.Text,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        leftLayout.Controls.Add(leftHeading, 0, 0);
        leftLayout.Controls.Add(_groupList, 0, 1);

        // Group search pagination
        var groupPager = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(8, 4, 8, 4),
        };
        _groupPrevButton = new ModernButton { Text = "← Prev groups", Enabled = _groupPage > 0, Width = 110 };
        _groupNextButton = new ModernButton { Text = "Next groups →", Enabled = _hasMoreGroups, Width = 110 };
        _groupPageLabel = new Label { Text = $"Page {_groupPage + 1}", AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.Small, Margin = new Padding(0, 6, 8, 0) };
        _groupPrevButton.Click += (_, _) => NavigateGroups(_groupPage - 1);
        _groupNextButton.Click += (_, _) => NavigateGroups(_groupPage + 1);
        groupPager.Controls.Add(_groupPageLabel);
        groupPager.Controls.Add(_groupNextButton);
        groupPager.Controls.Add(_groupPrevButton);
        leftLayout.Controls.Add(groupPager, 0, 2);
        left.Controls.Add(leftLayout);

        _members.Columns.Add("name", "Member");
        _members.Columns.Add("account", "Account");
        _members.Columns.Add("type", "Type");
        _members.Columns[0].FillWeight = 52;
        _members.Columns[1].FillWeight = 28;
        _members.Columns[2].FillWeight = 20;

        var right = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(14, 12, 14, 10),
        };
        var rightLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

        var filterHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 8), BackColor = Theme.Surface };
        filterHost.Controls.Add(_filter);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0, 8, 0, 0),
        };
        var copyVisible = new ModernButton { Text = "Copy visible members", Glyph = Theme.GlyphCopy };
        var copyIds = new ModernButton { Text = "Copy user IDs", Glyph = Theme.GlyphCopy, Kind = ButtonKind.Primary };
        var addMember = new ModernButton { Text = "Add member…", Glyph = Theme.GlyphAdd, Kind = ButtonKind.Secondary, Width = 110 };
        var removeMember = new ModernButton { Text = "Remove member", Glyph = Theme.GlyphDelete, Kind = ButtonKind.Danger, Width = 110, Enabled = false };
        copyVisible.Click += (_, _) => CopyVisible(false);
        copyIds.Click += (_, _) => CopyVisible(true);
        addMember.Click += async (_, _) => await AddMemberAsync();
        removeMember.Click += async (_, _) => await RemoveMemberAsync();
        _members.SelectionChanged += (_, _) => removeMember.Enabled = _members.SelectedRows.Count > 0;
        toolbar.Controls.AddRange([copyVisible, copyIds, addMember, removeMember]);

        rightLayout.Controls.Add(filterHost, 0, 0);
        rightLayout.Controls.Add(_members, 0, 1);
        rightLayout.Controls.Add(toolbar, 0, 2);
        rightLayout.Controls.Add(_status, 0, 3);
        right.Controls.Add(rightLayout);

        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(right);
        Controls.Add(split);
    }

    private async Task LoadMembersAsync()
    {
        if (_groupList.SelectedItem is not DirectoryChoice group)
        {
            return;
        }

        _status.Text = "Loading direct members…";
        UseWaitCursor = true;
        try
        {
            _currentMembers = await Task.Run(() => _service.GetGroupMembers(group.DistinguishedName));
            FillMembers();
            _status.Text = $"{_currentMembers.Count} direct member(s) in {group.Name}.";
        }
        catch (Exception ex)
        {
            _status.Text = "Could not load members.";
            MessageBox.Show(this, ex.Message, "Group lookup failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private void FillMembers()
    {
        _members.Rows.Clear();
        var filter = _filter.Text.Trim();
        foreach (var member in _currentMembers.Where(m => filter.Length == 0 || m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                     m.Account.Contains(filter, StringComparison.OrdinalIgnoreCase) || m.Details.Contains(filter, StringComparison.OrdinalIgnoreCase)))
        {
            _members.Rows.Add(member.Name, member.Account, member.Details);
        }

        _status.Text = filter.Length == 0
            ? $"{_currentMembers.Count} direct member(s)."
            : $"{_members.Rows.Count} of {_currentMembers.Count} direct member(s) match the filter.";
    }

    private void CopyVisible(bool idsOnly)
    {
        var lines = _members.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow)
            .Select(r => idsOnly ? Convert.ToString(r.Cells[1].Value) : $"{r.Cells[0].Value}\t{r.Cells[1].Value}\t{r.Cells[2].Value}")
            .Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        if (lines.Length == 0)
        {
            _status.Text = "There are no rows to copy.";
            return;
        }

        _status.Text = ClipboardHelper.TryCopy(string.Join(Environment.NewLine, lines))
            ? $"Copied {lines.Length} row(s) to the clipboard."
            : "The clipboard is busy. Try again.";
    }

    // ---- Group member write actions -----------------------------------------

    private async Task AddMemberAsync()
    {
        if (_groupList.SelectedItem is not DirectoryChoice group)
        {
            return;
        }

        var memberDn = PromptDialog.Show(this, "Add group member",
            $"Enter the distinguished name (DN) of the user or computer to add to '{group.Name}':");
        if (string.IsNullOrWhiteSpace(memberDn))
        {
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Are you sure you want to add '{memberDn}' to the group '{group.Name}'?\n\nThis action will be recorded in the audit log.",
            "Confirm add member",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _status.Text = "Adding member…";
        UseWaitCursor = true;
        try
        {
            await Task.Run(() => _service.AddGroupMember(group.DistinguishedName, memberDn.Trim()));

            _auditService.Record(
                action: "GroupMemberAdded",
                targetAccount: memberDn.Trim(),
                targetDn: group.DistinguishedName,
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"Added member to group '{group.Name}' via CS Little Helper");

            _status.Text = $"Member added to '{group.Name}'.";
            await LoadMembersAsync();
        }
        catch (Exception ex)
        {
            _auditService.Record(
                action: "GroupMemberAddFailed",
                targetAccount: memberDn.Trim(),
                targetDn: group.DistinguishedName,
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"Failed ({ex.GetType().Name}) adding member to '{group.Name}'");
            _status.Text = "Failed to add member.";
            MessageBox.Show(this, ex.Message, "Add member failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private async Task RemoveMemberAsync()
    {
        if (_groupList.SelectedItem is not DirectoryChoice group)
        {
            return;
        }

        if (_members.SelectedRows.Count == 0)
        {
            return;
        }

        var row = _members.SelectedRows[0];
        var memberName = Convert.ToString(row.Cells[0].Value) ?? string.Empty;
        var memberAccount = Convert.ToString(row.Cells[1].Value) ?? string.Empty;
        var memberDn = Convert.ToString(row.Cells[2].Value) ?? string.Empty;

        var confirm = MessageBox.Show(
            this,
            $"Are you sure you want to remove '{memberName}' ({memberAccount}) from the group '{group.Name}'?\n\nThis action will be recorded in the audit log.",
            "Confirm remove member",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _status.Text = "Removing member…";
        UseWaitCursor = true;
        try
        {
            await Task.Run(() => _service.RemoveGroupMember(group.DistinguishedName, memberDn));

            _auditService.Record(
                action: "GroupMemberRemoved",
                targetAccount: memberAccount,
                targetDn: group.DistinguishedName,
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"Removed member '{memberName}' from group '{group.Name}' via CS Little Helper");

            _status.Text = $"Member removed from '{group.Name}'.";
            await LoadMembersAsync();
        }
        catch (Exception ex)
        {
            _auditService.Record(
                action: "GroupMemberRemoveFailed",
                targetAccount: memberAccount,
                targetDn: group.DistinguishedName,
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"Failed ({ex.GetType().Name}) removing member '{memberName}'");
            _status.Text = "Failed to remove member.";
            MessageBox.Show(this, ex.Message, "Remove member failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    public int NextPage { get; private set; } = -1;

    private void NavigateGroups(int nextPage)
    {
        NextPage = nextPage;
        DialogResult = DialogResult.Retry; // signals MainForm to reopen with next page
        Close();
    }
}

internal static class PromptDialog
{
    public static string? Show(IWin32Window owner, string title, string prompt)
    {
        using var dialog = new Form
        {
            Text = title,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(500, 168),
            Font = Theme.Body,
            BackColor = Theme.Surface,
            Padding = new Padding(18, 16, 18, 14),
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var label = new Label
        {
            Text = prompt,
            Dock = DockStyle.Fill,
            ForeColor = Theme.Text,
            Font = Theme.Body,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        var input = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.BodyMedium,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            Margin = new Padding(0, 4, 0, 8),
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0, 6, 0, 0),
        };
        var ok = new ModernButton { Text = "Search", DialogResult = DialogResult.OK, Kind = ButtonKind.Primary, Width = 100, Margin = new Padding(8, 0, 0, 0) };
        var cancel = new ModernButton { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 100, Margin = new Padding(0) };
        buttons.Controls.AddRange([ok, cancel]);

        layout.Controls.Add(label, 0, 0);
        layout.Controls.Add(input, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        return dialog.ShowDialog(owner) == DialogResult.OK ? input.Text : null;
    }
}
