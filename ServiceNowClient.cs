using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace CSLittleHelper.Services;

/// <summary>
/// ServiceNow REST client. Supports both Windows Integrated Authentication (SSO)
/// and explicit username/password (Basic auth). When credentials are provided
/// via <see cref="SetCredentials"/>, Basic auth is used; otherwise the logged-on
/// Scania Windows credentials (Kerberos/NTLM) are used silently.
/// </summary>
internal sealed class ServiceNowClient : IServiceNowClient, IDisposable
{
    private readonly HttpClient _http;
    private readonly ServiceNowSettings _settings;
    private string? _userName;
    private string? _password;

    public ServiceNowClient(HttpClient http, ServiceNowSettings settings)
    {
        _settings = settings;

        var handler = new HttpClientHandler
        {
            // SSO: silently use the logged-on Scania Windows credentials (Kerberos/NTLM)
            UseDefaultCredentials = settings.UseSso,
            PreAuthenticate = true
        };

        _http = new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = new Uri(settings.InstanceUrl.TrimEnd('/') + "/")
        };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>
    /// Sets explicit username/password for Basic auth. Call this after login.
    /// </summary>
    public void SetCredentials(string userName, string password)
    {
        _userName = userName;
        _password = password;

        // Switch from Windows Integrated Auth to Basic auth.
        var credentialBytes = Encoding.UTF8.GetBytes($"{_userName}:{_password}");
        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Basic", Convert.ToBase64String(credentialBytes));

        // No longer need default Windows credentials.
        if (_http.DefaultRequestHeaders.Contains("Authorization")) { }
    }

    public async Task<ServiceNowRecord> CreateIncidentAsync(ServiceNowIncident incident, CancellationToken ct = default)
    {
        var payload = new Dictionary<string, object?>
        {
            ["short_description"] = incident.ShortDescription,
            ["description"] = incident.Description,
            ["caller_id"] = incident.CallerId,
            ["assignment_group"] = incident.AssignmentGroup,
            ["category"] = incident.Category,
            ["subcategory"] = incident.Subcategory,
            ["u_configuration_item"] = incident.ConfigurationItem,
            ["comments"] = incident.Comments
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
            OpenedAt: result.TryGetProperty("opened_at", out var o) ? o.GetString() ?? string.Empty : string.Empty);
    }

    public async Task<List<ServiceNowRecord>> SearchIncidentsAsync(string query, int limit = 10, CancellationToken ct = default)
    {
        var url = $"{_settings.ApiBase}?sysparm_query={Uri.EscapeDataString(query)}&sysparm_limit={limit}" +
                  $"&sysparm_fields=sys_id,number,short_description,state,opened_by,opened_at";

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
                CallerId: item.TryGetProperty("opened_by", out var ob) ? ob.GetString() ?? string.Empty : string.Empty,
                OpenedAt: item.TryGetProperty("opened_at", out var oa) ? oa.GetString() ?? string.Empty : string.Empty));
        }

        return records;
    }

    public void Dispose()
    {
        _http.Dispose();
        GC.SuppressFinalize(this);
    }
}
