using System.Windows.Input;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Support WoWBoxer on Ko-fi: the heart next to Discord and YouTube, the About block, and one friendly card in Setup
/// after a week of use and five squad starts (<see cref="SupportCard"/>), plus a red "Support" pill in the title bar.
/// A click opens Ko-fi's own page in the Ko-fi window (KofiWindow) or, with "Continue in browser", the default browser.
/// The card never takes focus; nothing is counted or sent anywhere.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>"--support-card" (Dev build and demo only): the card shows without the week and the five starts.</summary>
    public static bool ForceSupportCard { get; set; }

    private SupportCard? _support;
    private bool _squadCounted;   // this squad came up complete; counted again only after every client closed

    public SupportCard Support => _support ??= CreateSupport();

    private SupportCard CreateSupport()
    {
        var card = new SupportCard(_settings, () => DateTime.UtcNow, OpenKofiInApp, _settings.Save);
        card.Changed += () =>
        {
            OnPropertyChanged(nameof(SupportCardVisible));
            OnPropertyChanged(nameof(SupportCardHidden));
        };
        return card;
    }

    public bool SupportCardVisible => Support.IsVisible;

    /// <summary>Snoozed or dismissed: Settings shows "Show the support card again".</summary>
    public bool SupportCardHidden => Support.IsHidden;

    /// <summary>Set by MainWindow: shows the Ko-fi window for a Ko-fi page. Without it (tests) Ko-fi opens in the browser.</summary>
    public Action<string>? ShowKofiWindow { get; set; }

    private void OpenKofiInApp(string url)
    {
        if (ShowKofiWindow is { } show) show(url);
        else OpenUrl(url);
    }

    public ICommand OpenKofiCommand => field ??= new RelayCommand(() => OpenKofiInApp(Community.Links.Kofi));
    public ICommand OpenKofiInBrowserCommand => field ??= new RelayCommand(() => OpenUrl(Community.Links.Kofi));
    public ICommand SupportCoffeeCommand => field ??= new RelayCommand(() => Support.Coffee(Community.Links.Kofi));
    public ICommand SupportBrowserCommand => field ??= new RelayCommand(() => Support.Coffee(Community.Links.Kofi, OpenUrl));
    public ICommand SupportLaterCommand => field ??= new RelayCommand(Support.Later);
    public ICommand SupportNeverCommand => field ??= new RelayCommand(Support.Never);
    public ICommand ShowSupportCardAgainCommand => field ??= new RelayCommand(() =>
    {
        Support.Reset();
        OnPropertyChanged(nameof(SupportCardHidden));
        Status.Info("The support card can show again (after a week of use and five squad starts).");
    });

    /// <summary>
    /// On the tick: counts a squad that came up complete (once until every client closed), and shows the card when it
    /// is due while the window is visible and nothing is being opened, placed or settled.
    /// </summary>
    private void TickSupport(bool windowVisible, int? running)
    {
        var complete = !_paused && SlotCount > 0 && Missing == 0 && ConnectedCount == SlotCount;
        if (complete && !_squadCounted)
        {
            _squadCounted = true;
            Support.CountSquadStart();
        }
        else if (running == 0) _squadCounted = false;

        if (!windowVisible) return;
        // "--support-card" (testing) shows it at once; otherwise only while nothing is opened, placed or settling
        var idle = ForceSupportCard || !Busy && !Opening && !_keeper.Slots.Keys.Any(_keeper.IsSettling);
        Support.TryShow(idle, ForceSupportCard);
    }
}
