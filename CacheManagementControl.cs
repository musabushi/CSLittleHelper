using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// ConfigMgr Client Cache management - view, delete, cleanup, open folder.
/// </summary>
internal sealed class CacheManagementControl : Panel
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly BufferedGrid _cacheGrid = new();
    private readonly ModernButton _refreshBtn = new() { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 100, Height = 32 };
    private readonly ModernButton _cleanupBtn = new() { Text = "Cleanup Orphaned", Glyph = Theme.GlyphDelete, Width = 130, Height = 32 };
    private readonly ModernButton _openFolderBtn = new() { Text = "Open Cache Folder", Glyph = Theme.GlyphFolder, Width = 130, Height = 32 };
    private readonly ModernButton _deleteSelectedBtn = new() { Text = "Delete Selected", Kind = ButtonKind.Danger, Glyph = Theme.GlyphDelete, Width = 120, Height = 32 };
    private readonly Label _totalSizeLabel = new() { Text = "Total: 0 MB", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly Label _statusLabel = new() { Text = "Ready", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    public CacheManagementControl(ClientCenterConnectionSettings connection, Func<string?> getCurrentComputer, Action<string> setStatus)
    {
        _connection = connection;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;

        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
    }

    private void Build()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Page };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

        // Toolbar
        var toolbarCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(12, 8, 12, 8) };
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface };
        _refreshBtn.Click += async (_, _) => await LoadCacheAsync();
        _cleanupBtn.Click += async (_, _) => await CleanupOrphanedAsync();
        _openFolderBtn.Click += async (_, _) => await OpenCacheFolderAsync();
        _deleteSelectedBtn.Click += async (_, _) => await DeleteSelectedAsync();
        toolbar.Controls.AddRange([_refreshBtn, _cleanupBtn, _openFolderBtn, _deleteSelectedBtn, _totalSizeLabel]);
        toolbarCard.Controls.Add(toolbar);
        layout.Controls.Add(toolbarCard, 0, 0);

        // Grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(2) };
        gridCard.Controls.Add(_cacheGrid);
        layout.Controls.Add(gridCard, 0, 1);

        // Status bar
        var statusBar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, BackColor = Theme.Surface, Padding = new Padding(12, 4, 8, 4) };
        statusBar.Controls.Add(_statusLabel);
        layout.Controls.Add(statusBar, 0, 2);

        Controls.Add(layout);

        // Setup grid columns
        _cacheGrid.Columns.Add("PackageID", "Package ID");
        _cacheGrid.Columns.Add("ContentID", "Content ID");
        _cacheGrid.Columns.Add("Version", "Version");
        _cacheGrid.Columns.Add("Size", "Size (MB)");
        _cacheGrid.Columns.Add("Location", "Location");
        _cacheGrid.Columns.Add("LastRef", "Last Referenced");
        _cacheGrid.Columns.Add("RefCount", "Ref Count");
        _cacheGrid.Columns[0].FillWeight = 18;
        _cacheGrid.Columns[1].FillWeight = 18;
        _cacheGrid.Columns[2].FillWeight = 10;
        _cacheGrid.Columns[3].FillWeight = 12;
        _cacheGrid.Columns[4].FillWeight = 22;
        _cacheGrid.Columns[5].FillWeight = 12;
        _cacheGrid.Columns[6].FillWeight = 8;
    }

    private async Task LoadCacheAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _setStatus("Select a computer first.");
            return;
        }

        _refreshBtn.Enabled = false;
        _setStatus("Loading client cache...");
        _cacheGrid.Rows.Clear();

        try
        {
            await WithBusyAsync(async () =>
            {
                var connection = _connection;
                var items = await Task.Run(() => new ConfigMgrClientService(connection).ReadClientCache(computer));
                
                long totalBytes = 0;
                _cacheGrid.SuspendLayout();
                foreach (var item in items.OrderByDescending(i => i.SizeBytes))
                {
                    var sizeMB = item.SizeBytes / (1024.0 * 1024.0);
                    totalBytes += item.SizeBytes;
                    _cacheGrid.Rows.Add(
                        item.PackageID,
                        item.ContentID,
                        item.Version,
                        sizeMB.ToString("F2"),
                        item.Location,
                        item.LastReferenced,
                        item.ReferenceCount
                    );
                }

                _cacheGrid.ResumeLayout();

                _totalSizeLabel.Text = $"Total: {totalBytes / (1024.0 * 1024.0):F2} MB ({items.Count} items)";
                _statusLabel.Text = $"Loaded {items.Count} cached items.";
            });
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
        finally
        {
            _refreshBtn.Enabled = true;
        }
    }

    private async Task CleanupOrphanedAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            return;
        }

        var confirm = MessageBox.Show(this, "Remove orphaned cache items (content no longer referenced)?", "Cleanup Orphaned Cache", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _cleanupBtn.Enabled = false;
        _setStatus("Cleaning up orphaned cache...");

        try
        {
            await WithBusyAsync(async () =>
            {
                var connection = _connection;
                var result = await Task.Run(() => new ConfigMgrClientService(connection).CleanupOrphanedCache(computer));
                _statusLabel.Text = result;
                await LoadCacheAsync();
            });
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
        finally
        {
            _cleanupBtn.Enabled = true;
        }
    }

    private async Task OpenCacheFolderAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            return;
        }

        try
        {
            var path = $"\\\\{computer}\\admin$\\CCM\\Cache";
            Process.Start("explorer.exe", path);
            _statusLabel.Text = $"Opened cache folder on {computer}";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error opening folder: {ex.Message}";
        }
    }

    private async Task DeleteSelectedAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer) || _cacheGrid.SelectedRows.Count == 0)
        {
            return;
        }

        var confirm = MessageBox.Show(this, $"Delete {_cacheGrid.SelectedRows.Count} selected cache item(s)?", "Delete Cache Items", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _deleteSelectedBtn.Enabled = false;
        _setStatus("Deleting selected items...");

        try
        {
            await WithBusyAsync(async () =>
            {
                var connection = _connection;
                var deleted = 0;
                foreach (DataGridViewRow row in _cacheGrid.SelectedRows)
                {
                    var packageId = row.Cells["PackageID"].Value?.ToString();
                    var contentId = row.Cells["ContentID"].Value?.ToString();
                    if (!string.IsNullOrEmpty(packageId) && !string.IsNullOrEmpty(contentId))
                    {
                        var success = await Task.Run(() => new ConfigMgrClientService(connection).DeleteCacheItem(computer, packageId, contentId));
                        if (success)
                        {
                            deleted++;
                        }
                    }
                }

                _statusLabel.Text = $"Deleted {deleted} item(s).";
                await LoadCacheAsync();
            });
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
        finally
        {
            _deleteSelectedBtn.Enabled = true;
        }
    }

    private async Task WithBusyAsync(Func<Task> work)
    {
        _setStatus("Working...");
        try { await work(); }
        catch (Exception ex) { _statusLabel.Text = $"Error: {ex.Message}"; }
        finally { }
    }
}