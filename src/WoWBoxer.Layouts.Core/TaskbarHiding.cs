namespace WoWBoxer.Layouts.Core;

/// <summary>Windows' own "Automatically hide the taskbar" (one state for every taskbar, on all monitors).</summary>
public interface ITaskbar
{
    /// <summary>True = hides itself, false = always shown, null = there is no taskbar right now (Explorer restarts, sign-in).</summary>
    bool? AutoHides();

    /// <summary>Sets it; true when Windows has taken it over.</summary>
    bool SetAutoHide(bool on);
}

/// <summary>
/// "Hide the Windows taskbar while WoWBoxer runs" (owner, 2026-12-22): the user's own state is saved before the first
/// change and put back when the switch is turned off, when the app quits and on uninstall. A Windows setting, never input.
/// </summary>
/// <param name="original">Reads the saved own state; null = WoWBoxer has not changed the taskbar.</param>
/// <param name="keep">Saves it (at once: after a crash the next start or the uninstaller still knows it).</param>
public sealed class TaskbarHiding(ITaskbar taskbar, Func<bool?> original, Action<bool?> keep)
{
    public enum Seen { Fine, ShownByUser }

    private bool _gone;
    private int _shown;

    /// <summary>Saves the user's own state (never over one that is still to be put back), then hides. False: not done.</summary>
    public bool Hide()
    {
        _shown = 0;
        if (taskbar.AutoHides() is not { } now)
        {
            _gone = true;   // Check does it when the taskbar is there
            return false;
        }
        _gone = false;
        var first = original() is null;
        if (first) keep(now);
        if (now || taskbar.SetAutoHide(true)) return true;
        if (first) keep(null);   // Windows refused: nothing changed, nothing to put back
        return false;
    }

    /// <summary>The user's own state back. False: not possible now – the saved state is kept for the next try.</summary>
    public bool PutBack()
    {
        _gone = false;
        _shown = 0;
        if (original() is not { } own) return true;
        if (taskbar.AutoHides() is not { } now) return false;
        if (now != own && !taskbar.SetAutoHide(own)) return false;
        keep(null);
        return true;
    }

    /// <summary>
    /// Once a second while the switch is on. A taskbar that was away (Explorer restarted, Windows still signing in) is
    /// hidden again when it is back. One that is shown again two looks in a row was shown by the user in Windows'
    /// settings: that is their own choice now, so the saved state is forgotten and the switch goes off.
    /// </summary>
    public Seen Check()
    {
        if (taskbar.AutoHides() is not { } now)
        {
            _gone = true;
            return Seen.Fine;
        }
        if (_gone)
        {
            Hide();
            return Seen.Fine;
        }
        if (now)
        {
            _shown = 0;
            return Seen.Fine;
        }
        if (++_shown < 2) return Seen.Fine;
        _shown = 0;
        keep(null);
        return Seen.ShownByUser;
    }
}
