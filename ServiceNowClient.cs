using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace CSLittleHelper.Services;

/// <summary>
/// ServiceNow REST client. Supports Windows Integrated Authentication (SSO/Kerberos),
/// OAuth2 client credentials, and Basic auth. When SSO fails with 401, automatically
/// falls back to the configured OAuth or Basic auth method.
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

    // OAuth2 token cache
    private string? _accessToken;
    private DateTimeOffset _tokenExpiry = DateTimeOffset.MinValue;
    private readonly object _tokenLock = new();

    public ServiceNowClient(HttpClient http, ServiceNowSettings settings)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _http.BaseAddress = new Uri(settings.InstanceUrl.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        // Configure auth handler based on auth type
        switch (_settings.AuthType)
        {
            case "Basic":
                SetBasicAuth(_settings.Username, _settings.Password);
                break;
            case "OAuth":
                // Token will be acquired on first request
                break;
            case "Sso":
            default:
                // Use Windows Integrated Authentication (Kerberos/NTLM)
                var handler = new HttpClientHandler { UseDefaultCredentials = _settings.UseSso, PreAuthenticate = true };
                _http = new HttpClient(handler, disposeHandler: true)
                {
                    BaseAddress = _http.BaseAddress,
                };
                _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                break;
        }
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
    /// Sets Basic auth credentials on the HTTP client.
    /// </summary>
    public void SetBasicAuth(string userName, string password)
    {
        if (string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(password))
            throw new ArgumentException("Username and password are required for Basic auth.");

        var credentialBytes = Encoding.UTF8.GetBytes($"{userName}:{password}");
        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Basic", Convert.ToBase64String(credentialBytes));
    }

    /// <summary>
    /// Acquires an OAuth2 access token using client credentials flow.
    /// </summary>
    private async Task EnsureOAuthTokenAsync(CancellationToken ct)
    {
        lock (_tokenLock)
        {
            if (_accessToken is not null && DateTimeOffset.UtcNow < _tokenExpiry.AddMinutes(-1))
                return;
        }

        var tokenUrl = $"{_settings.InstanceUrl.TrimEnd('/')}/oauth_token.do";
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = _settings.ClientId,
            ["client_secret"] = _settings.ClientSecret,
        };

        using var content = new FormUrlEncodedContent(form);
        using var resp = await _http.PostAsync(tokenUrl, content, ct);
        resp.EnsureSuccessStatusCode();

        var body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        _accessToken = doc.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("OAuth response missing access_token.");

        var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var e)
            ? e.GetInt32()
            : 3600;
        _tokenExpiry = DateTimeOffset.UtcNow.AddSeconds(expiresIn);

        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _accessToken);
    }

    /// <summary>
    /// Sends a GET request with auth fallback: try current auth, and on 401
    /// attempt OAuth or Basic auth as configured.
    /// </summary>
    private async Task<HttpResponseMessage> SendGetWithFallbackAsync(Uri url, CancellationToken ct)
    {
        using var resp = await _http.GetAsync(url, ct);
        if (resp.IsSuccessStatusCode)
            return resp;

        // On 401, try fallback auth methods
        if (resp.StatusCode == HttpStatusCode.Unauthorized)
        {
            if (_settings.AuthType == "Sso" || _settings.AuthType == "OAuth")
            {
                // Try OAuth fallback
                if (!string.IsNullOrEmpty(_settings.ClientId) && !string.IsNullOrEmpty(_settings.ClientSecret))
                {
                    await EnsureOAuthTokenAsync(ct);
                    return await _http.GetAsync(url, ct);
                }
            }

            if (_settings.AuthType == "Sso" || _settings.AuthType == "Basic")
            {
                // Try Basic auth fallback
                if (!string.IsNullOrEmpty(_settings.Username) && !string.IsNullOrEmpty(_settings.Password))
                {
                    SetBasicAuth(_settings.Username, _settings.Password);
                    return await _http.GetAsync(url, ct);
                }
            }
        }

        return resp;
    }

    /// <summary>
    /// Sends a POST request with auth fallback: try current auth, and on 401
    /// attempt OAuth or Basic auth as configured.
    /// </summary>
    private async Task<HttpResponseMessage> SendPostWithFallbackAsync(Uri url, HttpContent content, CancellationToken ct)
    {
        using var resp = await _http.PostAsync(url, content, ct);
        if (resp.IsSuccessStatusCode)
            return resp;

        // On 401, try fallback auth methods
        if (resp.StatusCode == HttpStatusCode.Unauthorized)
        {
            if (_settings.AuthType == "Sso" || _settings.AuthType == "OAuth")
            {
                if (!string.IsNullOrEmpty(_settings.ClientId) && !string.IsNullOrEmpty(_settings.ClientSecret))
                {
                    await EnsureOAuthTokenAsync(ct);
                    return await _http.PostAsync(url, content, ct);
                }
            }

            if (_settings.AuthType == "Sso" || _settings.AuthType == "Basic")
            {
                if (!string.IsNullOrEmpty(_settings.Username) && !string.IsNullOrEmpty(_settings.Password))
                {
                    SetBasicAuth(_settings.Username, _settings.Password);
                    return await _http.PostAsync(url, content, ct);
                }
            }
        }

        return resp;
    }

    /// <summary>
    /// Creates a new ServiceNow incident ticket.
    /// </summary>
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

        using var resp = await SendPostWithFallbackAsync(new Uri(_settings.ApiBase, UriKind.RelativeOrAbsolute), content, ct);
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

        using var resp = await SendGetWithFallbackAsync(new Uri(url, UriKind.RelativeOrAbsolute), ct);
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
