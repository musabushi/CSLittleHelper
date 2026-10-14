namespace CSLittleHelper;

internal sealed class GroupLookupForm : Form
{
    private readonly DirectoryService _service;
    private readonly IReadOnlyList<DirectoryChoice> _groups;
    private readonly ListBox _groupList = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly TextBox _filter = new() { Dock = DockStyle.Top, PlaceholderText = "Filter direct members" };
    private readonly DataGridView _members = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 26, Text = "Select a group to view direct members." };
    private List<DirectoryChoice> _currentMembers = [];

    public GroupLookupForm(DirectoryService service, IReadOnlyList<DirectoryChoice> groups)
    {
        _service = service; _groups = groups;
        Text = "Search directory groups"; StartPosition = FormStartPosition.CenterParent; MinimumSize = new Size(850, 560); Size = new Size(1050, 680);
        Font = new Font("Segoe UI", 9F); BackColor = Color.White;
        Build();
        _filter.TextChanged += (_, _) => FillMembers();
        _groupList.SelectedIndexChanged += async (_, _) => await LoadMembersAsync();
    }

    private void Build()
    {
        var split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 320, FixedPanel = FixedPanel.Panel1, Padding = new Padding(12) };
        split.Panel1.Controls.Add(_groupList);
        var label = new Label { Dock = DockStyle.Top, Height = 26, Text = "Matching groups", Font = new Font("Segoe UI", 10F, FontStyle.Bold) };
        split.Panel1.Controls.Add(label);
        foreach (var item in _groups) _groupList.Items.Add(item);

        _members.Columns.Add("name", "Member"); _members.Columns.Add("account", "Account"); _members.Columns.Add("type", "Type");
        _members.Columns[0].FillWeight = 52; _members.Columns[1].FillWeight = 28; _members.Columns[2].FillWeight = 20;
        var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 0, 0, 0) };
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.RightToLeft };
        var copyVisible = new Button { Text = "Copy visible members", AutoSize = true };
        var copyIds = new Button { Text = "Copy user IDs", AutoSize = true };
        copyVisible.Click += (_, _) => CopyVisible(false); copyIds.Click += (_, _) => CopyVisible(true);
        toolbar.Controls.AddRange([copyVisible, copyIds]);
        right.Controls.Add(_members); right.Controls.Add(_filter); right.Controls.Add(toolbar); right.Controls.Add(_status);
        split.Panel2.Controls.Add(right); Controls.Add(split);
    }

    private async Task LoadMembersAsync()
    {
        if (_groupList.SelectedItem is not DirectoryChoice group) return;
        _status.Text = "Loading direct members…"; UseWaitCursor = true;
        try
        {
            _currentMembers = await Task.Run(() => _service.GetGroupMembers(group.DistinguishedName));
            FillMembers(); _status.Text = $"{_currentMembers.Count} direct member(s) in {group.Name}.";
        }
        catch (Exception ex) { _status.Text = "Could not load members."; MessageBox.Show(this, ex.Message, "Group lookup failed", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        finally { UseWaitCursor = false; }
    }

    private void FillMembers()
    {
        _members.Rows.Clear();
        var filter = _filter.Text.Trim();
        foreach (var member in _currentMembers.Where(m => filter.Length == 0 || m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                     m.Account.Contains(filter, StringComparison.OrdinalIgnoreCase) || m.Details.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            _members.Rows.Add(member.Name, member.Account, member.Details);
    }

    private void CopyVisible(bool idsOnly)
    {
        var lines = _members.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow)
            .Select(r => idsOnly ? Convert.ToString(r.Cells[1].Value) : $"{r.Cells[0].Value}\t{r.Cells[1].Value}\t{r.Cells[2].Value}")
            .Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        if (lines.Length > 0) Clipboard.SetText(string.Join(Environment.NewLine, lines));
    }
}

internal static class PromptDialog
{
    public static string? Show(IWin32Window owner, string title, string prompt)
    {
        using var dialog = new Form { Text = title, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(480, 150) };
        var label = new Label { Text = prompt, AutoSize = true, Location = new Point(16, 18) };
        var input = new TextBox { Location = new Point(16, 48), Width = 448 };
        var ok = new Button { Text = "Search", DialogResult = DialogResult.OK, Location = new Point(276, 94), Width = 90 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(374, 94), Width = 90 };
        dialog.Controls.AddRange([label, input, ok, cancel]); dialog.AcceptButton = ok; dialog.CancelButton = cancel;
        return dialog.ShowDialog(owner) == DialogResult.OK ? input.Text : null;
    }
}
