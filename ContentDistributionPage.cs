using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Content Distribution page.
/// </summary>
internal sealed class ContentDistributionPage : Panel
{
    private readonly Func<ContentDistributionService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;

    private readonly ModernButton _loadDpContentButton = new() { Text = "DP Content Status", Kind = ButtonKind.Primary, Glyph = "\uE72C", Width = 150, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadPackageDistButton = new() { Text = "Package Distribution", Glyph = "\uE72C", Width = 160, Height = Theme.ButtonHeight };
    private readonly ModernButton _loadLibraryButton = new() { Text = "Content Library", Glyph = "\uE8B8", Width = 140, Height = Theme.ButtonHeight };
    private readonly TextBox _packageIdInput = new() { PlaceholderText = "Package ID for hash verify", Width = 180 };
    private readonly TextBox _hashInput = new() { PlaceholderText = "Expected SHA256 hash", Width = 200 };
    private readonly ModernButton _verifyHashButton = new() { Text = "Verify Hash", Glyph = "\uE72E", Width = 110, Height = Theme.ButtonHeight };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Select an option to view content distribution data.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private CancellationTokenSource? _cts;

    public ContentDistributionPage(Func<ContentDistributionService?> getService, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> initializeServices)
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
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Top toolbar: action buttons and hash verification
        _loadDpContentButton.Click += async (_, _) => await LoadDpContentAsync();
        _loadPackageDistButton.Click += async (_, _) => await LoadPackageDistributionAsync();
        _loadLibraryButton.Click += async (_, _) => await LoadContentLibraryAsync();

        var verifyLabel = new Label { Text = "Verify Package Hash:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 6, 8, 0), AutoSize = true };
        _verifyHashButton.Click += async (_, _) => await VerifyHashAsync();

        var toolbarCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 10, 16, 10) };
        var toolbarLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        toolbarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        toolbarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var row1Panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(0) };
        row1Panel.Controls.AddRange([_loadDpContentButton, _loadPackageDistButton, _loadLibraryButton]);

        var row2Panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(0) };
        row2Panel.Controls.AddRange([verifyLabel, _packageIdInput, _hashInput, _verifyHashButton]);

        toolbarLayout.Controls.Add(row1Panel, 0, 0);
        toolbarLayout.Controls.Add(row2Panel, 0, 1);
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

    private async Task LoadDpContentAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading DP content status...");
        _loadDpContentButton.Enabled = false;
        _grid.Rows.Clear();
        _grid.Columns.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var content = await service.GetDpContentStatusAsync(ct);

            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PackageID", HeaderText = "Package ID", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PackageType", HeaderText = "Type", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Version", HeaderText = "Version", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SourceSite", HeaderText = "Source Site", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DistributionPoints", HeaderText = "Distribution Points", FillWeight = 25, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ContentSize", HeaderText = "Size (MB)", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Font = Theme.Mono } });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastUpdateTime", HeaderText = "Last Update", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });

            foreach (var item in content.OrderBy(c => c.PackageID))
            {
                _grid.Rows.Add(
                    item.PackageID,
                    item.PackageType,
                    item.Version,
                    item.SourceSite,
                    string.Join(", ", item.DistributionPoints),
                    (item.Size / 1024.0 / 1024.0).ToString("F1"),
                    item.LastUpdateTime?.ToString("yyyy-MM-dd HH:mm") ?? "\u2014");
            }

            _statusLabel.Text = $"{content.Count} DP content items loaded.";
            _setStatus($"Loaded {content.Count} DP content status entries.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load DP content: {ex.Message}");
        }
        finally
        {
            _loadDpContentButton.Enabled = true;
        }
    }

    private async Task LoadPackageDistributionAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading package distribution status...");
        _loadPackageDistButton.Enabled = false;
        _grid.Rows.Clear();
        _grid.Columns.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var packages = await service.GetPackageDistributionStatusAsync(ct);

            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PackageID", HeaderText = "Package ID", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PackageVersion", HeaderText = "Version", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "AdvertisementID", HeaderText = "Advertisement", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "AssignmentID", HeaderText = "Assignment", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight } });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "StatusText", HeaderText = "Status Text", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastUpdateTime", HeaderText = "Last Update", FillWeight = 15, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ErrorCode", HeaderText = "Error", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Font = Theme.Mono } });

            foreach (var pkg in packages.OrderBy(p => p.PackageID))
            {
                var rowIndex = _grid.Rows.Add(
                    pkg.PackageID,
                    pkg.PackageVersion,
                    pkg.AdvertisementID,
                    pkg.AssignmentID,
                    pkg.Status,
                    pkg.StatusText,
                    pkg.LastUpdateTime?.ToString("yyyy-MM-dd HH:mm") ?? "\u2014",
                    pkg.ErrorCode);
                _grid.Rows[rowIndex].DefaultCellStyle.ForeColor = pkg.ErrorCode != 0 ? Theme.Danger : Theme.Text;
            }

            _statusLabel.Text = $"{packages.Count} packages loaded.";
            _setStatus($"Loaded {packages.Count} package distribution statuses.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load package distribution: {ex.Message}");
        }
        finally
        {
            _loadPackageDistButton.Enabled = true;
        }
    }

    private async Task LoadContentLibraryAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus("Loading content library info...");
        _loadLibraryButton.Enabled = false;
        _grid.Rows.Clear();
        _grid.Columns.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var library = await service.GetContentLibraryInfoAsync(ct);

            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Property", HeaderText = "Property", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Value", FillWeight = 70, SortMode = DataGridViewColumnSortMode.Automatic });

            _grid.Rows.Add("Total Size (GB)", library.TotalSize > 0 ? (library.TotalSize / 1024.0 / 1024.0 / 1024.0).ToString("F2") : "N/A");
            _grid.Rows.Add("Free Size (GB)", library.FreeSize > 0 ? (library.FreeSize / 1024.0 / 1024.0 / 1024.0).ToString("F2") : "N/A");
            _grid.Rows.Add("Used Size (GB)", library.TotalSize > 0 ? ((library.TotalSize - library.FreeSize) / 1024.0 / 1024.0 / 1024.0).ToString("F2") : "N/A");
            _grid.Rows.Add("Total Packages", library.PackageCount.ToString());
            _grid.Rows.Add("Total Content Items", library.ContentCount.ToString());

            _statusLabel.Text = "Content library info loaded.";
            _setStatus("Content library info loaded.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Load cancelled.";
            _setStatus("Load cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Failed to load content library: {ex.Message}");
        }
        finally
        {
            _loadLibraryButton.Enabled = true;
        }
    }

    private async Task VerifyHashAsync()
    {
        var packageId = _packageIdInput.Text.Trim();
        var expectedHash = _hashInput.Text.Trim();

        if (string.IsNullOrEmpty(packageId) || string.IsNullOrEmpty(expectedHash))
        {
            _setStatus("Please enter both Package ID and expected hash.");
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus($"Verifying hash for package {packageId}...");
        _verifyHashButton.Enabled = false;

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var isValid = await service.VerifyContentHashAsync(packageId, expectedHash, ct);
            var color = isValid ? Theme.Success : Theme.Danger;
            var message = isValid ? "HASH MATCHES" : "HASH MISMATCH";

            _grid.Rows.Clear();
            _grid.Columns.Clear();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Property", HeaderText = "Property", FillWeight = 30 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Value", FillWeight = 70 });
            _grid.Rows.Add("Package ID", packageId);
            _grid.Rows.Add("Expected Hash", expectedHash);
            _grid.Rows.Add("Result", message);
            _grid.Rows[2].DefaultCellStyle.ForeColor = color;

            _statusLabel.Text = $"Hash verification: {message}";
            _setStatus($"Hash verification completed: {message}");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Verification cancelled.";
            _setStatus("Verification cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Hash verification failed: {ex.Message}");
        }
        finally
        {
            _verifyHashButton.Enabled = true;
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