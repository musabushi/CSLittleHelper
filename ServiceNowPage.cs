using System.Drawing;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using System.Windows.Forms;
using CSLittleHelper.Services;
using Serilog;

namespace CSLittleHelper;

/// <summary>
/// ServiceNow page - create incident tickets and view your own tickets
/// directly from the left navigation. Grid columns match the ServiceNow
/// incident list: Number, Opened, Priority, Configuration item, Short
/// description, Assigned to, State, Caller.
/// </summary>
internal sealed class ServiceNowPage : Panel
{
    private readonly IServiceProvider _serviceProvider;
    private readonly AuditService _auditService;
    private readonly ServiceNowSettings _settings;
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
    private TextBox _searchBox = null!;
    private Button _loadTicketsButton = null!;
    private Label _ticketsStatusLabel = null!;

    private Label _statusLabel = null!;

    // UI layout constants
    private const int HeaderHeight = 50;
    private const int FormHeight = 260;
    private const int LoadBarHeight = 50;
    private const int StatusBarHeight = 30;
    private const int LabelColumnWidth = 150;
    private const int SearchBoxWidth = 200;
    private const int CreateButtonWidth = 140;
    private const int LoadButtonWidth = 130;

    public ServiceNowPage(IServiceProvider serviceProvider, AuditService auditService, ServiceNowSettings settings, Action<string> setStatus)
    {
        _serviceProvider = serviceProvider;
        _auditService = auditService;
        _settings = settings;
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
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, HeaderHeight));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, FormHeight));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, LoadBarHeight));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, StatusBarHeight));

        mainLayout.Controls.Add(BuildHeaderCard(), 0, 0);
        mainLayout.Controls.Add(BuildCreateFormCard(), 0, 1);
        mainLayout.Controls.Add(BuildLoadBar(), 0, 2);
        mainLayout.Controls.Add(BuildGridCard(), 0, 3);
        mainLayout.Controls.Add(BuildStatusBar(), 0, 4);

        Controls.Add(mainLayout);
    }

    private CardPanel BuildHeaderCard()
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(Theme.SpacingLg),
            Margin = new Padding(Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl, 0)
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));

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

        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(subtitle, 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    private CardPanel BuildCreateFormCard()
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(Theme.SpacingLg),
            Margin = new Padding(Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl)
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            BackColor = Color.Transparent,
            Padding = new Padding(0),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColumnWidth));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var summaryLabel = new Label
        {
            Text = "Summary",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _summaryBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = Theme.BodyMedium,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
        layout.Controls.Add(summaryLabel, 0, 0);
        layout.Controls.Add(_summaryBox, 1, 0);

        var descLabel = new Label
        {
            Text = "Description",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _descriptionBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = Theme.BodyMedium,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
        layout.Controls.Add(descLabel, 0, 1);
        layout.Controls.Add(_descriptionBox, 1, 1);

        var callerLabel = new Label
        {
            Text = "Caller",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _callerBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = Theme.BodyMedium,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
        layout.Controls.Add(callerLabel, 0, 2);
        layout.Controls.Add(_callerBox, 1, 2);

        var computerLabel = new Label
        {
            Text = "Configuration Item",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _computerBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = Theme.BodyMedium,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
        layout.Controls.Add(computerLabel, 0, 3);
        layout.Controls.Add(_computerBox, 1, 3);

        var catLabel = new Label
        {
            Text = "Category",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft
        };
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
        layout.Controls.Add(catLabel, 0, 4);
        layout.Controls.Add(_categoryBox, 1, 4);

        _createButton = new ModernButton
        {
            Text = "Create ticket",
            Kind = ButtonKind.Primary,
            Glyph = Theme.GlyphDocument,
            Width = CreateButtonWidth,
            Height = Theme.ButtonHeight
        };
        _createButton.Click += async (_, _) => await CreateTicketAsync();
        layout.Controls.Add(_createButton, 0, 5);
        layout.SetColumnSpan(_createButton, 2);

        card.Controls.Add(layout);
        return card;
    }

    private Panel BuildLoadBar()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Page,
            Padding = new Padding(Theme.SpacingXl, 6, Theme.SpacingXl, 0)
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var searchLabel = new Label
        {
            Text = "Search caller or CI:",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _searchBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = Theme.BodyMedium,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Width = SearchBoxWidth
        };
        _loadTicketsButton = new Button
        {
            Text = "Load my tickets",
            Width = LoadButtonWidth,
            Height = 32,
            Font = Theme.BodyMedium,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat,
        };
        _loadTicketsButton.FlatAppearance.BorderColor = Theme.BorderStrong;
        _loadTicketsButton.Click += async (_, _) => await LoadMyTicketsAsync();

        layout.Controls.Add(searchLabel, 0, 0);
        layout.Controls.Add(_searchBox, 1, 0);
        layout.Controls.Add(_loadTicketsButton, 2, 0);
        panel.Controls.Add(layout);
        return panel;
    }

    private CardPanel BuildGridCard()
    {
        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(Theme.SpacingLg),
            Margin = new Padding(Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl, Theme.SpacingXl)
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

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
        _ticketsGrid.Columns.Add("Number", "Number");
        _ticketsGrid.Columns.Add("Opened", "Opened");
        _ticketsGrid.Columns.Add("Priority", "Priority");
        _ticketsGrid.Columns.Add("ConfigurationItem", "Configuration item");
        _ticketsGrid.Columns.Add("ShortDescription", "Short description");
        _ticketsGrid.Columns.Add("AssignedTo", "Assigned to");
        _ticketsGrid.Columns.Add("State", "State");
        _ticketsGrid.Columns.Add("CallerId", "Caller");

        layout.Controls.Add(_ticketsGrid, 0, 0);

        _ticketsStatusLabel = new Label
        {
            Text = "No tickets loaded.",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextMuted,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(_ticketsStatusLabel, 0, 1);

        card.Controls.Add(layout);
        return card;
    }

    private Panel BuildStatusBar()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Page,
            Padding = new Padding(Theme.SpacingXl, 4, Theme.SpacingXl, 0)
        };
        _statusLabel = new Label
        {
            Text = "Fill in the fields and click Create ticket.",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextMuted,
            Font = Theme.Small,
            TextAlign = ContentAlignment.MiddleLeft
        };
        panel.Controls.Add(_statusLabel);
        return panel;
    }

    /// <summary>
    /// Escapes ServiceNow query special characters so user-supplied input
    /// cannot inject unexpected query logic (e.g. caller_id=admin^ORactive=true).
    /// </summary>
    private static string EscapeServiceNowQuery(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;

        return value
            .Replace("^", "\\^")
            .Replace("=", "\\=")
            .Replace("(", "\\(")
            .Replace(")", "\\)")
            .Replace("<", "\\<")
            .Replace(">", "\\>")
            .Replace("!", "\\!");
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
        catch (HttpRequestException ex)
        {
            _setStatus("ServiceNow error: Unable to connect to the server.");
            LogHelper.Error(ex, "ServiceNow request failed");
            MessageBox.Show(this, "Unable to connect to ServiceNow. Please check your network and SSO settings.",
                "ServiceNow", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (JsonException ex)
        {
            _setStatus("ServiceNow error: Invalid response from server.");
            LogHelper.Error(ex, "ServiceNow response parsing failed");
            MessageBox.Show(this, "Received an invalid response from ServiceNow.",
                "ServiceNow", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            _setStatus("ServiceNow error: An unexpected error occurred.");
            LogHelper.Error(ex, "Unexpected ServiceNow error");
            MessageBox.Show(this, "An unexpected error occurred. Please contact support.",
                "ServiceNow", MessageBoxButtons.OK, MessageBoxIcon.Error);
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

            var searchText = _searchBox.Text.Trim();
            string query;

            if (string.IsNullOrEmpty(searchText))
            {
                // Load tickets where the logged-in user is the caller
                searchText = Environment.UserName + _settings.DefaultCallerDomain;
                query = $"caller_id={ServiceNowClient.EscapeQueryValue(searchText)}^ORDERBYDESCopened_at";
            }
            else
            {
                // Search by caller or configuration item
                var escaped = ServiceNowClient.EscapeQueryValue(searchText);
                query = $"caller_id={escaped}^ORconfiguration_item={escaped}^ORDERBYDESCopened_at";
            }

            var tickets = await client.SearchIncidentsAsync(query, limit: 50);

            _ticketsGrid.Rows.Clear();
            foreach (var t in tickets)
            {
                _ticketsGrid.Rows.Add(
                    t.Number,
                    t.OpenedAt ?? string.Empty,
                    t.Priority ?? string.Empty,
                    t.ConfigurationItem ?? string.Empty,
                    t.ShortDescription ?? string.Empty,
                    t.AssignedTo ?? string.Empty,
                    t.State ?? string.Empty,
                    t.CallerId ?? string.Empty);
            }

            _ticketsStatusLabel.Text = tickets.Count == 0
                ? $"No tickets found for '{searchText}'."
                : $"Loaded {tickets.Count} ticket(s) for '{searchText}'.";
            _setStatus($"Loaded {tickets.Count} ServiceNow ticket(s).");
        }
        catch (HttpRequestException ex)
        {
            _ticketsStatusLabel.Text = "ServiceNow error: Unable to connect.";
            LogHelper.Error(ex, "ServiceNow request failed");
            MessageBox.Show(this, "Unable to connect to ServiceNow. Please check your network and SSO settings.",
                "ServiceNow", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (JsonException ex)
        {
            _ticketsStatusLabel.Text = "ServiceNow error: Invalid response.";
            LogHelper.Error(ex, "ServiceNow response parsing failed");
            MessageBox.Show(this, "Received an invalid response from ServiceNow.",
                "ServiceNow", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            _ticketsStatusLabel.Text = "ServiceNow error: An unexpected error occurred.";
            LogHelper.Error(ex, "Unexpected ServiceNow error");
            MessageBox.Show(this, "An unexpected error occurred. Please contact support.",
                "ServiceNow", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _loadTicketsButton.Enabled = true;
        }
    }
}
