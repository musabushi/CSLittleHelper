using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Text;

namespace CSLittleHelper;

/// <summary>
/// Result of a remote PowerShell script execution.
/// </summary>
internal sealed class ScriptExecutionResult
{
    public bool Success { get; set; }

    public string Output { get; set; } = string.Empty;

    public string Error { get; set; } = string.Empty;

    public int ExitCode { get; set; }

    public TimeSpan Duration { get; set; }

    public string ComputerName { get; set; } = string.Empty;

    public DateTime ExecutedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Executes PowerShell scripts on remote machines via WinRM using the same
/// connection settings as the ConfigMgr Client Center.
/// </summary>
internal sealed class ScriptRunnerService : IDisposable
{
    private readonly ClientCenterConnectionSettings _connection;
    private readonly string _computerName;
    private Runspace? _runspace;
    private bool _disposed;

    public ScriptRunnerService(ClientCenterConnectionSettings connection, string computerName)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _computerName = computerName ?? throw new ArgumentNullException(nameof(computerName));
    }

    /// <summary>
    /// Tests whether a WinRM connection can be established to the target computer.
    /// </summary>
    public async Task<string> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await Task.Run(
                () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureRunspace();
                // Run a trivial command to verify the session actually works
                using var ps = PowerShell.Create();
                ps.Runspace = _runspace;
                ps.AddScript("$env:COMPUTERNAME");
                var result = ps.Invoke();
                if (ps.Streams.Error.Count > 0)
                {
                    throw new InvalidOperationException(
                        string.Join("; ", ps.Streams.Error.Select(e => e.ToString())));
                }

                if (result.Count == 0 || string.IsNullOrWhiteSpace(result[0].BaseObject?.ToString()))
                {
                    throw new InvalidOperationException("The remote PowerShell session did not return a computer name.");
                }
            }, cancellationToken);
            return "OK";
        }
        catch (Exception ex)
        {
            return FriendlyError(ex);
        }
    }

    /// <summary>
    /// Executes a PowerShell script on the remote computer.
    /// Each ScriptRunnerService instance creates its own runspace for isolation.
    /// </summary>
    public async Task<ScriptExecutionResult> ExecuteAsync(PowerShellScript script, CancellationToken cancellationToken = default)
    {
        var started = DateTime.UtcNow;
        var result = new ScriptExecutionResult
        {
            ComputerName = _computerName,
            ExecutedUtc = started,
        };

        try
        {
            await Task.Run(
                () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureRunspace();
                if (_runspace is null)
                {
                    result.Success = false;
                    result.Error = "Failed to establish WinRM session.";
                    return;
                }

                // Create a fresh PowerShell instance per execution — reusing
                // the same instance across runs can leak state (variables,
                // command history, streams) between scripts.
                using var powerShell = PowerShell.Create();
                powerShell.Runspace = _runspace;

                var scriptText = BuildScriptWithParameters(script);
                powerShell.Commands.Clear();
                powerShell.AddScript(scriptText);

                var output = new StringBuilder();
                var error = new StringBuilder();

                // Invoke is synchronous, so stop the active pipeline from the
                // cancellation callback instead of only cancelling Task.Run.
                using var cancellationRegistration = cancellationToken.Register(() =>
                {
                    try
                    {
                        powerShell.Stop();
                    }
                    catch
                    {
                        // The pipeline may already have completed or stopped.
                    }
                });
                cancellationToken.ThrowIfCancellationRequested();
                var psObjects = powerShell.Invoke();
                cancellationToken.ThrowIfCancellationRequested();

                foreach (var obj in psObjects)
                {
                    output.AppendLine(obj.ToString());
                }

                if (powerShell.Streams.Error.Count > 0)
                {
                    foreach (var err in powerShell.Streams.Error)
                    {
                        error.AppendLine(err.Exception?.Message ?? err.ToString());
                    }
                }

                result.Output = output.ToString();
                result.Error = error.ToString();
                result.ExitCode = powerShell.Streams.Error.Count > 0 ? 1 : 0;
                result.Success = powerShell.Streams.Error.Count == 0;
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            StopRunspace();
            throw;
        }
        catch (PipelineStoppedException) when (cancellationToken.IsCancellationRequested)
        {
            StopRunspace();
            throw new OperationCanceledException("PowerShell execution was cancelled.", cancellationToken);
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.Error = FriendlyError(ex);
        }
        finally
        {
            result.Duration = DateTime.UtcNow - started;
        }

        return result;
    }

    private void EnsureRunspace()
    {
        if (_runspace != null && _runspace.RunspaceStateInfo.State == RunspaceState.Opened)
        {
            return;
        }

        _runspace?.Dispose();

        var connectionInfo = CreateConnectionInfo();
        _runspace = RunspaceFactory.CreateRunspace(connectionInfo);
        _runspace.Open();
    }

    /// <summary>
    /// Abruptly stops the runspace. Used when cancellation is requested
    /// mid-execution so the next run starts with a clean session.
    /// </summary>
    private void StopRunspace()
    {
        try
        {
            if (_runspace != null && _runspace.RunspaceStateInfo.State == RunspaceState.Opened)
            {
                _runspace.Close();
            }
        }
        catch
        {
            // Ignore errors during cleanup
        }

        _runspace?.Dispose();
        _runspace = null;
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

    private string BuildScriptWithParameters(PowerShellScript script)
    {
        var sb = new StringBuilder();

        // Only prepend a param() block if the script doesn't already
        // define one. This prevents duplicate-param parse errors.
        var hasParamBlock = script.Script.TrimStart().StartsWith("param", StringComparison.OrdinalIgnoreCase);

        if (script.Parameters.Count > 0 && !hasParamBlock)
        {
            sb.AppendLine("param(");
            var first = true;
            foreach (var param in script.Parameters)
            {
                if (!IsValidParameterName(param.Key))
                {
                    throw new InvalidOperationException($"'{param.Key}' is not a valid PowerShell parameter name.");
                }

                if (!first)
                {
                    sb.AppendLine(",");
                }

                sb.Append($"    [string]${param.Key} = '{EscapeSingleQuotes(param.Value)}'");
                first = false;
            }

            sb.AppendLine();
            sb.AppendLine(")");
        }

        sb.AppendLine(script.Script);
        return sb.ToString();
    }

    private static string EscapeSingleQuotes(string input) => input.Replace("'", "''");

    private static bool IsValidParameterName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !(char.IsLetter(name[0]) || name[0] == '_'))
        {
            return false;
        }

        return name.Skip(1).All(character => char.IsLetterOrDigit(character) || character == '_');
    }

    private static string FriendlyError(Exception exception)
    {
        var message = exception.Message;
        if (message.Contains("access denied", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("0x80070005", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("unauthorized", StringComparison.OrdinalIgnoreCase))
        {
            return "Access denied. Verify the account's remote WinRM/WMI permissions.";
        }

        if (message.Contains("invalid namespace", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            return "The target could not be reached. Verify the computer name and WinRM listener.";
        }

        if (message.Contains("refused", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("timed out", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("cannot connect", StringComparison.OrdinalIgnoreCase))
        {
            return "The computer could not be reached over WinRM. Verify the target, network, and WinRM listener.";
        }

        if (message.Contains("WinRM") || message.Contains("wsman"))
        {
            return "WinRM connection failed. Verify the target has WinRM enabled and the port is reachable.";
        }

        return message;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopRunspace();
    }
}
