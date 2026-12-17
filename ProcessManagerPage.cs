using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Process Manager page.
/// </summary>
internal sealed class ProcessManagerPage : Panel
{
    private readonly Func<ProcessManagerService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;
    private readonly AuditService _auditService;

    private readonly TextBox _filterInput = new() { PlaceholderText = "Filter by name...", Width = 250 };
    private readonly ModernButton _loadProcessesButton = new() { Text = "Load Processes", Kind = ButtonKind.Primary, Glyph = "\uE72C", Width = 130, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadCcmButton = new() { Text = "CCM Processes", Glyph = "\uE72C", Width = 130, Height = Theme.ButtonHeight };
    private readonly ModernButton _refreshButton = new() { Text = "Refresh", Glyph = "\uE72C", Width = 90, Height = Theme.ButtonHeight };
    private readonly ModernButton _killButton = new() { Text = "Kill Process", Kind = ButtonKind.Danger, Glyph = "\uE711", Width = 120, Height = Theme.ButtonHeight };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Click Load Processes to view running processes.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private CancellationTokenSource? _cts;

    public ProcessManagerPage(
        Func<ProcessManagerService?> getService,
        Func<string?> getCurrentComputer,
        Action<string> setStatus,
        Func<Task> initializeServices,
        AuditService auditService)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;
        _initializeServices = initializeServices;
        _auditService = auditService;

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

        var filterLabel = new Label { Text = "Filter:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 6, 8, 0), AutoSize = true };
        _filterInput.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true;
                _ = LoadProcessesAsync(); } };
        _loadProcessesButton.Click += async (_, _) => await LoadProcessesAsync();
        _loadCcmButton.Click += async (_, _) => await LoadCcmProcessesAsync();
        _refreshButton.Click += async (_, _) => await LoadProcessesAsync();
        _killButton.Click += async (_, _) => await KillSelectedProcessAsync();

        toolbarLayout.Controls.AddRange([filterLabel, _filterInput, _loadProcessesButton, _loadCcmButton, _refreshButton, _killButton]);
        toolbarCard.Controls.Add(toolbarLayout);
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ProcessName", HeaderText = "Process Name", FillWeight = 25, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "PID", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Font = Theme.Mono } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "CPU", HeaderText = "CPU %", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Font = Theme.Mono } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "WorkingSet", HeaderText = "Working Set", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Font = Theme.Mono } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "VirtualMemory", HeaderText = "Virtual Memory", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Font = Theme.Mono } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "StartTime", HeaderText = "Start Time", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Responding", HeaderText = "Responding", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "MainWindowTitle", HeaderText = "Window Title", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SessionId", HeaderText = "Session", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Font = Theme.Mono } });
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

    private async Task LoadProcessesAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        var filter = _filterInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(filter))
        {
            filter = null;
        }

        _setStatus("Loading processes...");
        _loadProcessesButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var processes = await service.GetProcessesAsync(filter, ct);

            _grid.Rows.Clear();
            foreach (var proc in processes.OrderBy(p => p.ProcessName).ThenBy(p => p.Id))
            {
                var respondingColor = proc.Responding ? Theme.Success : Theme.Danger;
                var rowIndex = _grid.Rows.Add(proc.ProcessName, proc.Id, proc.CPU.ToString("F1"), FormatBytes(proc.WorkingSet), FormatBytes(proc.VirtualMemory), proc.StartTime.ToString("yyyy-MM-dd HH:mm"), proc.Responding ? "Yes" : "No", proc.MainWindowTitle, proc.SessionId);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = Theme.Text;
                _grid.Rows[rowIndex].Cells[6].Style.ForeColor = respondingColor;
            }

            _statusLabel.Text = $"{processes.Count} processes loaded.";
            _setStatus($"Loaded {processes.Count} processes.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load processes: {ex.Message}");
        }
        finally
        {
            _loadProcessesButton.Enabled = true;
        }
    }

    private async Task LoadCcmProcessesAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading CCM processes...");
        _loadCcmButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var processes = await service.GetCcmProcessesAsync(ct);

            _grid.Rows.Clear();
            foreach (var proc in processes.OrderBy(p => p.ProcessName).ThenBy(p => p.Id))
            {
                var respondingColor = proc.Responding ? Theme.Success : Theme.Danger;
                var rowIndex = _grid.Rows.Add(proc.ProcessName, proc.Id, proc.CPU.ToString("F1"), FormatBytes(proc.WorkingSet), FormatBytes(proc.VirtualMemory), proc.StartTime.ToString("yyyy-MM-dd HH:mm"), proc.Responding ? "Yes" : "No", proc.MainWindowTitle, proc.SessionId);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = Theme.Text;
                _grid.Rows[rowIndex].Cells[6].Style.ForeColor = respondingColor;
            }

            _statusLabel.Text = $"{processes.Count} CCM processes loaded.";
            _setStatus($"Loaded {processes.Count} CCM processes.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load CCM processes: {ex.Message}");
        }
        finally
        {
            _loadCcmButton.Enabled = true;
        }
    }

    private async Task KillSelectedProcessAsync()
    {
        if (_grid.CurrentRow is null || _grid.CurrentRow.IsNewRow)
        {
            _setStatus("Please select a process to kill.");
            return;
        }

        var pid = (int)(_grid.CurrentRow.Cells["Id"].Value ?? 0);
        var name = _grid.CurrentRow.Cells["ProcessName"].Value?.ToString() ?? string.Empty;

        var confirm = MessageBox.Show($"Kill process '{name}' (PID: {pid})?\nThis action cannot be undone.", "Confirm Kill Process", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus($"Killing process {name} (PID: {pid})...");
        _killButton.Enabled = false;

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var success = await service.KillProcessAsync(pid, ct);
            var computer = _getCurrentComputer() ?? string.Empty;
            if (success)
            {
                _auditService.Record(
                    "Process kill",
                    computer,
                    $"PID {pid}",
                    Environment.UserName,
                    Environment.MachineName,
                    $"Process {name} (PID {pid}) was terminated on {computer}.");
                _setStatus($"Process {name} (PID: {pid}) killed successfully.");
                _ = LoadProcessesAsync(); // Refresh
            }
            else
            {
                _auditService.Record(
                    "Process kill failed",
                    computer,
                    $"PID {pid}",
                    Environment.UserName,
                    Environment.MachineName,
                    $"Process {name} (PID {pid}) could not be terminated on {computer}.");
                _setStatus($"Failed to kill process {name} (PID: {pid}).");
            }
        }
        catch (OperationCanceledException)
        {
            _setStatus("Kill cancelled.");
        }
        catch (Exception ex)
        {
            _setStatus($"Failed to kill process: {ex.Message}");
        }
        finally
        {
            _killButton.Enabled = true;
        }
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double size = bytes;
        int unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return $"{size:F1} {units[unit]}";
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
