namespace WoWBoxer.Layouts.Core;

/// <summary>What the Ko-fi card keeps between starts: plain fields in the app's settings file, never sent anywhere.</summary>
public interface ISupportCardSettings
{
    /// <summary>How often the app has opened (+1 per start).</summary>
    int AppOpenCount { get; set; }
    /// <summary>A squad has come up complete at least once (every slot's window in place). Before that the card never shows.</summary>
    bool SquadStarted { get; set; }
    /// <summary>When the user last said "I've already supported WoWBoxer"; null = never.</summary>
    DateTime? SupporterAckAt { get; set; }
    /// <summary><see cref="AppOpenCount"/> at that moment.</summary>
    int SupporterAckAtOpen { get; set; }
    /// <summary>"I've already supported WoWBoxer" hides the card for this many days…</summary>
    int SupporterHideDays { get; set; }
    /// <summary>…or this many further starts, whichever comes first; then it asks again.</summary>
    int SupporterHideOpens { get; set; }
}

/// <summary>
/// The Ko-fi card ("Keep WoWBoxer free and updated"). Owner's rule (2026-12-11): once a squad has come up complete at
/// least once, the card shows once per start, as soon as the app is idle. "Not now", ✕ and Esc hide it for this start
/// only. "Buy me a coffee" opens Ko-fi and also closes it for this start only – a click is not support, so it comes back
/// next start. The one real hide is "I've already supported WoWBoxer": the card stays away for
/// <see cref="ISupportCardSettings.SupporterHideDays"/> days or <see cref="ISupportCardSettings.SupporterHideOpens"/>
/// further starts, whichever comes first, then gently asks again. There is no "never show again". Nothing is sent
/// anywhere, and the card never takes focus.
/// </summary>
public sealed class SupportCard(ISupportCardSettings settings, Func<DateTime> utcNow, Action<string> openUrl, Action save)
{
    public const int DefaultHideDays = 14;
    public const int DefaultHideOpens = 10;

    private bool _shownThisSession;

    /// <summary>The card is on screen.</summary>
    public bool IsVisible { get; private set; }

    /// <summary>The card appeared or went away, or the supporter state changed.</summary>
    public event Action? Changed;

    /// <summary>Once per start: counts it (for the re-ask after <see cref="ISupportCardSettings.SupporterHideOpens"/> starts).</summary>
    public void CountAppOpen()
    {
        settings.AppOpenCount++;
        save();
    }

    /// <summary>A squad came up complete: from now on the card may show (it never does before real use).</summary>
    public void CountSquadStart()
    {
        if (settings.SquadStarted) return;
        settings.SquadStarted = true;
        save();
    }

    private int HideDays => settings.SupporterHideDays > 0 ? settings.SupporterHideDays : DefaultHideDays;
    private int HideOpens => settings.SupporterHideOpens > 0 ? settings.SupporterHideOpens : DefaultHideOpens;

    /// <summary>"I've already supported WoWBoxer" is still in force (fewer than the days and fewer than the starts since).</summary>
    public bool Acknowledged =>
        settings.SupporterAckAt is { } at
        && utcNow() < at.AddDays(HideDays)
        && settings.AppOpenCount < settings.SupporterAckAtOpen + HideOpens;

    /// <summary>While <see cref="Acknowledged"/>: when it asks again, whichever comes first (date, starts left).</summary>
    public (DateTime Until, int StartsLeft)? AcknowledgedUntil =>
        Acknowledged && settings.SupporterAckAt is { } at
            ? (at.AddDays(HideDays), settings.SupporterAckAtOpen + HideOpens - settings.AppOpenCount)
            : null;

    /// <summary>The card would show at this start (a squad came up once and no acknowledgement is in force).</summary>
    public bool IsDue => settings.SquadStarted && !Acknowledged;

    /// <summary>Called on load and on the app's tick: shows the card once per start, when due and the app is idle.
    /// <paramref name="forced"/> (the hidden "--support-card" and the website screenshot) skips the due check.</summary>
    public bool TryShow(bool idle, bool forced = false)
    {
        if (IsVisible || _shownThisSession || !idle) return false;
        if (!forced && !IsDue) return false;
        _shownThisSession = true;
        IsVisible = true;
        Changed?.Invoke();
        return true;
    }

    /// <summary>"Buy me a coffee" or "Continue in browser": opens Ko-fi (with <paramref name="open"/>, else the
    /// constructor's opener) and closes the card for this start only – it is not taken as support.</summary>
    public void Coffee(string url, Action<string>? open = null)
    {
        (open ?? openUrl)(url);
        Close();
    }

    /// <summary>"Not now", ✕ and Esc: hidden until the app opens again.</summary>
    public void Close()
    {
        if (!IsVisible) return;
        IsVisible = false;
        Changed?.Invoke();
    }

    /// <summary>WoWBoxer Dev's reset arrow, for testing: takes "I've already supported WoWBoxer" back and shows the card now,
    /// also when it was closed at this start. The start count, "a squad has started" and the hide limits stay as they are.</summary>
    public void ResetAndShow()
    {
        settings.SupporterAckAt = null;
        settings.SupporterAckAtOpen = 0;
        save();
        _shownThisSession = true;
        IsVisible = true;
        Changed?.Invoke();
    }

    /// <summary>"I've already supported WoWBoxer" (the card's link or Settings): hidden for the days or starts, then asks again.</summary>
    public void Acknowledge()
    {
        settings.SupporterAckAt = utcNow();
        settings.SupporterAckAtOpen = settings.AppOpenCount;
        save();
        IsVisible = false;
        Changed?.Invoke();
    }
}
