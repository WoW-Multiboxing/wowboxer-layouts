using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>
/// From Iceskull7's PR #21: a window is only moved while its handle still belongs to the process it was listed for, and
/// a plan can leave a window that holds a slot alone (<see cref="SquadPlan.CanPlace"/>).
/// </summary>
[Collection("Sandbox")]
public class WindowIdentityTests
{
    private static readonly PixelRect Screen = new(0, 0, 2560, 1392);

    private static void Start(int clients)
    {
        Sandbox.Start([new MonitorInfo(1, @"\\.\DISPLAY1", true, Screen, Screen)]);
        Sandbox.ClientRule = null;
        Sandbox.SetWindowCount(0);
        Sandbox.SetWindowCount(clients);
    }

    [Fact]
    public void Windows_are_listed_oldest_process_first_with_their_start_time()
    {
        Start(3);
        var windows = WindowFinder.FindGameWindows();
        Assert.Equal(3, windows.Count);
        Assert.All(windows, w => Assert.NotNull(w.ProcessStartedUtc));
        Assert.Equal(windows.OrderBy(w => w.ProcessStartedUtc).Select(w => w.Handle), windows.Select(w => w.Handle));
        Assert.All(windows, w => Assert.True(WindowFinder.StillOwnedBy(w)));
    }

    [Fact]
    public void A_reused_handle_of_a_new_process_is_not_the_window_that_was_listed()
    {
        Start(2);
        var old = WindowFinder.FindGameWindows().Last();
        Sandbox.SetWindowCount(1);   // that client closes ...
        Assert.False(WindowFinder.StillOwnedBy(old));
        Sandbox.SetWindowCount(2);   // ... and a new one gets the same handle
        var now = WindowFinder.FindGameWindows().Single(w => w.Handle == old.Handle);
        Assert.NotEqual(old.ProcessStartedUtc, now.ProcessStartedUtc);
        Assert.False(WindowFinder.StillOwnedBy(old));
        Assert.True(WindowFinder.StillOwnedBy(now));
    }

    [Fact]
    public async Task A_window_the_plan_must_not_move_keeps_its_slot_and_is_left_where_it_is()
    {
        Start(3);
        var windows = WindowFinder.FindGameWindows();
        var hands = windows[0].Handle;
        var before = WindowFinder.VisibleRectOf(hands);
        var profile = Presets.Create(PresetKind.Side, 3, Sandbox.Monitors);
        var plan = new SquadPlan(profile, Sandbox.Monitors, rename: false, handsOff: h => h == hands);
        Assert.False(plan.CanPlace(hands));
        Assert.True(plan.CanPlace(windows[1].Handle));

        var keeper = new SlotKeeper();
        keeper.Sync(windows, plan.Slots.Count);
        for (var step = 0; step < 5; step++) await keeper.StepAsync(plan, new QuietSink());
        Assert.Equal(before, WindowFinder.VisibleRectOf(hands));   // never moved
        Assert.True(keeper.Slots.ContainsKey(hands));              // but it keeps its slot
        Assert.True(keeper.AllLanded(plan));                       // and does not hold up a swap

        var placements = windows.Select((w, i) => (w, i)).ToList();
        await Arranger.ArrangeAsync(plan, placements, new QuietSink());
        Assert.Equal(before, WindowFinder.VisibleRectOf(hands));
        Assert.True(plan.IsPlaced(windows[1].Handle, 1));
        Assert.True(plan.IsPlaced(windows[2].Handle, 2));
    }

    [Fact]
    public void Without_a_rule_every_window_can_be_placed()
    {
        Start(1);
        var plan = new SquadPlan(Presets.Create(PresetKind.Side, 3, Sandbox.Monitors), Sandbox.Monitors, rename: false);
        Assert.True(plan.CanPlace(WindowFinder.FindGameWindows()[0].Handle));
    }

    private sealed class QuietSink : IStatusSink
    {
        public void Report(StatusLevel level, string message) { }
    }
}
