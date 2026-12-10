namespace WoWBoxer.Layouts.Core;

/// <summary>
/// The Ko-fi card ("Keep WoWBoxer free and updated"). Shown every time the app opens (owner, 2026-12-10), once the app is
/// idle (nothing being opened or placed); its ✕ hides it until the next start. A click on the coffee or "Continue in
/// browser" opens Ko-fi and the card stays. Nothing is counted, stored or sent anywhere; it never takes focus.
/// </summary>
public sealed class SupportCard(Action<string> openUrl)
{
    private bool _shownThisSession;

    /// <summary>The card is on screen.</summary>
    public bool IsVisible { get; private set; }

    /// <summary>The card appeared or went away.</summary>
    public event Action? Changed;

    /// <summary>Called on the app's tick: shows the card once per session, as soon as the app is idle.</summary>
    public bool TryShow(bool idle)
    {
        if (IsVisible || _shownThisSession || !idle) return false;
        _shownThisSession = true;
        IsVisible = true;
        Changed?.Invoke();
        return true;
    }

    /// <summary>"Buy me a coffee (5 €)" or "Continue in browser": opens Ko-fi (with <paramref name="open"/>, else the
    /// constructor's opener). The card stays on screen until its ✕.</summary>
    public void Coffee(string url, Action<string>? open = null) => (open ?? openUrl)(url);

    /// <summary>The card's ✕ (and Esc): hidden until the app opens again.</summary>
    public void Close()
    {
        if (!IsVisible) return;
        IsVisible = false;
        Changed?.Invoke();
    }
}
