namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>
/// The Ko-fi card (owner, 2026-12-11): only after a squad came up once; then every start, once, while idle. "Not now" and
/// a coffee click hide it for that start only; "I've already supported WoWBoxer" hides it for 14 days or 10 starts.
/// </summary>
public class SupportCardTests
{
    private sealed class FakeSettings : ISupportCardSettings
    {
        public int AppOpenCount { get; set; }
        public bool SquadStarted { get; set; }
        public DateTime? SupporterAckAt { get; set; }
        public int SupporterAckAtOpen { get; set; }
        public int SupporterHideDays { get; set; } = SupportCard.DefaultHideDays;
        public int SupporterHideOpens { get; set; } = SupportCard.DefaultHideOpens;
    }

    /// <summary>One PC: settings and clock live across starts; <see cref="Start"/> is the app opening (a new card).</summary>
    private sealed class Pc
    {
        public readonly FakeSettings Settings = new();
        public DateTime Now = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        public readonly List<string> Opened = [];
        public int Saves, Changes;
        public SupportCard Card = null!;

        public Pc(bool squadStarted = true) { Settings.SquadStarted = squadStarted; Start(); }

        public SupportCard Start()
        {
            Card = new SupportCard(Settings, () => Now, Opened.Add, () => Saves++);
            Card.Changed += () => Changes++;
            Card.CountAppOpen();
            return Card;
        }

        /// <summary>Opens the app and reports whether the card showed.</summary>
        public bool StartShows() => Start().TryShow(idle: true);
    }

    [Fact]
    public void Never_before_a_squad_came_up_once()
    {
        var pc = new Pc(squadStarted: false);
        Assert.False(pc.Card.TryShow(idle: true));
        Assert.False(pc.StartShows());

        pc.Card.CountSquadStart();                  // first complete squad, this start
        Assert.True(pc.Settings.SquadStarted);
        Assert.True(pc.Card.TryShow(idle: true));   // the moment of gratitude
        Assert.True(pc.StartShows());
    }

    [Fact]
    public void Shows_once_on_every_start()
    {
        var pc = new Pc();
        for (var i = 0; i < 30; i++)
        {
            Assert.True(pc.StartShows());
            pc.Card.Close();
            Assert.False(pc.Card.TryShow(idle: true));   // once per start
            pc.Now = pc.Now.AddDays(1);
        }
    }

    [Fact]
    public void Waits_while_the_app_is_busy()
    {
        var pc = new Pc();
        Assert.False(pc.Card.TryShow(idle: false));
        Assert.False(pc.Card.IsVisible);
        Assert.True(pc.Card.TryShow(idle: true));
        Assert.Equal(1, pc.Changes);
    }

    [Fact]
    public void Starts_are_counted_and_saved()
    {
        var pc = new Pc();
        pc.Start();
        pc.Start();
        Assert.Equal(3, pc.Settings.AppOpenCount);
        Assert.Equal(3, pc.Saves);
    }

    [Fact]
    public void A_coffee_click_closes_it_for_this_start_only()
    {
        var pc = new Pc();
        pc.Card.TryShow(idle: true);
        pc.Card.Coffee("https://ko-fi.com/wowboxer");
        Assert.Equal(["https://ko-fi.com/wowboxer"], pc.Opened);
        Assert.False(pc.Card.IsVisible);
        Assert.False(pc.Card.Acknowledged);         // a click is not support
        Assert.Null(pc.Settings.SupporterAckAt);
        Assert.True(pc.StartShows());               // back next start
    }

    [Fact]
    public void Continue_in_browser_uses_its_own_opener_and_is_not_support_either()
    {
        var pc = new Pc();
        pc.Card.TryShow(idle: true);
        var browser = new List<string>();
        pc.Card.Coffee("https://ko-fi.com/wowboxer", browser.Add);
        Assert.Empty(pc.Opened);
        Assert.Equal(["https://ko-fi.com/wowboxer"], browser);
        Assert.False(pc.Card.IsVisible);
        Assert.True(pc.StartShows());
    }

    [Fact]
    public void Not_now_hides_it_until_the_next_start()
    {
        var pc = new Pc();
        pc.Card.TryShow(idle: true);
        pc.Card.Close();
        Assert.False(pc.Card.IsVisible);
        Assert.Equal(2, pc.Changes);
        Assert.Null(pc.Settings.SupporterAckAt);
        Assert.True(pc.StartShows());
    }

    [Fact]
    public void I_already_support_hides_it_for_ten_starts()
    {
        var pc = new Pc();
        pc.Card.TryShow(idle: true);
        pc.Card.Acknowledge();
        Assert.False(pc.Card.IsVisible);
        Assert.Equal(pc.Now, pc.Settings.SupporterAckAt);
        Assert.Equal(1, pc.Settings.SupporterAckAtOpen);
        for (var i = 1; i < 10; i++) Assert.False(pc.StartShows());   // starts 2–10, all on the same day
        Assert.True(pc.StartShows());                                  // the 10th further start asks again
    }

    [Fact]
    public void I_already_support_hides_it_for_fourteen_days()
    {
        var pc = new Pc();
        pc.Card.TryShow(idle: true);
        pc.Card.Acknowledge();
        pc.Now = pc.Now.AddDays(13.9);
        Assert.False(pc.StartShows());
        pc.Now = pc.Now.AddDays(0.1);
        Assert.True(pc.StartShows());               // two weeks later, after only two starts
    }

    [Fact]
    public void After_the_re_ask_it_shows_every_start_again_until_acknowledged_again()
    {
        var pc = new Pc();
        pc.Card.Acknowledge();
        pc.Now = pc.Now.AddDays(15);
        Assert.True(pc.StartShows());
        Assert.True(pc.StartShows());
        pc.Card.Acknowledge();
        Assert.False(pc.StartShows());
    }

    [Fact]
    public void Acknowledged_until_tells_the_date_and_the_starts_left()
    {
        var pc = new Pc();
        Assert.Null(pc.Card.AcknowledgedUntil);
        var at = pc.Now;
        pc.Card.Acknowledge();
        pc.Start();
        pc.Start();
        Assert.Equal((at.AddDays(14), 8), pc.Card.AcknowledgedUntil);
    }

    [Fact]
    public void Missing_or_zero_hide_values_fall_back_to_14_days_and_10_starts()
    {
        var pc = new Pc();
        pc.Settings.SupporterHideDays = 0;
        pc.Settings.SupporterHideOpens = 0;
        pc.Card.Acknowledge();
        for (var i = 1; i < 10; i++) Assert.False(pc.StartShows());
        Assert.True(pc.StartShows());
    }

    [Fact]
    public void Forced_shows_it_even_before_a_squad_and_while_acknowledged()
    {
        var pc = new Pc(squadStarted: false);
        pc.Card.Acknowledge();
        Assert.True(pc.Start().TryShow(idle: true, forced: true));
    }

    [Fact]
    public void Acknowledge_from_settings_works_while_the_card_is_not_shown()
    {
        var pc = new Pc();
        pc.Card.Acknowledge();                       // Settings button, card never shown this start
        Assert.True(pc.Card.Acknowledged);
        Assert.False(pc.Card.TryShow(idle: true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]    // no complete squad yet: it still shows now, and the flag is not set by it
    public void Dev_reset_takes_the_acknowledgement_back_shows_the_card_now_and_changes_nothing_else(bool squadStarted)
    {
        var pc = new Pc(squadStarted);
        pc.Settings.SupporterHideDays = 5;
        pc.Settings.SupporterHideOpens = 3;
        pc.Start();
        pc.Card.Acknowledge();
        var saves = pc.Saves;
        var changes = pc.Changes;

        pc.Card.ResetAndShow();
        Assert.True(pc.Card.IsVisible);
        Assert.False(pc.Card.Acknowledged);
        Assert.Null(pc.Card.AcknowledgedUntil);
        Assert.Equal(saves + 1, pc.Saves);
        Assert.Equal(changes + 1, pc.Changes);
        Assert.Null(pc.Settings.SupporterAckAt);
        Assert.Equal(0, pc.Settings.SupporterAckAtOpen);
        Assert.Equal((2, squadStarted, 5, 3),
            (pc.Settings.AppOpenCount, pc.Settings.SquadStarted, pc.Settings.SupporterHideDays, pc.Settings.SupporterHideOpens));
        Assert.Empty(pc.Opened);
        Assert.Equal(squadStarted, pc.StartShows());   // the next start follows the normal rule
    }

    [Fact]
    public void Dev_reset_shows_a_card_that_was_closed_at_this_start_and_it_closes_as_usual()
    {
        var pc = new Pc();
        pc.Card.TryShow(idle: true);
        pc.Card.Close();
        pc.Card.ResetAndShow();
        Assert.True(pc.Card.IsVisible);
        pc.Card.Close();
        Assert.False(pc.Card.IsVisible);
        Assert.False(pc.Card.TryShow(idle: true));     // not a second time by itself
    }
}
