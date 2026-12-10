namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>The Ko-fi card: every start, once per session, only while idle; ✕ hides it until the next start.</summary>
public class SupportCardTests
{
    private sealed class Rig
    {
        public readonly List<string> Opened = [];
        public int Changes;
        public readonly SupportCard Card;
        public Rig()
        {
            Card = new SupportCard(Opened.Add);
            Card.Changed += () => Changes++;
        }
    }

    [Fact]
    public void Shows_at_once_when_idle()
    {
        var rig = new Rig();
        Assert.True(rig.Card.TryShow(idle: true));
        Assert.True(rig.Card.IsVisible);
        Assert.Equal(1, rig.Changes);
    }

    [Fact]
    public void Waits_while_the_app_is_busy()
    {
        var rig = new Rig();
        Assert.False(rig.Card.TryShow(idle: false));
        Assert.False(rig.Card.IsVisible);
        Assert.True(rig.Card.TryShow(idle: true));
    }

    [Fact]
    public void Close_hides_it_for_the_rest_of_the_session()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);
        rig.Card.Close();
        Assert.False(rig.Card.IsVisible);
        Assert.False(rig.Card.TryShow(idle: true));   // back only when the app opens again (a new SupportCard)
        Assert.Equal(2, rig.Changes);
        Assert.True(new Rig().Card.TryShow(idle: true));
    }

    [Fact]
    public void Coffee_opens_kofi_and_the_card_stays()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);
        rig.Card.Coffee("https://ko-fi.com/wowboxer");
        Assert.Equal(["https://ko-fi.com/wowboxer"], rig.Opened);
        Assert.True(rig.Card.IsVisible);
    }

    [Fact]
    public void Continue_in_browser_uses_its_own_opener_and_the_card_stays()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);
        var browser = new List<string>();
        rig.Card.Coffee("https://ko-fi.com/wowboxer", browser.Add);
        Assert.Empty(rig.Opened);
        Assert.Equal(["https://ko-fi.com/wowboxer"], browser);
        Assert.True(rig.Card.IsVisible);
    }
}
