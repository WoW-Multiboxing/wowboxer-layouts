using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>#help 2026-11-30 (Rosenthau): an on-top follower ended at full size and covered everything.</summary>
public class OnTopRuleTests
{
    private static readonly PixelRect Slot = new(1690, 0, 870, 696);

    [Fact]
    public void A_window_that_fits_its_slot_stays_on_top()
    {
        Assert.Equal(ZOrder.Top, OnTopRule.Effective(ZOrder.Top, Slot, Slot));
        Assert.Equal(ZOrder.Top, OnTopRule.Effective(ZOrder.Top, Slot with { Width = 928 }, Slot));   // a client keeping 4:3: still floats
        Assert.Equal(ZOrder.Top, OnTopRule.Effective(ZOrder.Top, new PixelRect(0, 0, 640, 480), Slot));   // smaller, elsewhere: fine
    }

    [Fact]
    public void A_window_larger_than_its_slot_is_never_on_top()
    {
        var full = new PixelRect(0, 0, 2560, 1392);
        Assert.Equal(ZOrder.Normal, OnTopRule.Effective(ZOrder.Top, full, Slot));
        Assert.True(OnTopRule.TooBig(ZOrder.Top, full, Slot));
        Assert.Equal(ZOrder.Normal, OnTopRule.Effective(ZOrder.Top, Slot with { Height = 1392 }, Slot));
    }

    [Fact]
    public void Released_takes_every_window_off_top_and_other_slots_keep_their_order()
    {
        Assert.Equal(ZOrder.Normal, OnTopRule.Effective(ZOrder.Top, Slot, Slot, released: true));
        Assert.Equal(ZOrder.Bottom, OnTopRule.Effective(ZOrder.Bottom, new PixelRect(0, 0, 2560, 1392), Slot));
        Assert.Equal(ZOrder.Normal, OnTopRule.Effective(ZOrder.Normal, new PixelRect(0, 0, 2560, 1392), Slot));
        Assert.False(OnTopRule.TooBig(ZOrder.Bottom, new PixelRect(0, 0, 2560, 1392), Slot));
    }

    [Fact]
    public void Launch_order_a_new_window_waits_only_for_an_earlier_client_without_a_window()
    {
        var now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var first = now.AddSeconds(-20);
        var second = now.AddSeconds(-15);
        Assert.True(LaunchOrder.MustWait(second, [first], now));     // the main's client still loading: wait
        Assert.False(LaunchOrder.MustWait(first, [second], now));    // a later one loading: go
        Assert.False(LaunchOrder.MustWait(second, [], now));
        Assert.False(LaunchOrder.MustWait(null, [first], now));      // start unknown: never waits
        Assert.False(LaunchOrder.MustWait(second, [now - LaunchOrder.WaitLimit - TimeSpan.FromSeconds(1)], now));   // never waits for ever
    }

    [Fact]
    public void The_keeps_size_text_says_why_and_that_a_too_big_window_is_not_on_top()
    {
        var full = new PixelRect(0, 0, 2560, 1392);
        var text = ClientSizeText.KeepsSize(2, Slot, full, WowGame.Forever, onTop: true);
        Assert.Contains("2560×1392 instead of 870×696", text);
        Assert.Contains("not kept on top", text);
        Assert.Contains("own window size", text);
        Assert.DoesNotContain("on top", ClientSizeText.KeepsSize(2, Slot, Slot with { Width = 928 }, WowGame.Forever, onTop: true).Replace("Window", ""));
        Assert.Contains("Re-arrange", ClientSizeText.TooBigForOnTop(2, Slot, full));
    }
}
