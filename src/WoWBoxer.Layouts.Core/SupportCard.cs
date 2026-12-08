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
    /// <summary>"Don't show this again", or the coffee was bought: never again (Settings › Windows can reset it).</summary>
    bool SupportCardDismissed { get; set; }
}

/// <summary>
/// The one-time Ko-fi card ("Keep WoWBoxer free and updated"). Shown after the app did its job for a while – installed
/// for <see cref="MinDays"/> days and <see cref="MinSquadStarts"/> complete squad starts – at most once per session,
/// only while the app is idle, and never again after "Don't show this again" or a click on the coffee. "Maybe later"
/// waits <see cref="SnoozeDays"/> days. The card only opens a link in the default browser; it never takes focus.
/// </summary>
public sealed class SupportCard(ISupportCardSettings settings, Func<DateTime> utcNow, Action<string> openUrl, Action save)
{
    public const int MinDays = 7;
    public const int MinSquadStarts = 5;
    public const int SnoozeDays = 30;

    private bool _shownThisSession;

    /// <summary>The card is on screen.</summary>
    public bool IsVisible { get; private set; }

    /// <summary>The card appeared or went away.</summary>
    public event Action? Changed;

    /// <summary>
    /// The rule on its own: installed long enough, enough squad starts, not snoozed, not dismissed. <paramref name="forced"/>
    /// ("--support-card", dev and demo only) skips the days and starts, but snooze and dismiss still count.
    /// </summary>
    public static bool IsDue(ISupportCardSettings s, DateTime nowUtc, bool forced = false) =>
        !s.SupportCardDismissed
        && (s.SupportCardSnoozedUntil is not { } until || nowUtc >= until)
        && (forced || (s.FirstStartUtc is { } first && nowUtc - first >= TimeSpan.FromDays(MinDays) && s.SquadStarts >= MinSquadStarts));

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

    /// <summary>"Buy me a coffee (3 €)": opens Ko-fi in the default browser; the card is done for good.</summary>
    public void Coffee(string url)
    {
        openUrl(url);
        settings.SupportCardDismissed = true;
        Close();
    }

    /// <summary>"Maybe later" (and Esc): hidden for <see cref="SnoozeDays"/> days.</summary>
    public void Later()
    {
        settings.SupportCardSnoozedUntil = utcNow().AddDays(SnoozeDays);
        Close();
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
