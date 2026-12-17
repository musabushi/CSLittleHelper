using System.Diagnostics;
using System.Globalization;

namespace CSLittleHelper;

/// <summary>
/// Case file bundle page: collects client info, device snapshot, health, inventory,
/// software distribution, settings, compliance/state and key logs from the selected
/// computer into one zip that can be attached to a ServiceNow ticket.
/// </summary>
internal sealed class CaseFileBundlePage : Panel
{
    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _create = new() { Text = "Create bundle", Kind = ButtonKind.Primary, Glyph = Theme.GlyphPackage, Width = 150, Height = Theme.ButtonHeight };
    private readonly ModernButton _openFolder = new() { Text = "Open folder", Glyph = Theme.GlyphFolder, Width = 130, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _copyPath = new() { Text = "Copy path", Glyph = Theme.GlyphCopy, Width = 120, Height = Theme.ButtonHeight, Enabled = false };

    private readonly CheckBox _deviceSnapshot = CreateOption("Device snapshot", true);
    private readonly CheckBox _clientHealth = CreateOption("Client health", true);
    private readonly CheckBox _installedSoftware = CreateOption("Installed software", true);
    private readonly CheckBox _softwareDistribution = CreateOption("Software distribution", true);
    private readonly CheckBox _clientSettings = CreateOption("Client settings", true);
    private readonly CheckBox _complianceAndState = CreateOption("Compliance && state", true);
    private readonly CheckBox _clientLogs = CreateOption("Client logs", true);

    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new()
    {
        Text = "Select a computer, then create a case file bundle.",
        AutoSize = true,
        ForeColor = Theme.TextSecondary,
        Font = Theme.Small,
    };

    private CancellationTokenSource? _cts;
    private CaseFileBundleResult? _lastResult;

    public CaseFileBundlePage(Func<ConfigMgrClientService> getService, Func<string?> getCurrentComputer, Action<string> setStatus)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;

        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
    }

    private static CheckBox CreateOption(string text, bool isChecked) => new()
    {
        Text = text,
        Checked = isChecked,
        AutoSize = true,
        ForeColor = Theme.TextSecondary,
        Font = Theme.Small,
        Margin = new Padding(0, 4, 22, 4),
    };

    private void Build()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Toolbar
        var toolbar = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 10, 16, 10) };
        var toolbarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
        };
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 432));

        var title = new Label
        {
            Text = "Case file bundle",
            Font = Theme.Heading,
            ForeColor = Theme.Text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0),
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        _create.Margin = new Padding(0, 0, 8, 0);
        _openFolder.Margin = new Padding(0, 0, 8, 0);
        _copyPath.Margin = new Padding(0);
        buttons.Controls.AddRange([_create, _openFolder, _copyPath]);

        toolbarLayout.Controls.Add(title, 0, 0);
        toolbarLayout.Controls.Add(buttons, 1, 0);
        toolbar.Controls.Add(toolbarLayout);
        layout.Controls.Add(toolbar, 0, 0);

        // Section options
        var optionsCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 8, 16, 8) };
        var optionsLayout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        optionsLayout.Controls.AddRange(
        [
            _deviceSnapshot, _clientHealth, _installedSoftware, _softwareDistribution,
            _clientSettings, _complianceAndState, _clientLogs,
        ]);
        optionsCard.Controls.Add(optionsLayout);
        layout.Controls.Add(optionsCard, 0, 1);

        // Target label
        _targetLabel.Dock = DockStyle.Fill;
        _targetLabel.AutoSize = false;
        _targetLabel.TextAlign = ContentAlignment.MiddleLeft;
        _targetLabel.Margin = new Padding(4, 0, 0, 0);
        _targetLabel.Text = "No computer selected.";
        layout.Controls.Add(_targetLabel, 0, 2);

        // Results grid
        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Section", HeaderText = "Section", FillWeight = 20, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "File", HeaderText = "File in bundle", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Rows", HeaderText = "Rows", FillWeight = 8, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Result", HeaderText = "Result", FillWeight = 42, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            var file = _grid.Rows[e.RowIndex].Cells["File"].Value?.ToString();
            var text = file is { Length: > 0 } && file != "—"
                ? file
                : _grid.Rows[e.RowIndex].Cells["Result"].Value?.ToString();
            if (!string.IsNullOrEmpty(text))
            {
                Clipboard.SetText(text);
                _statusLabel.Text = $"Copied '{text}' to the clipboard.";
            }
        };
        gridCard.Controls.Add(_grid);

        var empty = EmptyState.Create(
            Theme.GlyphPackage,
            "No bundle created yet",
            "Select a computer, choose the sections to include, then click Create bundle.");
        gridCard.Controls.Add(empty);
        empty.BringToFront();
        _grid.RowsAdded += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        _grid.RowsRemoved += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        layout.Controls.Add(gridCard, 0, 3);

        // Status bar
        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 4);

        _create.Click += async (_, _) => await CreateBundleAsync();
        _openFolder.Click += (_, _) => OpenFolder();
        _copyPath.Click += (_, _) => CopyPath();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _lastResult = null;
        _grid.Rows.Clear();
        _openFolder.Enabled = false;
        _copyPath.Enabled = false;

        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then create a case file bundle."
            : "Create bundle to collect the checked sections into a single zip.";
    }

    private async Task CreateBundleAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            _setStatus(_statusLabel.Text);
            return;
        }

        var options = new CaseFileOptions(
            _deviceSnapshot.Checked,
            _clientHealth.Checked,
            _installedSoftware.Checked,
            _softwareDistribution.Checked,
            _clientSettings.Checked,
            _complianceAndState.Checked,
            _clientLogs.Checked);

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _create.Enabled = false;
        _openFolder.Enabled = false;
        _copyPath.Enabled = false;
        _statusLabel.Text = $"Collecting a case file bundle from {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var clientService = _getService();
            var outputDirectory = AppPaths.CaseFilesDirectory;
            var progress = new Progress<string>(message =>
            {
                if (!ct.IsCancellationRequested)
                {
                    _statusLabel.Text = $"{message} ({computer})";
                    _setStatus(_statusLabel.Text);
                }
            });

            var result = await Task.Run(
                () => new CaseFileBundleService(clientService).Create(computer, options, outputDirectory, progress, ct),
                ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _lastResult = result;
            DisplayEntries(result);

            var message = $"Created {Path.GetFileName(result.ZipPath)} — {result.FileCount} file(s), {FormatSize(result.ZipBytes)} in {result.Duration.TotalSeconds:0.0} s.";
            if (result.Warnings.Count > 0)
            {
                message += $" {result.Warnings.Count} section(s) could not be read; see summary.txt.";
            }

            _statusLabel.Text = message;
            _setStatus(message);
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Case file bundle cancelled.";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not create the case file bundle: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _create.Enabled = true;
            var hasResult = _lastResult is not null;
            _openFolder.Enabled = hasResult;
            _copyPath.Enabled = hasResult;
        }
    }

    private void DisplayEntries(CaseFileBundleResult result)
    {
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var entry in result.Entries)
        {
            var renderedRows = entry.Ok && entry.Rows > 0 ? entry.Rows.ToString(CultureInfo.InvariantCulture) : string.Empty;
            var index = _grid.Rows.Add(entry.Section, entry.FileName, renderedRows, entry.Detail);
            var row = _grid.Rows[index];
            if (!entry.Ok)
            {
                row.DefaultCellStyle.ForeColor = Theme.ScaniaRed;
            }
            else if (entry.Detail.StartsWith("No ", StringComparison.OrdinalIgnoreCase) || entry.Detail == "Empty log")
            {
                row.DefaultCellStyle.ForeColor = Theme.TextSecondary;
            }
            else if (entry.Detail.Contains("warning", StringComparison.OrdinalIgnoreCase))
            {
                row.DefaultCellStyle.ForeColor = Theme.Warning;
            }
        }

        _grid.ResumeLayout();
    }

    private void OpenFolder()
    {
        var path = _lastResult?.ZipPath;
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        if (!File.Exists(path))
        {
            _statusLabel.Text = $"The bundle is no longer at {path}.";
            _setStatus(_statusLabel.Text);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            _statusLabel.Text = $"Opened the folder containing {Path.GetFileName(path)}.";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not open the folder: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
    }

    private void CopyPath()
    {
        var path = _lastResult?.ZipPath;
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            Clipboard.SetText(path);
            _statusLabel.Text = $"Copied path to the clipboard: {path}";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not copy the path: {ex.Message}";
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1024 * 1024)
        {
            return $"{bytes / (1024.0 * 1024.0):0.0} MB";
        }

        if (bytes >= 1024)
        {
            return $"{bytes / 1024.0:0.0} KB";
        }

        return $"{bytes} B";
    }
}
