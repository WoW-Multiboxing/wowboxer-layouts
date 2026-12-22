using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.Cli;

/// <summary>
/// wbx taskbartest: "Hide the Windows taskbar" against the real taskbar, with the app's own code (TaskbarHiding +
/// Taskbar). Switches it for a few seconds, checks that every monitor's work area follows, and puts the user's own state
/// back – also when it fails or is cancelled. Touches no window.
/// </summary>
internal static class TaskbarTest
{
    public static async Task<int> RunAsync(Log log, CancellationToken cancel)
    {
        ITaskbar bar = new Taskbar();
        if (bar.AutoHides() is not { } own)
        {
            log.Warn("No Windows taskbar here.");
            return 1;
        }
        var before = MonitorReader.GetMonitors();
        Show(log, $"Your own state: {(own ? "hides itself" : "always shown")}", before);
        bool? saved = null;
        var hiding = new TaskbarHiding(bar, () => saved, v => saved = v);
        var ok = true;
        try
        {
            // from "always shown" also on a PC whose taskbar hides already
            if (own && !bar.SetAutoHide(false)) return Fail(log, "Windows did not show the taskbar.");
            if (own) await Settled(cancel);
            var shown = MonitorReader.GetMonitors();
            ok &= Check(log, "hide accepted, own state saved", hiding.Hide() && saved == false && bar.AutoHides() == true);
            await Settled(cancel);
            var hidden = MonitorReader.GetMonitors();
            Show(log, "Hidden", hidden);
            ok &= Check(log, "every work area is the full screen", hidden.All(m => m.WorkArea == m.Bounds));
            ok &= Check(log, "only work areas changed", WorkAreas.OnlyTheseChanged(shown, hidden));
            ok &= Check(log, "put back accepted, nothing left to restore", hiding.PutBack() && saved is null && bar.AutoHides() == false);
            await Settled(cancel);
            var back = MonitorReader.GetMonitors();
            Show(log, "Put back", back);
            ok &= Check(log, "work areas as before", back.SequenceEqual(shown));
        }
        finally
        {
            if (bar.AutoHides() != own) bar.SetAutoHide(own);
        }
        return ok ? 0 : 1;
    }

    private static Task Settled(CancellationToken cancel) => Task.Delay(2000, cancel);

    private static void Show(Log log, string title, IReadOnlyList<MonitorInfo> monitors)
    {
        log.Info(title);
        foreach (var m in monitors) log.Info($"  monitor {m.Index}: screen {m.Bounds}  work area {m.WorkArea}");
    }

    private static bool Check(Log log, string name, bool pass)
    {
        if (pass) log.Info("ok    " + name);
        else log.Warn("FAIL  " + name);
        return pass;
    }

    private static int Fail(Log log, string text)
    {
        log.Warn(text);
        return 1;
    }
}
