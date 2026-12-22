using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.App.Dev;

/// <summary>
/// "Reset to first start (Dev only)": takes the first-time flags out of WoWBoxer Dev's settings.json, so the next start
/// behaves like a new install. A key that is not in the file gets its default when the settings are read; every other key
/// (layouts in use, squad rows, hotkeys, WoW paths, the saved original Windows values) stays exactly as it is, and the
/// layout and draft files are not touched. The Dev folder is only compiled into the Dev flavour (-p:WbxDev=true).
/// </summary>
public static class DevReset
{
    /// <summary>The command-line switch: reset, then start (a running WoWBoxer Dev restarts itself).</summary>
    public const string Switch = "--reset-first-start";

    /// <summary>The settings that are reset (names in settings.json). DevResetTests lists every other setting as kept.</summary>
    public static readonly IReadOnlyList<string> Keys =
    [
        "firstRunDone",             // the welcome screen
        "lastSeenVersion",          // What's new
        "lastTab",                  // a new install opens on Setup
        "dismissedUiScaleNotice",   // the closed UI Scale note
        "showHoverNote",            // the hidden note under the hover switch
        "appOpenCount", "squadStarted", "supporterAckAt", "supporterAckAtOpen", "supporterHideDays", "supporterHideOpens",   // the Ko-fi card
    ];

    public static bool Wanted(IEnumerable<string> args) => args.Any(a => a.Equals(Switch, StringComparison.OrdinalIgnoreCase));

    /// <summary>The arguments without the switch: an update restart passes them on and must not reset a second time.</summary>
    public static string[] Without(IEnumerable<string> args) => args.Where(a => !a.Equals(Switch, StringComparison.OrdinalIgnoreCase)).ToArray();

    /// <summary>Resets the file. False: it could not be read or written, and is left as it was. No file is a new install already.</summary>
    public static bool Apply(string settingsFile)
    {
        try
        {
            if (!File.Exists(settingsFile)) return true;
            if (JsonNode.Parse(File.ReadAllText(settingsFile)) is not JsonObject settings) return false;
            foreach (var key in settings.Select(p => p.Key).Where(k => Keys.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList())
                settings.Remove(key);
            SafeFile.WriteAllText(settingsFile, settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }
}
