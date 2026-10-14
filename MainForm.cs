using System.Diagnostics;
using System.Drawing;
using System.Net;

namespace CSLittleHelper;

internal sealed class MainForm : Form
{
    private readonly TextBox _query = new() { Width = 245, PlaceholderText = "User ID, name, email or computer" };
    private readonly RadioButton _global = new() { Text = "GLOBAL", Checked = true, AutoSize = true };
    private readonly RadioButton _xds = new() { Text = "XDS", AutoSize = true };
    private readonly ComboBox _xdsDc = new() { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _searchUser = new() { Text = "Search", AutoSize = true };
    private readonly Button _searchComputer = new() { Text = "Search computers", AutoSize = true };
    private readonly Button _searchGroup = new() { Text = "Search groups", AutoSize = true };
    private readonly Button _compare = new() { Text = "Compare accounts", AutoSize = true };
    private readonly Button _copySummary = new() { Text = "Copy support overview", AutoSize = true, Enabled = false };
    private readonly Button _clear = new() { Text = "Clear", AutoSize = true };
    private readonly Label _status = new() { Text = "Ready", AutoSize = true };
    private readonly Label _heroTitle = new() { Text = "Look up a user or computer", AutoSize = true };
    private readonly Label _heroIdentity = new() { Text = "Search Scania directory information", AutoSize = true };
    private readonly Label _heroBadge = new() { Text = "Ready", AutoSize = true, Visible = false };
    private readonly Panel _contentHost = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(243, 246, 250) };
    private readonly FlowLayoutPanel _navigation = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Padding = new Padding(10) };
    private readonly Panel _profilePage = CreateReportPage();
    private readonly Panel _accountPage = CreateReportPage();
    private readonly Panel _messagingPage = CreateReportPage();
    private readonly Panel _accessPage = CreateReportPage();
    private readonly Panel _devicesPage = CreateReportPage();
    private readonly Panel _computerPage = CreateReportPage();
    private readonly Panel _comparePage = CreateReportPage();
    private readonly Dictionary<string, Control> _pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Button> _navigationButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly DataGridView _compareGrid = CreateGrid();
    private readonly Dictionary<string, string> _reportData = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string>? _currentUser;
    private DirectoryChoice? _currentUserChoice;
    private string? _currentServer;
    private string _activePage = "Profile";

    public MainForm()
    {
        Text = "CS Little Helper";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1160, 740);
        ClientSize = new Size(1450, 900);
        BackColor = Color.FromArgb(243, 246, 250);
        Font = new Font("Segoe UI", 9F);
        var iconPath = Path.Combine(AppContext.BaseDirectory, "media", "scania.ico");
        if (File.Exists(iconPath)) Icon = new Icon(iconPath);

        BuildLayout();
        _searchUser.Click += async (_, _) => await RunSearchAsync(SearchKind.User);
        _searchComputer.Click += async (_, _) => await RunSearchAsync(SearchKind.Computer);
        _searchGroup.Click += async (_, _) => await OpenGroupsAsync();
        _compare.Click += async (_, _) => await CompareAsync();
        _clear.Click += (_, _) => ClearAll();
        _copySummary.Click += (_, _) => CopySummary();
        _query.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await RunSearchAsync(SearchKind.User); }
        };
        _query.TextChanged += (_, _) => UpdateButtons();
        _global.CheckedChanged += (_, _) => UpdateButtons();
        _xds.CheckedChanged += (_, _) => UpdateButtons();
        _xdsDc.SelectedIndexChanged += (_, _) => UpdateButtons();
        Load += (_, _) => LoadXdsControllers();
        SetEmptyReport();
        UpdateButtons();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(20, 12, 20, 10) };
        var brand = new Panel { BackColor = Color.FromArgb(0, 91, 150), Size = new Size(5, 32), Location = new Point(20, 15) };
        var title = new Label { Text = "CS Little Helper", Font = new Font("Segoe UI", 17F, FontStyle.Bold), ForeColor = Color.FromArgb(23, 45, 66), AutoSize = true, Location = new Point(36, 12) };
        var subtitle = new Label { Text = "Scania directory information", ForeColor = Color.FromArgb(105, 123, 141), AutoSize = true, Location = new Point(310, 22) };
        header.Controls.AddRange([brand, title, subtitle]);

        var searchLabel = new Label { Text = "SEARCH DIRECTORY", Font = new Font("Segoe UI", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(105, 123, 141), AutoSize = true, Location = new Point(20, 54) };
        _query.Location = new Point(20, 76); _query.Height = 34; _query.Width = 250;
        _query.Font = new Font("Segoe UI", 10F);
        StyleButton(_searchUser, primary: true); StyleButton(_searchComputer); StyleButton(_searchGroup); StyleButton(_compare); StyleButton(_clear);
        var buttons = new FlowLayoutPanel { Location = new Point(284, 73), Size = new Size(790, 42), WrapContents = false, AutoSize = false, BackColor = Color.Transparent };
        buttons.Controls.AddRange([_searchUser, _searchComputer, _searchGroup, _compare, _clear]);
        var domainLabel = new Label { Text = "DIRECTORY", Font = new Font("Segoe UI", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(105, 123, 141), AutoSize = true };
        var domainPanel = new Panel { Size = new Size(250, 72), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        _global.Location = new Point(0, 0); _xds.Location = new Point(94, 0);
        _xdsDc.Location = new Point(0, 28); _xdsDc.Width = 242; _xdsDc.Height = 28;
        domainPanel.Controls.AddRange([_global, _xds, _xdsDc]);
        header.Controls.AddRange([searchLabel, _query, buttons, domainLabel, domainPanel]);
        void PlaceDirectoryControls()
        {
            subtitle.Location = new Point(title.Right + 16, 22);
            var left = Math.Max(900, header.ClientSize.Width - domainPanel.Width - 18);
            domainLabel.Location = new Point(left, 48);
            domainPanel.Location = new Point(left, 68);
            buttons.Width = Math.Max(600, left - buttons.Left - 14);
        }
        header.Resize += (_, _) => PlaceDirectoryControls();
        PlaceDirectoryControls();
        var link = new LinkLabel { Text = "Open project site", AutoSize = true, Location = new Point(20, 119), LinkColor = Color.FromArgb(0, 91, 150) };
        link.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo("https://gitlab.scania.com/MBU4QP/CSlittlehelperV2") { UseShellExecute = true });
        header.Controls.Add(link);
        root.Controls.Add(header, 0, 0);

        root.Controls.Add(_heroPanel, 0, 1);
        BuildHero();

        var main = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 10, 0, 0), BackColor = Color.Transparent };
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 188)); main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        main.Controls.Add(_navigation, 0, 0); main.Controls.Add(_contentHost, 1, 0);
        root.Controls.Add(main, 0, 2);

        BuildNavigation();
        RegisterPage("Profile", "Profile", _profilePage);
        RegisterPage("Account", "Account", _accountPage);
        RegisterPage("Messaging", "Messaging", _messagingPage);
        RegisterPage("Access", "Access", _accessPage);
        RegisterPage("Devices", "Devices", _devicesPage);
        _compareGrid.Dock = DockStyle.Fill; _comparePage.Controls.Add(_compareGrid);
        RegisterPage("Computer", "Computers", _computerPage);
        RegisterPage("Compare", "Compare accounts", _comparePage);
        ShowPage("Profile");

        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12, 6, 12, 6) };
        _status.ForeColor = Color.FromArgb(77, 98, 118); _status.Font = new Font("Segoe UI", 8.5F);
        statusPanel.Controls.Add(_status); root.Controls.Add(statusPanel, 0, 3);
    }

    private readonly Panel _heroPanel = new() { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(16, 10, 16, 8) };

    private static Panel CreateReportPage()
    {
        var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(243, 246, 250), Padding = new Padding(10) };
        page.Resize += (_, _) =>
        {
            if (page.Controls.OfType<TableLayoutPanel>().FirstOrDefault() is { } layout)
                layout.Width = Math.Max(500, page.ClientSize.Width - 20);
        };
        return page;
    }

    private void BuildNavigation()
    {
        _navigation.Controls.Clear();
        var heading = new Label
        {
            Text = "WORKSPACE",
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            ForeColor = Color.FromArgb(119, 136, 153),
            AutoSize = true,
            Margin = new Padding(8, 8, 8, 14)
        };
        _navigation.Controls.Add(heading);
        _navigation.SizeChanged += (_, _) =>
        {
            foreach (var button in _navigationButtons.Values) button.Width = Math.Max(130, _navigation.ClientSize.Width - 22);
        };
    }

    private void RegisterPage(string key, string label, Control page)
    {
        page.Dock = DockStyle.Fill;
        _pages[key] = page;
        var button = new Button
        {
            Text = label,
            Tag = key,
            Height = 42,
            Width = 158,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 8, 0),
            Margin = new Padding(0, 0, 0, 5),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = Color.FromArgb(44, 65, 84),
            Font = new Font("Segoe UI", 9.5F)
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(237, 244, 249);
        button.Click += async (_, _) =>
        {
            if (key.Equals("Computer", StringComparison.OrdinalIgnoreCase))
            {
                ShowPage("Computer");
                if (_query.Text.Trim().Length < 2)
                {
                    _query.Focus();
                    _status.Text = "Enter a computer name above, then select Computers again or press Search computers.";
                    return;
                }
                await RunSearchAsync(SearchKind.Computer);
                return;
            }
            ShowPage(key);
        };
        _navigationButtons[key] = button;
        _navigation.Controls.Add(button);
    }

    private void ShowPage(string key)
    {
        if (!_pages.TryGetValue(key, out var page)) return;
        _activePage = key;
        _contentHost.SuspendLayout();
        _contentHost.Controls.Clear();
        _contentHost.Controls.Add(page);
        page.BringToFront();
        _contentHost.ResumeLayout(true);
        foreach (var (name, button) in _navigationButtons)
        {
            var selected = name.Equals(key, StringComparison.OrdinalIgnoreCase);
            button.BackColor = selected ? Color.FromArgb(0, 91, 150) : Color.White;
            button.ForeColor = selected ? Color.White : Color.FromArgb(44, 65, 84);
            button.Font = new Font("Segoe UI", 9.5F, selected ? FontStyle.Bold : FontStyle.Regular);
        }
    }

    private void BuildHero()
    {
        _heroPanel.Padding = new Padding(18, 10, 18, 8);
        var eyebrow = new Label { Text = "DIRECTORY LOOKUP", Font = new Font("Segoe UI", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(98, 119, 139), AutoSize = true, Location = new Point(18, 8) };
        _heroTitle.Location = new Point(18, 29); _heroTitle.Font = new Font("Segoe UI", 15F, FontStyle.Bold); _heroTitle.ForeColor = Color.FromArgb(23, 45, 66);
        _heroIdentity.Location = new Point(230, 37); _heroIdentity.ForeColor = Color.FromArgb(83, 106, 126); _heroIdentity.Font = new Font("Segoe UI", 9.5F); _heroIdentity.AutoEllipsis = true; _heroIdentity.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _heroBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right; _heroBadge.AutoSize = false; _heroBadge.Size = new Size(148, 34); _heroBadge.TextAlign = ContentAlignment.MiddleCenter;
        _heroBadge.BackColor = Color.FromArgb(232, 246, 238); _heroBadge.ForeColor = Color.FromArgb(35, 115, 68); _heroBadge.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        _copySummary.Anchor = AnchorStyles.Top | AnchorStyles.Right; StyleButton(_copySummary); _copySummary.AutoSize = false; _copySummary.Size = new Size(210, 34);
        _heroPanel.Controls.AddRange([eyebrow, _heroTitle, _heroIdentity, _heroBadge, _copySummary]);
        _heroPanel.Resize += (_, _) => PositionHeroActions();
        PositionHeroActions();
    }

    private void PositionHeroActions()
    {
        var right = _heroPanel.ClientSize.Width - 18;
        if (_copySummary.Visible)
        {
            _copySummary.Location = new Point(right - _copySummary.Width, 25);
            right = _copySummary.Left - 12;
        }
        if (_heroBadge.Visible)
        {
            _heroBadge.Location = new Point(right - _heroBadge.Width, 25);
            right = _heroBadge.Left - 14;
        }
        _heroIdentity.Width = Math.Max(80, right - _heroIdentity.Left);
    }

    private static DataGridView CreateGrid()
    {
        return new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            BackgroundColor = Color.White, BorderStyle = BorderStyle.None, GridColor = Color.FromArgb(229, 235, 241),
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            EnableHeadersVisualStyles = false, ColumnHeadersHeight = 40,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
            DefaultCellStyle = new DataGridViewCellStyle { WrapMode = DataGridViewTriState.True, Padding = new Padding(8, 5, 8, 5), Font = new Font("Segoe UI", 9.5F), ForeColor = Color.FromArgb(32, 50, 70), SelectionBackColor = Color.FromArgb(225, 240, 250), SelectionForeColor = Color.FromArgb(32, 50, 70) },
            AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(249, 251, 253) },
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(239, 244, 248), ForeColor = Color.FromArgb(36, 59, 80), Font = new Font("Segoe UI", 9F, FontStyle.Bold), Padding = new Padding(8, 5, 8, 5) }
        };
    }

    private static void StyleButton(Button button, bool primary = false)
    {
        button.AutoSize = true; button.Height = 34; button.Margin = new Padding(0, 0, 8, 0); button.Padding = new Padding(12, 2, 12, 2);
        button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = Color.FromArgb(215, 224, 232);
        button.FlatAppearance.BorderSize = 1; button.FlatAppearance.MouseOverBackColor = Color.FromArgb(237, 244, 249);
        button.BackColor = Color.White; button.ForeColor = Color.FromArgb(38, 59, 78); button.Font = new Font("Segoe UI", 9F);
        if (primary)
        {
            button.BackColor = Color.FromArgb(0, 91, 150); button.ForeColor = Color.White;
            button.FlatAppearance.BorderSize = 0; button.FlatAppearance.MouseOverBackColor = Color.FromArgb(0, 75, 124);
        }
    }

    private void LoadXdsControllers()
    {
        try
        {
            var names = Dns.GetHostAddresses("xds.scania.com")
                .SelectMany(address => { try { return new[] { Dns.GetHostEntry(address).HostName.Split('.')[0] }; } catch { return Array.Empty<string>(); } })
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
            if (names.Count == 0) names.Add("xds.scania.com");
            _xdsDc.Items.AddRange(names.Cast<object>().ToArray()); _xdsDc.SelectedIndex = 0;
        }
        catch { _xdsDc.Items.Add("xds.scania.com"); _xdsDc.SelectedIndex = 0; }
    }

    private string CurrentServer => _global.Checked ? "global.scd.scania.com" :
        (_xdsDc.SelectedItem?.ToString() is { Length: > 0 } dc && dc.Contains('.') ? dc : $"{_xdsDc.SelectedItem}.xds.scania.com");

    private void UpdateButtons()
    {
        var ready = _query.Text.Trim().Length >= 2;
        _searchUser.Enabled = ready; _searchComputer.Enabled = ready; _searchGroup.Enabled = ready;
        _compare.Enabled = _currentUser is not null; _copySummary.Enabled = _currentUser is not null;
        _xdsDc.Enabled = _xds.Checked;
        _xdsDc.Visible = _xds.Checked;
    }

    private async Task RunSearchAsync(SearchKind kind)
    {
        var query = _query.Text.Trim();
        if (query.Length < 2) { MessageBox.Show("Enter at least two characters.", "Search", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        await WithBusyAsync(async () =>
        {
            var server = CurrentServer; var service = new DirectoryService(server);
            var choices = await Task.Run(() => kind == SearchKind.User ? service.SearchUsers(query) : service.SearchComputers(query));
            if (choices.Count == 0) { _status.Text = $"No {kind.ToString().ToLowerInvariant()} matches found in {server}."; return; }
            var selected = choices.Count == 1 ? choices[0] : ChooseItem(choices, kind == SearchKind.User ? "Select matching user" : "Select matching computer");
            if (selected is null) return;
            if (kind == SearchKind.User)
            {
                var data = await Task.Run(() => service.GetUser(selected.DistinguishedName));
                _currentUser = data; _currentUserChoice = selected; _currentServer = server;
                PopulateUserReport(data);
                _heroTitle.Text = "Account overview";
                _heroIdentity.Location = new Point(230, 37);
                _heroIdentity.Visible = true;
                _heroIdentity.Text = $"{selected.Name}   ({selected.Account})";
                _heroBadge.Text = "Lookup complete"; _heroBadge.Visible = true;
                _copySummary.Visible = true;
                PositionHeroActions();
                ShowPage("Profile"); _status.Text = $"Loaded {selected.Name} ({selected.Account}) from {server}.";
                UpdateButtons();
            }
            else
            {
                var data = await Task.Run(() => service.GetComputer(selected.DistinguishedName));
                FillReportPage(_computerPage, data,
                    ("Computer identity", new[] { "Computer name", "Account", "DNS name", "Description" }),
                    ("System and ownership", new[] { "Operating system", "OS version", "Enabled", "Managed by", "Last sign-in", "Created", "Modified" }),
                    ("Direct groups", new[] { "Direct groups" }));
                _heroTitle.Text = "Computer overview"; _heroIdentity.Location = new Point(230, 37); _heroIdentity.Visible = true; _heroIdentity.Text = $"{selected.Name}   ({selected.Details})";
                _heroBadge.Text = "Lookup complete"; _heroBadge.Visible = true;
                _copySummary.Visible = false;
                PositionHeroActions();
                ShowPage("Computer"); _status.Text = $"Loaded computer {selected.Name} from {server}.";
            }
        });
    }

    private void PopulateUserReport(Dictionary<string, string> data)
    {
        _reportData.Clear(); foreach (var pair in data) _reportData[pair.Key] = pair.Value;
        FillReportPage(_profilePage, data,
            ("User information", new[] { "First name", "Last name", "Telephone", "Mobile", "Email", "Title", "Employment type" }),
            ("Location information", new[] { "City", "Country", "Company", "Department", "Cost centre", "Building" }));
        FillReportPage(_accountPage, data,
            ("Account information", new[] { "User ID", "Enabled", "Account locked", "Password never expires", "Password expired", "Password expires", "Last sign-in", "Created", "Last modified", "Account expires", "Last bad password attempt", "Password last set", "Manager", "Allowed logon computers" }));
        FillReportPage(_messagingPage, data,
            ("Office 365 and messaging", new[] { "Migrated to Office 365", "Skype access", "Office 365 groups", "Group mailbox access", "Distribution lists", "Mobile Sync", "Mobile WLAN" }));
        FillReportPage(_accessPage, data,
            ("Network and sign-in", new[] { "MFA", "VPN", "External VPN", "Mobile for dial-in", "Proxy Deny" }),
            ("Remote access", new[] { "Primus access", "Primus desktop", "VDI objects" }),
            ("Application access", new[] { "Filedrop", "Perforce", "Matris", "Catia", "3DExperience", "TESTiT", "OAS", "Maximo", "REFLEX", "SAIL", "SAIL2" }),
            ("Directory memberships", new[] { "Direct groups" }),
            ("Other access", new[] { "Global User", "Global Admin", "XDS User", "XDS Admin", "VW" }));
        FillReportPage(_devicesPage, data,
            ("Managed devices", new[] { "Managed computers", "CLA-related nodes" }),
            ("Work environment", new[] { "Home drive", "Home directory", "Logon script", "Home drive / script note" }));
    }

    private static void FillReportPage(Panel page, IReadOnlyDictionary<string, string> data,
        params (string Title, string[] Fields)[] sections)
    {
        page.SuspendLayout();
        page.Controls.Clear();
        page.AutoScrollPosition = Point.Empty;
        var layout = new TableLayoutPanel
        {
            Location = new Point(0, 0),
            Size = new Size(Math.Max(500, page.ClientSize.Width - 20), 1),
            ColumnCount = 2,
            RowCount = 0,
            AutoSize = false,
            BackColor = page.BackColor,
            Padding = new Padding(0),
            Margin = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.AddRows
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var totalHeight = 0;
        foreach (var section in sections)
        {
            AddLayoutRow(layout, CreateSectionHeader(section.Title), null, 36, ref totalHeight);
            var fields = section.Fields.Select(name =>
                (Name: name, Value: data.TryGetValue(name, out var value) ? value : "—")).ToList();
            for (var i = 0; i < fields.Count;)
            {
                var first = fields[i];
                var firstIsLong = first.Value.Contains(Environment.NewLine, StringComparison.Ordinal);
                var secondIsLong = i + 1 < fields.Count && fields[i + 1].Value.Contains(Environment.NewLine, StringComparison.Ordinal);
                if (firstIsLong)
                {
                    var height = Math.Clamp(92 + first.Value.Split(Environment.NewLine).Length * 14, 150, 240);
                    AddLayoutRow(layout, CreateFieldCard(first.Name, first.Value), null, height, ref totalHeight);
                    i++;
                }
                else if (secondIsLong)
                {
                    AddLayoutRow(layout, CreateFieldCard(first.Name, first.Value), null, 72, ref totalHeight);
                    i++;
                }
                else
                {
                    Control? second = i + 1 < fields.Count ? CreateFieldCard(fields[i + 1].Name, fields[i + 1].Value) : null;
                    AddLayoutRow(layout, CreateFieldCard(first.Name, first.Value), second, 72, ref totalHeight);
                    i += second is null ? 1 : 2;
                }
            }
        }
        layout.Height = Math.Max(40, totalHeight);
        page.Controls.Add(layout);
        layout.BringToFront();
        page.ResumeLayout(true);
    }

    private static void AddLayoutRow(TableLayoutPanel layout, Control first, Control? second, int height, ref int totalHeight)
    {
        var row = layout.RowCount++;
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.Controls.Add(first, 0, row);
        if (second is null)
        {
            layout.SetColumnSpan(first, 2);
        }
        else
        {
            layout.Controls.Add(second, 1, row);
        }
        totalHeight += height;
    }

    private static Control CreateSectionHeader(string title)
    {
        var header = new Panel { Dock = DockStyle.Fill, Margin = new Padding(4, 8, 4, 2), BackColor = Color.FromArgb(243, 247, 251) };
        var accent = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = Color.FromArgb(0, 91, 150) };
        var label = new Label { Text = title.ToUpperInvariant(), Dock = DockStyle.Fill, Padding = new Padding(12, 0, 4, 0), ForeColor = Color.FromArgb(69, 91, 111), Font = new Font("Segoe UI", 8F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
        header.Controls.Add(label); header.Controls.Add(accent);
        return header;
    }

    private static Control CreateFieldCard(string name, string value)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(4),
            Padding = new Padding(12, 8, 10, 8),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        var label = new Label
        {
            Text = name.ToUpperInvariant(),
            Dock = DockStyle.Top,
            Height = 19,
            ForeColor = Color.FromArgb(119, 136, 153),
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            AutoEllipsis = true
        };
        Control valueView;
        if (value.Contains(Environment.NewLine, StringComparison.Ordinal))
        {
            valueView = new TextBox
            {
                Text = value,
                ReadOnly = true,
                Multiline = true,
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(32, 50, 70),
                Font = new Font("Segoe UI", 9F)
            };
        }
        else
        {
            valueView = new Label
            {
                Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                ForeColor = ValueColor(name, value),
                Font = new Font("Segoe UI", 10F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft
            };
        }
        card.Controls.Add(valueView); card.Controls.Add(label);
        return card;
    }

    private static Color ValueColor(string name, string value)
    {
        if (value.Equals("Yes", StringComparison.OrdinalIgnoreCase) &&
            (name.Contains("enabled", StringComparison.OrdinalIgnoreCase) || name.Contains("access", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("MFA", StringComparison.OrdinalIgnoreCase) || name.Equals("VPN", StringComparison.OrdinalIgnoreCase))) return Color.FromArgb(35, 114, 70);
        if (value.Equals("No", StringComparison.OrdinalIgnoreCase) &&
            (name.Contains("enabled", StringComparison.OrdinalIgnoreCase) || name.Contains("access", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("MFA", StringComparison.OrdinalIgnoreCase) || name.Equals("VPN", StringComparison.OrdinalIgnoreCase))) return Color.FromArgb(185, 58, 58);
        if (value.Equals("Locked", StringComparison.OrdinalIgnoreCase) || value.Equals("Expired", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(185, 58, 58);
        return Color.FromArgb(32, 50, 70);
    }

    private void SetEmptyReport()
    {
        foreach (var page in new[] { _profilePage, _accountPage, _messagingPage, _accessPage, _devicesPage, _computerPage }) SetEmptyPage(page);
        _heroTitle.Text = "Look up a user or computer"; _heroIdentity.Text = "Search Scania directory information";
        _heroIdentity.Location = new Point(18, 54); _heroIdentity.Visible = false;
        _heroBadge.Visible = false; _copySummary.Visible = false;
        PositionHeroActions();
    }

    private static void SetEmptyPage(Panel page)
    {
        page.Controls.Clear();
        page.AutoScrollPosition = Point.Empty;
        var empty = new Panel { Size = new Size(500, 100), Location = new Point(16, 16), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(18) };
        var title = new Label { Text = "Ready when you are", Font = new Font("Segoe UI", 12F, FontStyle.Bold), ForeColor = Color.FromArgb(23, 45, 66), AutoSize = true, Location = new Point(18, 16) };
        var note = new Label { Text = "Search for a person or computer to see directory details here.", ForeColor = Color.FromArgb(105, 123, 141), AutoSize = true, Location = new Point(18, 50) };
        empty.Controls.AddRange([title, note]); page.Controls.Add(empty);
    }

    private async Task OpenGroupsAsync()
    {
        var query = _query.Text.Trim();
        if (query.Length < 2) { MessageBox.Show("Enter at least two characters to search for groups.", "Group search"); return; }
        await WithBusyAsync(async () =>
        {
            var service = new DirectoryService(CurrentServer);
            var found = await Task.Run(() => service.SearchGroups(query));
            if (found.Count == 0) { _status.Text = "No matching groups found."; return; }
            using var dialog = new GroupLookupForm(service, found); dialog.ShowDialog(this);
            _status.Text = "Group search closed.";
        });
    }

    private async Task CompareAsync()
    {
        if (_currentUser is null || _currentUserChoice is null || _currentServer is null) return;
        var query = PromptDialog.Show(this, "Compare accounts", "Enter the second user ID, name or email:");
        if (string.IsNullOrWhiteSpace(query)) return;
        await WithBusyAsync(async () =>
        {
            var service = new DirectoryService(_currentServer);
            var matches = await Task.Run(() => service.SearchUsers(query.Trim()));
            if (matches.Count == 0) { MessageBox.Show("No matching account found.", "Compare accounts"); return; }
            var selected = matches.Count == 1 ? matches[0] : ChooseItem(matches, "Select the second account");
            if (selected is null) return;
            var other = await Task.Run(() => service.GetUser(selected.DistinguishedName));
            var fields = new[] { "Enabled", "Account locked", "Password never expires", "Password expired", "Password expires", "Last sign-in", "Account expires", "Department", "Manager", "Email", "Company", "Building" };
            var rows = fields.Select(field => new CompareRow(field, _currentUser.GetValueOrDefault(field, "—"), other.GetValueOrDefault(field, "—"))).ToList();
            var firstGroups = _currentUser.GetValueOrDefault("DirectGroupsRaw", "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var secondGroups = other.GetValueOrDefault("DirectGroupsRaw", "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            rows.Add(new CompareRow("Groups only in current account", string.Join(Environment.NewLine, firstGroups.Except(secondGroups).OrderBy(x => x)), ""));
            rows.Add(new CompareRow("Groups only in compared account", "", string.Join(Environment.NewLine, secondGroups.Except(firstGroups).OrderBy(x => x))));
            _compareGrid.Columns.Clear(); _compareGrid.Rows.Clear();
            _compareGrid.Columns.Add("field", "Field"); _compareGrid.Columns.Add("first", _currentUserChoice.Name);
            _compareGrid.Columns.Add("second", selected.Name); _compareGrid.Columns.Add("result", "Result");
            _compareGrid.Columns[0].FillWeight = 22; _compareGrid.Columns[1].FillWeight = 33; _compareGrid.Columns[2].FillWeight = 33; _compareGrid.Columns[3].FillWeight = 12;
            foreach (var row in rows)
            {
                var same = StringComparer.OrdinalIgnoreCase.Equals(row.First, row.Second);
                _compareGrid.Rows.Add(row.Field, row.First, row.Second, same ? "Same" : "Different");
            }
            ShowPage("Compare"); _status.Text = $"Compared {_currentUserChoice.Account} with {selected.Account}.";
        });
    }

    private async Task WithBusyAsync(Func<Task> work)
    {
        SetBusy(true);
        try { await work(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Directory lookup failed", MessageBoxButtons.OK, MessageBoxIcon.Error); _status.Text = "Lookup failed. Check network access and directory permissions."; }
        finally { SetBusy(false); }
    }

    private void SetBusy(bool busy)
    {
        UseWaitCursor = busy; _searchUser.Enabled = !busy && _query.Text.Trim().Length >= 2;
        _searchComputer.Enabled = !busy && _query.Text.Trim().Length >= 2;
        _searchGroup.Enabled = !busy && _query.Text.Trim().Length >= 2;
        _compare.Enabled = !busy && _currentUser is not null;
        _copySummary.Enabled = !busy && _currentUser is not null; _clear.Enabled = !busy;
    }

    private static DirectoryChoice? ChooseItem(IReadOnlyList<DirectoryChoice> choices, string title)
    {
        using var picker = new Form { Text = title, StartPosition = FormStartPosition.CenterParent, Size = new Size(730, 440), MinimizeBox = false, MaximizeBox = false };
        var list = new ListBox { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10F), IntegralHeight = false };
        foreach (var item in choices) list.Items.Add(item);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        var select = new Button { Text = "Select", DialogResult = DialogResult.OK, Width = 100 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 100 };
        footer.Controls.AddRange([select, cancel]); picker.Controls.Add(list); picker.Controls.Add(footer); picker.AcceptButton = select; picker.CancelButton = cancel;
        list.DoubleClick += (_, _) => { if (list.SelectedItem is not null) picker.DialogResult = DialogResult.OK; };
        return picker.ShowDialog() == DialogResult.OK ? list.SelectedItem as DirectoryChoice : null;
    }

    private void ClearAll()
    {
        _query.Clear(); _compareGrid.Rows.Clear(); _reportData.Clear();
        _currentUser = null; _currentUserChoice = null; _currentServer = null; ShowPage("Profile");
        SetEmptyReport(); _status.Text = "Ready"; UpdateButtons();
    }

    private void CopySummary()
    {
        if (_currentUser is null) return;
        var summary = _currentUser.Where(p => !p.Key.EndsWith("Raw", StringComparison.OrdinalIgnoreCase))
            .Select(p => $"{p.Key}: {p.Value}");
        Clipboard.SetText(string.Join(Environment.NewLine, summary)); _status.Text = "Support summary copied to clipboard.";
    }

    private enum SearchKind { User, Computer }
    private sealed record CompareRow(string Field, string First, string Second);
}
