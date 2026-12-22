using System.IO;
using System.Windows.Threading;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Names, classes and levels from the WoWBoxer AddOn (backlog 3, QoL round): the account SavedVariables are read
/// read-only (<see cref="BridgeCharacters"/>) for the squad's install and watched, so a logout or /reload shows up at
/// once. Each row shows the character of the WoW account picked for it; a name or class typed by hand always wins. When
/// the AddOn writes a squad <c>slot</c>, that account is picked for that slot (only where none is picked yet). Names in
/// the log are masked.
/// </summary>
public sealed partial class MainViewModel
{
    private Dictionary<string, BridgeAccount> _bridge = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _bridgeWatcher;
    private string? _bridgeFolder;
    private DispatcherTimer? _bridgeDebounce;
    private string _bridgeUnpickedSaid = "";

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
    }

    /// <summary>Reads a file WoW may hold open (never locks it for the game).</summary>
    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// The AddOn's slots pick accounts for empty slots, then every row gets its account's character. Says once (masked)
    /// when the AddOn knows accounts that no slot has.
    /// </summary>
    private void ApplyBridge()
    {
        if (Current is null) return;
        var matches = BridgeCharacters.SlotMatches(_settings.Accounts, Current.Slots.Count, _bridge);
        if (matches.Count > 0)
        {
            while (_settings.Accounts.Count < Current.Slots.Count) _settings.Accounts.Add("");
            foreach (var (slot, account) in matches)
            {
                _settings.Accounts[slot - 1] = account;
                Status.Info($"Window {slot}: WoW account {LogMask.Name(account)} picked from the WoWBoxer AddOn (its squad slot {slot}). Change it in Your squad (▾) any time.");
            }
            _settings.Save();
            for (var i = 0; i < Party.Count; i++)
                if (i < _settings.Accounts.Count && Party[i].Account != _settings.Accounts[i]) Party[i].Load(Party[i].Name, Party[i].Class, _settings.Accounts[i]);
            OnPropertyChanged(nameof(BarFit));
            RaiseSlotProperties();
        }
        ApplyAddonToRows();
        var picked = new HashSet<string>(_settings.Accounts.Where(a => a.Length > 0), StringComparer.OrdinalIgnoreCase);
        var unpicked = _bridge.Keys.Where(a => !picked.Contains(a)).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
        var emptyRows = Party.Count(p => p.Account.Length == 0);
        var say = unpicked.Count > 0 && emptyRows > 0 ? string.Join("|", unpicked) : "";
        if (say.Length > 0 && say != _bridgeUnpickedSaid)
            Status.Info($"The WoWBoxer AddOn knows {unpicked.Count} WoW account(s) that no window has yet ({string.Join(", ", unpicked.Select(a => _bridge[a].Last?.Name).Select(LogMask.Name))}). Pick the account in Your squad (▾) – Identify shows which window is which.");
        _bridgeUnpickedSaid = say;
    }

    /// <summary>Each row: the character the AddOn saw last on the row's account.</summary>
    private void ApplyAddonToRows()
    {
        foreach (var row in Party)
            row.SetAddon(row.Account.Length > 0 && _bridge.TryGetValue(row.Account, out var info) ? info.Last : null);
    }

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
        ApplyBridge();
        var changed = _bridge.Count(kv => !before.TryGetValue(kv.Key, out var old) || old != kv.Value.Last);
        if (changed > 0) Status.Info($"WoWBoxer AddOn: {changed} account(s) saved new character info (logout or /reload).");
    }
}
