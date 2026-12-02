using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// PowerShell Runner page - script editor, library, and output pane.
/// </summary>
internal sealed class PowerShellRunnerPage : Panel
{
    private readonly Func<ClientCenterConnectionSettings> _connection;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly Func<Task> _refreshCurrentView;
    private readonly AuditService _auditService;

    private readonly ScriptEditor _editor = new();
    private readonly ListBox _scriptList = new();
    private readonly RichTextBox _output = new();
    private readonly Label _outputLabel = new();
    private readonly Label _connectionStatus = new() { AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.Small };
    private readonly ModernButton _runButton = new() { Text = "Run script", Kind = ButtonKind.Primary, Glyph = Theme.GlyphPlay, Width = 110, Height = Theme.ButtonHeight };
    private readonly ModernButton _stopButton = new() { Text = "Stop", Kind = ButtonKind.Danger, Glyph = Theme.GlyphStop, Width = 80, Height = Theme.ButtonHeight, Enabled = false, Visible = false };
    private readonly ModernButton _testConnectionButton = new() { Text = "Test Connection", Kind = ButtonKind.Secondary, Glyph = Theme.GlyphPing, Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _saveButton = new() { Text = "Save", Glyph = Theme.GlyphSave, Width = 80, Height = Theme.ButtonHeight };
    private readonly ModernButton _openScriptButton = new() { Text = "Open .ps1", Glyph = Theme.GlyphFolder, Width = 100, Height = Theme.ButtonHeight };
    private readonly ModernButton _exportScriptButton = new() { Text = "Export .ps1", Glyph = Theme.GlyphSave, Width = 100, Height = Theme.ButtonHeight };
    private readonly ModernButton _newButton = new() { Text = "New", Glyph = Theme.GlyphNew, Width = 80, Height = Theme.ButtonHeight };
    private readonly ModernButton _deleteButton = new() { Text = "Delete", Kind = ButtonKind.Danger, Glyph = Theme.GlyphDelete, Width = 80, Height = Theme.ButtonHeight };
    private readonly ModernButton _clearOutputButton = new() { Text = "Clear output", Glyph = Theme.GlyphClear, Width = 110, Height = Theme.ButtonHeight };
    private readonly ModernButton _copyOutputButton = new() { Text = "Copy output", Glyph = Theme.GlyphCopy, Width = 110, Height = Theme.ButtonHeight };
    private readonly ComboBox _timeoutCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
    private readonly CheckBox _requireConfirmCheck = new() { Text = "Confirm before run", AutoSize = true };
    private readonly Label _statusLabel = new() { Text = "Ready", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private PowerShellScript? _currentScript;
    private ScriptRunnerService? _runner;
    private CancellationTokenSource? _cts;
    private bool _updatingScriptList;
    private bool _loadingScript;
    private bool _scriptIsSaved;
    private bool _isDirty;

    public PowerShellRunnerPage(Func<ClientCenterConnectionSettings> connection, Func<string?> getCurrentComputer, Action<string> setStatus, Func<Task> refreshCurrentView, AuditService auditService)
    {
        _connection = connection;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;
        _refreshCurrentView = refreshCurrentView;
        _auditService = auditService;

        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
        LoadScripts();
        UpdateConnectionStatus();
    }

    private void Build()
    {
        var mainSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 280,
            BackColor = Theme.Page,
        };
        mainSplit.SizeChanged += (_, _) =>
        {
            var maxDistance = mainSplit.ClientSize.Width - mainSplit.SplitterWidth - 25;
            if (maxDistance >= 25)
            {
                mainSplit.SplitterDistance = Math.Clamp((int)(mainSplit.ClientSize.Width * 0.22), Math.Min(220, maxDistance), maxDistance);
            }
        };

        // LEFT: Script library
        var leftCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0) };
        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Surface };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));

        var libHeader = new Label { Text = "  Script Library", Dock = DockStyle.Fill, Font = Theme.BodyStrong, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, BackColor = Theme.Surface };
        leftLayout.Controls.Add(libHeader, 0, 0);

        _scriptList.Dock = DockStyle.Fill;
        _scriptList.BorderStyle = BorderStyle.None;
        _scriptList.BackColor = Theme.Surface;
        _scriptList.ForeColor = Theme.Text;
        _scriptList.Font = Theme.BodyMedium;
        _scriptList.IntegralHeight = false;
        _scriptList.SelectedIndexChanged += OnScriptSelected;
        leftLayout.Controls.Add(_scriptList, 0, 1);

        var libToolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(8, 4, 8, 4) };
        _newButton.Click += (_, _) => NewScript();
        _deleteButton.Click += async (_, _) => await DeleteScriptAsync();
        libToolbar.Controls.AddRange([_newButton, _deleteButton]);
        leftLayout.Controls.Add(libToolbar, 0, 2);

        leftCard.Controls.Add(leftLayout);
        mainSplit.Panel1.Controls.Add(leftCard);

        // RIGHT: Editor + Output
        var rightSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterDistance = 400,
            BackColor = Theme.Page,
        };
        rightSplit.SizeChanged += (_, _) =>
        {
            var maxDistance = rightSplit.ClientSize.Height - rightSplit.SplitterWidth - 25;
            if (maxDistance >= 25)
            {
                rightSplit.SplitterDistance = Math.Clamp((int)(rightSplit.ClientSize.Height * 0.52), Math.Min(220, maxDistance), maxDistance);
            }
        };

        // Editor area
        var editorCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0) };
        var editorLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Surface };
        editorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));

        var editorHeader = new Label { Text = "  Script Editor", Dock = DockStyle.Fill, Font = Theme.BodyStrong, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, BackColor = Theme.Surface };
        editorLayout.Controls.Add(editorHeader, 0, 0);

        _editor.Dock = DockStyle.Fill;
        _editor.Margin = new Padding(0, 0, 0, 4);
        _editor.TextChanged += (_, _) => OnEditorChanged();
        _timeoutCombo.SelectedIndexChanged += (_, _) => MarkEditorChanged();
        _requireConfirmCheck.CheckedChanged += (_, _) => MarkEditorChanged();
        editorLayout.Controls.Add(_editor, 0, 1);

        var editorToolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = true, AutoScroll = true, BackColor = Theme.Surface, Padding = new Padding(8, 4, 8, 4) };
        _timeoutCombo.Items.AddRange(new object[] { "30s", "60s", "120s", "300s", "600s" });
        _timeoutCombo.SelectedIndex = 2;
        _requireConfirmCheck.Checked = true;
        _requireConfirmCheck.ForeColor = Theme.TextSecondary;
        _requireConfirmCheck.Font = Theme.Small;
        _saveButton.Click += (_, _) => SaveScript();
        _openScriptButton.Click += (_, _) => OpenScript();
        _exportScriptButton.Click += (_, _) => ExportScript();
        _runButton.Click += async (_, _) => await RunScriptAsync();
        _stopButton.Click += (_, _) => _cts?.Cancel();
        _testConnectionButton.Click += async (_, _) => await TestConnectionAsync();
        editorToolbar.Controls.AddRange([_runButton, _stopButton, _testConnectionButton, _saveButton, _exportScriptButton, _openScriptButton, _timeoutCombo, _requireConfirmCheck]);
        editorLayout.Controls.Add(editorToolbar, 0, 2);

        editorCard.Controls.Add(editorLayout);
        rightSplit.Panel1.Controls.Add(editorCard);

        // Output area
        var outputCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0) };
        var outputLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Surface };
        outputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        outputLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        outputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        var outputHeader = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(12, 6, 8, 4) };
        _outputLabel.Text = "Output";
        _outputLabel.Font = Theme.BodyStrong;
        _outputLabel.ForeColor = Theme.Text;
        _outputLabel.AutoSize = true;
        _outputLabel.Margin = new Padding(0, 2, 12, 0);
        _statusLabel.Margin = new Padding(0, 4, 0, 0);
        _connectionStatus.Margin = new Padding(12, 4, 0, 0);
        outputHeader.Controls.AddRange([_outputLabel, _statusLabel, _connectionStatus]);
        outputLayout.Controls.Add(outputHeader, 0, 0);

        _output.Dock = DockStyle.Fill;
        _output.BackColor = Theme.LogBack;
        _output.ForeColor = Theme.LogText;
        _output.Font = new Font("Cascadia Code", 9.5F);
        _output.BorderStyle = BorderStyle.None;
        _output.ReadOnly = true;
        _output.Margin = new Padding(4, 0, 4, 4);
        _output.WordWrap = false;
        outputLayout.Controls.Add(_output, 0, 1);

        var outputToolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Theme.Surface, Padding = new Padding(8, 2, 8, 2) };
        _clearOutputButton.Click += (_, _) => _output.Clear();
        _copyOutputButton.Click += (_, _) => CopyOutput();
        outputToolbar.Controls.AddRange([_copyOutputButton, _clearOutputButton]);
        outputLayout.Controls.Add(outputToolbar, 0, 2);

        outputCard.Controls.Add(outputLayout);
        rightSplit.Panel2.Controls.Add(outputCard);

        mainSplit.Panel2.Controls.Add(rightSplit);
        Controls.Add(mainSplit);
    }

    private void UpdateConnectionStatus()
    {
        var connection = _connection();
        var scheme = connection.UseSsl ? "https" : "http";
        var auth = connection.UsesExplicitCredentials
            ? $"{connection.UserName}"
            : "Current Windows account";
        _connectionStatus.Text = $"{auth} · WinRM {scheme}://{connection.Port}";
        _connectionStatus.ForeColor = Theme.TextMuted;
    }

    private async Task TestConnectionAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _setStatus("Select a computer first.");
            _output.AppendText(">>> No computer selected. Search for a computer first.\n");
            _output.ScrollToCaret();
            return;
        }

        _testConnectionButton.Enabled = false;
        _statusLabel.Text = "Testing connection…";
        _output.AppendText($">>> Testing WinRM connection to {computer}…\n");
        _output.ScrollToCaret();

        try
        {
            using var runner = new ScriptRunnerService(_connection(), computer);
            var result = await runner.TestConnectionAsync();

            if (result == "OK")
            {
                _statusLabel.Text = "Connection OK";
                _output.AppendText($"<<< WinRM connection to {computer} is working.\n");
                _setStatus($"Connection to {computer} verified.");
            }
            else
            {
                _statusLabel.Text = "Connection failed";
                _output.SelectionColor = Theme.Warning;
                _output.AppendText($"<<< Connection failed: {result}\n");
                _output.SelectionColor = Theme.LogText;
                _setStatus($"Connection to {computer} failed: {result}");
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = "Connection error";
            _output.SelectionColor = Theme.Danger;
            _output.AppendText($"<<< Connection error: {ex.Message}\n");
            _output.SelectionColor = Theme.LogText;
            _setStatus($"Connection error: {ex.Message}");
        }
        finally
        {
            _testConnectionButton.Enabled = true;
            _output.ScrollToCaret();
        }
    }

    private async Task RunScriptAsync()
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _setStatus("Select a computer first.");
            _output.AppendText(">>> No computer selected. Search for a computer first.\n");
            _output.ScrollToCaret();
            return;
        }

        var scriptToRun = CreateEditorScript();
        if (scriptToRun == null || string.IsNullOrWhiteSpace(scriptToRun.Script))
        {
            _setStatus("No script to run.");
            _output.AppendText(">>> No script to run.\n");
            _output.ScrollToCaret();
            return;
        }

        if (_requireConfirmCheck.Checked)
        {
            if (!ConfirmScriptExecution(scriptToRun, computer))
            {
                return;
            }
        }

        _runButton.Enabled = false;
        _saveButton.Enabled = false;
        _openScriptButton.Enabled = false;
        _exportScriptButton.Enabled = false;
        _scriptList.Enabled = false;
        _editor.Enabled = false;
        _stopButton.Enabled = true;
        _stopButton.Visible = true;
        _testConnectionButton.Enabled = false;
        _clearOutputButton.Enabled = false;
        _copyOutputButton.Enabled = false;
        _outputLabel.Text = $"Running on {computer}…";
        _statusLabel.Text = "Executing…";
        _output.AppendText($"\n>>> Executing '{scriptToRun.Name}' on {computer} at {DateTime.Now:HH:mm:ss}\n");
        _output.ScrollToCaret();

        _cts = new CancellationTokenSource();
        var timeout = GetTimeoutSeconds();
        _cts.CancelAfter(TimeSpan.FromSeconds(timeout));
        var runStartedUtc = DateTime.UtcNow;

        try
        {
            _runner = new ScriptRunnerService(_connection(), computer);
            var result = await _runner.ExecuteAsync(scriptToRun, _cts.Token);

            RecordScriptAudit(computer, scriptToRun.Name, result.Success ? "success" : "failed", result.Duration);

            _outputLabel.Text = result.Success ? "Output (Success)" : "Output (Failed)";
            _statusLabel.Text = result.Success ? $"Completed in {result.Duration.TotalSeconds:F1}s" : $"Failed after {result.Duration.TotalSeconds:F1}s";

            if (!string.IsNullOrEmpty(result.Output))
            {
                _output.AppendText(result.Output);
                if (!result.Output.EndsWith("\n"))
                {
                    _output.AppendText("\n");
                }
            }

            if (!string.IsNullOrEmpty(result.Error))
            {
                _output.SelectionColor = Theme.Warning;
                _output.AppendText(result.Error);
                if (!result.Error.EndsWith("\n"))
                {
                    _output.AppendText("\n");
                }

                _output.SelectionColor = Theme.LogText;
            }

            _output.AppendText($"<<< Exit code: {result.ExitCode} | Duration: {result.Duration.TotalSeconds:F1}s\n");
        }
        catch (OperationCanceledException)
        {
            RecordScriptAudit(computer, scriptToRun.Name, "cancelled", DateTime.UtcNow - runStartedUtc);
            _outputLabel.Text = "Output (Cancelled)";
            _statusLabel.Text = "Execution cancelled or timed out";
            _output.SelectionColor = Theme.Warning;
            _output.AppendText("\n>>> Execution cancelled or timed out.\n");
            _output.SelectionColor = Theme.LogText;
        }
        catch (Exception ex)
        {
            RecordScriptAudit(computer, scriptToRun.Name, $"failed ({ex.GetType().Name})", DateTime.UtcNow - runStartedUtc);
            _outputLabel.Text = "Output (Error)";
            _statusLabel.Text = "Error";
            _output.SelectionColor = Theme.Danger;
            _output.AppendText($"\n>>> Error: {ex.Message}\n");
            _output.SelectionColor = Theme.LogText;
        }
        finally
        {
            _runButton.Enabled = true;
            _saveButton.Enabled = true;
            _openScriptButton.Enabled = true;
            _exportScriptButton.Enabled = true;
            _scriptList.Enabled = true;
            _editor.Enabled = true;
            _stopButton.Enabled = false;
            _stopButton.Visible = false;
            _testConnectionButton.Enabled = true;
            _clearOutputButton.Enabled = true;
            _copyOutputButton.Enabled = true;
            _runner?.Dispose();
            _runner = null;
            _cts?.Dispose();
            _cts = null;
            _output.ScrollToCaret();
        }
    }

    private void RecordScriptAudit(string computer, string scriptName, string outcome, TimeSpan duration)
    {
        _auditService.Record(
            action: "PowerShellScriptExecuted",
            targetAccount: computer,
            targetDn: computer,
            performedBy: Environment.UserName,
            fromMachine: Environment.MachineName,
            details: $"{outcome}: script '{scriptName}' completed in {duration.TotalSeconds:F1}s");
    }

    private int GetTimeoutSeconds() => _timeoutCombo.SelectedIndex switch
    {
        0 => 30,
        1 => 60,
        2 => 120,
        3 => 300,
        4 => 600,
        _ => 120,
    };

    private void CopyOutput()
    {
        if (string.IsNullOrEmpty(_output.Text))
        {
            return;
        }

        ClipboardHelper.TryCopy(_output.Text);
        _statusLabel.Text = "Output copied to clipboard";
    }

    private void LoadScripts(string? preferredName = null)
    {
        _updatingScriptList = true;
        _scriptList.BeginUpdate();
        try
        {
            _scriptList.Items.Clear();
            foreach (var script in ScriptRepository.Load().OrderBy(s => s.Name))
            {
                _scriptList.Items.Add(script);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not load the script library.\n\n{ex.Message}", "Script library", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _scriptList.EndUpdate();
            _updatingScriptList = false;
        }

        var scripts = _scriptList.Items.Cast<object>().OfType<PowerShellScript>().ToArray();
        var selected = scripts.FirstOrDefault(script => string.Equals(script.Name, preferredName ?? _currentScript?.Name, StringComparison.OrdinalIgnoreCase))
            ?? scripts.FirstOrDefault();
        _updatingScriptList = true;
        try
        {
            if (selected is not null)
            {
                _scriptList.SelectedItem = selected;
                LoadScript(selected);
            }
            else
            {
                _scriptList.SelectedIndex = -1;
                LoadNewScript();
            }
        }
        finally
        {
            _updatingScriptList = false;
        }
    }

    private void OnScriptSelected(object? sender, EventArgs e)
    {
        if (_updatingScriptList || _scriptList.SelectedItem is not PowerShellScript script || ReferenceEquals(script, _currentScript))
        {
            return;
        }

        if (!ResolveUnsavedChanges())
        {
            RestoreCurrentSelection();
            return;
        }

        LoadScript(script);
    }

    private void NewScript()
    {
        if (!ResolveUnsavedChanges())
        {
            return;
        }

        _updatingScriptList = true;
        try
        {
            _scriptList.SelectedIndex = -1;
        }
        finally
        {
            _updatingScriptList = false;
        }

        LoadNewScript();
        _editor.Focus();
    }

    private void LoadNewScript()
    {
        LoadScript(new PowerShellScript("New Script", "# Write your PowerShell script here\nWrite-Host 'Hello from' $env:COMPUTERNAME"), isSaved: false);
    }

    private void LoadScript(PowerShellScript script, bool isSaved = true)
    {
        _loadingScript = true;
        try
        {
            _currentScript = script;
            _scriptIsSaved = isSaved;
            _editor.Text = script.Script;
            _timeoutCombo.SelectedIndex = Math.Clamp(Array.IndexOf(new[] { 30, 60, 120, 300, 600 }, script.TimeoutSeconds), 0, 4);
            _requireConfirmCheck.Checked = script.RequireConfirmation;
            _runButton.Enabled = true;
            _saveButton.Enabled = true;
            _saveButton.Width = isSaved ? 80 : 132;
            _deleteButton.Enabled = isSaved;
            _saveButton.Text = isSaved ? "Save" : "Save to library";
            _isDirty = false;
            _statusLabel.Text = isSaved ? "Ready" : "New script · edit here, then save to library";
        }
        finally
        {
            _loadingScript = false;
        }
    }

    private void OnEditorChanged()
    {
        MarkEditorChanged();
    }

    private void MarkEditorChanged()
    {
        if (!_loadingScript && _currentScript is not null)
        {
            _isDirty = true;
            _statusLabel.Text = "Unsaved changes";
        }
    }

    private void SaveScript()
    {
        if (_currentScript is null)
        {
            return;
        }

        var name = _currentScript.Name;
        if (!_scriptIsSaved)
        {
            name = PromptDialog.Show(this, "Save Script", "Enter a name for this script:")?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }
        }

        var script = CreateEditorScript();
        if (script is null)
        {
            return;
        }

        script.Name = name;
        script.ModifiedUtc = DateTime.UtcNow;
        try
        {
            if (!_scriptIsSaved && ScriptRepository.GetByName(name) is not null)
            {
                var replace = MessageBox.Show(this, $"A script named '{name}' already exists. Replace it?", "Replace script", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (replace != DialogResult.Yes)
                {
                    return;
                }
            }

            ScriptRepository.AddOrUpdate(script);
            LoadScripts(name);
            _statusLabel.Text = $"Saved '{name}' to the script library";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save the script.\n\n{ex.Message}", "Script library", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private PowerShellScript? CreateEditorScript()
    {
        if (_currentScript is null)
        {
            return null;
        }

        return new PowerShellScript(_currentScript.Name, _editor.Text, _currentScript.Description)
        {
            Parameters = new Dictionary<string, string>(_currentScript.Parameters, StringComparer.OrdinalIgnoreCase),
            TimeoutSeconds = GetTimeoutSeconds(),
            RequireConfirmation = _requireConfirmCheck.Checked,
        };
    }

    private bool ResolveUnsavedChanges()
    {
        if (!_isDirty)
        {
            return true;
        }

        var choice = MessageBox.Show(this, "Save your changes before continuing?", "Unsaved script", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1);
        return choice switch
        {
            DialogResult.Yes => SaveCurrentScript(),
            DialogResult.No => true,
            _ => false,
        };
    }

    private bool SaveCurrentScript()
    {
        SaveScript();
        return !_isDirty;
    }

    private void RestoreCurrentSelection()
    {
        _updatingScriptList = true;
        try
        {
            if (_scriptIsSaved && _currentScript is not null)
            {
                _scriptList.SelectedItem = _scriptList.Items.Cast<object>().OfType<PowerShellScript>()
                    .FirstOrDefault(script => string.Equals(script.Name, _currentScript.Name, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                _scriptList.SelectedIndex = -1;
            }
        }
        finally
        {
            _updatingScriptList = false;
        }
    }

    private void OpenScript()
    {
        if (!ResolveUnsavedChanges())
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Open PowerShell script",
            Filter = "PowerShell scripts (*.ps1)|*.ps1|All files (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var script = new PowerShellScript(Path.GetFileNameWithoutExtension(dialog.FileName), File.ReadAllText(dialog.FileName));
            LoadScript(script, isSaved: false);
            _scriptList.SelectedIndex = -1;
            _editor.Focus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not open the script.\n\n{ex.Message}", "Open PowerShell script", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportScript()
    {
        if (_currentScript is null)
        {
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "Export PowerShell script",
            Filter = "PowerShell scripts (*.ps1)|*.ps1|All files (*.*)|*.*",
            DefaultExt = "ps1",
            AddExtension = true,
            FileName = $"{SafeFileName(_currentScript.Name)}.ps1",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, _editor.Text);
            _statusLabel.Text = $"Exported to {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not export the script.\n\n{ex.Message}", "Export PowerShell script", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task DeleteScriptAsync()
    {
        if (_currentScript == null || !ResolveUnsavedChanges())
        {
            return;
        }

        var confirm = MessageBox.Show(this, $"Delete script '{_currentScript.Name}'?", "Delete Script", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        try
        {
            ScriptRepository.Delete(_currentScript.Name);
            _isDirty = false;
            _currentScript = null;
            LoadScripts();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not delete the script.\n\n{ex.Message}", "Script library", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private bool ConfirmScriptExecution(PowerShellScript script, string computer)
    {
        using var dialog = new Form
        {
            Text = "Review PowerShell script",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable,
            MinimizeBox = false,
            MaximizeBox = true,
            MinimumSize = new Size(640, 420),
            Size = new Size(820, 620),
            BackColor = Theme.Page,
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(12),
            BackColor = Theme.Page,
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

        var details = new Label
        {
            Dock = DockStyle.Fill,
            Text = $"Review the complete script before running it.\nScript: {script.Name}    Target: {computer}",
            ForeColor = Theme.Text,
            Font = Theme.Body,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        var preview = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            DetectUrls = false,
            WordWrap = false,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.LogBack,
            ForeColor = Theme.LogText,
            Font = new Font("Cascadia Code", 9.5F),
            Text = script.Script,
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Theme.Page,
            Padding = new Padding(0, 6, 0, 0),
        };
        var run = new ModernButton
        {
            Text = $"Run on {computer}",
            Kind = ButtonKind.Danger,
            Width = 170,
            Height = Theme.ButtonHeight,
            DialogResult = DialogResult.Yes,
        };
        var cancel = new ModernButton
        {
            Text = "Cancel",
            Width = 100,
            Height = Theme.ButtonHeight,
            DialogResult = DialogResult.Cancel,
        };
        buttons.Controls.AddRange([run, cancel]);
        layout.Controls.Add(details, 0, 0);
        layout.Controls.Add(preview, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = cancel;
        dialog.CancelButton = cancel;

        return dialog.ShowDialog(this) == DialogResult.Yes;
    }

    private static string SafeFileName(string name)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        var safeName = new string(name.Select(character => invalidCharacters.Contains(character) ? '_' : character).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(safeName) ? "PowerShellScript" : safeName;
    }
}
