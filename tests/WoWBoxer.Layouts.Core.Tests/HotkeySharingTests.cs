namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>Swap hotkeys between WoWBoxer installs (owner, 2026-11-30): who holds a refused hotkey, and the Dev build's own defaults.</summary>
public class HotkeySharingTests
{
    private const HotkeyModifiers Cas = HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift;
    private static readonly Hotkey Next = new(Cas, Hotkeys.VkRight);

    [Fact]
    public void A_hotkey_listed_by_another_wowboxer_names_it_and_offers_take_over()
    {
        var dev = new HotkeyHolder(4242, "WoWBoxer Dev", 0x1234, ["Ctrl+Alt+Shift+Right", "Ctrl+Alt+Shift+Left"]);
        var c = HotkeySharing.OwnerOf(Next, [dev], []);
        Assert.Same(dev, c.Holder);
        Assert.True(c.IsWoWBoxer);
        Assert.Equal("Used by WoWBoxer Dev (running) – close it or turn its swap or layout hotkeys off, or press Take over", c.Text);
    }

    [Fact]
    public void An_older_wowboxer_that_lists_nothing_is_the_likely_owner()
    {
        var empty = new HotkeyHolder(4242, "WoWBoxer Dev", 0x1234, []);   // listed, holds nothing
        var c = HotkeySharing.OwnerOf(Next, [empty], ["WoWBoxer 0.7.3-beta.2"]);
        Assert.Null(c.Holder);
        Assert.Equal("Probably used by WoWBoxer 0.7.3-beta.2 (running) – close it or turn its swap or layout hotkeys off", c.Text);
    }

    [Fact]
    public void Only_without_any_other_wowboxer_is_it_another_program()
    {
        var c = HotkeySharing.OwnerOf(Next, [new HotkeyHolder(1, "WoWBoxer", 1, ["Ctrl+Alt+Shift+Left"])], []);
        Assert.False(c.IsWoWBoxer);
        Assert.Equal("Used by another program (Windows does not say which one)", c.Text);
    }

    [Fact]
    public void The_default_hotkeys_are_ctrl_alt_shift_in_every_build_and_round_trip_through_their_text()
    {
        Assert.Equal(13, Hotkeys.Defaults.Count);
        Assert.All(Hotkeys.Defaults.Values, k => Assert.Equal(Cas, k.Modifiers));
        Assert.Equal("Ctrl+Alt+Shift+Right", Hotkeys.Defaults[SwapActions.Next].ToString());
        foreach (var k in Hotkeys.Defaults.Values)
        {
            Assert.True(Hotkeys.TryParse(k.ToString(), out var back));
            Assert.Equal(k, back);
        }
    }
}
