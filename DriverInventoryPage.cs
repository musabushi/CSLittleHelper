using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Driver Inventory page.
/// </summary>
internal sealed class DriverInventoryPage : Panel
{
    private readonly Func<DriverInventoryService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;

    private readonly ModernButton _loadDriversButton = new() { Text = "Load Drivers", Kind = ButtonKind.Primary, Glyph = "\uE72C", Width = 130, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadUnsignedButton = new() { Text = "Unsigned Only", Glyph = "\uEA39", Width = 130, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadProblemsButton = new() { Text = "Problem Devices", Glyph = "\uE7BA", Width = 140, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadAllDevicesButton = new() { Text = "All Devices", Glyph = "\uE772", Width = 120, Height = Theme.ButtonHeight };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Select an option to view driver inventory.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private CancellationTokenSource? _cts;

    public DriverInventoryPage(Func<DriverInventoryService?> getService, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> initializeServices)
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

        _loadDriversButton.Click += async (_, _) => await LoadDriversAsync();
        _loadUnsignedButton.Click += async (_, _) => await LoadUnsignedAsync();
        _loadProblemsButton.Click += async (_, _) => await LoadProblemsAsync();
        _loadAllDevicesButton.Click += async (_, _) => await LoadAllDevicesAsync();

        toolbarLayout.Controls.AddRange([_loadDriversButton, _loadUnsignedButton, _loadProblemsButton, _loadAllDevicesButton]);
        toolbarCard.Controls.Add(toolbarLayout);
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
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

    private void ConfigureDriverColumns()
    {
        _grid.Columns.Clear();
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DeviceName", HeaderText = "Device Name", FillWeight = 22, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ClassGuid", HeaderText = "Class GUID", FillWeight = 16, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DriverVersion", HeaderText = "Version", FillWeight = 11, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DriverDate", HeaderText = "Date", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Manufacturer", HeaderText = "Manufacturer", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ProviderName", HeaderText = "Provider", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "InfName", HeaderText = "INF", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsSigned", HeaderText = "Signed", FillWeight = 7, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Signer", HeaderText = "Signer", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
    }

    private void ConfigureProblemColumns()
    {
        _grid.Columns.Clear();
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Device Name", FillWeight = 22, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DeviceID", HeaderText = "Device ID", FillWeight = 22, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Font = Theme.Mono } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ErrorCode", HeaderText = "Error", FillWeight = 7, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ErrorDescription", HeaderText = "Error Description", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Description", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Manufacturer", HeaderText = "Manufacturer", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ClassGuid", HeaderText = "Class GUID", FillWeight = 14, SortMode = DataGridViewColumnSortMode.Automatic });
    }

    private void ConfigureDeviceColumns()
    {
        _grid.Columns.Clear();
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Device Name", FillWeight = 22, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DeviceID", HeaderText = "Device ID", FillWeight = 22, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Font = Theme.Mono } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ErrorCode", HeaderText = "Error", FillWeight = 7, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Description", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Manufacturer", HeaderText = "Manufacturer", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ClassGuid", HeaderText = "Class GUID", FillWeight = 14, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Present", HeaderText = "Present", FillWeight = 6, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Service", HeaderText = "Service", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
    }

    private async Task LoadDriversAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading driver inventory...");
        _loadDriversButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var drivers = await service.GetDriversAsync(ct: ct);

            _grid.Rows.Clear();
            ConfigureDriverColumns();
            foreach (var driver in drivers.OrderBy(d => d.DeviceName))
            {
                var rowIndex = _grid.Rows.Add(driver.DeviceName, driver.ClassGuid, driver.DriverVersion, driver.DriverDate, driver.Manufacturer, driver.ProviderName, driver.InfName, driver.IsSigned ? "Yes" : "No", driver.Signer);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = driver.IsSigned ? Theme.Text : Theme.Danger;
            }

            var unsignedCount = drivers.Count(d => !d.IsSigned);
            _statusLabel.Text = $"{drivers.Count} drivers loaded ({unsignedCount} unsigned).";
            _setStatus($"Loaded {drivers.Count} drivers.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load drivers: {ex.Message}");
        }
        finally
        {
            _loadDriversButton.Enabled = true;
        }
    }

    private async Task LoadUnsignedAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading unsigned drivers...");
        _loadUnsignedButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var drivers = await service.GetDriversAsync(true, false, ct);

            _grid.Rows.Clear();
            ConfigureDriverColumns();
            foreach (var driver in drivers.OrderBy(d => d.DeviceName))
            {
                var rowIndex = _grid.Rows.Add(driver.DeviceName, driver.ClassGuid, driver.DriverVersion, driver.DriverDate, driver.Manufacturer, driver.ProviderName, driver.InfName, driver.IsSigned ? "Yes" : "No", driver.Signer);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = Theme.Danger;
            }

            _statusLabel.Text = $"{drivers.Count} unsigned drivers loaded.";
            _setStatus($"Loaded {drivers.Count} unsigned drivers.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load unsigned drivers: {ex.Message}");
        }
        finally
        {
            _loadUnsignedButton.Enabled = true;
        }
    }

    private async Task LoadProblemsAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading problem devices...");
        _loadProblemsButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var problems = await service.GetProblemDevicesAsync(ct);

            _grid.Rows.Clear();
            ConfigureProblemColumns();
            foreach (var problem in problems.OrderBy(p => p.Name))
            {
                var rowIndex = _grid.Rows.Add(problem.Name, problem.DeviceID, problem.ErrorCode, problem.ErrorDescription, problem.Status, problem.Description, problem.Manufacturer, problem.ClassGuid);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = Theme.Danger;
            }

            _statusLabel.Text = $"{problems.Count} problem devices loaded.";
            _setStatus($"Loaded {problems.Count} problem devices.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load problem devices: {ex.Message}");
        }
        finally
        {
            _loadProblemsButton.Enabled = true;
        }
    }

    private async Task LoadAllDevicesAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading all devices...");
        _loadAllDevicesButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var devices = await service.GetAllDevicesAsync(ct);

            _grid.Rows.Clear();
            ConfigureDeviceColumns();
            foreach (var device in devices.OrderBy(d => d.Name))
            {
                var rowIndex = _grid.Rows.Add(device.Name, device.DeviceID, device.ErrorCode, device.Status, device.Description, device.Manufacturer, device.ClassGuid, device.Present ? "Yes" : "No", device.Service);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = device.ErrorCode != 0 ? Theme.Warning : Theme.Text;
            }

            var problemCount = devices.Count(d => d.ErrorCode != 0);
            _statusLabel.Text = $"{devices.Count} devices loaded ({problemCount} with problems).";
            _setStatus($"Loaded {devices.Count} devices.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load devices: {ex.Message}");
        }
        finally
        {
            _loadAllDevicesButton.Enabled = true;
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