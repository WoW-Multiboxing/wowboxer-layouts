using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>
/// #help 2026-12-15 (ali_wil42, "Alt screen maximizes behind main screen"): he maximises a small on-top follower to see
/// it full screen, and WoWBoxer took it for a resize by the game and put it behind the main window.
/// </summary>
[Collection("Sandbox")]
public class MaximizedWindowTests
{
    private static readonly PixelRect Screen = new(0, 0, 3440, 1392);

    private readonly SquadPlan _plan;
    private readonly SlotKeeper _keeper;
    private readonly nint _alt;
    private readonly int _slot;
    private readonly List<int> _said = [];
    private DateTime _now = DateTime.UtcNow;

    public MaximizedWindowTests()
    {
        Sandbox.Start([new MonitorInfo(1, @"\\.\DISPLAY1", true, Screen, Screen)]);
        Sandbox.ClientRule = null;
        Sandbox.PendingClients.Clear();
        Sandbox.SetWindowCount(0);
        Sandbox.SetWindowCount(3);
        _plan = new SquadPlan(Presets.Create(PresetKind.Overlay, 3, Sandbox.Monitors), Sandbox.Monitors, rename: false);
        _keeper = new SlotKeeper { Clock = () => _now, MaximizedByUser = (_, slot) => _said.Add(slot) };
        _keeper.Sync(WindowFinder.FindGameWindows(), _plan.Slots.Count);
        _slot = Enumerable.Range(0, 3).First(i => _plan.Slots[i].Slot.Z == ZOrder.Top);
        _alt = _keeper.WindowIn(_slot);
    }

    private PixelRect Slot => _plan.Slots[_slot].Rect;
    private PixelRect Rect => WindowFinder.VisibleRectOf(_alt);

    private async Task Steps(int seconds, SquadPlan? plan = null)
    {
        for (var i = 0; i < seconds; i++)
        {
            await _keeper.StepAsync(plan ?? _plan, new QuietSink());
            _now += TimeSpan.FromSeconds(1);
        }
    }

    [Theory]
    [InlineData(40)]   // long after it was placed
    [InlineData(15)]   // still in its first 30 s, but past the loading seconds and already in its slot
    public async Task A_window_the_user_maximised_is_left_alone_and_goes_back_on_top_of_its_slot_when_restored(int after)
    {
        await Steps(after);
        Assert.Equal(Slot, Rect);
        Assert.True(WindowPlacer.IsTopmost(_alt));

        Sandbox.UserMaximizes(_alt, Screen);
        Assert.True(_keeper.LeavesMaximized(_alt, Slot));
        await Steps(40);
        Assert.Equal(Screen, Rect);
        Assert.True(WindowPlacer.IsTopmost(_alt));        // its z-order was not touched
        Assert.DoesNotContain(_alt, _keeper.GaveUp);
        Assert.True(_keeper.AllLanded(_plan));            // a swap of the others does not wait for it
        Assert.Equal([_slot], _said);                     // said once

        Sandbox.UserRestores(_alt);
        Sandbox.GameResizes(_alt, new PixelRect(50, 50, 900, 700));   // Windows may restore it anywhere
        Assert.False(_keeper.LeavesMaximized(_alt, Slot));
        Assert.True(_keeper.IsSettling(_alt));            // the next step runs at once, also in the reduced tray
        await Steps(2);
        Assert.Equal(Slot, Rect);
        Assert.True(WindowPlacer.IsTopmost(_alt));

        Sandbox.UserMaximizes(_alt, Screen);              // and again, at once
        await Steps(3);
        Assert.Equal(Screen, Rect);
    }

    [Fact]
    public async Task A_client_that_maximises_itself_while_loading_is_still_put_in_its_slot()
    {
        Sandbox.UserMaximizes(_alt, Screen);              // before it was ever in its slot
        Assert.False(_keeper.LeavesMaximized(_alt, Slot));
        await Steps(3);
        Assert.Equal(Slot, Rect);
        Sandbox.UserMaximizes(_alt, Screen);              // in its loading seconds
        await Steps(3);
        Assert.Equal(Slot, Rect);
        Assert.Empty(_said);
    }

    [Fact]
    public async Task A_resize_by_the_game_is_not_a_maximised_window()
    {
        await Steps(40);
        Sandbox.GameResizes(_alt, Screen);                // full size, not maximised
        Assert.False(_keeper.LeavesMaximized(_alt, Slot));
        Assert.True(OnTopRule.TooBig(ZOrder.Top, Rect, Slot));   // the guard of 0.7.3 keeps working
        Assert.Empty(_said);
    }

    [Fact]
    public async Task A_swap_of_the_others_leaves_it_alone_a_swap_that_moves_it_restores_it()
    {
        await Steps(40);
        Sandbox.UserMaximizes(_alt, Screen);
        Assert.True(_keeper.LeavesMaximized(_alt, Slot));
        _keeper.Settle(TimeSpan.FromSeconds(5));          // what a swap does
        await Steps(6);
        Assert.Equal(Screen, Rect);

        var main = WindowSwap.MainSlots(_plan.Profile)[0];
        var swapped = new SquadPlan(WindowSwap.Apply(_plan.Profile, WindowSwap.ToMain(WindowSwap.Home(3), _slot, main)), Sandbox.Monitors, rename: false);
        Assert.False(_keeper.LeavesMaximized(_alt, swapped.Slots[_slot].Rect));
        _keeper.Settle(TimeSpan.FromSeconds(5));
        await Steps(2, swapped);
        Assert.Equal(swapped.Slots[_slot].Rect, Rect);
    }

    [Fact]
    public async Task Start_puts_every_window_in_its_slot_also_a_maximised_one()
    {
        await Steps(40);
        Sandbox.UserMaximizes(_alt, Screen);
        Assert.True(_keeper.LeavesMaximized(_alt, Slot));
        _keeper.Settle();
        await Steps(2);
        Assert.Equal(Slot, Rect);
    }

    [Fact]
    public async Task Minimised_from_maximised_is_not_restored_yet()
    {
        await Steps(40);
        Sandbox.UserMaximizes(_alt, Screen);
        Assert.True(_keeper.LeavesMaximized(_alt, Slot));
        WindowPlacer.Park(_alt, 0, minimize: true);
        Assert.False(_keeper.LeavesMaximized(_alt, Slot));
        await Steps(3);
        Assert.True(WindowPlacer.IsMinimized(_alt));
    }

    /// <summary>The same report: Forever keeps 611 px for a 585 px slot. One note, no "did not move into place" on top of it.</summary>
    [Fact]
    public async Task A_client_with_a_smallest_width_is_given_up_on_quietly()
    {
        var narrow = Slot.Width + 26;
        Sandbox.ClientRule = r => r.Width >= narrow ? r : r with { Width = narrow };
        var refused = 0;
        _keeper.Refused = (h, _, _) => refused += h == _alt ? 1 : 0;
        var sink = new QuietSink();
        for (var i = 0; i < 40; i++)
        {
            await _keeper.StepAsync(_plan, sink);
            _now += TimeSpan.FromSeconds(1);
        }
        Assert.Equal(1, refused);
        Assert.Equal(0, sink.Warnings);
        Assert.True(WindowPlacer.IsTopmost(_alt));        // a little too wide is still on top
    }

    private sealed class QuietSink : IStatusSink
    {
        public int Warnings { get; private set; }
        public void Report(StatusLevel level, string message) { if (level == StatusLevel.Warn) Warnings++; }
    }
}
