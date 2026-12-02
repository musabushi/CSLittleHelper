using System.Net;
using System.Security;

namespace CSLittleHelper;

/// <summary>
/// Holds the admin sign-in entered in the app (Zander-style connection options)
/// and hands it to services that need alternate credentials, such as Active
/// Directory. The password lives in a <see cref="SecureString"/> in memory only
/// and is never written to disk.
/// </summary>
internal sealed class AdminCredentialStore : IDisposable
{
    private ClientCenterConnectionSettings _connection = new(null, null, 5985, false);

    /// <summary>The connection currently used for AD and remote operations.</summary>
    public ClientCenterConnectionSettings Current => _connection;

    public bool UsesExplicitCredentials => _connection.UsesExplicitCredentials;

    /// <summary>
    /// Returns the admin username and password for LDAP binds. Returns false
    /// when the app should use the signed-in Windows account instead.
    /// </summary>
    public bool TryGetDirectoryCredentials(out string userName, out string password)
    {
        userName = string.Empty;
        password = string.Empty;

        if (!_connection.UsesExplicitCredentials)
        {
            return false;
        }

        using var secure = _connection.CopyPassword();
        if (secure is null || secure.Length == 0)
        {
            return false;
        }

        userName = _connection.UserName!;
        password = new NetworkCredential(string.Empty, secure).Password;
        return true;
    }

    /// <summary>Replaces the active connection, disposing the previous one.</summary>
    public void Replace(ClientCenterConnectionSettings connection)
    {
        var previous = _connection;
        _connection = connection;
        if (!ReferenceEquals(previous, connection))
        {
            previous.Dispose();
        }
    }

    public void Dispose() => _connection.Dispose();
}
