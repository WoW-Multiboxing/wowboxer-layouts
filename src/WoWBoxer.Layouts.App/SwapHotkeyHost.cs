using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Interop;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// Owns the global hotkeys of window swap and of layout hotkeys: a hidden message-only window that receives WM_HOTKEY.
/// Registers exactly the hotkeys given (all of them are removed again when both are turned off or the app quits). Windows delivers a registered
/// combination only to this window, so the game never receives it. Nothing else is watched or sent.
/// <para>
/// Several WoWBoxers (the normal app, a beta, the Dev build) can run at once (owner, 2026-11-30). Each one lists the
/// combinations it holds in <c>%LOCALAPPDATA%\WoWBoxer\hotkeys\&lt;pid&gt;.json</c>, so a refused hotkey can be put down to
/// the right one; they send each other two notices through their hotkey windows (never to a game window): "please
/// release your swap hotkeys" (Take over) and "I released mine" (on quit, swap off, or when giving them away), on which
/// the others try again at once.
/// </para>
/// </summary>
internal sealed class SwapHotkeyHost : IDisposable
{
    private const int FirstId = 0x5741;   // "WA"
    private static readonly int ReleaseRequest = GlobalHotkeys.SharedMessage("WoWBoxer.SwapHotkeys.PleaseRelease");
    private static readonly int ReleasedNotice = GlobalHotkeys.SharedMessage("WoWBoxer.SwapHotkeys.Released");
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WoWBoxer", "hotkeys");
    private static readonly int OwnPid = Environment.ProcessId;

    private readonly HwndSource _window;
    private readonly Action<string> _onAction;
    private readonly Action<int> _onReleaseRequested;
    private readonly Action<int> _onReleased;
    private readonly Dictionary<int, string> _ids = [];
    private readonly Dictionary<string, Hotkey> _wanted = [];
    private int _nextId = FirstId;

    /// <summary>Every action the host can register, swap first (a combination used by both goes to the swap action).</summary>
    public static IReadOnlyList<string> Order { get; } = [.. SwapActions.All, .. LayoutActions.All];

    /// <param name="onReleaseRequested">Another WoWBoxer (its pid) asks for our hotkeys (Take over).</param>
    /// <param name="onReleased">Another WoWBoxer (its pid) let go of its hotkeys: try ours again.</param>
    public SwapHotkeyHost(Action<string> onAction, Action<int> onReleaseRequested, Action<int> onReleased)
    {
        _onAction = onAction;
        _onReleaseRequested = onReleaseRequested;
        _onReleased = onReleased;
        // HWND_MESSAGE (-3): a window that is never shown and never takes focus, only for messages
        _window = new HwndSource(new HwndSourceParameters("WoWBoxer swap hotkeys") { ParentWindow = new nint(-3), WindowStyle = 0 });
        _window.AddHook(WndProc);
    }

    /// <summary>The actions whose hotkey is registered now.</summary>
    public IReadOnlyCollection<string> Active => _ids.Values;

    /// <summary>The wanted hotkeys Windows refused (action → key).</summary>
    public IReadOnlyDictionary<string, Hotkey> Missing => _wanted.Where(kv => !_ids.ContainsValue(kv.Key)).ToDictionary();

    /// <summary>Replaces the registered hotkeys. Returns the ones Windows refused: action → Windows error (1409 = taken).</summary>
    public IReadOnlyDictionary<string, int> Apply(IReadOnlyDictionary<string, Hotkey> keys)
    {
        Clear(notify: false);
        foreach (var (action, key) in keys) _wanted[action] = key;
        var failed = Register();
        Publish();
        return failed;
    }

    /// <summary>Tries the refused hotkeys again (another WoWBoxer may have let go). Returns those still refused.</summary>
    public IReadOnlyDictionary<string, int> Retry()
    {
        var before = _ids.Count;
        var failed = Register();
        if (_ids.Count != before) Publish();
        return failed;
    }

    private Dictionary<string, int> Register()
    {
        var failed = new Dictionary<string, int>();
        foreach (var action in Order)
        {
            if (!_wanted.TryGetValue(action, out var key) || _ids.ContainsValue(action)) continue;
            var error = GlobalHotkeys.Register(_window.Handle, _nextId, key);
            if (error == 0) _ids[_nextId++] = action;
            else failed[action] = error;
        }
        return failed;
    }

    /// <summary>Lets go of every hotkey. <paramref name="notify"/>: tell the other WoWBoxers, so they can take them.</summary>
    public void Clear(bool notify = true)
    {
        var had = _ids.Count > 0;
        foreach (var id in _ids.Keys) GlobalHotkeys.Unregister(_window.Handle, id);
        _ids.Clear();
        _wanted.Clear();
        Publish();
        if (notify && had) NotifyOthers();
    }

    /// <summary>Asks the WoWBoxer with this pid to release its swap hotkeys (Take over). False if it cannot be reached.</summary>
    public static bool AskToRelease(HotkeyHolder holder) => GlobalHotkeys.Notify((nint)holder.Window, ReleaseRequest, OwnPid);

    /// <summary>The other running WoWBoxers that list their hotkeys (stale lists of closed ones are removed).</summary>
    public static IReadOnlyList<HotkeyHolder> Others()
    {
        var list = new List<HotkeyHolder>();
        if (Demo.On || !Directory.Exists(Folder)) return list;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json"))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file), out var pid) || pid == OwnPid) continue;
            if (!IsWoWBoxer(pid))
            {
                TryDelete(file);
                continue;
            }
            try
            {
                if (JsonSerializer.Deserialize<HotkeyHolder>(File.ReadAllText(file)) is { } h) list.Add(h with { Pid = pid });
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                // being rewritten right now: read it next time
            }
        }
        return list;
    }

    /// <summary>Other running WoWBoxers that keep no list (versions before 0.7.3-beta.3), by name ("WoWBoxer 0.7.3-beta.2").</summary>
    public static IReadOnlyList<string> Unlisted(IReadOnlyList<HotkeyHolder> listed)
    {
        var names = new List<string>();
        if (Demo.On) return names;
        foreach (var p in Process.GetProcessesByName("WoWBoxer"))
        {
            using (p)
            {
                if (p.Id == OwnPid || listed.Any(h => h.Pid == p.Id)) continue;
                var path = ProcessInfo.ImagePath((uint)p.Id);
                var dev = path.Contains(@"\WoWBoxer.Dev\", StringComparison.OrdinalIgnoreCase);
                string? version = null;
                try
                {
                    if (path.Length > 0) version = FileVersionInfo.GetVersionInfo(path).ProductVersion?.Split('+')[0];
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
                names.Add($"{(dev ? "WoWBoxer Dev" : "WoWBoxer")}{(version is { Length: > 0 } ? " " + version : "")}");
            }
        }
        return names;
    }

    private static bool IsWoWBoxer(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName.Equals("WoWBoxer", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Writes this instance's list (what it holds now).</summary>
    private void Publish()
    {
        if (Demo.On) return;
        try
        {
            Directory.CreateDirectory(Folder);
            var me = new HotkeyHolder(OwnPid, AppFlavor.Name, _window.Handle, _ids.Values.Select(a => _wanted[a].ToString()).ToList());
            File.WriteAllText(Path.Combine(Folder, $"{OwnPid}.json"), JsonSerializer.Serialize(me));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // only the messages get less precise
        }
    }

    private static void NotifyOthers()
    {
        foreach (var h in Others()) GlobalHotkeys.Notify((nint)h.Window, ReleasedNotice, OwnPid);
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == GlobalHotkeys.WM_HOTKEY && _ids.TryGetValue((int)wParam, out var action))
        {
            handled = true;
            _onAction(action);
        }
        else if (msg != 0 && msg == ReleaseRequest && (int)wParam != OwnPid)
        {
            handled = true;
            _onReleaseRequested((int)wParam);
        }
        else if (msg != 0 && msg == ReleasedNotice && (int)wParam != OwnPid)
        {
            handled = true;
            _onReleased((int)wParam);
        }
        return 0;
    }

    public void Dispose()
    {
        Clear();
        TryDelete(Path.Combine(Folder, $"{OwnPid}.json"));
        _window.RemoveHook(WndProc);
        _window.Dispose();
    }
}
