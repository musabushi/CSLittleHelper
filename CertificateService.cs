using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Remote Certificate Manager — view cert stores, check expiry, export.
/// </summary>
internal sealed class CertificateService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public CertificateService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    /// <summary>
    /// List certificates in a store.
    /// </summary>
    public async Task<List<CertificateInfo>> GetCertificatesAsync(StoreName storeName = StoreName.My, StoreLocation storeLocation = StoreLocation.LocalMachine, CancellationToken ct = default)
    {
        var results = new List<CertificateInfo>();

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return;

                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $store = New-Object System.Security.Cryptography.X509Certificates.X509Store('{storeName}', '{storeLocation}')
                    $store.Open('ReadOnly')
                    $certs = $store.Certificates | Select-Object Subject, Issuer, Thumbprint, NotBefore, NotAfter, SerialNumber, HasPrivateKey, FriendlyName, DnsNameList | ConvertTo-Json -Depth 3
                    $store.Close()
                    $certs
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
                                results.Add(new CertificateInfo
                                {
                                    Subject = elem.GetProperty("Subject").GetString() ?? "",
                                    Issuer = elem.GetProperty("Issuer").GetString() ?? "",
                                    Thumbprint = elem.GetProperty("Thumbprint").GetString() ?? "",
                                    NotBefore = elem.GetProperty("NotBefore").GetDateTime(),
                                    NotAfter = elem.GetProperty("NotAfter").GetDateTime(),
                                    SerialNumber = elem.GetProperty("SerialNumber").GetString() ?? "",
                                    HasPrivateKey = elem.GetProperty("HasPrivateKey").GetBoolean(),
                                    FriendlyName = elem.GetProperty("FriendlyName").GetString() ?? "",
                                    DnsNames = ParseDnsNames(elem)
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
            throw new InvalidOperationException($"Failed to get certificates: {ex.Message}", ex);
        }

        return results.OrderBy(c => c.NotAfter).ToList();
    }

    private static List<string> ParseDnsNames(System.Text.Json.JsonElement elem)
    {
        var list = new List<string>();
        if (elem.TryGetProperty("DnsNameList", out var dnsElem) && dnsElem.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var dns in dnsElem.EnumerateArray())
            {
                if (dns.TryGetProperty("Unicode", out var unicode))
                    list.Add(unicode.GetString() ?? "");
            }
        }
        return list;
    }

    /// <summary>
    /// Get certificates expiring within specified days.
    /// </summary>
    public async Task<List<CertificateInfo>> GetExpiringCertificatesAsync(int days = 30, CancellationToken ct = default)
    {
        var all = await GetCertificatesAsync(StoreName.My, StoreLocation.LocalMachine, ct);
        var cutoff = DateTime.UtcNow.AddDays(days);
        return all.Where(c => c.NotAfter <= cutoff).OrderBy(c => c.NotAfter).ToList();
    }

    /// <summary>
    /// Get SMS/SCCM specific certificates.
    /// </summary>
    public async Task<List<CertificateInfo>> GetSmsCertificatesAsync(CancellationToken ct = default)
    {
        var all = await GetCertificatesAsync(StoreName.My, StoreLocation.LocalMachine, ct);
        return all.Where(c =>
            c.Subject.IndexOf("SMS", StringComparison.OrdinalIgnoreCase) >= 0 ||
            c.Subject.IndexOf("ConfigMgr", StringComparison.OrdinalIgnoreCase) >= 0 ||
            c.Subject.IndexOf("SCCM", StringComparison.OrdinalIgnoreCase) >= 0 ||
            c.FriendlyName.IndexOf("SMS", StringComparison.OrdinalIgnoreCase) >= 0 ||
            c.FriendlyName.IndexOf("ConfigMgr", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
    }

    /// <summary>
    /// Export certificate to file (Base64 or PFX).
    /// </summary>
    public async Task<string> ExportCertificateAsync(string thumbprint, string format = "Base64", CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return "";

                var safeThumb = thumbprint.Replace("'", "''");
                var script = format.Equals("PFX", StringComparison.OrdinalIgnoreCase)
                    ? $@"
                        $ErrorActionPreference = 'Stop'
                        $cert = Get-ChildItem -Path Cert:\LocalMachine\My | Where-Object {{ $_.Thumbprint -eq '{safeThumb}' }}
                        if (-not $cert) {{ throw [Exception] 'Certificate not found' }}
                        $bytes = $cert.Export('Pfx', '')
                        [Convert]::ToBase64String($bytes)
                    "
                    : $@"
                        $ErrorActionPreference = 'Stop'
                        $cert = Get-ChildItem -Path Cert:\LocalMachine\My | Where-Object {{ $_.Thumbprint -eq '{safeThumb}' }}
                        if (-not $cert) {{ throw [Exception] 'Certificate not found' }}
                        [Convert]::ToBase64String($cert.RawData)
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
                    if (obj.BaseObject is string b64 && !string.IsNullOrWhiteSpace(b64))
                        return b64;
                }
                return "";
            }, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to export certificate: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Import certificate (Base64).
    /// </summary>
    public async Task<bool> ImportCertificateAsync(string base64Cert, string password = "", StoreName storeName = StoreName.My, StoreLocation storeLocation = StoreLocation.LocalMachine, CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return false;

                var safeB64 = base64Cert.Replace("'", "''");
                var safePass = password.Replace("'", "''");
                var script = string.IsNullOrWhiteSpace(password)
                    ? $@"
                        $ErrorActionPreference = 'Stop'
                        $bytes = [Convert]::FromBase64String('{safeB64}')
                        $cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($bytes)
                        $store = New-Object System.Security.Cryptography.X509Certificates.X509Store('{storeName}', '{storeLocation}')
                        $store.Open('ReadWrite')
                        $store.Add($cert)
                        $store.Close()
                        'True'
                    "
                    : $@"
                        $ErrorActionPreference = 'Stop'
                        $bytes = [Convert]::FromBase64String('{safeB64}')
                        $cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($bytes, '{safePass}', [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::PersistKeySet)
                        $store = New-Object System.Security.Cryptography.X509Certificates.X509Store('{storeName}', '{storeLocation}')
                        $store.Open('ReadWrite')
                        $store.Add($cert)
                        $store.Close()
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
            throw new InvalidOperationException($"Failed to import certificate: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Delete certificate by thumbprint.
    /// </summary>
    public async Task<bool> DeleteCertificateAsync(string thumbprint, CancellationToken ct = default)
    {
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null) return false;

                var safeThumb = thumbprint.Replace("'", "''");
                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    $cert = Get-ChildItem -Path Cert:\LocalMachine\My | Where-Object {{ $_.Thumbprint -eq '{safeThumb}' }}
                    if (-not $cert) {{ throw [Exception] 'Certificate not found' }}
                    $store = New-Object System.Security.Cryptography.X509Certificates.X509Store('My', 'LocalMachine')
                    $store.Open('ReadWrite')
                    $store.Remove($cert)
                    $store.Close()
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
            throw new InvalidOperationException($"Failed to delete certificate: {ex.Message}", ex);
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

internal sealed class CertificateInfo
{
    public string Subject { get; set; } = "";
    public string Issuer { get; set; } = "";
    public string Thumbprint { get; set; } = "";
    public DateTime NotBefore { get; set; }
    public DateTime NotAfter { get; set; }
    public string SerialNumber { get; set; } = "";
    public bool HasPrivateKey { get; set; }
    public string FriendlyName { get; set; } = "";
    public List<string> DnsNames { get; set; } = new();
    public int DaysUntilExpiry => (int)(NotAfter - DateTime.UtcNow).TotalDays;
    public bool IsExpired => NotAfter < DateTime.UtcNow;
    public bool IsExpiringSoon => DaysUntilExpiry <= 30 && !IsExpired;
}