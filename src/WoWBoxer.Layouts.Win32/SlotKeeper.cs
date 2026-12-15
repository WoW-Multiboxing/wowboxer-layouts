using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// The app's "always watching": which open WoW window sits in which slot. A new window takes the first free slot and is
/// placed again every step for 30 s (WoW resizes itself while loading), then nudged once. A closed window frees its
/// slot; the others keep theirs. The caller decides which windows belong to the squad and when to step.
/// </summary>
public sealed class SlotKeeper
{
    private readonly Dictionary<nint, int> _slots = [];          // window -> slot index
    private readonly Dictionary<nint, DateTime> _since = [];     // when the window got its slot (placing runs 30 s from here)
    private readonly Dictionary<nint, PixelRect> _before = [];
    private readonly Dictionary<nint, int> _misses = [];
    private readonly HashSet<nint> _nudged = [];
    private readonly HashSet<(nint, int)> _titled = [];
    private readonly HashSet<nint> _explained = [];
    private readonly Dictionary<nint, TimeSpan> _for = [];        // how long placing runs (30 s for a new window, less after a swap)
    private readonly Dictionary<nint, PixelRect> _lastMiss = [];  // where the game put the window instead, last step
    private readonly Dictionary<nint, int> _held = [];            // steps in a row the game held that same other rect
    private readonly Dictionary<nint, int> _missed = [];          // steps (after loading) the window was not in place, this round
    private readonly HashSet<nint> _gaveUp = [];
    private readonly Dictionary<nint, int> _parked = [];          // not in use: window -> its number - 1 (the slot it had, or gets back first)
    private readonly Dictionary<nint, PixelRect> _maximized = []; // maximised by the user -> its slot's rect at that moment
    private readonly HashSet<nint> _landed = [];                  // was seen in its slot in this placing round
    private readonly Dictionary<nint, DateTime> _first = [];      // when the window got a slot for the first time
    private List<(nint Window, int Number)> _notInUse = [];

    /// <summary>
    /// The game put the window back to the same other place/size this many steps in a row (one step = 1 s): WoWBoxer
    /// stops resizing it for this placing round and says why once (bug 2026-11-10: Forever clients that keep their own
    /// size were resized every second for 30 s – the windows went back and forth).
    /// </summary>
    public const int HoldLimit = 3;

    /// <summary>
    /// The window was not in place this many steps of one placing round (after its loading seconds), in any pattern –
    /// also flipping between our size and the game's own: WoWBoxer gives up and says why once, instead of fighting for
    /// 30 s (#help 2026-11-30, Rosenthau: windows kept resizing for 30–45 s on every start, Overlays layout).
    /// </summary>
    public const int MissLimit = 6;

    /// <summary>A new window's first seconds don't count towards <see cref="HoldLimit"/>: WoW resizes itself while loading.</summary>
    public static readonly TimeSpan LoadingGrace = TimeSpan.FromSeconds(10);

    /// <summary>How long a window is placed again after the user restored it from maximised.</summary>
    public static readonly TimeSpan RestoredTime = TimeSpan.FromSeconds(5);

    /// <summary>Called once when the user has maximised a window (window, slot): it is left alone until it is restored.</summary>
    public Action<nint, int>? MaximizedByUser { get; set; }

    /// <summary>Windows WoWBoxer stopped resizing in this placing round (the game keeps its own size).</summary>
    public IReadOnlyCollection<nint> GaveUp => _gaveUp;

    /// <summary>Called once per window WoWBoxer stops resizing: window, slot, the rect the game keeps.</summary>
    public Action<nint, int, PixelRect>? Refused { get; set; }

    public IReadOnlyDictionary<nint, int> Slots => _slots;

    /// <summary>
    /// Open squad windows without a slot – fewer slots than clients (client count lowered, another layout) – with their
    /// number, lowest first. A window that lost its slot keeps that slot's number and gets it back first when there are
    /// slots again; the highest numbers lose their slot first (#help 2026-12-02: with Overlays, lowering the client count
    /// left the followers floating on top of the main). Windows still waiting for an earlier client (launch order) are
    /// not in this list.
    /// </summary>
    public IReadOnlyList<(nint Window, int Number)> NotInUse => _notInUse;

    /// <summary>True for an open squad window that has no slot (see <see cref="NotInUse"/>).</summary>
    public bool IsNotInUse(nint h) => _parked.ContainsKey(h);

    /// <summary>The time (tests move it forward instead of waiting).</summary>
    public Func<DateTime> Clock { get; init; } = () => DateTime.UtcNow;

    /// <summary>The window in a slot, or 0.</summary>
    public nint WindowIn(int slot) => _slots.FirstOrDefault(kv => kv.Value == slot).Key;

    /// <summary>True while a window is still being placed (its first 30 s in the slot).</summary>
    public bool IsSettling(nint h) => _maximized.ContainsKey(h)
        ? !WindowPlacer.IsMaximized(h) && !WindowPlacer.IsMinimized(h)   // just restored: the next step puts it in its slot
        : IsBeingPlaced(h);

    private bool IsBeingPlaced(nint h) => _since.TryGetValue(h, out var t) && Clock() - t < _for.GetValueOrDefault(h, SquadWatcher.ReapplyTime) && !_gaveUp.Contains(h);

    /// <summary>
    /// True while the user has maximised this window to look at it: not a resize by the game, so its size and its z-order
    /// are left alone until it is restored – then it goes back to its slot (#help 2026-12-15, ali_wil42: a small on-top
    /// follower he maximised was pushed behind the main). A client that maximises itself while it loads, before it was
    /// ever in its slot, does not count. False again when its slot moved (<paramref name="slotRect"/>: a swap, another layout).
    /// </summary>
    /// <param name="slotRect">Where the window's slot is now; null when that is not known at the moment.</param>
    public bool LeavesMaximized(nint h, PixelRect? slotRect)
    {
        if (!_slots.TryGetValue(h, out var slot) || !WindowPlacer.IsMaximized(h)) return false;
        if (_maximized.TryGetValue(h, out var was)) return slotRect is not { } now || now == was;
        if (IsBeingPlaced(h) && !(_landed.Contains(h) && _first.TryGetValue(h, out var first) && Clock() - first >= LoadingGrace)) return false;
        if (slotRect is not { } rect) return true;
        _maximized[h] = rect;
        MaximizedByUser?.Invoke(h, slot);
        return true;
    }

    /// <summary>
    /// Brings the mapping up to date. Closed windows free their slot; slots past <paramref name="slotCount"/> are given up;
    /// new windows take the first free slot – or the slot they already sit in exactly (<paramref name="sitsIn"/>), so
    /// windows arranged earlier keep their places.
    /// </summary>
    /// <param name="windows">The squad's open windows, oldest first (launch order decides the next free slot).</param>
    /// <param name="remembered">The slot a client had before WoWBoxer restarted (same process), or -1. Wins over the rest.</param>
    /// <param name="waits">True for a new window that must not take a free slot yet (an earlier-started client has no
    /// window yet – see <see cref="LaunchOrder"/>).</param>
    /// <returns>Windows that got a slot and windows that lost theirs (closed or past the slot count), with the slot.</returns>
    public (List<(nint Window, int Slot)> Added, List<(nint Window, int Slot)> Removed) Sync(IReadOnlyList<WindowInfo> windows, int slotCount, Func<nint, int>? sitsIn = null,
        Func<WindowInfo, int>? remembered = null, Func<WindowInfo, bool>? waits = null)
    {
        var open = windows.Select(w => w.Handle).ToHashSet();
        foreach (var h in _parked.Keys.Where(h => !open.Contains(h)).ToList()) _parked.Remove(h);
        var removed = new List<(nint, int)>();
        foreach (var (h, slot) in _slots.Where(kv => !open.Contains(kv.Key) || kv.Value >= slotCount).OrderBy(kv => kv.Value).ToList())
        {
            Forget(h);
            removed.Add((h, slot));
            if (open.Contains(h)) _parked[h] = slot;   // still open: not in use, keeps its number
        }
        var added = new List<(nint, int)>();
        // Not in use first, lowest number first: each gets its own slot back, else the first free one.
        foreach (var (h, number) in _parked.OrderBy(kv => kv.Value).ToList())
        {
            var k = number < slotCount && !_slots.ContainsValue(number) ? number : FirstFree(slotCount);
            if (k < 0) break;
            _parked.Remove(h);
            Assign(h, k);
            added.Add((h, k));
        }
        var fresh = windows.Where(w => !_slots.ContainsKey(w.Handle) && !_parked.ContainsKey(w.Handle)).ToList();
        if (remembered is not null)
            foreach (var w in fresh.ToList())
            {
                var k = remembered(w);
                if (k < 0 || k >= slotCount || _slots.ContainsValue(k)) continue;
                Assign(w.Handle, k);
                added.Add((w.Handle, k));
                fresh.Remove(w);
            }
        if (sitsIn is not null)
            foreach (var w in fresh.ToList())
            {
                var k = sitsIn(w.Handle);
                if (k < 0 || k >= slotCount || _slots.ContainsValue(k)) continue;
                Assign(w.Handle, k);
                added.Add((w.Handle, k));
                fresh.Remove(w);
            }
        foreach (var w in fresh)
        {
            if (waits?.Invoke(w) == true) break;   // launch order: the later clients wait too
            var free = FirstFree(slotCount);
            if (free < 0)
            {
                // more windows than slots: the rest are not in use, numbered after the slots in launch order
                var used = _parked.Values.ToHashSet();
                var next = slotCount;
                foreach (var extra in fresh.SkipWhile(f => f.Handle != w.Handle))
                {
                    while (used.Contains(next)) next++;
                    _parked[extra.Handle] = next;
                    used.Add(next);
                }
                break;
            }
            Assign(w.Handle, free);
            added.Add((w.Handle, free));
        }
        _notInUse = _parked.OrderBy(kv => kv.Value).Select(kv => (kv.Key, kv.Value + 1)).ToList();
        return (added, removed);
    }

    private int FirstFree(int slotCount) => Enumerable.Range(0, slotCount).FirstOrDefault(s => !_slots.ContainsValue(s), -1);

    /// <summary>
    /// One step: windows in their first 30 s are placed (again), then nudged once. A window that keeps refusing to move
    /// is explained once (admin rights, display mode).
    /// </summary>
    public async Task StepAsync(SquadPlan plan, IStatusSink sink)
    {
        foreach (var (h, slot) in _slots.ToList())
        {
            // (the mapping may change while a nudge is awaited: skip windows that left meanwhile)
            if (!plan.CanPlace(h) || slot >= plan.Slots.Count || !_since.ContainsKey(h) || !WindowFinder.Exists(h)) continue;
            if (LeavesMaximized(h, plan.Slots[slot].Rect)) continue;
            if (_maximized.ContainsKey(h))
            {
                if (WindowPlacer.IsMinimized(h)) continue;
                Assign(h, slot);   // restored (or its slot moved): a short placing round puts it back, on top again if the slot says so
                _for[h] = RestoredTime;
            }
            var since = _since[h];
            var age = Clock() - since;
            var span = _for.GetValueOrDefault(h, SquadWatcher.ReapplyTime);
            if (age >= span || _gaveUp.Contains(h))
            {
                if (span >= SquadWatcher.ReapplyTime && !_gaveUp.Contains(h) && _nudged.Add(h)) await plan.NudgeAsync(h, slot);   // once, after loading settled
                continue;
            }
            var ok = plan.IsPlaced(h, slot);   // checked before this step's move: the last move had a moment to land
            if (ok)
            {
                _landed.Add(h);
                plan.Retitle(h, slot, _titled);
            }
            if (Holds(h, ok, age, span))
            {
                _gaveUp.Add(h);
                plan.DropOnTopIfTooBig(h, slot);   // never left on top at the game's big size (#help 2026-11-30)
                Refused?.Invoke(h, slot, _lastMiss[h]);
                continue;
            }
            plan.Place(h, slot);
            if (age.TotalSeconds < 3 || _explained.Contains(h)) continue;
            _misses[h] = ok ? 0 : _misses.GetValueOrDefault(h) + 1;
            // only a window that never moved (admin rights …): one the game resized is explained once by Refused
            if (_misses[h] >= 8 && WindowFinder.Exists(h) && WindowFinder.VisibleRectOf(h) == _before.GetValueOrDefault(h) && _explained.Add(h)) plan.ExplainNotPlaced(sink, h, slot, _before.GetValueOrDefault(h));
        }
    }

    /// <summary>
    /// True when the game has put the window back to the same other rect <see cref="HoldLimit"/> steps in a row, or the
    /// window was out of place <see cref="MissLimit"/> steps of this round (not counted in a new window's loading
    /// seconds): resizing it again would only make it flip between two sizes.
    /// </summary>
    private bool Holds(nint h, bool placed, TimeSpan age, TimeSpan span)
    {
        if (placed || (span >= SquadWatcher.ReapplyTime && age < LoadingGrace))
        {
            _held[h] = 0;
            _lastMiss.Remove(h);
            return false;
        }
        var now = WindowFinder.VisibleRectOf(h);
        _held[h] = _lastMiss.TryGetValue(h, out var last) && last == now ? _held.GetValueOrDefault(h) + 1 : 1;
        _lastMiss[h] = now;
        _missed[h] = _missed.GetValueOrDefault(h) + 1;   // not reset when a move lands for a moment: catches flipping too
        return _held[h] >= HoldLimit || _missed[h] >= MissLimit;
    }

    /// <summary>
    /// Places every window again – for 30 s after a pause or "Re-arrange", for <paramref name="span"/> after a swap (the
    /// windows have loaded long ago; a few seconds catch the game's own resize, longer only fights it). A window the user
    /// has maximised is left out of a swap's round, unless the swap moved it.
    /// </summary>
    public void Settle(TimeSpan? span = null)
    {
        foreach (var h in _slots.Keys.ToList())
        {
            if (span is not null && _maximized.ContainsKey(h)) continue;
            Assign(h, _slots[h]);
            if (span is { } s) _for[h] = s;
        }
    }

    /// <summary>True when every window in a slot is where the plan wants it, or WoWBoxer has stopped resizing it.</summary>
    public bool AllLanded(SquadPlan plan) =>
        _slots.All(kv => !plan.CanPlace(kv.Key) || kv.Value >= plan.Slots.Count || !WindowFinder.Exists(kv.Key) || _gaveUp.Contains(kv.Key)
            || plan.IsPlaced(kv.Key, kv.Value) || LeavesMaximized(kv.Key, plan.Slots[kv.Value].Rect));

    /// <summary>Squad reorder: the window in slot <paramref name="from"/> moves to <paramref name="to"/>, the ones between shift by one.</summary>
    public void Move(int from, int to, int slotCount)
    {
        var order = Enumerable.Range(0, slotCount).Select(WindowIn).ToList();
        var moving = order[from];
        order.RemoveAt(from);
        order.Insert(to, moving);
        Restore(order.Select((h, i) => (h, i)).Where(p => p.h != 0).ToDictionary(p => p.h, p => p.i));
    }

    /// <summary>Puts back a mapping (undo). Windows that closed meanwhile are skipped.</summary>
    public void Restore(IReadOnlyDictionary<nint, int> slots)
    {
        var keep = _slots.ToDictionary(kv => kv.Key, kv => kv.Value);
        _slots.Clear();
        foreach (var (h, slot) in slots)
            if (keep.ContainsKey(h) || _parked.ContainsKey(h))
            {
                _slots[h] = slot;
                if (_parked.Remove(h)) Assign(h, slot);
            }
        foreach (var (h, slot) in keep.Where(kv => !_slots.ContainsKey(kv.Key)))
        {
            Forget(h);
            _parked[h] = slot;   // still open (a closed one is dropped at the next Sync): not in use
        }
        _notInUse = _parked.OrderBy(kv => kv.Value).Select(kv => (kv.Key, kv.Value + 1)).ToList();
        _titled.Clear();   // titles follow the slot's name
    }

    private void Assign(nint h, int slot)
    {
        _slots[h] = slot;
        _since[h] = Clock();
        _first.TryAdd(h, _since[h]);
        _landed.Remove(h);
        _maximized.Remove(h);
        _before[h] = WindowFinder.VisibleRectOf(h);
        _misses[h] = 0;
        _nudged.Remove(h);
        _explained.Remove(h);
        _for.Remove(h);
        _lastMiss.Remove(h);
        _held.Remove(h);
        _missed.Remove(h);
        _gaveUp.Remove(h);
    }

    private void Forget(nint h)
    {
        _slots.Remove(h);
        _since.Remove(h);
        _first.Remove(h);
        _landed.Remove(h);
        _maximized.Remove(h);
        _before.Remove(h);
        _misses.Remove(h);
        _nudged.Remove(h);
        _explained.Remove(h);
        _for.Remove(h);
        _lastMiss.Remove(h);
        _held.Remove(h);
        _missed.Remove(h);
        _gaveUp.Remove(h);
        _titled.RemoveWhere(t => t.Item1 == h);
    }
}
