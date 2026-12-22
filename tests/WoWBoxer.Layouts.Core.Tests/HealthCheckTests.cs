namespace WoWBoxer.Layouts.Core.Tests;

public class HealthCheckTests
{
    private static HealthInstall Install(int running = 0, params (string, string)[] config) =>
        new("Forever", @"C:\Games\World of Warcraft\_forever_\Wow.exe", config.ToDictionary(c => c.Item1, c => c.Item2), running);

    private static MonitorInfo Monitor(int index, int dpi) => new(index, $@"\\.\DISPLAY{index}", index == 1, new PixelRect(0, 0, 2560, 1440), new PixelRect(0, 0, 2560, 1392), dpi);

    [Fact]
    public void Plain_windowed_is_ok()
    {
        var row = HealthCheck.DisplayMode([Install(0, ("gxWindow", "1"), ("gxMaximize", "0"))]).Single();
        Assert.Equal(HealthLevel.Ok, row.Level);
        Assert.Null(row.FixId);
    }

    [Fact]
    public void Windowed_fullscreen_with_closed_clients_offers_the_fix()
    {
        var row = HealthCheck.DisplayMode([Install(0, ("gxMaximize", "1"))]).Single();
        Assert.Equal(HealthLevel.Warning, row.Level);
        Assert.Equal(HealthCheck.FixWindowed + @"C:\Games\World of Warcraft\_forever_\Wow.exe", row.FixId);
        Assert.Contains("Windowed (Fullscreen)", row.Detail);
    }

    [Fact]
    public void Windowed_fullscreen_with_running_clients_has_no_fix_only_a_how_to()
    {
        var row = HealthCheck.DisplayMode([Install(3, ("gxMaximize", "1"))]).Single();
        Assert.Equal(HealthLevel.Warning, row.Level);
        Assert.Null(row.FixId);
        Assert.Contains("3 open", row.HowTo);
    }

    [Fact]
    public void Fullscreen_is_a_warning_too() =>
        Assert.Contains("Fullscreen", HealthCheck.DisplayMode([Install(0, ("gxWindow", "0"))]).Single().Detail);

    [Fact]
    public void Elevated_clients_with_a_normal_app_are_a_warning()
    {
        var facts = new HealthFacts { Clients = [new HealthClient(1, "Wow.exe", false, true), new HealthClient(2, "Wow.exe", false, false)] };
        var row = HealthCheck.Admin(facts);
        Assert.Equal(HealthLevel.Warning, row.Level);
        Assert.StartsWith("1 WoW client", row.Detail);
        Assert.Equal(HealthLevel.Ok, HealthCheck.Admin(new HealthFacts { Clients = [new HealthClient(1, "Wow.exe", false, false)] }).Level);
        Assert.Equal(HealthLevel.Info, HealthCheck.Admin(facts with { AppElevated = true }).Level);
    }

    [Fact]
    public void Scaling_explains_what_a_small_window_looks_like()
    {
        Assert.Equal(HealthLevel.Ok, HealthCheck.Scaling([Monitor(1, 96)]).Level);
        var row = HealthCheck.Scaling([Monitor(1, 96), Monitor(2, 120)]);
        Assert.Equal(HealthLevel.Info, row.Level);
        Assert.Contains("monitor 2: 125 %", row.Detail);
        Assert.Contains("696×557", row.HowTo);   // 870×696 at 125 %
    }

    [Fact]
    public void Smart_app_control_names_the_block_code_and_is_never_a_fix()
    {
        var on = HealthCheck.SmartApp(SmartAppControlState.On);
        Assert.Contains("0x800711C7", on.HowTo);
        Assert.Null(on.FixId);
        Assert.Equal(HealthLevel.Ok, HealthCheck.SmartApp(SmartAppControlState.Off).Level);
    }

    [Theory]
    [InlineData(null, null, HealthLevel.Ok)]
    [InlineData("1", "8", HealthLevel.Warning)]
    [InlineData("1", "30", HealthLevel.Ok)]
    [InlineData("0", "8", HealthLevel.Ok)]   // the limit is off
    public void Background_fps_below_30_is_a_warning(string? use, string? fps, HealthLevel expected)
    {
        var config = new List<(string, string)>();
        if (use is not null) config.Add(("useMaxFPSBk", use));
        if (fps is not null) config.Add(("maxFPSBk", fps));
        Assert.Equal(expected, HealthCheck.BackgroundFps([Install(0, [.. config])]).Single().Level);
    }

    [Fact]
    public void Efficiency_mode_offers_the_switch_until_it_is_on()
    {
        List<HealthClient> clients = [new(1, "Wow.exe", true, false), new(2, "Wow.exe", false, false)];
        var row = HealthCheck.Efficiency(clients, keepOut: false);
        Assert.Equal(HealthLevel.Warning, row.Level);
        Assert.Equal(HealthCheck.FixEfficiency, row.FixId);
        Assert.StartsWith("1 of 2", row.Detail);
        Assert.Null(HealthCheck.Efficiency(clients, keepOut: true).FixId);
        Assert.Equal(HealthLevel.Ok, HealthCheck.Efficiency([new(1, "Wow.exe", false, false)], false).Level);
    }

    [Fact]
    public void Gpu_row_only_asks_with_two_cards()
    {
        var exe = @"C:\Games\World of Warcraft\_forever_\Wow.exe";
        var one = new HealthFacts { Gpus = ["Card A"], Installs = [Install()] };
        Assert.Equal(HealthLevel.Ok, HealthCheck.Gpu(one).Level);
        var two = one with { Gpus = ["Card A", "Card B"] };
        Assert.Equal(HealthCheck.FixPerformance, HealthCheck.Gpu(two).FixId);
        var set = two with { GpuPreferences = new Dictionary<string, string> { [exe.ToLowerInvariant()] = "GpuPreference=2;" } };
        Assert.Equal(HealthLevel.Ok, HealthCheck.Gpu(set).Level);
    }

    [Fact]
    public void Rows_cover_every_check_and_the_summary_names_the_warnings()
    {
        var facts = new HealthFacts
        {
            Installs = [Install(0, ("gxMaximize", "1"))],
            Monitors = [Monitor(1, 96)],
            ActionBars = (2, 3, "All action bars fit in 2 of 3 windows."),
        };
        var rows = HealthCheck.Rows(facts);
        Assert.Equal(["display", "admin", "scaling", "sac", "bars", "bgfps", "efficiency", "gpu"], rows.Select(r => r.Id.Split('|')[0]));
        Assert.Equal("2 warning(s): Display mode – Forever, Action bars and UI Scale", HealthCheck.Summary(rows));
        Assert.Contains("Warning · Display mode – Forever: ", HealthCheck.Text(rows));
    }
}
