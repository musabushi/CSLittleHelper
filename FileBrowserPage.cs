using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Remote File/Registry Browser page.
/// </summary>
internal sealed class FileBrowserPage : Panel
{
    private readonly Func<RemoteFileSystemService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;

    private readonly TextBox _pathInput = new() { PlaceholderText = "Path (e.g., C:\\Windows, HKLM:\\Software)", Dock = DockStyle.Fill };
    private readonly ModernButton _browseButton = new() { Text = "Browse", Kind = ButtonKind.Primary, Glyph = "\uE8B8", Width = 100, Height = Theme.ButtonHeight };
    private readonly ModernButton _goUpButton = new() { Text = "Up", Glyph = "\uE70E", Width = 80, Height = Theme.ButtonHeight };
    private readonly ModernButton _refreshButton = new() { Text = "Refresh", Glyph = "\uE72C", Width = 90, Height = Theme.ButtonHeight };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Enter a path and click Browse.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private string _currentPath = string.Empty;
    private CancellationTokenSource? _cts;

    public FileBrowserPage(Func<RemoteFileSystemService?> getService, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> initializeServices)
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
        var toolbarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = Theme.Surface,
        };
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));

        var pathLabel = new Label { Text = "Path:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 0, 8, 0) };
        _pathInput.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true;
                _ = BrowseAsync(); } };
        _browseButton.Click += async (_, _) => await BrowseAsync();
        _goUpButton.Click += async (_, _) => await GoUpAsync();
        _refreshButton.Click += async (_, _) => await BrowseAsync();

        toolbarLayout.Controls.Add(pathLabel, 0, 0);
        toolbarLayout.Controls.Add(_pathInput, 1, 0);
        toolbarLayout.Controls.Add(_goUpButton, 2, 0);
        toolbarLayout.Controls.Add(_refreshButton, 3, 0);
        toolbarLayout.Controls.Add(_browseButton, 4, 0);

        toolbarCard.Controls.Add(toolbarLayout);
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Name", FillWeight = 40, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Type", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Size", HeaderText = "Size", FillWeight = 14, SortMode = DataGridViewColumnSortMode.Automatic, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Font = Theme.Mono } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastWriteTime", HeaderText = "Modified", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Attributes", HeaderText = "Attributes", FillWeight = 14, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) { await OnItemDoubleClickAsync(e.RowIndex); } };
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

    private async Task BrowseAsync()
    {
        var path = _pathInput.Text.Trim();
        if (string.IsNullOrEmpty(path))
        {
            _setStatus("Please enter a path.");
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _setStatus($"Browsing {path}...");
        _browseButton.Enabled = false;
        _grid.Rows.Clear();

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var items = await service.ListDirectoryAsync(path, ct);
            _currentPath = path;

            _grid.Rows.Clear();
            foreach (var item in items.OrderBy(i => i.IsDirectory ? 0 : 1).ThenBy(i => i.Name))
            {
                var sizeText = item.IsDirectory ? string.Empty : FormatSize(item.Length);
                var rowIndex = _grid.Rows.Add(item.Name, item.IsDirectory ? "Folder" : "File", sizeText, item.LastWriteTime.ToString("yyyy-MM-dd HH:mm"), item.Attributes);
                if (item.IsDirectory)
                {
                    _grid.Rows[rowIndex].DefaultCellStyle.Font = new Font(_grid.Font, FontStyle.Bold);
                }
            }

            _statusLabel.Text = $"{items.Count(i => i.IsDirectory)} folders, {items.Count(i => !i.IsDirectory)} files in {path}";
            _setStatus($"Loaded {items.Count} items from {path}.");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Browse cancelled.";
            _setStatus("Browse cancelled.");
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Browse failed: {ex.Message}");
        }
        finally
        {
            _browseButton.Enabled = true;
        }
    }

    private async Task GoUpAsync()
    {
        if (string.IsNullOrEmpty(_currentPath))
        {
            return;
        }

        var parent = System.IO.Path.GetDirectoryName(_currentPath);
        if (!string.IsNullOrEmpty(parent))
        {
            _pathInput.Text = parent;
            await BrowseAsync();
        }
    }

    private async Task OnItemDoubleClickAsync(int rowIndex)
    {
        var name = _grid.Rows[rowIndex].Cells["Name"].Value?.ToString();
        var type = _grid.Rows[rowIndex].Cells["Type"].Value?.ToString();

        if (type == "Folder" && !string.IsNullOrEmpty(name))
        {
            var newPath = System.IO.Path.Combine(_currentPath, name);
            _pathInput.Text = newPath;
            await BrowseAsync();
        }
        else if (type == "File" && !string.IsNullOrEmpty(name))
        {
            // Could add file view/edit here
            _setStatus($"File selected: {name}");
        }
    }

    private static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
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