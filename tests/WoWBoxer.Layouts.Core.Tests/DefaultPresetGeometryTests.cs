namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>
/// Pins the default presets' window rectangles (1–10 clients, the owner's monitors: 2560×1440 with a 48 px taskbar, plus a
/// 1920×1080 second monitor) with the rules a new layout gets in the app (<see cref="LayoutOptions.Defaults"/>). The Dev
/// build and the normal app run the same preset maths; a change here is a change everyone sees, so it must be deliberate
/// (2026-11-30: a report of "slightly different proportions" in the Dev build turned out to be that layout's own rules).
/// </summary>
public class DefaultPresetGeometryTests
{
    private static readonly IReadOnlyList<MonitorInfo> Monitors =
    [
        new(1, @"\.\DISPLAY1", true, new PixelRect(0, 0, 2560, 1440), new PixelRect(0, 0, 2560, 1392)),
        new(2, @"\.\DISPLAY2", false, new PixelRect(2560, 0, 1920, 1080), new PixelRect(2560, 0, 1920, 1032)),
    ];

    /// <summary>"Side 3: 0,0 1672x1392 | 1672,0 888x696 | …" for every preset, client count and (where it applies) the spanning main.</summary>
    public static IEnumerable<string> Table()
    {
        foreach (var kind in new[] { PresetKind.Side, PresetKind.Overlay, PresetKind.Grid, PresetKind.Dual })
            foreach (var span in new[] { false, true })
                for (var n = Presets.MinClients; n <= Presets.MaxClients; n++)
                {
                    if (span && !Presets.CanSpan(kind, n, 2)) continue;
                    var profile = Presets.Create(kind, n, Monitors, options: LayoutOptions.Defaults, mainSpans: span);
                    var rects = LayoutEngine.Resolve(profile, Monitors).Select(p => p.Rect.ToString());
                    yield return $"{kind}{(span ? "+span" : "")} {n}: {string.Join(" | ", rects)}";
                }
    }

    [Fact]
    public void Main_and_side_with_three_clients()
    {
        var placed = LayoutEngine.Resolve(Presets.Create(PresetKind.Side, 3, Monitors, options: LayoutOptions.Defaults), Monitors);
        Assert.Equal(new PixelRect(0, 0, 1672, 1392), placed[0].Rect);      // followers' game area 4:3 inside their title bars
        Assert.Equal(new PixelRect(1672, 0, 888, 696), placed[1].Rect);
        Assert.Equal(new PixelRect(1672, 696, 888, 696), placed[2].Rect);
    }

    [Fact]
    public void A_new_layout_in_the_app_uses_4_to_3_and_the_cli_keeps_5_to_4()
    {
        Assert.Equal(4.0 / 3, LayoutOptions.Defaults.MinAspect, 6);
        Assert.False(LayoutOptions.Defaults.Borderless);
        Assert.False(LayoutOptions.Defaults.UseTaskbarArea);
        Assert.False(LayoutOptions.Defaults.ResizeNudge);
        Assert.Equal(Geometry.DefaultMinAspect, new LayoutOptions().MinAspect);
        Assert.Empty(LayoutOptions.DifferencesFromDefaults(LayoutOptions.Defaults));
    }

    [Fact]
    public void The_rules_that_differ_from_the_defaults_are_named()
    {
        var dev = LayoutOptions.Defaults with { MinAspect = 1.25, Borderless = true, ResizeNudge = true };
        Assert.Equal(
            ["uses 5:4 windows (standard is 4:3)", "has title bars removed", "nudges each window after placing it"],
            LayoutOptions.DifferencesFromDefaults(dev));
    }

    /// <summary>The line under the layout cards in Setup and in Settings › Window rules: which rules give which text.</summary>
    [Theory]
    [InlineData(4.0 / 3, false, false, false, "")]   // the defaults: no line
    [InlineData(1.25, false, false, false, "This layout uses 5:4 windows (standard is 4:3).")]
    [InlineData(0, false, false, false, "This layout uses any-shape windows (standard is 4:3).")]
    [InlineData(1.6, false, false, false, "This layout uses 1.60:1 windows (standard is 4:3).")]
    [InlineData(4.0 / 3, true, false, false, "This layout has title bars removed.")]
    [InlineData(4.0 / 3, false, true, false, "This layout covers the taskbar.")]
    [InlineData(4.0 / 3, false, false, true, "This layout nudges each window after placing it.")]
    [InlineData(1.25, true, false, false, "This layout uses 5:4 windows (standard is 4:3) and has title bars removed.")]
    [InlineData(1.25, true, true, true, "This layout uses 5:4 windows (standard is 4:3), covers the taskbar, has title bars removed and nudges each window after placing it.")]
    public void The_rules_note_says_what_differs(double minAspect, bool borderless, bool taskbar, bool nudge, string expected)
    {
        var options = LayoutOptions.Defaults with { MinAspect = minAspect, Borderless = borderless, UseTaskbarArea = taskbar, ResizeNudge = nudge };
        Assert.Equal(expected, LayoutOptions.RulesNote(options));
    }

    [Fact]
    public void The_rules_note_names_a_layout_that_does_not_shorten_windows() =>
        Assert.Equal("This layout does not shorten windows that are too narrow.",
            LayoutOptions.RulesNote(LayoutOptions.Defaults with { Fit = Enum.GetValues<FitMode>().First(f => f != LayoutOptions.Defaults.Fit) }));

    [Theory]
    [InlineData(4.0 / 3, 1632, 928)]   // the owner's layout in the normal app (title bars removed)
    [InlineData(1.25, 1690, 870)]      // the same preset in the Dev build's layout: only the narrowest shape differs
    public void The_narrowest_shape_sets_the_main_and_side_proportions(double minAspect, int main, int follower)
    {
        var options = LayoutOptions.Defaults with { MinAspect = minAspect, Borderless = true };
        var placed = LayoutEngine.Resolve(Presets.Create(PresetKind.Side, 3, Monitors, options: options), Monitors);
        Assert.Equal(new PixelRect(0, 0, main, 1392), placed[0].Rect);
        Assert.Equal(new PixelRect(main, 0, follower, 696), placed[1].Rect);
    }

    [Fact]
    public void Every_default_preset_keeps_its_geometry()
    {
        var expected = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "DefaultPresetGeometry.txt")).Where(l => l.Length > 0 && !l.StartsWith('#'));
        Assert.Equal(expected, Table());
    }
}
