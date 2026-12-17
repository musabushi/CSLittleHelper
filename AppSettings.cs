using System.Text.Json;
using Serilog;

namespace CSLittleHelper;

/// <summary>
/// Small per-user settings store. Kept deliberately simple: a single JSON file
/// under %LOCALAPPDATA%\CSLittleHelper so settings survive app upgrades without
/// touching the install directory (which may be read-only on managed clients).
/// </summary>
internal sealed class AppSettings
{
    public string Theme { get; set; } = nameof(ThemeMode.Light);

    public bool BulkConfirmEach { get; set; } = false;

    public ServiceNowSettings ServiceNow { get; set; } = new();

    private static string SettingsPath => Path.Combine(AppPaths.UserDataDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not read settings from {Path}", SettingsPath);
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not save settings to {Path}", SettingsPath);
        }
    }

    public ThemeMode ThemeMode => Enum.TryParse<ThemeMode>(Theme, ignoreCase: true, out var mode)
        ? mode
        : ThemeMode.Light;
}

internal static class AppPaths
{
    internal static string UserDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CSLittleHelper");

    internal static string LogDirectory => Path.Combine(UserDataDirectory, "logs");

    internal static string CaseFilesDirectory => Path.Combine(UserDataDirectory, "casefiles");
}

internal sealed class ServiceNowSettings
{
    public string InstanceUrl { get; set; } = "https://scania.service-now.com";

    public string Table { get; set; } = "incident";

    public string ApiVersion { get; set; } = "v2";

    public string AuthType { get; set; } = "Sso"; // Sso | OAuth | Basic

    public bool UseSso { get; set; } = true;

    public string DefaultCallerDomain { get; set; } = "@scania.com";

    // OAuth2 client credentials
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    // Basic auth
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    public string ApiBase => $"{InstanceUrl.TrimEnd('/')}/api/now/table/{Table}";
}

