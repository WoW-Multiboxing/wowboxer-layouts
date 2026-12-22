namespace WoWBoxer.Layouts.Core.Tests;

public class MonitorSetupTests
{
    private static MonitorInfo M(int index, int x, int w, int h, int dpi = 96, bool primary = false) =>
        new(index, $@"\\.\DISPLAY{index}", primary, new PixelRect(x, 0, w, h), new PixelRect(x, 0, w, h - 48), dpi);

    [Fact]
    public void Key_is_left_to_right_with_size_scale_and_primary()
    {
        var desk = new[] { M(1, 0, 2560, 1440, primary: true), M(2, -1920, 1920, 1080, 120) };
        Assert.Equal("2:1920x1080@125|2560x1440@100p", MonitorSetup.Key(desk));
        Assert.Equal("1:1920x1200@150p", MonitorSetup.Key([M(1, 0, 1920, 1200, 144, true)]));
        Assert.Equal("", MonitorSetup.Key([]));
    }

    [Fact]
    public void Moving_a_monitor_up_or_down_is_the_same_setup()
    {
        var a = new[] { M(1, 0, 2560, 1440, primary: true), M(2, 2560, 1920, 1080) };
        var b = new[] { M(1, 0, 2560, 1440, primary: true), new MonitorInfo(2, @"\\.\DISPLAY2", false, new PixelRect(2560, 300, 1920, 1080), new PixelRect(2560, 300, 1920, 1032)) };
        Assert.Equal(MonitorSetup.Key(a), MonitorSetup.Key(b));
    }

    [Fact]
    public void Picks_the_remembered_layout_only_after_a_change()
    {
        var remembered = new Dictionary<string, string> { ["1:1920x1200@150p"] = "preset:overlay", ["2:a|b"] = "saved:Desk" };
        Assert.Equal("preset:overlay", MonitorSetup.Pick(remembered, "2:a|b", "1:1920x1200@150p", "saved:Desk"));
        Assert.Null(MonitorSetup.Pick(remembered, "1:1920x1200@150p", "1:1920x1200@150p", "saved:Desk"));   // no change
        Assert.Null(MonitorSetup.Pick(remembered, "2:a|b", "1:1920x1200@150p", "preset:overlay"));   // already in use
        Assert.Null(MonitorSetup.Pick(remembered, "2:a|b", "3:x", "saved:Desk"));   // never seen
    }

    [Fact]
    public void Remembers_at_most_20_setups()
    {
        var remembered = new Dictionary<string, string>();
        var order = new List<string>();
        for (var i = 0; i < 25; i++) MonitorSetup.Remember(remembered, order, $"k{i}", "preset:side");
        MonitorSetup.Remember(remembered, order, "k5", "preset:grid");
        Assert.Equal(20, remembered.Count);
        Assert.False(remembered.ContainsKey("k4"));
        Assert.Equal("preset:grid", remembered["k5"]);
        Assert.Equal("k5", order[^1]);
    }
}
