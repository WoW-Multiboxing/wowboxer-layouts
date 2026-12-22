using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// Keeps track of which character runs in which WoW window (<c>docs/window-identity.md</c>): reads the AddOn's mark from
/// a picture of each window's top left corner, remembers it per process and looks the account up in the install's WTF
/// folder. Read-only: no input, no focus change, no game memory. Call <see cref="Scan"/> every few seconds, not on the
/// UI thread (a picture takes about 30 ms, nearly all of it waiting for the next frame).
/// </summary>
public sealed class WindowIdentityReader
{
    private readonly object _gate = new();
    private readonly string? _store;
    private readonly WindowIdentities _known;

    // Seams for the tests (no real windows): a picture of the corner (null = cannot be seen now), and "still running".
    internal Func<nint, int, int, WindowCapture.Snapshot?> Picture = Corner;
    internal Func<ClientKey, bool> Running = c => ProcessInfo.StartTime(c.Pid)?.Ticks == c.StartedTicks;

    /// <param name="store">File that keeps what is known across a restart of WoWBoxer (numbers and hashes; null = none).</param>
    public WindowIdentityReader(string? store = null)
    {
        _store = store;
        var json = "";
        try
        {
            if (store is not null && File.Exists(store)) json = File.ReadAllText(store);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        _known = json.Length > 0 ? WindowIdentities.FromJson(json) : new WindowIdentities();
    }

    public static ClientKey? KeyOf(WindowInfo window) => window.ProcessStartedUtc is { } t ? new ClientKey(window.Pid, t.Ticks) : null;

    /// <summary>Reads every window's mark. Returns true when something changed since the last time.</summary>
    public bool Scan(IReadOnlyList<WindowInfo> windows)
    {
        var read = new List<(ClientKey Client, WindowMark? Mark)>();
        foreach (var w in windows)
            if (KeyOf(w) is { } client && TryRead(w.Handle, out var mark)) read.Add((client, mark));
        lock (_gate)
        {
            var changed = _known.Prune(Running);
            // windows without a mark first: an account that moved to another window is then let go by the old one
            foreach (var (client, mark) in read.OrderBy(r => r.Mark is not null)) changed |= _known.Observe(client, mark);
            if (changed) Save();
            return changed;
        }
    }

    /// <summary>This client was seen writing the account's files (<see cref="ClientAccounts.WriterOf"/>).</summary>
    public void NoteWrite(ClientKey client, string account)
    {
        lock (_gate)
        {
            _known.ObserveWrite(client, account);
            Save();
        }
    }

    public IReadOnlyDictionary<ClientKey, WindowIdentity> Resolve(IReadOnlyList<IdentityAccount> accounts)
    {
        lock (_gate) return _known.Resolve(accounts);
    }

    /// <summary>
    /// Reads one window's mark. False when the window cannot be seen now (minimised, no picture): that says nothing.
    /// True with null: there is no mark (login or loading screen, AddOn missing or its mark off).
    /// </summary>
    public bool TryRead(nint h, out WindowMark? mark)
    {
        mark = null;
        if (Picture(h, WindowMarkCode.CornerWidth, WindowMarkCode.CornerHeight) is not { } corner) return false;
        mark = WindowMarkCode.Read(corner.Bgra, corner.Width, corner.Height);
        // a window narrower than the game allows gets black bars: look down the whole left edge
        if (mark is null && Picture(h, WindowMarkCode.CornerWidth, int.MaxValue) is { } edge) mark = WindowMarkCode.Read(edge.Bgra, edge.Width, edge.Height);
        return true;
    }

    private static WindowCapture.Snapshot? Corner(nint h, int width, int height) =>
        Sandbox.Active || NativeMethods.IsIconic(h) ? null : WindowCapture.CaptureOwn(h, width, height);

    private void Save()
    {
        if (_store is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_store)!);
            SafeFile.WriteAllText(_store, _known.ToJson());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // only a memory: the next scan reads the marks again
        }
    }

    /// <summary>The install's accounts: character folders and what the AddOn saved (read shared, never locks a file for WoW).</summary>
    public static IReadOnlyList<IdentityAccount> Accounts(string installFolder) =>
        WtfInfo.Read(installFolder).Select(a => new IdentityAccount(a.Name, ReadBridge(BridgeCharacters.PathFor(installFolder, a.Name)), a.Characters.Select(c => c.Name).Distinct().ToList())).ToList();

    private static BridgeAccount? ReadBridge(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return BridgeCharacters.Read(reader.ReadToEnd());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
