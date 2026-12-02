using System.Drawing;
using Microsoft.Extensions.DependencyInjection;
using System.Windows.Forms;
using CSLittleHelper.Services;

namespace CSLittleHelper;

/// <summary>
/// ServiceNow page - create incident tickets and view your own tickets
/// directly from the left navigation.
/// </summary>
internal sealed class ServiceNowPage : Panel
{
    private readonly IServiceProvider _serviceProvider;
    private readonly AuditService _auditService;
    private readonly Action<string> _setStatus;

    // Create ticket form
    private TextBox _summaryBox = null!;
    private TextBox _descriptionBox = null!;
    private TextBox _callerBox = null!;
    private TextBox _computerBox = null!;
    private ComboBox _categoryBox = null!;
    private ModernButton _createButton = null!;

    // My tickets grid
    private DataGridView _ticketsGrid = null!;
    private Button _loadTicketsButton = null!;
    private Label _ticketsStatusLabel = null!;

    private Label _statusLabel = null!;

    public ServiceNowPage(IServiceProvider serviceProvider, AuditService auditService, Action<string> setStatus)
    {
        _serviceProvider = serviceProvider;
        _auditService = auditService;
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
            RowCount = 5,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));      // header
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 260));     // create form
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));      // load tickets bar
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));      // tickets grid
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));      // status

        // Header card
        var headerCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(Theme.SpacingLg), Margin = new Padding(Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl, 0) };
        var headerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
        };
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));

        var title = new Label
        {
            Text = "ServiceNow",
            Dock = DockStyle.Fill,
            Font = Theme.TitleMedium,
            ForeColor = Theme.Text,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        var subtitle = new Label
        {
            Text = "Create incident tickets and view your own tickets.",
            Dock = DockStyle.Fill,
            Font = Theme.Small,
            ForeColor = Theme.TextMuted,
            TextAlign = ContentAlignment.TopLeft,
        };

        headerLayout.Controls.Add(title, 0, 0);
        headerLayout.Controls.Add(subtitle, 0, 1);
        headerCard.Controls.Add(headerLayout);
        mainLayout.Controls.Add(headerCard, 0, 0);

        // Create ticket form card
        var formCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(Theme.SpacingLg), Margin = new Padding(Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl) };
        var formLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            BackColor = Color.Transparent,
            Padding = new Padding(0),
        };
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var summaryLabel = new Label { Text = "Summary", Dock = DockStyle.Fill, ForeColor = Theme.TextSecondary, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft };
        _summaryBox = new TextBox { Dock = DockStyle.Fill, Font = Theme.BodyMedium, BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
        formLayout.Controls.Add(summaryLabel, 0, 0);
        formLayout.Controls.Add(_summaryBox, 1, 0);

        var descLabel = new Label { Text = "Description", Dock = DockStyle.Fill, ForeColor = Theme.TextSecondary, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft };
        _descriptionBox = new TextBox { Dock = DockStyle.Fill, Font = Theme.BodyMedium, BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
        formLayout.Controls.Add(descLabel, 0, 1);
        formLayout.Controls.Add(_descriptionBox, 1, 1);

        var callerLabel = new Label { Text = "Caller", Dock = DockStyle.Fill, ForeColor = Theme.TextSecondary, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft };
        _callerBox = new TextBox { Dock = DockStyle.Fill, Font = Theme.BodyMedium, BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
        formLayout.Controls.Add(callerLabel, 0, 2);
        formLayout.Controls.Add(_callerBox, 1, 2);

        var computerLabel = new Label { Text = "Computer", Dock = DockStyle.Fill, ForeColor = Theme.TextSecondary, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft };
        _computerBox = new TextBox { Dock = DockStyle.Fill, Font = Theme.BodyMedium, BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
        formLayout.Controls.Add(computerLabel, 0, 3);
        formLayout.Controls.Add(_computerBox, 1, 3);

        var catLabel = new Label { Text = "Category", Dock = DockStyle.Fill, ForeColor = Theme.TextSecondary, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft };
        _categoryBox = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = Theme.BodyMedium,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat,
        };
        _categoryBox.Items.AddRange(new[] { "Software", "Hardware", "Network", "Access", "Security", "Other" });
        _categoryBox.SelectedIndex = 0;
        formLayout.Controls.Add(catLabel, 0, 4);
        formLayout.Controls.Add(_categoryBox, 1, 4);

        _createButton = new ModernButton { Text = "Create ticket", Kind = ButtonKind.Primary, Glyph = Theme.GlyphDocument, Width = 140, Height = Theme.ButtonHeight };
        _createButton.Click += async (_, _) => await CreateTicketAsync();
        formLayout.Controls.Add(_createButton, 0, 5);
        formLayout.SetColumnSpan(_createButton, 2);

        formCard.Controls.Add(formLayout);
        mainLayout.Controls.Add(formCard, 0, 1);

        // Load tickets bar
        var loadBar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(Theme.SpacingXl, 6, Theme.SpacingXl, 0) };
        var loadLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
        };
        loadLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        loadLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        loadLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _loadTicketsButton = new Button
        {
            Text = "Load my tickets",
            Width = 130,
            Height = 32,
            Font = Theme.BodyMedium,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat,
        };
        _loadTicketsButton.FlatAppearance.BorderColor = Theme.BorderStrong;
        _loadTicketsButton.Click += async (_, _) => await LoadMyTicketsAsync();

        var loadHint = new Label
        {
            Text = "Loads tickets where you are the caller.",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextMuted,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft,
        };

        loadLayout.Controls.Add(_loadTicketsButton, 0, 0);
        loadLayout.Controls.Add(loadHint, 1, 0);
        loadBar.Controls.Add(loadLayout);
        mainLayout.Controls.Add(loadBar, 0, 2);

        // Tickets grid card
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(Theme.SpacingLg), Margin = new Padding(Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl) };
        var gridLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Padding = new Padding(0),
        };
        gridLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        gridLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

        _ticketsGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            ReadOnly = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            BackgroundColor = Theme.Surface,
            BorderStyle = BorderStyle.None,
            Font = Theme.Body,
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.SurfaceAlt,
                ForeColor = Theme.TextSecondary,
                Font = Theme.CaptionStrong,
            },
            DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                SelectionBackColor = Theme.Selection,
                SelectionForeColor = Theme.Text,
            },
            RowHeadersVisible = false,
            AllowUserToResizeRows = false,
        };
        _ticketsGrid.Columns.Add("Number", "Ticket");
        _ticketsGrid.Columns.Add("ShortDescription", "Summary");
        _ticketsGrid.Columns.Add("State", "State");
        _ticketsGrid.Columns.Add("OpenedBy", "Opened by");
        _ticketsGrid.Columns.Add("OpenedAt", "Opened");

        gridLayout.Controls.Add(_ticketsGrid, 0, 0);

        _ticketsStatusLabel = new Label { Text = "No tickets loaded.", Dock = DockStyle.Fill, ForeColor = Theme.TextMuted, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft };
        gridLayout.Controls.Add(_ticketsStatusLabel, 0, 1);

        gridCard.Controls.Add(gridLayout);
        mainLayout.Controls.Add(gridCard, 0, 3);

        // Status bar
        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(Theme.SpacingXl, 4, Theme.SpacingXl, 0) };
        _statusLabel = new Label { Text = "Fill in the fields and click Create ticket.", Dock = DockStyle.Fill, ForeColor = Theme.TextMuted, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft };
        statusPanel.Controls.Add(_statusLabel);
        mainLayout.Controls.Add(statusPanel, 0, 4);

        Controls.Add(mainLayout);
    }

    private async Task CreateTicketAsync()
    {
        try
        {
            var client = _serviceProvider.GetRequiredService<IServiceNowClient>();
            var incident = new ServiceNowIncident(
                ShortDescription: $"[CS Little Helper] {_summaryBox.Text.Trim()}",
                Description: _descriptionBox.Text.Trim(),
                CallerId: _callerBox.Text.Trim(),
                ConfigurationItem: _computerBox.Text.Trim(),
                Category: _categoryBox.SelectedItem?.ToString(),
                Comments: "Created automatically from CS Little Helper ServiceNow page."
            );

            var record = await client.CreateIncidentAsync(incident);

            _auditService.Record(
                action: "ServiceNowIncidentCreated",
                targetAccount: _callerBox.Text.Trim(),
                targetDn: _computerBox.Text.Trim(),
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"ServiceNow ticket {record.Number} ({record.SysId}) from ServiceNow page");

            _setStatus($"ServiceNow ticket {record.Number} created.");
            MessageBox.Show(this, $"Ticket {record.Number} created successfully.", "ServiceNow", MessageBoxButtons.OK, MessageBoxIcon.Information);

            ClearForm();
        }
        catch (Exception ex)
        {
            _auditService.Record(
                action: "ServiceNowIncidentCreationFailed",
                targetAccount: _callerBox.Text.Trim(),
                targetDn: _computerBox.Text.Trim(),
                performedBy: Environment.UserName,
                fromMachine: Environment.MachineName,
                details: $"Failed ({ex.GetType().Name}) from ServiceNow page");
            _setStatus($"ServiceNow error: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Failed to create ticket", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ClearForm()
    {
        _summaryBox.Clear();
        _descriptionBox.Clear();
        _callerBox.Clear();
        _computerBox.Clear();
        _categoryBox.SelectedIndex = 0;
    }

    private async Task LoadMyTicketsAsync()
    {
        try
        {
            _loadTicketsButton.Enabled = false;
            _ticketsStatusLabel.Text = "Loading tickets...";

            var client = _serviceProvider.GetRequiredService<IServiceNowClient>();

            // Query tickets where the logged-in user is the caller
            var caller = _callerBox.Text.Trim();
            if (string.IsNullOrEmpty(caller))
            {
                // Fall back to the login email if caller field is empty
                caller = Environment.UserName + "@scania.com";
            }

            var query = $"caller_id={caller}^ORDERBYDESCopened_at";
            var tickets = await client.SearchIncidentsAsync(query, limit: 50);

            _ticketsGrid.Rows.Clear();
            foreach (var t in tickets)
            {
                _ticketsGrid.Rows.Add(t.Number, t.ShortDescription, t.State, t.CallerId ?? string.Empty, t.OpenedAt ?? string.Empty);
            }

            _ticketsStatusLabel.Text = tickets.Count == 0
                ? "No tickets found for this caller."
                : $"Loaded {tickets.Count} ticket(s).";
            _setStatus($"Loaded {tickets.Count} ServiceNow ticket(s).");
        }
        catch (Exception ex)
        {
            _ticketsStatusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"ServiceNow error: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Failed to load tickets", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _loadTicketsButton.Enabled = true;
        }
    }
}
