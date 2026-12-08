using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>
/// #help 2026-12-08 (HammerManC, "Issue when I try to create layout with screens on top of main screen"): 5 clients, a
/// custom layout with 4 small windows on top of the main. The clients went "Awaiting" and could not be moved. Cause:
/// a WoW window smaller than 300×200 was not counted as a game window, so a client placed in a small slot vanished from
/// the squad. The editor allows slots down to <see cref="SlotEditing.MinSlotSize"/> px.
/// </summary>
[Collection("Sandbox")]
public class SmallSlotTests
{
    private static readonly PixelRect Screen = new(0, 0, 2560, 1392);

    /// <summary>The main over the whole screen and 4 small followers on top of it, each <paramref name="w"/> × <paramref name="h"/> %.</summary>
    private static LayoutProfile FourOnTop(double w, double h)
    {
        var p = Presets.Create(PresetKind.Overlay, 5, Sandbox.Monitors);
        var slots = p.Slots.Select((s, i) => i == 0
            ? s with { X = 0, Y = 0, W = 100, H = 100, Z = ZOrder.Normal }
            : s with { X = 100 - w, Y = (i - 1) * h, W = w, H = h, Z = ZOrder.Top }).ToList();
        return p with { Preset = PresetKind.Custom, Slots = slots };
    }

    [Theory]
    [InlineData(8, 14)]     // 205 × 195 px: below the old 200 px height
    [InlineData(6.25, 12)]  // 160 px wide: the editor's smallest slot
    public void Clients_in_small_slots_on_top_of_the_main_stay_in_the_squad(double w, double h)
    {
        Sandbox.Start([new MonitorInfo(1, @"\\.\DISPLAY1", true, Screen, Screen)]);
        Sandbox.ClientRule = null;
        Sandbox.PendingClients.Clear();
        Sandbox.SetWindowCount(0);
        Sandbox.SetWindowCount(5);
        var plan = new SquadPlan(FourOnTop(w, h), Sandbox.Monitors, rename: false);
        var keeper = new SlotKeeper();
        keeper.Sync(WindowFinder.FindGameWindows(), plan.Slots.Count);
        Assert.Equal(5, keeper.Slots.Count);

        foreach (var (handle, slot) in keeper.Slots.ToList()) plan.Place(handle, slot);
        var (_, removed) = keeper.Sync(WindowFinder.FindGameWindows(), plan.Slots.Count);   // the next second's scan

        Assert.Empty(removed);
        Assert.Equal(5, WindowFinder.FindGameWindows().Count);
        Assert.Equal(5, keeper.Slots.Count);
        foreach (var (handle, slot) in keeper.Slots) Assert.True(plan.IsPlaced(handle, slot));
    }

    [Fact]
    public void The_smallest_slot_the_editor_allows_is_still_a_game_window()
    {
        // narrowest shape 5:4 (the widest any layout may ask for) on a 160 px wide slot, with title bar
        var slot = LayoutEngine.Resolve(new LayoutSlot { X = 0, Y = 0, W = 100, H = 100 },
            new PixelRect(0, 0, SlotEditing.MinSlotSize, SlotEditing.MinSlotSize), new LayoutOptions { MinAspect = 1.25 });
        Assert.True(WindowFinder.IsGameSize(slot), $"{slot.Width}×{slot.Height}");
        Assert.False(WindowFinder.IsGameSize(new PixelRect(0, 0, 90, 60)));   // a small tool window of the game is not
    }
}
