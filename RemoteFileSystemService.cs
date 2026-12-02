using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Remote file system and registry browser.
/// </summary>
internal sealed class RemoteFileSystemService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public RemoteFileSystemService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    // ========== FILE SYSTEM ==========

    /// <summary>
    /// List directory contents.
    /// </summary>
    public async Task<List<RemoteFileInfo>> ListDirectoryAsync(string path, CancellationToken ct = default)
    {
        var results = new List<RemoteFileInfo>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var safePath = path.Replace("'", "''");
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $path = '{safePath}'
                    if (-not (Test-Path -LiteralPath $path)) {{
                        throw [System.IO.DirectoryNotFoundException]""Path not found: $path""
                    }}
                    Get-ChildItem -LiteralPath $path -ErrorAction Stop | Select-Object Name, FullName, LastWriteTime, Length, Attributes, PSIsContainer | ConvertTo-Json -Depth 2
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
                                results.Add(new RemoteFileInfo
                                {
                                    Name = elem.GetProperty("Name").GetString() ?? "",
                                    FullName = elem.GetProperty("FullName").GetString() ?? "",
                                    LastWriteTime = elem.GetProperty("LastWriteTime").GetDateTime(),
                                    Length = elem.GetProperty("Length").GetInt64(),
                                    Attributes = elem.GetProperty("Attributes").GetString() ?? "",
                                    IsDirectory = elem.GetProperty("PSIsContainer").GetBoolean()
                                });
                            }
                        }
                        else if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object)
                        {
                            results.Add(new RemoteFileInfo
                            {
                                Name = doc.RootElement.GetProperty("Name").GetString() ?? "",
                                FullName = doc.RootElement.GetProperty("FullName").GetString() ?? "",
                                LastWriteTime = doc.RootElement.GetProperty("LastWriteTime").GetDateTime(),
                                Length = doc.RootElement.GetProperty("Length").GetInt64(),
                                Attributes = doc.RootElement.GetProperty("Attributes").GetString() ?? "",
                                IsDirectory = doc.RootElement.GetProperty("PSIsContainer").GetBoolean()
                            });
                        }
                    }
                }
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to list directory: {ex.Message}", ex);
        }

        return results.OrderBy(f => !f.IsDirectory).ThenBy(f => f.Name).ToList();
    }

    /// <summary>
    /// Read file contents (text).
    /// </summary>
    public async Task<string> ReadFileTextAsync(string path, CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return "";

                var safePath = path.Replace("'", "''");
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    Get-Content -LiteralPath '{safePath}' -Raw -ErrorAction Stop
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
                var sb = new StringBuilder();
                foreach (var obj in psObjects)
                {
                    if (obj.BaseObject != null)
                        sb.AppendLine(obj.BaseObject.ToString());
                }
                return sb.ToString();
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to read file: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Get file hash (SHA256).
    /// </summary>
    public async Task<string> GetFileHashAsync(string path, string algorithm = "SHA256", CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return "";

                var safePath = path.Replace("'", "''");
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $alg = [System.Security.Cryptography.HashAlgorithm]::Create('{algorithm}')
                    $stream = [System.IO.File]::OpenRead('{path.Replace("'", "''")}')
                    $hash = $alg.ComputeHash($stream)
                    $stream.Close()
                    [BitConverter]::ToString($hash).Replace('-', '').ToLower()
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
                    if (obj.BaseObject is string hash && !string.IsNullOrWhiteSpace(hash))
                        return hash;
                }
                return "";
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to compute hash: {ex.Message}", ex);
        }
    }

    // ========== REGISTRY ==========

    /// <summary>
    /// List registry subkeys and values.
    /// </summary>
    public async Task<RegistryKeyInfo> GetRegistryKeyAsync(string hive, string subKey, CancellationToken ct = default)
    {
        var result = new RegistryKeyInfo { Hive = hive, SubKey = subKey };

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var safeHive = hive.Replace("'", "''");
                var safeSubKey = subKey.Replace("'", "''");
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $reg = [Microsoft.Win32.RegistryKey]::OpenRemoteBaseKey('{safeHive}', '{_computerName}')
                    $key = $reg.OpenSubKey('{safeSubKey}')
                    if (-not $key) {{
                        throw [System.Exception]""Registry key not found: {safeHive}\\{safeSubKey}""
                    }}
                    $subKeys = $key.GetSubKeyNames()
                    $values = @()
                    foreach ($name in $key.GetValueNames()) {{
                        $value = $key.GetValue($name)
                        $type = $key.GetValueKind($name)
                        $values += [pscustomobject]@{{ Name = $name; Value = $value; Type = $type.ToString() }}
                    }}
                    [pscustomobject]@{{
                        SubKeys = $subKeys
                        Values = $values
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
                        var root = doc.RootElement;

                        if (root.TryGetProperty("SubKeys", out var subKeysElem) && subKeysElem.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var elem in subKeysElem.EnumerateArray())
                                result.SubKeys.Add(elem.GetString() ?? "");
                        }

                        if (root.TryGetProperty("Values", out var valuesElem) && valuesElem.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var elem in valuesElem.EnumerateArray())
                            {
                                result.Values.Add(new RegistryValueInfo
                                {
                                    Name = elem.GetProperty("Name").GetString() ?? "",
                                    Value = elem.GetProperty("Value").GetString() ?? "",
                                    Type = elem.GetProperty("Type").GetString() ?? ""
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
            throw new InvalidOperationException($"Failed to read registry key: {ex.Message}", ex);
        }

        return result;
    }

    /// <summary>
    /// Search registry for a value.
    /// </summary>
    public async Task<List<RegistrySearchResult>> SearchRegistryAsync(string hive, string subKey, string searchTerm, CancellationToken ct = default)
    {
        var results = new List<RegistrySearchResult>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var safeHive = hive.Replace("'", "''");
                var safeSubKey = subKey.Replace("'", "''");
                var safeTerm = searchTerm.Replace("'", "''");
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $reg = [Microsoft.Win32.RegistryKey]::OpenRemoteBaseKey('{safeHive}', '{_computerName}')
                    $key = $reg.OpenSubKey('{safeSubKey}')
                    if (-not $key) {{ return }}
                    $results = @()
                    function Search-Key($key, $path) {{
                        foreach ($name in $key.GetValueNames()) {{
                            $value = $key.GetValue($name)
                            if ($value -like '*{safeTerm}*') {{
                                $results += [pscustomobject]@{{
                                    Path = $path
                                    Name = $name
                                    Value = $value
                                    Type = $key.GetValueKind($name).ToString()
                                }}
                            }}
                        }}
                        foreach ($sub in $key.GetSubKeyNames()) {{
                            $subKey = $key.OpenSubKey($sub)
                            if ($subKey) {{ Search-Key $subKey ($path + '\' + $sub) }}
                        }}
                    }}
                    Search-Key $key '{safeSubKey}'
                    $results | ConvertTo-Json -Depth 3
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
                                results.Add(new RegistrySearchResult
                                {
                                    Hive = hive,
                                    Path = elem.GetProperty("Path").GetString() ?? "",
                                    Name = elem.GetProperty("Name").GetString() ?? "",
                                    Value = elem.GetProperty("Value").GetString() ?? "",
                                    Type = elem.GetProperty("Type").GetString() ?? ""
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
            throw new InvalidOperationException($"Failed to search registry: {ex.Message}", ex);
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

// Result types
internal sealed class RemoteFileInfo
{
    public string Name { get; set; } = "";
    public string FullName { get; set; } = "";
    public DateTime LastWriteTime { get; set; }
    public long Length { get; set; }
    public string Attributes { get; set; } = "";
    public bool IsDirectory { get; set; }
}

internal sealed class RegistryKeyInfo
{
    public string Hive { get; set; } = "";
    public string SubKey { get; set; } = "";
    public List<string> SubKeys { get; set; } = new();
    public List<RegistryValueInfo> Values { get; set; } = new();
}

internal sealed class RegistryValueInfo
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public string Type { get; set; } = "";
}

internal sealed class RegistrySearchResult
{
    public string Hive { get; set; } = "";
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public string Type { get; set; } = "";
}