namespace WoWBoxer.Layouts.Core;

/// <summary>What the support card remembers; plain fields in the app's settings file. Nothing is sent anywhere.</summary>
public interface ISupportCardSettings
{
    /// <summary>When this PC first ran a WoWBoxer that counts days (set once; null = not yet).</summary>
    DateTime? FirstStartUtc { get; set; }
    /// <summary>How often a squad came up complete (every slot's window open and in place).</summary>
    int SquadStarts { get; set; }
    /// <summary>"Maybe later": not before this time.</summary>
    DateTime? SupportCardSnoozedUntil { get; set; }
    /// <summary>"Don't show this again": never again (Settings › Windows can reset it).</summary>
    bool SupportCardDismissed { get; set; }
}

/// <summary>
/// The Ko-fi card ("Keep WoWBoxer free and updated"). Shown after the app did its job for a while – installed
/// for <see cref="MinDays"/> days and <see cref="MinSquadStarts"/> complete squad starts – at most once per session,
/// only while the app is idle, and never again after "Don't show this again". "Maybe later" waits <see cref="SnoozeDays"/>
/// days; after a coffee it may come back once more after <see cref="ThanksDays"/> days (no wording about repeating).
/// The card only opens Ko-fi (in the app's Ko-fi window or the default browser); it never takes focus.
/// </summary>
public sealed class SupportCard(ISupportCardSettings settings, Func<DateTime> utcNow, Action<string> openUrl, Action save)
{
    public const int MinDays = 7;
    public const int MinSquadStarts = 5;
    public const int SnoozeDays = 30;
    public const int ThanksDays = 90;

    private bool _shownThisSession;

    /// <summary>The card is on screen.</summary>
    public bool IsVisible { get; private set; }

    /// <summary>The card appeared or went away.</summary>
    public event Action? Changed;

    /// <summary>
    /// The rule on its own: installed long enough, enough squad starts, not snoozed, not dismissed. <paramref name="forced"/>
    /// ("--support-card", dev and demo only) shows it regardless – also after "Maybe later" or "Don't show this again".
    /// </summary>
    public static bool IsDue(ISupportCardSettings s, DateTime nowUtc, bool forced = false) =>
        forced
        || !s.SupportCardDismissed
           && (s.SupportCardSnoozedUntil is not { } until || nowUtc >= until)
           && s.FirstStartUtc is { } first && nowUtc - first >= TimeSpan.FromDays(MinDays) && s.SquadStarts >= MinSquadStarts;

    /// <summary>Starts the day count on the first run (an update from an older version starts it now).</summary>
    public void EnsureFirstStart()
    {
        if (settings.FirstStartUtc is not null) return;
        settings.FirstStartUtc = utcNow();
        save();
    }

    /// <summary>A squad came up complete.</summary>
    public void CountSquadStart()
    {
        if (settings.SquadStarts == int.MaxValue) return;
        settings.SquadStarts++;
        save();
    }

    /// <summary>
    /// Called on the app's tick: shows the card when it is due and the app is idle (no start or placement running, no
    /// first-run screen). At most once per session.
    /// </summary>
    public bool TryShow(bool idle, bool forced = false)
    {
        if (IsVisible || _shownThisSession || !idle || !IsDue(settings, utcNow(), forced)) return false;
        _shownThisSession = true;
        IsVisible = true;
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// "Buy me a coffee (5 €)" or "Continue in browser": opens Ko-fi (with <paramref name="open"/>, else the constructor's
    /// opener). The card stays on screen until its ✕; it then rests for <see cref="ThanksDays"/> days. Whether anything
    /// was paid is never known or asked.
    /// </summary>
    public void Coffee(string url, Action<string>? open = null)
    {
        (open ?? openUrl)(url);
        Snooze(ThanksDays);
        save();
    }

    /// <summary>The card's ✕ (and Esc): hidden for <see cref="SnoozeDays"/> days – or longer after a coffee.</summary>
    public void Later()
    {
        Snooze(SnoozeDays);
        Close();
    }

    private void Snooze(int days)
    {
        var until = utcNow().AddDays(days);
        if (settings.SupportCardSnoozedUntil is not { } current || current < until) settings.SupportCardSnoozedUntil = until;
    }

    /// <summary>"Don't show this again".</summary>
    public void Never()
    {
        settings.SupportCardDismissed = true;
        Close();
    }

    /// <summary>Settings › "Show the support card again": clears dismiss and snooze (the days and starts still count).</summary>
    public void Reset()
    {
        settings.SupportCardDismissed = false;
        settings.SupportCardSnoozedUntil = null;
        _shownThisSession = false;
        save();
    }

    /// <summary>Dismissed or snoozed right now – the Settings link to bring it back is worth showing.</summary>
    public bool IsHidden => settings.SupportCardDismissed || settings.SupportCardSnoozedUntil is { } until && utcNow() < until;

    private void Close()
    {
        save();
        if (!IsVisible) return;
        IsVisible = false;
        Changed?.Invoke();
    }
}
