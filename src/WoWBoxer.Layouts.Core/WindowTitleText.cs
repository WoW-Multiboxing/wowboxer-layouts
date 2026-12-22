namespace WoWBoxer.Layouts.Core;

/// <summary>What WoWBoxer titles a WoW window (Settings › Windows): nothing, the character's name, or the streamer style.</summary>
public enum WindowTitleStyle { Off, Names, Streamer }

public static class WindowTitleText
{
    /// <summary>
    /// The title for a slot: "WoW - Name" (names; null without a name), or "WoWBoxer 2 – Priest" for streamers (no
    /// character names on stream; "WoWBoxer 2" while the class is unknown). Null = leave the game's own title.
    /// </summary>
    public static string? For(WindowTitleStyle style, int number, string? name, string? className) => style switch
    {
        WindowTitleStyle.Names => string.IsNullOrWhiteSpace(name) ? null : "WoW - " + name.Trim(),
        WindowTitleStyle.Streamer => string.IsNullOrWhiteSpace(className) ? $"WoWBoxer {number}" : $"WoWBoxer {number} – {className.Trim()}",
        _ => null,
    };
}
