using System.Text.Json.Serialization;

namespace CSLittleHelper;

/// <summary>
/// A user-defined PowerShell script that can be executed on a remote machine via WinRM.
/// </summary>
internal sealed class PowerShellScript
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("script")]
    public string Script { get; set; } = string.Empty;

    [JsonPropertyName("parameters")]
    public Dictionary<string, string> Parameters { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("createdUtc")]
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    [JsonPropertyName("modifiedUtc")]
    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;

    [JsonPropertyName("timeoutSeconds")]
    public int TimeoutSeconds { get; set; } = 120;

    [JsonPropertyName("requireConfirmation")]
    public bool RequireConfirmation { get; set; } = true;

    public PowerShellScript() { }

    public PowerShellScript(string name, string script, string description = "")
    {
        Name = name;
        Script = script;
        Description = description;
        CreatedUtc = DateTime.UtcNow;
        ModifiedUtc = DateTime.UtcNow;
    }

    public override string ToString() => Name;
}