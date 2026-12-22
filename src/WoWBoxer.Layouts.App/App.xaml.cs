using System.Windows;
using WoWBoxer.Layouts.Win32;
using Forms = System.Windows.Forms;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// Start-up: one instance only, optional "--tray" (start hidden in the tray), "--start NAME" (that layout, and open the
/// missing clients – used by desktop shortcuts), "--pause" / "--resume" (Stop / Start placing windows; also sent to a
/// running copy, e.g. from a script), first-run screen, tray icon.
/// </summary>
public partial class App : Application
{
    private static string InstanceName => AppFlavor.InstanceName;
    private SingleInstance? _instance;
    private bool _started;   // the window (or the tray icon) is there: from now on an error is logged and the app runs on
    private Forms.NotifyIcon? _tray;
    private MainWindow? _main;
    private Forms.ToolStripMenuItem? _pauseItem, _hoverItem;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Dpi.EnsurePerMonitorV2();
        // English UI with the same number format on every PC ("1.25", not "1,25").
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        var demoArgs = DemoArgs(e.Args);
        // The hidden "--support-card": the Ko-fi card shows at this start even when it is not due (Dev build and --demo
        // only, for testing; the normal app ignores it). The screenshot set renders it in its own shot anyway.
        ViewModels.MainViewModel.ForceSupportCard = (AppFlavor.IsDev || demoArgs is { Shots: null })
            && e.Args.Any(a => a.Equals("--support-card", StringComparison.OrdinalIgnoreCase));
        if (demoArgs is { } demo)
        {
            StartDemo(demo.Shots, e.Args.Any(a => a.Equals("--layout-check", StringComparison.OrdinalIgnoreCase)),
                Array.FindIndex(e.Args, a => a.Equals("--supporters", StringComparison.OrdinalIgnoreCase)) is >= 0 and var at && at + 1 < e.Args.Length ? e.Args[at + 1] : null);
            return;
        }

        var startArgs = e.Args;
#if WBX_DEV
        startArgs = Dev.DevFirstStart.WaitForOld(startArgs);
#endif
        var showsWindow = ShowsWindow(startArgs);
        _instance = new SingleInstance(InstanceName, () =>
        {
            // Already running: hand our arguments (e.g. a shortcut's "--start NAME") to it and bring it up.
            try
            {
                System.IO.Directory.CreateDirectory(AppSettings.Folder);
                System.IO.File.WriteAllLines(PendingArgsFile, startArgs);
            }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
            {
                // it then just shows its window
            }
            // The user started us, so Windows lets us decide who may come to the front: the running WoWBoxer may.
            if (showsWindow) OwnWindow.LetOthersComeToFront();
        });
        if (_instance.Result != SingleInstance.Outcome.First)
        {
            if (showsWindow && _instance.Result != SingleInstance.Outcome.Answered)
                MessageBox.Show(AlreadyRunningText(_instance.Result), AppFlavor.Name, MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        _instance.Listen(() => Dispatcher.BeginInvoke(() =>
        {
            _instance?.Answer();   // first: what follows may open a question that waits for the user
            OnSecondInstance();
        }));

#if WBX_DEV
        startArgs = Dev.DevFirstStart.ResetIfWanted(startArgs);
#endif
        var settings = AppSettings.Load();
        var (startInTray, startProfile) = ParseArgs(startArgs);
        // Opens stopped: nothing is moved until Start (another game may be open). A layout shortcut, "--resume" or the
        // Settings switch start it right away.
        var paused = PauseArg(startArgs) ?? !(settings.StartPlacingOnOpen || startProfile is not null);

        if (!settings.FirstRunDone)
        {
            FirstRunWindow.Show(null);
            settings.FirstRunDone = true;
            settings.LastSeenVersion = ViewModels.MainViewModel.AppVersion;   // a fresh install has nothing "new"
            settings.Save();
            startInTray = false;
        }

        _main = new MainWindow(settings, paused);
        DispatcherUnhandledException += (_, args) =>
        {
            // Before the window is there, an error must not be swallowed: that left a WoWBoxer without a window running,
            // and every later start only woke that one. Program.Main logs it and tells the user.
            if (!_started) return;
            // Log and keep running: a placement tool must not vanish in the middle of a squad start.
            _main.ViewModel.Status.Report(StatusLevel.Error, "Unexpected error: " + args.Exception.Message);
            System.IO.File.AppendAllText(System.IO.Path.Combine(ViewModels.StatusLog.LogFolder, "app.log"), args.Exception + Environment.NewLine);
            args.Handled = true;
        };
        _main.Closed += (_, _) => Shutdown();
        CreateTray();
        _main.ViewModel.Performance.OnAppStart();
        _main.ViewModel.TaskbarHide.OnAppStart();
        if (!startInTray) _main.Show();
        _started = StartupFailure.Started = true;
        LinkProtocol.Register();   // wowboxer:// layout links open this install (before What's new, which waits for a click)
        // Before What's new: that window waits for a click, and until then Dev would not look for a newer build.
        if (AppFlavor.IsDev)
            DevUpdates.Start(_main, _main.ViewModel.Status, version => PromptWindow.Confirm(_main, "New dev build",
                $"WoWBoxer Dev {version} is ready (you have {ViewModels.MainViewModel.AppVersion}).\n\nUpdate now? WoWBoxer Dev closes and opens again in a few seconds. Later installs it when you quit.",
                "Update now", "Later"), startArgs, installAtStart: startProfile is null);
        var version = ViewModels.MainViewModel.AppVersion;
        if (!startInTray && WhatsNewWindow.ShouldShow(settings, version))   // a tray start shows it next time
        {
            WhatsNewWindow.Show(_main, version);
            settings.LastSeenVersion = version;
            settings.Save();
        }
        if (Updater.RestartingForUpdate) return;   // a newer dev build came while What's new was open
        _ = Community.RefreshAsync(settings.CheckForUpdates);   // community links and supporter names, at most once a day
        if (settings.CheckForUpdates && !AppFlavor.IsDev)
            _ = Updater.CheckAsync(_main.ViewModel.Status, settings.UpdateChannel, startInTray ? null : version => PromptWindow.Confirm(_main, "Update available",
                $"WoWBoxer {version} is ready (you have {ViewModels.MainViewModel.AppVersion}).\n\nUpdate now? The app closes and opens again in a few seconds. Later installs it when you quit.",
                "Update now", "Later"), startArgs);

        if (AppFlavor.OtherIsRunning())
            _main.ViewModel.Status.Warn(AppFlavor.IsDev
                ? "The normal WoWBoxer is open too. Both place the same WoW windows – stop or quit one of them before you press Start."
                : "WoWBoxer Dev is open too. Both place the same WoW windows – stop or quit one of them before you press Start.");

        if (startProfile is not null) StartProfile(startProfile);
        OpenLink(startArgs);
    }

    /// <summary>A wowboxer:// layout link among the arguments: the import dialog with its code (never applied by itself).</summary>
    private void OpenLink(string[] args)
    {
        if (_main is null || !args.Any(Core.DeepLink.IsLink)) return;
        if (Core.DeepLink.FromArgs(args) is { } code)
            Dispatcher.BeginInvoke(() => _main.ViewModel.ImportCode(code));
        else
            _main.ViewModel.Status.Warn("That wowboxer:// link has no layout code WoWBoxer can read. Copy the WBX1: code from the page and use Paste a layout code instead.");
    }

    /// <summary>"--demo" (made-up monitors and squad, nothing real touched) and "--screenshots FOLDER" (demo + render every screen, then quit).</summary>
    private static (bool Demo, string? Shots)? DemoArgs(string[] args)
    {
        var i = Array.FindIndex(args, a => a.Equals("--screenshots", StringComparison.OrdinalIgnoreCase));
        var shots = i >= 0 && i + 1 < args.Length ? System.IO.Path.GetFullPath(args[i + 1]) : null;
        return shots is not null || args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase)) ? (true, shots) : null;
    }

    /// <summary>Demo mode: its own temporary settings, no single-instance lock, tray, update check or network.</summary>
    /// <param name="layoutCheck">"--layout-check": instead of the website's screenshots, the layout-hotkey check (<see cref="LayoutHotkeyCheck"/>).</param>
    /// <param name="supporters">"--supporters FILE": made-up supporter names, to look at the thank-you line.</param>
    private async void StartDemo(string? shots, bool layoutCheck = false, string? supporters = null)
    {
        Demo.Rendering = shots is not null;
        var demoSettings = Demo.Start();
        if (supporters is not null) Community.UseDemoFile(supporters);
        _main = new MainWindow(demoSettings);
        _main.Closed += (_, _) => Shutdown();
        if (shots is null)
        {
            CreateTray();   // the interactive demo has the tray too, so minimise-to-tray can be tried without WoW
            _main.Show();
            return;
        }
        DispatcherUnhandledException += (_, args) =>
        {
            Console.Error.WriteLine(args.Exception);
            args.Handled = true;
            Shutdown(1);
        };
        try
        {
            if (layoutCheck) await LayoutHotkeyCheck.RunAsync(_main, shots);
            else await Screenshots.RunAsync(_main, shots, TrayMenu);
            Shutdown(0);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            System.IO.File.WriteAllText(System.IO.Path.Combine(shots, "error.txt"), error.ToString());
            Shutdown(1);
        }
    }

    /// <summary>False for a start that only passes something on to the running copy (--tray, --pause, --swap …).</summary>
    private static bool ShowsWindow(string[] args) =>
        !ParseArgs(args).Tray && PauseArg(args) is null && SwapArg(args) is null && LayoutArg(args) is null;

    private static string AlreadyRunningText(SingleInstance.Outcome outcome) => outcome == SingleInstance.Outcome.NoAccess
        ? $"{AppFlavor.Name} is already running, started as administrator, so this start can't reach it.\n\nFind its icon by the clock (^ shows the hidden icons), right-click it and choose Quit. Then start {AppFlavor.Name} normally – it needs no administrator rights."
        : $"{AppFlavor.Name} is already running but does not answer.\n\nEnd it in Task Manager (Ctrl+Shift+Esc › WoWBoxer › End task), then start it again.";

    private static string PendingArgsFile => System.IO.Path.Combine(AppSettings.Folder, "pending-args.txt");

    /// <summary>"--pause" (or "--paused") = true, "--resume" = false, neither = null.</summary>
    private static bool? PauseArg(string[] args) =>
        args.Any(a => a.Equals("--pause", StringComparison.OrdinalIgnoreCase) || a.Equals("--paused", StringComparison.OrdinalIgnoreCase)) ? true
        : args.Any(a => a.Equals("--resume", StringComparison.OrdinalIgnoreCase)) ? false
        : null;

    /// <summary>"--swap next|previous|home|1…10": a window-swap action for the running copy (scripts, tests). Null if absent or unknown.</summary>
    private static string? SwapArg(string[] args)
    {
        var i = Array.FindIndex(args, a => a.Equals("--swap", StringComparison.OrdinalIgnoreCase));
        if (i < 0 || i + 1 >= args.Length) return null;
        var v = args[i + 1].ToLowerInvariant();
        if (int.TryParse(v, out var n)) return n is >= 1 and <= Core.Presets.MaxClients ? Core.SwapActions.Client(n) : null;
        return v is Core.SwapActions.Next or Core.SwapActions.Previous or Core.SwapActions.Home ? v : null;
    }

    /// <summary>"--layout next|previous|1…10": a layout-hotkey action for the running copy (scripts, tests). Null if absent or unknown.</summary>
    private static string? LayoutArg(string[] args)
    {
        var i = Array.FindIndex(args, a => a.Equals("--layout", StringComparison.OrdinalIgnoreCase));
        if (i < 0 || i + 1 >= args.Length) return null;
        var v = args[i + 1].ToLowerInvariant();
        if (int.TryParse(v, out var n)) return n is >= 1 and <= Core.LayoutActions.MaxSlots ? Core.LayoutActions.Slot(n) : null;
        return v is "next" or "previous" ? "layout:" + v : null;
    }

    private static (bool Tray, string? Start) ParseArgs(string[] args)
    {
        var tray = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        var i = Array.FindIndex(args, a => a.Equals("--start", StringComparison.OrdinalIgnoreCase));
        return (tray, i >= 0 && i + 1 < args.Length ? args[i + 1] : null);
    }

    /// <summary>Another start of the app (shortcut, Start menu): follow its arguments, or just show the window.</summary>
    private void OnSecondInstance()
    {
        string[] args = [];
        try
        {
            if (System.IO.File.Exists(PendingArgsFile))
            {
                args = System.IO.File.ReadAllLines(PendingArgsFile);
                System.IO.File.Delete(PendingArgsFile);
            }
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
        }
#if WBX_DEV
        if (Dev.DevReset.Wanted(args) && _main is not null)   // without a main window the first-run screen is open already
        {
            Dev.DevFirstStart.Restart(_main.ViewModel);
            return;
        }
#endif
        var (tray, start) = ParseArgs(args);
        if (SwapArg(args) is { } swap && _main is not null)
        {
            _main.ViewModel.RunSwapAction(swap);   // the same as the hotkey; the window stays as it is
            return;
        }
        if (LayoutArg(args) is { } layout && _main is not null)
        {
            _main.ViewModel.RunLayoutAction(layout, fromHotkey: false);   // the same as the hotkey; the window stays as it is
            return;
        }
        if (PauseArg(args) is { } pause && _main is not null)
        {
            _main.ViewModel.Paused = pause;   // a pause/resume request only: the window stays as it is
            return;
        }
        if (!tray) ShowMain();
        if (start is not null) StartProfile(start);
        OpenLink(args);
    }

    private void StartProfile(string name)
    {
        if (_main is null) return;
        if (_main.ViewModel.SelectProfile(name))
        {
            _tray?.ShowBalloonTip(4000, AppFlavor.Name, $"\"{name}\": log in to each client – every window is placed as it opens.", Forms.ToolTipIcon.Info);
            _main.ViewModel.StartLayout(name);
        }
        else
        {
            ShowMain();
            _main.ViewModel.Status.Warn($"No layout called \"{name}\".");
        }
    }

    private void CreateTray()
    {
        _main!.StateChanged += (_, _) =>
        {
            if (_main.WindowState == WindowState.Minimized) _main.Hide();   // minimise = to the tray
        };
        var menu = TrayMenu();
        using var stream = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))!.Stream;
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream),
            Text = Demo.On ? AppFlavor.Name + " (demo)" : AppFlavor.Name,
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => ShowMain();
    }

    /// <summary>The tray icon's menu (also drawn for the website's screenshots).</summary>
    private Forms.ContextMenuStrip TrayMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add($"Open {AppFlavor.Name}", null, (_, _) => ShowMain());
        menu.Items.Add("Open missing WoW clients", null, (_, _) => Run(_main!.ViewModel.OpenClientsCommand));
        menu.Items.Add("Re-arrange", null, (_, _) => Run(_main!.ViewModel.ArrangeCommand));
        menu.Items.Add("Identify windows", null, (_, _) => Run(_main!.ViewModel.IdentifyCommand));
        // The one-click way out when an "on top" window covers the others (#help 2026-11-30): ticked while released.
        var releaseItem = new Forms.ToolStripMenuItem("Release on top", null, (_, _) =>
        {
            if (_main!.ViewModel.OnTopReleased) _main.ViewModel.PutOnTopBack();
            else _main.ViewModel.ReleaseOnTop();
        })
        { ToolTipText = "Takes every WoW window off \"always on top\" now. Click again (or Re-arrange) to put it back." };
        menu.Items.Add(releaseItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        // Start / Stop placing windows, the same as the button on the main screen.
        _pauseItem = new Forms.ToolStripMenuItem("Start placing windows", null, (_, _) => Run(_main!.ViewModel.PauseCommand));
        menu.Items.Add(_pauseItem);
        // Windows' hover-to-activate (a Windows setting; the app sends no input). Ticked = on, as Windows has it now.
        _hoverItem = new Forms.ToolStripMenuItem("Hover to activate windows", null, (_, _) =>
        {
            var hover = _main!.ViewModel.Hover;
            hover.Enabled = !hover.Enabled;
        });
        menu.Items.Add(_hoverItem);
        // Window swap (Settings › Advanced): only shown while its hotkeys are on
        var homeItem = new Forms.ToolStripMenuItem("Back to home layout", null, (_, _) => _main!.ViewModel.RunSwapAction(Core.SwapActions.Home));
        var swapOffItem = new Forms.ToolStripMenuItem("Disable swap hotkeys", null, (_, _) => _main!.ViewModel.SwapHotkeysEnabled = false);
        menu.Items.Add(homeItem);
        menu.Items.Add(swapOffItem);
        // Layout hotkeys (Settings › Advanced): the layout in use and a way to turn them off, while they are on
        var layoutItem = new Forms.ToolStripMenuItem("Layout") { Enabled = false };
        var layoutOffItem = new Forms.ToolStripMenuItem("Disable layout hotkeys", null, (_, _) => _main!.ViewModel.LayoutHotkeysEnabled = false);
        menu.Items.Add(layoutItem);
        menu.Items.Add(layoutOffItem);
        void UpdateItems()
        {
            _pauseItem.Text = _main!.ViewModel.Paused ? "Start placing windows" : "Stop placing windows";
            releaseItem.Checked = _main.ViewModel.OnTopReleased;
            _main.ViewModel.Hover.Refresh();
            _hoverItem.Checked = _main.ViewModel.Hover.Enabled;
            homeItem.Visible = swapOffItem.Visible = _main.ViewModel.SwapHotkeysEnabled;
            homeItem.Enabled = _main.ViewModel.IsSwapped;
            layoutItem.Visible = layoutOffItem.Visible = _main.ViewModel.LayoutHotkeysEnabled;
            layoutItem.Text = "Layout: " + _main.ViewModel.CurrentLayoutText;
        }
        menu.Opening += (_, _) =>
        {
            if (_main is { ViewModel.Busy: false }) _main.ViewModel.RefreshWindows();   // up to date also with the reduced tray tick
            UpdateItems();
        };
        if (_main is not null) UpdateItems();
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Report a problem…", null, (_, _) =>
        {
            ShowMain();
            _main!.ViewModel.SelectedTab = ViewModels.AppTab.Help;
            Run(_main.ViewModel.ReportProblemCommand);
        });
        menu.Items.Add("Quit", null, (_, _) => Shutdown());
        TrayMenuStyle.Apply(menu);
        return menu;
    }

    private static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null)) command.Execute(null);
    }

    private void ShowMain()
    {
        if (_main is null)
        {
            // still starting: the first-run screen is open, perhaps behind another window
            foreach (Window w in Windows) if (w.IsVisible) BringUp(w);
            return;
        }
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        BringUp(_main);
    }

    /// <summary>Our own window, opened by the user: fine to activate. When Windows refuses, it at least comes above the others.</summary>
    private static void BringUp(Window window)
    {
        if (window.Activate()) return;
        window.Topmost = true;
        window.Topmost = false;
    }

    /// <summary>After a failed start: no dead icon by the clock.</summary>
    internal void RemoveTray()
    {
        if (_tray is null) return;
        _tray.Visible = false;
        _tray.Dispose();
        _tray = null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!Updater.RestartingForUpdate) _main?.ViewModel.Hover.OnAppExit();   // hover off (or the user's own values) on quit
        if (!Updater.RestartingForUpdate) _main?.ViewModel.TaskbarHide.OnAppExit();   // the user's own taskbar setting back (kept while it only restarts)
        _main?.ViewModel.Sound.OnAppExit();   // every WoW client's own mixer volume back (also before an update restart)
        _main?.ViewModel.Performance.OnAppExit();
        _main?.ViewModel.RestoreTitlesOnExit();
        _main?.ViewModel.ClosePreviewsOnExit();   // WoW windows get their own titles back   // Efficiency mode, priorities and graphics preference back
        _main?.ViewModel.DisposeHotkeys();
        _main?.ViewModel.StopMeasuringWrites();
        RemoveTray();
        _instance?.Dispose();
        Demo.End();
        base.OnExit(e);
    }
}
