namespace CSLittleHelper;

/// <summary>
/// Policy and collections browser: the policy agent configuration the client received and
/// the policy assignments that reached it (applications, software updates and compliance
/// baselines). Read-only; collection names live on the site server, so the page shows the
/// assignments and the clients targeted by each one.
/// </summary>
internal sealed class PolicyBrowserPage : Panel
{
    private readonly Func<ConfigMgrClientService> _getService;
    private readonly Func<string?> _getCurrentComputer;
    private readonly Action<string> _setStatus;

    private readonly Label _targetLabel = new() { AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private readonly Label _agentLabel = new()
    {
        Text = "Policy agent: not loaded.",
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Font = Theme.BodyStrong,
        ForeColor = Theme.TextSecondary,
        AutoEllipsis = true,
    };
    private readonly ModernButton _refresh = new() { Text = "Refresh", Kind = ButtonKind.Primary, Glyph = Theme.GlyphRefresh, Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _copy = new() { Text = "Copy report", Glyph = Theme.GlyphCopy, Width = 130, Height = Theme.ButtonHeight, Enabled = false };
    private readonly TextBox _filter = new() { PlaceholderText = "Filter kind, assignment, target…", Width = 320 };
    private readonly BufferedGrid _grid = new();
    private readonly Label _statusLabel = new() { Text = "Select a computer, then load its policy assignments.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };

    private List<ClientPolicyAssignment> _assignments = [];
    private ClientPolicyAgentSettings? _agent;
    private CancellationTokenSource? _cts;

    public PolicyBrowserPage(Func<ConfigMgrClientService> getService, Func<string?> getCurrentComputer, Action<string> setStatus)
    {
        _getService = getService;
        _getCurrentComputer = getCurrentComputer;
        _setStatus = setStatus;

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
            RowCount = 6,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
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
        toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 284));

        var title = new Label
        {
            Text = "Policy & collections",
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

        var agentCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(16, 8, 16, 8), Margin = new Padding(0, 4, 0, 4) };
        agentCard.Controls.Add(_agentLabel);
        layout.Controls.Add(agentCard, 0, 1);

        _targetLabel.Dock = DockStyle.Fill;
        _targetLabel.AutoSize = false;
        _targetLabel.TextAlign = ContentAlignment.MiddleLeft;
        _targetLabel.Margin = new Padding(4, 0, 0, 0);
        _targetLabel.Text = "No computer selected.";
        layout.Controls.Add(_targetLabel, 0, 2);

        var filterBar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 3, 4, 3) };
        _filter.Dock = DockStyle.Left;
        _filter.Font = Theme.Body;
        filterBar.Controls.Add(_filter);
        layout.Controls.Add(filterBar, 0, 3);

        var gridCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0) };
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Kind", HeaderText = "Kind", FillWeight = 13, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Assignment", HeaderText = "Assignment", FillWeight = 41, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Targets", HeaderText = "Targeted collections / items", FillWeight = 24, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Start", HeaderText = "Start", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Deadline", HeaderText = "Deadline", FillWeight = 10, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.ReadOnly = true;
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            var row = _grid.Rows[e.RowIndex];
            var kind = row.Cells["Kind"].Value?.ToString() ?? string.Empty;
            var assignment = row.Cells["Assignment"].Value?.ToString() ?? string.Empty;
            var targets = row.Cells["Targets"].Value?.ToString() ?? string.Empty;
            var start = row.Cells["Start"].Value?.ToString() ?? string.Empty;
            var deadline = row.Cells["Deadline"].Value?.ToString() ?? string.Empty;
            var text = $"[{kind}] {assignment}{Environment.NewLine}Targets: {targets}";
            if (start != "—")
            {
                text += $"{Environment.NewLine}Start: {start}";
            }

            if (deadline != "—")
            {
                text += $"{Environment.NewLine}Deadline: {deadline}";
            }

            text += $"{Environment.NewLine}Computer: {_getCurrentComputer()}";
            if (TryCopy(text))
            {
                _statusLabel.Text = $"Copied '{Shorten(assignment)}' to the clipboard.";
            }
        };
        gridCard.Controls.Add(_grid);

        var empty = EmptyState.Create(
            Theme.GlyphPackage,
            "No policy assignments loaded",
            "Select a computer and click Refresh to read the policy agent settings and the assignments delivered to the client.");
        gridCard.Controls.Add(empty);
        empty.BringToFront();
        _grid.RowsAdded += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        _grid.RowsRemoved += (_, _) => empty.Visible = _grid.Rows.Count == 0;
        layout.Controls.Add(gridCard, 0, 4);

        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        layout.Controls.Add(statusPanel, 0, 5);

        _refresh.Click += async (_, _) => await LoadAsync();
        _copy.Click += (_, _) => CopyReport();
        _filter.TextChanged += (_, _) => DisplayAssignments();

        Controls.Add(layout);
    }

    /// <summary>Called by the main form when a computer is selected or cleared.</summary>
    public void UpdateTarget(string? computerName)
    {
        _cts?.Cancel();
        _assignments = [];
        _agent = null;
        _grid.Rows.Clear();
        _copy.Enabled = false;
        _filter.Clear();
        _agentLabel.Text = "Policy agent: not loaded.";
        _agentLabel.ForeColor = Theme.TextSecondary;
        _targetLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "No computer selected."
            : $"Policy data from {computerName}";
        _statusLabel.Text = string.IsNullOrWhiteSpace(computerName)
            ? "Select a computer, then load its policy assignments."
            : $"Select Refresh to read the policy agent and assignments from {computerName}.";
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
        _copy.Enabled = false;
        _statusLabel.Text = $"Reading policy agent and assignments from {computer}…";
        _setStatus(_statusLabel.Text);

        try
        {
            var service = _getService();
            ClientPolicyAgentSettings? agent = null;
            string? agentError = null;
            try
            {
                agent = await Task.Run(() => service.ReadPolicyAgent(computer), ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                agentError = ex.Message;
            }

            if (ct.IsCancellationRequested)
            {
                return;
            }

            _agent = agent;
            if (agent is not null)
            {
                _agentLabel.Text = $"Policy agent: {agent.Describe()}";
                _agentLabel.ForeColor = Theme.Text;
            }
            else
            {
                _agentLabel.Text = $"Policy agent: could not be read ({Shorten(agentError ?? "unknown error")})";
                _agentLabel.ForeColor = Theme.Warning;
            }

            IReadOnlyList<ClientPolicyAssignment> assignments;
            try
            {
                assignments = await Task.Run(() => service.ReadPolicyAssignments(computer), ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _assignments = [];
                _grid.Rows.Clear();
                _copy.Enabled = false;
                _statusLabel.Text = $"Could not read policy assignments: {ex.Message}";
                _setStatus(_statusLabel.Text);
                return;
            }

            if (ct.IsCancellationRequested)
            {
                return;
            }

            _assignments = assignments.ToList();
            DisplayAssignments();
            _statusLabel.Text = _assignments.Count == 0
                ? $"No policy assignments were delivered to {computer}."
                : $"{SummarizeAssignments(_assignments)} on {computer}.";
            _setStatus(_statusLabel.Text);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not read policy data: {ex.Message}";
            _setStatus(_statusLabel.Text);
        }
        finally
        {
            _refresh.Enabled = true;
            _copy.Enabled = _assignments.Count > 0;
        }
    }

    private void DisplayAssignments()
    {
        var filter = _filter.Text.Trim();
        var visible = string.IsNullOrEmpty(filter)
            ? _assignments
            : _assignments
                .Where(assignment =>
                    assignment.Kind.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    assignment.KindLabel.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    assignment.AssignmentName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    assignment.AssignmentId.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    assignment.Targets.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .ToList();

        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var assignment in visible)
        {
            var index = _grid.Rows.Add(
                assignment.KindLabel,
                assignment.AssignmentName.Length == 0 ? "(unnamed assignment)" : assignment.AssignmentName,
                assignment.DisplayTargets,
                assignment.StartTime.Length == 0 ? "—" : assignment.StartTime,
                assignment.Deadline.Length == 0 ? "—" : assignment.Deadline);
            if (assignment.KindLabel == "COMPLIANCE BASELINE")
            {
                _grid.Rows[index].DefaultCellStyle.ForeColor = Theme.Warning;
            }
        }

        _grid.ResumeLayout();
        if (!string.IsNullOrEmpty(filter))
        {
            _statusLabel.Text = $"{visible.Count} of {_assignments.Count} assignment(s) match \"{filter}\".";
        }
    }

    private void CopyReport()
    {
        if (_assignments.Count == 0)
        {
            return;
        }

        var computer = _getCurrentComputer() ?? "(unknown)";
        var text = BuildReportText(computer, _agent, _assignments, DateTime.Now);
        if (TryCopy(text))
        {
            _statusLabel.Text = "Policy report copied to the clipboard.";
            _setStatus(_statusLabel.Text);
        }
    }

    /// <summary>Builds the ticket-ready text report for a computer's policy data.</summary>
    public static string BuildReportText(
        string computer,
        ClientPolicyAgentSettings? agent,
        IReadOnlyList<ClientPolicyAssignment> assignments,
        DateTime capturedAt)
    {
        var lines = new List<string>
        {
            $"Policy & collections — {computer}",
            $"Captured {capturedAt.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)}",
            string.Empty,
            $"Policy agent : {(agent is null ? "not available" : agent.Describe())}",
            $"Assignments  : {SummarizeAssignments(assignments)}",
            string.Empty,
        };

        foreach (var group in assignments
            .GroupBy(assignment => assignment.KindLabel)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            lines.Add($"== {group.Key} ({group.Count()}) ==");
            foreach (var assignment in group.OrderBy(a => a.AssignmentName, StringComparer.OrdinalIgnoreCase))
            {
                lines.Add($"- {assignment.AssignmentName}");
                lines.Add($"  Targets : {assignment.DisplayTargets} ({assignment.TargetCount} item(s))");
                if (assignment.AssignmentId.Length > 0)
                {
                    lines.Add($"  ID      : {assignment.AssignmentId}");
                }

                if (assignment.StartTime.Length > 0)
                {
                    lines.Add($"  Start   : {assignment.StartTime}");
                }

                if (assignment.Deadline.Length > 0)
                {
                    lines.Add($"  Deadline: {assignment.Deadline}");
                }
            }
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Short one-line count per assignment kind.</summary>
    public static string SummarizeAssignments(IReadOnlyList<ClientPolicyAssignment> assignments)
    {
        if (assignments.Count == 0)
        {
            return "0 assignment(s)";
        }

        var kinds = assignments
            .GroupBy(assignment => assignment.KindLabel)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => $"{group.Count()} {group.Key.ToLowerInvariant()}(s)");
        return $"{assignments.Count} assignment(s): {string.Join(", ", kinds)}";
    }

    private static string Shorten(string text) =>
        text.Length <= 80 ? text : text[..77] + "…";

    private bool TryCopy(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Could not copy to the clipboard: {ex.Message}";
            return false;
        }
    }
}
