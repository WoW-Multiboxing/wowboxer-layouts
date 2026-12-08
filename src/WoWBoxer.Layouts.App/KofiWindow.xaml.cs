using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using WoWBoxer.Layouts.App.ViewModels;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// Ko-fi's donation panel in a WoWBoxer window (Edge WebView2), opened only by a click on a Support button. Ko-fi takes
/// the payment; WoWBoxer never sees it, reads nothing from the page and sends nothing. Ko-fi's cookies stay in the app's
/// own local folder (…\WoWBoxer\&lt;flavour&gt;\WebView2). Without the WebView2 runtime it offers the browser instead.
/// </summary>
public partial class KofiWindow : Window
{
    private readonly string _kofiUrl;
    private readonly Action _openInBrowser;

    public KofiWindow(string kofiUrl, Action openInBrowser)
    {
        _kofiUrl = kofiUrl;
        _openInBrowser = openInBrowser;
        InitializeComponent();
        Loaded += async (_, _) => await StartAsync();
        Closed += (_, _) => Web.Dispose();
    }

    /// <summary>Ko-fi's embeddable donation panel for a page (no feed, just the coffee choice and payment).</summary>
    public static string PanelUrl(string kofiUrl) => kofiUrl.TrimEnd('/') + "/?hidefeed=true&widget=true&embed=true&preview=true";

    private static string DataFolder => Path.Combine(Path.GetDirectoryName(StatusLog.LogFolder)!, "WebView2");

    private async Task StartAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, DataFolder);
            await Web.EnsureCoreWebView2Async(env);
            var core = Web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            // Payments hop between Ko-fi, Stripe, PayPal and the card's bank (3-D Secure), so any https page may load;
            // nothing else (no file:, no custom protocols). PayPal's own pop-up opens as WebView2's popup window.
            core.NavigationStarting += (_, e) =>
            {
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || u.Scheme is not ("https" or "about")) e.Cancel = true;
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (e.IsSuccess) Placeholder.Visibility = Visibility.Collapsed;
                else if (Placeholder.Visibility == Visibility.Visible) CannotLoad("Ko-fi could not be reached.");
            };
            core.Navigate(PanelUrl(_kofiUrl));
        }
        catch (WebView2RuntimeNotFoundException)
        {
            CannotLoad("This PC has no Microsoft Edge WebView2, so Ko-fi cannot open inside WoWBoxer.");
        }
        catch (Exception ex)
        {
            CannotLoad("Ko-fi could not open inside WoWBoxer (" + ex.GetType().Name + ").");
        }
    }

    private void CannotLoad(string why)
    {
        Placeholder.Visibility = Visibility.Visible;
        PlaceholderText.Text = why + " It works the same in your browser.";
        PlaceholderBrowser.Visibility = Visibility.Visible;
    }

    private void OnBrowser(object sender, RoutedEventArgs e)
    {
        _openInBrowser();
        Close();
    }

    private void OnClose(object sender, ExecutedRoutedEventArgs e) => Close();
}
