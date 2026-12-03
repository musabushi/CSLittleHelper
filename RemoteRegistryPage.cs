namespace CSLittleHelper;

/// <summary>
/// Remote registry browser (Zander-style Regedit): read-only browsing of the
/// target computer's registry with value search. Writes are intentionally not
/// offered here; repairs go through confirmed, audited actions.
/// </summary>
internal sealed class RemoteRegistryPage : Panel
{
    private static readonly string[] Hives =
    [
        "HKEY_LOCAL_MACHINE",
        "HKEY_CURRENT_USER",
        "HKEY_USERS",
        "HKEY_CLASSES_ROOT",
        "HKEY_CURRENT_CONFIG",
    ];

    private readonly Func<RemoteFileSystemService?> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _initializeServices;

    private readonly ComboBox _hive = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly TextBox _path = new() { PlaceholderText = @"SOFTWARE\Microsoft", Dock = DockStyle.Fill };
    private readonly TextBox _search = new() { PlaceholderText = "Find value…", Width = 190 };
    private readonly ModernButton _open = new() { Text = "Open", Kind = ButtonKind.Primary, Glyph = Theme.GlyphFolder, Width = 100, Height = Theme.ButtonHeight };
    private readonly ModernButton _up = new() { Text = "Up", Glyph = Theme.GlyphChevronDown, Width = 80, Height = Theme.ButtonHeight };
    private readonly ModernButton _refresh = new() { Text = "Refresh", Glyph = Theme.GlyphRefresh, Width = 100, Height = Theme.ButtonHeight };
    private readonly ModernButton _find = new() { Text = "Search", Glyph = Theme.GlyphSearch, Width = 100, Height = Theme.ButtonHeight };
    private readonly ListBox _subKeys = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Font = Theme.Body, IntegralHeight = false };
    private readonly BufferedGrid _values = new();
    private readonly Label _statusLabel = new() { Text = "Select a computer, then open a registry key.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly Label _pathLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private string _currentHive = Hives[0];
    private string _currentSubKey = string.Empty;
    private CancellationTokenSource? _cts;

    public RemoteRegistryPage(Func<RemoteFileSystemService?> getService, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> initializeServices)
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
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Toolbar
        var toolbarCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(14, 10, 14, 10) };
        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 9,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 196));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 16));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 196));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));

        _hive.Items.AddRange(Hives);
        _hive.SelectedIndex = 0;
        _hive.Dock = DockStyle.Fill;
        _hive.Margin = new Padding(0, 4, 10, 4);
        _hive.SelectedIndexChanged += async (_, _) =>
        {
            if (_hive.SelectedItem is string hive && hive != _currentHive)
            {
                _path.Text = string.Empty;
                await OpenAsync(hive, string.Empty);
            }
        };

        _path.Margin = new Padding(0, 4, 10, 4);
        _path.Font = Theme.Body;
        _path.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await OpenAsync();
            }
        };

        _open.Margin = new Padding(0, 3, 8, 3);
        _up.Margin = new Padding(0, 3, 8, 3);
        _refresh.Margin = new Padding(0, 3, 8, 3);

        _search.Margin = new Padding(0, 4, 10, 4);
        _search.Font = Theme.Body;
        _search.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SearchAsync();
            }
        };
        _find.Margin = new Padding(0, 3, 0, 3);

        toolbar.Controls.Add(_hive, 0, 0);
        toolbar.Controls.Add(_path, 1, 0);
        toolbar.Controls.Add(_open, 2, 0);
        toolbar.Controls.Add(_up, 3, 0);
        toolbar.Controls.Add(_refresh, 4, 0);
        toolbar.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface }, 5, 0);
        toolbar.Controls.Add(_search, 6, 0);
        toolbar.Controls.Add(_find, 7, 0);
        toolbarCard.Controls.Add(toolbar);
        layout.Controls.Add(toolbarCard, 0, 0);

        _pathLabel.Dock = DockStyle.Fill;
        _pathLabel.AutoSize = false;
        _pathLabel.AutoEllipsis = true;
        _pathLabel.TextAlign = ContentAlignment.MiddleLeft;
        _pathLabel.Padding = new Padding(4, 0, 0, 0);
        _pathLabel.Text = "No key loaded.";
        layout.Controls.Add(_pathLabel, 0, 1);

        // Subkeys | values
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            BackColor = Theme.Page,
            Margin = new Padding(0),
        };
        split.SizeChanged += (_, _) =>
        {
            if (split.Width > 400)
            {
                split.SplitterDistance = Math.Max(220, Math.Min(360, split.Width / 3));
            }
        };

        var keysCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 6, 8), Margin = new Padding(0) };
        var keysLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        keysLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        keysLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        keysLayout.Controls.Add(new Label
        {
            Text = "Subkeys",
            Font = Theme.BodyStrong,
            ForeColor = Theme.Text,
            AutoSize = true,
            Margin = new Padding(2, 0, 0, 4),
        }, 0, 0);
        _subKeys.BackColor = Theme.Surface;
        _subKeys.ForeColor = Theme.Text;
        _subKeys.DoubleClick += async (_, _) => await OpenSelectedSubKeyAsync();
        _subKeys.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await OpenSelectedSubKeyAsync();
            }
        };
        keysLayout.Controls.Add(_subKeys, 0, 1);
        keysCard.Controls.Add(keysLayout);
        split.Panel1.Controls.Add(keysCard);

        var valuesCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(2), Margin = new Padding(0) };
        _values.Dock = DockStyle.Fill;
        _values.Columns.Add(new DataGridViewTextBoxColumn { Name = "Path", HeaderText = "Key", FillWeight = 34, Visible = false });
        _values.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Name", FillWeight = 26 });
        _values.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Type", FillWeight = 14 });
        _values.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Value", FillWeight = 60 });
        _values.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _values.ReadOnly = true;
        _values.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            var value = Convert.ToString(_values.Rows[e.RowIndex].Cells["Value"].Value) ?? string.Empty;
            if (value.Length > 0)
            {
                Clipboard.SetText(value);
                _statusLabel.Text = "Value copied to the clipboard.";
            }
        };
        valuesCard.Controls.Add(_values);
        split.Panel2.Controls.Add(valuesCard);
        layout.Controls.Add(split, 0, 2);

        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 3);

        _open.Click += async (_, _) => await OpenAsync();
        _up.Click += async (_, _) => await GoUpAsync();
        _refresh.Click += async (_, _) => await OpenAsync(_currentHive, _currentSubKey);
        _find.Click += async (_, _) => await SearchAsync();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _subKeys.Items.Clear();
        _values.Rows.Clear();
        _currentSubKey = string.Empty;
        _path.Text = string.Empty;
        _pathLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then open a registry key."
            : "Open a hive to browse the remote registry (read-only).";
    }

    private async Task OpenAsync()
    {
        await OpenAsync(_hive.SelectedItem as string ?? Hives[0], _path.Text.Trim());
    }

    private async Task OpenAsync(string hive, string subKey)
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        var clean = NormalizeSubKey(subKey);
        _open.Enabled = false;
        _statusLabel.Text = $"Opening {hive}\\{clean}…";
        _setStatus(_statusLabel.Text);

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var info = await service.GetRegistryKeyAsync(hive, clean, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _currentHive = hive;
            _currentSubKey = clean;
            _path.Text = clean;
            _currentHive = hive;
            _hive.SelectedItem = hive;
            _pathLabel.Text = $"{hive}\\{clean}";
            _values.Columns["Path"]!.Visible = false;

            _subKeys.BeginUpdate();
            _subKeys.Items.Clear();
            foreach (var name in info.SubKeys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                _subKeys.Items.Add(name);
            }

            _subKeys.EndUpdate();

            _values.Rows.Clear();
            foreach (var value in info.Values.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase))
            {
                _values.Rows.Add(string.Empty, value.Name.Length == 0 ? "(Default)" : value.Name, value.Type, value.Value);
            }

            _statusLabel.Text = $"{info.SubKeys.Count} subkey(s), {info.Values.Count} value(s) in {hive}\\{clean}.";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not open the key: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _open.Enabled = true;
        }
    }

    private async Task OpenSelectedSubKeyAsync()
    {
        if (_subKeys.SelectedItem is not string name)
        {
            return;
        }

        var next = string.IsNullOrEmpty(_currentSubKey) ? name : $"{_currentSubKey}\\{name}";
        await OpenAsync(_currentHive, next);
    }

    private async Task GoUpAsync()
    {
        if (string.IsNullOrEmpty(_currentSubKey))
        {
            return;
        }

        var index = _currentSubKey.LastIndexOf('\\');
        var parent = index > 0 ? _currentSubKey[..index] : string.Empty;
        await OpenAsync(_currentHive, parent);
    }

    private async Task SearchAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            return;
        }

        var term = _search.Text.Trim();
        if (term.Length < 2)
        {
            _statusLabel.Text = "Enter at least two characters to search values.";
            return;
        }

        if (string.IsNullOrEmpty(_currentSubKey))
        {
            _statusLabel.Text = "Open a subkey first so the search covers a manageable scope.";
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _find.Enabled = false;
        _statusLabel.Text = $"Searching {_currentHive}\\{_currentSubKey} for \"{term}\"…";
        _setStatus(_statusLabel.Text);

        try
        {
            await _initializeServices();
            var service = _getService();
            if (service is null)
            {
                return;
            }

            var results = await service.SearchRegistryAsync(_currentHive, _currentSubKey, term, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _values.Columns["Path"]!.Visible = true;
            _values.Rows.Clear();
            foreach (var result in results
                .OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
            {
                _values.Rows.Add(result.Path, result.Name.Length == 0 ? "(Default)" : result.Name, result.Type, result.Value);
            }

            _statusLabel.Text = results.Count == 0
                ? $"No values matching \"{term}\" under {_currentHive}\\{_currentSubKey}."
                : $"{results.Count} matching value(s) under {_currentHive}\\{_currentSubKey}.";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Search failed: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _find.Enabled = true;
        }
    }

    private static string NormalizeSubKey(string subKey)
    {
        var trimmed = subKey.Trim().Trim('\\');
        foreach (var hive in Hives)
        {
            if (trimmed.StartsWith(hive + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed[(hive.Length + 1)..];
            }

            if (string.Equals(trimmed, hive, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }
        }

        return trimmed;
    }
}
