using System.Text.Json;
using UsageCore;
using UsageCore.View;

namespace UsageApp.State;

/// <summary>Source-generated: the published build is trimmed, and reflection cannot see what was left out.</summary>
[System.Text.Json.Serialization.JsonSourceGenerationOptions(WriteIndented = true)]
[System.Text.Json.Serialization.JsonSerializable(typeof(UiSettings))]
internal sealed partial class UiSettingsJson : System.Text.Json.Serialization.JsonSerializerContext;

/// <summary>
/// The app's own preferences (not the parser's - those are settings.json).
/// Stored beside the archive; a file that cannot be read means the
/// defaults for now, and is never saved over with them.
/// </summary>
public sealed class UiSettings
{
    /// <summary>The sidebar starts collapsed, as the original's did.</summary>
    public bool RailCollapsed { get; set; } = true;

    /// <summary>Re-read an agent's transcripts when they change on disk.</summary>
    public bool AutoRefresh { get; set; } = true;

    /// <summary>Closing the window keeps the app in the tray rather than exiting.</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>Page zoom, 0.5 to 2 - Ctrl+Plus / Ctrl+Minus / Ctrl+0, as in a browser.</summary>
    public double Zoom { get; set; } = 1;

    /// <summary>"dark" (the default), "light", or "system" to follow Windows.</summary>
    public string Theme { get; set; } = "dark";

    /// <summary>The Projects page as "list" (the default) or "grid", as the siblings' Table | Grid is remembered.</summary>
    public string ProjectsView { get; set; } = "list";

    /// <summary>Whether the "still running in the tray" note has been shown once.</summary>
    public bool TrayNoteShown { get; set; }

    /// <summary>Whether the light theme is the one to show: the choice, or Windows' own for "system".</summary>
    public bool ResolveLight(Windows.UI.ViewManagement.UISettings system)
    {
        if (Theme == "light") return true;
        if (Theme != "system") return false;
        // Windows' app mode shows in its background colour: white in light mode.
        return system.GetColorValue(Windows.UI.ViewManagement.UIColorType.Background).R > 128;
    }

    private static string FilePath => Path.Combine(AppPaths.DataDir, "app-settings.json");

    /// <summary>These are defaults standing in for a file that could not be read: saving them would lose what it holds.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool StandIn { get; private init; }

    /// <param name="known">What to go on with when the file cannot be read; null for the defaults.</param>
    public static UiSettings Load(UiSettings? known = null)
    {
        try
        {
            return SettingsFile.Read(FilePath) is { } text ? JsonSerializer.Deserialize(text, UiSettingsJson.Default.UiSettings) ?? new UiSettings() : new UiSettings();
        }
        catch (IOException)
        {
            return known ?? new UiSettings { StandIn = true };
        }
        catch (JsonException)
        {
            // Damaged: nothing in it to keep.
            return new UiSettings();
        }
    }

    public void Save()
    {
        if (StandIn) return;
        try
        {
            SettingsFile.Write(FilePath, JsonSerializer.Serialize(this, UiSettingsJson.Default.UiSettings));
        }
        catch (IOException)
        {
            // A preference that did not stick is not worth an error.
        }
    }
}
