using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Update Compliance — per-update status, deployment status, scan results.
/// </summary>
internal sealed class UpdateComplianceService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public UpdateComplianceService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    /// <summary>
    /// Get all software updates with compliance state.
    /// </summary>
    public async Task<List<UpdateInfo>> GetUpdatesAsync(CancellationToken ct = default)
    {
        var results = new List<UpdateInfo>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var script = @"
                    $ErrorActionPreference = 'Stop'
                    $session = New-Object -ComObject Microsoft.Update.Session
                    $searcher = $session.CreateUpdateSearcher()
                    $searcher.Online = $false
                    $result = $searcher.Search('IsInstalled=0 or IsInstalled=1')
                    $result.Updates | Select-Object Title, Description, KBArticleIDs, SupportUrl, IsInstalled, IsDownloaded, IsHidden, MsrcSeverity, MsrcBulletinID, Categories, LastDeploymentChangeTime | ConvertTo-Json -Depth 3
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
                                results.Add(new UpdateInfo
                                {
                                    Title = elem.GetProperty("Title").GetString() ?? "",
                                    Description = elem.GetProperty("Description").GetString() ?? "",
                                    KBIDs = ParseStringArray(elem, "KBArticleIDs"),
                                    SupportUrl = elem.GetProperty("SupportUrl").GetString() ?? "",
                                    IsInstalled = elem.GetProperty("IsInstalled").GetBoolean(),
                                    IsDownloaded = elem.GetProperty("IsDownloaded").GetBoolean(),
                                    IsHidden = elem.GetProperty("IsHidden").GetBoolean(),
                                    Severity = elem.GetProperty("MsrcSeverity").GetString() ?? "",
                                    BulletinID = elem.GetProperty("MsrcBulletinID").GetString() ?? "",
                                    Categories = ParseStringArray(elem, "Categories"),
                                    LastDeploymentChange = elem.GetProperty("LastDeploymentChangeTime").GetDateTime()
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
            throw new InvalidOperationException($"Failed to get updates: {ex.Message}", ex);
        }

        return results.OrderBy(u => u.IsInstalled).ThenBy(u => u.Title).ToList();
    }

    /// <summary>
    /// Get updates missing (not installed).
    /// </summary>
    public async Task<List<UpdateInfo>> GetMissingUpdatesAsync(CancellationToken ct = default)
    {
        var all = await GetUpdatesAsync(ct);
        return all.Where(u => !u.IsInstalled).OrderBy(u => u.Title).ToList();
    }

    /// <summary>
    /// Get updates installed but not compliant (e.g., pending reboot).
    /// </summary>
    public async Task<List<UpdateInfo>> GetNonCompliantUpdatesAsync(CancellationToken ct = default)
    {
        var all = await GetUpdatesAsync(ct);
        return all.Where(u => u.IsInstalled && (u.IsDownloaded || u.IsHidden)).OrderBy(u => u.Title).ToList();
    }

    /// <summary>
    /// Get update deployment status from ConfigMgr (CCM_UpdateStatus).
    /// </summary>
    public async Task<List<DeploymentStatus>> GetDeploymentStatusAsync(CancellationToken ct = default)
    {
        var results = new List<DeploymentStatus>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var script = @"
                    $ErrorActionPreference = 'Stop'
                    try {
                        $status = Get-WmiObject -Namespace 'root\ccm\SoftwareUpdates\UpdatesStore' -Class 'CCM_UpdateStatus' -ErrorAction Stop
                        $status | Select-Object UpdateID, Status, LastEnforcementTime, ErrorCode, HResult | ConvertTo-Json -Depth 3
                    } catch {
                        @()
                    }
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
                                results.Add(new DeploymentStatus
                                {
                                    UpdateID = elem.GetProperty("UpdateID").GetString() ?? "",
                                    Status = elem.GetProperty("Status").GetInt32(),
                                    StatusText = GetStatusText(elem.GetProperty("Status").GetInt32()),
                                    LastEnforcementTime = elem.GetProperty("LastEnforcementTime").GetDateTime(),
                                    ErrorCode = elem.GetProperty("ErrorCode").GetInt32(),
                                    HResult = elem.GetProperty("HResult").GetInt32()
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
            throw new InvalidOperationException($"Failed to get deployment status: {ex.Message}", ex);
        }

        return results;
    }

    /// <summary>
    /// Get update scan history.
    /// </summary>
    public async Task<List<ScanHistoryEntry>> GetScanHistoryAsync(CancellationToken ct = default)
    {
        var results = new List<ScanHistoryEntry>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var script = @"
                    $ErrorActionPreference = 'Stop'
                    $session = New-Object -ComObject Microsoft.Update.Session
                    $history = $session.QueryHistory(0, 50)
                    $history | Select-Object Date, Title, Description, ResultCode, Operation | ConvertTo-Json -Depth 2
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
                                results.Add(new ScanHistoryEntry
                                {
                                    Date = elem.GetProperty("Date").GetDateTime(),
                                    Title = elem.GetProperty("Title").GetString() ?? "",
                                    Description = elem.GetProperty("Description").GetString() ?? "",
                                    ResultCode = elem.GetProperty("ResultCode").GetInt32(),
                                    ResultText = GetResultText(elem.GetProperty("ResultCode").GetInt32()),
                                    Operation = elem.GetProperty("Operation").GetString() ?? ""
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
            throw new InvalidOperationException($"Failed to get scan history: {ex.Message}", ex);
        }

        return results.OrderByDescending(s => s.Date).ToList();
    }

    private static List<string> ParseStringArray(System.Text.Json.JsonElement elem, string propertyName)
    {
        var list = new List<string>();
        if (elem.TryGetProperty(propertyName, out var prop) && prop.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var elem2 in prop.EnumerateArray())
                list.Add(elem2.GetString() ?? "");
        }
        return list;
    }

    private static string GetStatusText(int status)
    {
        return status switch
        {
            0 => "Unknown",
            1 => "Not Required",
            2 => "Required",
            3 => "Downloaded",
            4 => "Installed",
            5 => "Installed Pending Reboot",
            6 => "Failed",
            7 => "Error",
            _ => "Unknown"
        };
    }

    private static string GetResultText(int code)
    {
        return code switch
        {
            0 => "Not Started",
            1 => "In Progress",
            2 => "Succeeded",
            3 => "Succeeded With Errors",
            4 => "Failed",
            5 => "Aborted",
            _ => "Unknown"
        };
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

internal sealed class UpdateInfo
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> KBIDs { get; set; } = new();
    public string SupportUrl { get; set; } = "";
    public bool IsInstalled { get; set; }
    public bool IsDownloaded { get; set; }
    public bool IsHidden { get; set; }
    public string Severity { get; set; } = "";
    public string BulletinID { get; set; } = "";
    public List<string> Categories { get; set; } = new();
    public DateTime LastDeploymentChange { get; set; }
    public bool IsCompliant => IsInstalled || IsHidden;
}

internal sealed class DeploymentStatus
{
    public string UpdateID { get; set; } = "";
    public int Status { get; set; }
    public string StatusText { get; set; } = "";
    public DateTime? LastEnforcementTime { get; set; }
    public int ErrorCode { get; set; }
    public int HResult { get; set; }
}

internal sealed class ScanHistoryEntry
{
    public DateTime Date { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int ResultCode { get; set; }
    public string ResultText { get; set; } = "";
    public string Operation { get; set; } = "";
}