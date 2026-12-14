using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>
/// #help 2026-11-30 (Rosenthau, "Window resize bugging out"): with the Overlays (picture in picture) layout the windows
/// kept resizing for 30–45 s on every start, and about half the time the small always-on-top window ended at full size
/// – only Alt+F4 helped. A simulated client that snaps back to its own window size.
/// </summary>
[Collection("Sandbox")]
public class PictureInPictureTests
{
    private static readonly PixelRect Screen = new(0, 0, 2560, 1392);

    private static (SquadPlan Plan, SlotKeeper Keeper, List<nint> Windows) Squad()
    {
        Sandbox.Start([new MonitorInfo(1, @"\\.\DISPLAY1", true, Screen, Screen)]);
        Sandbox.ClientRule = null;
        Sandbox.PendingClients.Clear();
        Sandbox.SetWindowCount(0);
        Sandbox.SetWindowCount(3);
        var profile = Presets.Create(PresetKind.Overlay, 3, Sandbox.Monitors);
        var plan = new SquadPlan(profile, Sandbox.Monitors, rename: false);
        var keeper = new SlotKeeper();
        var windows = WindowFinder.FindGameWindows();
        keeper.Sync(windows, plan.Slots.Count);
        return (plan, keeper, windows.Select(w => w.Handle).ToList());
    }

    [Fact]
    public void A_window_larger_than_its_on_top_slot_is_not_put_on_top_until_it_has_its_size()
    {
        var (plan, _, windows) = Squad();
        var follower = Enumerable.Range(0, plan.Slots.Count).First(i => plan.Slots[i].Slot.Z == ZOrder.Top);
        Sandbox.GameResizes(windows[follower], Screen);   // the game opened it at full size
        Sandbox.ClientRule = _ => Screen;                // and keeps it there

        plan.Place(windows[follower], follower);
        Assert.False(WindowPlacer.IsTopmost(windows[follower]));   // full size: never on top

        Sandbox.ClientRule = null;                       // now it takes its slot's size
        plan.Place(windows[follower], follower);
        plan.Place(windows[follower], follower);
        Assert.True(WindowPlacer.IsTopmost(windows[follower]));
        Assert.Equal(plan.Slots[follower].Rect, WindowFinder.VisibleRectOf(windows[follower]));
    }

    [Fact]
    public async Task A_client_that_flips_between_its_own_size_and_the_slot_is_left_alone_after_a_few_tries()
    {
        var (plan, _, windows) = Squad();
        var now = DateTime.UtcNow;
        var keeper = new SlotKeeper { Clock = () => now };
        keeper.Sync(WindowFinder.FindGameWindows(), plan.Slots.Count);
        var flip = 0;
        var big = new PixelRect(0, 0, 1920, 1080);
        // every other move lands, then the game snaps back (so "the same size 3 times in a row" never happens)
        Sandbox.ClientRule = r => ++flip % 2 == 0 ? big : r;
        var refused = new List<(nint, int, PixelRect)>();
        keeper.Refused = (h, slot, r) => refused.Add((h, slot, r));

        for (var step = 0; step < 30; step++)   // one step a second, as the app does
        {
            foreach (var h in windows) if (step % 2 == 1) Sandbox.GameResizes(h, big);   // the game's own resize between steps
            await keeper.StepAsync(plan, new QuietSink());
            now += TimeSpan.FromSeconds(1);
        }

        Assert.NotEmpty(refused);                                    // it gave up …
        Assert.All(refused, r => Assert.Contains(r.Item1, keeper.GaveUp));
        Assert.True(keeper.AllLanded(plan));                         // … so nothing waits on it
        foreach (var (h, slot, _) in refused)
            if (plan.Slots[slot].Slot.Z == ZOrder.Top && !OnTopRule.Fits(WindowFinder.VisibleRectOf(h), plan.Slots[slot].Rect))
                Assert.False(WindowPlacer.IsTopmost(h));             // and a too-big one is not left on top
    }

    [Fact]
    public void Launch_order_the_first_started_client_gets_the_main_slot_even_when_a_later_one_loads_faster()
    {
        var (plan, _, _) = Squad();
        Sandbox.SetWindowCount(0);
        var keeper = new SlotKeeper();
        var t0 = DateTime.UtcNow.AddSeconds(-20);
        Sandbox.PendingClients.Add((1, Sandbox.GameExe, t0));            // the main's client: still loading, no window
        var second = Sandbox.AddWindow(t0.AddSeconds(3));                // the second client's window is there first
        bool Waits(WindowInfo w) => LaunchOrder.MustWait(w.ProcessStartedUtc, Sandbox.PendingClients.Select(p => p.Started), DateTime.UtcNow);

        keeper.Sync(WindowFinder.FindGameWindows(), plan.Slots.Count, waits: Waits);
        Assert.Empty(keeper.Slots);                                      // it waits for the first one

        Sandbox.PendingClients.Clear();
        var first = Sandbox.AddWindow(t0);                               // the main's window appears
        keeper.Sync(WindowFinder.FindGameWindows().OrderBy(w => w.ProcessStartedUtc).ToList(), plan.Slots.Count, waits: Waits);
        Assert.Equal(0, keeper.Slots[first]);
        Assert.Equal(1, keeper.Slots[second]);
    }

    [Fact]
    public void A_remembered_client_gets_its_slot_back_after_a_restart_of_WoWBoxer()
    {
        var (plan, _, windows) = Squad();
        var keeper = new SlotKeeper();                                    // a fresh WoWBoxer
        var all = WindowFinder.FindGameWindows();
        var main = all[2];                                               // the user had dragged the third client to the top
        keeper.Sync(all, plan.Slots.Count, remembered: w => w.Handle == main.Handle ? 0 : w.Handle == windows[0] ? 2 : -1);
        Assert.Equal(0, keeper.Slots[main.Handle]);
        Assert.Equal(2, keeper.Slots[windows[0]]);
        Assert.Equal(1, keeper.Slots[windows[1]]);
    }

    private sealed class QuietSink : IStatusSink
    {
        public void Report(StatusLevel level, string message) { }
    }
}
