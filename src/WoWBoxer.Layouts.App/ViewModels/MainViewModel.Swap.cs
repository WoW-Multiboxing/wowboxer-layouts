using System.Collections.ObjectModel;
using System.Windows.Input;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Window swap (Settings › Advanced, off by default; Guide "Swap windows (advanced)"). Hotkeys move a client into the
/// main slot and the client that sat there into the chosen client's old slot. Only windows are moved – with the same
/// placement code as always (never activating, never sending input); hover to activate or a click decides which
/// window gets the keys. The layout file is never changed by a swap: <see cref="Placed"/> is the layout as placed now.
/// </summary>
public sealed partial class MainViewModel
{
    private int[] _swapPos = [];
    private string? _swapLayout;
    private int _swapCursor = -1;
    private SwapHotkeyHost? _hotkeys;
    private IReadOnlyDictionary<string, string> _hotkeyFailures = new Dictionary<string, string>();
    /// <summary>The WoWBoxer that holds some of our hotkeys and can be asked to let go (Take over), else null.</summary>
    private HotkeyHolder? _hotkeyHolder;
    /// <summary>Another WoWBoxer took our hotkeys over (its name and pid): we do not retry until it lets go or Take back.</summary>
    private (string Name, int Pid)? _hotkeysGivenTo;
    /// <summary>While some hotkeys are refused: try again every 5 s (another WoWBoxer may have quit without a notice).</summary>
    private System.Windows.Threading.DispatcherTimer? _hotkeyRetry;
    /// <summary>Hotkey edits not applied yet (null = none). Only <see cref="ApplyHotkeyChangesCommand"/> makes them work.</summary>
    private Dictionary<string, string>? _pendingKeys;

    /// <summary>The layout as the windows are placed now: <see cref="Current"/> with any swaps applied.</summary>
    public LayoutProfile? Placed => Current is null ? null
        : WindowSwap.Apply(Current, _swapPos.Length == Current.Slots.Count ? _swapPos : WindowSwap.Home(Current.Slots.Count));

    /// <summary>True while at least one client is out of its home slot.</summary>
    public bool IsSwapped => Current is not null && _swapPos.Length == Current.Slots.Count && !WindowSwap.IsHome(_swapPos);

    // ---------- settings (Settings › Advanced) ----------

    public bool SwapHotkeysEnabled
    {
        get => _settings.SwapHotkeys;
        set
        {
            if (value == _settings.SwapHotkeys) return;
            SetSetting(() => _settings.SwapHotkeys = value);
            if (!value)
            {
                ResetSwap(quiet: false);   // off = every window back home
                _pendingKeys = null;       // and unapplied hotkey edits are dropped
            }
            ApplyHotkeys();
            Status.Info(value
                ? "Window swap hotkeys are on. They only move windows – nothing is sent to the game."
                : "Window swap hotkeys are off.");
            RaiseSwap();
        }
    }

    public IReadOnlyList<ScopeChoice> SwapScopeChoices { get; } =
    [
        new(SwapCycleScope.Party1, "Party 1"),
        new(SwapCycleScope.ActiveParty, "The party of the active window"),
        new(SwapCycleScope.All, "All clients (into party 1's main slot)"),
    ];

    public ScopeChoice SwapScope
    {
        get => SwapScopeChoices.FirstOrDefault(c => c.Scope == _settings.SwapScope) ?? SwapScopeChoices[0];
        set
        {
            if (value is null) return;
            _swapCursor = -1;
            SetSetting(() => _settings.SwapScope = value.Scope);
        }
    }

    public bool SwapRemember
    {
        get => _settings.SwapRemember;
        set => SetSetting(() => _settings.SwapRemember = value);
    }

    /// <summary>One row per swap action in the hotkey editor.</summary>
    public ObservableCollection<HotkeyRow> HotkeyRows { get; } = [];

    /// <summary>"13 hotkeys active", "2 could not be registered: …" or "" when off.</summary>
    public string SwapStatusText
    {
        get
        {
            if (!_settings.SwapHotkeys) return "";
            if (Demo.On) return "Demo: hotkeys are not registered (nothing on this PC is changed).";
            if (_hotkeysGivenTo is { } given) return $"0 hotkeys active · given to {given.Name} (it took them over) – Take back to use them here";
            return HotkeyCountText(layout: false);
        }
    }

    /// <summary>"13 hotkeys active · 2 not available – …" for one of the two sets (swap or layout).</summary>
    private string HotkeyCountText(bool layout)
    {
        var active = _hotkeys?.Active.Count(a => LayoutActions.IsLayoutAction(a) == layout) ?? 0;
        var failures = _hotkeyFailures.Where(kv => LayoutActions.IsLayoutAction(kv.Key) == layout).ToList();
        var text = $"{active} hotkey{(active == 1 ? "" : "s")} active";
        if (failures.Count > 0)
        {
            var reasons = failures.Select(kv => kv.Value).Distinct().ToList();
            text += $" · {failures.Count} not available" + (reasons.Count == 1 ? $" – {reasons[0]}" : " (see the list)");
        }
        return text;
    }

    /// <summary>Window swap or layout hotkeys are on: the hotkey window is needed.</summary>
    private bool AnyHotkeysOn => _settings.SwapHotkeys || _settings.LayoutHotkeys;

    /// <summary>"Take over" (another WoWBoxer holds some of the hotkeys) or "Take back" (we gave ours away).</summary>
    public bool CanTakeOverHotkeys => AnyHotkeysOn && (_hotkeyHolder is not null || _hotkeysGivenTo is not null);

    public string TakeOverHotkeysLabel => _hotkeysGivenTo is not null ? "Take back" : "Take over";

    public string TakeOverHotkeysTip => _hotkeysGivenTo is { } g
        ? $"Asks {g.Name} to release the hotkeys, then registers them here."
        : _hotkeyHolder is { } h ? $"Asks {h.Name} to release its swap and layout hotkeys (it keeps running), then registers them here." : "";

    /// <summary>Asks the other WoWBoxer to let go of the hotkeys (a notice to its hotkey window; nothing is closed), then registers ours.</summary>
    public ICommand TakeOverHotkeysCommand => new RelayCommand(() =>
    {
        var others = SwapHotkeyHost.Others();
        var target = _hotkeyHolder is { } h ? others.FirstOrDefault(o => o.Pid == h.Pid)
            : _hotkeysGivenTo is { } g ? others.FirstOrDefault(o => o.Pid == g.Pid) : null;
        _hotkeysGivenTo = null;
        if (target is not null && target.Keys.Count > 0 && SwapHotkeyHost.AskToRelease(target))
            Status.Info($"Hotkeys: asked {target.Name} to release them…");   // its "released" notice registers ours
        else
            ApplyHotkeys();
        OnHotkeyStateChanged();
    }, () => CanTakeOverHotkeys);

    /// <summary>Another WoWBoxer pressed Take over: let go of every swap hotkey and tell it (no retrying until it lets go).</summary>
    private void OnHotkeysRequested(int pid)
    {
        if (!AnyHotkeysOn || _hotkeys is null) return;
        var name = SwapHotkeyHost.Others().FirstOrDefault(o => o.Pid == pid)?.Name ?? "another WoWBoxer";
        _hotkeysGivenTo = (name, pid);
        _hotkeys.Clear();   // notifies the others, so the one that asked registers them at once
        _hotkeyFailures = new Dictionary<string, string>();
        _hotkeyHolder = null;
        Status.Info($"Swap and layout hotkeys given to {name} – it asked to take them over. Settings › Advanced › Take back, or they come back when it quits.");
        RefreshHotkeyRows();
        OnHotkeyStateChanged();
    }

    /// <summary>Another WoWBoxer let go of its hotkeys (quit, swap off, or gave them to us): try ours again at once.</summary>
    private void OnHotkeysReleased(int pid)
    {
        if (!AnyHotkeysOn || Demo.On) return;
        if (_hotkeysGivenTo is { } g && g.Pid == pid) _hotkeysGivenTo = null;   // the one that took them is done with them
        if (_hotkeysGivenTo is not null) return;
        if (_hotkeys is null || (_hotkeys.Active.Count == 0 && _hotkeys.Missing.Count == 0)) ApplyHotkeys();
        else RetryHotkeys();
    }

    private void RetryHotkeys()
    {
        if (_hotkeysGivenTo is { } g && !IsRunning(g.Pid))
        {
            // the WoWBoxer that took them ended without a notice (crash, killed): ours again
            _hotkeysGivenTo = null;
            ApplyHotkeys();
            if (_hotkeyFailures.Count == 0) Status.Ok($"Hotkeys: {g.Name} is gone – they work here again.");
            return;
        }
        if (_hotkeys is null || !AnyHotkeysOn || _hotkeysGivenTo is not null || _hotkeyFailures.Count == 0) return;
        var before = _hotkeys.Active.Count;
        SetFailures(_hotkeys.Retry(), warn: false);
        if (_hotkeys.Active.Count > before)
        {
            if (_settings.SwapHotkeys) Status.Ok(_hotkeyFailures.Keys.Any(a => !LayoutActions.IsLayoutAction(a)) ? "Swap hotkeys: " + SwapStatusText + "." : "Swap hotkeys: all available again – " + SwapStatusText + ".");
            if (_settings.LayoutHotkeys) Status.Ok(_hotkeyFailures.Keys.Any(LayoutActions.IsLayoutAction) ? "Layout hotkeys: " + LayoutStatusText + "." : "Layout hotkeys: all available again – " + LayoutStatusText + ".");
        }
        RefreshHotkeyRows();
        OnHotkeyStateChanged();
    }

    /// <summary>Turns Windows' refusals into texts that say who has each hotkey.</summary>
    private void SetFailures(IReadOnlyDictionary<string, int> refused, bool warn)
    {
        var keys = EffectiveHotkeys();
        IReadOnlyList<HotkeyHolder> others = refused.Count > 0 ? SwapHotkeyHost.Others() : [];
        IReadOnlyList<string> unlisted = refused.Count > 0 ? SwapHotkeyHost.Unlisted(others) : [];
        var texts = new Dictionary<string, string>();
        _hotkeyHolder = null;
        foreach (var (action, error) in refused)
        {
            if (error != GlobalHotkeys.ErrorAlreadyRegistered || !keys.TryGetValue(action, out var key))
            {
                texts[action] = $"Windows refused it (error {error})";
                continue;
            }
            var conflict = HotkeySharing.OwnerOf(key, others, unlisted);
            _hotkeyHolder ??= conflict.Holder;
            texts[action] = conflict.Text;
        }
        _hotkeyFailures = texts;
        if (warn)
            foreach (var layout in new[] { false, true })
            {
                var group = texts.Where(kv => LayoutActions.IsLayoutAction(kv.Key) == layout).ToList();
                if (group.Count == 0) continue;
                var reasons = group.Select(kv => kv.Value).Distinct().ToList();
                var what = layout ? "Layout hotkeys" : "Swap hotkeys";
                Status.Warn(reasons.Count == 1
                    ? $"{what}: {group.Count} not available – {reasons[0]}."
                    : $"{what}: {group.Count} not available – see Settings › Advanced.");
            }
        UpdateRetryTimer();
    }

    private void UpdateRetryTimer()
    {
        var need = AnyHotkeysOn && (_hotkeyFailures.Count > 0 || _hotkeysGivenTo is not null) && !Demo.On;
        if (need && _hotkeyRetry is null)
        {
            _hotkeyRetry = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _hotkeyRetry.Tick += (_, _) => RetryHotkeys();
        }
        if (need) _hotkeyRetry!.Start();
        else _hotkeyRetry?.Stop();
    }

    private static bool IsRunning(int pid)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private void OnHotkeyStateChanged()
    {
        OnPropertyChanged(nameof(SwapStatusText));
        OnPropertyChanged(nameof(LayoutStatusText));
        OnPropertyChanged(nameof(CanTakeOverHotkeys));
        OnPropertyChanged(nameof(TakeOverHotkeysLabel));
        OnPropertyChanged(nameof(TakeOverHotkeysTip));
        CommandManager.InvalidateRequerySuggested();
        UpdateRetryTimer();
    }

    /// <summary>Shown next to the map while swap is on but a party has no main slot yet.</summary>
    public string MainSlotHint => !_settings.SwapHotkeys || Current is null || !WindowSwap.NeedsChoice(Current) ? ""
        : Current.Slots.Count > Presets.PartySize
            ? "Window swap: click the crown on one window per party to make it that party's main slot."
            : "Window swap: click the crown on a window to make it the main slot – the hotkeys work once there is one.";

    /// <summary>Per client (row index): does it sit in a main slot now? Null when swap is off (no crowns on the map).</summary>
    public IReadOnlyList<bool>? MainSlotMarks
    {
        get
        {
            if (!_settings.SwapHotkeys || Current is null) return null;
            var mains = WindowSwap.MainSlots(Current);
            var pos = _swapPos.Length == Current.Slots.Count ? _swapPos : WindowSwap.Home(Current.Slots.Count);
            return pos.Select(slot => mains.Contains(slot)).ToList();
        }
    }

    // ---------- cycle order ----------

    /// <summary>Ready-made next/previous orders for this layout ("All in number order", "Leader ↔ healer" …).</summary>
    public IReadOnlyList<WindowSwap.OrderPreset> SwapOrderPresets => Current is null ? [] : WindowSwap.OrderPresets(Current);

    public ICommand UseSwapOrderCommand => new RelayCommand(o =>
    {
        if (o is not WindowSwap.OrderPreset p) return;
        SetSwapOrder(p.Name == "All in number order" ? null : p.Clients.ToList());
    });

    /// <summary>The custom order as chips ("1", "3" …); empty = number order.</summary>
    public IReadOnlyList<OrderChip> SwapOrderChips =>
        (_settings.SwapOrder ?? []).Select((n, i) => new OrderChip(i, n, ChipLabel(n))).ToList();

    /// <summary>Clients that can be added to the custom order.</summary>
    public IReadOnlyList<OrderChip> SwapOrderSource =>
        Current is null ? [] : Current.Slots.Select((s, i) => new OrderChip(-1, s.N, ChipLabel(s.N))).ToList();

    public string SwapOrderText => _settings.SwapOrder is { Count: >= 2 } o
        ? "Order: " + string.Join(" → ", o) + " → (again)"
        : "Order: number order (1 → 2 → 3 …), closed windows skipped.";

    public ICommand AddToSwapOrderCommand => new RelayCommand(o =>
    {
        if (o is not OrderChip c) return;
        SetSwapOrder([.. _settings.SwapOrder ?? [], c.Number]);
    });

    public ICommand RemoveFromSwapOrderCommand => new RelayCommand(o =>
    {
        if (o is not OrderChip c || _settings.SwapOrder is not { } order || c.Position < 0 || c.Position >= order.Count) return;
        var list = order.ToList();
        list.RemoveAt(c.Position);
        SetSwapOrder(list);
    });

    /// <summary>Drag a chip in the order to another place (from → to positions).</summary>
    public void MoveSwapOrderChip(int from, int to)
    {
        if (_settings.SwapOrder is not { } o || from < 0 || from >= o.Count || to < 0 || to >= o.Count || from == to) return;
        var list = o.ToList();
        var n = list[from];
        list.RemoveAt(from);
        list.Insert(to, n);
        SetSwapOrder(list);
    }

    public ICommand ClearSwapOrderCommand => new RelayCommand(() => SetSwapOrder(null));

    private void SetSwapOrder(List<int>? order)
    {
        _settings.SwapOrder = order is { Count: > 0 } ? order : null;
        _settings.Save();
        _swapCursor = -1;
        OnPropertyChanged(nameof(SwapOrderChips));
        OnPropertyChanged(nameof(SwapOrderText));
    }

    private string ChipLabel(int n)
    {
        var row = Party.FirstOrDefault(p => p.Number == n);
        var name = row?.EffectiveName is { Length: > 0 } known ? known : row?.EffectiveClass?.Name;
        return name is null ? $"{n}" : $"{n} · {name}";
    }

    // ---------- running a swap ----------

    /// <summary>A hotkey (or the tray, or "--swap" from a script) asked for <paramref name="action"/>.</summary>
    public void RunSwapAction(string action)
    {
        if (!_settings.SwapHotkeys || Current is null) return;
        // a swap only moves windows and never starts another swap; a flood of presses (a stuck key, a keyboard macro)
        // is stopped for a few seconds instead of flipping the windows non-stop (#help 2026-11-10)
        if (!_swapFlood.Allow("swap", out var flooded))
        {
            if (flooded) Status.Warn($"Window swap: more than {SwapFloodLimit} swap hotkeys in 2 seconds – swapping is paused for 5 seconds. Is a key stuck, or is a keyboard macro repeating it?");
            return;
        }
        // one swap at a time: the next waits until the windows of the last one have landed (bug 2026-11-10: Forever
        // clients went back and forth when swaps came faster than the clients settled)
        switch (_swapQueue.Ask(action))
        {
            case SwapQueue.Offer.Waiting:
                WatchSwapLanding();
                return;
            case SwapQueue.Offer.Dropped:
                ShowNotice(StatusLevel.Info, "Window swap: still moving the windows of the last swaps – this press was skipped.");
                return;
        }
        DoSwapAction(action);
    }

    private void DoSwapAction(string action)
    {
        if (!_settings.SwapHotkeys || Current is null) return;
        if (action == SwapActions.Home)
        {
            ResetSwap(quiet: false);
            return;
        }
        if (_paused)
        {
            Status.Warn("Window swap: press Start first – while stopped, WoWBoxer leaves every window alone.");
            return;
        }
        var clients = Current.Slots.Count;
        var mains = WindowSwap.MainSlots(Current);
        if (SwapActions.ClientNumber(action) is { } n)
        {
            if (n > clients)
            {
                Status.Info($"Window swap: this layout has no client {n}.");
                return;
            }
            var main = WindowSwap.MainSlotFor(mains, n - 1, clients);
            if (main < 0)
            {
                NoMainSlot(MainSlotHint);
                return;
            }
            if (WindowAt(n - 1) is null)
            {
                Status.Info($"Window swap: {ClientLabel(n - 1)}'s window is not open – nothing to move.");
                return;
            }
            _swapCursor = -1;
            SwapInto(n - 1, main);
            return;
        }

        var forward = action == SwapActions.Next;
        var scope = _settings.SwapScope;
        var party = scope == SwapCycleScope.ActiveParty ? ActivePartyIndex() : 0;
        var mainSlot = scope == SwapCycleScope.All ? mains[0] : party < mains.Length ? mains[party] : -1;
        if (mainSlot < 0)
        {
            NoMainSlot(MainSlotHint is { Length: > 0 } hint ? hint : "Window swap: this party has no main slot – click the crown on one of its windows.");
            return;
        }
        var custom = WindowSwap.CustomOrder(_settings.SwapOrder, clients);
        var order = custom is not null && party == 0 ? custom : WindowSwap.NumberOrder(clients, scope, party);
        var (client, cursor) = WindowSwap.Step(_swapPos, mainSlot, order, c => WindowAt(c) is not null, _swapCursor, forward);
        if (client < 0)
        {
            Status.Info("Window swap: no other open window in the cycle.");
            return;
        }
        _swapCursor = cursor;
        SwapInto(client, mainSlot);
    }

    /// <summary>How long a swap waits at most for its windows to land before the next one may run.</summary>
    public static readonly TimeSpan SwapLandTime = TimeSpan.FromSeconds(2);

    /// <summary>How long the windows of a swap are placed again (the game's own resize right after a move).</summary>
    public static readonly TimeSpan SwapSettleTime = TimeSpan.FromSeconds(5);

    private readonly SwapQueue _swapQueue = new(SwapLandTime);
    private System.Windows.Threading.DispatcherTimer? _swapTimer;
    private DateTime _landedSince;

    /// <summary>Checks every 150 ms whether the last swap's windows are in place (for 300 ms), then runs a waiting swap.</summary>
    private void WatchSwapLanding()
    {
        if (_swapTimer is null)
        {
            _swapTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _swapTimer.Tick += (_, _) => SwapLandingTick();
        }
        _landedSince = default;
        _swapTimer.Start();
    }

    private void SwapLandingTick()
    {
        if (_paused || Current is null || !_settings.SwapHotkeys)
        {
            _swapQueue.Clear();
            _swapTimer?.Stop();
            return;
        }
        if (_swapQueue.Busy)
        {
            if (Plan() is { } plan && _keeper.AllLanded(plan))
            {
                if (_landedSince == default) _landedSince = DateTime.UtcNow;
                else if (DateTime.UtcNow - _landedSince >= TimeSpan.FromMilliseconds(300)) _swapQueue.Landed();
            }
            else _landedSince = default;
        }
        if (_swapQueue.Next() is { } next)
        {
            _landedSince = default;
            DoSwapAction(next);
        }
        if (!_swapQueue.Busy && _swapQueue.WaitingCount == 0) _swapTimer?.Stop();
    }

    /// <summary>At most this many swap actions within 2 seconds.</summary>
    public const int SwapFloodLimit = 8;
    private readonly RateGuard<string> _swapFlood = new(SwapFloodLimit, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));

    private bool _noMainLogged;
    private int _crownPulse;

    /// <summary>Goes up by one each time a swap hotkey finds no main slot: the map pulses the crowns (LayoutCanvas.CrownPulse).</summary>
    public int CrownPulse { get => _crownPulse; private set => Set(ref _crownPulse, value); }

    /// <summary>
    /// A swap hotkey was pressed but there is no main slot: a short notice in the status bar and pulsing crowns on the
    /// map – no pop-up, no focus change. Written to the log once, not on every press.
    /// </summary>
    private void NoMainSlot(string message)
    {
        if (!_noMainLogged)
        {
            _noMainLogged = true;
            Status.Warn(message);
        }
        else ShowNotice(StatusLevel.Warn, message);
        CrownPulse++;
    }

    /// <summary>A status bar line that is not written to the log (repeats of a message that is logged once).</summary>
    private void ShowNotice(StatusLevel level, string message) => LastStatus = new StatusLine(Demo.Now(), level, message);

    private void SwapInto(int client, int mainSlot)
    {
        var other = WindowSwap.ClientIn(_swapPos, mainSlot);
        if (other == client)
        {
            Status.Info($"Window swap: {ClientLabel(client)} is already in the main slot.");
            return;
        }
        var from = _swapPos[client];
        SetSwap(WindowSwap.ToMain(_swapPos, client, mainSlot));
        Status.Ok($"Swap: {ClientLabel(client)} → main slot, {ClientLabel(other)} → slot {from + 1}.");
    }

    /// <summary>Every client back in its home slot ("Back to home layout", Re-arrange, a new layout).</summary>
    public void ResetSwap(bool quiet)
    {
        _swapCursor = -1;
        if (!IsSwapped) return;
        SetSwap(WindowSwap.Home(_swapPos.Length));
        if (!quiet) Status.Ok("Back to the home layout: every client is in its own slot again.");
    }

    private void SetSwap(int[] pos)
    {
        _swapPos = pos;
        if (Current is not null)
        {
            _settings.SwapPositions[Current.Name] = pos;
            _settings.Save();
        }
        RaiseSwap();
        MoveWindowsNow();
        Sound.Now();   // the sound goes with the main slot
        Performance.Now();
    }

    /// <summary>Puts the open windows where <see cref="Placed"/> says, at once (no waiting for the next tick), and fixes "on top".</summary>
    private void MoveWindowsNow()
    {
        if (_paused || Plan() is not { } plan) return;
        foreach (var (window, slot) in Placements())
            if (slot < plan.Slots.Count && !_keeper.LeavesMaximized(window.Handle, plan.Slots[slot].Rect)) plan.Place(window.Handle, slot);
        // and keep them there for a few seconds (the game's own resize right after the move); not 30 s like a new
        // window – a client that keeps its own size is left alone after a few tries (SlotKeeper.HoldLimit)
        _keeper.Settle(SwapSettleTime);
        _swapQueue.Started();
        WatchSwapLanding();
        ApplyOnTop();
    }

    /// <summary>The party (0/1) of the client whose window has the keyboard now; party 1 if it is not a squad window.</summary>
    private int ActivePartyIndex()
    {
        if (Current is null) return 0;
        var fg = GlobalHotkeys.ForegroundWindow();
        var item = Windows.FirstOrDefault(w => w.Window.Handle == fg);
        return item is null ? 0 : WindowSwap.PartyIndexOf(item.Slot - 1, Current.Slots.Count);
    }

    private string ClientLabel(int client)
    {
        // typed names only as they are; a name from the AddOn is masked like everywhere in the log
        var row = Party.ElementAtOrDefault(client);
        var name = row is null ? "" : row.EffectiveName == row.Name ? row.Name : LogMask.Name(row.EffectiveName);
        return name.Length > 0 ? $"{client + 1} ({name})" : $"client {client + 1}";
    }

    // ---------- main slot choice (the crowns on the map) ----------

    /// <summary>The crown on window <paramref name="client"/> (as placed) was clicked: its slot becomes (or stops being) the main slot.</summary>
    public void ToggleMainSlot(int client)
    {
        if (Current is null || client < 0 || client >= Current.Slots.Count) return;
        var slot = _swapPos.Length == Current.Slots.Count ? _swapPos[client] : client;
        var mains = WindowSwap.ToggleMain(Current, slot);
        Update(Current with { SwapMainSlots = mains });
        Status.Info(mains.Contains(slot + 1) ? $"Slot {slot + 1} is the main slot now." : $"Slot {slot + 1} is no longer a main slot.");
        RaiseSwap();
    }

    // ---------- keeping things in step ----------

    /// <summary>The layout changed: keep a fitting placement (the remembered one for this layout, or home).</summary>
    private void SyncSwapToLayout()
    {
        if (Current is null)
        {
            _swapPos = [];
            _swapLayout = null;
        }
        else if (_swapLayout != Current.Name || _swapPos.Length != Current.Slots.Count)
        {
            _swapLayout = Current.Name;
            // the saved placement is used at start (so swapped windows are recognised where they sit) or when "remember"
            // is on; picking another layout later starts it at home
            var saved = _firstSync || _settings.SwapRemember ? _settings.SwapPositions.GetValueOrDefault(Current.Name) : null;
            _swapPos = WindowSwap.Valid(saved, Current.Slots.Count);
            _swapCursor = -1;
        }
        RaiseSwap();
    }

    /// <summary>
    /// After the first look at the open windows: they were recognised by where they sit (the saved placement), so the
    /// right characters got the right rows. Unless "remember" is on, the clients now go back to their home slots.
    /// </summary>
    private void AfterFirstSwapSync()
    {
        if (IsSwapped && (!_settings.SwapRemember || !_settings.SwapHotkeys)) ResetSwap(quiet: true);
    }

    private void RaiseSwap()
    {
        if (Current is null || !_settings.SwapHotkeys || !WindowSwap.NeedsChoice(Current)) _noMainLogged = false;   // log it again next time it happens
        OnPropertyChanged(nameof(Placed));
        OnPropertyChanged(nameof(IsSwapped));
        OnPropertyChanged(nameof(MainSlotMarks));
        OnPropertyChanged(nameof(MainSlotHint));
        OnPropertyChanged(nameof(SwapStatusText));
        OnPropertyChanged(nameof(SwapOrderPresets));
        OnPropertyChanged(nameof(SwapOrderSource));
        OnPropertyChanged(nameof(SwapOrderChips));
        UpdateSwapBadges();
    }

    /// <summary>"In main slot" on the squad rows, and each row's "on top" as placed now.</summary>
    private void UpdateSwapBadges()
    {
        var marks = MainSlotMarks;
        var placed = Placed;
        for (var i = 0; i < Party.Count; i++)
        {
            Party[i].InMainSlot = marks is not null && i < marks.Count && marks[i];   // always, while swap is on
            Party[i].SwapSlot = IsSwapped && i < _swapPos.Length && _swapPos[i] != i ? $"in slot {_swapPos[i] + 1}" : "";
            if (placed is not null && i < placed.Slots.Count) Party[i].OnTop = placed.Slots[i].Z == ZOrder.Top;
        }
    }

    // ---------- hotkeys ----------

    /// <summary>Registers the hotkeys from the settings (swap and layout, each only while it is on) and refreshes the editor rows.</summary>
    public void ApplyHotkeys()
    {
        if (Demo.On) _hotkeyFailures = new Dictionary<string, string>();
        else if (AnyHotkeysOn)
        {
            _hotkeys ??= new SwapHotkeyHost(OnHotkey, OnHotkeysRequested, OnHotkeysReleased);
            if (_hotkeysGivenTo is not null) _hotkeyFailures = new Dictionary<string, string>();   // given away: wait for it
            else SetFailures(_hotkeys.Apply(EffectiveHotkeys()), warn: true);
        }
        else
        {
            _hotkeys?.Clear();
            _hotkeyFailures = new Dictionary<string, string>();
            _hotkeyHolder = null;
            _hotkeysGivenTo = null;
        }
        RefreshHotkeyRows();
        RefreshLayoutHotkeyRows();
        OnHotkeyStateChanged();
    }

    /// <summary>A registered hotkey was pressed: a swap or a layout action.</summary>
    private void OnHotkey(string action)
    {
        if (LayoutActions.IsLayoutAction(action)) RunLayoutAction(action, fromHotkey: true);
        else RunSwapAction(action);
    }

    /// <summary>The swap hotkeys in use (a combination works for one action only).</summary>
    private Dictionary<string, Hotkey> EffectiveSwapHotkeys()
    {
        var keys = Hotkeys.Effective(_settings.SwapKeys).ToDictionary();
        foreach (var dup in Hotkeys.Duplicates(keys).Keys) keys.Remove(dup);
        return keys;
    }

    /// <summary>Everything to register: the swap hotkeys while swap is on, the layout hotkeys while they are on (a layout hotkey that is also a swap hotkey is left to the swap).</summary>
    private IReadOnlyDictionary<string, Hotkey> EffectiveHotkeys()
    {
        var keys = _settings.SwapHotkeys ? EffectiveSwapHotkeys() : [];
        if (_settings.LayoutHotkeys)
            foreach (var (action, key) in EffectiveLayoutHotkeys())
                if (!keys.ContainsValue(key)) keys[action] = key;
        return keys;
    }

    private void RefreshHotkeyRows()
    {
        var saved = Hotkeys.Effective(_settings.SwapKeys);
        var keys = Hotkeys.Effective(_pendingKeys ?? _settings.SwapKeys);
        var dups = Hotkeys.Duplicates(keys);
        var layoutKeys = LayoutHotkeys.Effective(_pendingLayoutKeys ?? _settings.LayoutKeys);
        if (HotkeyRows.Count != SwapActions.All.Count)
        {
            HotkeyRows.Clear();
            foreach (var action in SwapActions.All) HotkeyRows.Add(new HotkeyRow(action, SetHotkey));
        }
        foreach (var row in HotkeyRows)
        {
            var key = keys.GetValueOrDefault(row.Action);
            var notes = new List<string>();
            var changed = saved.GetValueOrDefault(row.Action) != key;
            if (changed) notes.Add($"Not applied yet (in use now: {saved.GetValueOrDefault(row.Action)?.ToString() ?? "none"}).");
            if (dups.TryGetValue(row.Action, out var first)) notes.Add($"Already used for \"{SwapActions.Describe(first)}\" – not active.");
            else if (key is not null && layoutKeys.FirstOrDefault(kv => kv.Value == key).Key is { } clash)
                notes.Add($"Also the layout hotkey \"{LayoutActions.Describe(clash)}\" – the swap hotkey wins while both are on.");
            if (!changed && _hotkeyFailures.TryGetValue(row.Action, out var why)) notes.Add($"Not available: {why}.");
            if (key is not null) notes.AddRange(Hotkeys.Warnings(key));
            row.Update(key?.ToString() ?? "", string.Join(" ", notes), Hotkeys.Defaults.TryGetValue(row.Action, out var d) && d == key);
        }
        OnPropertyChanged(nameof(HasPendingHotkeys));
    }

    /// <summary>Hotkey edits waiting for Apply.</summary>
    public bool HasPendingHotkeys => _pendingKeys is not null
        && !Hotkeys.Effective(_pendingKeys).OrderBy(kv => kv.Key).SequenceEqual(Hotkeys.Effective(_settings.SwapKeys).OrderBy(kv => kv.Key));

    /// <summary>"Apply hotkeys": the edited hotkeys are saved and registered; until then the old ones keep working.</summary>
    public ICommand ApplyHotkeyChangesCommand => new RelayCommand(() =>
    {
        if (_pendingKeys is null) return;
        _settings.SwapKeys = _pendingKeys;
        _pendingKeys = null;
        _settings.Save();
        ApplyHotkeys();
        Status.Ok("Swap hotkeys applied: " + SwapStatusText + ".");
    });

    /// <summary>"Discard": back to the hotkeys in use.</summary>
    public ICommand DiscardHotkeyChangesCommand => new RelayCommand(() =>
    {
        _pendingKeys = null;
        RefreshHotkeyRows();
        RefreshLayoutHotkeyRows();
        Status.Info("Swap hotkey changes discarded.");
    });

    /// <summary>The editor changed a hotkey ("" = cleared, null = back to the default). Not in use until Apply.</summary>
    private void SetHotkey(string action, string? text)
    {
        _pendingKeys ??= new Dictionary<string, string>(_settings.SwapKeys);
        if (text is null) _pendingKeys.Remove(action);
        else _pendingKeys[action] = text;
        RefreshHotkeyRows();
        RefreshLayoutHotkeyRows();   // its clash notes follow
    }

    public ICommand ResetAllHotkeysCommand => new RelayCommand(() =>
    {
        _pendingKeys = [];
        RefreshHotkeyRows();
        RefreshLayoutHotkeyRows();
    });

    /// <summary>A hotkey box is waiting for keys: let go of the hotkeys meanwhile, so pressing one reaches the box.</summary>
    public void PauseHotkeysForEditing() => _hotkeys?.Clear();

    /// <summary>The hotkey box is done: register the hotkeys again.</summary>
    public void ResumeHotkeys() => ApplyHotkeys();

    /// <summary>Quitting: the hotkeys are given back to Windows (it would do so anyway when the process ends).</summary>
    public void DisposeHotkeys()
    {
        _hotkeys?.Dispose();
        _hotkeys = null;
    }
}

public sealed record ScopeChoice(SwapCycleScope Scope, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A client in the custom next/previous order (<see cref="Position"/> -1 = in the list to add from).</summary>
public sealed record OrderChip(int Position, int Number, string Label);

/// <summary>
/// One action in the hotkey editor (swap or layout): its hotkey text, notes (conflicts, warnings) and Clear / Default.
/// A Layout N row also has the dropdown with the layout it switches to.
/// </summary>
public sealed class HotkeyRow(string action, Action<string, string?> set) : ObservableObject
{
    private string _text = "", _notes = "";
    private bool _isDefault;
    private IReadOnlyList<LayoutTargetChoice> _targets = [];
    private LayoutTargetChoice? _target;

    public string Action => action;
    public string Title => LayoutActions.IsLayoutAction(action) ? LayoutActions.Describe(action) : SwapActions.Describe(action);

    /// <summary>Layout N rows: called with the picked target (or null for "nothing").</summary>
    public Action<LayoutTargetChoice?>? SetTarget { get; init; }
    public bool HasTarget => SetTarget is not null;
    public IReadOnlyList<LayoutTargetChoice> Targets { get => _targets; private set => Set(ref _targets, value); }

    public LayoutTargetChoice? Target
    {
        get => _target;
        set
        {
            if (value is null || value == _target) return;   // a refilled list briefly selects nothing
            _target = value;
            OnPropertyChanged();
            SetTarget?.Invoke(value);
        }
    }

    /// <summary>Fills the dropdown without calling back.</summary>
    public void ShowTarget(IReadOnlyList<LayoutTargetChoice> choices, LayoutTargetChoice selected)
    {
        if (!choices.SequenceEqual(_targets)) Targets = choices;
        _target = selected;
        OnPropertyChanged(nameof(Target));
    }
    public string Text { get => _text; private set => Set(ref _text, value); }
    public string Notes { get => _notes; private set => Set(ref _notes, value); }
    public bool HasNotes => _notes.Length > 0;
    public bool IsDefault { get => _isDefault; private set => Set(ref _isDefault, value); }

    public ICommand ClearCommand => new RelayCommand(() => set(action, ""));
    public ICommand DefaultCommand => new RelayCommand(() => set(action, null));

    /// <summary>The capture box got a combination ("Ctrl+Alt+Shift+F5").</summary>
    public void Capture(string text) => set(action, text);

    public void Update(string text, string notes, bool isDefault)
    {
        Text = text;
        Notes = notes;
        IsDefault = isDefault;
        OnPropertyChanged(nameof(HasNotes));
    }
}
