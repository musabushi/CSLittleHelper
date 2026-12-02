using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Event Log viewer page.
/// </summary>
internal sealed class EventLogPage : Panel
{
    private readonly Func<EventLogService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;

    private readonly ComboBox _logCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Width = 300 };
    private readonly NumericUpDown _maxEntries = new() { Minimum = 10, Maximum = 5000, Increment = 10, Value = 200, Width = 80 };
    private readonly ComboBox _levelCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly ModernButton _loadLogs = new() { Text = "Load logs", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 110, Height = Theme.ButtonHeight };
    private readonly ModernButton _refreshLogsButton = new() { Text = "Refresh list", Glyph = Theme.GlyphRefresh, Width = 110, Height = Theme.ButtonHeight };
    private readonly ModernButton _exportButton = new() { Text = "Export CSV", Glyph = Theme.GlyphSave, Width = 110, Height = Theme.ButtonHeight };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Select a log and click Load logs.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private CancellationTokenSource? _cts;

    public EventLogPage(Func<EventLogService?> getService, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> initializeServices)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;
        _initializeServices = initializeServices;

        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
        _ = LoadLogNamesAsync();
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
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Top toolbar
        var toolbarCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 12, 16, 12) };
        var toolbarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 8,
            RowCount = 1,
            BackColor = Theme.Surface,
        };
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70)); // Label
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40)); // Log combo
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90)); // Max entries label
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90)); // Max entries
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80)); // Level label
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150)); // Level combo
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60)); // Spacer
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 350)); // Buttons

        var logLabel = new Label { Text = "Event log:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 0, 8, 0) };
        _logCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        var maxLabel = new Label { Text = "Max entries:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 0, 8, 0) };
        _maxEntries.Minimum = 10;
        _maxEntries.Maximum = 5000;
        _maxEntries.Increment = 10;
        _maxEntries.Value = 200;
        var levelLabel = new Label { Text = "Level:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 0, 8, 0) };
        _levelCombo.Items.AddRange(new object[] { "All", "Critical", "Error", "Warning", "Information", "Verbose" });
        _levelCombo.SelectedIndex = 0;

        var buttonPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(0) };
        _loadLogs.Click += async (_, _) => await LoadLogsAsync();
        _refreshLogsButton.Click += async (_, _) => await LoadLogNamesAsync();
        _exportButton.Click += async (_, _) => await ExportCsvAsync();
        buttonPanel.Controls.AddRange([_loadLogs, _refreshLogsButton, _exportButton]);

        toolbarLayout.Controls.Add(logLabel, 0, 0);
        toolbarLayout.Controls.Add(_logCombo, 1, 0);
        toolbarLayout.Controls.Add(maxLabel, 2, 0);
        toolbarLayout.Controls.Add(_maxEntries, 3, 0);
        toolbarLayout.Controls.Add(levelLabel, 4, 0);
        toolbarLayout.Controls.Add(_levelCombo, 5, 0);
        toolbarLayout.Controls.Add(new Panel { Dock = DockStyle.Fill }, 6, 0);
        toolbarLayout.Controls.Add(buttonPanel, 7, 0);

        toolbarCard.Controls.Add(toolbarLayout);
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "TimeCreated", HeaderText = "Time", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Font = Theme.Mono } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Level", HeaderText = "Level", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Source", HeaderText = "Source", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "EventId", HeaderText = "Event ID", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Message", HeaderText = "Message", FillWeight = 46, SortMode = DataGridViewColumnSortMode.Automatic });
        gridCard.Controls.Add(_grid);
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

    private async Task LoadLogNamesAsync()
    {
        _setStatus("Loading event log names...");
        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var names = await service.GetLogNamesAsync();
            var current = _logCombo.SelectedItem?.ToString();
            _logCombo.BeginUpdate();
            _logCombo.Items.Clear();
            foreach (var name in names.OrderBy(n => n))
            {
                _logCombo.Items.Add(name);
            }

            if (!string.IsNullOrEmpty(current) && _logCombo.Items.Contains(current))
            {
                _logCombo.SelectedItem = current;
            }
            else if (_logCombo.Items.Count > 0)
            {
                _logCombo.SelectedIndex = 0;
            }

            _logCombo.EndUpdate();
            _setStatus($"Loaded {names.Count} event logs.");
        }
        catch (Exception ex)
        {
            _setStatus($"Failed to load log names: {ex.Message}");
        }
    }

    private async Task LoadLogsAsync()
    {
        if (_logCombo.SelectedItem is not string logName)
        {
            _setStatus("Please select an event log first.");
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus($"Loading {logName}...");
        _loadLogs.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var level = _levelCombo.SelectedIndex > 0 ? _levelCombo.SelectedItem?.ToString() : null;
            var entries = await service.GetLogsAsync(logName, (int)_maxEntries.Value, level, ct: ct);

            _grid.Rows.Clear();
            foreach (var entry in entries)
            {
                var levelColor = entry.Level switch
                {
                    "Critical" => Theme.Danger,
                    "Error" => Theme.Danger,
                    "Warning" => Theme.Warning,
                    _ => Theme.Text,
                };
                var rowIndex = _grid.Rows.Add(entry.TimeCreated.ToString("yyyy-MM-dd HH:mm:ss"), entry.Level, entry.Source, entry.EventId, entry.Message);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = levelColor;
            }

            _statusLabel.Text = $"{entries.Count} entries loaded from {logName}.";
            _setStatus($"Loaded {entries.Count} entries from {logName}.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load logs: {ex.Message}");
        }
        finally
        {
            _loadLogs.Enabled = true;
        }
    }

    private async Task ExportCsvAsync()
    {
        if (_grid.Rows.Count == 0)
        {
            _setStatus("No data to export.");
            return;
        }

        try
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Time,Level,Source,EventId,Message");
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.IsNewRow)
                {
                    continue;
                }

                var values = row.Cells.Cast<DataGridViewCell>().Select(c => EscapeCsv(c.Value?.ToString() ?? string.Empty));
                sb.AppendLine(string.Join(",", values));
            }

            var path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"EventLog_{_logCombo.SelectedItem}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            await System.IO.File.WriteAllTextAsync(path, sb.ToString(), Encoding.UTF8);
            _setStatus($"Exported to {path}");
        }
        catch (Exception ex)
        {
            _setStatus($"Export failed: {ex.Message}");
        }
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(",") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r"))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }

        base.Dispose(disposing);
    }
}