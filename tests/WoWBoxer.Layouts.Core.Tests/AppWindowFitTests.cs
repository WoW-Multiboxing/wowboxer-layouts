namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>#help 2026-12-08 (Rosenthau, "Window offset after install"): the app window opened partly off-screen.</summary>
public class AppWindowFitTests
{
    // a 1366×768 laptop at 125 %: WPF asks for 1440×900 DIPs = 1800×1125 px, centred on a 1366×728 work area
    private static readonly PixelRect Laptop = new(0, 0, 1366, 728);

    [Fact]
    public void A_window_larger_than_the_screen_is_shrunk_to_the_work_area_with_its_title_bar_on_screen()
    {
        var fit = AppWindowFit.Fit(new PixelRect(-217, -198, 1800, 1125), Laptop);
        Assert.Equal(Laptop, fit);
    }

    [Fact]
    public void A_window_that_fits_stays_where_it_is()
    {
        var w = new PixelRect(100, 50, 1440, 900);
        Assert.Equal(w, AppWindowFit.Fit(w, new PixelRect(0, 0, 2560, 1392)));
    }

    [Fact]
    public void A_window_partly_off_the_top_or_side_moves_in_but_keeps_its_size()
    {
        var fit = AppWindowFit.Fit(new PixelRect(2000, -60, 1440, 900), new PixelRect(0, 0, 2560, 1392));
        Assert.Equal(new PixelRect(1120, 0, 1440, 900), fit);
    }

    [Fact]
    public void Only_the_too_tall_side_changes()
    {
        var fit = AppWindowFit.Fit(new PixelRect(400, -100, 1000, 1000), Laptop);
        Assert.Equal(new PixelRect(366, 0, 1000, 728), fit);
    }

    [Fact]
    public void The_work_area_is_the_monitor_the_window_is_on_else_the_primary()
    {
        IReadOnlyList<MonitorInfo> monitors =
        [
            new(1, "A", true, new PixelRect(0, 0, 2560, 1440), new PixelRect(0, 0, 2560, 1392)),
            new(2, "B", false, new PixelRect(2560, 0, 1366, 768), new PixelRect(2560, 0, 1366, 728)),
        ];
        Assert.Equal(monitors[1].WorkArea, AppWindowFit.WorkAreaFor(new PixelRect(2600, 10, 1200, 700), monitors));
        Assert.Equal(monitors[0].WorkArea, AppWindowFit.WorkAreaFor(new PixelRect(9000, 9000, 800, 600), monitors));
    }
}
