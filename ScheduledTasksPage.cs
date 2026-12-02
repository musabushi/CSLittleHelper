using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Scheduled Tasks page.
/// </summary>
internal sealed class ScheduledTasksPage : Panel
{
    private readonly Func<ScheduledTasksService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;

    private readonly ModernButton _loadTasksButton = new() { Text = "Load Tasks", Kind = ButtonKind.Primary, Glyph = "\uE72C", Width = 110, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadCcmTasksButton = new() { Text = "CCM Tasks", Glyph = "\uE72C", Width = 110, Height = Theme.ButtonHeight };
    private readonly ModernButton _refreshButton = new() { Text = "Refresh", Glyph = "\uE72C", Width = 90, Height = Theme.ButtonHeight };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Click Load Tasks or CCM Tasks to view scheduled tasks.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private CancellationTokenSource? _cts;

    public ScheduledTasksPage(Func<ScheduledTasksService?> getService, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> initializeServices)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;
        _initializeServices = initializeServices;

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
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Top toolbar
        var toolbarCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 10, 16, 10) };
        var toolbarLayout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(0) };

        _loadTasksButton.Click += async (_, _) => await LoadTasksAsync();
        _loadCcmTasksButton.Click += async (_, _) => await LoadCcmTasksAsync();
        _refreshButton.Click += async (_, _) => await LoadTasksAsync();

        toolbarLayout.Controls.AddRange([_loadTasksButton, _loadCcmTasksButton, _refreshButton]);
        toolbarCard.Controls.Add(toolbarLayout);
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "TaskName", HeaderText = "Task Name", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "TaskPath", HeaderText = "Path", FillWeight = 25, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "State", HeaderText = "State", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "NextRunTime", HeaderText = "Next Run", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastRunTime", HeaderText = "Last Run", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastTaskResult", HeaderText = "Last Result", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Author", HeaderText = "Author", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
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

    private async Task LoadTasksAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading scheduled tasks...");
        _loadTasksButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var tasks = await service.GetTasksAsync(ct: ct);

            _grid.Rows.Clear();
            foreach (var task in tasks.OrderBy(t => t.TaskPath).ThenBy(t => t.TaskName))
            {
                var stateColor = task.State switch
                {
                    "Ready" => Theme.Success,
                    "Running" => Theme.Accent,
                    "Disabled" => Theme.TextMuted,
                    _ => Theme.Text,
                };
                var nextRun = task.NextRunTime?.ToString("yyyy-MM-dd HH:mm") ?? "N/A";
                var lastRun = task.LastRunTime?.ToString("yyyy-MM-dd HH:mm") ?? "N/A";
                var rowIndex = _grid.Rows.Add(task.TaskName, task.TaskPath, task.State, nextRun, lastRun, task.LastRunResult, task.Actions);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = stateColor;
            }

            _statusLabel.Text = $"{tasks.Count} tasks loaded.";
            _setStatus($"Loaded {tasks.Count} scheduled tasks.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load tasks: {ex.Message}");
        }
        finally
        {
            _loadTasksButton.Enabled = true;
        }
    }

    private async Task LoadCcmTasksAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading CCM tasks...");
        _loadCcmTasksButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var tasks = await service.GetCcmTasksAsync(ct);

            _grid.Rows.Clear();
            foreach (var task in tasks.OrderBy(t => t.TaskPath).ThenBy(t => t.TaskName))
            {
                var stateColor = task.State switch
                {
                    "Ready" => Theme.Success,
                    "Running" => Theme.Accent,
                    "Disabled" => Theme.TextMuted,
                    _ => Theme.Text,
                };
                var nextRun = task.NextRunTime?.ToString("yyyy-MM-dd HH:mm") ?? "N/A";
                var lastRun = task.LastRunTime?.ToString("yyyy-MM-dd HH:mm") ?? "N/A";
                var rowIndex = _grid.Rows.Add(task.TaskName, task.TaskPath, task.State, nextRun, lastRun, task.LastRunResult, task.Actions);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = stateColor;
            }

            _statusLabel.Text = $"{tasks.Count} CCM tasks loaded.";
            _setStatus($"Loaded {tasks.Count} CCM scheduled tasks.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load CCM tasks: {ex.Message}");
        }
        finally
        {
            _loadCcmTasksButton.Enabled = true;
        }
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