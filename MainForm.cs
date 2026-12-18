using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Krypton.Toolkit;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace CSLittleHelper;

internal sealed class MainForm : Form
{
    private static readonly Color ScaniaNavy = Theme.Navy;
    private static readonly Color ScaniaBlue = Theme.Accent;
    private static readonly Color ScaniaRed = Theme.ScaniaRed;
    private readonly IServiceProvider _serviceProvider;
    private readonly KryptonTextBox _query = new();
    private readonly Label _queryPlaceholder = new()
    {
        Text = "Search users, computers or groups",
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = Theme.TextMuted,
        BackColor = Theme.SurfaceAlt,
        Font = Theme.BodyMedium,
        Margin = new Padding(0),
        Padding = new Padding(1, 0, 0, 0),
    };

    private readonly RadioButton _global = new() { Text = "GLOBAL", Checked = true, AutoSize = true, Visible = false };
    private readonly RadioButton _xds = new() { Text = "XDS", AutoSize = true, Visible = false };
    private readonly ComboBox _xdsDc = new() { Width = 210, DropDownStyle = ComboBoxStyle.DropDownList, Visible = false };
    private readonly SegmentedControl _directorySwitch = new("GLOBAL", "XDS");
    private readonly ModernButton _searchUser = new() { Text = "Search" };
    private readonly ModernButton _searchComputer = new() { Text = "Search computers" };
    private readonly ModernButton _searchGroup = new() { Text = "Search groups" };
    private readonly ModernButton _compare = new() { Text = "Compare accounts" };
    private readonly ModernButton _copySummary = new() { Text = "Copy support overview", Enabled = false };
    private readonly ModernButton _collectCaseFile = new() { Text = "Collect case file", Enabled = false, Visible = false };
    private readonly ModernButton _clear = new() { Text = "Clear" };
    private readonly ModernButton _prevPageButton = new() { Text = "← Prev", Enabled = false, Visible = false };
    private readonly ModernButton _nextPageButton = new() { Text = "Next →", Enabled = false, Visible = false };
    private readonly Label _pageInfoLabel = new() { Text = string.Empty, AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.Small, Visible = false };
    private readonly Label _status = new() { Text = "Ready" };
    private readonly Label _heroEyebrow = new() { Text = "DIRECTORY LOOKUP" };
    private readonly Label _heroTitle = new() { Text = "Look up a user or computer" };
    private readonly Label _heroIdentity = new() { Text = "Search Scania directory information" };
    private readonly Pill _heroBadge = new() { Text = "Ready", Visible = false };
    private readonly PictureBox _brandLogo = new() { Size = new Size(30, 30), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent, Margin = new Padding(0, 0, 12, 0) };
    private readonly Panel _contentHost = new() { Dock = DockStyle.Fill, BackColor = Theme.Page };
    private readonly FlowLayoutPanel _navigation = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Navy, Padding = new Padding(0), AutoScroll = false };
    private readonly ProfilePage _profilePage;
    private readonly AccountPage _accountPage;
    private readonly MessagingPage _messagingPage;
    private readonly AccessPage _accessPage;
    private readonly DevicesPage _devicesPage;
    private readonly Panel _computerPage = CreateReportPage();
    private readonly Panel _clientCenterPage = CreateReportPage();
    private readonly Panel _softwareInventoryPage = CreateReportPage();
    private readonly Panel _comparePage = CreateReportPage();
    private readonly Panel _powerShellRunnerPage = CreateReportPage();
    // New service pages
    private readonly Panel _eventLogPage = CreateReportPage();
    private readonly Panel _servicesPage = CreateReportPage();
    private readonly Panel _wmiBrowserPage = CreateReportPage();
    private readonly Panel _ccmCachePage = CreateReportPage();
    private readonly Panel _clientHealthPage = CreateReportPage();
    private readonly Panel _clientLogsPage = CreateReportPage();
    private readonly Panel _logBriefPage = CreateReportPage();
    private readonly Panel _clientAgentPage = CreateReportPage();
    private readonly Panel _compliancePage = CreateReportPage();
    private readonly Panel _stateMessagesPage = CreateReportPage();
    private readonly Panel _defenderPage = CreateReportPage();
    private readonly Panel _powerPage = CreateReportPage();
    private readonly Panel _softwareDistributionPage = CreateReportPage();
    private readonly Panel _caseFileBundlePage = CreateReportPage();
    private readonly Panel _winRmReadinessPage = CreateReportPage();
    private readonly Panel _policyBrowserPage = CreateReportPage();
    private readonly Panel _registryPage = CreateReportPage();
    private readonly Panel _networkDiagnosticsPage = CreateReportPage();
    private readonly Panel _fileBrowserPage = CreateReportPage();
    private readonly Panel _scheduledTasksPage = CreateReportPage();
    private readonly Panel _processManagerPage = CreateReportPage();
    private readonly Panel _certificatePage = CreateReportPage();
    private readonly Panel _updateCompliancePage = CreateReportPage();
    private readonly Panel _driverInventoryPage = CreateReportPage();
    private readonly Panel _contentDistributionPage = CreateReportPage();
    private readonly Panel _reportGeneratorPage = CreateReportPage();
    private readonly BulkActionsPage _bulkActionsPage;
    private readonly ServiceNowPage _serviceNowPage;
    private readonly ModernButton _themeToggle = new()
    {
        Text = "Dark theme",
        Kind = ButtonKind.Ghost,
        Glyph = Theme.GlyphMoon,
        AutoSizeToContent = false,
        Height = 30,
        Dock = DockStyle.Fill,
        Margin = new Padding(0, 8, 0, 0),
    };

    private TableLayoutPanel? _clientCenterLayout;
    private FlowLayoutPanel? _clientCenterActions;
    private readonly Dictionary<string, Control> _pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, NavItem> _navigationItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly KryptonDataGridView _compareGrid = new()
    {
        Dock = DockStyle.Fill,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        Margin = new Padding(0),
    };

    private readonly KryptonDataGridView _clientCenterGrid = new();
    private readonly KryptonDataGridView _softwareInventoryGrid = new();
    private readonly KryptonTextBox _softwareInventoryFilter = new() { Width = 330 };
    private readonly ModernButton _loadSoftwareInventory = new() { Text = "Load installed software", Enabled = false };
    private readonly Label _softwareInventoryTargetLabel = new() { AutoSize = true, Text = "Search for a computer first." };
    private readonly Label _softwareInventorySummary = new() { AutoSize = true, Text = "No software list loaded." };
    private List<InstalledSoftwareItem> _softwareInventoryItems = [];
    private string? _softwareInventoryTarget;
    private readonly ModernButton _readClientStatus = new() { Text = "Read client status", Enabled = false };
    private readonly ModernButton _configureClientCenterConnection = new() { Text = "Connection settings" };
    private readonly ModernButton _requestPolicy = new() { Text = "Request machine policy", Enabled = false };
    private readonly ModernButton _evaluatePolicy = new() { Text = "Evaluate machine policy", Enabled = false };
    private readonly ModernButton _hardwareInventory = new() { Text = "Hardware inventory", Enabled = false };
    private readonly ModernButton _discoveryRecord = new() { Text = "DDR", Enabled = false };
    private readonly ModernButton _requestUserPolicy = new() { Text = "Request user policy", Enabled = false };
    private readonly ModernButton _evaluateUserPolicy = new() { Text = "Evaluate user policy", Enabled = false };
    private readonly ModernButton _softwareUpdateScan = new() { Text = "Software update scan", Enabled = false };
    private readonly ModernButton _softwareUpdateEvaluation = new() { Text = "Update evaluation", Enabled = false };
    private readonly ModernButton _applicationEvaluation = new() { Text = "Application deployment evaluation", Enabled = false };
    private readonly ModernButton _gpUpdate = new() { Text = "GPUpdate (computer)", Enabled = false };
    private readonly ModernButton _clearCcmCache = new() { Text = "Clear CCM cache", Enabled = false, Kind = ButtonKind.Secondary };
    private readonly ModernButton _uninstallProgram = new() { Text = "Uninstall program…", Enabled = false, Kind = ButtonKind.Secondary };
    private readonly ModernButton _installProgram = new() { Text = "Install program…", Enabled = false, Kind = ButtonKind.Secondary };
    private readonly ModernButton _remoteAssistance = new() { Text = "Remote Assistance", Enabled = false, Kind = ButtonKind.Secondary };
    private readonly ModernButton _remoteDesktop = new() { Text = "Remote Desktop", Enabled = false, Kind = ButtonKind.Secondary };
    private readonly ModernButton _computerManagement = new() { Text = "Computer Management", Enabled = false, Kind = ButtonKind.Secondary };
    private readonly ModernButton _systemInformation = new() { Text = "System Information", Enabled = false, Kind = ButtonKind.Secondary };
    private readonly Label _clientCenterHint = new() { Text = "Read client status or run a confirmed client cycle. Some actions can cause assigned deployments to be processed." };
    private readonly KryptonComboBox _clientLogs = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly NumericUpDown _clientLogLines = new() { Minimum = 25, Maximum = 2000, Increment = 25, Value = 300, Width = 70 };
    private readonly CheckBox _clientLogProblemsOnly = new() { Text = "Errors and warnings only", AutoSize = true };
    private readonly ModernButton _clientLogRefresh = new() { Text = "Refresh list" };
    private readonly ModernButton _clientLogRead = new() { Text = "Read tail", Enabled = false };
    private readonly ModernButton _clientLogCopy = new() { Text = "Copy", Enabled = false };
    private readonly ModernButton _clientLogSave = new() { Text = "Save…", Enabled = false };
    private readonly Label _clientLogSummary = new() { AutoSize = true, Text = "Read client status to load the log list." };
    private readonly RichTextBox _clientLogContents = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, DetectUrls = false, HideSelection = false,
        ScrollBars = RichTextBoxScrollBars.Both, BorderStyle = BorderStyle.None,
        BackColor = Theme.LogBack, ForeColor = Theme.LogText,
        Font = Theme.Mono,
    };

    private readonly ModernButton _queryClear = new()
    {
        Text = string.Empty, Visible = false, Width = 28,
        Margin = new Padding(0), Padding = new Padding(0),
    };

    private readonly Label _statusDirectory = new() { Text = "GLOBAL" };
    private readonly Label _statusConnection = new() { Text = "Current Windows account" };
    private readonly Label _statusUpdated = new() { Text = "Not updated" };
    private readonly Spinner _spinner = new();
    private List<ConfigMgrClientLog> _clientLogItems = [];
    private bool _busy;
    private bool _hidingNavScrollBar;
    private bool _shuttingDown;
    private SearchKind _lastSearchKind = SearchKind.User;
    private DateTime? _lastRefresh;
    private readonly Dictionary<string, string> _reportData = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _navSections = new(StringComparer.OrdinalIgnoreCase);
    private readonly ToolTip _cardToolTip = new() { AutoPopDelay = 4500, InitialDelay = 500, ReshowDelay = 200 };
    private Dictionary<string, string>? _currentUser;
    private Dictionary<string, string>? _currentComputer;
    private DirectoryChoice? _currentUserChoice;
    private string? _currentComputerDnsName;
    private string? _currentComputerName;
    private ClientHealthPage? _clientHealthView;
    private ClientLogsPage? _clientLogsView;
    private LogBriefPage? _logBriefView;
    private ClientAgentPage? _clientAgentView;
    private CompliancePage? _complianceView;
    private StateMessagesPage? _stateMessagesView;
    private DefenderPage? _defenderView;
    private PowerManagementPage? _powerView;
    private SoftwareDistributionPage? _softwareDistributionView;
    private CaseFileBundlePage? _caseFileBundleView;
    private WinRmReadinessPage? _winRmReadinessView;
    private PolicyBrowserPage? _policyBrowserView;
    private RemoteRegistryPage? _registryView;
    private string? _currentServer;
    private string _activePage = "Profile";
    private ClientCenterConnectionSettings _clientCenterConnection;
    private readonly AdminCredentialStore _credentialStore;
    private readonly Label _userRole = new();
    private bool _signInPromptShown;
    // New service instances (lazy-initialized when computer is selected)
    private EventLogService? _eventLogService;
    private NetworkDiagnosticsService? _networkDiagnosticsService;
    private RemoteFileSystemService? _remoteFileSystemService;
    private ScheduledTasksService? _scheduledTasksService;
    private ProcessManagerService? _processManagerService;
    private CertificateService? _certificateService;
    private UpdateComplianceService? _updateComplianceService;
    private DriverInventoryService? _driverInventoryService;
    private ContentDistributionService? _contentDistributionService;

    private readonly AuditService _auditService;
    private readonly System.Windows.Forms.Timer _searchDebounceTimer = new();
    private string _pendingSearchQuery = string.Empty;
    private SearchKind _pendingSearchKind = SearchKind.User;
    private int _searchPage = 0;
    private const int SearchPageSize = 50;

    public MainForm(IServiceProvider serviceProvider, AuditService auditService, AdminCredentialStore credentialStore)
    {
        _serviceProvider = serviceProvider;
        _auditService = auditService;
        _credentialStore = credentialStore;
        _clientCenterConnection = credentialStore.Current;
        Text = "CS Little Helper";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        MinimumSize = new Size(1024, 680);
        ClientSize = new Size(1280, 800);
        BackColor = Theme.Page;
        Font = Theme.Body;
        DoubleBuffered = true;
        KeyPreview = true;
        using (var appIcon = LoadApplicationIcon())
        {
            if (appIcon is not null)
            {
                Icon = (Icon)appIcon.Clone();
                _brandLogo.Image = appIcon.ToBitmap();
            }
        }

        // Initialize new pages
        _profilePage = new ProfilePage(() => _currentUser, () => _currentUserChoice?.Name, msg => _status.Text = msg);
        _accountPage = new AccountPage(() => _currentUser, () => _currentUserChoice?.Name, msg => _status.Text = msg, _serviceProvider, _auditService);
        _messagingPage = new MessagingPage(msg => _status.Text = msg);
        _accessPage = new AccessPage(() => _currentUser, () => _currentUserChoice?.Name, msg => _status.Text = msg);
        _devicesPage = new DevicesPage(() => _currentUser, () => _currentUserChoice?.Name, msg => _status.Text = msg);
        _bulkActionsPage = new BulkActionsPage(
            _serviceProvider.GetRequiredService<Func<string, DirectoryService>>(),
            () => CurrentServer,
            () => _clientCenterConnection,
            _auditService,
            msg => _status.Text = msg);

        _serviceNowPage = new ServiceNowPage(_serviceProvider, _auditService, _serviceProvider.GetRequiredService<ServiceNowSettings>(), msg => _status.Text = msg);

        BuildLayout();
        
        // Set up search debounce timer (prevents excessive AD queries on 200k-employee directory)
        _searchDebounceTimer.Interval = 500;
        _searchDebounceTimer.Tick += async (_, _) =>
        {
            _searchDebounceTimer.Stop();
            if (!string.IsNullOrWhiteSpace(_pendingSearchQuery) && _pendingSearchQuery.Length >= 2)
            {
                await RunSearchAsync(_pendingSearchKind, resetPage: true);
            }
        };

        // Apply the design language to the command buttons
        _searchUser.Kind = ButtonKind.Primary;
        _searchUser.Glyph = Theme.GlyphSearch;
        _searchComputer.Kind = ButtonKind.Secondary;
        _searchGroup.Kind = ButtonKind.Secondary;
        _compare.Kind = ButtonKind.Secondary;
        _clear.Kind = ButtonKind.Secondary;
        _copySummary.Kind = ButtonKind.Secondary;
        _copySummary.Glyph = Theme.GlyphCopy;
        _collectCaseFile.Kind = ButtonKind.Secondary;
        _loadSoftwareInventory.Kind = ButtonKind.Primary;
        _loadSoftwareInventory.Glyph = Theme.GlyphPackage;
        _readClientStatus.Kind = ButtonKind.Primary;
        _readClientStatus.Glyph = Theme.GlyphRefresh;
        _configureClientCenterConnection.Kind = ButtonKind.Secondary;
        _requestPolicy.Kind = ButtonKind.Secondary;
        _evaluatePolicy.Kind = ButtonKind.Secondary;
        _hardwareInventory.Kind = ButtonKind.Secondary;
        _discoveryRecord.Kind = ButtonKind.Secondary;
        _requestUserPolicy.Kind = ButtonKind.Secondary;
        _evaluateUserPolicy.Kind = ButtonKind.Secondary;
        _softwareUpdateScan.Kind = ButtonKind.Secondary;
        _softwareUpdateEvaluation.Kind = ButtonKind.Secondary;
        _applicationEvaluation.Kind = ButtonKind.Secondary;
        _gpUpdate.Kind = ButtonKind.Secondary;
        _clearCcmCache.Kind = ButtonKind.Secondary;
        _clearCcmCache.Glyph = Theme.GlyphDelete;
        _uninstallProgram.Kind = ButtonKind.Danger;
        _uninstallProgram.Glyph = Theme.GlyphDelete;
        _installProgram.Kind = ButtonKind.Secondary;
        _installProgram.Glyph = Theme.GlyphAdd;
        _remoteAssistance.Kind = ButtonKind.Secondary;
        _remoteAssistance.Glyph = Theme.GlyphTerminal;
        _remoteDesktop.Kind = ButtonKind.Secondary;
        _remoteDesktop.Glyph = Theme.GlyphComputer;
        _computerManagement.Kind = ButtonKind.Secondary;
        _computerManagement.Glyph = Theme.GlyphCog;
        _systemInformation.Kind = ButtonKind.Secondary;
        _systemInformation.Glyph = Theme.GlyphInfo;
        _clientLogRefresh.Kind = ButtonKind.Secondary;
        _clientLogRead.Kind = ButtonKind.Primary;
        _clientLogCopy.Kind = ButtonKind.Secondary;
        _clientLogSave.Kind = ButtonKind.Secondary;

        // The clear button is an icon-only affordance inside the search field.
        _queryClear.Kind = ButtonKind.Ghost;
        _queryClear.Glyph = Theme.GlyphClear;
        _queryClear.AutoSizeToContent = false;
        _queryClear.Width = 34;
        _queryClear.Height = 30;
        _queryClear.Padding = new Padding(0);
        _queryClear.Margin = new Padding(0);

        // Apply to textboxes
        KryptonScania.Apply(_softwareInventoryFilter);
        
        // Apply to grids
        KryptonScania.Apply(_softwareInventoryGrid);
        KryptonScania.Apply(_compareGrid);
        KryptonScania.Apply(_clientCenterGrid);
        
        // Apply to panels in command bar
        // (Will be done in BuildCommandBar)
        
        _loadSoftwareInventory.Click += async (_, _) => await LoadSoftwareInventoryAsync();
        _softwareInventoryFilter.TextChanged += (_, _) => DisplaySoftwareInventory();
        _searchUser.Click += async (_, _) => await RunSearchAsync(SearchKind.User);
        _searchComputer.Click += async (_, _) => await RunSearchAsync(SearchKind.Computer);
        _searchGroup.Click += async (_, _) => await OpenGroupsAsync();
        _compare.Click += async (_, _) => await CompareAsync();
        _clear.Click += (_, _) => ClearAll();
        _prevPageButton.Click += async (_, _) =>
        {
            if (_searchPage > 0) { _searchPage--;
                await RunSearchAsync(_lastSearchKind); }
        };
        _nextPageButton.Click += async (_, _) =>
        {
            _searchPage++;
            await RunSearchAsync(_lastSearchKind);
        };
        _copySummary.Click += (_, _) => CopySummary();
        _collectCaseFile.Click += async (_, _) => await CollectCaseFileAsync();
        _readClientStatus.Click += async (_, _) => await ReadConfigMgrClientAsync();
        _configureClientCenterConnection.Click += (_, _) => ConfigureClientCenterConnection();
        _clearCcmCache.Click += async (_, _) => await ClearCcmCacheAsync();
        _uninstallProgram.Click += async (_, _) => await UninstallProgramAsync();
        _installProgram.Click += async (_, _) => await InstallProgramAsync();
        _remoteAssistance.Click += async (_, _) => await OfferRemoteAssistanceAsync();
        _remoteDesktop.Click += (_, _) => OpenRemoteDesktop();
        _computerManagement.Click += (_, _) => OpenComputerManagement();
        _systemInformation.Click += (_, _) => OpenSystemInformation();
        _clientLogRefresh.Click += async (_, _) => await LoadClientLogsAsync();
        _clientLogRead.Click += async (_, _) => await ReadSelectedClientLogAsync();
        _clientLogCopy.Click += (_, _) => CopyClientLog();
        _clientLogSave.Click += (_, _) => SaveClientLog();
        _clientLogs.SelectedIndexChanged += (_, _) => UpdateClientLogControls();
        _queryClear.Click += (_, _) =>
        {
            _query.Clear();
            _query.Focus();
        };
        _requestPolicy.Click += async (_, _) => await RunConfigMgrActionAsync(
            "Request machine policy",
            "This asks the selected client to retrieve its assigned computer policy.",
            service => service.RequestMachinePolicy(_currentComputerDnsName!));
        _evaluatePolicy.Click += async (_, _) => await RunConfigMgrActionAsync(
            "Evaluate machine policy",
            "This asks the selected client to evaluate its assigned computer policy. Existing deployments may be reevaluated.",
            service => service.EvaluateMachinePolicy(_currentComputerDnsName!));
        _hardwareInventory.Click += async (_, _) => await RunConfigMgrActionAsync(
            "Hardware inventory",
            "This starts a hardware inventory cycle and sends inventory data according to the client's assigned policy.",
            service => service.TriggerSchedule(_currentComputerDnsName!, ConfigMgrClientService.HardwareInventorySchedule));
        _discoveryRecord.Click += async (_, _) => await RunConfigMgrActionAsync(
            "Data Discovery Record (DDR)",
            "This asks the selected client to send a discovery record to Configuration Manager.",
            service => service.TriggerSchedule(_currentComputerDnsName!, ConfigMgrClientService.DiscoveryDataRecordSchedule));
        _requestUserPolicy.Click += async (_, _) => await RunConfigMgrActionAsync(
            "Request user policy",
            "This asks the selected client to retrieve policy for users.",
            service => service.TriggerSchedule(_currentComputerDnsName!, ConfigMgrClientService.RequestUserPolicySchedule));
        _evaluateUserPolicy.Click += async (_, _) => await RunConfigMgrActionAsync(
            "Evaluate user policy",
            "This asks the selected client to evaluate user policy. User-targeted deployments may be reevaluated.",
            service => service.TriggerSchedule(_currentComputerDnsName!, ConfigMgrClientService.EvaluateUserPolicySchedule));
        _softwareUpdateScan.Click += async (_, _) => await RunConfigMgrActionAsync(
            "Software update scan",
            "This starts a software update scan on the selected client. It does not directly install updates.",
            service => service.TriggerSchedule(_currentComputerDnsName!, ConfigMgrClientService.SoftwareUpdateScanSchedule));
        _softwareUpdateEvaluation.Click += async (_, _) => await RunConfigMgrActionAsync(
            "Software update assignment evaluation",
            "This evaluates assigned software update deployments. Required updates may subsequently install and could require a restart.",
            service => service.TriggerSchedule(_currentComputerDnsName!, ConfigMgrClientService.SoftwareUpdateEvaluationSchedule));
        _applicationEvaluation.Click += async (_, _) => await RunConfigMgrActionAsync(
            "Application deployment evaluation",
            "This asks the selected client to evaluate assigned application deployments. Required deployments may subsequently install or change software.",
            service => service.TriggerSchedule(_currentComputerDnsName!, ConfigMgrClientService.ApplicationEvaluationSchedule));
        _gpUpdate.Click += async (_, _) => await RunGpUpdateAsync();
        _query.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true;
                await RunSearchAsync(SearchKind.User); }
        };
        _query.TextChanged += (_, _) =>
        {
            _queryClear.Visible = _query.TextLength > 0;
            _queryPlaceholder.Visible = _query.TextLength == 0;
            UpdateButtons();

            // Debounce: restart timer so AD isn't queried on every keystroke
            _pendingSearchQuery = _query.Text.Trim();
            _pendingSearchKind = _lastSearchKind;
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Start();
        };
        _global.CheckedChanged += (_, _) =>
        {
            if (_global.Checked && _xds.Checked)
            {
                _xds.Checked = false;
            }

            SyncDirectoryChoice();
        };
        _xds.CheckedChanged += (_, _) =>
        {
            if (_xds.Checked && _global.Checked)
            {
                _global.Checked = false;
            }

            SyncDirectoryChoice();
        };
        _xdsDc.SelectedIndexChanged += (_, _) => { UpdateButtons();
            UpdateStatusSegments(); };
        _directorySwitch.SelectedIndexChanged += (_, _) =>
        {
            if (_directorySwitch.SelectedIndex == 0)
            {
                _global.Checked = true;
            }
            else
            {
                _xds.Checked = true;
            }
        };
        KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.K)
            {
                FocusSearch();
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.F5)
            {
                e.SuppressKeyPress = true;
                await RefreshCurrentViewAsync();
            }
        };
        Load += (_, _) => { LoadXdsControllers();
            ShowNavScrollBar(); };
        Shown += (_, _) => PromptForAdminSignIn();
        FormClosing += (_, _) => _shuttingDown = true;
        FormClosed += (_, _) => { ResetServices();
            _credentialStore.Dispose(); };
        SetEmptyReport();
        UpdateButtons();
        UpdateStatusSegments();

        // Controls built before a palette switch (or built while the saved dark
        // palette is active) get their captured colours translated once here.
        Theme.ApplyTo(this);
        StyleSearchField();
    }

    /// <summary>
    /// The search field intentionally uses a flat, borderless look that the
    /// generic Krypton styling would overwrite, so it is re-applied after any
    /// theme pass.
    /// </summary>
    private void StyleSearchField()
    {
        _query.StateCommon.Back.Color1 = Theme.SurfaceAlt;
        _query.StateCommon.Content.Color1 = Theme.Text;
        _query.StateCommon.Border.DrawBorders = PaletteDrawBorders.None;
        _query.StateActive.Border.DrawBorders = PaletteDrawBorders.None;
        _queryPlaceholder.BackColor = Theme.SurfaceAlt;
        _queryPlaceholder.ForeColor = Theme.TextMuted;
    }

    private void FocusSearch()
    {
        _query.Focus();
        _query.SelectAll();
    }

    private void SyncDirectoryChoice()
    {
        var index = _xds.Checked ? 1 : 0;
        if (_directorySwitch.SelectedIndex != index)
        {
            _directorySwitch.SelectedIndex = index;
        }

        UpdateButtons();
        UpdateStatusSegments();
    }

    private async Task RefreshCurrentViewAsync()
    {
        if (_currentComputerDnsName is not null && _activePage.Equals("ClientCenter", StringComparison.OrdinalIgnoreCase))
        {
            await ReadConfigMgrClientAsync();
            return;
        }

        if (_query.Text.Trim().Length >= 2)
        {
            await RunSearchAsync(_lastSearchKind);
            return;
        }

        FocusSearch();
        Notify("Type at least two characters, then press F5 again.", ToastKind.Info);
    }

    private void BuildLayout()
    {
        SuspendLayout();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = Theme.Page,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.SidebarWidth));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        root.Controls.Add(BuildSidebar(), 0, 0);

        var main = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = Theme.Page,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.TopBarHeight));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.StatusBarHeight));
        main.Controls.Add(BuildTopBar(), 0, 0);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(Theme.SpacingXl, Theme.SpacingSm, Theme.SpacingXl, Theme.SpacingMd),
            BackColor = Theme.Page,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.PageHeaderHeight));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.Controls.Add(_heroPanel, 0, 0);
        _contentHost.Margin = new Padding(0);
        content.Controls.Add(_contentHost, 0, 1);
        main.Controls.Add(content, 0, 1);

        main.Controls.Add(BuildStatusBar(), 0, 2);
        root.Controls.Add(main, 1, 0);

        BuildHero();
        BuildNavigation();
        BuildComparePage();
        BuildSoftwareInventoryPage();
        BuildClientCenterPage();
        BuildPowerShellRunnerPage();
        BuildEventLogPage();
        BuildServicesPage();
        BuildWmiBrowserPage();
        BuildCcmCachePage();
        BuildClientHealthPage();
        BuildClientAgentPage();
        BuildCompliancePage();
        BuildStateMessagesPage();
        BuildDefenderPage();
        BuildPowerPage();
        BuildSoftwareDistributionPage();
        BuildCaseFileBundlePage();
        BuildWinRmReadinessPage();
        BuildPolicyBrowserPage();
        BuildClientLogsPage();
        BuildLogBriefPage();
        BuildRegistryPage();
        BuildNetworkDiagnosticsPage();
        BuildFileBrowserPage();
        BuildScheduledTasksPage();
        BuildProcessManagerPage();
        BuildCertificatePage();
        BuildUpdateCompliancePage();
        BuildDriverInventoryPage();
        BuildContentDistributionPage();
        BuildReportGeneratorPage();
        RegisterPage("Profile", "Profile", _profilePage, Theme.GlyphPerson, "DIRECTORY");
        RegisterPage("Account", "Account", _accountPage, Theme.GlyphAccount);
        RegisterPage("Messaging", "Messaging", _messagingPage, Theme.GlyphMessage);
        RegisterPage("Access", "Access", _accessPage, Theme.GlyphLock);
        RegisterPage("Devices", "Devices", _devicesPage, Theme.GlyphDevices);

        // ServiceNow - prominent top section
        RegisterPage("ServiceNow", "ServiceNow", _serviceNowPage, Theme.GlyphDocument, "SERVICENOW");

        RegisterPage("Computer", "Computers", _computerPage, Theme.GlyphComputer, "DEVICE");
        RegisterPage("SoftwareInventory", "Installed software", _softwareInventoryPage, Theme.GlyphPackage);
        RegisterPage("ClientCenter", "Client Center", _clientCenterPage, Theme.GlyphDiagnostic);
        RegisterPage("Compare", "Compare accounts", _comparePage, Theme.GlyphCompare, "TOOLS");
        RegisterPage("PowerShellRunner", "PowerShell Runner", _powerShellRunnerPage, Theme.GlyphPowerShell, "TOOLS");
        RegisterPage("ReportGenerator", "Report Generator", _reportGeneratorPage, Theme.GlyphDocument, "TOOLS");
        RegisterPage("BulkActions", "Bulk actions", _bulkActionsPage, Theme.GlyphBulk, "TOOLS");
        // New service pages - CLIENT section
        RegisterPage("EventLog", "Event Logs", _eventLogPage, Theme.GlyphEventLog, "CLIENT");
        RegisterPage("ClientHealth", "Client health", _clientHealthPage, Theme.GlyphCheck, "CLIENT");
        RegisterPage("ClientAgent", "Client agent", _clientAgentPage, Theme.GlyphCog, "CLIENT");
        RegisterPage("Compliance", "Compliance", _compliancePage, Theme.GlyphCheck, "CLIENT");
        RegisterPage("StateMessages", "State messages", _stateMessagesPage, Theme.GlyphMessage, "CLIENT");
        RegisterPage("Defender", "Defender", _defenderPage, Theme.GlyphShield, "CLIENT");
        RegisterPage("Power", "Power management", _powerPage, Theme.GlyphPower, "CLIENT");
        RegisterPage("SoftwareDistribution", "Software distribution", _softwareDistributionPage, Theme.GlyphPackage, "CLIENT");
        RegisterPage("CaseFileBundle", "Case file bundle", _caseFileBundlePage, Theme.GlyphDiagnostic, "CLIENT");
        RegisterPage("WinRmReadiness", "WinRM readiness", _winRmReadinessPage, Theme.GlyphNetwork, "CLIENT");
        RegisterPage("PolicyBrowser", "Policy & collections", _policyBrowserPage, Theme.GlyphDocument, "CLIENT");
        RegisterPage("ClientLogs", "Logs", _clientLogsPage, Theme.GlyphDocument, "CLIENT");
        RegisterPage("LogBrief", "Log brief", _logBriefPage, Theme.GlyphChart, "CLIENT");
        RegisterPage("Registry", "Registry", _registryPage, Theme.GlyphCog, "CLIENT");
        RegisterPage("Services", "Services", _servicesPage, Theme.GlyphCog, "CLIENT");
        RegisterPage("WmiBrowser", "WMI Browser", _wmiBrowserPage, Theme.GlyphWMI, "CLIENT");
        RegisterPage("CcmCache", "CCM cache", _ccmCachePage, Theme.GlyphPackage, "CLIENT");
        RegisterPage("NetworkDiagnostics", "Network Diagnostics", _networkDiagnosticsPage, Theme.GlyphNetwork, "CLIENT");
        RegisterPage("FileBrowser", "File Browser", _fileBrowserPage, Theme.GlyphFolder, "CLIENT");
        RegisterPage("ScheduledTasks", "Scheduled Tasks", _scheduledTasksPage, Theme.GlyphTasks, "CLIENT");
        RegisterPage("ProcessManager", "Process Manager", _processManagerPage, Theme.GlyphProcess, "CLIENT");
        RegisterPage("Certificates", "Certificates", _certificatePage, Theme.GlyphCertificate, "CLIENT");
        RegisterPage("UpdateCompliance", "Update Compliance", _updateCompliancePage, Theme.GlyphUpdate, "CLIENT");
        RegisterPage("DriverInventory", "Driver Inventory", _driverInventoryPage, Theme.GlyphDriver, "CLIENT");
        RegisterPage("ContentDistribution", "Content Distribution", _contentDistributionPage, Theme.GlyphCloud, "CLIENT");
        ShowPage("Profile");

        ResumeLayout(true);
    }

    private Control BuildSidebar()
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Sidebar,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Sidebar,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));

        layout.Controls.Add(BuildSidebarBrand(), 0, 0);

        var navHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Sidebar,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        navHost.Controls.Add(_navigation);
        layout.Controls.Add(navHost, 0, 1);
        layout.Controls.Add(BuildSidebarFooter(), 0, 2);

        host.Controls.Add(layout);
        return host;
    }

    private Control BuildSidebarBrand()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Sidebar,
            Padding = new Padding(Theme.SpacingLg, Theme.SpacingLg, Theme.SpacingLg, Theme.SpacingSm),
            Margin = new Padding(0),
        };
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.SidebarLine);
            e.Graphics.DrawLine(pen, Theme.SpacingLg, panel.Height - 1, panel.Width - Theme.SpacingLg, panel.Height - 1);
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 4));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

        var accent = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.ScaniaRed,
            Margin = new Padding(0, 3, 12, 3),
        };

        _brandLogo.Size = new Size(32, 32);
        _brandLogo.Dock = DockStyle.Fill;
        _brandLogo.Margin = new Padding(0, 0, 10, 0);

        var title = new Label
        {
            Text = "CS Little Helper",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            ForeColor = Theme.SidebarTextActive,
            TextAlign = ContentAlignment.BottomLeft,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };

        var subtitle = new Label
        {
            Text = "IT SUPPORT CONSOLE",
            Dock = DockStyle.Fill,
            Font = Theme.CaptionStrong,
            ForeColor = Theme.SidebarMuted,
            TextAlign = ContentAlignment.TopLeft,
            Margin = new Padding(0),
        };

        layout.Controls.Add(accent, 0, 0);
        layout.SetRowSpan(accent, 2);
        layout.Controls.Add(_brandLogo, 1, 0);
        layout.SetRowSpan(_brandLogo, 2);
        layout.Controls.Add(title, 2, 0);
        layout.Controls.Add(subtitle, 2, 1);
        panel.Controls.Add(layout);
        return panel;
    }

    private Control BuildSidebarFooter()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Sidebar,
            Padding = new Padding(Theme.SpacingLg, 10, Theme.SpacingLg, 10),
            Margin = new Padding(0),
        };
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.SidebarLine);
            e.Graphics.DrawLine(pen, Theme.SpacingLg, 0, panel.Width - Theme.SpacingLg, 0);
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

        var initials = Environment.UserName.Length >= 2
            ? Environment.UserName[..2].ToUpperInvariant()
            : Environment.UserName.ToUpperInvariant();

        var avatar = new Panel
        {
            Size = new Size(32, 32),
            Margin = new Padding(0, 0, 8, 0),
            Anchor = AnchorStyles.Left,
            BackColor = Color.Transparent,
        };
        avatar.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var circle = new Rectangle(0, 0, 31, 31);
            using (var brush = new LinearGradientBrush(circle, Theme.Accent, Theme.NavyActive, 55f))
            {
                g.FillEllipse(brush, circle);
            }

            using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255)))
            {
                g.DrawEllipse(pen, circle);
            }

            TextRenderer.DrawText(g, initials, Theme.CaptionStrong, circle, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        };

        var details = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

        var user = new Label
        {
            Text = Environment.UserName,
            Dock = DockStyle.Fill,
            Font = Theme.BodyStrong,
            ForeColor = Theme.SidebarTextActive,
            TextAlign = ContentAlignment.BottomLeft,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };

        _userRole.Text = _clientCenterConnection.UsesExplicitCredentials ? "MUSA BUSHI · ADMIN" : "MUSA BUSHI";
        _userRole.Dock = DockStyle.Fill;
        _userRole.Font = Theme.Caption;
        _userRole.ForeColor = Theme.SidebarMuted;
        _userRole.TextAlign = ContentAlignment.TopLeft;
        _userRole.AutoEllipsis = true;
        _userRole.Margin = new Padding(0);

        details.Controls.Add(user, 0, 0);
        details.Controls.Add(_userRole, 0, 1);

        var link = new LinkLabel
        {
            Text = "Open project site  \u2197",
            Dock = DockStyle.Fill,
            Font = Theme.Caption,
            LinkColor = Theme.SidebarText,
            ActiveLinkColor = Color.White,
            VisitedLinkColor = Theme.SidebarText,
            LinkBehavior = LinkBehavior.HoverUnderline,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 2, 0, 0),
            Padding = new Padding(0),
        };
        link.LinkClicked += (_, _) =>
            Process.Start(new ProcessStartInfo("https://gitlab.scania.com/MBU4QP/CSlittlehelperV2") { UseShellExecute = true });

        _cardToolTip.SetToolTip(avatar, $"Signed in as {Environment.UserName}");
        _cardToolTip.SetToolTip(user, $"Signed in as {Environment.UserName}");

        _themeToggle.Click += (_, _) => ToggleTheme();
        UpdateThemeToggle();

        layout.Controls.Add(avatar, 0, 0);
        layout.Controls.Add(details, 1, 0);
        layout.Controls.Add(link, 0, 1);
        layout.SetColumnSpan(link, 2);
        layout.Controls.Add(_themeToggle, 0, 2);
        layout.SetColumnSpan(_themeToggle, 2);
        panel.Controls.Add(layout);
        return panel;
    }

    private void ToggleTheme()
    {
        var next = Theme.Mode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;
        Theme.SetMode(next);
        Theme.ApplyTo(this);

        // The search field uses a hand-tuned flat style rather than the stock
        // Krypton text box palette, so restore it after the generic pass.
        StyleSearchField();

        UpdateThemeToggle();
        Invalidate(true);

        var settings = AppSettings.Load();
        settings.Theme = Theme.Mode.ToString();
        settings.Save();

        _status.Text = Theme.Mode == ThemeMode.Dark
            ? "Dark theme enabled."
            : "Light theme enabled.";
    }

    private void UpdateThemeToggle()
    {
        var dark = Theme.Mode == ThemeMode.Dark;
        _themeToggle.Text = dark ? "Light theme" : "Dark theme";
        _themeToggle.Glyph = dark ? Theme.GlyphSun : Theme.GlyphMoon;
        _cardToolTip.SetToolTip(_themeToggle, dark ? "Switch to the light theme" : "Switch to the dark theme");
    }

    private Control BuildTopBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Divider);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(Theme.SpacingXl, 0, Theme.SpacingXl, 0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 520));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Directory selector
        var directory = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, Theme.SpacingLg, 0),
            Anchor = AnchorStyles.Left,
        };

        _directorySwitch.Height = 36;
        _directorySwitch.Width = 150;
        _directorySwitch.Margin = new Padding(0, 0, Theme.SpacingSm, 0);
        _xdsDc.Width = 210;
        _xdsDc.Margin = new Padding(0, 7, 0, 0);
        _xdsDc.Font = Theme.BodyMedium;
        _xdsDc.BackColor = Theme.SurfaceAlt;
        _xdsDc.ForeColor = Theme.Text;
        _xdsDc.FlatStyle = FlatStyle.Flat;
        _xdsDc.IntegralHeight = false;
        directory.Controls.AddRange([_directorySwitch, _xdsDc]);

        // Search
        var search = BuildSearchField();
        search.Dock = DockStyle.Fill;
        search.Margin = new Padding(0, 18, Theme.SpacingLg, 18);

        // Actions
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };

        // Added right to left: the primary search command sits at the far right.
        var actionButtons = new (ModernButton Button, int Width)[]
        {
            (_searchUser, 116),
            (_searchComputer, 158),
            (_searchGroup, 130),
            (_clear, 76),
            (_prevPageButton, 76),
            (_nextPageButton, 76),
        };

        foreach (var (button, width) in actionButtons)
        {
            button.AutoSizeToContent = false;
            button.Height = Theme.ButtonHeight;
            button.Width = width;
            button.Margin = new Padding(Theme.SpacingSm, 20, 0, 20);
            actions.Controls.Add(button);
        }

        // Page info label (shown between search and pagination buttons)
        _pageInfoLabel.Margin = new Padding(Theme.SpacingSm, 20, Theme.SpacingSm, 20);
        _pageInfoLabel.AutoSize = true;
        actions.Controls.Add(_pageInfoLabel);

        _clear.Text = "Clear";
        _cardToolTip.SetToolTip(_clear, "Clear the search and all loaded results");
        _cardToolTip.SetToolTip(_searchUser, "Search the directory for a user");
        _cardToolTip.SetToolTip(_searchComputer, "Search the directory for a computer");
        _cardToolTip.SetToolTip(_searchGroup, "Look up group membership");
        _cardToolTip.SetToolTip(_prevPageButton, "Show previous page of results");
        _cardToolTip.SetToolTip(_nextPageButton, "Show next page of results");

        layout.Controls.Add(directory, 0, 0);
        layout.Controls.Add(search, 1, 0);
        layout.Controls.Add(actions, 2, 0);
        bar.Controls.Add(layout);
        return bar;
    }

    private Control BuildSearchField()
    {
        var field = new CardPanel
        {
            Dock = DockStyle.Fill,
            FillColor = Theme.SurfaceAlt,
            BorderColor = Theme.Border,
            DrawBorder = true,
            Radius = Theme.RadiusMd,
            Elevation = 0,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var icon = new Label
        {
            Text = Theme.GlyphSearch,
            Font = Theme.IconMedium,
            ForeColor = Theme.TextMuted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent,
            AutoSize = false,
            Margin = new Padding(0),
        };

        _query.Dock = DockStyle.Fill;
        _query.Margin = new Padding(0);
        _query.StateCommon.Back.Color1 = Theme.SurfaceAlt;
        _query.StateCommon.Border.DrawBorders = PaletteDrawBorders.None;
        _query.StateActive.Border.DrawBorders = PaletteDrawBorders.None;
        _query.StateCommon.Content.Padding = new Padding(0, 4, 0, 4);
        _query.StateCommon.Content.Color1 = Theme.Text;
        _query.StateCommon.Content.Font = Theme.BodyMedium;

        _queryPlaceholder.Dock = DockStyle.Fill;
        _queryPlaceholder.Margin = new Padding(0);
        _queryPlaceholder.Click += (_, _) => _query.Focus();

        var inputHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.SurfaceAlt,
            Margin = new Padding(0, 6, 0, 6),
            Padding = new Padding(0),
        };
        inputHost.Controls.Add(_query);
        inputHost.Controls.Add(_queryPlaceholder);
        _queryPlaceholder.BringToFront();

        _queryClear.Dock = DockStyle.Fill;
        _queryClear.Margin = new Padding(4, 5, 6, 5);
        _queryClear.Text = string.Empty;

        layout.Controls.Add(icon, 0, 0);
        layout.Controls.Add(inputHost, 1, 0);
        layout.Controls.Add(_queryClear, 2, 0);
        field.Controls.Add(layout);

        _query.Enter += (_, _) => field.BorderColor = Theme.Accent;
        _query.Leave += (_, _) => field.BorderColor = Theme.Border;

        return field;
    }

    private Control BuildStatusBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Height = Theme.StatusBarHeight,
            Padding = new Padding(Theme.SpacingLg, 0, Theme.SpacingLg, 0),
        };
        
        // Top border
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Divider);
            e.Graphics.DrawLine(pen, 0, 0, bar.Width, 0);
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = Color.Transparent,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _status.AutoSize = false;
        _status.Dock = DockStyle.Fill;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.ForeColor = Theme.TextSecondary;
        _status.Font = Theme.Caption;
        _status.AutoEllipsis = true;
        _status.Margin = new Padding(0);
        layout.Controls.Add(_status, 0, 0);

        ConfigureStatusLabel(_statusDirectory, 78);
        ConfigureStatusLabel(_statusConnection, 300);
        ConfigureStatusLabel(_statusUpdated, 116);
        _spinner.Margin = new Padding(Theme.SpacingSm, 7, 0, 0);
        _spinner.Anchor = AnchorStyles.Top;

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
            Anchor = AnchorStyles.Right,
        };
        
        // Add status items with subtle separators
        right.Controls.Add(_statusDirectory);
        right.Controls.Add(CreateStatusSeparator());
        right.Controls.Add(_statusConnection);
        right.Controls.Add(CreateStatusSeparator());
        right.Controls.Add(_statusUpdated);
        right.Controls.Add(_spinner);
        
        layout.Controls.Add(right, 1, 0);
        bar.Controls.Add(layout);
        return bar;
    }

    private static Label CreateStatusSeparator() => new()
    {
        Text = "│",
        AutoSize = true,
        ForeColor = Theme.Divider,
        Font = Theme.Caption,
        Margin = new Padding(Theme.SpacingMd, 0, Theme.SpacingMd, 0),
    };

    private static void ConfigureStatusLabel(Label label, int width)
    {
        label.AutoSize = false;
        label.Width = width;
        label.Height = 20;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.ForeColor = Theme.TextMuted;
        label.Font = Theme.Caption;
        label.AutoEllipsis = true;
        label.Margin = new Padding(0);
    }

    private void UpdateStatusSegments()
    {
        _statusDirectory.Text = _xds.Checked ? "XDS" : "GLOBAL";
        _statusConnection.Text = _clientCenterConnection.Description;
        _userRole.Text = _clientCenterConnection.UsesExplicitCredentials ? "MUSA BUSHI · ADMIN" : "MUSA BUSHI";
        _statusUpdated.Text = _lastRefresh is { } stamp ? $"Updated {stamp:HH:mm}" : "Not updated";
    }

    private void MarkRefreshed()
    {
        _lastRefresh = DateTime.Now;
        UpdateStatusSegments();
    }

    private void Notify(string message, ToastKind kind = ToastKind.Success, string? detail = null) =>
        Toast.Show(this, message, kind, detail);

    private readonly KryptonPanel _heroPanel = new()
    {
        Dock = DockStyle.Fill,
        Margin = new Padding(0),
    };

    private static Panel CreateReportPage()
    {
        var page = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        page.Resize += (_, _) =>
        {
            if (page.Controls.OfType<TableLayoutPanel>().FirstOrDefault() is { } layout)
            {
                layout.Width = Math.Max(560, page.ClientSize.Width - 20);
            }
        };
        return page;
    }

    private void BuildNavigation()
    {
        _navigation.Controls.Clear();
        _navigation.BackColor = Theme.Sidebar;
        _navigation.Padding = new Padding(0, 6, 0, 10);
        _navigation.AutoScroll = true;
        // Only the vertical rail scrolls; a horizontal bar would eat the row.
        _navigation.HorizontalScroll.Enabled = false;
        _navigation.HorizontalScroll.Visible = false;
        _navigation.AutoScrollMinSize = new Size(0, 0);
        _navigation.SizeChanged += (_, _) => ResizeNavItems();
        _navSections.Clear();
    }

    [DllImport("user32.dll")]
    private static extern int ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);

    /// <summary>Shows the slim native vertical scrollbar on the light rail so it
    /// is obvious that more navigation items are available below the fold.</summary>
    private void ShowNavScrollBar()
    {
        if (_navigation.IsHandleCreated)
        {
            ShowScrollBar(_navigation.Handle, 1, true);
        }
    }

    private void AddNavSection(string title)
    {
        if (!_navSections.Add(title))
        {
            return;
        }

        // Use NavItem as section header
        var header = new NavItem(title, null);
        _navigation.Controls.Add(header);
        ResizeNavItems();
    }

    private void ResizeNavItems()
    {
        var width = Math.Max(160, _navigation.ClientSize.Width - 26);
        foreach (Control control in _navigation.Controls)
        {
            if (control is NavItem item)
            {
                item.Width = width;
                item.Margin = item.IsSectionHeader
                    ? new Padding(12, 10, 12, 2)
                    : new Padding(12, 2, 12, 2);
            }
        }

        if (!_hidingNavScrollBar)
        {
            _hidingNavScrollBar = true;
            try
            {
                ShowNavScrollBar();
            }
            finally
            {
                _hidingNavScrollBar = false;
            }
        }
    }

    private void RegisterPage(string key, string label, Control page, string glyph, string? section = null)
    {
        page.Dock = DockStyle.Fill;
        _pages[key] = page;
        if (section is not null)
        {
            AddNavSection(section);
        }

        var item = new NavItem(label, glyph) { Tag = key };
        item.Click += async (_, _) =>
        {
            if (key.Equals("ClientCenter", StringComparison.OrdinalIgnoreCase))
            {
                ShowPage(key);
                if (_currentComputerDnsName is null)
                {
                    _status.Text = "Search for a computer first to use Client Center.";
                    FocusSearch();
                }
                else
                {
                    _status.Text = $"Client Center is ready for {_currentComputerName} (read-only).";
                }

                return;
            }

            if (key.Equals("Computer", StringComparison.OrdinalIgnoreCase))
            {
                ShowPage("Computer");
                if (_query.Text.Trim().Length < 2)
                {
                    FocusSearch();
                    _status.Text = "Enter a computer name above, then select Computers again or press Search computers.";
                    return;
                }

                await RunSearchAsync(SearchKind.Computer);
                return;
            }

            if (key.Equals("SoftwareInventory", StringComparison.OrdinalIgnoreCase))
            {
                ShowPage(key);
                if (_softwareInventoryTarget is null)
                {
                    _status.Text = "Search for a computer first to view its installed software.";
                    FocusSearch();
                }
                else
                {
                    _status.Text = $"Installed software view is ready for {_currentComputerName}. Select Load installed software.";
                }

                return;
            }

            if (key.Equals("PowerShellRunner", StringComparison.OrdinalIgnoreCase))
            {
                ShowPage(key);
                if (_currentComputerDnsName is null)
                {
                    _status.Text = "Search for a computer first to run PowerShell scripts on it.";
                    FocusSearch();
                }
                else
                {
                    _status.Text = $"PowerShell Runner ready for {_currentComputerName}.";
                }

                return;
            }

            if (key.Equals("Compare", StringComparison.OrdinalIgnoreCase))
            {
                ShowPage(key);
                if (_currentUser is null)
                {
                    _status.Text = "Load a user first, then compare a second account side by side.";
                    FocusSearch();
                }
                else
                {
                    _status.Text = $"Ready to compare {_currentUserChoice?.Name ?? "the loaded account"} with another user.";
                }

                return;
            }

            if (section == "CLIENT")
            {
                ShowPage(key);
                if (_currentComputerDnsName is null)
                {
                    _status.Text = $"Search for a computer first to use {label}.";
                    FocusSearch();
                }
                else
                {
                    _status.Text = $"{label} ready for {_currentComputerName} (read-only).";
                }

                return;
            }

            ShowPage(key);
        };
        _navigationItems[key] = item;
        _navigation.Controls.Add(item);
        ResizeNavItems();
    }

    private void BuildComparePage()
    {
        _comparePage.Controls.Clear();
        _compareGrid.Columns.Clear();
        _compareGrid.Rows.Clear();

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Page,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(18, 12, 18, 10),
            Margin = new Padding(0, 0, 0, 10),
        };
        var headerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = new Label
        {
            Text = "Compare accounts",
            Dock = DockStyle.Fill,
            Font = Theme.BodyStrong,
            ForeColor = Theme.Text,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };
        var subtitle = new Label
        {
            Text = "Compare two user accounts side by side",
            Dock = DockStyle.Fill,
            Font = Theme.Caption,
            ForeColor = Theme.TextMuted,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };
        headerLayout.Controls.Add(title, 0, 0);
        headerLayout.Controls.Add(subtitle, 0, 1);
        header.Controls.Add(headerLayout);
        layout.Controls.Add(header, 0, 0);

        // Toolbar
        var toolbarCard = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(0, 2, 0, 8) };
        var refreshButton = new ModernButton { Text = "Compare another", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, AutoSizeToContent = false, Width = 130, Margin = new Padding(8, 0, 0, 0) };
        refreshButton.Click += async (_, _) => await CompareAsync();
        toolbarCard.Controls.Add(PageToolbar.Create("Compare accounts", refreshButton));
        layout.Controls.Add(toolbarCard, 0, 1);

        // Grid
        _compareGrid.Dock = DockStyle.Fill;
        _compareGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _compareGrid.Margin = new Padding(0);
        gridCard.Controls.Add(_compareGrid);
        var empty = EmptyState.Create(Theme.GlyphCompare, "No comparison loaded", "Search for a user, then click Compare accounts to compare two accounts.");
        gridCard.Controls.Add(empty);
        empty.BringToFront();
        _compareGrid.RowsAdded += (_, _) => empty.Visible = _compareGrid.Rows.Count == 0;
        _compareGrid.RowsRemoved += (_, _) => empty.Visible = _compareGrid.Rows.Count == 0;
        layout.Controls.Add(gridCard, 0, 2);

        _comparePage.Controls.Add(layout);
    }

    private void BuildSoftwareInventoryPage()
    {
        _softwareInventoryPage.Controls.Clear();
        _softwareInventoryGrid.Columns.Clear();
        _softwareInventoryGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name", HeaderText = "Program", FillWeight = 35, MinimumWidth = 250, SortMode = DataGridViewColumnSortMode.Automatic,
        });
        _softwareInventoryGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Version", HeaderText = "Version", FillWeight = 15, MinimumWidth = 120, SortMode = DataGridViewColumnSortMode.Automatic,
        });
        _softwareInventoryGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Publisher", HeaderText = "Publisher", FillWeight = 25, MinimumWidth = 180, SortMode = DataGridViewColumnSortMode.Automatic,
        });
        _softwareInventoryGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "InstallDate", HeaderText = "Install date", FillWeight = 15, MinimumWidth = 140, SortMode = DataGridViewColumnSortMode.Automatic,
        });
        _softwareInventoryGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Architecture", HeaderText = "Architecture", FillWeight = 10, MinimumWidth = 100, SortMode = DataGridViewColumnSortMode.Automatic,
        });
        _softwareInventoryGrid.Margin = new Padding(0);
        _softwareInventoryGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _softwareInventoryGrid.Dock = DockStyle.Fill;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Page,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(18, 12, 18, 10),
            Margin = new Padding(0, 0, 0, 10),
        };
        var headerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = new Label
        {
            Text = "Installed software",
            Dock = DockStyle.Fill,
            Font = Theme.Heading,
            ForeColor = Theme.Text,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
        };
        _softwareInventoryTargetLabel.Dock = DockStyle.Fill;
        _softwareInventoryTargetLabel.AutoSize = false;
        _softwareInventoryTargetLabel.AutoEllipsis = true;
        _softwareInventoryTargetLabel.ForeColor = Theme.Accent;
        _softwareInventoryTargetLabel.Font = Theme.BodyStrong;
        _softwareInventoryTargetLabel.TextAlign = ContentAlignment.MiddleLeft;
        var note = new Label
        {
            Text = "Read-only device-wide registry inventory. Per-user installs and portable apps may not appear.",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Caption,
        };
        headerLayout.Controls.Add(title, 0, 0);
        headerLayout.Controls.Add(_softwareInventoryTargetLabel, 0, 1);
        headerLayout.Controls.Add(note, 0, 2);
        header.Controls.Add(headerLayout);

        var toolbar = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0, 0, 0, 10),
        };
        var tools = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        _softwareInventoryFilter.AutoSize = false;
        _softwareInventoryFilter.Height = Theme.TextBoxHeight;
        _softwareInventoryFilter.Width = 330;
        _softwareInventoryFilter.Font = Theme.BodyMedium;
        _softwareInventoryFilter.Margin = new Padding(0, 2, 12, 0);
        _softwareInventorySummary.AutoSize = false;
        _softwareInventorySummary.Height = Theme.TextBoxHeight;
        _softwareInventorySummary.Width = 380;
        _softwareInventorySummary.TextAlign = ContentAlignment.MiddleLeft;
        _softwareInventorySummary.AutoEllipsis = true;
        _softwareInventorySummary.ForeColor = Theme.TextSecondary;
        _softwareInventorySummary.Font = Theme.Small;
        _softwareInventorySummary.Margin = new Padding(0);
        tools.Controls.AddRange([_loadSoftwareInventory, _softwareInventoryFilter, _softwareInventorySummary]);
        toolbar.Controls.Add(tools);

        var gridHost = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(2),
            Margin = new Padding(0),
        };
        gridHost.Controls.Add(_softwareInventoryGrid);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(toolbar, 0, 1);
        layout.Controls.Add(gridHost, 0, 2);
        _softwareInventoryPage.Controls.Add(layout);
    }

    private async Task LoadSoftwareInventoryAsync()
    {
        if (string.IsNullOrWhiteSpace(_softwareInventoryTarget))
        {
            _status.Text = "Search for a computer first to view its installed software.";
            return;
        }

        var target = _softwareInventoryTarget;
        await WithBusyAsync(
            async () =>
        {
            _softwareInventoryTargetLabel.Text = $"Reading {target} over {_clientCenterConnection.Description}…";
            try
            {
                var connection = _clientCenterConnection;
                var items = await Task.Run(() => new ConfigMgrClientService(connection).ReadInstalledSoftware(target));
                _softwareInventoryItems = items.ToList();
                DisplaySoftwareInventory();
                _status.Text = items.Count == 0
                    ? $"No machine-wide installed software entries were found on {target}."
                    : $"Loaded {items.Count} installed software entries from {target}.";
            }
            finally
            {
                _softwareInventoryTargetLabel.Text = $"Computer: {target}";
            }
        }, "Software inventory failed", "Could not read installed software. Check WinRM access and permissions.");
    }

    private void SetSoftwareInventoryTarget(string? target)
    {
        _softwareInventoryTarget = string.IsNullOrWhiteSpace(target) ? null : target;
        _softwareInventoryItems.Clear();
        _softwareInventoryFilter.Clear();
        _softwareInventoryTargetLabel.Text = _softwareInventoryTarget is null
            ? "Search for a computer first."
            : $"Computer: {_softwareInventoryTarget}";
        _softwareInventorySummary.Text = _softwareInventoryTarget is null
            ? "No software list loaded."
            : "Select Load installed software to retrieve the current list.";
        _loadSoftwareInventory.Enabled = _softwareInventoryTarget is not null;
        DisplaySoftwareInventory();
        if (_activePage == "SoftwareInventory")
        {
            ApplyPageHero("SoftwareInventory");
        }
    }

    private void DisplaySoftwareInventory()
    {
        if (_softwareInventoryGrid.Columns.Count == 0)
        {
            return;
        }

        var filter = _softwareInventoryFilter.Text.Trim();
        var visibleItems = _softwareInventoryItems.Where(item =>
            filter.Length == 0 ||
            item.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            item.Version.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            item.Publisher.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        _softwareInventoryGrid.SuspendLayout();
        _softwareInventoryGrid.Rows.Clear();
        foreach (var item in visibleItems)
        {
            _softwareInventoryGrid.Rows.Add(
                item.Name,
                string.IsNullOrWhiteSpace(item.Version) ? "—" : item.Version,
                string.IsNullOrWhiteSpace(item.Publisher) ? "—" : item.Publisher,
                string.IsNullOrWhiteSpace(item.InstallDate) ? "—" : item.InstallDate,
                item.Architecture);
        }

        _softwareInventoryGrid.ResumeLayout();
        _softwareInventorySummary.Text = _softwareInventoryItems.Count == 0
            ? (_softwareInventoryTarget is null ? "No software list loaded." : "No entries loaded yet.")
            : $"{visibleItems.Count} of {_softwareInventoryItems.Count} programs";
    }

    private void BuildClientCenterPage()
    {
        _clientCenterPage.Controls.Clear();
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Page,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(18, 12, 18, 10),
            Margin = new Padding(0, 0, 0, 10),
        };
        var headerContent = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        headerContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        headerContent.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 350));
        headerContent.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        headerContent.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = new Label
        {
            Text = "Configuration Manager client",
            Font = Theme.Heading,
            ForeColor = Theme.Text,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
        };
        _clientCenterHint.Dock = DockStyle.Fill;
        _clientCenterHint.AutoSize = false;
        _clientCenterHint.AutoEllipsis = true;
        _clientCenterHint.ForeColor = Theme.TextSecondary;
        _clientCenterHint.Font = Theme.Small;
        _clientCenterHint.Margin = new Padding(0);
        _clientCenterHint.TextAlign = ContentAlignment.TopLeft;

        var headerActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0, 20, 0, 0),
        };
        _configureClientCenterConnection.Margin = new Padding(0);
        _readClientStatus.Margin = new Padding(8, 0, 0, 0);
        headerActions.Controls.AddRange([_readClientStatus, _configureClientCenterConnection]);

        headerContent.Controls.Add(title, 0, 0);
        headerContent.Controls.Add(_clientCenterHint, 0, 1);
        headerContent.Controls.Add(headerActions, 1, 0);
        headerContent.SetRowSpan(headerActions, 2);
        header.Controls.Add(headerContent);

        var actionsCard = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(12, 6, 12, 6),
            Margin = new Padding(0, 0, 0, 10),
        };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoScroll = true,
            BackColor = Theme.Surface,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        actions.Controls.AddRange([_remoteAssistance, _remoteDesktop, _computerManagement, _systemInformation,
            _requestPolicy, _evaluatePolicy, _hardwareInventory, _gpUpdate,
            _discoveryRecord, _requestUserPolicy, _evaluateUserPolicy, _softwareUpdateScan,
            _softwareUpdateEvaluation, _applicationEvaluation, _clearCcmCache, _uninstallProgram, _installProgram]);
        foreach (Control action in actions.Controls)
        {
            action.Margin = new Padding(0, 2, 8, 2);
        }

        actionsCard.Controls.Add(actions);
        _clientCenterLayout = layout;
        _clientCenterActions = actions;
        _clientCenterPage.SizeChanged += (_, _) => FitClientCenterActions();

        _clientCenterGrid.Dock = DockStyle.Fill;
        _clientCenterGrid.Columns.Clear();
        _clientCenterGrid.Columns.Add("field", "Information");
        _clientCenterGrid.Columns.Add("value", "Value");
        _clientCenterGrid.Columns[0].FillWeight = 38;
        _clientCenterGrid.Columns[1].FillWeight = 62;
        _clientCenterGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _clientCenterGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;

        var gridHost = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(2),
            Margin = new Padding(0),
        };
        gridHost.Controls.Add(_clientCenterGrid);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            BackColor = Theme.Page,
            Margin = new Padding(0),
        };
        split.Panel1.Controls.Add(gridHost);
        split.Panel2.Controls.Add(BuildClientLogPanel());
        split.SizeChanged += (_, _) => FitClientCenterDetails(split);
        FitClientCenterDetails(split);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(actionsCard, 0, 1);
        layout.Controls.Add(split, 0, 2);
        _clientCenterPage.Controls.Add(layout);
        SetClientCenterPrompt("Search for a computer, then read its Configuration Manager client status.");
        UpdateClientLogControls();
    }

    private static void ReplacePageContent(Control host, Control page)
    {
        foreach (var child in host.Controls.Cast<Control>().ToArray())
        {
            child.Dispose();
        }

        host.Controls.Clear();
        host.Controls.Add(page);
    }

    private void BuildPowerShellRunnerPage()
    {
        var page = new PowerShellRunnerPage(
            () => _clientCenterConnection,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            RefreshCurrentViewAsync,
            _auditService);
        ReplacePageContent(_powerShellRunnerPage, page);
    }

    private void BuildEventLogPage()
    {
        var page = new EventLogPage(
            () => _eventLogService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded());
        ReplacePageContent(_eventLogPage, page);
    }

    private void BuildServicesPage()
    {
        var page = new ServicesManagementControl(
            () => _clientCenterConnection,
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        ReplacePageContent(_servicesPage, page);
    }

    private void BuildWmiBrowserPage()
    {
        var page = new WmiBrowserControl(
            () => _clientCenterConnection,
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        ReplacePageContent(_wmiBrowserPage, page);
    }

    private void BuildCcmCachePage()
    {
        var page = new CacheManagementControl(
            () => _clientCenterConnection,
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        ReplacePageContent(_ccmCachePage, page);
    }

    private void BuildClientHealthPage()
    {
        var page = new ClientHealthPage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            _auditService);
        _clientHealthView = page;
        ReplacePageContent(_clientHealthPage, page);
    }

    private void BuildClientAgentPage()
    {
        var page = new ClientAgentPage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            _auditService);
        _clientAgentView = page;
        ReplacePageContent(_clientAgentPage, page);
    }

    private void BuildCompliancePage()
    {
        var page = new CompliancePage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            _auditService);
        _complianceView = page;
        ReplacePageContent(_compliancePage, page);
    }

    private void BuildStateMessagesPage()
    {
        var page = new StateMessagesPage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        _stateMessagesView = page;
        ReplacePageContent(_stateMessagesPage, page);
    }

    private void BuildDefenderPage()
    {
        var page = new DefenderPage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        _defenderView = page;
        ReplacePageContent(_defenderPage, page);
    }

    private void BuildPowerPage()
    {
        var page = new PowerManagementPage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        _powerView = page;
        ReplacePageContent(_powerPage, page);
    }

    private void BuildSoftwareDistributionPage()
    {
        var page = new SoftwareDistributionPage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            _auditService);
        _softwareDistributionView = page;
        ReplacePageContent(_softwareDistributionPage, page);
    }

    private void BuildCaseFileBundlePage()
    {
        var page = new CaseFileBundlePage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        _caseFileBundleView = page;
        ReplacePageContent(_caseFileBundlePage, page);
    }

    private void BuildWinRmReadinessPage()
    {
        var page = new WinRmReadinessPage(
            () => _clientCenterConnection,
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        _winRmReadinessView = page;
        ReplacePageContent(_winRmReadinessPage, page);
    }

    private void BuildPolicyBrowserPage()
    {
        var page = new PolicyBrowserPage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        _policyBrowserView = page;
        ReplacePageContent(_policyBrowserPage, page);
    }

    private void BuildClientLogsPage()
    {
        var page = new ClientLogsPage(
            () => new ConfigMgrClientService(_clientCenterConnection),
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        _clientLogsView = page;
        ReplacePageContent(_clientLogsPage, page);
    }

    private void BuildLogBriefPage()
    {
        var page = new LogBriefPage(
            () => _clientCenterConnection,
            () => _currentComputerDnsName,
            msg => _status.Text = msg);
        _logBriefView = page;
        ReplacePageContent(_logBriefPage, page);
    }

    private void BuildRegistryPage()
    {
        var page = new RemoteRegistryPage(
            () => _remoteFileSystemService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded());
        _registryView = page;
        ReplacePageContent(_registryPage, page);
    }

    private void BuildNetworkDiagnosticsPage()
    {
        var page = new NetworkDiagnosticsPage(
            () => _networkDiagnosticsService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded());
        ReplacePageContent(_networkDiagnosticsPage, page);
    }

    private void BuildFileBrowserPage()
    {
        var page = new FileBrowserPage(
            () => _remoteFileSystemService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded());
        ReplacePageContent(_fileBrowserPage, page);
    }

    private void BuildScheduledTasksPage()
    {
        var page = new ScheduledTasksPage(
            () => _scheduledTasksService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded());
        ReplacePageContent(_scheduledTasksPage, page);
    }

    private void BuildProcessManagerPage()
    {
        var page = new ProcessManagerPage(
            () => _processManagerService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded(),
            _auditService);
        ReplacePageContent(_processManagerPage, page);
    }

    private void BuildCertificatePage()
    {
        var page = new CertificatePage(
            () => _certificateService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded());
        ReplacePageContent(_certificatePage, page);
    }

    private void BuildUpdateCompliancePage()
    {
        var page = new UpdateCompliancePage(
            () => _updateComplianceService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded());
        ReplacePageContent(_updateCompliancePage, page);
    }

    private void BuildDriverInventoryPage()
    {
        var page = new DriverInventoryPage(
            () => _driverInventoryService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded());
        ReplacePageContent(_driverInventoryPage, page);
    }

    private void BuildContentDistributionPage()
    {
        var page = new ContentDistributionPage(
            () => _contentDistributionService,
            () => _currentComputerDnsName,
            msg => _status.Text = msg,
            () => InitializeServicesIfNeeded());
        ReplacePageContent(_contentDistributionPage, page);
    }

    private void BuildReportGeneratorPage()
    {
        var page = new ReportGeneratorPage(
            () => _reportData,
            msg => _status.Text = msg);
        ReplacePageContent(_reportGeneratorPage, page);
    }

    /// <summary>
    /// Initialize all WinRM-based services for the current computer.
    /// </summary>
    private async Task InitializeServicesIfNeeded()
    {
        if (_currentComputerDnsName is null)
        {
            return;
        }

        _eventLogService ??= new EventLogService(_clientCenterConnection, _currentComputerDnsName);
        _networkDiagnosticsService ??= new NetworkDiagnosticsService(_clientCenterConnection, _currentComputerDnsName);
        _remoteFileSystemService ??= new RemoteFileSystemService(_clientCenterConnection, _currentComputerDnsName);
        _scheduledTasksService ??= new ScheduledTasksService(_clientCenterConnection, _currentComputerDnsName);
        _processManagerService ??= new ProcessManagerService(_clientCenterConnection, _currentComputerDnsName);
        _certificateService ??= new CertificateService(_clientCenterConnection, _currentComputerDnsName);
        _updateComplianceService ??= new UpdateComplianceService(_clientCenterConnection, _currentComputerDnsName);
        _driverInventoryService ??= new DriverInventoryService(_clientCenterConnection, _currentComputerDnsName);
        _contentDistributionService ??= new ContentDistributionService(_clientCenterConnection, _currentComputerDnsName);
        await Task.CompletedTask;
    }

    /// <summary>
    /// Drop cached WinRM services so they reconnect for the next computer or
    /// after the session connection settings change.
    /// </summary>
    private void ResetServices()
    {
        _eventLogService?.Dispose();
        _eventLogService = null;
        _networkDiagnosticsService?.Dispose();
        _networkDiagnosticsService = null;
        _remoteFileSystemService?.Dispose();
        _remoteFileSystemService = null;
        _scheduledTasksService?.Dispose();
        _scheduledTasksService = null;
        _processManagerService?.Dispose();
        _processManagerService = null;
        _certificateService?.Dispose();
        _certificateService = null;
        _updateComplianceService?.Dispose();
        _updateComplianceService = null;
        _driverInventoryService?.Dispose();
        _driverInventoryService = null;
        _contentDistributionService?.Dispose();
        _contentDistributionService = null;
        if (!IsDisposed && !_shuttingDown)
        {
            RebuildClientToolPages();
        }
    }

    /// <summary>
    /// Rebuild the client tool views so results from a previous computer are
    /// not left on screen after the selection or connection changes.
    /// </summary>
    private void RebuildClientToolPages()
    {
        BuildEventLogPage();
        BuildNetworkDiagnosticsPage();
        BuildFileBrowserPage();
        BuildScheduledTasksPage();
        BuildProcessManagerPage();
        BuildCertificatePage();
        BuildUpdateCompliancePage();
        BuildDriverInventoryPage();
        BuildContentDistributionPage();
        BuildReportGeneratorPage();
    }

    /// <summary>
    /// The client cycle buttons wrap, so the number of rows depends on the
    /// window width. Size the row from the flow panel's preferred height to
    /// keep the last row from being clipped at narrower widths.
    /// </summary>
    private void FitClientCenterActions()
    {
        if (_clientCenterLayout is null || _clientCenterActions is null)
        {
            return;
        }

        var width = _clientCenterActions.ClientSize.Width;
        if (width <= 0)
        {
            width = Math.Max(320, _clientCenterPage.ClientSize.Width - 48);
        }

        var needed = _clientCenterActions.GetPreferredSize(new Size(width, 0)).Height;
        var cardMargin = _clientCenterActions.Parent?.Margin.Vertical ?? 0;
        var height = Math.Max(46, needed + 12 + cardMargin);
        var row = _clientCenterLayout.RowStyles[1];
        if (Math.Abs(row.Height - height) < 0.5F)
        {
            return;
        }

        row.Height = height;
        _clientCenterLayout.PerformLayout();
    }

    private static void FitClientCenterDetails(SplitContainer split)
    {
        var compact = split.ClientSize.Width < 1050;
        split.Panel1MinSize = 0;
        split.Panel2MinSize = 0;
        split.Orientation = compact ? Orientation.Horizontal : Orientation.Vertical;

        var available = (compact ? split.ClientSize.Height : split.ClientSize.Width) - split.SplitterWidth;
        if (available < 100)
        {
            return;
        }

        var minPanel = Math.Min(compact ? 120 : 240, available / 2);
        split.Panel1MinSize = minPanel;
        split.Panel2MinSize = minPanel;
        var preferred = (int)(available * (compact ? 0.58 : 0.66));
        split.SplitterDistance = Math.Clamp(preferred, minPanel, available - minPanel);
    }

    private Control BuildClientLogPanel()
    {
        var panel = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(0),
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

        var heading = new Label
        {
            Text = "Client logs",
            Font = Theme.BodyStrong,
            ForeColor = Theme.Text,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2),
        };

        var chooser = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            BackColor = Theme.Surface,
        };
        chooser.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        chooser.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        chooser.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _clientLogs.Margin = new Padding(0, 3, 8, 3);
        _clientLogs.Font = Theme.Body;
        _clientLogRefresh.AutoSize = false;
        _clientLogRefresh.Width = 100;
        _clientLogRefresh.Height = 30;
        _clientLogRefresh.Margin = new Padding(0, 3, 0, 3);
        chooser.Controls.Add(_clientLogs, 0, 0);
        chooser.Controls.Add(_clientLogRefresh, 1, 0);

        var options = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Theme.Surface,
        };
        var linesLabel = new Label
        {
            Text = "Lines",
            AutoSize = true,
            Margin = new Padding(0, 7, 6, 0),
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
        };
        _clientLogLines.Margin = new Padding(0, 4, 16, 0);
        _clientLogProblemsOnly.Margin = new Padding(0, 5, 0, 0);
        _clientLogProblemsOnly.ForeColor = Theme.TextSecondary;
        _clientLogProblemsOnly.Font = Theme.Small;
        options.Controls.AddRange([linesLabel, _clientLogLines, _clientLogProblemsOnly]);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            BackColor = Theme.Surface,
        };
        _clientLogRead.Margin = new Padding(0, 2, 8, 0);
        _clientLogCopy.Margin = new Padding(0, 2, 8, 0);
        _clientLogSave.Margin = new Padding(0, 2, 0, 0);
        buttons.Controls.AddRange([_clientLogRead, _clientLogCopy, _clientLogSave]);

        var logFrame = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.ControlRadius,
            FillColor = Theme.LogBack,
            BorderColor = Theme.LogBorder,
            DrawBorder = true,
            Padding = new Padding(10, 8, 6, 8),
            Margin = new Padding(0),
        };
        logFrame.Controls.Add(_clientLogContents);

        _clientLogSummary.Dock = DockStyle.Fill;
        _clientLogSummary.AutoSize = false;
        _clientLogSummary.AutoEllipsis = true;
        _clientLogSummary.TextAlign = ContentAlignment.MiddleLeft;
        _clientLogSummary.ForeColor = Theme.TextSecondary;
        _clientLogSummary.Font = Theme.Caption;
        _clientLogSummary.Margin = new Padding(0, 4, 0, 0);

        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(chooser, 0, 1);
        layout.Controls.Add(options, 0, 2);
        layout.Controls.Add(buttons, 0, 3);
        layout.Controls.Add(logFrame, 0, 4);
        layout.Controls.Add(_clientLogSummary, 0, 5);
        panel.Controls.Add(layout);
        return panel;
    }

    private void SetClientCenterPrompt(string message)
    {
        _clientCenterGrid.Rows.Clear();
        _clientCenterGrid.Rows.Add("Status", message);
        _readClientStatus.Enabled = _currentComputerDnsName is not null;
        SetClientCenterActionsEnabled(_currentComputerDnsName is not null);
        _clientLogItems.Clear();
        _clientLogs.Items.Clear();
        _clientLogContents.Clear();
        _clientLogSummary.Text = _currentComputerDnsName is null
            ? "Search for a computer to read its Configuration Manager logs."
            : "Read client status to load the log list.";
        UpdateClientLogControls();
        if (_activePage == "ClientCenter")
        {
            ApplyPageHero("ClientCenter");
        }
    }

    private void AddClientCenterSection(string title)
    {
        var index = _clientCenterGrid.Rows.Add(title.ToUpperInvariant(), string.Empty);
        var style = _clientCenterGrid.Rows[index].DefaultCellStyle;
        style.BackColor = Theme.SurfaceSunken;
        style.ForeColor = Theme.TextSecondary;
        style.Font = Theme.CaptionStrong;
        style.SelectionBackColor = Theme.SurfaceSunken;
        style.SelectionForeColor = Theme.TextSecondary;
    }

    private void AddClientCenterRow(string field, string value, bool flag = false)
    {
        var index = _clientCenterGrid.Rows.Add(field, value);
        if (!flag)
        {
            return;
        }

        var style = _clientCenterGrid.Rows[index].DefaultCellStyle;
        style.ForeColor = Theme.Danger;
        style.Font = Theme.BodyStrong;
    }

    private static bool IsHealthFlag(string field, string value) =>
        value.StartsWith("Unavailable", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("error", StringComparison.OrdinalIgnoreCase) ||
        (field.Equals("Pending reboot", StringComparison.OrdinalIgnoreCase) &&
         value.StartsWith("Yes", StringComparison.OrdinalIgnoreCase));

    private async Task ReadConfigMgrClientAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            _status.Text = "Search for a computer first to use Client Center.";
            return;
        }

        var target = _currentComputerDnsName;
        await WithBusyAsync(async () =>
        {
            _clientCenterHint.Text = $"Reading client information from {_currentComputerName} over {_clientCenterConnection.Description}…";
            var connection = _clientCenterConnection;
            var (info, health) = await Task.Run(() =>
            {
                var service = new ConfigMgrClientService(connection);
                return (Client: service.ReadClient(target), Health: service.ReadClientHealth(target));
            });

            _clientCenterGrid.Rows.Clear();
            AddClientCenterRow("Computer", info.ComputerName);
            AddClientCenterRow("Configuration Manager client service", info.ServiceState);
            AddClientCenterRow("Service start mode", info.ServiceStartMode);
            AddClientCenterRow("Client version", info.ClientVersion);
            AddClientCenterRow("Assigned site", info.AssignedSite);
            AddClientCenterRow("Automatic site assignment", info.AutomaticSiteAssignment);
            AddClientCenterRow("Query result", info.StatusDetails);
            AddClientCenterSection("Client health (read-only)");
            foreach (var entry in health)
            {
                AddClientCenterRow(entry.Field, entry.Value, IsHealthFlag(entry.Field, entry.Value));
            }

            try
            {
                await RefreshClientLogsAsync(target, readFirst: true);
            }
            catch (Exception ex)
            {
                _clientLogSummary.Text = $"Log list unavailable: {ex.Message}";
            }

            _clientCenterHint.Text = $"Status read for {_currentComputerName} over {_clientCenterConnection.Description}. Client actions require confirmation.";
            _status.Text = info.StatusDetails == "Read-only client details retrieved."
                ? $"Read-only Configuration Manager check completed for {info.ComputerName}."
                : $"Client status read with issues: {info.StatusDetails.Replace(Environment.NewLine, " | ")}";
        });
    }

    private async Task RefreshClientLogsAsync(string target, bool readFirst)
    {
        var connection = _clientCenterConnection;
        var logs = await Task.Run(() => new ConfigMgrClientService(connection).ListClientLogs(target));
        _clientLogItems = logs.ToList();
        _clientLogs.Items.Clear();
        _clientLogContents.Clear();

        if (_clientLogItems.Count == 0)
        {
            _clientLogSummary.Text = "No .log files were found in CCM\\Logs on the target.";
            UpdateClientLogControls();
            return;
        }

        foreach (var log in _clientLogItems)
        {
            _clientLogs.Items.Add(log);
        }

        var preferred = _clientLogItems.FirstOrDefault(log => log.Name.Equals("CcmExec.log", StringComparison.OrdinalIgnoreCase))
            ?? _clientLogItems[0];
        _clientLogs.SelectedItem = preferred;
        _clientLogSummary.Text = $"{_clientLogItems.Count} log files available on {_currentComputerName} (times are client local).";
        UpdateClientLogControls();

        if (!readFirst)
        {
            return;
        }

        try
        {
            await ReadClientLogCoreAsync(target, preferred);
        }
        catch (Exception ex)
        {
            _clientLogSummary.Text = $"{_clientLogItems.Count} log files listed, but {preferred.Name} could not be read: {ex.Message}";
        }
    }

    private async Task LoadClientLogsAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            _status.Text = "Search for a computer first to read its Configuration Manager logs.";
            return;
        }

        var target = _currentComputerDnsName;
        await WithBusyAsync(
            async () =>
        {
            await RefreshClientLogsAsync(target, readFirst: true);
            _status.Text = _clientLogItems.Count == 0
                ? $"No Configuration Manager logs were found on {_currentComputerName}."
                : $"Loaded {_clientLogItems.Count} client log file(s) from {_currentComputerName}.";
        }, "Client logs unavailable", "The Configuration Manager log folder could not be read. Check WinRM access and permissions.");
    }

    private async Task ReadSelectedClientLogAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            return;
        }

        if (_clientLogs.SelectedItem is not ConfigMgrClientLog log)
        {
            return;
        }

        var target = _currentComputerDnsName;
        await WithBusyAsync(
            async () =>
        {
            await ReadClientLogCoreAsync(target, log);
            _status.Text = $"Retrieved {log.Name} from {_currentComputerName}.";
        }, "Log read failed", "The selected log could not be read over WinRM. Check access and permissions.");
    }

    private async Task ReadClientLogCoreAsync(string target, ConfigMgrClientLog log)
    {
        var connection = _clientCenterConnection;
        var lines = (int)_clientLogLines.Value;
        var problemsOnly = _clientLogProblemsOnly.Checked;
        var content = await Task.Run(() => new ConfigMgrClientService(connection)
            .ReadClientLogTail(target, log.Name, lines, problemsOnly));

        _clientLogContents.SuspendLayout();
        _clientLogContents.Clear();
        for (var index = 0; index < content.Count; index++)
        {
            AppendClientLogLine(index + 1, content[index]);
        }

        _clientLogContents.SelectionStart = _clientLogContents.TextLength;
        _clientLogContents.SelectionLength = 0;
        _clientLogContents.ScrollToCaret();
        _clientLogContents.ResumeLayout();

        _clientLogSummary.Text = content.Count == 0
            ? problemsOnly
                ? $"No error or warning lines in the last {lines} lines of {log.Name}."
                : $"{log.Name} has no readable content."
            : $"{content.Count} line(s) | {log.Name} | last {lines} read | file changed {log.ModifiedText} (client local)";
        UpdateClientLogControls();
    }

    private void AppendClientLogLine(int number, string line)
    {
        _clientLogContents.SelectionStart = _clientLogContents.TextLength;
        _clientLogContents.SelectionLength = 0;
        _clientLogContents.SelectionColor = Theme.LogMuted;
        _clientLogContents.AppendText($"{number,4}  ");
        _clientLogContents.SelectionColor = ClientLogLineColor(line);
        _clientLogContents.AppendText(line);
        _clientLogContents.AppendText(Environment.NewLine);
    }

    private static Color ClientLogLineColor(string line) =>
        Regex.IsMatch(line, "(?i)\\b(fatal|critical|exception)\\b") ? Theme.LogCritical :
        Regex.IsMatch(line, "(?i)\\b(error|failed|failure)\\b") ? Theme.LogError :
        Regex.IsMatch(line, "(?i)\\bwarning\\b") ? Theme.LogWarning :
        Theme.LogText;

    private void CopyClientLog()
    {
        if (_clientLogContents.TextLength == 0)
        {
            return;
        }

        if (TryCopyToClipboard(_clientLogContents.Text))
        {
            _status.Text = "Visible log lines copied to clipboard.";
            return;
        }

        _status.Text = "The clipboard is busy. Wait a moment and copy again.";
    }

    private void SaveClientLog()
    {
        if (_clientLogContents.TextLength == 0)
        {
            return;
        }

        var logName = _clientLogs.SelectedItem is ConfigMgrClientLog log
            ? Path.GetFileNameWithoutExtension(log.Name)
            : "client-log";
        using var dialog = new SaveFileDialog
        {
            Title = "Save client log",
            Filter = "Text file (*.txt)|*.txt|Log file (*.log)|*.log|All files (*.*)|*.*",
            FileName = $"{_currentComputerName ?? "client"}-{logName}-{DateTime.Now:yyyyMMdd-HHmm}.txt",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, _clientLogContents.Text);
            _status.Text = $"Log saved to {dialog.FileName}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not save the log", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static bool TryCopyToClipboard(string text) => ClipboardHelper.TryCopy(text);

    private void UpdateClientLogControls()
    {
        var ready = !_busy && _currentComputerDnsName is not null;
        _clientLogRefresh.Enabled = ready;
        _clientLogLines.Enabled = ready;
        _clientLogProblemsOnly.Enabled = ready;
        _clientLogs.Enabled = ready && _clientLogItems.Count > 0;
        _clientLogRead.Enabled = ready && _clientLogs.SelectedItem is not null;
        _clientLogCopy.Enabled = !_busy && _clientLogContents.TextLength > 0;
        _clientLogSave.Enabled = !_busy && _clientLogContents.TextLength > 0;
    }

    private async Task RunConfigMgrActionAsync(string actionName, string explanation, Func<ConfigMgrClientService, uint?> action)
    {
        if (string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            _status.Text = "Search for a computer first to use Client Center.";
            return;
        }

        var target = _currentComputerDnsName;
        var answer = MessageBox.Show(
            this,
            $"{explanation}{Environment.NewLine}{Environment.NewLine}Computer: {target}{Environment.NewLine}{Environment.NewLine}Run this Configuration Manager action now?",
            $"Confirm {actionName}", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        await WithBusyAsync(
            async () =>
        {
            var connection = _clientCenterConnection;
            try
            {
                var returnCode = await Task.Run(() => action(new ConfigMgrClientService(connection)));
                var result = returnCode is null
                    ? "WMI returned no status code. The action status is unknown; check the client's Configuration Manager logs to confirm whether it started."
                    : returnCode.Value == 0
                        ? "Accepted by the Configuration Manager client (return code 0). The action may continue in the background."
                        : $"The Configuration Manager client returned code {returnCode.Value}.";
                var outcome = returnCode switch { null => "unknown", 0 => "success", _ => "failed" };
                RecordSupportAction(actionName, target, outcome, result);
                _clientCenterGrid.Rows.Add("Last action", actionName);
                _clientCenterGrid.Rows.Add("Action result", result);
                _status.Text = $"{actionName} on {target}: {result}";
            }
            catch (Exception ex)
            {
                RecordSupportAction(actionName, target, $"failed ({ex.GetType().Name})", "The action could not be started.");
                _clientCenterGrid.Rows.Add("Last action", actionName);
                _clientCenterGrid.Rows.Add("Action result", $"Failed: {ex.Message}");
                throw;
            }
        }, "Client Center action failed", "The client action could not be started. Check remote WMI access and permissions.");
    }

    private async Task RunGpUpdateAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            _status.Text = "Search for a computer first to use GPUpdate.";
            return;
        }

        var target = _currentComputerDnsName;
        var answer = MessageBox.Show(
            this,
            $"This runs gpupdate /force for computer policy on the selected computer. It does not start a restart automatically; some policy changes may still require a later restart.{Environment.NewLine}{Environment.NewLine}Computer: {target}{Environment.NewLine}{Environment.NewLine}Run GPUpdate now?",
            "Confirm GPUpdate", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        await WithBusyAsync(
            async () =>
        {
            var connection = _clientCenterConnection;
            try
            {
                var result = await Task.Run(() => new ConfigMgrClientService(connection).RunGpUpdateComputer(target));
                RecordSupportAction("GPUpdate (computer policy)", target, "success", result);
                _clientCenterGrid.Rows.Add("Last action", "GPUpdate (computer policy)");
                _clientCenterGrid.Rows.Add("Action result", result);
                _status.Text = $"GPUpdate (computer policy) on {target}: {result.Replace(Environment.NewLine, " | ")}";
            }
            catch (Exception ex)
            {
                RecordSupportAction("GPUpdate (computer policy)", target, $"failed ({ex.GetType().Name})", "The action could not be started.");
                throw;
            }
        }, "GPUpdate failed", "GPUpdate could not be started. Check WinRM access and permissions.");
    }

    private async Task ClearCcmCacheAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            _status.Text = "Search for a computer first to clear the CCM cache.";
            return;
        }

        var target = _currentComputerDnsName;
        var answer = MessageBox.Show(
            this,
            $"This clears the entire ConfigMgr client cache (CCMCache folder) on the selected computer. Cached content will be re-downloaded as needed.{Environment.NewLine}{Environment.NewLine}Computer: {target}{Environment.NewLine}{Environment.NewLine}Clear CCM cache now?",
            "Confirm clear CCM cache", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        await WithBusyAsync(
            async () =>
        {
            var connection = _clientCenterConnection;
            try
            {
                var result = await Task.Run(() => new ConfigMgrClientService(connection).ClearClientCache(target));
                RecordSupportAction("Clear CCM cache", target, GetSupportResultOutcome(result), "CCM cache operation completed.");
                _clientCenterGrid.Rows.Add("Last action", "Clear CCM cache");
                _clientCenterGrid.Rows.Add("Action result", result);
                _status.Text = $"Clear CCM cache on {target}: {result.Replace(Environment.NewLine, " | ")}";
            }
            catch (Exception ex)
            {
                RecordSupportAction("Clear CCM cache", target, $"failed ({ex.GetType().Name})", "The action could not be completed.");
                throw;
            }
        }, "Clear CCM cache failed", "Could not clear the CCM cache. Check WinRM access and local administrator permissions.");
    }

    private async Task UninstallProgramAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            _status.Text = "Search for a computer first to uninstall a program.";
            return;
        }

        var programName = PromptDialog.Show(this, "Uninstall program",
            "Enter the exact program name (as shown in Installed software) to uninstall:");
        if (string.IsNullOrWhiteSpace(programName))
        {
            return;
        }

        var target = _currentComputerDnsName;
        var answer = MessageBox.Show(
            this,
            $"This uninstalls '{programName}' from the selected computer using Win32_Product. This may trigger a Windows Installer consistency check.{Environment.NewLine}{Environment.NewLine}Computer: {target}{Environment.NewLine}Program: {programName}{Environment.NewLine}{Environment.NewLine}Uninstall now?",
            "Confirm uninstall program", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        await WithBusyAsync(
            async () =>
        {
            var connection = _clientCenterConnection;
            try
            {
                var result = await Task.Run(() => new ConfigMgrClientService(connection).UninstallProgram(target, programName.Trim()));
                RecordSupportAction("Uninstall program", target, GetSupportResultOutcome(result), programName.Trim());
                _clientCenterGrid.Rows.Add("Last action", $"Uninstall program: {programName}");
                _clientCenterGrid.Rows.Add("Action result", result);
                _status.Text = $"Uninstall '{programName}' on {target}: {result.Replace(Environment.NewLine, " | ")}";
            }
            catch (Exception ex)
            {
                RecordSupportAction("Uninstall program", target, $"failed ({ex.GetType().Name})", programName.Trim());
                throw;
            }
        }, "Uninstall program failed", "Could not uninstall the program. Check WinRM access and permissions.");
    }

    private async Task InstallProgramAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            _status.Text = "Search for a computer first to install a program.";
            return;
        }

        var installerPath = PromptDialog.Show(this, "Install program",
            "Enter the full path to the installer (must be accessible from the target computer):");
        if (string.IsNullOrWhiteSpace(installerPath))
        {
            return;
        }

        var arguments = PromptDialog.Show(this, "Install program",
            "Enter installer command-line arguments (optional):") ?? string.Empty;

        var target = _currentComputerDnsName;
        var answer = MessageBox.Show(
            this,
            $"This runs the installer on the selected computer.{Environment.NewLine}{Environment.NewLine}Computer: {target}{Environment.NewLine}Installer: {installerPath}{Environment.NewLine}Arguments: {arguments}{Environment.NewLine}{Environment.NewLine}Install now?",
            "Confirm install program", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        await WithBusyAsync(
            async () =>
        {
            var connection = _clientCenterConnection;
            try
            {
                var result = await Task.Run(() => new ConfigMgrClientService(connection).InstallProgram(target, installerPath.Trim(), arguments.Trim()));
                RecordSupportAction("Install program", target, GetSupportResultOutcome(result), Path.GetFileName(installerPath.Trim()));
                _clientCenterGrid.Rows.Add("Last action", $"Install program: {installerPath}");
                _clientCenterGrid.Rows.Add("Action result", result);
                _status.Text = $"Install program on {target}: {result.Replace(Environment.NewLine, " | ")}";
            }
            catch (Exception ex)
            {
                RecordSupportAction("Install program", target, $"failed ({ex.GetType().Name})", installerPath.Trim());
                throw;
            }
        }, "Install program failed", "Could not install the program. Check WinRM access and permissions.");
    }

    private async Task OfferRemoteAssistanceAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            _status.Text = "Search for a computer first to offer Remote Assistance.";
            return;
        }

        var target = _currentComputerDnsName;
        var answer = MessageBox.Show(
            this,
            $"This launches Windows Remote Assistance (msra.exe) to offer remote assistance to the selected computer.{Environment.NewLine}{Environment.NewLine}Computer: {target}{Environment.NewLine}{Environment.NewLine}Offer Remote Assistance now?",
            "Confirm Remote Assistance", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        await WithBusyAsync(
            async () =>
        {
            var connection = _clientCenterConnection;
            try
            {
                var result = await Task.Run(() => new ConfigMgrClientService(connection).OfferRemoteAssistance(target));
                RecordSupportAction("Remote assistance", target, GetSupportResultOutcome(result), "Remote assistance request processed.");
                _clientCenterGrid.Rows.Add("Last action", $"Remote Assistance: {target}");
                _clientCenterGrid.Rows.Add("Action result", result);
                _status.Text = $"Remote Assistance on {target}: {result.Replace(Environment.NewLine, " | ")}";
            }
            catch (Exception ex)
            {
                RecordSupportAction("Remote assistance", target, $"failed ({ex.GetType().Name})", "The action could not be started.");
                throw;
            }
        }, "Remote Assistance failed", "Could not launch Remote Assistance. Check that Remote Assistance is enabled on the target.");
    }

    private void RecordSupportAction(string action, string target, string outcome, string details)
    {
        _auditService.Record(
            action: action,
            targetAccount: target,
            targetDn: target,
            performedBy: Environment.UserName,
            fromMachine: Environment.MachineName,
            details: $"{outcome}: {details}");
    }

    private static string GetSupportResultOutcome(string result) =>
        result.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
        result.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
        result.Contains("error", StringComparison.OrdinalIgnoreCase)
            ? "failed"
            : "success";

    private void OpenRemoteDesktop()
    {
        var target = _currentComputerDnsName;
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        StartLocalTool("mstsc.exe", $"/v:{target}");
    }

    private void OpenComputerManagement()
    {
        var target = _currentComputerDnsName;
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        StartLocalTool("mmc.exe", $"compmgmt.msc /computer={target}");
    }

    private void OpenSystemInformation()
    {
        var target = _currentComputerDnsName;
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        StartLocalTool("msinfo32.exe", $"/computer {target}");
    }

    private void StartLocalTool(string fileName, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo(fileName, arguments) { UseShellExecute = true });
            _status.Text = $"Opened {fileName} for {_currentComputerDnsName}.";
        }
        catch (Exception ex)
        {
            _status.Text = $"Could not start {fileName}: {ex.Message}";
            Notify("Could not open tool", ToastKind.Error, ex.Message);
        }
    }

    private void SetClientCenterActionsEnabled(bool enabled)
    {
        _requestPolicy.Enabled = enabled;
        _evaluatePolicy.Enabled = enabled;
        _hardwareInventory.Enabled = enabled;
        _discoveryRecord.Enabled = enabled;
        _requestUserPolicy.Enabled = enabled;
        _evaluateUserPolicy.Enabled = enabled;
        _softwareUpdateScan.Enabled = enabled;
        _softwareUpdateEvaluation.Enabled = enabled;
        _applicationEvaluation.Enabled = enabled;
        _gpUpdate.Enabled = enabled;
        _clearCcmCache.Enabled = enabled;
        _uninstallProgram.Enabled = enabled;
        _installProgram.Enabled = enabled;
        _remoteAssistance.Enabled = enabled;
        _remoteDesktop.Enabled = enabled;
        _computerManagement.Enabled = enabled;
        _systemInformation.Enabled = enabled;
    }

    private void ConfigureClientCenterConnection()
    {
        using var dialog = new ClientCenterConnectionDialog(_clientCenterConnection);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is null)
        {
            return;
        }

        ApplyConnection(dialog.Result);
    }

    /// <summary>
    /// Startup sign-in, mirroring the Configuration Manager console's
    /// "Connection Options": IT support signs in with the Scania admin account
    /// used for AD, ConfigMgr and remote computer access for this session.
    /// Cancelling keeps the current Windows account.
    /// </summary>
    private void PromptForAdminSignIn()
    {
        if (_signInPromptShown)
        {
            return;
        }

        _signInPromptShown = true;

        const string intro =
            "Sign in with your Scania admin account (for example GLOBAL\\mbukn4) that has " +
            "CDA_GlobalClients_Admin access. The account is used for Active Directory, ConfigMgr " +
            "and remote computer actions for this session. The password stays in memory only.";

        using var dialog = new ClientCenterConnectionDialog(
            _clientCenterConnection, "Admin sign-in", intro, "Sign in", "Use current account");
        dialog.UseCurrentAccount = false;
        var choice = dialog.ShowDialog(this);
        if (choice == DialogResult.OK && dialog.Result is not null)
        {
            ApplyConnection(dialog.Result);
            Log.Information("Admin sign-in applied: {Description}", _clientCenterConnection.Description);
            return;
        }

        Log.Information("Admin sign-in skipped; continuing with the Windows account");
    }

    private void ApplyConnection(ClientCenterConnectionSettings connection)
    {
        _credentialStore.Replace(connection);
        _clientCenterConnection = _credentialStore.Current;
        ResetServices();
        UpdateStatusSegments();
        _clientCenterHint.Text = $"Connection set to {_clientCenterConnection.Description}. Read status to check access.";
        _status.Text = "Signed in. The admin account is now used for this session.";
        Log.Information(
            "Connection set to {Description} (admin account: {Admin})",
            _clientCenterConnection.Description,
            _clientCenterConnection.UsesExplicitCredentials ? "yes" : "no");
    }

    private void ShowPage(string key)
    {
        if (!_pages.TryGetValue(key, out var page))
        {
            return;
        }

        _activePage = key;
        _contentHost.SuspendLayout();
        _contentHost.Controls.Clear();
        _contentHost.Controls.Add(page);
        page.BringToFront();
        _contentHost.ResumeLayout(true);
        foreach (var (name, item) in _navigationItems)
            item.Active = name.Equals(key, StringComparison.OrdinalIgnoreCase);
        _heroEyebrow.Text = PageEyebrow(key);
        ApplyPageHero(key);
        if (key == "ClientCenter")
        {
            FitClientCenterActions();
        }

        UpdateStatusSegments();
    }

    private static string PageEyebrow(string key) => key switch
    {
        "Profile" or "Account" or "Messaging" or "Access" or "Devices" => "DIRECTORY LOOKUP",
        "Computer" => "DEVICE LOOKUP",
        "SoftwareInventory" => "DEVICE · INSTALLED SOFTWARE",
        "ClientCenter" => "DEVICE · CONFIGURATION MANAGER",
        "Compare" => "DIRECTORY · COMPARISON",
        "EventLog" => "DEVICE · EVENT LOGS",
        "NetworkDiagnostics" => "DEVICE · NETWORK",
        "FileBrowser" => "DEVICE · FILE SYSTEM",
        "ScheduledTasks" => "DEVICE · SCHEDULED TASKS",
        "ProcessManager" => "DEVICE · PROCESSES",
        "Certificates" => "DEVICE · CERTIFICATES",
        "UpdateCompliance" => "DEVICE · UPDATES",
        "DriverInventory" => "DEVICE · DRIVERS",
        "ContentDistribution" => "DEVICE · CONTENT",
        "ClientHealth" => "DEVICE · CLIENT HEALTH",
        "ClientAgent" => "DEVICE · CLIENT AGENT",
        "Compliance" => "DEVICE · COMPLIANCE",
        "StateMessages" => "DEVICE · STATE MESSAGES",
        "Defender" => "DEVICE · SECURITY",
        "Power" => "DEVICE · POWER",
        "SoftwareDistribution" => "DEVICE · SOFTWARE",
        "CaseFileBundle" => "DEVICE · CASE FILE",
        "WinRmReadiness" => "DEVICE · WINRM READINESS",
        "PolicyBrowser" => "DEVICE · POLICY & COLLECTIONS",
        "ClientLogs" => "DEVICE · CLIENT LOGS",
        "LogBrief" => "DEVICE · LOG BRIEF",
        "Registry" => "DEVICE · REGISTRY",
        "ReportGenerator" => "WORKSPACE · REPORTS",
        "BulkActions" => "TOOLS · BULK OPERATIONS",
        _ => "WORKSPACE",
    };

    /// <summary>
    /// Keeps the loaded directory or computer record in the hero while the user
    /// moves between pages that show the same record, and otherwise resets the
    /// hero to copy that matches the page.
    /// </summary>
    private void ApplyPageHero(string key)
    {
        var keepLoadedRecord = key switch
        {
            "Profile" or "Account" or "Messaging" or "Access" or "Devices" => _currentUser is not null,
            "Computer" => _currentComputer is not null,
            _ => false,
        };
        if (keepLoadedRecord)
        {
            return;
        }

        _heroTitle.Text = PageTitle(key);
        _heroIdentity.Text = PageSubtitle(key);
        _heroIdentity.Visible = true;
    }

    private static string PageTitle(string key) => key switch
    {
        "SoftwareInventory" => "Device software inventory",
        "ClientCenter" => "Device diagnostics",
        "PowerShellRunner" => "PowerShell script runner",
        "Compare" => "Compare two accounts",
        "Computer" => "Look up a computer",
        "EventLog" => "Event log viewer",
        "NetworkDiagnostics" => "Network diagnostics",
        "FileBrowser" => "Remote file browser",
        "ScheduledTasks" => "Scheduled tasks",
        "ProcessManager" => "Process manager",
        "Certificates" => "Certificate manager",
        "UpdateCompliance" => "Update compliance",
        "DriverInventory" => "Driver inventory",
        "ContentDistribution" => "Content distribution",
        "ClientHealth" => "Client health",
        "ClientAgent" => "Client agent",
        "Compliance" => "Compliance",
        "StateMessages" => "State messages",
        "Defender" => "Microsoft Defender",
        "Power" => "Power management",
        "SoftwareDistribution" => "Software distribution",
        "CaseFileBundle" => "Case file bundle",
        "WinRmReadiness" => "WinRM readiness",
        "PolicyBrowser" => "Policy & collections",
        "ClientLogs" => "Client logs",
        "LogBrief" => "Log brief",
        "Registry" => "Remote registry",
        "ReportGenerator" => "Generate a report",
        "BulkActions" => "Bulk actions",
        _ => "Look up a user or computer",
    };

    private string PageSubtitle(string key) => key switch
    {
        "SoftwareInventory" => _softwareInventoryTarget is { Length: > 0 } target
            ? $"Read-only registry inventory for {target}."
            : "Search for a computer, then load its installed software.",
        "ClientCenter" => _currentComputer is not null
            ? $"Read-only client status and logs for {_currentComputerName}."
            : "Search for a computer, then read its Configuration Manager client status and logs.",
        "PowerShellRunner" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Run custom PowerShell scripts on {target}."
            : "Search for a computer, then run PowerShell scripts on it.",
        "Compare" => "Check two directory accounts side by side before changing access.",
        "Computer" => "Search Scania directory information by computer name.",
        "EventLog" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Read system and application event logs on {target}."
            : "Search for a computer, then read its event logs.",
        "NetworkDiagnostics" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Run read-only network diagnostics against {target}."
            : "Search for a computer, then run network diagnostics.",
        "FileBrowser" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Browse the remote file system on {target}."
            : "Search for a computer, then browse its file system.",
        "ScheduledTasks" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Inspect scheduled tasks on {target}."
            : "Search for a computer, then inspect its scheduled tasks.",
        "ProcessManager" => _currentComputerDnsName is { Length: > 0 } target
            ? $"View and stop processes on {target}."
            : "Search for a computer, then view its processes.",
        "Certificates" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Inspect certificates on {target}."
            : "Search for a computer, then inspect its certificate stores.",
        "UpdateCompliance" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Review update compliance on {target}."
            : "Search for a computer, then review its update compliance.",
        "DriverInventory" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Inventory drivers and devices on {target}."
            : "Search for a computer, then inventory its drivers.",
        "ContentDistribution" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Inspect content distribution state for {target}."
            : "Search for a computer, then inspect content distribution.",
        "ClientHealth" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Read-only client health on {target}. Run CCMEval when needed."
            : "Search for a computer, then run the Configuration Manager client health check.",
        "ClientAgent" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Installed client components and collection variables on {target}."
            : "Search for a computer, then inspect its client components and collection variables.",
        "Compliance" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Deployed configuration baselines and their compliance state on {target}."
            : "Search for a computer, then review its configuration baselines.",
        "StateMessages" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Recent Configuration Manager state messages from {target}."
            : "Search for a computer, then read its state messages.",
        "Defender" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Protection status and recent threat detections on {target}."
            : "Search for a computer, then read its Microsoft Defender status.",
        "Power" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Active power scheme, wake timers and sleep blockers on {target}."
            : "Search for a computer, then read its power state.",
        "SoftwareDistribution" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Applications, deployments and execution history on {target}."
            : "Search for a computer, then review its software distribution.",
        "CaseFileBundle" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Collect diagnostics from {target} into one zip for a ServiceNow ticket."
            : "Search for a computer, then collect its diagnostics into one case file zip.",
        "WinRmReadiness" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Check what blocks WinRM, WMI, SMB and RPC work on {target}."
            : "Search for a computer, then check what blocks remote support work.",
        "PolicyBrowser" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Policy agent settings and delivered assignments on {target}."
            : "Search for a computer, then review its policy agent settings and assignments.",
        "ClientLogs" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Read the Configuration Manager logs on {target}."
            : "Search for a computer, then read its Configuration Manager logs.",
        "LogBrief" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Collapsed errors and warnings from key client logs on {target}, ready to paste into AI."
            : "Search for a computer, then build an AI-ready brief of its client log errors and warnings.",
        "Registry" => _currentComputerDnsName is { Length: > 0 } target
            ? $"Browse the remote registry on {target} (read-only)."
            : "Search for a computer, then browse its registry.",
        "ReportGenerator" => "Export the loaded directory or client data as an HTML report.",
        "BulkActions" => "Search, tick the targets, then run one confirmed action across all of them.",
        _ => "Search Scania directory information.",
    };

    private void BuildHero()
    {
        _heroPanel.SuspendLayout();
        _heroPanel.Controls.Clear();
        _heroPanel.BackColor = Theme.Page;
        _heroPanel.Padding = new Padding(0);
        _heroPanel.Margin = new Padding(0);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Page,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var text = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        text.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        text.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        text.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        text.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _heroEyebrow.AutoSize = false;
        _heroEyebrow.Dock = DockStyle.Fill;
        _heroEyebrow.Font = Theme.CaptionStrong;
        _heroEyebrow.ForeColor = Theme.Accent;
        _heroEyebrow.TextAlign = ContentAlignment.BottomLeft;
        _heroEyebrow.Margin = new Padding(0);
        _heroEyebrow.Text = "DIRECTORY LOOKUP";

        _heroTitle.AutoSize = false;
        _heroTitle.Dock = DockStyle.Fill;
        _heroTitle.Font = new Font("Segoe UI", 20F, FontStyle.Bold);
        _heroTitle.ForeColor = Theme.Text;
        _heroTitle.TextAlign = ContentAlignment.MiddleLeft;
        _heroTitle.AutoEllipsis = true;
        _heroTitle.Margin = new Padding(0);
        _heroTitle.Text = "Look up a user or computer";

        _heroIdentity.AutoSize = false;
        _heroIdentity.Dock = DockStyle.Fill;
        _heroIdentity.ForeColor = Theme.TextSecondary;
        _heroIdentity.Font = Theme.BodyMedium;
        _heroIdentity.AutoEllipsis = true;
        _heroIdentity.TextAlign = ContentAlignment.TopLeft;
        _heroIdentity.Margin = new Padding(0);
        _heroIdentity.Text = "Search Scania directory information";

        text.Controls.Add(_heroEyebrow, 0, 0);
        text.Controls.Add(_heroTitle, 0, 1);
        text.Controls.Add(_heroIdentity, 0, 2);

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(Theme.SpacingLg, 0, 0, 0),
            Anchor = AnchorStyles.None,
        };

        _heroBadge.Height = 28;
        _heroBadge.Font = Theme.CaptionStrong;
        _heroBadge.Margin = new Padding(Theme.SpacingSm, 0, 0, 0);

        _collectCaseFile.AutoSizeToContent = false;
        _collectCaseFile.Width = 160;
        _collectCaseFile.Height = Theme.ButtonHeightSm;
        _collectCaseFile.Margin = new Padding(Theme.SpacingSm, 0, 0, 0);

        _copySummary.AutoSizeToContent = false;
        _copySummary.Width = 190;
        _copySummary.Height = Theme.ButtonHeightSm;
        _copySummary.Margin = new Padding(Theme.SpacingSm, 0, 0, 0);

        _compare.AutoSizeToContent = false;
        _compare.Width = 168;
        _compare.Height = Theme.ButtonHeightSm;
        _compare.Glyph = Theme.GlyphCompare;
        _compare.Margin = new Padding(Theme.SpacingSm, 0, 0, 0);

        actions.Controls.AddRange([_copySummary, _collectCaseFile, _compare, _heroBadge]);

        layout.Controls.Add(text, 0, 0);
        layout.Controls.Add(actions, 1, 0);
        _heroPanel.Controls.Add(layout);
        _heroPanel.ResumeLayout(true);
    }

    private static Icon? LoadApplicationIcon()
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "media", "scania.ico");
            if (File.Exists(iconPath))
            {
                return new Icon(iconPath);
            }

            if (Environment.ProcessPath is { } executablePath)
            {
                return Icon.ExtractAssociatedIcon(executablePath);
            }
        }
        catch
        {
            // The executable can still run with the default Windows icon.
        }

        return null;
    }

    private void LoadXdsControllers()
    {
        try
        {
            var names = Dns.GetHostAddresses("xds.scania.com")
                .SelectMany(address => { try { return new[] { Dns.GetHostEntry(address).HostName.Split('.')[0] }; } catch { return Array.Empty<string>(); } })
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
            if (names.Count == 0)
            {
                names.Add("xds.scania.com");
            }

            _xdsDc.Items.AddRange(names.Cast<object>().ToArray());
            _xdsDc.SelectedIndex = 0;
        }
        catch { _xdsDc.Items.Add("xds.scania.com");
            _xdsDc.SelectedIndex = 0; }
    }

    private string CurrentServer
    {
        get
        {
            if (!_xds.Checked)
            {
                return "global.scd.scania.com";
            }

            var selectedDomainController = _xdsDc.SelectedItem?.ToString();
            if (string.IsNullOrWhiteSpace(selectedDomainController))
            {
                return "xds.scania.com";
            }

            return selectedDomainController.Contains('.')
                ? selectedDomainController
                : $"{selectedDomainController}.xds.scania.com";
        }
    }

    private void UpdateButtons()
    {
        var ready = _query.Text.Trim().Length >= 2 && !_busy;
        _searchUser.Enabled = ready;
        _searchComputer.Enabled = ready;
        _searchGroup.Enabled = ready;
        _compare.Enabled = !_busy && _currentUser is not null;
        _copySummary.Enabled = !_busy && _currentUser is not null;
        _xdsDc.Enabled = _xds.Checked;
        _xdsDc.Visible = _xds.Checked;
        _directorySwitch.SelectedIndex = _xds.Checked ? 1 : 0;
    }

    private void UpdatePaginationUI(int totalResults, int currentPage)
    {
        _pageInfoLabel.Text = totalResults == 0 ? string.Empty : $"Page {currentPage + 1}";
        _prevPageButton.Enabled = currentPage > 0;
        _nextPageButton.Enabled = totalResults > 0;
        _prevPageButton.Visible = totalResults > 0;
        _nextPageButton.Visible = totalResults > 0;
        _pageInfoLabel.Visible = totalResults > 0;
    }

    private async Task RunSearchAsync(SearchKind kind, bool resetPage = false)
    {
        var query = _query.Text.Trim();
        if (query.Length < 2)
        {
            FocusSearch();
            Notify("Enter at least two characters to search.", ToastKind.Warning);
            return;
        }

        if (resetPage)
        {
            _searchPage = 0;
        }

        _lastSearchKind = kind;
        await WithBusyAsync(async () =>
        {
            var server = CurrentServer;
            LogHelper.Info("Directory search: {Kind} \"{Query}\" on {Server}", kind, query, server);
            var service = _serviceProvider.GetRequiredService<Func<string, DirectoryService>>()(server);
            var skip = _searchPage * SearchPageSize;
            var choices = await Task.Run(() => kind == SearchKind.User
                ? service.SearchUsers(query, skip, SearchPageSize)
                : service.SearchComputers(query, skip, SearchPageSize));
            if (choices.Count == 0)
            {
                _status.Text = $"No {kind.ToString().ToLowerInvariant()} matches found in {server}.";
                Notify("No matches found", ToastKind.Warning, $"{query} · {server}");
                UpdatePaginationUI(0, 0);
                return;
            }

            // Update pagination UI
            var start = _searchPage * SearchPageSize + 1;
            var end = start + choices.Count - 1;
            _pageInfoLabel.Text = $"Results {start}-{end} (page {_searchPage + 1})";
            _prevPageButton.Enabled = _searchPage > 0;
            _nextPageButton.Enabled = choices.Count == SearchPageSize;
            _prevPageButton.Visible = true;
            _nextPageButton.Visible = true;
            _pageInfoLabel.Visible = true;

            var selected = choices.Count == 1 ? choices[0] : ChooseItem(choices, kind == SearchKind.User ? "Select matching user" : "Select matching computer");
            if (selected is null)
            {
                return;
            }

            if (kind == SearchKind.User)
            {
                var data = await Task.Run(() => service.GetUser(selected.DistinguishedName));
                ResetServices();
                _currentComputerDnsName = null;
                _currentComputerName = null;
                _currentComputer = null;
                SetSoftwareInventoryTarget(null);
                SetClientCenterPrompt("Search for a computer, then read its Configuration Manager client status.");
                _currentUser = data;
                _currentUserChoice = selected;
                _currentServer = server;
                var alerts = PopulateUserReport(data);
                _heroTitle.Text = "Account overview";
                _heroIdentity.Visible = true;
                _heroIdentity.Text = $"{selected.Name}   ({selected.Account})";
                SetAccountBadge(alerts);
                _copySummary.Visible = true;
                _collectCaseFile.Visible = false;
                ShowPage("Profile");
                _status.Text = $"Loaded {selected.Name} ({selected.Account}) from {server}.";
                MarkRefreshed();
                Notify("Directory record loaded", ToastKind.Success, $"{selected.Name} · {server}");
                UpdateButtons();
            }
            else
            {
                var data = await Task.Run(() => service.GetComputer(selected.DistinguishedName));
                ResetServices();
                _currentComputer = data;
                _currentComputerName = data.GetValueOrDefault("Computer name", selected.Name);
                _currentComputerDnsName = data.GetValueOrDefault("DNS name", string.Empty);
                if (string.IsNullOrWhiteSpace(_currentComputerDnsName) || _currentComputerDnsName == "—")
                {
                    _currentComputerDnsName = _currentComputerName;
                }

                SetSoftwareInventoryTarget(_currentComputerDnsName);
                _clientHealthView?.UpdateTarget(_currentComputerDnsName);
                _clientAgentView?.UpdateTarget(_currentComputerDnsName);
                _complianceView?.UpdateTarget(_currentComputerDnsName);
                _stateMessagesView?.UpdateTarget(_currentComputerDnsName);
                _defenderView?.UpdateTarget(_currentComputerDnsName);
                _powerView?.UpdateTarget(_currentComputerDnsName);
                _softwareDistributionView?.UpdateTarget(_currentComputerDnsName);
                _caseFileBundleView?.UpdateTarget(_currentComputerDnsName);
                _winRmReadinessView?.UpdateTarget(_currentComputerDnsName);
                _policyBrowserView?.UpdateTarget(_currentComputerDnsName);
                _clientLogsView?.UpdateTarget(_currentComputerDnsName);
                _logBriefView?.UpdateTarget(_currentComputerDnsName);
                _registryView?.UpdateTarget(_currentComputerDnsName);
                SetClientCenterPrompt($"Ready to read Configuration Manager information from {_currentComputerName}. Select Read client status.");
                var alerts = GetComputerAlerts(data);
                FillReportPage(_computerPage, data, CreateHealthPanel(
                    alerts,
                        "NO COMPUTER FLAGS", "No flags found in the computer status and sign-in fields checked.", "SIGN-IN RECORD TO CHECK"),
                    ("Computer identity", new[] { "Computer name", "Account", "DNS name", "Description" }),
                    ("System and ownership", new[] { "Operating system", "OS version", "Enabled", "Managed by", "Last sign-in", "Created", "Modified" }),
                    ("Direct groups", new[] { "Direct groups" }));
                _heroTitle.Text = "Computer overview";
                _heroIdentity.Visible = true;
                _heroIdentity.Text = $"{selected.Name}   ({selected.Details})";
                SetComputerBadge(alerts);
                _copySummary.Visible = false;
                _collectCaseFile.Visible = true;
                ShowPage("Computer");
                _status.Text = $"Loaded computer {selected.Name} from {server}.";
                MarkRefreshed();
                Notify("Computer record loaded", ToastKind.Success, $"{selected.Name} · {server}");
            }
        });
    }

    private List<DirectoryAlert> PopulateUserReport(Dictionary<string, string> data)
    {
        _reportData.Clear();
        foreach (var pair in data)
        {
            _reportData[pair.Key] = pair.Value;
        }

        FillReportPage(_profilePage, data,
            ("User information", new[] { "First name", "Last name", "Telephone", "Mobile", "Email", "Title", "Employment type" }),
            ("Location information", new[] { "City", "Country", "Company", "Department", "Cost centre", "Building" }));
        var alerts = GetAccountAlerts(data);
        FillReportPage(_accountPage, data, CreateHealthPanel(
            alerts,
                "NO WARNINGS FOUND", "No warnings found in the account status and expiration fields checked.", "ACCOUNT SETTING TO REVIEW"),
            ("Account information", new[] { "User ID", "Enabled", "Account locked", "Password never expires", "Password expired", "Password expires", "Last sign-in", "Created", "Last modified", "Account expires", "Last bad password attempt", "Password last set", "Manager", "Allowed logon computers" }));
        _reportData["Account warnings"] = alerts.Count == 0
            ? "No warnings found in the checked account status and expiration fields."
            : string.Join(Environment.NewLine, alerts.Select(alert => $"{alert.Level}: {alert.Message}"));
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
        return alerts;
    }

    private void FillReportPage(Panel page, IReadOnlyDictionary<string, string> data,
        params (string Title, string[] Fields)[] sections)
    {
        FillReportPage(page, data, null, sections);
    }

    private void FillReportPage(Panel page, IReadOnlyDictionary<string, string> data, Control? banner,
        params (string Title, string[] Fields)[] sections)
    {
        page.SuspendLayout();
        page.Controls.Clear();
        page.AutoScrollPosition = Point.Empty;

        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            BackColor = page.BackColor,
            Padding = new Padding(0, 0, 0, 8),
            Margin = new Padding(0),
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        if (banner is not null)
        {
            banner.Dock = DockStyle.Fill;
            banner.Margin = new Padding(0, 0, 0, 10);
            host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            host.Controls.Add(banner, 0, host.RowCount++);
        }

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 1,
            ColumnCount = 2,
            RowCount = 0,
            AutoSize = false,
            BackColor = page.BackColor,
            Padding = new Padding(0),
            Margin = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.AddRows,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var totalHeight = 0;
        foreach (var section in sections)
        {
            AddLayoutRow(layout, CreateSectionHeader(section.Title), null, 36, ref totalHeight);
            var fields = section.Fields.Select(name =>
                (Name: name, Value: data.TryGetValue(name, out var value) ? value : "-")).ToList();
            var i = 0;
            while (i < fields.Count)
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

        host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        host.Controls.Add(layout, 0, host.RowCount++);
        page.Controls.Add(host);
        page.ResumeLayout(true);
    }

    private static List<DirectoryAlert> GetAccountAlerts(IReadOnlyDictionary<string, string> data)
    {
        var alerts = new List<DirectoryAlert>();
        string Value(string name) => data.TryGetValue(name, out var value) ? value.Trim() : string.Empty;
        bool Is(string name, string expected) => Value(name).Equals(expected, StringComparison.OrdinalIgnoreCase);

        if (Is("Enabled", "No"))
        {
            alerts.Add(new DirectoryAlert(AlertLevel.Critical, "The account is disabled."));
        }

        if (Is("Account locked", "Yes"))
        {
            alerts.Add(new DirectoryAlert(AlertLevel.Critical, "The account is currently locked."));
        }

        var passwordExpired = Is("Password expired", "Yes") || Is("Password expires", "Expired");
        if (passwordExpired)
            alerts.Add(new DirectoryAlert(AlertLevel.Critical, "The password is expired."));
        else if (DateTime.TryParseExact(Value("Password expires"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                     DateTimeStyles.None, out var passwordExpiry))
        {
            var days = (passwordExpiry.Date - DateTime.Today).Days;
            if (days < 0)
            {
                alerts.Add(new DirectoryAlert(AlertLevel.Critical, $"The password expiration date has passed ({passwordExpiry:yyyy-MM-dd})."));
            }
            else if (days <= 14)
            {
                alerts.Add(new DirectoryAlert(AlertLevel.Warning, ExpiryMessage("Password", passwordExpiry, days)));
            }
        }

        if (DateTime.TryParseExact(Value("Account expires"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var accountExpiry))
        {
            var days = (accountExpiry.Date - DateTime.Today).Days;
            if (days < 0)
            {
                alerts.Add(new DirectoryAlert(AlertLevel.Critical, $"The account expiration date has passed ({accountExpiry:yyyy-MM-dd})."));
            }
            else if (days <= 30)
            {
                alerts.Add(new DirectoryAlert(AlertLevel.Warning, ExpiryMessage("Account", accountExpiry, days)));
            }
        }

        if (Is("Password never expires", "Yes"))
        {
            alerts.Add(new DirectoryAlert(AlertLevel.Information, "The password is configured to never expire."));
        }

        return alerts;
    }

    private static string ExpiryMessage(string item, DateTime date, int days) => days switch
    {
        0 => $"{item} expires today ({date:yyyy-MM-dd}).",
        1 => $"{item} expires tomorrow ({date:yyyy-MM-dd}).",
        _ => $"{item} expires in {days} days ({date:yyyy-MM-dd}).",
    };

    private static List<DirectoryAlert> GetComputerAlerts(IReadOnlyDictionary<string, string> data)
    {
        var alerts = new List<DirectoryAlert>();
        string Value(string name) => data.TryGetValue(name, out var value) ? value.Trim() : string.Empty;

        if (Value("Enabled").Equals("No", StringComparison.OrdinalIgnoreCase))
        {
            alerts.Add(new DirectoryAlert(AlertLevel.Critical, "The computer account is disabled."));
        }

        var lastSignIn = Value("Last sign-in");
        if (lastSignIn is "" or "—")
            alerts.Add(new DirectoryAlert(AlertLevel.Information, "Active Directory has no last sign-in timestamp recorded for this computer."));
        else if (DateTime.TryParseExact(lastSignIn, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
                     DateTimeStyles.None, out var lastSignInDate))
        {
            var days = (DateTime.Today - lastSignInDate.Date).Days;
            if (days > 90)
                alerts.Add(new DirectoryAlert(
                    AlertLevel.Warning,
                    $"The last recorded sign-in was {days} days ago ({lastSignInDate:yyyy-MM-dd}). Check whether this computer is still in use."));
        }

        return alerts;
    }

    private static Control CreateHealthPanel(IReadOnlyList<DirectoryAlert> alerts, string clearHeading,
        string clearMessage, string informationHeading)
    {
        var level = HighestAlertLevel(alerts);
        var (background, border, accent, foreground, heading, glyph) = level switch
        {
            AlertLevel.Critical => (Theme.DangerSoft, Theme.DangerBorder, Theme.Danger,
                Theme.DangerText, "ATTENTION NEEDED", Theme.GlyphError),
            AlertLevel.Warning => (Theme.WarningSoft, Theme.WarningBorder, Theme.Warning,
                Theme.WarningText, "REVIEW SOON", Theme.GlyphWarning),
            AlertLevel.Information => (Theme.InfoSoft, Theme.InfoBorder, Theme.Accent,
                Theme.InfoText, informationHeading, Theme.GlyphInfo),
            _ => (Theme.SuccessSoft, Theme.SuccessBorder, Theme.Success,
                Theme.SuccessText, clearHeading, Theme.GlyphCheck),
        };
        var messages = alerts.Count == 0
            ? clearMessage
            : string.Join(Environment.NewLine, alerts.Select(alert => $"• {alert.Message}"));

        var panel = new CardPanel
        {
            Height = alerts.Count == 0 ? 84 : Math.Clamp(66 + alerts.Count * 23, 90, 185),
            Radius = Theme.CardRadius,
            FillColor = background,
            BorderColor = border,
            Padding = new Padding(16, 12, 16, 12),
            Margin = new Padding(0),
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = background,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var icon = new Label
        {
            Text = glyph,
            Font = Theme.IconLarge,
            ForeColor = accent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopLeft,
            BackColor = background,
            Margin = new Padding(0),
        };
        var title = new Label
        {
            Text = alerts.Count == 0 ? heading : $"{heading} · {alerts.Count} {(alerts.Count == 1 ? "ITEM" : "ITEMS")}",
            Dock = DockStyle.Fill,
            ForeColor = foreground,
            Font = Theme.CaptionStrong,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = background,
            Margin = new Padding(0),
            AutoEllipsis = true,
        };
        var details = new Label
        {
            Text = messages,
            Dock = DockStyle.Fill,
            ForeColor = foreground,
            Font = Theme.Body,
            AutoEllipsis = true,
            BackColor = background,
            Margin = new Padding(0),
        };

        layout.Controls.Add(icon, 0, 0);
        layout.SetRowSpan(icon, 2);
        layout.Controls.Add(title, 1, 0);
        layout.Controls.Add(details, 1, 1);
        panel.Controls.Add(layout);
        return panel;
    }

    private static AlertLevel HighestAlertLevel(IReadOnlyList<DirectoryAlert> alerts) =>
        alerts.Any(alert => alert.Level == AlertLevel.Critical) ? AlertLevel.Critical :
        alerts.Any(alert => alert.Level == AlertLevel.Warning) ? AlertLevel.Warning :
        alerts.Count > 0 ? AlertLevel.Information : AlertLevel.Clear;

    private void SetAccountBadge(IReadOnlyList<DirectoryAlert> alerts)
    {
        var text = HighestAlertLevel(alerts) switch
        {
            AlertLevel.Critical => "Attention needed",
            AlertLevel.Warning => "Review soon",
            AlertLevel.Information => "Review setting",
            _ => "No warnings found",
        };
        SetHealthBadge(text, HighestAlertLevel(alerts));
    }

    private void SetComputerBadge(IReadOnlyList<DirectoryAlert> alerts)
    {
        var text = HighestAlertLevel(alerts) switch
        {
            AlertLevel.Critical => "Computer disabled",
            AlertLevel.Warning => "Check sign-in",
            AlertLevel.Information => "Sign-in unknown",
            _ => "Recently seen",
        };
        SetHealthBadge(text, HighestAlertLevel(alerts));
    }

    private void SetHealthBadge(string text, AlertLevel level)
    {
        _heroBadge.Text = text;
        _heroBadge.SetTone(level switch
        {
            AlertLevel.Critical => AlertTone.Danger,
            AlertLevel.Warning => AlertTone.Warning,
            AlertLevel.Information => AlertTone.Accent,
            _ => AlertTone.Success,
        });
        _heroBadge.Visible = true;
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
        var header = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(2, 10, 2, 2),
            BackColor = Color.Transparent,
        };
        header.Paint += (_, e) =>
        {
            var graphics = e.Graphics;
            Theme.FillRounded(graphics, new Rectangle(2, (header.Height - 14) / 2, 3, 14), 2, Theme.Accent);
            using var pen = new Pen(Theme.Border);
            graphics.DrawLine(pen, 14, header.Height - 1, header.Width - 2, header.Height - 1);
            TextRenderer.DrawText(graphics, title.ToUpperInvariant(), Theme.CaptionStrong,
                new Rectangle(16, 0, Math.Max(10, header.Width - 20), header.Height), Theme.TextSecondary,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        return header;
    }

    private Control CreateFieldCard(string name, string value)
    {
        var isMultiLine = value.Contains(Environment.NewLine, StringComparison.Ordinal);
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = 10,
            FillColor = Theme.Surface,
            BorderColor = Theme.Border,
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(4),
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var label = new Label
        {
            Text = name.ToUpperInvariant(),
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextMuted,
            Font = Theme.CaptionStrong,
            AutoEllipsis = true,
            Margin = new Padding(0),
            TextAlign = ContentAlignment.MiddleLeft,
        };

        Control valueView;
        if (isMultiLine)
        {
            valueView = new TextBox
            {
                Text = value,
                ReadOnly = true,
                Multiline = true,
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Small,
                Margin = new Padding(0),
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
                Font = Theme.BodyMedium,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0),
                Cursor = Cursors.Hand,
            };
        }

        layout.Controls.Add(label, 0, 0);
        layout.Controls.Add(valueView, 0, 1);
        card.Controls.Add(layout);

        if (!isMultiLine)
        {
            _cardToolTip.SetToolTip(card, "Click to copy this value");
            _cardToolTip.SetToolTip(valueView, "Click to copy this value");
            void CopyValue(object? sender, EventArgs args)
            {
                if (string.IsNullOrWhiteSpace(value) || value == "—")
                {
                    return;
                }

                if (TryCopyToClipboard(value))
                {
                    Notify("Copied to clipboard", ToastKind.Success, name);
                }
                else
                {
                    Notify("The clipboard is busy. Try again.", ToastKind.Warning);
                }
            }

            card.Cursor = Cursors.Hand;
            card.Click += CopyValue;
            label.Click += CopyValue;
            valueView.Click += CopyValue;
        }

        return card;
    }

    private static Color ValueColor(string name, string value)
    {
        if (value.Equals("Yes", StringComparison.OrdinalIgnoreCase) &&
            (name.Contains("enabled", StringComparison.OrdinalIgnoreCase) || name.Contains("access", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("MFA", StringComparison.OrdinalIgnoreCase) || name.Equals("VPN", StringComparison.OrdinalIgnoreCase)))
        {
            return Theme.Success;
        }

        if (value.Equals("No", StringComparison.OrdinalIgnoreCase) &&
            (name.Contains("enabled", StringComparison.OrdinalIgnoreCase) || name.Contains("access", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("MFA", StringComparison.OrdinalIgnoreCase) || name.Equals("VPN", StringComparison.OrdinalIgnoreCase)))
        {
            return Theme.Danger;
        }

        if (value.Equals("Locked", StringComparison.OrdinalIgnoreCase) || value.Equals("Expired", StringComparison.OrdinalIgnoreCase))
        {
            return Theme.Danger;
        }

        return Theme.Text;
    }

    private void SetEmptyReport()
    {
        // Clear new pages' grids
        _profilePage._grid.Rows.Clear();
        _accountPage._grid.Rows.Clear();
        _accessPage._grid.Rows.Clear();
        _devicesPage._grid.Rows.Clear();
        
        // Clear compare page
        _compareGrid.Rows.Clear();
        _compareGrid.Columns.Clear();
        _compareGrid.Columns.Add("field", "Field");
        _compareGrid.Columns.Add("first", "First");
        _compareGrid.Columns.Add("second", "Second");
        _compareGrid.Columns.Add("result", "Result");
        _compareGrid.Columns[0].FillWeight = 22;
        _compareGrid.Columns[1].FillWeight = 33;
        _compareGrid.Columns[2].FillWeight = 33;
        _compareGrid.Columns[3].FillWeight = 12;

        _heroTitle.Text = "Look up a user or computer";
        _heroIdentity.Text = "Search Scania directory information";
        _heroIdentity.Visible = true;
        _heroBadge.Visible = false;
        _copySummary.Visible = false;
        _collectCaseFile.Visible = false;
        _heroEyebrow.Text = "DIRECTORY LOOKUP";
    }

    private static void SetEmptyPage(Panel page, string titleText = "Ready when you are",
        string noteText = "Search for a person or computer to see directory details here.",
        string hintText = "Tip: Ctrl+K jumps to the search field. F5 refreshes the current view.",
        string iconGlyph = Theme.GlyphSearch)
    {
        page.Controls.Clear();
        page.AutoScrollPosition = Point.Empty;
        var card = new CardPanel
        {
            Dock = DockStyle.Top,
            Height = 140,
            Radius = Theme.CardRadius,
            Padding = new Padding(24, 20, 24, 18),
            Margin = new Padding(0),
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var icon = new Label
        {
            Text = iconGlyph,
            Font = Theme.IconLarge,
            ForeColor = Theme.Accent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Surface,
        };
        var title = new Label
        {
            Text = titleText,
            Font = Theme.Heading,
            ForeColor = Theme.Text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Surface,
        };
        var note = new Label
        {
            Text = noteText,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Body,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopLeft,
            BackColor = Theme.Surface,
        };
        var hint = new Label
        {
            Text = hintText,
            Font = Theme.Caption,
            ForeColor = Theme.TextMuted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Surface,
        };
        layout.Controls.Add(icon, 0, 0);
        layout.SetRowSpan(icon, 2);
        layout.Controls.Add(title, 1, 0);
        layout.Controls.Add(note, 1, 1);
        layout.Controls.Add(hint, 1, 2);
        card.Controls.Add(layout);
        page.Controls.Add(card);
    }

    private async Task OpenGroupsAsync()
    {
        var query = _query.Text.Trim();
        if (query.Length < 2) { MessageBox.Show("Enter at least two characters to search for groups.", "Group search");
            return; }
        var page = 0;
        while (true)
        {
            var nextPageRequested = false;
            await WithBusyAsync(async () =>
            {
                var service = _serviceProvider.GetRequiredService<Func<string, DirectoryService>>()(CurrentServer);
                var skip = page * SearchPageSize;
                var found = await Task.Run(() => service.SearchGroups(query, skip, SearchPageSize));
                if (found.Count == 0)
                {
                    _status.Text = "No matching groups found.";
                    return;
                }

                using var dialog = new GroupLookupForm(service, found, query, page, found.Count == SearchPageSize, _serviceProvider, _auditService);
                var result = dialog.ShowDialog(this);
                if (result == DialogResult.Retry && dialog.NextPage >= 0)
                {
                    page = dialog.NextPage;
                    nextPageRequested = true;
                    return;
                }

                _status.Text = "Group search closed.";
            });
            if (!nextPageRequested)
            {
                break;
            }
        }
    }

    private async Task CompareAsync()
    {
        if (_currentUser is null || _currentUserChoice is null || _currentServer is null)
        {
            return;
        }

        var query = PromptDialog.Show(this, "Compare accounts", "Enter the second user ID, name or email:");
        if (string.IsNullOrWhiteSpace(query))
        {
            return;
        }

        await WithBusyAsync(async () =>
        {
            var service = _serviceProvider.GetRequiredService<Func<string, DirectoryService>>()(_currentServer);
            var matches = await Task.Run(() => service.SearchUsers(query.Trim()));
            if (matches.Count == 0) { MessageBox.Show("No matching account found.", "Compare accounts");
                return; }
            var selected = matches.Count == 1 ? matches[0] : ChooseItem(matches, "Select the second account");
            if (selected is null)
            {
                return;
            }

            var other = await Task.Run(() => service.GetUser(selected.DistinguishedName));
            var fields = new[]
            {
                "Enabled", "Account locked", "Password never expires", "Password expired", "Password expires",
                "Last sign-in", "Account expires", "Department", "Manager", "Email", "Company", "Building",
                "MFA", "VPN", "External VPN", "Mobile Sync", "Mobile WLAN", "VW Access", "Proxy Deny",
                "Migrated to Office 365", "Skype access", "Primus access", "Distribution lists",
            };
            var rows = fields.Select(field => new CompareRow(field, _currentUser.GetValueOrDefault(field, "—"), other.GetValueOrDefault(field, "—"))).ToList();
            var firstGroups = _currentUser.GetValueOrDefault("DirectGroupsRaw", string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var secondGroups = other.GetValueOrDefault("DirectGroupsRaw", string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            rows.Add(new CompareRow("Groups only in current account", string.Join(Environment.NewLine, firstGroups.Except(secondGroups).OrderBy(x => x)), string.Empty));
            rows.Add(new CompareRow("Groups only in compared account", string.Empty, string.Join(Environment.NewLine, secondGroups.Except(firstGroups).OrderBy(x => x))));
            _compareGrid.Columns.Clear();
            _compareGrid.Rows.Clear();
            _compareGrid.Columns.Add("field", "Field");
            _compareGrid.Columns.Add("first", _currentUserChoice.Name);
            _compareGrid.Columns.Add("second", selected.Name);
            _compareGrid.Columns.Add("result", "Result");
            _compareGrid.Columns[0].FillWeight = 22;
            _compareGrid.Columns[1].FillWeight = 33;
            _compareGrid.Columns[2].FillWeight = 33;
            _compareGrid.Columns[3].FillWeight = 12;
            foreach (var row in rows)
            {
                var same = StringComparer.OrdinalIgnoreCase.Equals(row.First, row.Second);
                _compareGrid.Rows.Add(row.Field, row.First, row.Second, same ? "Same" : "Different");
            }

            ShowPage("Compare");
            _status.Text = $"Compared {_currentUserChoice.Account} with {selected.Account}.";
        });
    }

    private async Task WithBusyAsync(Func<Task> work, string failureTitle = "Directory lookup failed",
        string failureStatus = "Lookup failed. Check network access and directory permissions.")
    {
        SetBusy(true);
        try { await work(); }
        catch (Exception ex)
        {
            LogHelper.Error(ex, "Action failed: {FailureTitle}", failureTitle);
            MessageBox.Show(this, ex.Message, failureTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            _status.Text = failureStatus;
        }
        finally { SetBusy(false); }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (busy)
        {
            _spinner.Start();
        }
        else
        {
            _spinner.Stop();
        }

        UpdateButtons();
        _clear.Enabled = !busy;
        _collectCaseFile.Enabled = !busy && _currentComputer is not null;
        _readClientStatus.Enabled = !busy && _currentComputerDnsName is not null;
        _configureClientCenterConnection.Enabled = !busy;
        _loadSoftwareInventory.Enabled = !busy && _softwareInventoryTarget is not null;
        SetClientCenterActionsEnabled(!busy && _currentComputerDnsName is not null);
        UpdateClientLogControls();
    }

    private static DirectoryChoice? ChooseItem(IReadOnlyList<DirectoryChoice> choices, string title)
    {
        using var picker = new Form
        {
            Text = title,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(740, 460),
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            Font = Theme.Body,
            BackColor = Theme.Page,
            Padding = new Padding(16),
        };
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(14, 12, 14, 12),
        };
        var list = new ListBox
        {
            Dock = DockStyle.Fill,
            Font = Theme.BodyMedium,
            IntegralHeight = false,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
        };
        foreach (var item in choices)
        {
            list.Items.Add(item);
        }

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 56,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Theme.Surface,
            Padding = new Padding(0, 12, 0, 0),
        };
        var select = new ModernButton { Text = "Select", DialogResult = DialogResult.OK, Kind = ButtonKind.Primary, Width = 110, Margin = new Padding(8, 0, 0, 0) };
        var cancel = new ModernButton { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 110, Margin = new Padding(0) };
        footer.Controls.AddRange([select, cancel]);
        card.Controls.Add(list);
        card.Controls.Add(footer);
        picker.Controls.Add(card);
        picker.AcceptButton = select;
        picker.CancelButton = cancel;
        list.DoubleClick += (_, _) => { if (list.SelectedItem is not null) { picker.DialogResult = DialogResult.OK; } };
        return picker.ShowDialog() == DialogResult.OK ? list.SelectedItem as DirectoryChoice : null;
    }

    private void ClearAll()
    {
        ResetServices();
        _query.Clear();
        _compareGrid.Rows.Clear();
        _reportData.Clear();
        _currentUser = null;
        _currentUserChoice = null;
        _currentServer = null;
        _currentComputerDnsName = null;
        _currentComputerName = null;
        _currentComputer = null;
        _searchPage = 0;
        UpdatePaginationUI(0, 0);
        SetSoftwareInventoryTarget(null);
        _clientHealthView?.UpdateTarget(null);
        _clientAgentView?.UpdateTarget(null);
        _complianceView?.UpdateTarget(null);
        _stateMessagesView?.UpdateTarget(null);
        _defenderView?.UpdateTarget(null);
        _powerView?.UpdateTarget(null);
        _softwareDistributionView?.UpdateTarget(null);
        _caseFileBundleView?.UpdateTarget(null);
        _winRmReadinessView?.UpdateTarget(null);
        _policyBrowserView?.UpdateTarget(null);
        _clientLogsView?.UpdateTarget(null);
        _logBriefView?.UpdateTarget(null);
        _registryView?.UpdateTarget(null);
        SetClientCenterPrompt("Search for a computer, then read its Configuration Manager client status.");
        ShowPage("Profile");
        SetEmptyReport();
        _status.Text = "Ready";
        UpdateButtons();
    }

    private void CopySummary()
    {
        if (_currentUser is null)
        {
            return;
        }

        var summary = _reportData.Where(p => !p.Key.EndsWith("Raw", StringComparison.OrdinalIgnoreCase))
            .Select(p => $"{p.Key}: {p.Value}");
        _status.Text = TryCopyToClipboard(string.Join(Environment.NewLine, summary))
            ? "Support summary copied to clipboard."
            : "The clipboard is busy. Wait a moment and copy again.";
    }

    private async Task CollectCaseFileAsync()
    {
        if (_currentComputer is null || string.IsNullOrWhiteSpace(_currentComputerDnsName))
        {
            _status.Text = "Search for a computer first to collect a case file.";
            return;
        }

        var target = _currentComputerDnsName;
        var computer = _currentComputer;
        var directoryServer = _currentServer ?? "unknown";
        using var dialog = new SaveFileDialog
        {
            Title = "Save case file",
            Filter = "Text file (*.txt)|*.txt|All files (*.*)|*.*",
            FileName = $"{_currentComputerName}-case-{DateTime.Now:yyyyMMdd-HHmm}.txt",
            DefaultExt = "txt",
            AddExtension = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var connection = _clientCenterConnection;
        ConfigMgrClientInfo? client = null;
        IReadOnlyList<ClientHealthEntry> health = [];
        IReadOnlyList<ClientLogExcerpt> excerpts = [];
        IReadOnlyList<InstalledSoftwareItem> software = [];
        var notes = new List<string>();

        await WithBusyAsync(
            async () =>
        {
            await Task.Run(() =>
            {
                var service = new ConfigMgrClientService(connection);
                try { client = service.ReadClient(target); }
                catch (Exception ex) { notes.Add($"Configuration Manager client status: {ex.Message}"); }
                try { health = service.ReadClientHealth(target); }
                catch (Exception ex) { notes.Add($"Client health: {ex.Message}"); }
                try { excerpts = service.ReadClientLogExcerpts(target, 200, 40); }
                catch (Exception ex) { notes.Add($"Client log excerpts: {ex.Message}"); }
                try
                {
                    software = _softwareInventoryItems.Count > 0 &&
                               string.Equals(_softwareInventoryTarget, target, StringComparison.OrdinalIgnoreCase)
                        ? _softwareInventoryItems.ToList()
                        : service.ReadInstalledSoftware(target);
                }
                catch (Exception ex) { notes.Add($"Installed software: {ex.Message}"); }
            });

            var content = BuildCaseFile(computer, client, health, excerpts, software, notes,
                directoryServer, target);
            File.WriteAllText(dialog.FileName, content, new UTF8Encoding(true));

            string? csvPath = null;
            if (software.Count > 0)
            {
                csvPath = Path.Combine(
                    Path.GetDirectoryName(dialog.FileName) ?? ".",
                    $"{Path.GetFileNameWithoutExtension(dialog.FileName)}-software.csv");
                File.WriteAllText(csvPath, BuildSoftwareCsv(software), new UTF8Encoding(true));
            }

            _status.Text = $"Case file saved to {dialog.FileName}.";
            var message = new List<string> { "Case file saved:", dialog.FileName };
            if (csvPath is not null)
            {
                message.Add(csvPath);
            }

            if (notes.Count > 0)
            {
                message.Add(string.Empty);
                message.Add("Some sections were unavailable:");
                message.AddRange(notes);
            }

            message.Add(string.Empty);
            message.Add("Open the containing folder?");
            var answer = MessageBox.Show(this, string.Join(Environment.NewLine, message),
                "Case file collected", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer == DialogResult.Yes)
            {
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{dialog.FileName}\"")
                    {
                        UseShellExecute = true,
                    });
                }
                catch
                {
                    // The file is saved; failing to open Explorer is not worth an error dialog.
                }
            }
        }, "Case file failed", "The case file could not be collected or saved.");
    }

    private string BuildCaseFile(Dictionary<string, string> computer, ConfigMgrClientInfo? client,
        IReadOnlyList<ClientHealthEntry> health, IReadOnlyList<ClientLogExcerpt> excerpts,
        IReadOnlyList<InstalledSoftwareItem> software, IReadOnlyList<string> notes,
        string directoryServer, string target)
    {
        var builder = new List<string>();
        void Line(string text = "") => builder.Add(text);
        void Section(string title)
        {
            Line();
            Line(title);
            Line(new string('=', title.Length));
        }

        Line("CS LITTLE HELPER - CASE FILE");
        Line(new string('=', 29));
        Line(FormatCaseFileField("Generated", $"{DateTime.Now:yyyy-MM-dd HH:mm} (local)"));
        Line(FormatCaseFileField("Tool version", ToolVersion()));
        Line(FormatCaseFileField("Operator", $"{Environment.UserDomainName}\\{Environment.UserName}"));
        Line(FormatCaseFileField("Computer", $"{_currentComputerName} ({target})"));
        Line(FormatCaseFileField("Directory", directoryServer));
        Line(FormatCaseFileField(
            "ConfigMgr via",
            $"{_clientCenterConnection.Description}, port {_clientCenterConnection.Port}, " +
            $"{(_clientCenterConnection.UseSsl ? "HTTPS" : "HTTP")}"));
        Line(FormatCaseFileField("Software rows", software.Count.ToString(CultureInfo.InvariantCulture)));

        Section("DIRECTORY (ACTIVE DIRECTORY)");
        foreach (var field in (string[])["Computer name", "Account", "DNS name", "Description",
                     "Operating system", "OS version", "Enabled", "Managed by", "Last sign-in",
                     "Created", "Modified", "Direct groups"])
        {
            Line(FormatCaseFileField(field, computer.GetValueOrDefault(field, "—")));
        }

        Section("CONFIGURATION MANAGER CLIENT");
        if (client is null)
        {
            Line("Unavailable - see the notes at the end of this file.");
        }
        else
        {
            Line(FormatCaseFileField("Computer", client.ComputerName));
            Line(FormatCaseFileField("CcmExec service", client.ServiceState));
            Line(FormatCaseFileField("Service start mode", client.ServiceStartMode));
            Line(FormatCaseFileField("Client version", client.ClientVersion));
            Line(FormatCaseFileField("Assigned site", client.AssignedSite));
            Line(FormatCaseFileField("Automatic site assignment", client.AutomaticSiteAssignment));
            Line(FormatCaseFileField("Query result", client.StatusDetails));
        }

        Section("CLIENT HEALTH (READ-ONLY)");
        if (health.Count == 0)
        {
            Line("No health details were collected.");
        }
        else
        {
            foreach (var entry in health)
            {
                Line(FormatCaseFileField(entry.Field, entry.Value));
            }
        }

        Section("CLIENT LOG EXCERPTS (ERRORS AND WARNINGS)");
        if (excerpts.Count == 0)
        {
            Line("No error or warning lines were found in the checked client logs.");
        }
        else
        {
            Line("The last 200 lines of each checked log were searched for error and warning text.");
            foreach (var excerpt in excerpts)
            {
                Line();
                Line($"{excerpt.LogName} ({excerpt.Lines.Count} matching line(s))");
                foreach (var line in excerpt.Lines)
                {
                    Line($"  {line}");
                }
            }
        }

        Section($"INSTALLED SOFTWARE (MACHINE-WIDE) - {software.Count} entries");
        if (software.Count == 0)
        {
            Line("No machine-wide entries were returned.");
        }
        else
        {
            Line($"{"Program",-44} {"Version",-18} {"Publisher",-30} {"Installed",-12} Architecture");
            foreach (var item in software)
            {
                Line($"{item.Name,-44} {item.Version,-18} {item.Publisher,-30} {item.InstallDate,-12} {item.Architecture}");
            }
        }

        Section("NOTES");
        if (notes.Count == 0)
        {
            Line("All requested sections were collected.");
        }
        else
        {
            foreach (var note in notes)
            {
                Line($"- {note}");
            }
        }

        Line();
        Line("Collected with read-only queries by CS Little Helper. Directory data and log lines may");
        Line("contain user names and device details; store and share this file under the support-case rules.");

        return string.Join(Environment.NewLine, builder) + Environment.NewLine;
    }

    private static string FormatCaseFileField(string label, string value)
    {
        var normalized = (value ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd();
        if (normalized.Length == 0)
        {
            normalized = "—";
        }

        var lines = normalized.Split('\n');
        var first = $"{label,-24} : {lines[0]}";
        if (lines.Length == 1)
        {
            return first;
        }

        return string.Join(
            Environment.NewLine,
            new[] { first }.Concat(lines.Skip(1).Select(extra => $"{new string(' ', 27)}{extra}")));
    }

    private static string BuildSoftwareCsv(IReadOnlyList<InstalledSoftwareItem> software)
    {
        var lines = new List<string> { "Name,Version,Publisher,InstallDate,Architecture" };
        lines.AddRange(software.Select(item => string.Join(
            ",",
            CsvField(item.Name), CsvField(item.Version), CsvField(item.Publisher),
            CsvField(item.InstallDate), CsvField(item.Architecture))));
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static string CsvField(string value) => $"\"{value.Replace("\"", "\"\"")}\"";

    private static string ToolVersion()
    {
        try
        {
            return Environment.ProcessPath is { } path
                ? FileVersionInfo.GetVersionInfo(path).ProductVersion ?? "unknown"
                : "unknown";
        }
        catch
        {
            return "unknown";
        }
    }

    private enum SearchKind { User, Computer }

    private enum AlertLevel { Clear, Information, Warning, Critical }

    private sealed record DirectoryAlert(AlertLevel Level, string Message);

    private sealed record CompareRow(string Field, string First, string Second);
}
