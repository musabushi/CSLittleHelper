using System.Text;
using System.Text.Json;

namespace CSLittleHelper;

/// <summary>
/// Report Generator - export current view to HTML, CSV, JSON.
/// </summary>
internal static class ReportGenerator
{
    /// <summary>
    /// Export data to CSV.
    /// </summary>
    public static string ToCsv<T>(IEnumerable<T> data, string[]? columns = null)
    {
        var sb = new StringBuilder();
        var props = typeof(T).GetProperties();

        if (columns != null && columns.Length > 0)
        {
            sb.AppendLine(string.Join(",", columns.Select(EscapeCsv)));
            foreach (var item in data)
            {
                sb.AppendLine(string.Join(",", columns.Select(c =>
                {
                    var prop = Array.Find(props, p => p.Name.Equals(c, StringComparison.OrdinalIgnoreCase));
                    return prop != null ? EscapeCsv(prop.GetValue(item)?.ToString() ?? string.Empty) : string.Empty;
                })));
            }
        }
        else
        {
            sb.AppendLine(string.Join(",", props.Select(p => EscapeCsv(p.Name))));
            foreach (var item in data)
            {
                sb.AppendLine(string.Join(",", props.Select(p => EscapeCsv(p.GetValue(item)?.ToString() ?? string.Empty))));
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Export data to HTML table.
    /// </summary>
    public static string ToHtml<T>(IEnumerable<T> data, string title = "Report", string[]? columns = null, string? subtitle = null)
    {
        var sb = new StringBuilder();
        var props = typeof(T).GetProperties();
        var displayProps = columns != null && columns.Length > 0
            ? props.Where(p => columns.Contains(p.Name, StringComparer.OrdinalIgnoreCase)).ToArray()
            : props;

        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html><head>");
        sb.AppendLine("<meta charset='utf-8'/>");
        sb.AppendLine($"<title>{EscapeHtml(title)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("body { font-family: 'Segoe UI', Arial, sans-serif; margin: 20px; background: #f8f9fa; }");
        sb.AppendLine("h1 { color: #1a2a3d; border-bottom: 2px solid #0066a8; padding-bottom: 10px; }");
        sb.AppendLine(".subtitle { color: #5a6a7a; margin-bottom: 20px; }");
        sb.AppendLine("table { border-collapse: collapse; width: 100%; background: white; box-shadow: 0 2px 8px rgba(0,0,0,0.1); }");
        sb.AppendLine("th, td { border: 1px solid #e0e0e0; padding: 10px 12px; text-align: left; font-size: 13px; }");
        sb.AppendLine("th { background: #081b32; color: white; font-weight: 600; }");
        sb.AppendLine("tr:nth-child(even) { background: #f8f9fa; }");
        sb.AppendLine("tr:hover { background: #eef5fb; }");
        sb.AppendLine(".timestamp { color: #6a7a8a; font-size: 12px; margin-top: 20px; }");
        sb.AppendLine("</style>");
        sb.AppendLine("</head><body>");
        sb.AppendLine($"<h1>{EscapeHtml(title)}</h1>");
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            sb.AppendLine($"<div class='subtitle'>{EscapeHtml(subtitle)}</div>");
        }

        sb.AppendLine("<table>");
        sb.AppendLine("<thead><tr>");
        foreach (var prop in displayProps)
        {
            sb.AppendLine($"<th>{EscapeHtml(prop.Name)}</th>");
        }

        sb.AppendLine("</tr></thead>");
        sb.AppendLine("<tbody>");

        foreach (var item in data)
        {
            sb.AppendLine("<tr>");
            foreach (var prop in displayProps)
            {
                var value = prop.GetValue(item)?.ToString() ?? string.Empty;
                sb.AppendLine($"<td>{EscapeHtml(value)}</td>");
            }

            sb.AppendLine("</tr>");
        }

        sb.AppendLine("</tbody></table>");
        sb.AppendLine($"<div class='timestamp'>Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss} | Rows: {data.Count()}</div>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// Export to JSON.
    /// </summary>
    public static string ToJson<T>(IEnumerable<T> data, bool indented = true)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = indented,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };
        return JsonSerializer.Serialize(data, options);
    }

    /// <summary>
    /// Save to file with timestamp.
    /// </summary>
    public static string SaveToFile(string content, string prefix, string extension)
    {
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var fileName = $"{prefix}_{timestamp}.{extension}";
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), fileName);
        File.WriteAllText(path, content, Encoding.UTF8);
        return path;
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var needsQuotes = value.Contains(",") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r");
        var escaped = value.Replace("\"", "\"\"");
        return needsQuotes ? "\"" + escaped + "\"" : escaped;
    }

    private static string EscapeHtml(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;");
    }
}