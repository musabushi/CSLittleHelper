using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace CSLittleHelper.Services;

/// <summary>
/// ServiceNow REST client. Uses Windows Integrated Authentication (SSO/Kerberos)
/// when UseSso is enabled — silently uses the logged-on Scania user's credentials.
/// </summary>
internal sealed class ServiceNowClient : IServiceNowClient
{
    private readonly HttpClient _http;
    private readonly ServiceNowSettings _settings;

    /// <summary>
    /// Maximum number of records to return in a single search, to prevent
    /// abusive or accidental over-fetching from the ServiceNow API.
    /// </summary>
    private const int MaxPageSize = 100;
    private const int DefaultPageSize = 10;

    public ServiceNowClient(HttpClient http, ServiceNowSettings settings)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>
    /// Escapes ServiceNow query special characters so user-supplied input
    /// cannot inject unexpected query logic (e.g. <c>admin^ORactive=true</c>).
    /// Escaped characters: <c>^ = ( ) < > !</c>.
    /// </summary>
    public static string EscapeQueryValue(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;

        return value
            .Replace("^", "\\^")
            .Replace("=", "\\=")
            .Replace("(", "\\(")
            .Replace(")", "\\)")
            .Replace("<", "\\<")
            .Replace(">", "\\>")
            .Replace("!", "\\!");
    }

    /// <summary>
    /// Creates a new ServiceNow incident ticket.
    /// </summary>
    /// <param name="incident">The incident data to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created ServiceNow record.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="incident"/> is null.</exception>
    public async Task<ServiceNowRecord> CreateIncidentAsync(ServiceNowIncident incident, CancellationToken ct = default)
    {
        if (incident is null)
            throw new ArgumentNullException(nameof(incident));

        var payload = new Dictionary<string, object?>
        {
            ["short_description"] = incident.ShortDescription,
            ["description"] = incident.Description,
            ["caller_id"] = incident.CallerId,
            ["assignment_group"] = incident.AssignmentGroup,
            ["category"] = incident.Category,
            ["subcategory"] = incident.Subcategory,
            ["u_configuration_item"] = incident.ConfigurationItem,
            ["comments"] = incident.Comments,
        };

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var resp = await _http.PostAsync(_settings.ApiBase, content, ct);
        resp.EnsureSuccessStatusCode();

        var body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        var result = doc.RootElement.GetProperty("result");

        return new ServiceNowRecord(
            SysId: result.GetProperty("sys_id").GetString() ?? string.Empty,
            Number: result.TryGetProperty("number", out var n) ? n.GetString() ?? string.Empty : string.Empty,
            ShortDescription: result.TryGetProperty("short_description", out var sd) ? sd.GetString() ?? string.Empty : string.Empty,
            State: result.TryGetProperty("state", out var s) ? s.GetString() ?? string.Empty : string.Empty,
            Raw: body,
            CallerId: result.TryGetProperty("caller_id", out var c) ? c.GetString() ?? string.Empty : string.Empty,
            OpenedAt: result.TryGetProperty("opened_at", out var o) ? o.GetString() ?? string.Empty : string.Empty,
            Priority: result.TryGetProperty("priority", out var p) ? p.GetString() ?? string.Empty : string.Empty,
            ConfigurationItem: result.TryGetProperty("configuration_item", out var ci) ? ci.GetString() ?? string.Empty : string.Empty,
            AssignedTo: result.TryGetProperty("assigned_to", out var a) ? a.GetString() ?? string.Empty : string.Empty);
    }

    public async Task<List<ServiceNowRecord>> SearchIncidentsAsync(string query, int limit = DefaultPageSize, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new ArgumentException("Query cannot be empty.", nameof(query));

        // Clamp page size to prevent abuse or accidental over-fetching.
        if (limit <= 0) limit = DefaultPageSize;
        if (limit > MaxPageSize) limit = MaxPageSize;

        // Escape ServiceNow query special characters so caller-supplied input
        // cannot inject unexpected query logic.
        var escapedQuery = EscapeQueryValue(query);

        var url = $"{_settings.ApiBase}?sysparm_query={Uri.EscapeDataString(escapedQuery)}&sysparm_limit={limit}" +
                  $"&sysparm_fields=sys_id,number,short_description,state,priority,configuration_item,assigned_to,caller_id,opened_at";

        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();

        var body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);

        var records = new List<ServiceNowRecord>();
        foreach (var item in doc.RootElement.GetProperty("result").EnumerateArray())
        {
            records.Add(new ServiceNowRecord(
                SysId: item.TryGetProperty("sys_id", out var id) ? id.GetString() ?? string.Empty : string.Empty,
                Number: item.TryGetProperty("number", out var num) ? num.GetString() ?? string.Empty : string.Empty,
                ShortDescription: item.TryGetProperty("short_description", out var sd) ? sd.GetString() ?? string.Empty : string.Empty,
                State: item.TryGetProperty("state", out var st) ? st.GetString() ?? string.Empty : string.Empty,
                Raw: item.GetRawText(),
                CallerId: item.TryGetProperty("caller_id", out var caller) ? caller.GetString() ?? string.Empty : string.Empty,
                OpenedAt: item.TryGetProperty("opened_at", out var opened) ? opened.GetString() ?? string.Empty : string.Empty,
                Priority: item.TryGetProperty("priority", out var pri) ? pri.GetString() ?? string.Empty : string.Empty,
                ConfigurationItem: item.TryGetProperty("configuration_item", out var ci) ? ci.GetString() ?? string.Empty : string.Empty,
                AssignedTo: item.TryGetProperty("assigned_to", out var ass) ? ass.GetString() ?? string.Empty : string.Empty));
        }

        return records;
    }
}
