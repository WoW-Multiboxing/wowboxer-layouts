using System.Globalization;
using System.Text;

namespace WoWBoxer.Layouts.Core;

/// <summary>How a Health check row looks: fine, worth knowing, or something to put right.</summary>
public enum HealthLevel { Ok, Info, Warning }

/// <summary>
/// One row of Help › Health check. <paramref name="FixId"/> names what the Fix button does (only where WoWBoxer may fix
/// it itself, on the user's click); null = facts and a how-to only.
/// </summary>
public sealed record HealthRow(string Id, string Title, HealthLevel Level, string Detail, string HowTo = "", string? FixId = null, string? FixLabel = null)
{
    public string LevelText => Level switch { HealthLevel.Ok => "OK", HealthLevel.Info => "Note", _ => "Warning" };
}

/// <summary>Windows' Smart App Control (Windows 11): read from the registry, never changed.</summary>
public enum SmartAppControlState { Unknown, Off, On, Evaluation }

/// <summary>One WoW install, as far as the Health check needs it (from its Config.wtf; read-only).</summary>
/// <param name="Name">"Forever", "Classic Era" …</param>
/// <param name="Exe">The client exe (the Fix writes next to it).</param>
/// <param name="Config">Config.wtf's SET lines (empty when there is no file yet).</param>
/// <param name="Running">Clients of this install that run now.</param>
public sealed record HealthInstall(string Name, string Exe, IReadOnlyDictionary<string, string> Config, int Running);

/// <summary>A running WoW client: whether Windows runs it in Efficiency mode (EcoQoS) and whether it runs as administrator.</summary>
public sealed record HealthClient(uint Pid, string Exe, bool? Efficiency, bool? Elevated);

/// <summary>Everything the Health check looks at. Gathered read-only by the app; the rules below are pure (unit-tested).</summary>
public sealed record HealthFacts
{
    public IReadOnlyList<HealthInstall> Installs { get; init; } = [];
    public IReadOnlyList<HealthClient> Clients { get; init; } = [];
    public bool AppElevated { get; init; }
    public IReadOnlyList<MonitorInfo> Monitors { get; init; } = [];
    public SmartAppControlState SmartAppControl { get; init; }
    /// <summary>The action-bar verdict of the current layout: null = nothing to say (no layout, game not known).</summary>
    public (int Fit, int Count, string Text)? ActionBars { get; init; }
    /// <summary>Graphics cards (adapter names, without Microsoft's basic display driver).</summary>
    public IReadOnlyList<string> Gpus { get; init; } = [];
    /// <summary>Windows' graphics preference per WoW exe (lower-case path → "GpuPreference=2;"; missing = Windows decides).</summary>
    public IReadOnlyDictionary<string, string> GpuPreferences { get; init; } = new Dictionary<string, string>();
    /// <summary>Settings › Performance › Keep WoW out of Efficiency mode is on.</summary>
    public bool KeepOutOfEfficiency { get; init; }
}

/// <summary>The Health check's rules: facts in, rows out. Never changes anything; the Fix buttons are the app's.</summary>
public static class HealthCheck
{
    /// <summary>The fix that writes plain Windowed into an install's Config.wtf (followed by the exe path).</summary>
    public const string FixWindowed = "windowed:";
    /// <summary>Opens Settings › Performance.</summary>
    public const string FixPerformance = "performance";
    /// <summary>Turns on "Keep WoW out of Efficiency mode".</summary>
    public const string FixEfficiency = "efficiency";

    /// <summary>WoW's background frame rate below this is too low for followers (WoWBoxer's video: 30 or more).</summary>
    public const int MinBackgroundFps = 30;

    public static IReadOnlyList<HealthRow> Rows(HealthFacts facts)
    {
        var rows = new List<HealthRow>();
        rows.AddRange(DisplayMode(facts.Installs));
        rows.Add(Admin(facts));
        rows.Add(Scaling(facts.Monitors));
        rows.Add(SmartApp(facts.SmartAppControl));
        if (facts.ActionBars is { } bars) rows.Add(ActionBarRow(bars));
        rows.AddRange(BackgroundFps(facts.Installs));
        rows.Add(Efficiency(facts.Clients, facts.KeepOutOfEfficiency));
        rows.Add(Gpu(facts));
        return rows;
    }

    /// <summary>Windowed vs Windowed (Fullscreen) vs Fullscreen, per install (gxWindow / gxMaximize in Config.wtf).</summary>
    public static IEnumerable<HealthRow> DisplayMode(IReadOnlyList<HealthInstall> installs)
    {
        foreach (var i in installs)
        {
            var id = "display|" + i.Exe.ToLowerInvariant();
            var title = $"Display mode – {i.Name}";
            i.Config.TryGetValue("gxWindow", out var window);
            i.Config.TryGetValue("gxMaximize", out var maximize);
            var mode = window == "0" ? "Fullscreen" : maximize == "1" ? "Windowed (Fullscreen)" : "Windowed";
            if (mode == "Windowed")
            {
                yield return new HealthRow(id, title, HealthLevel.Ok, "Windowed – WoWBoxer can place these windows.");
                continue;
            }
            var detail = $"{mode}: WoW keeps these windows full screen, so WoWBoxer cannot place them.";
            if (i.Running > 0)
                yield return new HealthRow(id, title, HealthLevel.Warning, detail,
                    $"In each client: Options › Graphics › Display Mode › Windowed. Or close all {i.Name} clients ({i.Running} open) and press Fix here – WoW rewrites Config.wtf when a client closes.");
            else
                yield return new HealthRow(id, title, HealthLevel.Warning, detail,
                    "Fix writes plain Windowed into this install's Config.wtf (a backup is kept). Or in game: Options › Graphics › Display Mode › Windowed.",
                    FixWindowed + i.Exe, "Make windowed");
        }
    }

    /// <summary>UIPI: a client started as administrator cannot be moved by a WoWBoxer that is not.</summary>
    public static HealthRow Admin(HealthFacts facts)
    {
        var elevated = facts.Clients.Count(c => c.Elevated == true);
        if (elevated > 0 && !facts.AppElevated)
            return new HealthRow("admin", "Administrator rights", HealthLevel.Warning,
                $"{elevated} WoW client(s) run as administrator and WoWBoxer does not, so Windows does not let WoWBoxer move them.",
                "Close WoW and Battle.net, then start Battle.net normally (not \"Run as administrator\"; also check Battle.net.exe › Properties › Compatibility). WoWBoxer never asks for administrator rights.");
        if (facts.AppElevated && facts.Clients.Any(c => c.Elevated == false))
            return new HealthRow("admin", "Administrator rights", HealthLevel.Info,
                "WoWBoxer runs as administrator, the clients do not. That works, but it is not needed.",
                "Start WoWBoxer normally next time.");
        return new HealthRow("admin", "Administrator rights", HealthLevel.Ok,
            facts.Clients.Count == 0 ? "No client open – checked again when one is." : "WoWBoxer and the clients run with the same rights.");
    }

    /// <summary>Windows display scaling per monitor: facts and what they mean for small windows.</summary>
    public static HealthRow Scaling(IReadOnlyList<MonitorInfo> monitors)
    {
        if (monitors.Count == 0) return new HealthRow("scaling", "Display scaling", HealthLevel.Info, "Windows reports no monitors.");
        var text = string.Join(" · ", monitors.Select(m => $"monitor {m.Index}: {m.ScalePercent} %"));
        if (monitors.All(m => m.ScalePercent == 100))
            return new HealthRow("scaling", "Display scaling", HealthLevel.Ok, text + ". Window sizes in WoWBoxer are real pixels.");
        var scaled = monitors.Where(m => m.ScalePercent != 100).ToList();
        var example = scaled[0];
        var w = (int)Math.Round(870 * 100.0 / example.ScalePercent);
        var h = (int)Math.Round(696 * 100.0 / example.ScalePercent);
        return new HealthRow("scaling", "Display scaling", HealthLevel.Info,
            $"{text}. WoWBoxer places windows in real pixels and WoW draws in real pixels, so scaling does not change the layout. It does make WoWBoxer's own window and text bigger.",
            $"A follower of 870×696 pixels on monitor {example.Index} looks as big as {w}×{h} would at 100 %. If its UI is too small to read, raise UI Scale in game or make the window bigger – Windows' scaling does not change it.");
    }

    /// <summary>Smart App Control: read-only, with what its block (0x800711C7) means.</summary>
    public static HealthRow SmartApp(SmartAppControlState state) => state switch
    {
        SmartAppControlState.On => new HealthRow("sac", "Smart App Control", HealthLevel.Info,
            "On. Windows may block programs it does not know yet, such as a new WoWBoxer version before it is signed.",
            "If Windows says \"An Application Control policy has blocked this file\" (0x800711C7) when WoWBoxer starts or updates, Smart App Control blocked it. WoWBoxer does not change this setting: Windows Security › App & browser control › Smart App Control. Turning it off cannot be undone without resetting Windows."),
        SmartAppControlState.Evaluation => new HealthRow("sac", "Smart App Control", HealthLevel.Info,
            "In evaluation mode: Windows watches which programs you use and may turn it on later.",
            "If WoWBoxer is ever blocked with 0x800711C7 (\"An Application Control policy has blocked this file\"), this is why. Windows Security › App & browser control › Smart App Control."),
        SmartAppControlState.Off => new HealthRow("sac", "Smart App Control", HealthLevel.Ok, "Off – it does not block WoWBoxer."),
        _ => new HealthRow("sac", "Smart App Control", HealthLevel.Ok, "Not on this Windows (or not readable)."),
    };

    public static HealthRow ActionBarRow((int Fit, int Count, string Text) bars) =>
        bars.Fit >= bars.Count
            ? new HealthRow("bars", "Action bars and UI Scale", HealthLevel.Ok, bars.Text)
            : new HealthRow("bars", "Action bars and UI Scale", HealthLevel.Warning, bars.Text,
                "Settings › Action bar › Fix action bar now (all clients closed), or the WoWBoxer AddOn, which fits the bars in each window.");

    /// <summary>Max Background FPS per install (maxFPSBk / useMaxFPSBk in Config.wtf).</summary>
    public static IEnumerable<HealthRow> BackgroundFps(IReadOnlyList<HealthInstall> installs)
    {
        foreach (var i in installs)
        {
            var id = "bgfps|" + i.Exe.ToLowerInvariant();
            var title = $"Max Background FPS – {i.Name}";
            var (on, fps) = ReadBackgroundFps(i.Config);
            if (!on)
                yield return new HealthRow(id, title, HealthLevel.Ok, "Off: windows in the background run as fast as the active one.",
                    "With many clients the PC may run hot; Settings › Performance can set a limit.");
            else if (fps is null)
                yield return new HealthRow(id, title, HealthLevel.Ok, "WoW's default.", "", FixPerformance, "Performance…");
            else if (fps < MinBackgroundFps)
                yield return new HealthRow(id, title, HealthLevel.Warning,
                    $"{fps} FPS: followers update slowly, so their casts, health bars and movement lag behind.",
                    $"Use {MinBackgroundFps} or more: Settings › Performance (all clients of this install closed), or in game Options › Graphics › Max Background FPS.",
                    FixPerformance, "Performance…");
            else
                yield return new HealthRow(id, title, HealthLevel.Ok, $"{fps} FPS.");
        }
    }

    /// <summary>(limit on, FPS) from Config.wtf: useMaxFPSBk missing = on (WoW's default); maxFPSBk missing = WoW's default.</summary>
    public static (bool On, int? Fps) ReadBackgroundFps(IReadOnlyDictionary<string, string> config)
    {
        var on = !config.TryGetValue("useMaxFPSBk", out var use) || use != "0";
        int? fps = config.TryGetValue("maxFPSBk", out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
        return (on, fps);
    }

    /// <summary>Efficiency mode (EcoQoS) on the WoW processes.</summary>
    public static HealthRow Efficiency(IReadOnlyList<HealthClient> clients, bool keepOut)
    {
        var slowed = clients.Count(c => c.Efficiency == true);
        if (slowed > 0)
            return new HealthRow("efficiency", "Efficiency mode", HealthLevel.Warning,
                $"{slowed} of {clients.Count} WoW client(s) run in Efficiency mode: Windows slows them down (low CPU speed, efficient cores), so followers lag.",
                keepOut ? "WoWBoxer's switch is on and puts them back within a few seconds." : "Fix turns on Settings › Performance › Keep WoW out of Efficiency mode (only WoW's processes; off again with the switch).",
                keepOut ? null : FixEfficiency, keepOut ? null : "Keep WoW out");
        return new HealthRow("efficiency", "Efficiency mode", HealthLevel.Ok,
            clients.Count == 0 ? "No client open – checked again when one is." : "No WoW client is in Efficiency mode.",
            keepOut ? "" : "Windows can still slow down windows in the background on some PCs; Settings › Performance › Keep WoW out of Efficiency mode stops that.");
    }

    /// <summary>Graphics card preference, only when the PC has two or more.</summary>
    public static HealthRow Gpu(HealthFacts facts)
    {
        if (facts.Gpus.Count < 2)
            return new HealthRow("gpu", "Graphics card", HealthLevel.Ok, facts.Gpus.Count == 1 ? $"One graphics card: {facts.Gpus[0]}." : "One graphics card.");
        var exes = facts.Installs.Select(i => i.Exe.ToLowerInvariant()).Distinct().ToList();
        var notSet = exes.Count(e => !facts.GpuPreferences.TryGetValue(e, out var v) || !v.Contains("GpuPreference=2", StringComparison.OrdinalIgnoreCase));
        if (exes.Count > 0 && notSet == 0)
            return new HealthRow("gpu", "Graphics card", HealthLevel.Ok, $"{facts.Gpus.Count} graphics cards; WoW is set to the high-performance one.");
        return new HealthRow("gpu", "Graphics card", HealthLevel.Info,
            $"{facts.Gpus.Count} graphics cards ({string.Join(", ", facts.Gpus)}). Windows picks one for WoW by itself.",
            "Settings › Performance can set WoW to the high-performance card (Windows' own graphics setting; the old value is kept).",
            FixPerformance, "Performance…");
    }

    /// <summary>The rows as plain text, for Diagnose and Report a problem.</summary>
    public static string Text(IEnumerable<HealthRow> rows)
    {
        var sb = new StringBuilder();
        foreach (var r in rows)
            sb.Append(r.LevelText).Append(" · ").Append(r.Title).Append(": ").Append(r.Detail).Append('\n');
        return sb.ToString();
    }

    /// <summary>One line for the short report: "2 warnings (Display mode – Forever, Efficiency mode)" or "all OK".</summary>
    public static string Summary(IReadOnlyList<HealthRow> rows)
    {
        var warn = rows.Where(r => r.Level == HealthLevel.Warning).ToList();
        return warn.Count == 0 ? $"all OK ({rows.Count} checks)" : $"{warn.Count} warning(s): {string.Join(", ", warn.Select(r => r.Title))}";
    }
}
