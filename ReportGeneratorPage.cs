using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Report Generator page - export current view to HTML, CSV, JSON.
/// </summary>
internal sealed class ReportGeneratorPage : Panel
{
    private readonly Func<Dictionary<string, string>?> _getReportData;
    private readonly Action<string> _setStatus;

    private readonly ComboBox _formatCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly ComboBox _viewCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 };
    private readonly ModernButton _generateButton = new() { Text = "Generate Report", Kind = ButtonKind.Primary, Glyph = "\uE74E", Width = 150, Height = Theme.ButtonHeight };
    private readonly ModernButton _saveButton = new() { Text = "Save to File", Glyph = "\uE74E", Width = 120, Height = Theme.ButtonHeight };
    private readonly ModernButton _copyButton = new() { Text = "Copy to Clipboard", Glyph = "\uE8C8", Width = 140, Height = Theme.ButtonHeight };
    private readonly RichTextBox _preview = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, DetectUrls = false,
        ScrollBars = RichTextBoxScrollBars.Both, BorderStyle = BorderStyle.None,
        BackColor = Theme.Surface, ForeColor = Theme.Text, Font = Theme.Mono, Margin = new Padding(0),
    };

    private readonly Label _statusLabel = new() { Text = "Select a view and format, then click Generate Report.", AutoSize = true, ForeColor = Theme.TextSecondary, Font = Theme.Small };
    private string _lastGeneratedContent = string.Empty;
    private string _lastGeneratedFormat = "HTML";

    public ReportGeneratorPage(Func<Dictionary<string, string>?> getReportData, Action<string> setStatus)
    {
        _getReportData = getReportData;
        _setStatus = setStatus;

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

        var formatLabel = new Label { Text = "Format:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 6, 8, 0), AutoSize = true };
        _formatCombo.Items.AddRange(new object[] { "HTML", "CSV", "JSON" });
        _formatCombo.SelectedIndex = 0;
        _formatCombo.SelectedIndexChanged += (_, _) => { _lastGeneratedFormat = _formatCombo.SelectedItem?.ToString() ?? "HTML";
            _ = GeneratePreviewAsync(); };

        var viewLabel = new Label { Text = "View:", Dock = DockStyle.Fill, Font = Theme.Body, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(16, 6, 8, 0), AutoSize = true };
        _viewCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _viewCombo.SelectedIndexChanged += (_, _) => _ = GeneratePreviewAsync();

        _generateButton.Click += async (_, _) => await GeneratePreviewAsync();
        _saveButton.Click += async (_, _) => await SaveToFileAsync();
        _copyButton.Click += async (_, _) => await CopyToClipboardAsync();

        toolbarLayout.Controls.AddRange([formatLabel, _formatCombo, viewLabel, _viewCombo, _generateButton, _saveButton, _copyButton]);
        toolbarCard.Controls.Add(toolbarLayout);
        mainLayout.Controls.Add(toolbarCard, 0, 0);

        // Preview
        var previewCard = new CardPanel { Dock = DockStyle.Fill, Radius = Theme.CardRadius, Padding = new Padding(0), Margin = new Padding(0, 10, 0, 0) };
        _preview.Dock = DockStyle.Fill;
        previewCard.Controls.Add(_preview);
        mainLayout.Controls.Add(previewCard, 0, 1);

        // Status bar
        var statusPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Padding = new Padding(4, 4, 4, 0) };
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.Padding = new Padding(4, 0, 0, 0);
        statusPanel.Controls.Add(_statusLabel);
        mainLayout.Controls.Add(statusPanel, 0, 2);

        Controls.Add(mainLayout);

        _ = RefreshViewsAsync();
    }

    private async Task RefreshViewsAsync()
    {
        var data = _getReportData?.Invoke();
        if (data is null)
        {
            return;
        }

        var current = _viewCombo.SelectedItem?.ToString();
        _viewCombo.BeginUpdate();
        _viewCombo.Items.Clear();
        _viewCombo.Items.Add("All Data (Combined)");
        foreach (var key in data.Keys.OrderBy(k => k))
        {
            _viewCombo.Items.Add(key);
        }

        if (!string.IsNullOrEmpty(current) && _viewCombo.Items.Contains(current))
        {
            _viewCombo.SelectedItem = current;
        }
        else if (_viewCombo.Items.Count > 0)
        {
            _viewCombo.SelectedIndex = 0;
        }

        _viewCombo.EndUpdate();

        await GeneratePreviewAsync();
    }

    private async Task GeneratePreviewAsync()
    {
        var data = _getReportData?.Invoke();
        if (data is null || data.Count == 0)
        {
            _preview.Clear();
            _preview.AppendText("No report data available.\nSearch for a user/computer or load data in other tabs first.");
            _statusLabel.Text = "No data available.";
            _setStatus("No report data available.");
            return;
        }

        var format = _formatCombo.SelectedItem?.ToString() ?? "HTML";
        var view = _viewCombo.SelectedItem?.ToString() ?? "All Data (Combined)";

        _setStatus($"Generating {format} report...");
        _generateButton.Enabled = false;

        try
        {
            // Format based on selection
            string formatted;
            if (format == "HTML")
            {
                string content;
                if (view == "All Data (Combined)")
                {
                    var sb = new System.Text.StringBuilder();
                    foreach (var kvp in data)
                    {
                        sb.AppendLine($"=== {kvp.Key} ===");
                        sb.AppendLine(kvp.Value);
                        sb.AppendLine();
                    }

                    content = sb.ToString();
                }
                else if (data.TryGetValue(view, out var viewData))
                {
                    content = viewData;
                }
                else
                {
                    content = "Selected view data not found.";
                }

                formatted = FormatAsHtml(content, view);
            }
            else if (format == "CSV")
            {
                formatted = FormatAsCsv(data, view);
            }
            else // JSON
            {
                formatted = FormatAsJson(data, view);
            }

            _lastGeneratedContent = formatted;
            _lastGeneratedFormat = format;

            _preview.Clear();
            _preview.AppendText(formatted.Length > 50000 ? formatted.Substring(0, 50000) + "\n\n... (truncated for preview)" : formatted);

            _statusLabel.Text = $"{format} report generated for '{view}' ({formatted.Length} chars).";
            _setStatus($"{format} report generated.");
        }
        catch (Exception ex)
        {
            _preview.Clear();
            _preview.AppendText($"Error generating report: {ex.Message}");
            _statusLabel.Text = $"Error: {ex.Message}";
            _setStatus($"Report generation failed: {ex.Message}");
        }
        finally
        {
            _generateButton.Enabled = true;
        }
    }

    private async Task SaveToFileAsync()
    {
        if (string.IsNullOrEmpty(_lastGeneratedContent))
        {
            _setStatus("No report generated yet.");
            return;
        }

        var format = _lastGeneratedFormat;
        var ext = format switch { "HTML" => "html", "CSV" => "csv", "JSON" => "json", _ => "txt" };
        var fileName = $"Report_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}";
        var path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), fileName);

        try
        {
            await System.IO.File.WriteAllTextAsync(path, _lastGeneratedContent, Encoding.UTF8);
            _setStatus($"Report saved to {path}");
        }
        catch (Exception ex)
        {
            _setStatus($"Save failed: {ex.Message}");
        }
    }

    private async Task CopyToClipboardAsync()
    {
        if (string.IsNullOrEmpty(_lastGeneratedContent))
        {
            _setStatus("No report generated yet.");
            return;
        }

        try
        {
            Clipboard.SetText(_lastGeneratedContent);
            _setStatus("Report copied to clipboard.");
        }
        catch (Exception ex)
        {
            _setStatus($"Copy failed: {ex.Message}");
        }
    }

    private static string FormatAsHtml(string content, string title)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html><head>");
        sb.AppendLine("<meta charset='utf-8'/>");
        sb.AppendLine($"<title>{EscapeHtml(title)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("body { font-family: 'Segoe UI', Arial, sans-serif; margin: 20px; background: #f8f9fa; }");
        sb.AppendLine("h1 { color: #1a2a3d; border-bottom: 2px solid #0066a8; padding-bottom: 10px; }");
        sb.AppendLine("pre { background: #1e1e1e; color: #d4d4d4; padding: 15px; border-radius: 6px; overflow: auto; font-family: Consolas, monospace; font-size: 12px; line-height: 1.4; }");
        sb.AppendLine(".timestamp { color: #6a7a8a; font-size: 12px; margin-top: 20px; }");
        sb.AppendLine("</style>");
        sb.AppendLine("</head><body>");
        sb.AppendLine($"<h1>{EscapeHtml(title)}</h1>");
        sb.AppendLine("<pre>");
        sb.AppendLine(EscapeHtml(content));
        sb.AppendLine("</pre>");
        sb.AppendLine($"<div class='timestamp'>Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}</div>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    private static string FormatAsCsv(Dictionary<string, string> data, string view)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Property,Value");
        var rows = view == "All Data (Combined)"
            ? data
            : data.Where(kv => kv.Key.Equals(view, StringComparison.OrdinalIgnoreCase));
        foreach (var kvp in rows)
        {
            sb.AppendLine($"{EscapeCsv(kvp.Key)},{EscapeCsv(kvp.Value)}");
        }

        return sb.ToString();
    }

    private static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }

    private static string FormatAsJson(Dictionary<string, string> data, string view)
    {
        object payload = view == "All Data (Combined)"
            ? data
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [view] = data.TryGetValue(view, out var value) ? value : string.Empty,
            };
        return System.Text.Json.JsonSerializer.Serialize(payload, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
    }

    private static string EscapeHtml(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("&", "&" + "amp;")
            .Replace("<", "&" + "lt;")
            .Replace(">", "&" + "gt;")
            .Replace("\"", "&" + "quot;")
            .Replace("'", "&" + "#39;");
    }
}