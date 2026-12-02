using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Driver/Device Inventory — list drivers, versions, unsigned drivers, device problems.
/// </summary>
internal sealed class DriverInventoryService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private PowerShell? _powerShell;
    private bool _disposed;

    public DriverInventoryService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    /// <summary>
    /// List all drivers with details.
    /// </summary>
    public async Task<List<DriverInfo>> GetDriversAsync(bool onlyUnsigned = false, bool onlyProblemDevices = false, CancellationToken ct = default)
    {
        var results = new List<DriverInfo>();

        try
        {
            await Task.Run(
                () =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null)
                {
                    return;
                }

                var whereClauses = new List<string>();
                if (onlyUnsigned)
                {
                    whereClauses.Add("$_.IsSigned -eq $$false");
                }

                if (onlyProblemDevices)
                {
                    whereClauses.Add("$_.Problem -ne 0 -and $_.Problem -ne $$null");
                }

                var whereClause = whereClauses.Count > 0
                    ? $" | Where-Object {{ {string.Join(" -and ", whereClauses)} }}"
                    : string.Empty;

                var script = $@"
                    $ErrorActionPreference = 'Stop'
                    Get-WmiObject -Class Win32_PnPSignedDriver{whereClause} | Select-Object DeviceName, ClassGuid, DriverVersion, DriverDate, Manufacturer, ProviderName, InfName, IsSigned, Signer | ConvertTo-Json -Depth 2
                ";

                _powerShell.Commands.Clear();
                _powerShell.AddScript(script);

                var psObjects = PowerShellPipelineInvoker.Invoke(_powerShell, ct);
                foreach (var obj in psObjects)
                {
                    if (obj.BaseObject is string json && !string.IsNullOrWhiteSpace(json))
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(json);
                        if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var elem in doc.RootElement.EnumerateArray())
                            {
                                results.Add(new DriverInfo
                                {
                                    DeviceName = elem.GetProperty("DeviceName").GetString() ?? string.Empty,
                                    ClassGuid = elem.GetProperty("ClassGuid").GetString() ?? string.Empty,
                                    DriverVersion = elem.GetProperty("DriverVersion").GetString() ?? string.Empty,
                                    DriverDate = elem.GetProperty("DriverDate").GetString() ?? string.Empty,
                                    Manufacturer = elem.GetProperty("Manufacturer").GetString() ?? string.Empty,
                                    ProviderName = elem.GetProperty("ProviderName").GetString() ?? string.Empty,
                                    InfName = elem.GetProperty("InfName").GetString() ?? string.Empty,
                                    IsSigned = elem.GetProperty("IsSigned").GetBoolean(),
                                    Signer = elem.GetProperty("Signer").GetString() ?? string.Empty,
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
            throw new InvalidOperationException($"Failed to get drivers: {ex.Message}", ex);
        }

        return results.OrderBy(d => d.DeviceName).ToList();
    }

    /// <summary>
    /// Get devices with problems (Device Manager error codes).
    /// </summary>
    public async Task<List<DeviceProblemInfo>> GetProblemDevicesAsync(CancellationToken ct = default)
    {
        var results = new List<DeviceProblemInfo>();

        try
        {
            await Task.Run(
                () =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null)
                {
                    return;
                }

                var script = @"
                    $ErrorActionPreference = 'Stop'
                    Get-WmiObject -Class Win32_PnPEntity | Where-Object { $_.ConfigManagerErrorCode -ne 0 } | Select-Object Name, DeviceID, ConfigManagerErrorCode, Status, Description, Manufacturer, ClassGuid | ConvertTo-Json -Depth 2
                ";

                _powerShell.Commands.Clear();
                _powerShell.AddScript(script);

                var psObjects = PowerShellPipelineInvoker.Invoke(_powerShell, ct);
                foreach (var obj in psObjects)
                {
                    if (obj.BaseObject is string json && !string.IsNullOrWhiteSpace(json))
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(json);
                        if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var elem in doc.RootElement.EnumerateArray())
                            {
                                results.Add(new DeviceProblemInfo
                                {
                                    Name = elem.GetProperty("Name").GetString() ?? string.Empty,
                                    DeviceID = elem.GetProperty("DeviceID").GetString() ?? string.Empty,
                                    ErrorCode = elem.GetProperty("ConfigManagerErrorCode").GetInt32(),
                                    ErrorDescription = GetErrorDescription(elem.GetProperty("ConfigManagerErrorCode").GetInt32()),
                                    Status = elem.GetProperty("Status").GetString() ?? string.Empty,
                                    Description = elem.GetProperty("Description").GetString() ?? string.Empty,
                                    Manufacturer = elem.GetProperty("Manufacturer").GetString() ?? string.Empty,
                                    ClassGuid = elem.GetProperty("ClassGuid").GetString() ?? string.Empty,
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
            throw new InvalidOperationException($"Failed to get problem devices: {ex.Message}", ex);
        }

        return results.OrderBy(d => d.ErrorCode).ToList();
    }

    /// <summary>
    /// Get all devices (like Device Manager).
    /// </summary>
    public async Task<List<DeviceInfo>> GetAllDevicesAsync(CancellationToken ct = default)
    {
        var results = new List<DeviceInfo>();

        try
        {
            await Task.Run(
                () =>
            {
                ct.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null || _powerShell is null)
                {
                    return;
                }

                var script = @"
                    $ErrorActionPreference = 'Stop'
                    Get-WmiObject -Class Win32_PnPEntity | Select-Object Name, DeviceID, ConfigManagerErrorCode, Status, Description, Manufacturer, ClassGuid, Present, Service | ConvertTo-Json -Depth 2
                ";

                _powerShell.Commands.Clear();
                _powerShell.AddScript(script);

                var psObjects = PowerShellPipelineInvoker.Invoke(_powerShell, ct);
                foreach (var obj in psObjects)
                {
                    if (obj.BaseObject is string json && !string.IsNullOrWhiteSpace(json))
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(json);
                        if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var elem in doc.RootElement.EnumerateArray())
                            {
                                results.Add(new DeviceInfo
                                {
                                    Name = elem.GetProperty("Name").GetString() ?? string.Empty,
                                    DeviceID = elem.GetProperty("DeviceID").GetString() ?? string.Empty,
                                    ErrorCode = elem.GetProperty("ConfigManagerErrorCode").GetInt32(),
                                    Status = elem.GetProperty("Status").GetString() ?? string.Empty,
                                    Description = elem.GetProperty("Description").GetString() ?? string.Empty,
                                    Manufacturer = elem.GetProperty("Manufacturer").GetString() ?? string.Empty,
                                    ClassGuid = elem.GetProperty("ClassGuid").GetString() ?? string.Empty,
                                    Present = elem.GetProperty("Present").GetBoolean(),
                                    Service = elem.GetProperty("Service").GetString() ?? string.Empty,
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
            throw new InvalidOperationException($"Failed to get devices: {ex.Message}", ex);
        }

        return results.OrderBy(d => d.Name).ToList();
    }

    private static string GetErrorDescription(int code)
    {
        return code switch
        {
            1 => "This device is not configured correctly. (Code 1)",
            2 => "The device loader did not load the driver. (Code 2)",
            3 => "The driver for this device might be corrupted. (Code 3)",
            4 => "The device is not working properly. (Code 4)",
            5 => "The device cannot start. (Code 5)",
            6 => "The device has no boot configuration. (Code 6)",
            7 => "The device failed. (Code 7)",
            8 => "The device cannot start. (Code 8)",
            9 => "The device failed. (Code 9)",
            10 => "The device cannot start. (Code 10)",
            12 => "The device cannot find enough free resources. (Code 12)",
            14 => "The device cannot start. (Code 14)",
            16 => "The device cannot identify all its resources. (Code 16)",
            18 => "The device drivers need to be reinstalled. (Code 18)",
            19 => "The device failed. (Code 19)",
            21 => "The device is not present. (Code 21)",
            22 => "The device is disabled. (Code 22)",
            24 => "The device is not present. (Code 24)",
            28 => "The device drivers are not installed. (Code 28)",
            29 => "The device is disabled. (Code 29)",
            31 => "The device is not working properly. (Code 31)",
            32 => "The device is not working properly. (Code 32)",
            33 => "The device is not working properly. (Code 33)",
            34 => "The device is not working properly. (Code 34)",
            35 => "The device is not working properly. (Code 35)",
            36 => "The device is requesting a PCI interrupt. (Code 36)",
            37 => "The device is not working properly. (Code 37)",
            38 => "The device is not working properly. (Code 38)",
            39 => "The device is not working properly. (Code 39)",
            40 => "The device is not working properly. (Code 40)",
            41 => "The device is not working properly. (Code 41)",
            42 => "The device is not working properly. (Code 42)",
            43 => "The device is not working properly. (Code 43)",
            44 => "The device is not working properly. (Code 44)",
            45 => "The device is not working properly. (Code 45)",
            46 => "The device is not working properly. (Code 46)",
            47 => "The device is not working properly. (Code 47)",
            48 => "The device is not working properly. (Code 48)",
            49 => "The device is not working properly. (Code 49)",
            50 => "The device is not working properly. (Code 50)",
            51 => "The device is waiting on another device. (Code 51)",
            52 => "The device is not working properly. (Code 52)",
            _ => $"Unknown error (Code {code})",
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

internal sealed class DriverInfo
{
    public string DeviceName { get; set; } = string.Empty;

    public string ClassGuid { get; set; } = string.Empty;

    public string DriverVersion { get; set; } = string.Empty;

    public string DriverDate { get; set; } = string.Empty;

    public string Manufacturer { get; set; } = string.Empty;

    public string ProviderName { get; set; } = string.Empty;

    public string InfName { get; set; } = string.Empty;

    public bool IsSigned { get; set; }

    public string Signer { get; set; } = string.Empty;
}

internal sealed class DeviceProblemInfo
{
    public string Name { get; set; } = string.Empty;

    public string DeviceID { get; set; } = string.Empty;

    public int ErrorCode { get; set; }

    public string ErrorDescription { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Manufacturer { get; set; } = string.Empty;

    public string ClassGuid { get; set; } = string.Empty;
}

internal sealed class DeviceInfo
{
    public string Name { get; set; } = string.Empty;

    public string DeviceID { get; set; } = string.Empty;

    public int ErrorCode { get; set; }

    public string Status { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Manufacturer { get; set; } = string.Empty;

    public string ClassGuid { get; set; } = string.Empty;

    public bool Present { get; set; }

    public string Service { get; set; } = string.Empty;
}