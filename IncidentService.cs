namespace CSLittleHelper.Services;

/// <summary>
/// Business wrapper around ServiceNow. Creates incident tickets and audits every
/// attempt through the existing AuditService (logs/audit.jsonl).
/// </summary>
internal interface IIncidentService
{
    Task<ServiceNowRecord> CreateTicketAsync(string targetAccount, string targetComputer, string summary, string details, CancellationToken ct = default);

    Task<List<ServiceNowRecord>> FindTicketsForUserAsync(string userName, CancellationToken ct = default);
}

internal sealed class IncidentService : IIncidentService
{
    private readonly IServiceNowClient _client;
    private readonly AuditService _audit;

    public IncidentService(IServiceNowClient client, AuditService audit)
    {
        _client = client;
        _audit = audit;
    }

    public async Task<ServiceNowRecord> CreateTicketAsync(
        string targetAccount, string targetComputer, string summary, string details, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(targetAccount))
            throw new ArgumentException("Target account cannot be empty.", nameof(targetAccount));

        var performedBy = Environment.UserName;
        var fromMachine = Environment.MachineName;

        var incident = new ServiceNowIncident(
            ShortDescription: $"[CS Little Helper] {summary}",
            Description: $"Target account: {targetAccount}\nTarget computer: {targetComputer}\n\n{details}",
            CallerId: targetAccount,
            ConfigurationItem: targetComputer,
            Comments: "Created automatically from CS Little Helper.");

        var record = await _client.CreateIncidentAsync(incident, ct);

        _audit.Record(
            action: "ServiceNowIncidentCreated",
            targetAccount: targetAccount,
            targetDn: targetComputer,
            performedBy: performedBy,
            fromMachine: fromMachine,
            details: $"ServiceNow ticket {record.Number} ({record.SysId})");

        return record;
    }

    public async Task<List<ServiceNowRecord>> FindTicketsForUserAsync(string userName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userName))
            throw new ArgumentException("User name cannot be empty.", nameof(userName));

        var query = $"caller_idLIKE{ServiceNowClient.EscapeQueryValue(userName)}^ORDERBYDESCopened_at";
        return await _client.SearchIncidentsAsync(query, limit: 10, ct: ct);
    }
}
