using System.Text.Json;

namespace CSLittleHelper;

/// <summary>
/// Persists user-defined PowerShell scripts to a JSON file in the application data folder.
/// </summary>
internal static class ScriptRepository
{
    private static readonly string ScriptsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "CSLittleHelper", "Scripts", "scripts.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static List<PowerShellScript> Load()
    {
        try
        {
            if (!File.Exists(ScriptsFile))
            {
                return new List<PowerShellScript>();
            }

            var json = File.ReadAllText(ScriptsFile);
            return JsonSerializer.Deserialize<List<PowerShellScript>>(json, JsonOptions) ?? new List<PowerShellScript>();
        }
        catch
        {
            return new List<PowerShellScript>();
        }
    }

    public static void Save(IEnumerable<PowerShellScript> scripts)
    {
        try
        {
            var dir = Path.GetDirectoryName(ScriptsFile);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(scripts, JsonOptions);
            File.WriteAllText(ScriptsFile, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save scripts: {ex.Message}");
        }
    }

    public static void AddOrUpdate(PowerShellScript script)
    {
        var scripts = Load();
        var existing = scripts.FirstOrDefault(s => s.Name.Equals(script.Name, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Script = script.Script;
            existing.Description = script.Description;
            existing.Parameters = script.Parameters;
            existing.TimeoutSeconds = script.TimeoutSeconds;
            existing.RequireConfirmation = script.RequireConfirmation;
            existing.ModifiedUtc = DateTime.UtcNow;
        }
        else
        {
            scripts.Add(script);
        }

        Save(scripts);
    }

    public static bool Delete(string name)
    {
        var scripts = Load();
        var removed = scripts.RemoveAll(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) > 0;
        if (removed)
        {
            Save(scripts);
        }

        return removed;
    }

    public static PowerShellScript? GetByName(string name)
    {
        return Load().FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }
}