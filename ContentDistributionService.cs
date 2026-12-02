using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Content Distribution — DP content library, package distribution status, hash verification.
/// </summary>
internal sealed class ContentDistributionService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public ContentDistributionService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    /// <summary>
    /// Get distribution point content status (DP side).
    /// </summary>
    public async Task<List<DpContentInfo>> GetDpContentStatusAsync(CancellationToken ct = default)
    {
        var results = new List<DpContentInfo>();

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
                        $content = Get-WmiObject -Namespace 'root\SMS\Site_*' -Class 'SMS_DPContentInfo' -ErrorAction Stop
                        $content | Select-Object PackageID, PackageType, Version, LastUpdateTime, ContentHash, Size, SourceSite, DistributionPoints | ConvertTo-Json -Depth 3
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
                                results.Add(new DpContentInfo
                                {
                                    PackageID = elem.GetProperty("PackageID").GetString() ?? "",
                                    PackageType = elem.GetProperty("PackageType").GetInt32(),
                                    Version = elem.GetProperty("Version").GetInt32(),
                                    LastUpdateTime = elem.GetProperty("LastUpdateTime").GetDateTime(),
                                    ContentHash = elem.GetProperty("ContentHash").GetString() ?? "",
                                    Size = elem.GetProperty("Size").GetInt64(),
                                    SourceSite = elem.GetProperty("SourceSite").GetString() ?? "",
                                    DistributionPoints = ParseStringArray(elem, "DistributionPoints")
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
            throw new InvalidOperationException($"Failed to get DP content status: {ex.Message}", ex);
        }

        return results.OrderBy(d => d.PackageID).ToList();
    }

    /// <summary>
    /// Get package distribution status (client side - CCM_SoftwareDistribution).
    /// </summary>
    public async Task<List<PackageDistributionStatus>> GetPackageDistributionStatusAsync(CancellationToken ct = default)
    {
        var results = new List<PackageDistributionStatus>();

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
                        $status = Get-WmiObject -Namespace 'root\ccm\SoftwareDistribution' -Class 'CCM_SoftwareDistribution' -ErrorAction Stop
                        $status | Select-Object PackageID, PackageVersion, AdvertisementID, AssignmentID, Status, LastUpdateTime, ErrorCode | ConvertTo-Json -Depth 3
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
                                results.Add(new PackageDistributionStatus
                                {
                                    PackageID = elem.GetProperty("PackageID").GetString() ?? "",
                                    PackageVersion = elem.GetProperty("PackageVersion").GetInt32(),
                                    AdvertisementID = elem.GetProperty("AdvertisementID").GetString() ?? "",
                                    AssignmentID = elem.GetProperty("AssignmentID").GetString() ?? "",
                                    Status = elem.GetProperty("Status").GetInt32(),
                                    StatusText = GetStatusText(elem.GetProperty("Status").GetInt32()),
                                    LastUpdateTime = elem.GetProperty("LastUpdateTime").GetDateTime(),
                                    ErrorCode = elem.GetProperty("ErrorCode").GetInt32()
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
            throw new InvalidOperationException($"Failed to get package distribution status: {ex.Message}", ex);
        }

        return results.OrderBy(p => p.PackageID).ToList();
    }

    /// <summary>
    /// Get content library info (DP side).
    /// </summary>
    public async Task<ContentLibraryInfo> GetContentLibraryInfoAsync(CancellationToken ct = default)
    {
        var result = new ContentLibraryInfo();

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
                        $lib = Get-WmiObject -Namespace 'root\SMS\Site_*' -Class 'SMS_ContentLibrary' -ErrorAction Stop
                        $lib | Select-Object TotalSize, FreeSize, ContentCount, PackageCount | ConvertTo-Json -Depth 2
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
                                result.TotalSize = elem.GetProperty("TotalSize").GetInt64();
                                result.FreeSize = elem.GetProperty("FreeSize").GetInt64();
                                result.ContentCount = elem.GetProperty("ContentCount").GetInt32();
                                result.PackageCount = elem.GetProperty("PackageCount").GetInt32();
                            }
                        }
                    }
                }
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to get content library info: {ex.Message}", ex);
        }

        return result;
    }

    /// <summary>
    /// Verify content hash on DP.
    /// </summary>
    public async Task<bool> VerifyContentHashAsync(string packageID, string expectedHash, CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return false;

                var safePkg = packageID.Replace("'", "''");
                var safeHash = expectedHash.Replace("'", "''");
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $content = Get-WmiObject -Namespace 'root\SMS\Site_*' -Class 'SMS_DPContentInfo' -Filter ""PackageID = '{safePkg}'"" -ErrorAction Stop
                    if ($content -and $content.ContentHash -eq '{safeHash}') {{ 'True' }} else {{ 'False' }}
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
            throw new InvalidOperationException($"Failed to verify content hash: {ex.Message}", ex);
        }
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
            0 => "Success",
            1 => "In Progress",
            2 => "Failed",
            3 => "Retrying",
            4 => "Pending",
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

internal sealed class DpContentInfo
{
    public string PackageID { get; set; } = "";
    public int PackageType { get; set; }
    public int Version { get; set; }
    public DateTime? LastUpdateTime { get; set; }
    public string ContentHash { get; set; } = "";
    public long Size { get; set; }
    public string SourceSite { get; set; } = "";
    public List<string> DistributionPoints { get; set; } = new();
}

internal sealed class PackageDistributionStatus
{
    public string PackageID { get; set; } = "";
    public int PackageVersion { get; set; }
    public string AdvertisementID { get; set; } = "";
    public string AssignmentID { get; set; } = "";
    public int Status { get; set; }
    public string StatusText { get; set; } = "";
    public DateTime? LastUpdateTime { get; set; }
    public int ErrorCode { get; set; }
}

internal sealed class ContentLibraryInfo
{
    public long TotalSize { get; set; }
    public long FreeSize { get; set; }
    public int ContentCount { get; set; }
    public int PackageCount { get; set; }
}