using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Window titles (Settings › Windows): "WoW - Name" (on by default, as before – now also with the WoWBoxer AddOn's
/// name), or for streamers "WoWBoxer 2 – Priest" (off by default; no character names, the class from the AddOn or the
/// row). Each window's own title is kept and put back when titles are turned off and when the app quits. A title only –
/// nothing is sent to the game.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Streamer titles: "WoWBoxer 2 – Priest" instead of the character name (off by default).</summary>
    public bool StreamerTitles
    {
        get => _settings.StreamerTitles;
        set
        {
            SetSetting(() => _settings.StreamerTitles = value);
            TitlesChanged();
        }
    }

    private WindowTitleStyle TitleStyle => _settings.StreamerTitles ? WindowTitleStyle.Streamer : _settings.RenameWindows ? WindowTitleStyle.Names : WindowTitleStyle.Off;

    /// <summary>The title for slot <paramref name="index"/> (0-based), or null to leave the game's own.</summary>
    private string? TitleFor(int index)
    {
        if (index < 0 || index >= Party.Count) return null;
        var row = Party[index];
        return WindowTitleText.For(TitleStyle, row.Number, row.EffectiveName, row.EffectiveClass?.Name);
    }

    /// <summary>Keeps each placed window's title as wanted (names and classes may change; only changes are written).</summary>
    private void KeepTitles()
    {
        if (TitleStyle == WindowTitleStyle.Off) return;
        foreach (var w in Windows)
            if (w.Slot >= 1 && TitleFor(w.Slot - 1) is { } title) WindowTitles.Apply(w.Window.Handle, title);
            else WindowTitles.Restore(w.Window.Handle);   // no name (any more): never keep another character's
    }

    /// <summary>The style changed: windows get their own titles back, then the new style (if any) is applied.</summary>
    private void TitlesChanged()
    {
        var restored = WindowTitles.RestoreAll();
        if (TitleStyle == WindowTitleStyle.Off)
        {
            if (restored > 0) Status.Info($"Window titles: {restored} WoW window(s) have their own title again.");
            return;
        }
        if (!_paused) KeepTitles();
    }

    /// <summary>The app quits: every WoW window gets its own title back.</summary>
    public void RestoreTitlesOnExit() => WindowTitles.RestoreAll();
}
