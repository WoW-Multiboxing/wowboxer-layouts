using System.Windows.Input;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Support WoWBoxer on Ko-fi: the red "Support" pill in the title bar, the heart next to Discord and YouTube, the About
/// block, and the card in Setup (<see cref="SupportCard"/>). The card shows once per start after the first complete squad;
/// "Not now", ✕, Esc and a coffee click hide it for this start only; "I've already supported WoWBoxer" (card or Settings)
/// hides it for 14 days or 10 starts, then it asks again. A click opens Ko-fi's own page in the Ko-fi window (KofiWindow)
/// or, with "Continue in browser", the default browser. The card never takes focus; nothing is sent anywhere.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The hidden "--support-card" (Dev build and --demo only): the card shows at this start even when not due.</summary>
    public static bool ForceSupportCard { get; set; }

    private SupportCard? _support;

    public SupportCard Support => _support ??= CreateSupport();

    private SupportCard CreateSupport()
    {
        var card = new SupportCard(_settings, () => DateTime.UtcNow, OpenKofiInApp, _settings.Save);
        card.Changed += () =>
        {
            OnPropertyChanged(nameof(SupportCardVisible));
            OnPropertyChanged(nameof(SupporterNote));
            OnPropertyChanged(nameof(SupporterAcknowledged));
        };
        return card;
    }

    public bool SupportCardVisible => Support.IsVisible;

    public bool SupporterAcknowledged => Support.Acknowledged;

    /// <summary>Settings: when the card asks again after "I've already supported WoWBoxer"; empty when it is not hidden.</summary>
    public string SupporterNote => Support.AcknowledgedUntil is { } until
        ? $"Thank you! The reminder is hidden until {until.Until.ToLocalTime():d MMM} or {until.StartsLeft} more start{(until.StartsLeft == 1 ? "" : "s")}, whichever comes first."
        : "";

    /// <summary>Set by MainWindow: shows the Ko-fi window for a Ko-fi page. Without it (tests) Ko-fi opens in the browser.</summary>
    public Action<string>? ShowKofiWindow { get; set; }

    /// <summary>The names from the website's supporters file, as they are in it (About, and the line at the bottom).</summary>
    public IReadOnlyList<string> Supporters => Community.Supporters;

    public bool HasSupporters => Supporters.Count > 0;

    /// <summary>Settings › Windows: the thank-you line at the bottom of the window (on by default).</summary>
    public bool ShowSupporterThanks
    {
        get => _settings.ShowSupporterThanks;
        set
        {
            SetSetting(() => _settings.ShowSupporterThanks = value);
            OnPropertyChanged(nameof(SupporterLineVisible));
        }
    }

    public bool SupporterLineVisible => ShowSupporterThanks && HasSupporters;

    private void OnSupportersChanged()
    {
        OnPropertyChanged(nameof(Supporters));
        OnPropertyChanged(nameof(HasSupporters));
        OnPropertyChanged(nameof(SupporterLineVisible));
    }

    private void OpenKofiInApp(string url)
    {
        if (ShowKofiWindow is { } show) show(url);
        else OpenUrl(url);
    }

    public ICommand OpenKofiCommand => field ??= new RelayCommand(() => OpenKofiInApp(Community.Links.Kofi));
    public ICommand OpenKofiInBrowserCommand => field ??= new RelayCommand(() => OpenUrl(Community.Links.Kofi));
    public ICommand SupportCoffeeCommand => field ??= new RelayCommand(() => Support.Coffee(Community.Links.Kofi));
    public ICommand SupportBrowserCommand => field ??= new RelayCommand(() => Support.Coffee(Community.Links.Kofi, OpenUrl));
    public ICommand SupportCloseCommand => field ??= new RelayCommand(Support.Close);
    public ICommand SupportAcknowledgeCommand => field ??= new RelayCommand(() =>
    {
        Support.Acknowledge();
        Status.Info("Thank you for supporting WoWBoxer! The Ko-fi reminder is hidden for 14 days or 10 starts.");
    });

    /// <summary>
    /// On load and on the tick: notes the first squad that came up complete (from then on the card may show), and shows
    /// the card once per start when it is due, the window is visible and nothing is being opened or placed. Never while
    /// the website screenshots are rendered (that shot shows it on purpose).
    /// </summary>
    private void TickSupport(bool windowVisible = true)
    {
        if (Demo.Rendering) return;
        if (!_settings.SquadStarted && !_paused && SlotCount > 0 && Missing == 0 && ConnectedCount == SlotCount)
            Support.CountSquadStart();   // once ever, saved

        if (!windowVisible) return;
        Support.TryShow(idle: !Busy && !Opening, ForceSupportCard);
    }
}
