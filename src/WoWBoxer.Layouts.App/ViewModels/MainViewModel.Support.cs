using System.Windows.Input;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Support WoWBoxer on Ko-fi: the red "Support" pill in the title bar, the heart next to Discord and YouTube, the About
/// block, and the card in Setup that shows every time the app opens (<see cref="SupportCard"/>; its ✕ hides it until the
/// next start). A click opens Ko-fi's own page in the Ko-fi window (KofiWindow) or, with "Continue in browser", the
/// default browser. The card never takes focus; nothing is counted or sent anywhere.
/// </summary>
public sealed partial class MainViewModel
{
    private SupportCard? _support;

    public SupportCard Support => _support ??= CreateSupport();

    private SupportCard CreateSupport()
    {
        var card = new SupportCard(OpenKofiInApp);
        card.Changed += () => OnPropertyChanged(nameof(SupportCardVisible));
        return card;
    }

    public bool SupportCardVisible => Support.IsVisible;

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
    public ICommand SupportCloseCommand => field ??= new RelayCommand(Support.Close);

    /// <summary>Shows the card once per session, right when the app opens (called on load, the tick is the fallback);
    /// it waits for nothing. Never while the website screenshots are rendered (that shot shows it on purpose).</summary>
    private void TickSupport(bool windowVisible = true)
    {
        if (!windowVisible || Demo.Rendering) return;
        Support.TryShow(idle: true);
    }
}
