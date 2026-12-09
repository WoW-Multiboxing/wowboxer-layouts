namespace WoWBoxer.Layouts.Core.Tests;

public class SupportCardTests
{
    private sealed class FakeSettings : ISupportCardSettings
    {
        public DateTime? FirstStartUtc { get; set; }
        public int SquadStarts { get; set; }
        public DateTime? SupportCardSnoozedUntil { get; set; }
        public bool SupportCardDismissed { get; set; }
    }

    private static readonly DateTime Now = new(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);

    private sealed class Rig
    {
        public FakeSettings Settings { get; } = new() { FirstStartUtc = Now.AddDays(-10), SquadStarts = 5 };
        public DateTime Clock { get; set; } = Now;
        public List<string> Opened { get; } = [];
        public int Saves { get; private set; }
        public int Changes { get; private set; }
        public SupportCard Card { get; }

        public Rig()
        {
            Card = new SupportCard(Settings, () => Clock, Opened.Add, () => Saves++);
            Card.Changed += () => Changes++;
        }
    }

    // ---------- the rule: days × starts × snooze × dismissed ----------

    [Theory]
    //          days  starts snoozedDays dismissed  due
    [InlineData(7.0, 5, null, false, true)]
    [InlineData(30.0, 50, null, false, true)]
    [InlineData(6.9, 5, null, false, false)]     // not a week yet
    [InlineData(7.0, 4, null, false, false)]     // not enough squad starts
    [InlineData(6.0, 4, null, false, false)]
    [InlineData(10.0, 9, 3.0, false, false)]     // snoozed for 3 more days
    [InlineData(10.0, 9, -0.1, false, true)]     // snooze ran out
    [InlineData(10.0, 9, null, true, false)]     // dismissed
    [InlineData(10.0, 9, -5.0, true, false)]     // dismissed wins over an old snooze
    public void The_card_is_due_after_a_week_and_five_squad_starts_unless_snoozed_or_dismissed(double days, int starts, double? snoozedDays, bool dismissed, bool due)
    {
        var s = new FakeSettings { FirstStartUtc = Now.AddDays(-days), SquadStarts = starts, SupportCardDismissed = dismissed, SupportCardSnoozedUntil = snoozedDays is { } d ? Now.AddDays(d) : null };

        Assert.Equal(due, SupportCard.IsDue(s, Now));
    }

    [Fact]
    public void Without_a_first_start_time_the_card_is_never_due()
    {
        Assert.False(SupportCard.IsDue(new FakeSettings { SquadStarts = 100 }, Now));
    }

    [Fact]
    public void Forcing_shows_it_regardless_of_days_starts_snooze_and_dismiss()
    {
        Assert.True(SupportCard.IsDue(new FakeSettings(), Now, forced: true));
        Assert.True(SupportCard.IsDue(new FakeSettings { SupportCardSnoozedUntil = Now.AddDays(1) }, Now, forced: true));
        Assert.True(SupportCard.IsDue(new FakeSettings { SupportCardDismissed = true }, Now, forced: true));
    }

    // ---------- when it shows ----------

    [Fact]
    public void It_shows_only_while_the_app_is_idle()
    {
        var rig = new Rig();

        Assert.False(rig.Card.TryShow(idle: false));
        Assert.False(rig.Card.IsVisible);
        Assert.True(rig.Card.TryShow(idle: true));
        Assert.True(rig.Card.IsVisible);
        Assert.Equal(1, rig.Changes);
    }

    [Fact]
    public void It_shows_at_most_once_per_session()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);
        rig.Settings.SupportCardSnoozedUntil = null;
        rig.Settings.SupportCardDismissed = false;
        rig.Card.Never();
        rig.Settings.SupportCardDismissed = false;   // even if the setting were cleared behind its back

        Assert.False(rig.Card.TryShow(idle: true));
    }

    [Fact]
    public void The_first_start_is_set_once_and_squad_starts_are_counted()
    {
        var rig = new Rig();
        rig.Settings.FirstStartUtc = null;
        rig.Settings.SquadStarts = 0;

        rig.Card.EnsureFirstStart();
        rig.Clock = Now.AddDays(3);
        rig.Card.EnsureFirstStart();
        for (var i = 0; i < 5; i++) rig.Card.CountSquadStart();

        Assert.Equal(Now, rig.Settings.FirstStartUtc);
        Assert.Equal(5, rig.Settings.SquadStarts);
        Assert.False(rig.Card.TryShow(idle: true));   // 3 days
        rig.Clock = Now.AddDays(7);
        Assert.True(rig.Card.TryShow(idle: true));
    }

    // ---------- the buttons (what the view model's commands call) ----------

    [Fact]
    public void Buy_me_a_coffee_opens_kofi_keeps_the_card_and_rests_for_ninety_days()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);

        rig.Card.Coffee("https://ko-fi.com/wowboxer");

        Assert.Equal(["https://ko-fi.com/wowboxer"], rig.Opened);
        Assert.True(rig.Card.IsVisible);   // stays until its ✕
        Assert.False(rig.Settings.SupportCardDismissed);
        Assert.Equal(Now.AddDays(90), rig.Settings.SupportCardSnoozedUntil);
        Assert.True(rig.Saves > 0);
        Assert.False(SupportCard.IsDue(rig.Settings, Now.AddDays(89.9)));
        Assert.True(SupportCard.IsDue(rig.Settings, Now.AddDays(90)));
    }

    [Fact]
    public void Continue_in_browser_uses_its_own_opener()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);
        var browser = new List<string>();

        rig.Card.Coffee("https://ko-fi.com/wowboxer", browser.Add);

        Assert.Empty(rig.Opened);
        Assert.Equal(["https://ko-fi.com/wowboxer"], browser);
        Assert.Equal(Now.AddDays(90), rig.Settings.SupportCardSnoozedUntil);
    }

    [Fact]
    public void Closing_after_a_coffee_keeps_the_ninety_days()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);

        rig.Card.Coffee("https://ko-fi.com/wowboxer");
        rig.Card.Later();

        Assert.False(rig.Card.IsVisible);
        Assert.Equal(Now.AddDays(90), rig.Settings.SupportCardSnoozedUntil);
    }

    [Fact]
    public void Maybe_later_hides_it_for_thirty_days()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);

        rig.Card.Later();

        Assert.Empty(rig.Opened);
        Assert.False(rig.Card.IsVisible);
        Assert.False(rig.Settings.SupportCardDismissed);
        Assert.Equal(Now.AddDays(30), rig.Settings.SupportCardSnoozedUntil);
        Assert.False(SupportCard.IsDue(rig.Settings, Now.AddDays(29.9)));
        Assert.True(SupportCard.IsDue(rig.Settings, Now.AddDays(30)));
        Assert.True(rig.Card.IsHidden);
    }

    [Fact]
    public void Dont_show_again_dismisses_for_good_and_settings_can_bring_it_back()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);

        rig.Card.Never();

        Assert.Empty(rig.Opened);
        Assert.False(rig.Card.IsVisible);
        Assert.True(rig.Settings.SupportCardDismissed);
        Assert.True(rig.Card.IsHidden);
        Assert.Equal(2, rig.Changes);   // shown, hidden

        rig.Card.Reset();

        Assert.False(rig.Card.IsHidden);
        Assert.Null(rig.Settings.SupportCardSnoozedUntil);
        Assert.True(rig.Card.TryShow(idle: true));   // the days and starts still count
    }

    [Fact]
    public void Each_choice_is_saved_at_once()
    {
        var rig = new Rig();
        rig.Card.TryShow(idle: true);
        var before = rig.Saves;

        rig.Card.Later();

        Assert.Equal(before + 1, rig.Saves);
    }
}
