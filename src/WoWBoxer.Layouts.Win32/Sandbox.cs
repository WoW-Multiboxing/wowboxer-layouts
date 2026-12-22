using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// Demo / screenshot mode ("--demo"): made-up monitors, WoW windows, hover-to-activate and UI Scale values. While it
/// is active, every call that would read or change the real PC (windows, monitors, Windows settings, Config.wtf,
/// processes) uses these instead, so the app can be shown – and screenshotted – without touching anything real and
/// without any real user, account, character name or path. Battle.net and game clients are never started.
/// </summary>
public static class Sandbox
{
    /// <summary>Fake window handles start here (never passed to Windows while the sandbox is active).</summary>
    private const long FirstHandle = 0x5EED0000;

    private static readonly object Gate = new();
    private static readonly Dictionary<nint, (WindowInfo Info, PixelRect Rect, bool Topmost)> Windows = [];
    private static long _windowGeneration;   // a distinct "process start" per fake window
    private static IReadOnlyList<MonitorInfo> _monitors = [];

    public static bool Active { get; private set; }

    /// <summary>The demo windows' game exe: Battle.net's default folder (no user name in it; never read or started).</summary>
    public const string GameExe = @"C:\Program Files (x86)\World of Warcraft\_classic_era_\WowClassic.exe";

    public const string BattleNetExe = @"C:\Program Files (x86)\Battle.net\Battle.net Launcher.exe";

    public static HoverSettings Hover { get; set; } = new(false, HoverSettings.DefaultDelayMs, true);

    public static UiScaleSetting UiScale { get; set; } = UiScaleSetting.Automatic;

    /// <summary>The UI Scale of the fake Config.wtf backup (null = no backup).</summary>
    public static UiScaleSetting? UiScaleOriginal { get; set; }

    /// <summary>The volume mixer while the sandbox runs (tests set its sessions; demo mode has none).</summary>
    public static FakeMixer Audio { get; } = new();

    public static void Start(IReadOnlyList<MonitorInfo> monitors)
    {
        Active = true;
        _monitors = monitors;
        lock (Gate)
        {
            Minimized.Clear();
            Maximized.Clear();
        }
    }

    /// <summary>The demo taskbar; hidden, every demo monitor's work area is its whole screen (as Windows does).</summary>
    public static bool TaskbarAutoHides { get; set; }

    public static IReadOnlyList<MonitorInfo> Monitors => TaskbarAutoHides ? [.. _monitors.Select(m => m with { WorkArea = m.Bounds })] : _monitors;

    /// <summary>Exactly <paramref name="count"/> open demo WoW windows (stacked on the primary monitor until placed).</summary>
    public static void SetWindowCount(int count)
    {
        lock (Gate)
        {
            while (Windows.Count > count) Windows.Remove(Windows.Keys.Max());
            for (var i = Windows.Count; i < count; i++)
            {
                var h = (nint)(FirstHandle + i + 1);
                var rect = new PixelRect(100 + 30 * i, 100 + 30 * i, 1280, 800);
                var info = new WindowInfo(h, (uint)(9000 + i), "WowClassic", "waApplication Window", "World of Warcraft", rect, 0) { ExePath = GameExe, ProcessStartedUtc = DateTime.UnixEpoch.AddTicks(++_windowGeneration) };
                Windows[h] = (info, rect, false);
            }
        }
    }

    public static bool IsFake(nint h)
    {
        lock (Gate) return Windows.ContainsKey(h);
    }

    internal static List<WindowInfo> GameWindows()
    {
        lock (Gate) return Windows.OrderBy(w => w.Key).Select(w => w.Value.Info with { Rect = w.Value.Rect }).ToList();
    }

    internal static bool IsSameWindow(WindowInfo window)
    {
        lock (Gate) return Windows.TryGetValue(window.Handle, out var w) && w.Info.Pid == window.Pid && w.Info.ProcessStartedUtc == window.ProcessStartedUtc;
    }

    internal static PixelRect RectOf(nint h)
    {
        lock (Gate) return Windows.TryGetValue(h, out var w) ? w.Rect : default;
    }

    internal static bool IsTopmost(nint h)
    {
        lock (Gate) return Windows.TryGetValue(h, out var w) && w.Topmost;
    }

    /// <summary>Tests: game clients that run but have no window yet (process id, exe, start time).</summary>
    public static List<(uint Pid, string ExePath, DateTime Started)> PendingClients { get; } = [];

    /// <summary>Tests: the game resizes one of its windows by itself (e.g. back to its own window size).</summary>
    public static void GameResizes(nint h, PixelRect rect)
    {
        lock (Gate)
            if (Windows.TryGetValue(h, out var w)) Windows[h] = w with { Rect = rect };
    }

    /// <summary>Tests: a new demo window whose client started at <paramref name="started"/> (process id = 9500 + n).</summary>
    public static nint AddWindow(DateTime started)
    {
        lock (Gate)
        {
            var h = (nint)(FirstHandle + 100 + Windows.Count + 1);
            var rect = new PixelRect(200, 200, 1280, 800);
            Windows[h] = (new WindowInfo(h, (uint)(9500 + Windows.Count), "WowClassic", "waApplication Window", "World of Warcraft", rect, 0) { ExePath = GameExe, ProcessStartedUtc = started }, rect, false);
            return h;
        }
    }

    /// <summary>
    /// Tests: a game client that changes the size it is given (e.g. Forever keeping 4:3). Null = every size is taken as is.
    /// </summary>
    public static Func<PixelRect, PixelRect>? ClientRule { get; set; }

    internal static bool Move(nint h, PixelRect rect)
    {
        lock (Gate)
        {
            if (!Windows.TryGetValue(h, out var w)) return false;
            Windows[h] = w with { Rect = ClientRule?.Invoke(rect) ?? rect };
            return true;
        }
    }

    private static readonly HashSet<nint> Minimized = [];

    internal static void Minimize(nint h)
    {
        lock (Gate) Minimized.Add(h);
    }

    internal static void Restore(nint h)
    {
        lock (Gate)
        {
            Minimized.Remove(h);
            if (Maximized.Remove(h, out var normal) && Windows.TryGetValue(h, out var w)) Windows[h] = w with { Rect = normal };
        }
    }

    private static readonly Dictionary<nint, PixelRect> Maximized = [];   // maximised window -> where it goes when restored

    /// <summary>Tests: the user maximises a window (title bar button) …</summary>
    public static void UserMaximizes(nint h, PixelRect workArea)
    {
        lock (Gate)
        {
            if (!Windows.TryGetValue(h, out var w) || !Maximized.TryAdd(h, w.Rect)) return;
            Windows[h] = w with { Rect = workArea };
        }
    }

    /// <summary>… and restores it: back to where it was.</summary>
    public static void UserRestores(nint h) => Restore(h);

    internal static bool IsMaximized(nint h)
    {
        lock (Gate) return Maximized.ContainsKey(h) && !Minimized.Contains(h);   // as IsZoomed: false while minimised
    }

    internal static bool IsMinimized(nint h)
    {
        lock (Gate) return Minimized.Contains(h);
    }

    internal static bool SetTopmost(nint h, bool top)
    {
        lock (Gate)
        {
            if (!Windows.TryGetValue(h, out var w) || w.Topmost == top) return false;
            Windows[h] = w with { Topmost = top };
            return true;
        }
    }
}

/// <summary>A volume mixer in memory: the sandbox's (and the tests') stand-in for Windows' Core Audio sessions.</summary>
public sealed class FakeMixer : IAudioMixer
{
    public List<AudioSession> List { get; } = [];
    public int Writes { get; private set; }

    public IReadOnlyList<AudioSession> Sessions() => [.. List];

    public bool Set(string id, AudioState state)
    {
        var i = List.FindIndex(s => s.Id == id);
        if (i < 0) return false;
        List[i] = List[i] with { State = state };
        Writes++;
        return true;
    }

    public AudioState StateOf(uint pid) => List.First(s => s.Pid == pid).State;
}
