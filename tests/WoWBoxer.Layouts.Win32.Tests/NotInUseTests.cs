using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>
/// #help 2026-12-02 (owner, testing beta.4): with Overlays and 3 clients, lowering the client count to 1 left both
/// followers floating on top of the main; with 2, the third stayed on top of another window. Clients without a slot are
/// "not in use": never on top, behind the main (or minimised), and they get their slot back in number order.
/// Simulates the app's loop with the sandbox: Sync → park the ones not in use → keeper step (places) → z-order guard.
/// </summary>
[Collection("Sandbox")]
public class NotInUseTests
{
    private static readonly PixelRect Screen = new(0, 0, 2560, 1392);

    public static TheoryData<PresetKind, int> Cases()
    {
        var data = new TheoryData<PresetKind, int>();
        foreach (var kind in new[] { PresetKind.Overlay, PresetKind.Side, PresetKind.Custom })
            for (var n = 1; n <= Presets.MaxClients; n++) data.Add(kind, n);
        return data;
    }

    /// <summary>The layout for <paramref name="clients"/>; Custom = Overlays made by hand with every follower on top.</summary>
    private static LayoutProfile Layout(PresetKind kind, int clients)
    {
        if (kind != PresetKind.Custom) return Presets.Create(kind, clients, Sandbox.Monitors);
        var p = Presets.Create(PresetKind.Overlay, clients, Sandbox.Monitors);
        return p with { Preset = PresetKind.Custom, Slots = p.Slots.Select((s, i) => i == 0 ? s : s with { Z = ZOrder.Top }).ToList() };
    }

    private sealed class App
    {
        public readonly SlotKeeper Keeper = new();
        public readonly List<nint> Clients;   // client 1, 2, 3 … (launch order)
        public SquadPlan Plan = null!;
        public bool Minimize;
        public ZOrderGuard Guard = null!;

        public App(int clients)
        {
            Sandbox.Start([new MonitorInfo(1, @"\\.\DISPLAY1", true, Screen, Screen)]);
            Sandbox.ClientRule = null;
            Sandbox.PendingClients.Clear();
            Sandbox.SetWindowCount(0);
            Sandbox.SetWindowCount(clients);
            Clients = WindowFinder.FindGameWindows().OrderBy(w => w.ProcessStartedUtc).Select(w => w.Handle).ToList();
            Guard = new ZOrderGuard(Wanted) { MustNotBeOnTop = Keeper.IsNotInUse };
        }

        private IReadOnlyList<(nint, ZOrder)> Wanted() =>
            Keeper.Slots.Where(kv => kv.Value < Plan.Slots.Count).Select(kv => (kv.Key, Plan.Slots[kv.Value].Slot.Z))
                .Concat(Keeper.NotInUse.Select(n => (n.Window, ZOrder.Normal))).ToList();

        /// <summary>The client count (or layout) changes to <paramref name="layout"/>, then a few seconds pass.</summary>
        public async Task UseAsync(LayoutProfile layout)
        {
            Plan = new SquadPlan(layout, Sandbox.Monitors, rename: false);
            Keeper.Sync(WindowFinder.FindGameWindows().OrderBy(w => w.ProcessStartedUtc).ToList(), Plan.Slots.Count);
            var main = Keeper.WindowIn(0);
            foreach (var (h, _) in Keeper.NotInUse) WindowPlacer.Park(h, main, Minimize);
            for (var i = 0; i < 3; i++) await Keeper.StepAsync(Plan, new QuietSink());
            Guard.Reassert();
        }

        public int NumberOf(nint h) => Clients.IndexOf(h) + 1;
    }

    private static void AssertState(App app, int slots)
    {
        var n = app.Clients.Count;
        var used = Math.Min(slots, n);
        // the lowest numbers have the slots, client k in window k
        for (var k = 1; k <= used; k++)
        {
            var h = app.Clients[k - 1];
            Assert.Equal(k - 1, app.Keeper.Slots[h]);
            Assert.Equal(app.Plan.Slots[k - 1].Rect, WindowFinder.VisibleRectOf(h));
            Assert.Equal(app.Plan.Slots[k - 1].Slot.Z == ZOrder.Top, WindowPlacer.IsTopmost(h));
            Assert.False(WindowPlacer.IsMinimized(h));
        }
        // the rest are not in use, with their own number, and never on top
        Assert.Equal(Enumerable.Range(used + 1, n - used), app.Keeper.NotInUse.Select(x => x.Number));
        foreach (var (h, number) in app.Keeper.NotInUse)
        {
            Assert.Equal(number, app.NumberOf(h));
            Assert.False(app.Keeper.Slots.ContainsKey(h));
            Assert.False(WindowPlacer.IsTopmost(h));
            Assert.Equal(app.Minimize, WindowPlacer.IsMinimized(h));
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Lowering_and_raising_the_client_count_never_leaves_a_client_without_a_slot_on_top(PresetKind kind, int clients)
    {
        var app = new App(clients);
        var counts = Enumerable.Range(1, clients).Reverse().Concat(Enumerable.Range(2, Math.Max(0, clients - 1))).Prepend(clients);
        foreach (var count in counts)   // n, n-1 … 1, 2 … n
        {
            await app.UseAsync(Layout(kind, count));
            AssertState(app, count);
        }
        Assert.Empty(app.Keeper.NotInUse);
    }

    [Fact]
    public async Task Overlays_3_to_1_to_2_to_3_minimised()
    {
        var app = new App(3) { Minimize = true };
        foreach (var count in new[] { 3, 1, 2, 3 })
        {
            await app.UseAsync(Layout(PresetKind.Overlay, count));
            AssertState(app, count);
        }
    }

    [Fact]
    public async Task Something_else_putting_a_client_not_in_use_on_top_is_undone_by_the_guard()
    {
        var app = new App(3);
        await app.UseAsync(Layout(PresetKind.Overlay, 3));
        await app.UseAsync(Layout(PresetKind.Overlay, 1));
        var third = app.Clients[2];
        for (var i = 0; i < ZOrderGuard.FightLimit + 2; i++)   // never given up: a safety correction, not a fight
        {
            await Task.Delay(420);                          // the guard lets its own last change land for 400 ms
            WindowPlacer.ApplyZOrder(third, ZOrder.Top);   // another tool pins it
            app.Guard.Reassert();
            Assert.False(WindowPlacer.IsTopmost(third));
        }
        await app.Keeper.StepAsync(app.Plan, new QuietSink());   // the slot keeper never places it
        Assert.False(WindowPlacer.IsTopmost(third));
    }

    [Fact]
    public async Task A_client_started_while_others_are_not_in_use_queues_behind_them()
    {
        var app = new App(3);
        await app.UseAsync(Layout(PresetKind.Overlay, 3));
        await app.UseAsync(Layout(PresetKind.Overlay, 1));
        var fourth = Sandbox.AddWindow(DateTime.UtcNow);
        app.Clients.Add(fourth);
        await app.UseAsync(Layout(PresetKind.Overlay, 1));
        Assert.Equal([2, 3, 4], app.Keeper.NotInUse.Select(n => n.Number));
        Assert.False(WindowPlacer.IsTopmost(fourth));

        await app.UseAsync(Layout(PresetKind.Overlay, 3));   // 2 and 3 first, in number order
        AssertState(app, 3);
        await app.UseAsync(Layout(PresetKind.Overlay, 4));
        AssertState(app, 4);
    }

    private sealed class QuietSink : IStatusSink
    {
        public void Report(StatusLevel level, string message) { }
    }
}
