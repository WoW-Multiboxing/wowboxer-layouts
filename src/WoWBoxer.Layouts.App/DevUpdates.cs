using System.IO;
using System.Windows;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// WoWBoxer Dev updates itself from a LOCAL Velopack feed on this PC – never from GitHub. tools/dev-build.ps1 copies every
/// dev build into <see cref="FeedFolder"/>. At start a newer build is installed without a question (Dev closes and opens
/// again, then shows What's new). While Dev is open it looks every <see cref="Interval"/> and asks first, and only while its
/// own window is the active one (it never pops up over the game): a build found in the background waits, downloaded, until
/// the window is next activated. Nothing leaves the PC.
/// </summary>
internal static class DevUpdates
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    /// <summary>%LOCALAPPDATA%\WoWBoxer\Dev\feed – outside the install folder, so an update or uninstall never empties it.</summary>
    public static string FeedFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WoWBoxer", AppFlavor.DataFolder, "feed");

    /// <summary>The build that was last installed at start without a question: one that did not take is asked about, not tried for ever.</summary>
    private static string TriedFile => Path.Combine(Path.GetDirectoryName(FeedFolder)!, "update.tried");

    private static bool _busy;
    private static string? _handled;   // the version already asked about (or set to install on quit)

    /// <summary>Checks now and then every <see cref="Interval"/> while the app runs.</summary>
    /// <param name="installAtStart">Install a build found by the first check right away. Not for a start that is opening a squad: that one asks.</param>
    public static void Start(Window main, IStatusSink status, Func<string, bool> ask, string[] args, bool installAtStart)
    {
        _ = CheckAsync(main, status, ask, args, quietWhenNone: false, installAtStart);
        var timer = new DispatcherTimer { Interval = Interval };
        timer.Tick += (_, _) => _ = CheckAsync(main, status, ask, args, quietWhenNone: true);
        timer.Start();
        main.Closed += (_, _) => timer.Stop();
    }

    private static async Task CheckAsync(Window main, IStatusSink status, Func<string, bool> ask, string[] args, bool quietWhenNone, bool installNow = false)
    {
        if (_busy || Updater.RestartingForUpdate) return;
        _busy = true;
        try
        {
            if (!Directory.Exists(FeedFolder))
            {
                if (!quietWhenNone) status.Detail($"WoWBoxer Dev updates itself from the dev builds on this PC (tools/dev-build.ps1 → {FeedFolder}); none there yet.");
                return;
            }
            var manager = new UpdateManager(new SimpleFileSource(new DirectoryInfo(FeedFolder)), new UpdateOptions { AllowVersionDowngrade = false });
            if (!manager.IsInstalled) return;   // run from source
            var update = await manager.CheckForUpdatesAsync();
            if (update is null)
            {
                if (!quietWhenNone) status.Info($"You have the newest dev build ({ViewModels.MainViewModel.AppVersion}) – WoWBoxer Dev updates itself from the dev builds on this PC.");
                return;
            }
            var version = update.TargetFullRelease.Version.ToString();
            if (version == _handled) return;
            await manager.DownloadUpdatesAsync(update);
            _handled = version;   // only now: a download that failed (the build was still being copied) is tried again
            void Install()
            {
                status.Ok($"Installing dev build {version} – WoWBoxer Dev opens again in a moment.");
                manager.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: true, restart: true, args);
                Updater.MarkRestarting();
                Application.Current.Shutdown();
            }
            if (installNow && (!File.Exists(TriedFile) || File.ReadAllText(TriedFile) != version))
            {
                File.WriteAllText(TriedFile, version);
                Install();
                return;
            }
            status.Ok($"Dev build {version} is ready.");
            OfferWhenActive(main, () =>
            {
                if (ask(version))
                {
                    Install();
                    return;
                }
                manager.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: true, restart: false);
                status.Ok($"Dev build {version} is installed when you quit WoWBoxer Dev.");
            });
        }
        catch (Exception e)
        {
            status.Detail($"Dev update check skipped: {e.Message}");
        }
        finally
        {
            _busy = false;
        }
    }

    private static Action? _pending;   // the newest build's offer, waiting for the window to be activated
    private static bool _hooked;

    /// <summary>Runs <paramref name="offer"/> now if the window is active, else the next time it is activated (never steals
    /// focus). A newer build found meanwhile replaces the waiting offer, so there is only ever one question.</summary>
    private static void OfferWhenActive(Window main, Action offer)
    {
        if (main.IsActive && main.IsVisible && main.WindowState != WindowState.Minimized)
        {
            _pending = null;
            offer();
            return;
        }
        _pending = offer;
        if (_hooked) return;
        _hooked = true;
        main.Activated += (_, _) =>
        {
            if (_pending is not { } waiting) return;
            _pending = null;
            main.Dispatcher.BeginInvoke(waiting, DispatcherPriority.Background);
        };
    }
}
