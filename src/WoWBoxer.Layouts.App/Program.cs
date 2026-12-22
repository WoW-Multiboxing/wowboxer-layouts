using Velopack;

namespace WoWBoxer.Layouts.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // A crash is never silent: the log file and a plain message (#help 2026-12-15: "it spins and nothing opens").
        var quiet = args.Any(a => a.Equals("--screenshots", StringComparison.OrdinalIgnoreCase)) || args.Any(a => a.StartsWith("--velo", StringComparison.OrdinalIgnoreCase));
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception error) StartupFailure.Report(error, quiet);
        };
        App? app = null;
        try
        {
            return Run(ref app);
        }
        catch (Exception error)
        {
            app?.RemoveTray();
            StartupFailure.Report(error, quiet);
            return 1;
        }
    }

    private static int Run(ref App? app)
    {
        // Must run first: handles Velopack's install, update and uninstall hooks, then returns.
        // Uninstall: put the user's own hover-to-activate values back if the app changed them.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                ViewModels.HoverViewModel.RestoreOnUninstall();
                ViewModels.TaskbarViewModel.RestoreOnUninstall();   // and their own taskbar auto-hide
                ViewModels.SoundViewModel.RestoreOnUninstall();   // and every WoW client's own mixer volume
                ViewModels.PerformanceViewModel.RestoreOnUninstall();   // and Windows' graphics preference / Efficiency mode for WoW
                ViewModels.MainViewModel.RemoveStartupOnUninstall();   // the "Start with Windows" entry
                LinkProtocol.RemoveOnUninstall();   // the wowboxer:// layout links
            })
            .Run();
        app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
