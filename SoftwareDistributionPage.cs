namespace CSLittleHelper;

/// <summary>
/// Software distribution page: the applications and classic program deployments
/// delivered to the client, the client's software distribution execution history,
/// and confirmed application actions (install, uninstall, repair, download content).
/// </summary>
internal sealed class SoftwareDistributionPage : Panel
{
    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;
    private readonly AuditService _auditService;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly ModernButton _refresh = new() { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _copy = new() { Text = "Copy report", Glyph = Theme.GlyphCopy, Width = 120, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _install = new() { Text = "Install", Glyph = Theme.GlyphPlay, Width = 110, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _uninstall = new() { Text = "Uninstall", Glyph = Theme.GlyphStop, Width = 120, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _repair = new() { Text = "Repair", Glyph = Theme.GlyphCog, Width = 110, Height = Theme.ButtonHeight, Enabled = false };
    private readonly ModernButton _download = new() { Text = "Download content", Glyph = Theme.GlyphCloud, Width = 160, Height = Theme.ButtonHeight, Enabled = false };
    private readonly Label _actionHint = new()
    {
        Text = "Actions apply to the application selected in the applications list.",
        AutoSize = true,
        ForeColor = Theme.TextSecondary,
        Font = Theme.Small,
    };

    private readonly BufferedGrid _applications = new();
    private readonly BufferedGrid _deployments = new();
    private readonly BufferedGrid _history = new();
    private readonly Label _applicationsTitle = new() { Text = "Applications", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true };
    private readonly Label _deploymentsTitle = new() { Text = "Deployments", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true };
    private readonly Label _historyTitle = new() { Text = "Execution history", Font = Theme.BodyStrong, ForeColor = Theme.Text, AutoSize = true };
    private readonly Label _statusLabel = new() { Text = "Select a computer, then load its software distribution details.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private List<ClientApplication> _applicationRows = [];
    private List<ClientDeployment> _deploymentRows = [];
    private List<ClientExecutionHistory> _historyRows = [];
    private CancellationTokenSource? _cts;

    public SoftwareDistributionPage(
        Func<ConfigMgrClientService> getService,
        Func<string?> getCurrentComputer,
        Action<string> setStatus,
        AuditService auditService)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;
        _auditService = auditService;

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
            RowCount = 5,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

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
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 256));

        var title = new Label
        {
            Text = "Software distribution",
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
        _refresh.Margin = new Padding(0, 0, 8, 0);
        _copy.Margin = new Padding(0);
        buttons.Controls.AddRange([_refresh, _copy]);

        toolbarLayout.Controls.Add(title, 0, 0);
        toolbarLayout.Controls.Add(buttons, 1, 0);
        toolbar.Controls.Add(toolbarLayout);
        layout.Controls.Add(toolbar, 0, 0);

        var actionBar = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 8, 16, 8) };
        var actionLayout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        _install.Margin = new Padding(0, 0, 8, 0);
        _uninstall.Margin = new Padding(0, 0, 8, 0);
        _repair.Margin = new Padding(0, 0, 8, 0);
        _download.Margin = new Padding(0, 0, 16, 0);
        _actionHint.Margin = new Padding(0);
        actionLayout.Controls.AddRange([_install, _uninstall, _repair, _download, _actionHint]);
        actionBar.Controls.Add(actionLayout);
        layout.Controls.Add(actionBar, 0, 1);

        _targetLabel.Dock = DockStyle.Fill;
        _targetLabel.AutoSize = false;
        _targetLabel.TextAlign = ContentAlignment.MiddleLeft;
        _targetLabel.Margin = new Padding(4, 0, 0, 0);
        _targetLabel.Text = "No computer selected.";
        layout.Controls.Add(_targetLabel, 0, 2);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Page,
            Margin = new Padding(0),
        };
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 42));

        var topSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            BackColor = Theme.Page,
            Margin = new Padding(0),
        };
        topSplit.SizeChanged += (_, _) =>
        {
            if (topSplit.Width > 700)
            {
                var distance = Math.Max(380, (int)(topSplit.Width * 0.6));
                if (topSplit.SplitterDistance != distance)
                {
                    topSplit.SplitterDistance = distance;
                }
            }
        };

        var applicationsCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 10, 10), Margin = new Padding(0) };
        var applicationsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        applicationsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        applicationsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _applicationsTitle.Margin = new Padding(2, 0, 0, 4);
        applicationsLayout.Controls.Add(_applicationsTitle, 0, 0);

        _applications.Dock = DockStyle.Fill;
        _applications.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Application", FillWeight = 30, SortMode = DataGridViewColumnSortMode.Automatic });
        _applications.Columns.Add(new DataGridViewTextBoxColumn { Name = "InstallState", HeaderText = "State", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _applications.Columns.Add(new DataGridViewTextBoxColumn { Name = "Applicability", HeaderText = "Applicable", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _applications.Columns.Add(new DataGridViewTextBoxColumn { Name = "Resolved", HeaderText = "Resolved", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _applications.Columns.Add(new DataGridViewTextBoxColumn { Name = "AllowedActions", HeaderText = "Allowed actions", FillWeight = 16, SortMode = DataGridViewColumnSortMode.Automatic });
        _applications.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastEval", HeaderText = "Last evaluation", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _applications.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastInstall", HeaderText = "Last install", FillWeight = 12, SortMode = DataGridViewColumnSortMode.Automatic });
        _applications.SelectionChanged += (_, _) => UpdateActionButtons();
        _applications.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                CopyCell(_applications, e.RowIndex, "Name");
            }
        };
        applicationsLayout.Controls.Add(_applications, 0, 1);
        applicationsCard.Controls.Add(applicationsLayout);
        topSplit.Panel1.Controls.Add(applicationsCard);

        var deploymentsCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 10, 10), Margin = new Padding(0) };
        var deploymentsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        deploymentsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        deploymentsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _deploymentsTitle.Margin = new Padding(2, 0, 0, 4);
        deploymentsLayout.Controls.Add(_deploymentsTitle, 0, 0);

        _deployments.Dock = DockStyle.Fill;
        _deployments.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Package", FillWeight = 22, SortMode = DataGridViewColumnSortMode.Automatic });
        _deployments.Columns.Add(new DataGridViewTextBoxColumn { Name = "AdvertisementId", HeaderText = "Advertisement", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _deployments.Columns.Add(new DataGridViewTextBoxColumn { Name = "PackageId", HeaderText = "Package id", FillWeight = 14, SortMode = DataGridViewColumnSortMode.Automatic });
        _deployments.Columns.Add(new DataGridViewTextBoxColumn { Name = "Mandatory", HeaderText = "Mandatory", FillWeight = 9, SortMode = DataGridViewColumnSortMode.Automatic });
        _deployments.Columns.Add(new DataGridViewTextBoxColumn { Name = "ActiveTime", HeaderText = "Active from", FillWeight = 13, SortMode = DataGridViewColumnSortMode.Automatic });
        _deployments.Columns.Add(new DataGridViewTextBoxColumn { Name = "CommandLine", HeaderText = "Command line", FillWeight = 24, SortMode = DataGridViewColumnSortMode.Automatic });
        _deployments.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                CopyCell(_deployments, e.RowIndex, "CommandLine");
            }
        };
        deploymentsLayout.Controls.Add(_deployments, 0, 1);
        deploymentsCard.Controls.Add(deploymentsLayout);
        topSplit.Panel2.Controls.Add(deploymentsCard);

        content.Controls.Add(topSplit, 0, 0);

        var historyCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(10, 8, 10, 10), Margin = new Padding(0) };
        var historyLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface };
        historyLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        historyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _historyTitle.Margin = new Padding(2, 0, 0, 4);
        historyLayout.Controls.Add(_historyTitle, 0, 0);

        _history.Dock = DockStyle.Fill;
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "RunStartTime", HeaderText = "Run", FillWeight = 16, SortMode = DataGridViewColumnSortMode.Automatic });
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "State", HeaderText = "State", FillWeight = 16, SortMode = DataGridViewColumnSortMode.Automatic });
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "ProgramId", HeaderText = "Program", FillWeight = 16, SortMode = DataGridViewColumnSortMode.Automatic });
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "User", HeaderText = "User", FillWeight = 18, SortMode = DataGridViewColumnSortMode.Automatic });
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "ResultCode", HeaderText = "Code", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "ResultReason", HeaderText = "Reason", FillWeight = 24, SortMode = DataGridViewColumnSortMode.Automatic });
        _history.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                CopyCell(_history, e.RowIndex, "ResultReason");
            }
        };
        historyLayout.Controls.Add(_history, 0, 1);
        historyCard.Controls.Add(historyLayout);
        content.Controls.Add(historyCard, 0, 1);

        layout.Controls.Add(content, 0, 3);

        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 4);

        _refresh.Click += async (_, _) => await LoadAsync();
        _copy.Click += (_, _) => CopyReport();
        _install.Click += async (_, _) => await RunActionAsync("Install");
        _uninstall.Click += async (_, _) => await RunActionAsync("Uninstall");
        _repair.Click += async (_, _) => await RunActionAsync("Repair");
        _download.Click += async (_, _) => await RunActionAsync("DownloadContents");

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _applicationRows = [];
        _deploymentRows = [];
        _historyRows = [];
        _applications.Rows.Clear();
        _deployments.Rows.Clear();
        _history.Rows.Clear();
        _copy.Enabled = false;
        UpdateActionButtons();

        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected. Search for a computer first."
            : $"Target: {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then load its software distribution details."
            : "Refresh to read the applications, deployments and execution history.";
    }

    private async Task LoadAsync()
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

        _refresh.Enabled = false;
        SetActionButtonsEnabled(false);
        _statusLabel.Text = $"Reading the software distribution from {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var service = _getService();
            var applicationsTask = Task.Run(() => service.ReadApplications(computer), ct);
            var deploymentsTask = Task.Run(() => service.ReadDeployments(computer), ct);
            var historyTask = Task.Run(() => service.ReadExecutionHistory(computer), ct);

            var applications = await applicationsTask;
            var deployments = await deploymentsTask;
            var history = await historyTask;
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _applicationRows = applications.ToList();
            _deploymentRows = deployments.ToList();
            _historyRows = history.ToList();
            DisplayApplications();
            DisplayDeployments();
            DisplayHistory();

            _copy.Enabled = _applicationRows.Count > 0 || _deploymentRows.Count > 0 || _historyRows.Count > 0;
            _statusLabel.Text = $"{_applicationRows.Count} application(s), {_deploymentRows.Count} deployment(s), {_historyRows.Count} history entry(ies) read from {computer}.";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not read the software distribution: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _refresh.Enabled = true;
            UpdateActionButtons();
        }
    }

    private void DisplayApplications()
    {
        _applications.SuspendLayout();
        _applications.Rows.Clear();
        foreach (var application in _applicationRows)
        {
            var index = _applications.Rows.Add(
                application.Name,
                application.InstallState,
                application.ApplicabilityState,
                application.ResolvedState,
                application.AllowedActions,
                application.LastEvaluation,
                application.LastInstall);
            _applications.Rows[index].Tag = application;

            if (application.InstallState.Equals("Installed", StringComparison.OrdinalIgnoreCase))
            {
                _applications.Rows[index].DefaultCellStyle.ForeColor = Theme.Success;
            }
            else if (application.ApplicabilityState.Equals("NotApplicable", StringComparison.OrdinalIgnoreCase) ||
                application.ApplicabilityState.Equals("NotApplicableContent", StringComparison.OrdinalIgnoreCase))
            {
                _applications.Rows[index].DefaultCellStyle.ForeColor = Theme.TextSecondary;
            }
            else if (application.InProgressActions.Length > 0)
            {
                _applications.Rows[index].DefaultCellStyle.ForeColor = Theme.Warning;
            }
        }

        _applications.ResumeLayout();
        _applicationsTitle.Text = $"Applications ({_applicationRows.Count})";
    }

    private void DisplayDeployments()
    {
        _deployments.SuspendLayout();
        _deployments.Rows.Clear();
        foreach (var deployment in _deploymentRows)
        {
            var index = _deployments.Rows.Add(
                deployment.Name,
                deployment.AdvertisementId,
                deployment.PackageId,
                deployment.Mandatory,
                deployment.ActiveTime,
                deployment.CommandLine);
            _deployments.Rows[index].Tag = deployment;

            if (deployment.Mandatory.Equals("Yes", StringComparison.OrdinalIgnoreCase))
            {
                _deployments.Rows[index].DefaultCellStyle.ForeColor = Theme.Text;
            }
            else
            {
                _deployments.Rows[index].DefaultCellStyle.ForeColor = Theme.TextSecondary;
            }
        }

        _deployments.ResumeLayout();
        _deploymentsTitle.Text = _deploymentRows.Count == 0
            ? "Deployments (none on this client)"
            : $"Deployments ({_deploymentRows.Count})";
    }

    private void DisplayHistory()
    {
        _history.SuspendLayout();
        _history.Rows.Clear();
        foreach (var entry in _historyRows)
        {
            var index = _history.Rows.Add(
                entry.RunStartTime,
                entry.State,
                entry.ProgramId,
                entry.User,
                entry.ResultCode,
                entry.ResultReason);
            _history.Rows[index].Tag = entry;

            if (entry.State.Equals("Success", StringComparison.OrdinalIgnoreCase))
            {
                _history.Rows[index].DefaultCellStyle.ForeColor = Theme.Success;
            }
            else if (entry.State.Length > 0)
            {
                _history.Rows[index].DefaultCellStyle.ForeColor = Theme.Warning;
            }
        }

        _history.ResumeLayout();
        _historyTitle.Text = _historyRows.Count == 0
            ? "Execution history (none on this client)"
            : $"Execution history ({_historyRows.Count})";
    }

    private ClientApplication? SelectedApplication =>
        _applications.CurrentRow?.Tag as ClientApplication;

    private void UpdateActionButtons()
    {
        var application = SelectedApplication;
        SetActionButtonsEnabled(application is not null && !string.IsNullOrWhiteSpace(_getCurrentComputer()));
    }

    private void SetActionButtonsEnabled(bool enabled)
    {
        _install.Enabled = enabled;
        _uninstall.Enabled = enabled;
        _repair.Enabled = enabled;
        _download.Enabled = enabled;
    }

    private async Task RunActionAsync(string action)
    {
        var computer = _getCurrentComputer();
        if (string.IsNullOrWhiteSpace(computer))
        {
            _statusLabel.Text = "Select a computer first.";
            return;
        }

        var application = SelectedApplication;
        if (application is null)
        {
            _statusLabel.Text = "Select an application first.";
            return;
        }

        var label = ActionLabel(action);
        if (!IsActionAllowed(application, action))
        {
            _statusLabel.Text = $"The client does not allow '{label}' for {application.Name}. Allowed actions: {DescribeAllowedActions(application)}.";
            _setStatus(_statusLabel.Text);
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"{label} \"{application.Name}\" on {computer}?\n\n" +
            $"Revision {application.Revision}, current state {application.InstallState}. " +
            "The Configuration Manager client enforces the request immediately with normal priority and does not request a restart.\n\n" +
            "Required deployments can be enforced again by policy after the action.",
            $"{label} application",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (confirm != DialogResult.Yes)
        {
            _statusLabel.Text = $"{label} cancelled.";
            return;
        }

        _refresh.Enabled = false;
        SetActionButtonsEnabled(false);
        _statusLabel.Text = $"Requesting '{label}' for {application.Name} on {computer}…";
        _setStatus(_statusLabel.Text);

        string result;
        try
        {
            var service = _getService();
            result = await Task.Run(() => service.RunApplicationAction(
                computer,
                action,
                application.Id,
                application.Revision,
                application.MachineTarget.Equals("Yes", StringComparison.OrdinalIgnoreCase)));
            _auditService.Record(
                $"Application {label.ToLowerInvariant()}",
                computer,
                application.Id,
                Environment.UserName,
                Environment.MachineName,
                $"{application.Name} (revision {application.Revision}): {result}");
            _statusLabel.Text = result;
            _setStatus(result);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"{label} failed: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _refresh.Enabled = true;
            UpdateActionButtons();
        }

        await LoadAsync();
    }

    private static string ActionLabel(string action) => action switch
    {
        "Install" => "Install",
        "Uninstall" => "Uninstall",
        "Repair" => "Repair",
        "DownloadContents" => "Download content for",
        _ => action,
    };

    private static bool IsActionAllowed(ClientApplication application, string action)
    {
        var allowed = application.AllowedActions;
        if (allowed.Length == 0)
        {
            return false;
        }

        return action switch
        {
            "Install" => allowed.Contains("Install", StringComparison.OrdinalIgnoreCase),
            "Uninstall" => allowed.Contains("Uninstall", StringComparison.OrdinalIgnoreCase),
            "Repair" => allowed.Contains("Repair", StringComparison.OrdinalIgnoreCase),
            "DownloadContents" => allowed.Contains("Download", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private static string DescribeAllowedActions(ClientApplication application) =>
        application.AllowedActions.Length == 0 ? "none reported" : application.AllowedActions;

    private void CopyCell(BufferedGrid grid, int rowIndex, string columnName)
    {
        var value = Convert.ToString(grid.Rows[rowIndex].Cells[columnName].Value) ?? string.Empty;
        if (value.Length == 0)
        {
            return;
        }

        Clipboard.SetText(value);
        _statusLabel.Text = $"{columnName} copied to the clipboard.";
    }

    private void CopyReport()
    {
        if (_applicationRows.Count == 0 && _deploymentRows.Count == 0 && _historyRows.Count == 0)
        {
            return;
        }

        var computer = _getCurrentComputer();
        var lines = new List<string>
        {
            $"Software distribution - {computer}",
            $"Captured {DateTime.Now:yyyy-MM-dd HH:mm}",
            string.Empty,
            $"Applications ({_applicationRows.Count})",
        };
        lines.AddRange(_applicationRows.Select(application =>
            $"{application.Name}\t{application.InstallState}\t{application.ApplicabilityState}\t{application.ResolvedState}\tAllowed: {DescribeAllowedActions(application)}\tEvaluated: {application.LastEvaluation}\tInstalled: {application.LastInstall}"));

        lines.Add(string.Empty);
        lines.Add($"Deployments ({_deploymentRows.Count})");
        lines.AddRange(_deploymentRows.Select(deployment =>
            $"{deployment.Name}\t{deployment.AdvertisementId}\t{deployment.PackageId}\tMandatory: {deployment.Mandatory}\tActive: {deployment.ActiveTime}\t{deployment.CommandLine}"));

        lines.Add(string.Empty);
        lines.Add($"Execution history ({_historyRows.Count})");
        lines.AddRange(_historyRows.Select(entry =>
            $"{entry.RunStartTime}\t{entry.State}\t{entry.ProgramId}\t{entry.User}\t{entry.ResultCode}\t{entry.ResultReason}"));

        Clipboard.SetText(string.Join(Environment.NewLine, lines));
        _statusLabel.Text = "Software distribution report copied to the clipboard.";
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
