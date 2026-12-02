using System.Management;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// WMI/CIM browser for ad-hoc queries against remote machines via WinRM.
/// </summary>
internal sealed class WmiBrowserService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public WmiBrowserService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    /// <summary>
    /// Executes a WMI/CIM query and returns results as a list of dictionaries.
    /// </summary>
    public async Task<List<Dictionary<string, object?>>> QueryAsync(
        string wqlQuery,
        CancellationToken cancellationToken = default,
        string namespacePath = "root\\cimv2")
    {
        var results = new List<Dictionary<string, object?>>();

        try
        {
            await Task.Run(
                () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null)
                {
                    return;
                }

                // Build the query script
                var safeComputer = EscapePowerShellLiteral(_computerName);
                var safeNamespace = EscapePowerShellLiteral(namespacePath);
                var safeQuery = EscapePowerShellLiteral(wqlQuery);
                var script = $@"
                    $session = New-CimSession -ComputerName '{safeComputer}'
                    try {{
                        Get-CimInstance -Namespace '{safeNamespace}' -Query '{safeQuery}' -CimSession $session | Select-Object * | ConvertTo-Json -Depth 3
                    }} finally {{
                        Remove-CimSession $session
                    }}
                ";

                _powerShell.Commands.Clear();
                _powerShell.AddScript(script);

                var psObjects = PowerShellPipelineInvoker.Invoke(_powerShell, cancellationToken);
                foreach (var obj in psObjects)
                {
                    if (obj.BaseObject is string json && !string.IsNullOrWhiteSpace(json))
                    {
                        // Parse JSON array or object
                        try
                        {
                            using var doc = System.Text.Json.JsonDocument.Parse(json);
                            if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                            {
                                foreach (var element in doc.RootElement.EnumerateArray())
                                {
                                    results.Add(JsonElementToDict(element));
                                }
                            }
                            else
                            {
                                results.Add(JsonElementToDict(doc.RootElement));
                            }
                        }
                        catch
                        {
                            // Fallback: use PSObject properties
                            if (obj.BaseObject is PSObject psObj)
                            {
                                var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                                foreach (var prop in psObj.Properties)
                                {
                                    dict[prop.Name] = prop.Value;
                                }

                                results.Add(dict);
                            }
                        }
                    }
                }
            }, cancellationToken);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"WMI query failed: {ex.Message}", ex);
        }

        return results;
    }

    /// <summary>
    /// Gets available WMI namespaces on the target machine.
    /// </summary>
    public async Task<List<string>> GetNamespacesAsync(CancellationToken cancellationToken = default)
    {
        var results = await QueryAsync("SELECT Name FROM __Namespace", cancellationToken, "root");
        return results
            .Select(result => result.GetValueOrDefault("Name")?.ToString() ?? string.Empty)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.StartsWith("root\\", StringComparison.OrdinalIgnoreCase) ? name : $"root\\{name}")
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Gets classes in a specific WMI namespace.
    /// </summary>
    public async Task<List<string>> GetClassesAsync(string namespacePath, CancellationToken cancellationToken = default)
    {
        var results = await QueryAsync("SELECT __CLASS FROM meta_class WHERE __this ISA '__Class'", cancellationToken, namespacePath);
        return results.Select(r => r.GetValueOrDefault("__CLASS")?.ToString() ?? string.Empty).Where(s => !string.IsNullOrEmpty(s)).OrderBy(s => s).ToList();
    }

    /// <summary>
    /// Gets properties for a specific WMI class.
    /// </summary>
    public async Task<List<string>> GetClassPropertiesAsync(string namespacePath, string className, CancellationToken cancellationToken = default)
    {
        var safeClassName = className.Replace("'", "''");
        var results = await QueryAsync($"SELECT * FROM meta_class WHERE __CLASS = '{safeClassName}'", cancellationToken, namespacePath);
        var props = new List<string>();
        foreach (var r in results)
        {
            if (r.TryGetValue("Properties", out var propsObj) && propsObj is System.Collections.IEnumerable enumProps)
            {
                foreach (var p in enumProps)
                {
                    if (p is PSObject psProp)
                    {
                        props.Add(psProp.Properties["Name"]?.Value?.ToString() ?? string.Empty);
                    }
                }
            }
        }

        return props.Where(s => !string.IsNullOrEmpty(s)).OrderBy(s => s).ToList();
    }

    private Dictionary<string, object?> JsonElementToDict(System.Text.Json.JsonElement element)
    {
        var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in element.EnumerateObject())
        {
            dict[prop.Name] = JsonElementToValue(prop.Value);
        }

        return dict;
    }

    private static string EscapePowerShellLiteral(string value) => value.Replace("'", "''");

    private object? JsonElementToValue(System.Text.Json.JsonElement element)
    {
        return element.ValueKind switch
        {
            System.Text.Json.JsonValueKind.String => element.GetString(),
            System.Text.Json.JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.GetDouble(),
            System.Text.Json.JsonValueKind.True => true,
            System.Text.Json.JsonValueKind.False => false,
            System.Text.Json.JsonValueKind.Null => null,
            System.Text.Json.JsonValueKind.Array => element.EnumerateArray().Select(JsonElementToValue).ToList(),
            System.Text.Json.JsonValueKind.Object => JsonElementToDict(element),
            _ => element.ToString(),
        };
    }

    private void EnsureRunspace()
    {
        if (_runspace != null && _runspace.RunspaceStateInfo.State == RunspaceState.Opened)
        {
            return;
        }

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
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _powerShell?.Dispose();
        _runspace?.Dispose();
    }
}
