using System.IO;
using System.Text;
using System.Text.Json;
using Serilog;

namespace CSLittleHelper;

/// <summary>
/// Local audit trail for account and remote support actions.
/// Records who performed what action, on which target, from which machine, and when.
/// </summary>
internal sealed class AuditService : IDisposable
{
    private readonly string _logPath;
    private readonly object _lock = new();
    private bool _disposed;

    public AuditService(string? logDirectory = null)
    {
        var dir = logDirectory ?? AppPaths.LogDirectory;
        Directory.CreateDirectory(dir);
        _logPath = Path.Combine(dir, "audit.jsonl");
    }

    /// <summary>
    /// Records an account write action to the audit log.
    /// </summary>
    public void Record(string action, string targetAccount, string targetDn, string performedBy, string fromMachine, string? details = null)
    {
        if (_disposed)
        {
            return;
        }

        var entry = new AuditEntry(
            DateTimeOffset.UtcNow,
            action,
            targetAccount,
            targetDn,
            performedBy,
            fromMachine,
            details);

        lock (_lock)
        {
            try
            {
                var line = JsonSerializer.Serialize(entry);
                File.AppendAllText(_logPath, line + Environment.NewLine, Encoding.UTF8);
                Log.Information(
                    "Audit: {Action} on {TargetAccount} ({TargetDn}) by {PerformedBy} from {FromMachine}",
                    action, targetAccount, targetDn, performedBy, fromMachine);
            }
            catch (Exception ex)
            {
                // Never let audit logging crash the app
                Log.Warning(ex, "Failed to write audit log entry for {Action} on {TargetAccount}", action, targetAccount);
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
    }
}

internal sealed record AuditEntry(
    DateTimeOffset Timestamp,
    string Action,
    string TargetAccount,
    string TargetDistinguishedName,
    string PerformedBy,
    string FromMachine,
    string? Details = null);
