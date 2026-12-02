using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Update Compliance page.
/// </summary>
internal sealed class UpdateCompliancePage : Panel
{
    private readonly Func<UpdateComplianceService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;

    private readonly ModernButton _loadUpdatesButton = new() { Text = "Load All Updates", Kind = ButtonKind.Primary, Glyph = "\uE72C", Width = 140, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadMissingButton = new() { Text = "Missing Updates", Glyph = "\uE7BA", Width = 140, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadNonCompliantButton = new() { Text = "Non-Compliant", Glyph = "\uEA39", Width = 140, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadDeploymentsButton = new() { Text = "Deployment Status", Glyph = "\uE9D9", Width = 160, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadHistoryButton = new() { Text = "Scan History", Glyph = "\uE7E7", Width = 130, Height = Theme.ButtonHeight };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Select an option to view update compliance data.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private CancellationTokenSource? _cts;

    public UpdateCompliancePage(Func<UpdateComplianceService?> getService, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> initializeServices)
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

        _loadUpdatesButton.Click += async (_, _) => await LoadUpdatesAsync();
        _loadMissingButton.Click += async (_, _) => await LoadMissingAsync();
        _loadNonCompliantButton.Click += async (_, _) => await LoadNonCompliantAsync();
        _loadDeploymentsButton.Click += async (_, _) => await LoadDeploymentsAsync();
        _loadHistoryButton.Click += async (_, _) => await LoadHistoryAsync();

        toolbarLayout.Controls.AddRange([_loadUpdatesButton, _loadMissingButton, _loadNonCompliantButton, _loadDeploymentsButton, _loadHistoryButton]);
        toolbarCard.Controls.Add(toolbarLayout);
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "Title", FillWeight = 35, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Classification", HeaderText = "Classification", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "KBArticleID", HeaderText = "KB Article", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsInstalled", HeaderText = "Installed", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsCompliant", HeaderText = "Compliant", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastStateChange", HeaderText = "Last Change", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DeploymentName", HeaderText = "Deployment", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "EnforcementDeadline", HeaderText = "Deadline", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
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

    private async Task LoadUpdatesAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading all updates...");
        _loadUpdatesButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var updates = await service.GetUpdatesAsync(ct);

            _grid.Columns.Clear();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "Title", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Severity", HeaderText = "Severity", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "KBIDs", HeaderText = "KB Articles", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Categories", HeaderText = "Categories", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsInstalled", HeaderText = "Installed", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsDownloaded", HeaderText = "Downloaded", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsCompliant", HeaderText = "Compliant", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastDeploymentChange", HeaderText = "Last Change", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });

            _grid.Rows.Clear();
            foreach (var update in updates.OrderBy(u => u.Title))
            {
                var compliantColor = update.IsCompliant ? Theme.Success : Theme.Danger;
                var rowIndex = _grid.Rows.Add(update.Title, update.Severity, string.Join(", ", update.KBIDs), string.Join(", ", update.Categories), update.IsInstalled ? "Yes" : "No", update.IsDownloaded ? "Yes" : "No", update.IsCompliant ? "Yes" : "No", update.LastDeploymentChange.ToString("yyyy-MM-dd HH:mm"));
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = compliantColor;
            }

            _statusLabel.Text = $"{updates.Count} updates loaded.";
            _setStatus($"Loaded {updates.Count} updates.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load updates: {ex.Message}");
        }
        finally
        {
            _loadUpdatesButton.Enabled = true;
        }
    }

    private async Task LoadMissingAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading missing updates...");
        _loadMissingButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var updates = await service.GetMissingUpdatesAsync(ct);

            _grid.Columns.Clear();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "Title", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Severity", HeaderText = "Severity", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "KBIDs", HeaderText = "KB Articles", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Categories", HeaderText = "Categories", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsInstalled", HeaderText = "Installed", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsDownloaded", HeaderText = "Downloaded", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsCompliant", HeaderText = "Compliant", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastDeploymentChange", HeaderText = "Last Change", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });

            _grid.Rows.Clear();
            foreach (var update in updates.OrderBy(u => u.Title))
            {
                var rowIndex = _grid.Rows.Add(update.Title, update.Severity, string.Join(", ", update.KBIDs), string.Join(", ", update.Categories), update.IsInstalled ? "Yes" : "No", update.IsDownloaded ? "Yes" : "No", update.IsCompliant ? "Yes" : "No", update.LastDeploymentChange.ToString("yyyy-MM-dd HH:mm"));
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = Theme.Warning;
            }

            _statusLabel.Text = $"{updates.Count} missing updates loaded.";
            _setStatus($"Loaded {updates.Count} missing updates.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load missing updates: {ex.Message}");
        }
        finally
        {
            _loadMissingButton.Enabled = true;
        }
    }

    private async Task LoadNonCompliantAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading non-compliant updates...");
        _loadNonCompliantButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var updates = await service.GetNonCompliantUpdatesAsync(ct);

            _grid.Columns.Clear();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "Title", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Severity", HeaderText = "Severity", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "KBIDs", HeaderText = "KB Articles", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Categories", HeaderText = "Categories", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsInstalled", HeaderText = "Installed", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsDownloaded", HeaderText = "Downloaded", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "IsCompliant", HeaderText = "Compliant", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastDeploymentChange", HeaderText = "Last Change", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });

            _grid.Rows.Clear();
            foreach (var update in updates.OrderBy(u => u.Title))
            {
                var rowIndex = _grid.Rows.Add(update.Title, update.Severity, string.Join(", ", update.KBIDs), string.Join(", ", update.Categories), update.IsInstalled ? "Yes" : "No", update.IsDownloaded ? "Yes" : "No", update.IsCompliant ? "Yes" : "No", update.LastDeploymentChange.ToString("yyyy-MM-dd HH:mm"));
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = Theme.Danger;
            }

            _statusLabel.Text = $"{updates.Count} non-compliant updates loaded.";
            _setStatus($"Loaded {updates.Count} non-compliant updates.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load non-compliant updates: {ex.Message}");
        }
        finally
        {
            _loadNonCompliantButton.Enabled = true;
        }
    }

    private async Task LoadDeploymentsAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading deployment status...");
        _loadDeploymentsButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var deployments = await service.GetDeploymentStatusAsync(ct);

            _grid.Columns.Clear();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "UpdateID", HeaderText = "Update ID", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "StatusText", HeaderText = "Status", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastEnforcementTime", HeaderText = "Last Enforcement", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ErrorCode", HeaderText = "Error Code", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "HResult", HeaderText = "HResult", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });

            foreach (var dep in deployments.OrderBy(d => d.UpdateID))
            {
                var statusColor = dep.Status == 0 ? Theme.Success : Theme.Danger;
                var rowIndex = _grid.Rows.Add(dep.UpdateID, dep.StatusText, dep.LastEnforcementTime?.ToString("yyyy-MM-dd HH:mm") ?? "N/A", dep.ErrorCode, dep.HResult);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = statusColor;
            }

            _statusLabel.Text = $"{deployments.Count} deployments loaded.";
            _setStatus($"Loaded {deployments.Count} deployment statuses.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load deployments: {ex.Message}");
        }
        finally
        {
            _loadDeploymentsButton.Enabled = true;
        }
    }

    private async Task LoadHistoryAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading scan history...");
        _loadHistoryButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var history = await service.GetScanHistoryAsync(ct);

            _grid.Columns.Clear();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", HeaderText = "Date", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "Title", FillWeight = 25, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Description", FillWeight = 25, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Operation", HeaderText = "Operation", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ResultCode", HeaderText = "Result Code", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ResultText", HeaderText = "Result", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });

            foreach (var entry in history.OrderByDescending(h => h.Date))
            {
                var resultColor = entry.ResultCode == 0 ? Theme.Success : Theme.Danger;
                var rowIndex = _grid.Rows.Add(entry.Date.ToString("yyyy-MM-dd HH:mm"), entry.Title, entry.Description, entry.Operation, entry.ResultCode, entry.ResultText);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = resultColor;
            }

            _statusLabel.Text = $"{history.Count} scan history entries loaded.";
            _setStatus($"Loaded {history.Count} scan history entries.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load scan history: {ex.Message}");
        }
        finally
        {
            _loadHistoryButton.Enabled = true;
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