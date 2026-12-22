namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// The titles WoWBoxer gave WoW windows, with each window's own title from before, so they can be put back when the
/// switch goes off and when the app quits. A title is set again only when the wanted one changes (WoW keeps a title it
/// was given: checked 2026-12-22 on Forever, 60 s in game).
/// </summary>
public static class WindowTitles
{
    private static readonly Dictionary<nint, (string Original, string Set)> Titles = [];
    private static readonly object Gate = new();

    // Seams for the tests (the sandbox, once started, fakes every window of the test process).
    internal static Func<nint, string, bool> SetTitle = WindowPlacer.SetTitle;
    internal static Func<nint, string> GetTitle = WindowFinder.TitleOf;
    internal static Func<nint, bool> Exists = WindowFinder.Exists;

    /// <summary>Gives the window <paramref name="title"/> (keeping its own title the first time). False when nothing changed.</summary>
    public static bool Apply(nint h, string title)
    {
        lock (Gate)
        {
            if (Titles.TryGetValue(h, out var t) && t.Set == title) return false;
            var original = Titles.TryGetValue(h, out var known) ? known.Original : GetTitle(h);
            if (!SetTitle(h, title)) return false;
            Titles[h] = (original, title);
            return true;
        }
    }

    /// <summary>Gives one window its own title back (its name is not known any more). False when WoWBoxer had not titled it.</summary>
    public static bool Restore(nint h)
    {
        lock (Gate)
        {
            if (!Titles.Remove(h, out var t)) return false;
            return Exists(h) && t.Original.Length > 0 && SetTitle(h, t.Original);
        }
    }

    /// <summary>Every window WoWBoxer titled gets its own title back (closed windows are forgotten). Returns how many.</summary>
    public static int RestoreAll()
    {
        List<KeyValuePair<nint, (string Original, string Set)>> list;
        lock (Gate)
        {
            list = Titles.ToList();
            Titles.Clear();
        }
        var count = 0;
        foreach (var (h, t) in list)
            if (Exists(h) && t.Original.Length > 0 && SetTitle(h, t.Original)) count++;
        return count;
    }

    /// <summary>How many windows carry a WoWBoxer title now.</summary>
    public static int Count
    {
        get
        {
            lock (Gate) return Titles.Count;
        }
    }
}
