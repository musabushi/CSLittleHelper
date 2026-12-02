using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Remote Scheduled Tasks management.
/// </summary>
internal sealed class ScheduledTasksService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public ScheduledTasksService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    /// <summary>
    /// List all scheduled tasks (optionally filtered by path).
    /// </summary>
    public async Task<List<ScheduledTaskInfo>> GetTasksAsync(string? taskPath = null, CancellationToken ct = default)
    {
        var results = new List<ScheduledTaskInfo>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var safePath = (taskPath ?? @"\").Replace("'", "''");
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $tasks = Get-ScheduledTask -TaskPath '{safePath}' -ErrorAction SilentlyContinue
                    if ($tasks) {{
                        $tasks | ForEach-Object {{
                            $info = $_
                            $state = $info.State
                            $nextRun = $info.NextRunTime
                            $lastRun = $info.LastRunTime
                            $lastResult = $info.LastTaskResult
                            [pscustomobject]@{{
                                TaskName = $info.TaskName
                                TaskPath = $info.TaskPath
                                State = $state.ToString()
                                Enabled = $info.Settings.Enabled
                                NextRunTime = $nextRun
                                LastRunTime = $lastRun
                                LastRunResult = $lastResult
                                Actions = ($info.Actions | ForEach-Object {{ $_.Execute + ' ' + $_.Arguments }} -join ' | ')
                                Triggers = ($info.Triggers | ForEach-Object {{ $_.GetType().Name }} -join ', ')
                            }}
                        }} | ConvertTo-Json -Depth 3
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
                                results.Add(new ScheduledTaskInfo
                                {
                                    TaskName = elem.GetProperty("TaskName").GetString() ?? "",
                                    TaskPath = elem.GetProperty("TaskPath").GetString() ?? "",
                                    State = elem.GetProperty("State").GetString() ?? "",
                                    Enabled = elem.GetProperty("Enabled").GetBoolean(),
                                    NextRunTime = elem.GetProperty("NextRunTime").GetDateTime(),
                                    LastRunTime = elem.GetProperty("LastRunTime").GetDateTime(),
                                    LastRunResult = elem.GetProperty("LastRunResult").GetInt32(),
                                    Actions = elem.GetProperty("Actions").GetString() ?? "",
                                    Triggers = elem.GetProperty("Triggers").GetString() ?? ""
                                });
                            }
                        }
                        else if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object)
                        {
                            var elem = doc.RootElement;
                            results.Add(new ScheduledTaskInfo
                            {
                                TaskName = elem.GetProperty("TaskName").GetString() ?? "",
                                TaskPath = elem.GetProperty("TaskPath").GetString() ?? "",
                                State = elem.GetProperty("State").GetString() ?? "",
                                Enabled = elem.GetProperty("Enabled").GetBoolean(),
                                NextRunTime = elem.GetProperty("NextRunTime").GetDateTime(),
                                LastRunTime = elem.GetProperty("LastRunTime").GetDateTime(),
                                LastRunResult = elem.GetProperty("LastRunResult").GetInt32(),
                                Actions = elem.GetProperty("Actions").GetString() ?? "",
                                Triggers = elem.GetProperty("Triggers").GetString() ?? ""
                            });
                        }
                    }
                }
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to get scheduled tasks: {ex.Message}", ex);
        }

        return results.OrderBy(t => t.TaskPath).ThenBy(t => t.TaskName).ToList();
    }

    /// <summary>
    /// Get CCM-specific tasks.
    /// </summary>
    public async Task<List<ScheduledTaskInfo>> GetCcmTasksAsync(CancellationToken ct = default)
    {
        return await GetTasksAsync(@"\Microsoft\Configuration Manager\", ct);
    }

    /// <summary>
    /// Enable/disable a task.
    /// </summary>
    public async Task<bool> SetTaskEnabledAsync(string taskName, string taskPath, bool enabled, CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return false;

                var safeName = taskName.Replace("'", "''");
                var safePath = taskPath.Replace("'", "''");
                var action = enabled ? "Enable" : "Disable";
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $task = Get-ScheduledTask -TaskName '{taskName.Replace("'", "''")}' -TaskPath '{taskPath.Replace("'", "''")}' -ErrorAction Stop
                    {action}-ScheduledTask -InputObject $task -ErrorAction Stop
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
            throw new InvalidOperationException($"Failed to { (true ? "enable" : "disable") } task: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Run a task immediately.
    /// </summary>
    public async Task<bool> RunTaskAsync(string taskName, string taskPath, CancellationToken ct = default)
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
                    $task = Get-ScheduledTask -TaskName '{taskName.Replace("'", "''")}' -TaskPath '{taskPath.Replace("'", "''")}' -ErrorAction Stop
                    Start-ScheduledTask -InputObject $task -ErrorAction Stop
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
            throw new InvalidOperationException($"Failed to run task: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Get task history (requires event log).
    /// </summary>
    public async Task<List<TaskHistoryEntry>> GetTaskHistoryAsync(string taskName, string taskPath, int maxEntries = 50, CancellationToken ct = default)
    {
        var results = new List<TaskHistoryEntry>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var safeName = taskName.Replace("'", "''");
                var safePath = taskPath.Replace("'", "''");
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $logs = Get-WinEvent -LogName 'Microsoft-Windows-TaskScheduler/Operational' -MaxEvents {maxEntries * 2} -ErrorAction SilentlyContinue | Where-Object {{
                        $_.Properties[0].Value -eq '{taskName.Replace("'", "''")}' -and $_.Properties[1].Value -like '*{taskPath.Replace("'", "''")}*'
                    }} | Select-Object -First {maxEntries} TimeCreated, Id, LevelDisplayName, Message | ConvertTo-Json -Depth 2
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
                                results.Add(new TaskHistoryEntry
                                {
                                    TimeCreated = elem.GetProperty("TimeCreated").GetDateTime(),
                                    EventId = elem.GetProperty("Id").GetInt32(),
                                    Level = elem.GetProperty("LevelDisplayName").GetString() ?? "",
                                    Message = elem.GetProperty("Message").GetString() ?? ""
                                });
                            }
                        }
                    }
                }
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to get task history: {ex.Message}", ex);
        }

        return results;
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

internal sealed class ScheduledTaskInfo
{
    public string TaskName { get; set; } = "";
    public string TaskPath { get; set; } = "";
    public string State { get; set; } = "";
    public bool Enabled { get; set; }
    public DateTime? NextRunTime { get; set; }
    public DateTime? LastRunTime { get; set; }
    public int LastRunResult { get; set; }
    public string Actions { get; set; } = "";
    public string Triggers { get; set; } = "";
}

internal sealed class TaskHistoryEntry
{
    public DateTime TimeCreated { get; set; }
    public int EventId { get; set; }
    public string Level { get; set; } = "";
    public string Message { get; set; } = "";
}