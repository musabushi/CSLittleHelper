namespace CSLittleHelper.Services;

/// <summary>
/// ServiceNow Table API client. Connects to https://scania.service-now.com/api/now/table/incident
/// using Windows Integrated Authentication (SSO/Kerberos) on domain-joined Scania machines.
/// </summary>
internal interface IServiceNowClient
{
    Task<ServiceNowRecord> CreateIncidentAsync(ServiceNowIncident incident, CancellationToken ct = default);

    Task<List<ServiceNowRecord>> SearchIncidentsAsync(string query, int limit = 10, CancellationToken ct = default);
}

internal record ServiceNowIncident(
    string ShortDescription,
    string Description,
    string? CallerId = null,
    string? AssignmentGroup = null,
    string? Category = null,
    string? Subcategory = null,
    string? ConfigurationItem = null,
    string? Comments = null);

internal record ServiceNowRecord(
    string SysId,
    string Number,
    string ShortDescription,
    string State,
    string Raw,
    string? CallerId = null,
    string? OpenedAt = null,
    string? Priority = null,
    string? ConfigurationItem = null,
    string? AssignedTo = null);
