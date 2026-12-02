using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// WMI Browser control - namespace/class browser and query executor.
/// </summary>
internal sealed class WmiBrowserControl : Panel
{
    private readonly Func<ClientCenterConnectionSettings> _connection;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly TreeView _namespaceTree = new();
    private readonly ComboBox _classCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly TextBox _queryBox = new() { Multiline = true, Height = 80, Dock = DockStyle.Fill, Font = new Font("Cascadia Code", 9.5F), ScrollBars = ScrollBars.Vertical };
    private readonly BufferedGrid _resultsGrid = new();
    private readonly ModernButton _runQueryBtn = new() { Text = "Run Query", Kind = ButtonKind.Primary, Glyph = Theme.GlyphPlay, Width = 100, Height = 32 };
    private readonly ModernButton _loadClassesBtn = new() { Text = "Load Classes", Glyph = Theme.GlyphRefresh, Width = 100, Height = 32 };
    private readonly ModernButton _copyResultsBtn = new() { Text = "Copy Results", Glyph = Theme.GlyphCopy, Width = 110, Height = 32 };
    private readonly Label _statusLabel = new() { Text = "Ready", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private WmiBrowserService? _browser;
    private CancellationTokenSource? _cts;
    private string _selectedNamespace = "root\\cimv2";
    private string _selectedClass = string.Empty;

    public WmiBrowserControl(Func<ClientCenterConnectionSettings> connection, Func<string?> getCurrentComputer, Action<string> setStatus)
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
        var mainSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 300,
            FixedPanel = FixedPanel.Panel1,
            BackColor = Theme.Page,
        };

        // LEFT: Namespace/Class browser
        var leftCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0) };
        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Theme.Surface };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));

        var nsHeader = new Label { Text = "  WMI Namespaces", Dock = DockStyle.Fill, Font = Theme.BodyStrong, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, BackColor = Theme.Surface };
        leftLayout.Controls.Add(nsHeader, 0, 0);

        _namespaceTree.Dock = DockStyle.Fill;
        _namespaceTree.BorderStyle = BorderStyle.None;
        _namespaceTree.BackColor = Theme.Surface;
        _namespaceTree.ForeColor = Theme.Text;
        _namespaceTree.Font = Theme.BodyMedium;
        _namespaceTree.HideSelection = false;
        _namespaceTree.FullRowSelect = true;
        _namespaceTree.AfterSelect += async (_, _) => await OnNamespaceSelectedAsync();
        leftLayout.Controls.Add(_namespaceTree, 0, 1);

        var classHeader = new Label { Text = "  WMI Classes", Dock = DockStyle.Fill, Font = Theme.BodyStrong, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, BackColor = Theme.Surface };
        leftLayout.Controls.Add(classHeader, 0, 2);

        var classPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4), BackColor = Theme.Surface };
        var classLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Surface };
        classLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        classLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        _classCombo.SelectedIndexChanged += async (_, _) => await OnClassSelectedAsync();
        _loadClassesBtn.Click += async (_, _) => await LoadClassesAsync();
        classLayout.Controls.Add(_classCombo, 0, 0);
        classLayout.Controls.Add(_loadClassesBtn, 1, 0);
        classPanel.Controls.Add(classLayout);
        leftLayout.Controls.Add(classPanel, 0, 3);

        leftCard.Controls.Add(leftLayout);
        mainSplit.Panel1.Controls.Add(leftCard);

        // RIGHT: Query editor + Results
        var rightSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterDistance = 200,
            FixedPanel = FixedPanel.Panel1,
            BackColor = Theme.Page,
        };

        // Query editor
        var queryCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0) };
        var queryLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Surface };
        queryLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        queryLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        queryLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var queryHeader = new Label { Text = "  WQL Query", Dock = DockStyle.Fill, Font = Theme.BodyStrong, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, BackColor = Theme.Surface };
        queryLayout.Controls.Add(queryHeader, 0, 0);

        _queryBox.BackColor = Theme.LogBack;
        _queryBox.ForeColor = Theme.LogText;
        _queryBox.BorderStyle = BorderStyle.None;
        _queryBox.Margin = new Padding(8, 4, 8, 4);
        _queryBox.Text = "SELECT * FROM Win32_OperatingSystem";
        queryLayout.Controls.Add(_queryBox, 0, 1);

        var queryToolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(8, 4, 8, 4) };
        _runQueryBtn.Click += async (_, _) => await RunQueryAsync();
        _copyResultsBtn.Click += (_, _) => CopyResults();
        queryToolbar.Controls.AddRange([_copyResultsBtn, _runQueryBtn]);
        queryLayout.Controls.Add(queryToolbar, 0, 2);

        queryCard.Controls.Add(queryLayout);
        rightSplit.Panel1.Controls.Add(queryCard);

        // Results grid
        var resultsCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0) };
        var resultsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Surface };
        resultsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        resultsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        resultsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        var resultsHeader = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(12, 6, 8, 4) };
        var resultsLabel = new Label { Text = "Results", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 2, 12, 0) };
        _statusLabel.Margin = new Padding(0, 4, 0, 0);
        resultsHeader.Controls.AddRange([resultsLabel, _statusLabel]);
        resultsLayout.Controls.Add(resultsHeader, 0, 0);

        _resultsGrid.Dock = DockStyle.Fill;
        _resultsGrid.Margin = new Padding(2);
        resultsLayout.Controls.Add(_resultsGrid, 0, 1);

        var resultsToolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(8, 2, 8, 2) };
        resultsToolbar.Controls.Add(_copyResultsBtn);
        resultsLayout.Controls.Add(resultsToolbar, 0, 2);

        resultsCard.Controls.Add(resultsLayout);
        rightSplit.Panel2.Controls.Add(resultsCard);

        mainSplit.Panel2.Controls.Add(rightSplit);
        Controls.Add(mainSplit);
    }

    private async Task LoadNamespacesAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _setStatus("Select a computer first.");
            return;
        }

        _setStatus("Loading WMI namespaces...");
        _namespaceTree.Nodes.Clear();

        try
        {
            _browser = new WmiBrowserService(_connection(), computer);
            var namespaces = await _browser.GetNamespacesAsync();

            var rootNode = new TreeNode("root") { Tag = "root", ImageIndex = 0, SelectedImageIndex = 0 };
            _namespaceTree.Nodes.Add(rootNode);

            foreach (var ns in namespaces.Where(n => n.StartsWith("root\\", StringComparison.OrdinalIgnoreCase)))
            {
                var parts = ns.Split('\\');
                if (parts.Length < 2)
                {
                    continue;
                }

                TreeNode current = rootNode;
                for (int i = 1; i < parts.Length; i++)
                {
                    var partPath = string.Join("\\", parts.Take(i + 1));
                    var existing = current.Nodes.Cast<TreeNode>().FirstOrDefault(n => n.Text.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
                    if (existing == null)
                    {
                        existing = new TreeNode(parts[i]) { Tag = partPath };
                        current.Nodes.Add(existing);
                    }

                    current = existing;
                }
            }

            rootNode.Expand();
            _selectedNamespace = "root\\cimv2";
            _namespaceTree.SelectedNode = FindNode(rootNode, "root\\cimv2");
            await LoadClassesAsync();
        }
        catch (Exception ex)
        {
            _setStatus($"Failed to load namespaces: {ex.Message}");
        }
    }

    private TreeNode? FindNode(TreeNode parent, string path)
    {
        if (parent.Tag?.ToString() == path)
        {
            return parent;
        }

        foreach (TreeNode child in parent.Nodes)
        {
            var found = FindNode(child, path);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private async Task OnNamespaceSelectedAsync()
    {
        if (_namespaceTree.SelectedNode?.Tag is string nsPath)
        {
            _selectedNamespace = nsPath;
            _classCombo.Items.Clear();
            _classCombo.Text = string.Empty;
            await LoadClassesAsync();
        }
    }

    private async Task LoadClassesAsync()
    {
        if (_browser == null)
        {
            return;
        }

        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            return;
        }

        _setStatus($"Loading classes in {_selectedNamespace}...");
        _loadClassesBtn.Enabled = false;
        _classCombo.Items.Clear();

        try
        {
            var classes = await _browser.GetClassesAsync(_selectedNamespace);
            _classCombo.Items.AddRange(classes.Cast<object>().ToArray());
            if (classes.Count > 0)
            {
                _classCombo.SelectedIndex = 0;
                _selectedClass = classes[0];
            }
        }
        catch (Exception ex)
        {
            _setStatus($"Failed to load classes: {ex.Message}");
        }
        finally
        {
            _loadClassesBtn.Enabled = true;
            _setStatus("Ready");
        }
    }

    private async Task OnClassSelectedAsync()
    {
        if (_classCombo.SelectedItem is string className)
        {
            _selectedClass = className;
            _queryBox.Text = $"SELECT * FROM {className}";
        }
    }

    private async Task RunQueryAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _setStatus("Select a computer first.");
            return;
        }

        var query = _queryBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            _setStatus("Enter a WQL query.");
            return;
        }

        _runQueryBtn.Enabled = false;
        _copyResultsBtn.Enabled = false;
        _setStatus("Executing query...");
        _resultsGrid.Rows.Clear();
        _resultsGrid.Columns.Clear();

        _cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        try
        {
            if (_browser == null)
            {
                _browser = new WmiBrowserService(_connection(), computer);
            }

            var results = await _browser.QueryAsync(query, _cts.Token, _selectedNamespace);

            if (results.Count == 0)
            {
                _statusLabel.Text = "Query returned 0 rows.";
                return;
            }

            // Build columns from first row
            var firstRow = results[0];
            foreach (var key in firstRow.Keys.OrderBy(k => k))
            {
                _resultsGrid.Columns.Add(key, key);
            }

            // Add rows
            _resultsGrid.SuspendLayout();
            foreach (var row in results)
            {
                var values = _resultsGrid.Columns.Cast<DataGridViewColumn>().Select(c => row.GetValueOrDefault(c.Name)?.ToString() ?? string.Empty).ToArray();
                _resultsGrid.Rows.Add(values);
            }

            _resultsGrid.ResumeLayout();

            _statusLabel.Text = $"{results.Count} row(s) returned.";
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Query timed out (60s).";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
        finally
        {
            _runQueryBtn.Enabled = true;
            _copyResultsBtn.Enabled = _resultsGrid.Rows.Count > 0;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void CopyResults()
    {
        if (_resultsGrid.Rows.Count == 0)
        {
            return;
        }

        var sb = new StringBuilder();
        // Headers
        sb.AppendLine(string.Join("\t", _resultsGrid.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText)));
        // Rows
        foreach (DataGridViewRow row in _resultsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            sb.AppendLine(string.Join("\t", row.Cells.Cast<DataGridViewCell>().Select(c => c.Value?.ToString() ?? string.Empty)));
        }

        if (ClipboardHelper.TryCopy(sb.ToString()))
        {
            _statusLabel.Text = $"Copied {_resultsGrid.Rows.Count} row(s) to clipboard.";
        }
        else
        {
            _statusLabel.Text = "Clipboard busy, try again.";
        }
    }

    public async Task InitializeAsync()
    {
        await LoadNamespacesAsync();
    }
}
