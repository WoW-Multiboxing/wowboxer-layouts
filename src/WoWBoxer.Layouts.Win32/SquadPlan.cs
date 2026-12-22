using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32;

/// <summary>A profile resolved to pixels on the current monitors, plus the placement steps every flow shares.</summary>
public sealed class SquadPlan
{
    public LayoutProfile Profile { get; }
    public IReadOnlyList<MonitorInfo> Monitors { get; }
    public IReadOnlyList<PlacedSlot> Slots { get; }
    /// <summary>Only this game's windows are placed (from the layout).</summary>
    public WowGame Game => Profile.GameOrDefault;
    public bool ToolIsAdmin { get; } = ProcessInfo.CurrentElevation() == Elevation.Elevated;
    /// <summary>Retitle placed windows "WoW - Name" for slots that have a name.</summary>
    public bool Rename { get; }

    private readonly Func<nint, bool>? _handsOff;

    /// <summary>
    /// False for a window this plan must not move although it holds a slot (one that something else places, such as an
    /// Offhand workspace). It keeps its slot; placing, the slot keeper and the Diagnose test move skip it.
    /// </summary>
    public bool CanPlace(nint window) => _handsOff?.Invoke(window) != true;

    public SquadPlan(LayoutProfile profile, IReadOnlyList<MonitorInfo> monitors, bool rename, Func<nint, bool>? handsOff = null)
    {
        Profile = profile;
        Monitors = monitors;
        Slots = LayoutEngine.Resolve(profile, monitors);
        Rename = rename;
        _handsOff = handsOff;
    }

    public static SquadPlan ForCurrentMonitors(LayoutProfile profile, bool rename)
    {
        var monitors = MonitorReader.GetMonitors();
        if (monitors.Count == 0) throw new InvalidOperationException("Windows reports no monitors.");
        return new SquadPlan(profile, monitors, rename);
    }

    /// <summary>The Team Screen's monitor layout when the main window spans two monitors (null otherwise).</summary>
    public Topology? Topology => Core.Topology.For(Profile, Slots, Monitors);

    /// <summary>
    /// Writes (or, without a spanning main, removes) the WoWBoxerTopology data add-on in every installed client and
    /// reports it when something changed. Files only; nothing is sent to the game.
    /// </summary>
    public TopologyResult SyncTopology(IStatusSink? sink, IEnumerable<string>? installs = null)
    {
        var topology = Topology;
        var result = TopologyAddon.Sync(topology, installs);
        if (sink is not null && result.Changed)
            sink.Report(result.Failed.Count > 0 ? StatusLevel.Warn : StatusLevel.Ok, TopologyAddon.Describe(result, topology));
        return result;
    }

    public void Describe(IStatusSink sink)
    {
        foreach (var m in Monitors)
            sink.Report(StatusLevel.Title, $"Monitor {m.Index}{(m.IsPrimary ? " (primary)" : "")}  {m.DeviceName}  screen {m.Bounds}  work area {m.WorkArea}  scale {m.ScalePercent} %");
        sink.Info($"Layout \"{Profile.Name}\"  min aspect {Profile.Options.MinAspect}  borderless {Profile.Options.Borderless}  taskbar area {Profile.Options.UseTaskbarArea}");
        foreach (var s in Slots)
        {
            var z = s.Slot.Z == ZOrder.Top ? "  on top" : "";
            var fallback = s.MonitorFallback ? $"  (monitor {s.Slot.Monitor} not found - using primary)" : "";
            sink.Info($"{s.Slot.N}. {s.Slot.Label,-10} -> {s.Rect}  monitor {s.Monitor.Index}{z}{fallback}");
        }
    }

    /// <summary>The user released "on top" (tray): no window is put on top by this plan.</summary>
    public bool NoOnTop { get; init; }

    public PlaceResult Place(nint h, int slot) =>
        WindowPlacer.Place(h, Slots[slot].Rect, Profile.Options.Borderless, NoOnTop && Slots[slot].Slot.Z == ZOrder.Top ? ZOrder.Normal : Slots[slot].Slot.Z);

    /// <summary>
    /// Takes the window off "on top" when its slot wants it on top but the window is much larger than the slot (the game
    /// resized it). True if it was on top. Never activates it; the app also puts it behind the main window.
    /// </summary>
    public bool DropOnTopIfTooBig(nint h, int slot) =>
        OnTopRule.TooBig(Slots[slot].Slot.Z, WindowFinder.VisibleRectOf(h), Slots[slot].Rect) && WindowPlacer.IsTopmost(h) && WindowPlacer.ApplyZOrder(h, ZOrder.Normal);

    public bool IsPlaced(nint h, int slot) => WindowPlacer.IsAt(h, Slots[slot].Rect);

    /// <summary>The optional 2 px nudge; afterwards the window is put back to its exact size if the restore got lost.</summary>
    public async Task NudgeAsync(nint h, int slot)
    {
        if (!Profile.Options.ResizeNudge) return;
        await WindowPlacer.NudgeAsync(h, Slots[slot].Rect);
        await Task.Delay(400);
        if (!IsPlaced(h, slot)) Place(h, slot);
    }

    /// <summary>
    /// The app's title per slot (index → title, null = leave the game's own). Set: it wins over <see cref="Rename"/>, and a
    /// window is titled again whenever its wanted title changes; the window's own title is kept (<see cref="WindowTitles"/>).
    /// </summary>
    public Func<int, string?>? TitleFor { get; init; }

    /// <summary>Retitles a placed window ("WoW - Paladin", or the app's <see cref="TitleFor"/>).</summary>
    public void Retitle(nint h, int slot, HashSet<(nint, int)> done)
    {
        if (TitleFor is { } titleFor)
        {
            if (titleFor(slot) is { Length: > 0 } title) WindowTitles.Apply(h, title);
            return;
        }
        if (!Rename || Slots[slot].Slot.Name is not { Length: > 0 } name || !done.Add((h, slot))) return;
        WindowPlacer.SetTitle(h, "WoW - " + name);
    }

    /// <summary>Explains why a window did not move. No auto-elevation: we tell the user what to do.</summary>
    public void ExplainNotPlaced(IStatusSink sink, nint h, int slot, PixelRect before)
    {
        var now = WindowFinder.VisibleRectOf(h);
        var elevation = ProcessInfo.ElevationOf(WindowFinder.PidOf(h));
        sink.Warn($"{Slots[slot].Slot.Label} window did not move into place.");
        sink.Detail($"   wanted {Slots[slot].Rect}   is {now}   was {before}   game elevated: {elevation}   this tool admin: {ToolIsAdmin}");
        if (elevation != Elevation.Normal && !ToolIsAdmin)
        {
            sink.Warn("WoW seems to run as administrator, so Windows does not let us move it.");
            sink.Warn("Fix: close WoW and Battle.net, then start Battle.net normally (not \"Run as administrator\";");
            sink.Warn("also check Battle.net.exe > Properties > Compatibility). Then start the games again.");
        }
        else if (now != before)
            sink.Warn("The window moved, but the game changed its size again. In WoW set Display Mode = Windowed.");
        else
            sink.Warn("Run Diagnose with the games open and send the report.");
    }
}
