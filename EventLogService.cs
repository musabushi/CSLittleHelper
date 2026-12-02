using System.Management;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Remote Event Log reader — System, Application, Security, CCM, and custom logs.
/// </summary>
internal sealed class EventLogService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public EventLogService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    public async Task<List<EventLogEntry>> GetLogsAsync(string logName, int maxEntries = 100, string? level = null, string? source = null, DateTime? since = null, CancellationToken ct = default)
    {
        var results = new List<EventLogEntry>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var script = BuildGetLogScript(logName, maxEntries, level, source, since);
                _powerShell.Commands.Clear();
                _powerShell.AddScript(script);

                var asyncResult = _powerShell.BeginInvoke();
                while (!asyncResult.IsCompleted)
                {
                    ct.ThrowIfCancellationRequested();
                    Thread.Sleep(50);
                }

                var psObjects = _powerShell.EndInvoke(asyncResult);
                foreach (var obj in psObjects)
                {
                    if (obj.BaseObject is PSObject psObj)
                    {
                        results.Add(new EventLogEntry
                        {
                            TimeCreated = psObj.Properties["TimeCreated"]?.Value as DateTime? ?? DateTime.MinValue,
                            Level = psObj.Properties["LevelDisplayName"]?.Value?.ToString() ?? "",
                            Source = psObj.Properties["ProviderName"]?.Value?.ToString() ?? "",
                            EventId = (int)(psObj.Properties["Id"]?.Value ?? 0),
                            Message = psObj.Properties["Message"]?.Value?.ToString() ?? "",
                            MachineName = psObj.Properties["MachineName"]?.Value?.ToString() ?? _computerName
                        });
                    }
                }
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to read event log '{logName}': {ex.Message}", ex);
        }

        return results;
    }

    public async Task<List<string>> GetLogNamesAsync(CancellationToken ct = default)
    {
        var names = new List<string>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                _powerShell.Commands.Clear();
                _powerShell.AddScript("Get-WinEvent -ListLog * | Select-Object -ExpandProperty LogName");

                var asyncResult = _powerShell.BeginInvoke();
                while (!asyncResult.IsCompleted)
                {
                    ct.ThrowIfCancellationRequested();
                    Thread.Sleep(50);
                }

                var psObjects = _powerShell.EndInvoke(asyncResult);
                foreach (var obj in psObjects)
                {
                    if (obj.BaseObject is string name && !string.IsNullOrWhiteSpace(name))
                        names.Add(name);
                }
            }, ct);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to get log names: {ex.Message}", ex);
        }

        return names.OrderBy(n => n).ToList();
    }

    private string BuildGetLogScript(string logName, int maxEntries, string? level, string? source, DateTime? since)
    {
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine($"$logName = '{logName.Replace("'", "''")}'");
        sb.AppendLine($"$max = {maxEntries}");

        var whereClauses = new List<string> { "$_ -is [System.Diagnostics.Eventing.Reader.EventLogRecord]" };

        if (!string.IsNullOrWhiteSpace(level))
            whereClauses.Add($"$_.LevelDisplayName -eq '{level.Replace("'", "''")}'");

        if (!string.IsNullOrWhiteSpace(source))
            whereClauses.Add($"$_.ProviderName -like '*{source.Replace("'", "''")}*'");

        if (since.HasValue)
            whereClauses.Add($"$_.TimeCreated -ge '{since.Value:yyyy-MM-dd HH:mm:ss}'");

        sb.AppendLine($"Get-WinEvent -LogName $logName -MaxEvents $max -ErrorAction Stop | Where-Object {{ {string.Join(" -and ", whereClauses)} }} | Select-Object TimeCreated, LevelDisplayName, ProviderName, Id, Message, MachineName | ConvertTo-Json -Depth 3");

        return sb.ToString();
    }

    private void EnsureRunspace()
    {
        if (_runspace != null && _runspace.RunspaceStateInfo.State == RunspaceState.Opened)
            return;

        _runspace?.Dispose();
        _powerShell?.Dispose();

        var connectionInfo = CreateConnectionInfo();
        _runspace = RunspaceFactory.CreateRunspace(connectionInfo);
        _runspace.Open();
        _powerShell = PowerShell.Create();
        _powerShell.Runspace = _runspace;
    }

    private WSManConnectionInfo CreateConnectionInfo()
    {
        var scheme = _connection.UseSsl ? "https" : "http";
        var shellUri = "http://schemas.microsoft.com/powershell/Microsoft.PowerShell";
        var password = _connection.CopyPassword();

        WSManConnectionInfo info;
        if (_connection.UserName is not null)
        {
            var credential = new PSCredential(_connection.UserName, password
                ?? throw new InvalidOperationException("Enter the password for the selected account."));
            info = new WSManConnectionInfo(_connection.UseSsl, _computerName, _connection.Port,
                "/wsman", shellUri, credential);
        }
        else
        {
            var uri = new UriBuilder(scheme, _computerName, _connection.Port, "/wsman").Uri;
            info = new WSManConnectionInfo(uri);
        }

        info.AuthenticationMechanism = AuthenticationMechanism.Negotiate;
        info.OpenTimeout = 30_000;
        info.OperationTimeout = 180_000;
        return info;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _powerShell?.Dispose();
        _runspace?.Dispose();
    }
}

internal sealed class EventLogEntry
{
    public DateTime TimeCreated { get; set; }
    public string Level { get; set; } = "";
    public string Source { get; set; } = "";
    public int EventId { get; set; }
    public string Message { get; set; } = "";
    public string MachineName { get; set; } = "";
}