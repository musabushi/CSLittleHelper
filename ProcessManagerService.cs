using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Remote Process Manager — list, start, stop processes.
/// </summary>
internal sealed class ProcessManagerService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public ProcessManagerService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    /// <summary>
    /// List all processes (or filter by name).
    /// </summary>
    public async Task<List<ProcessInfo>> GetProcessesAsync(string? nameFilter = null, CancellationToken ct = default)
    {
        var results = new List<ProcessInfo>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var filter = nameFilter?.Replace("'", "''") ?? "";
                var whereClause = string.IsNullOrWhiteSpace(filter)
                    ? ""
                    : $" | Where-Object {{ $_.ProcessName -like '*{filter}*' }}";

                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    Get-Process{whereClause} | Select-Object Id, ProcessName, CPU, WS, VM, StartTime, Responding, MainWindowTitle, SessionId | ConvertTo-Json -Depth 2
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
                                results.Add(new ProcessInfo
                                {
                                    Id = elem.GetProperty("Id").GetInt32(),
                                    ProcessName = elem.GetProperty("ProcessName").GetString() ?? "",
                                    CPU = elem.GetProperty("CPU").GetDouble(),
                                    WorkingSet = elem.GetProperty("WS").GetInt64(),
                                    VirtualMemory = elem.GetProperty("VM").GetInt64(),
                                    StartTime = elem.GetProperty("StartTime").GetDateTime(),
                                    Responding = elem.GetProperty("Responding").GetBoolean(),
                                    MainWindowTitle = elem.GetProperty("MainWindowTitle").GetString() ?? "",
                                    SessionId = elem.GetProperty("SessionId").GetInt32()
                                });
                            }
                        }
                        else if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object)
                        {
                            var elem = doc.RootElement;
                            results.Add(new ProcessInfo
                            {
                                Id = elem.GetProperty("Id").GetInt32(),
                                ProcessName = elem.GetProperty("ProcessName").GetString() ?? "",
                                CPU = elem.GetProperty("CPU").GetDouble(),
                                WorkingSet = elem.GetProperty("WS").GetInt64(),
                                VirtualMemory = elem.GetProperty("VM").GetInt64(),
                                StartTime = elem.GetProperty("StartTime").GetDateTime(),
                                Responding = elem.GetProperty("Responding").GetBoolean(),
                                MainWindowTitle = elem.GetProperty("MainWindowTitle").GetString() ?? "",
                                SessionId = elem.GetProperty("SessionId").GetInt32()
                            });
                        }
                    }
                }
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to get processes: {ex.Message}", ex);
        }

        return results.OrderBy(p => p.ProcessName).ThenBy(p => p.Id).ToList();
    }

    /// <summary>
    /// Get CCM-related processes.
    /// </summary>
    public async Task<List<ProcessInfo>> GetCcmProcessesAsync(CancellationToken ct = default)
    {
        var all = await GetProcessesAsync(null, ct);
        return all.Where(p => p.ProcessName.IndexOf("ccm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              p.ProcessName.IndexOf("sms", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              p.ProcessName.Equals("wuauserv", StringComparison.OrdinalIgnoreCase) ||
                              p.ProcessName.Equals("bits", StringComparison.OrdinalIgnoreCase) ||
                              p.ProcessName.Equals("winmgmt", StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// Kill a process by ID.
    /// </summary>
    public async Task<bool> KillProcessAsync(int processId, CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return false;

                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $proc = Get-Process -Id {processId} -ErrorAction Stop
                    $proc.Kill()
                    'True'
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
                var result = psObjects.FirstOrDefault()?.BaseObject?.ToString();
                return string.Equals(result, "True", StringComparison.OrdinalIgnoreCase);
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to kill process: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Start a process (executable path, optional arguments).
    /// </summary>
    public async Task<bool> StartProcessAsync(string filePath, string? arguments = null, bool runAsAdmin = false, CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return false;

                var safePath = filePath.Replace("'", "''");
                var safeArgs = arguments?.Replace("'", "''") ?? "";
                var verb = runAsAdmin ? " -Verb RunAs" : "";

                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    Start-Process -FilePath '{safePath}' -ArgumentList '{safeArgs}'{verb} -ErrorAction Stop
                    'True'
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
                var result = psObjects.FirstOrDefault()?.BaseObject?.ToString();
                return string.Equals(result, "True", StringComparison.OrdinalIgnoreCase);
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to start process: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Get process details including modules/threads.
    /// </summary>
    public async Task<ProcessDetail?> GetProcessDetailAsync(int processId, CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return null;

                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $proc = Get-Process -Id {processId} -ErrorAction Stop
                    $modules = $proc.Modules | Select-Object ModuleName, FileName, FileVersionInfo | ConvertTo-Json -Depth 2
                    $threads = $proc.Threads | Select-Object Id, StartTime, PriorityLevel, ThreadState | ConvertTo-Json -Depth 2
                    [pscustomobject]@{{ Modules = $modules; Threads = $threads }}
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
                        // Would need to parse the custom object with Modules and Threads
                        return new ProcessDetail { ProcessId = processId };
                    }
                }
                return null;
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to get process detail: {ex.Message}", ex);
        }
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

internal sealed class ProcessInfo
{
    public int Id { get; set; }
    public string ProcessName { get; set; } = "";
    public double CPU { get; set; }
    public long WorkingSet { get; set; }
    public long VirtualMemory { get; set; }
    public DateTime StartTime { get; set; }
    public bool Responding { get; set; }
    public string MainWindowTitle { get; set; } = "";
    public int SessionId { get; set; }
}

internal sealed class ProcessDetail
{
    public int ProcessId { get; set; }
    public List<ProcessModuleInfo> Modules { get; set; } = new();
    public List<ProcessThreadInfo> Threads { get; set; } = new();
}

internal sealed class ProcessModuleInfo
{
    public string ModuleName { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FileVersion { get; set; } = "";
}

internal sealed class ProcessThreadInfo
{
    public int Id { get; set; }
    public DateTime StartTime { get; set; }
    public string PriorityLevel { get; set; } = "";
    public string ThreadState { get; set; } = "";
}