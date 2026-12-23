using System.IO;
using System.Windows.Threading;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Names, classes and levels from the WoWBoxer AddOn (backlog 3, QoL round): the account SavedVariables are read
/// read-only (<see cref="BridgeCharacters"/>) for the squad's install and watched, so a logout or /reload shows up at
/// once. Each row shows the character of the WoW account picked for it, else the one its window really runs
/// (<see cref="WindowIdentities"/>). The mark in the window beats the pick and a name or class typed by hand (they belong to the row, not the window). The AddOn's squad <c>slot</c> is the order in
/// the group and says nothing about windows, so it is never used for that. Names in the log are masked.
/// </summary>
public sealed partial class MainViewModel
{
    private Dictionary<string, BridgeAccount> _bridge = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _bridgeWatcher;
    private string? _bridgeFolder;
    private DispatcherTimer? _bridgeDebounce;
    private string _bridgeUnmatchedSaid = "";

    /// <summary>The AddOn's accounts (account folder → what it saw), for the squad's install.</summary>
    public IReadOnlyDictionary<string, BridgeAccount> Bridge => _bridge;

    /// <summary>Reads every account's WoWBoxer.lua of the squad's install (missing or unreadable = skipped).</summary>
    private void ReadBridge()
    {
        var result = new Dictionary<string, BridgeAccount>(StringComparer.OrdinalIgnoreCase);
        if (!Demo.On && GameInstall.FolderOf(SquadExe) is { } folder)
            foreach (var account in WowAccounts)
            {
                var path = BridgeCharacters.PathFor(folder, account.Name);
                try
                {
                    if (File.Exists(path) && BridgeCharacters.Read(ReadShared(path)) is { } info) result[account.Name] = info;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // WoW may be writing it right now; the watcher reads it again
                }
            }
        _bridge = result;
        WatchBridge();
        FollowClientAccounts();
    }

    /// <summary>Reads a file WoW may hold open (never locks it for the game).</summary>
    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Every row gets its account's character. Says once (masked) when the AddOn knows accounts no window is matched to.</summary>
    private void ApplyBridge()
    {
        if (Current is null) return;
        ResolveIdentities();
        var rows = SquadRowsNow();
        var known = new HashSet<string>(rows.Select(r => r.Account).Where(a => a.Length > 0), StringComparer.OrdinalIgnoreCase);
        var unmatched = _bridge.Keys.Where(a => !known.Contains(a)).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
        var say = unmatched.Count > 0 && rows.Any(r => r.NotMatched) ? string.Join("|", unmatched) : "";
        if (say.Length > 0 && say != _bridgeUnmatchedSaid)
            Status.Info($"The WoWBoxer AddOn knows {unmatched.Count} WoW account(s) not matched to a window yet ({string.Join(", ", unmatched.Select(a => LogMask.Name(_bridge[a].Last?.Name)))}). Type /reload in a window and its name appears, or pick the account in Your squad (▾).");
        _bridgeUnmatchedSaid = say;
    }

    /// <summary>Each row: the character its window plays, as far as known (<see cref="SquadRows"/>).</summary>
    private void ApplyAddonToRows()
    {
        var rows = SquadRowsNow();
        for (var i = 0; i < Party.Count; i++) Party[i].SetAddon(rows[i]);
        foreach (var name in new[] { nameof(SlotLabels), nameof(SlotBrush), nameof(SlotClass), nameof(SwapOrderSource), nameof(SwapOrderChips) }) OnPropertyChanged(name);
    }

    /// <summary>What the map writes on each window: the same name and class as its row.</summary>
    public IReadOnlyList<SlotLabel> SlotLabels => Party.Select(p => new SlotLabel(p.EffectiveName, p.EffectiveClass?.Id)).ToList();

    private IReadOnlyList<SquadRow> SquadRowsNow()
    {
        var rows = Enumerable.Range(0, Math.Max(Party.Count, Current?.Slots.Count ?? 0)).ToList();
        return SquadRows.For(_settings.Accounts, rows.Select(i => WindowAt(i) is not null).ToList(), rows.Select(IdentityAt).ToList(), _bridge);
    }

    // ---------- which window runs which character (docs/window-identity.md) ----------

    private readonly WindowIdentityReader _reader = new(Demo.On ? null : Path.Combine(AppSettings.Folder, "window-identity.json"));
    private readonly ClientWriteSampler _writes = new();
    private readonly Dictionary<string, DateTime> _savesSeen = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<ClientKey, WindowIdentity> _identities = new Dictionary<ClientKey, WindowIdentity>();
    private long _nextIdentityScan;
    private bool _scanningIdentity;

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The account's AddOn has drawn a window mark before (1.3.2 or newer).</summary>
    private bool DrawsMark(string? account) => account is not null && _bridge.GetValueOrDefault(account)?.WindowId is not null;

    /// <summary>Who runs in the window of row <paramref name="index"/>; null = no window, or not known.</summary>
    private WindowIdentity? IdentityAt(int index) =>
        WindowAt(index) is { } w && WindowIdentityReader.KeyOf(w.Window) is { } key ? _identities.GetValueOrDefault(key) : null;

    /// <summary>The account in slot <paramref name="index"/>: the one its window's mark shows, else the user's pick, else the one seen writing ("" = not known).</summary>
    private string AccountOf(int index) => SquadRowsNow().ElementAtOrDefault(index)?.Account ?? "";

    /// <summary>The squad's windows changed: measure these clients, and the names go with their windows.</summary>
    private void FollowClientAccounts()
    {
        _writes.Follow(_bridge.Count == 0 || Demo.On ? [] : Windows.Select(w => WindowIdentityReader.KeyOf(w.Window)).OfType<ClientKey>().ToList());
        _nextIdentityScan = 0;
        ApplyAddonToRows();
        OnPropertyChanged(nameof(BarFit));   // each window's own bars go with it
    }

    /// <summary>Every 5 s: reads the AddOn's mark in each squad window, off the UI thread (it waits for a frame per window).</summary>
    private async Task ScanIdentitiesAsync()
    {
        if (_scanningIdentity || Demo.On || _bridge.Count == 0 || Windows.Count == 0 || Environment.TickCount64 < _nextIdentityScan) return;
        _nextIdentityScan = Environment.TickCount64 + 5000;
        _scanningIdentity = true;
        try
        {
            var windows = Windows.Select(w => w.Window).ToList();
            if (await Task.Run(() => _reader.Scan(windows)) || _identities.Count == 0) ResolveIdentities();
        }
        finally
        {
            _scanningIdentity = false;
        }
    }

    /// <summary>Looks up who runs where by what is known now; rows, titles and bars follow.</summary>
    private void ResolveIdentities()
    {
        var before = _identities;
        _identities = _reader.Resolve(WowAccounts.Select(a => new IdentityAccount(a.Name, _bridge.GetValueOrDefault(a.Name), a.Characters.Select(c => c.Name).Distinct().ToList())).ToList());
        ApplyAddonToRows();
        foreach (var w in Windows)
        {
            if (WindowIdentityReader.KeyOf(w.Window) is not { } key || !_identities.TryGetValue(key, out var now) || (now.Account is null && now.Character is null)) continue;
            var old = before.GetValueOrDefault(key);
            if (Same(old?.Account, now.Account) && Same(old?.Character, now.Character)) continue;
            if (now.Proof == IdentityProof.WroteFiles && !now.Marked && !DrawsMark(now.Account)) continue;   // not shown either (SquadRows)
            var how = now.Proof == IdentityProof.WroteFiles ? "it saved that account's files" : "the AddOn's mark in the window";
            Status.Ok($"Window {w.Slot} plays {LogMask.Name(now.Character)}{(now.Account is { } a ? $", WoW account {LogMask.Name(a)}" : "")} ({how}).");
        }
        if (before.Count == _identities.Count && before.All(kv => Same(_identities.GetValueOrDefault(kv.Key)?.Account, kv.Value.Account))) return;
        OnPropertyChanged(nameof(BarFit));   // another account may have other bars on
        OnPropertyChanged(nameof(LayoutAdvice));
        RaiseSlotProperties();
    }

    /// <summary>
    /// An account's files were just saved (logout or /reload): the client that wrote them runs that account. The fallback
    /// while the AddOn draws no mark, and the cross-check when it does. Not clear which client = nothing is noted.
    /// </summary>
    private void MatchSaves()
    {
        if (Demo.On || GameInstall.FolderOf(SquadExe) is not { } folder) return;
        var samples = _writes.Samples();
        var open = Windows.Select(w => WindowIdentityReader.KeyOf(w.Window)).OfType<ClientKey>().ToHashSet();
        foreach (var account in _bridge.Keys)
        {
            try
            {
                var at = File.GetLastWriteTimeUtc(BridgeCharacters.PathFor(folder, account));
                if (_savesSeen.TryGetValue(account, out var seen) && seen == at) continue;
                _savesSeen[account] = at;
                if (DateTime.UtcNow - at > TimeSpan.FromSeconds(50)) continue;   // an old save (first look): nobody was measured then
                var files = new DirectoryInfo(Path.Combine(folder, "WTF", "Account", account)).EnumerateFiles("*", SearchOption.AllDirectories).Select(f => (f.LastWriteTimeUtc, f.Length));
                if (ClientAccounts.SaveAt(at, files) is not { } save) continue;
                if (ClientAccounts.WriterOf(save, samples) is { } client) _reader.NoteWrite(client, account);
                else if (DrawsMark(account) && samples.Keys.All(open.Contains) && !_identities.Values.Any(i => Same(i.Account, account)))   // a client that closed saved on its way out: nothing to match
                    Status.Info($"WoW account {LogMask.Name(account)} saved, but it is not clear from which window, so no name was changed. Type /reload in one window at a time.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // WoW is still writing, or the folder is gone: the next save tells
            }
        }
    }

    public void StopMeasuringWrites() => _writes.Dispose();

    /// <summary>Watches the install's account folder for WoWBoxer.lua changes (logout, /reload).</summary>
    private void WatchBridge()
    {
        var folder = Demo.On ? null : GameInstall.FolderOf(SquadExe) is { } f ? Path.Combine(f, "WTF", "Account") : null;
        if (folder == _bridgeFolder) return;
        _bridgeWatcher?.Dispose();
        _bridgeWatcher = null;
        _bridgeFolder = folder;
        if (folder is null || !Directory.Exists(folder)) return;
        try
        {
            var w = new FileSystemWatcher(folder, BridgeCharacters.FileName)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            FileSystemEventHandler changed = (_, _) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(BridgeChanged);
            w.Changed += changed;
            w.Created += changed;
            w.Renamed += (_, _) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(BridgeChanged);
            w.EnableRaisingEvents = true;
            _bridgeWatcher = w;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _bridgeWatcher = null;
        }
    }

    /// <summary>WoW writes the file in several steps: read it once things are quiet for a second.</summary>
    private void BridgeChanged()
    {
        _bridgeDebounce ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _bridgeDebounce.Stop();
        _bridgeDebounce.Tick -= BridgeTick;
        _bridgeDebounce.Tick += BridgeTick;
        _bridgeDebounce.Start();
    }

    private void BridgeTick(object? sender, EventArgs e)
    {
        _bridgeDebounce?.Stop();
        var before = _bridge.ToDictionary(kv => kv.Key, kv => kv.Value.Last);
        ReadBridge();
        MatchSaves();
        ApplyBridge();
        var changed = _bridge.Count(kv => !before.TryGetValue(kv.Key, out var old) || old != kv.Value.Last);
        if (changed > 0) Status.Info($"WoWBoxer AddOn: {changed} account(s) saved new character info (logout or /reload).");
    }
}
