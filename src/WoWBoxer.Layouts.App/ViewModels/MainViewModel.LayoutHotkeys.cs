using System.Collections.ObjectModel;
using System.Windows.Input;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Layout hotkeys (Settings › Advanced, off by default; owner's decision 2026-12-08). A global hotkey switches to another
/// layout exactly as picking it in the app does – the same code path (a preset = its layout card, a saved layout = the
/// layout list). Only windows are moved and resized: no window is activated, the focus stays where it is, nothing is sent
/// to the game. The hotkeys share the swap hotkeys' window (<see cref="SwapHotkeyHost"/>), so two WoWBoxers handle them
/// the same way (#23).
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Layout hotkey edits not applied yet (null = none).</summary>
    private Dictionary<string, string>? _pendingLayoutKeys;
    /// <summary>The slot the last layout hotkey switched to (Next / Previous go on from there while it is still chosen).</summary>
    private int _layoutLast;
    /// <summary>A layout hotkey is switching right now: dialogs are never shown (the draft of a custom layout is kept).</summary>
    private bool _switchingByHotkey;
    /// <summary>The next "Moved N windows" line is left out (the hotkey wrote its own line).</summary>
    private bool _quietMove;
    /// <summary>One switch at a time: while its windows land, a newer press is remembered (only the newest).</summary>
    private string? _layoutWaiting;
    private DateTime _layoutStarted;
    private DateTime _layoutLandedSince;
    private System.Windows.Threading.DispatcherTimer? _layoutTimer;

    /// <summary>How long a layout switch waits at most for its windows before a waiting press runs.</summary>
    public static readonly TimeSpan LayoutLandTime = TimeSpan.FromSeconds(3);

    // ---------- settings (Settings › Advanced) ----------

    public bool LayoutHotkeysEnabled
    {
        get => _settings.LayoutHotkeys;
        set
        {
            if (value == _settings.LayoutHotkeys) return;
            SetSetting(() => _settings.LayoutHotkeys = value);
            if (!value)
            {
                _pendingLayoutKeys = null;
                _layoutWaiting = null;
            }
            ApplyHotkeys();
            Status.Info(value
                ? "Layout hotkeys are on. They only move windows – nothing is sent to the game."
                : "Layout hotkeys are off.");
            RefreshHotkeyRows();   // the swap rows' clash notes follow
            OnPropertyChanged(nameof(CurrentLayoutText));
        }
    }

    /// <summary>One row per layout action: Next, Previous, Layout 1 … 10 (with the layout it switches to).</summary>
    public ObservableCollection<HotkeyRow> LayoutHotkeyRows { get; } = [];

    /// <summary>"12 hotkeys active", "1 not available: …" or "" when off.</summary>
    public string LayoutStatusText
    {
        get
        {
            if (!_settings.LayoutHotkeys) return "";
            if (Demo.On) return "Demo: hotkeys are not registered (nothing on this PC is changed).";
            if (_hotkeysGivenTo is { } given) return $"0 hotkeys active · given to {given.Name} (it took them over) – Take back to use them here";
            return HotkeyCountText(layout: true);
        }
    }

    /// <summary>The layout in use, for the tray: "My squad · Overlays".</summary>
    public string CurrentLayoutText => Current is null ? "No layout"
        : Current.Preset is { } k && k != PresetKind.Dual ? $"{Current.Name} · {Presets.DisplayName(k)}" : Current.Name;

    private IReadOnlyDictionary<int, LayoutTarget> LayoutSlotTargets => LayoutHotkeys.Slots(_settings.LayoutSlots);

    /// <summary>The layout hotkeys in use: no duplicates among them (the earlier action keeps a combination).</summary>
    private Dictionary<string, Hotkey> EffectiveLayoutHotkeys()
    {
        var keys = LayoutHotkeys.Effective(_settings.LayoutKeys).ToDictionary();
        foreach (var dup in LayoutHotkeys.Duplicates(keys).Keys) keys.Remove(dup);
        return keys;
    }

    // ---------- running a switch ----------

    /// <summary>A layout hotkey (or "--layout" from a script) asked for <paramref name="action"/>.</summary>
    public void RunLayoutAction(string action, bool fromHotkey)
    {
        if (!_settings.LayoutHotkeys || Current is null) return;
        if (!_swapFlood.Allow("layout", out var flooded))
        {
            if (flooded) Status.Warn($"Layout hotkeys: more than {SwapFloodLimit} in 2 seconds – paused for 5 seconds. Is a key stuck, or is a keyboard macro repeating it?");
            return;
        }
        // one switch at a time: a press while the windows of the last one are still landing waits – only the newest
        if (_layoutTimer?.IsEnabled == true)
        {
            _layoutWaiting = action;
            return;
        }
        DoLayoutAction(action);
    }

    private void DoLayoutAction(string action)
    {
        if (!_settings.LayoutHotkeys || Current is null) return;
        var slots = LayoutSlotTargets;
        var key = EffectiveLayoutHotkeys().GetValueOrDefault(action)?.ToString();
        var keyText = key is null ? "" : $" ({key})";
        int slot;
        if (LayoutActions.SlotNumber(action) is { } n)
        {
            if (!slots.TryGetValue(n, out _))
            {
                Status.Info($"Layout hotkeys: Layout {n}{keyText} has no layout – pick one in Settings › Advanced › Layout hotkeys.");
                return;
            }
            slot = n;
        }
        else
        {
            var cycle = LayoutHotkeys.Cycle(slots, CanUse);
            var current = LayoutHotkeys.CurrentSlot(slots, _layoutLast, IsChosen);
            slot = LayoutHotkeys.Step(cycle, current, forward: action == LayoutActions.Next);
            if (slot == 0)
            {
                Status.Info("Layout hotkeys: no layout to switch to – pick some in Settings › Advanced › Layout hotkeys.");
                return;
            }
        }
        var target = slots[slot];
        if (!CanUse(target))
        {
            Status.Warn($"Layout hotkeys: Layout {slot}{keyText} switches to \"{target.Saved}\", which is not saved any more – pick another in Settings › Advanced.");
            return;
        }
        _layoutLast = slot;
        if (IsChosen(target))
        {
            ShowNotice(StatusLevel.Info, $"Layout: {target.Name}{keyText} – already in use.");
            return;
        }
        SwitchTo(target);
        Status.Ok($"Layout: {target.Name}{keyText}" + (_paused ? " – stopped: the windows move when you press Start." : ""));
        WatchLayoutLanding();
    }

    /// <summary>
    /// The switch itself: what picking the layout in the app does – the card of a preset, or the saved layout in the
    /// layout list. No dialog is shown (it would take the focus), and swap starts fresh from the new layout.
    /// </summary>
    private void SwitchTo(LayoutTarget target)
    {
        _switchingByHotkey = true;
        _quietMove = true;
        try
        {
            using (Status.Hush())
            {
                if (target.Preset is { } kind) PickLayout(kind);
                else if (Profiles.FirstOrDefault(p => string.Equals(p.Name, target.Saved, StringComparison.OrdinalIgnoreCase)) is { } item) SelectedProfile = item;
                // swap state starts fresh: every client in its own slot of the new layout
                _swapQueue.Clear();
                ResetSwap(quiet: true);
                _swapCursor = -1;
                _swapQueue.Clear();
            }
        }
        finally
        {
            _switchingByHotkey = false;
        }
        OnPropertyChanged(nameof(CurrentLayoutText));
    }

    private bool TakeQuietMove()
    {
        var quiet = _quietMove;
        _quietMove = false;
        return quiet;
    }

    private bool CanUse(LayoutTarget t) => t.Saved is null || Profiles.Any(p => string.Equals(p.Name, t.Saved, StringComparison.OrdinalIgnoreCase));

    private bool IsChosen(LayoutTarget t) => t.Matches(Current, _selectedProfile?.Name);

    /// <summary>Checks every 150 ms whether the switch's windows are in place (300 ms, at most <see cref="LayoutLandTime"/>), then runs a waiting press.</summary>
    private void WatchLayoutLanding()
    {
        if (_layoutTimer is null)
        {
            _layoutTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _layoutTimer.Tick += (_, _) => LayoutLandingTick();
        }
        _layoutStarted = DateTime.UtcNow;
        _layoutLandedSince = default;
        _layoutTimer.Start();
    }

    private void LayoutLandingTick()
    {
        var elapsed = DateTime.UtcNow - _layoutStarted;
        var landed = _paused || Windows.Count == 0;
        if (!landed && elapsed >= TimeSpan.FromMilliseconds(600) && Plan() is { } plan && _keeper.AllLanded(plan))
        {
            if (_layoutLandedSince == default) _layoutLandedSince = DateTime.UtcNow;
            landed = DateTime.UtcNow - _layoutLandedSince >= TimeSpan.FromMilliseconds(300);
        }
        else if (!landed) _layoutLandedSince = default;
        if (!landed && elapsed < LayoutLandTime) return;
        _layoutTimer?.Stop();
        if (_layoutWaiting is { } next)
        {
            _layoutWaiting = null;
            DoLayoutAction(next);
        }
    }

    // ---------- the editor ----------

    /// <summary>The dropdown of a Layout N row: nothing, the presets, then the saved layouts.</summary>
    private IReadOnlyList<LayoutTargetChoice> TargetChoices(LayoutTarget? selected)
    {
        var list = new List<LayoutTargetChoice> { LayoutTargetChoice.None };
        list.AddRange(LayoutTarget.PresetChoices.Select(k => new LayoutTargetChoice(LayoutTarget.OfPreset(k), $"{Presets.DisplayName(k)} (preset)")));
        list.AddRange(Profiles.Select(p => new LayoutTargetChoice(LayoutTarget.OfSaved(p.Name), $"{p.Name} (saved layout)")));
        if (selected is { Saved: { } gone } && !CanUse(selected)) list.Add(new LayoutTargetChoice(selected, $"{gone} (not saved any more)"));
        return list;
    }

    private void RefreshLayoutHotkeyRows()
    {
        var saved = LayoutHotkeys.Effective(_settings.LayoutKeys);
        var keys = LayoutHotkeys.Effective(_pendingLayoutKeys ?? _settings.LayoutKeys);
        var dups = LayoutHotkeys.Duplicates(keys);
        var swapKeys = Hotkeys.Effective(_pendingKeys ?? _settings.SwapKeys);
        var clashes = LayoutHotkeys.ClashesWith(keys, swapKeys);
        var slots = LayoutSlotTargets;
        if (LayoutHotkeyRows.Count != LayoutActions.All.Count)
        {
            LayoutHotkeyRows.Clear();
            foreach (var action in LayoutActions.All)
                LayoutHotkeyRows.Add(LayoutActions.SlotNumber(action) is { } n
                    ? new HotkeyRow(action, SetLayoutHotkey) { SetTarget = c => SetLayoutSlot(n, c) }
                    : new HotkeyRow(action, SetLayoutHotkey));
        }
        foreach (var row in LayoutHotkeyRows)
        {
            var key = keys.GetValueOrDefault(row.Action);
            var notes = new List<string>();
            var changed = saved.GetValueOrDefault(row.Action) != key;
            if (changed) notes.Add($"Not applied yet (in use now: {saved.GetValueOrDefault(row.Action)?.ToString() ?? "none"}).");
            if (dups.TryGetValue(row.Action, out var first)) notes.Add($"Already used for \"{LayoutActions.Describe(first)}\" – not active.");
            else if (clashes.TryGetValue(row.Action, out var swap))
                notes.Add(_settings.SwapHotkeys
                    ? $"Already the swap hotkey \"{SwapActions.Describe(swap)}\" – not active while swap hotkeys are on."
                    : $"Also the swap hotkey \"{SwapActions.Describe(swap)}\" – it would win if you turn swap hotkeys on.");
            if (!changed && _hotkeyFailures.TryGetValue(row.Action, out var why)) notes.Add($"Not available: {why}.");
            if (key is not null) notes.AddRange(Hotkeys.Warnings(key));
            if (LayoutActions.SlotNumber(row.Action) is { } n)
            {
                var target = slots.GetValueOrDefault(n);
                if (target is not null && !CanUse(target)) notes.Add($"\"{target.Saved}\" is not saved any more – pick another layout.");
                var choices = TargetChoices(target);
                row.ShowTarget(choices, choices.FirstOrDefault(c => c.Target == target) ?? LayoutTargetChoice.None);
            }
            row.Update(key?.ToString() ?? "", string.Join(" ", notes), LayoutHotkeys.Defaults.TryGetValue(row.Action, out var d) && d == key);
        }
        OnPropertyChanged(nameof(HasPendingLayoutHotkeys));
    }

    /// <summary>A Layout N dropdown changed: saved at once (it registers nothing, so it needs no Apply).</summary>
    private void SetLayoutSlot(int n, LayoutTargetChoice? choice)
    {
        var id = choice?.Target?.Id ?? "";
        var defaultId = LayoutHotkeys.DefaultSlots.GetValueOrDefault(n)?.Id ?? "";
        if (id == (LayoutSlotTargets.GetValueOrDefault(n)?.Id ?? "")) return;
        if (id == defaultId) _settings.LayoutSlots.Remove(n);
        else _settings.LayoutSlots[n] = id;
        _settings.Save();
        Status.Info(choice?.Target is { } t ? $"Layout {n} now switches to {t.Name}." : $"Layout {n} switches to nothing now.");
        RefreshLayoutHotkeyRows();
    }

    /// <summary>A saved layout was renamed (or deleted: <paramref name="newName"/> null): its Layout N slots follow.</summary>
    private void RenameLayoutSlots(string oldName, string? newName)
    {
        var renamed = LayoutHotkeys.Renamed(_settings.LayoutSlots, oldName, newName);
        if (renamed.OrderBy(kv => kv.Key).SequenceEqual(_settings.LayoutSlots.OrderBy(kv => kv.Key)))
        {
            RefreshLayoutTargets();   // the dropdowns show the new name
            return;
        }
        _settings.LayoutSlots = renamed;
        _settings.Save();
        RefreshLayoutTargets();
        if (newName is null) Status.Info($"Layout hotkeys: \"{oldName}\" was deleted – its Layout slot switches to nothing now.");
    }

    /// <summary>The saved layouts changed (added, renamed, deleted): the dropdowns follow.</summary>
    private void RefreshLayoutTargets()
    {
        if (LayoutHotkeyRows.Count > 0) RefreshLayoutHotkeyRows();
    }

    public bool HasPendingLayoutHotkeys => _pendingLayoutKeys is not null
        && !LayoutHotkeys.Effective(_pendingLayoutKeys).OrderBy(kv => kv.Key).SequenceEqual(LayoutHotkeys.Effective(_settings.LayoutKeys).OrderBy(kv => kv.Key));

    public ICommand ApplyLayoutHotkeyChangesCommand => new RelayCommand(() =>
    {
        if (_pendingLayoutKeys is null) return;
        _settings.LayoutKeys = _pendingLayoutKeys;
        _pendingLayoutKeys = null;
        _settings.Save();
        ApplyHotkeys();
        RefreshHotkeyRows();
        Status.Ok("Layout hotkeys applied: " + LayoutStatusText + ".");
    });

    public ICommand DiscardLayoutHotkeyChangesCommand => new RelayCommand(() =>
    {
        _pendingLayoutKeys = null;
        RefreshLayoutHotkeyRows();
        RefreshHotkeyRows();
        Status.Info("Layout hotkey changes discarded.");
    });

    public ICommand ResetAllLayoutHotkeysCommand => new RelayCommand(() =>
    {
        _pendingLayoutKeys = [];
        RefreshLayoutHotkeyRows();
        RefreshHotkeyRows();
    });

    /// <summary>The editor changed a layout hotkey ("" = cleared, null = back to the default). Not in use until Apply.</summary>
    private void SetLayoutHotkey(string action, string? text)
    {
        _pendingLayoutKeys ??= new Dictionary<string, string>(_settings.LayoutKeys);
        if (text is null) _pendingLayoutKeys.Remove(action);
        else _pendingLayoutKeys[action] = text;
        RefreshLayoutHotkeyRows();
        RefreshHotkeyRows();   // the swap rows' clash notes follow
    }
}

/// <summary>One entry of a Layout N dropdown (<see cref="Target"/> null = nothing).</summary>
public sealed record LayoutTargetChoice(LayoutTarget? Target, string Label)
{
    public static LayoutTargetChoice None { get; } = new(null, "(nothing)");

    public override string ToString() => Label;
}
