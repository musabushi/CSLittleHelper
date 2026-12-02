using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Network diagnostics — ping, port test, DNS lookup, trace route.
/// </summary>
internal sealed class NetworkDiagnosticsService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public NetworkDiagnosticsService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    /// <summary>
    /// Ping the target computer.
    /// </summary>
    public async Task<PingResult> PingAsync(int count = 4, int timeoutMs = 5000, CancellationToken ct = default)
    {
        var result = new PingResult { Target = _computerName };

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $ping = New-Object System.Net.NetworkInformation.Ping
                    $results = 1..{count} | ForEach-Object {{
                        $reply = $ping.Send('{_computerName}', {timeoutMs})
                        [pscustomobject]@{{
                            Status = $reply.Status.ToString()
                            Address = $reply.Address.ToString()
                            RoundtripTime = $reply.RoundtripTime
                            TTL = $reply.Options.Ttl
                        }}
                    }}
                    $results | ConvertTo-Json
                ";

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
                    if (obj.BaseObject is string json && !string.IsNullOrWhiteSpace(json))
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(json);
                        if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var elem in doc.RootElement.EnumerateArray())
                            {
                                result.Replies.Add(new PingReply
                                {
                                    Status = elem.GetProperty("Status").GetString() ?? "",
                                    Address = elem.GetProperty("Address").GetString() ?? "",
                                    RoundtripTime = elem.GetProperty("RoundtripTime").GetInt32(),
                                    TTL = elem.GetProperty("TTL").GetInt32()
                                });
                            }
                        }
                        else if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object)
                        {
                            result.Replies.Add(new PingReply
                            {
                                Status = doc.RootElement.GetProperty("Status").GetString() ?? "",
                                Address = doc.RootElement.GetProperty("Address").GetString() ?? "",
                                RoundtripTime = doc.RootElement.GetProperty("RoundtripTime").GetInt32(),
                                TTL = doc.RootElement.GetProperty("TTL").GetInt32()
                            });
                        }
                    }
                }

                result.Success = result.Replies.Any(r => r.Status == "Success");
                result.PacketsSent = count;
                result.PacketsReceived = result.Replies.Count(r => r.Status == "Success");
                if (result.Replies.Any())
                    result.AverageRoundtripMs = (int)result.Replies.Where(r => r.Status == "Success").Average(r => r.RoundtripTime);
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            result.Error = ex.Message;
        }

        return result;
    }

    /// <summary>
    /// Test TCP port connectivity.
    /// </summary>
    public async Task<PortTestResult> TestPortAsync(int port, int timeoutMs = 5000, CancellationToken ct = default)
    {
        var result = new PortTestResult { Target = _computerName, Port = port };

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                using var client = new TcpClient();
                var connectTask = client.ConnectAsync(_computerName, port);
                var completed = connectTask.Wait(timeoutMs, ct);
                result.Success = completed && client.Connected;
                result.LatencyMs = completed ? 0 : timeoutMs; // Would need Stopwatch for actual latency
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            result.Error = ex.Message;
            result.Success = false;
        }

        return result;
    }

    /// <summary>
    /// Test multiple common ports (WinRM, WMI, RPC, SMB, etc.)
    /// </summary>
    public async Task<List<PortTestResult>> TestCommonPortsAsync(CancellationToken ct = default)
    {
        var ports = new (int Port, string Name)[]
        {
            (5985, "WinRM HTTP"),
            (5986, "WinRM HTTPS"),
            (135, "RPC / WMI"),
            (445, "SMB"),
            (139, "NetBIOS"),
            (3389, "RDP"),
            (80, "HTTP"),
            (443, "HTTPS"),
            (8530, "WSUS HTTP"),
            (8531, "WSUS HTTPS")
        };

        var results = new List<PortTestResult>();
        foreach (var (port, name) in ports)
        {
            ct.ThrowIfCancellationRequested();
            var result = await TestPortAsync(port, 3000, ct);
            result.ServiceName = name;
            results.Add(result);
        }
        return results;
    }

    /// <summary>
    /// DNS lookup for target.
    /// </summary>
    public async Task<DnsLookupResult> DnsLookupAsync(CancellationToken ct = default)
    {
        var result = new DnsLookupResult { Target = _computerName };

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var hostEntry = Dns.GetHostEntry(_computerName);
                result.HostName = hostEntry.HostName;
                result.Addresses = hostEntry.AddressList.Select(a => a.ToString()).ToList();
                result.Aliases = hostEntry.Aliases.ToList();
                result.Success = true;
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            result.Error = ex.Message;
            result.Success = false;
        }

        return result;
    }

    /// <summary>
    /// Traceroute (PowerShell-based).
    /// </summary>
    public async Task<TraceRouteResult> TraceRouteAsync(int maxHops = 30, int timeoutMs = 5000, CancellationToken ct = default)
    {
        var result = new TraceRouteResult { Target = _computerName };

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $trace = New-Object System.Net.NetworkInformation.Ping
                    $hops = @()
                    for ($ttl = 1; $ttl -le {maxHops}; $ttl++) {{
                        $options = New-Object System.Net.NetworkInformation.PingOptions($ttl, $true)
                        $reply = $trace.Send('{_computerName}', {timeoutMs}, [byte[]]@(0), $options)
                        $hops += [pscustomobject]@{{
                            Hop = $ttl
                            Address = $reply.Address.ToString()
                            Status = $reply.Status.ToString()
                            RoundtripTime = $reply.RoundtripTime
                        }}
                        if ($reply.Status -eq 'Success') {{ break }}
                    }}
                    $hops | ConvertTo-Json
                ";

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
                    if (obj.BaseObject is string json && !string.IsNullOrWhiteSpace(json))
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(json);
                        if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var elem in doc.RootElement.EnumerateArray())
                            {
                                result.Hops.Add(new TraceHop
                                {
                                    Hop = elem.GetProperty("Hop").GetInt32(),
                                    Address = elem.GetProperty("Address").GetString() ?? "",
                                    Status = elem.GetProperty("Status").GetString() ?? "",
                                    RoundtripTime = elem.GetProperty("RoundtripTime").GetInt32()
                                });
                            }
                        }
                    }
                }
                result.Success = true;
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            result.Error = ex.Message;
            result.Success = false;
        }

        return result;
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

// Result types
internal sealed class PingResult
{
    public string Target { get; set; } = "";
    public bool Success { get; set; }
    public int PacketsSent { get; set; }
    public int PacketsReceived { get; set; }
    public int AverageRoundtripMs { get; set; }
    public string? Error { get; set; }
    public List<PingReply> Replies { get; set; } = new();
}

internal sealed class PingReply
{
    public string Status { get; set; } = "";
    public string Address { get; set; } = "";
    public int RoundtripTime { get; set; }
    public int TTL { get; set; }
}

internal sealed class PortTestResult
{
    public string Target { get; set; } = "";
    public int Port { get; set; }
    public string? ServiceName { get; set; }
    public bool Success { get; set; }
    public int LatencyMs { get; set; }
    public string? Error { get; set; }
}

internal sealed class DnsLookupResult
{
    public string Target { get; set; } = "";
    public bool Success { get; set; }
    public string? HostName { get; set; }
    public List<string> Addresses { get; set; } = new();
    public List<string> Aliases { get; set; } = new();
    public string? Error { get; set; }
}

internal sealed class TraceRouteResult
{
    public string Target { get; set; } = "";
    public bool Success { get; set; }
    public string? Error { get; set; }
    public List<TraceHop> Hops { get; set; } = new();
}

internal sealed class TraceHop
{
    public int Hop { get; set; }
    public string Address { get; set; } = "";
    public string Status { get; set; } = "";
    public int RoundtripTime { get; set; }
}