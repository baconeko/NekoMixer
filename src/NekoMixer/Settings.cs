using System.Text.Json;

namespace NekoMixer;

/// <summary>Persisted to %APPDATA%\NekoMixer\settings.json.</summary>
public sealed class Settings
{
    /// <summary>Window position in physical screen pixels (null = center on first run).</summary>
    public int? X { get; set; }
    public int? Y { get; set; }

    /// <summary>Window size in physical pixels, independent of the monitor's scaling setting.</summary>
    public int WidthPx { get; set; } = 630;
    public int HeightPx { get; set; } = 175;

    /// <summary>0 = auto (as many as fit at MinColumnWidth).</summary>
    public int Columns { get; set; } = 0;
    public double MinColumnWidth { get; set; } = 260;

    public string Theme { get; set; } = "Midnight";

    /// <summary>One-line tiles instead of the default large ones.</summary>
    public bool CompactView { get; set; }
    public bool Topmost { get; set; }
    public bool LockPosition { get; set; }
    public bool HideInactive { get; set; }
    public bool ShowInTaskbar { get; set; } = true;

    /// <summary>
    /// On a Voicemeeter virtual input, the master tile drives the Voicemeeter strip's gain (dB)
    /// instead of the Windows volume. Off by default: the Windows volume works once it's enabled
    /// for that input in the VAIO control panel.
    /// </summary>
    public bool VoicemeeterGain { get; set; }

    /// <summary>Pinned apps (exe paths, or "#system" for system sounds): always shown, even when inactive.</summary>
    public List<string> PinnedApps { get; set; } = [];

    /// <summary>Global shortcuts: "Show" / "Hide" / "Toggle" -> e.g. "Ctrl+Alt+M".</summary>
    public Dictionary<string, string> Hotkeys { get; set; } = [];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NekoMixer", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new Settings();
        }
        catch
        {
            // Corrupt file: fall back to defaults rather than refusing to start.
        }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch
        {
            // Non-fatal for a prototype.
        }
    }
}
