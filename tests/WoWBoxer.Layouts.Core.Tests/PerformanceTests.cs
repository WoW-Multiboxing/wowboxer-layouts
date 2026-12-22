namespace WoWBoxer.Layouts.Core.Tests;

public class PerformanceTests
{
    [Theory]
    [InlineData(1, 60)]
    [InlineData(2, 60)]
    [InlineData(3, 60)]
    [InlineData(4, 40)]
    [InlineData(5, 30)]
    [InlineData(10, 30)]
    public void Background_fps_suggestion_is_never_below_30(int clients, int expected) => Assert.Equal(expected, BackgroundFps.Suggest(clients));

    [Fact]
    public void Writing_background_fps_turns_the_limit_on_and_keeps_other_lines()
    {
        var text = "SET gxMaximize \"0\"\r\nSET maxFPSBk \"8\"\r\n";
        var updated = BackgroundFps.WithFps(text, 45);
        var values = WowConfig.Parse(updated);
        Assert.Equal("45", values["maxFPSBk"]);
        Assert.Equal("1", values["useMaxFPSBk"]);
        Assert.Equal("0", values["gxMaximize"]);
        Assert.Equal("30", WowConfig.Parse(BackgroundFps.WithFps(text, 10))["maxFPSBk"]);   // never below 30
    }

    [Fact]
    public void Put_back_restores_the_backup_lines_or_removes_them()
    {
        var now = BackgroundFps.WithFps("SET gxMaximize \"0\"\n", 45);
        Assert.DoesNotContain("FPSBk", BackgroundFps.WithOriginal(now, "SET gxMaximize \"0\"\n"));
        var restored = WowConfig.Parse(BackgroundFps.WithOriginal(now, "SET maxFPSBk \"20\"\n"));
        Assert.Equal("20", restored["maxFPSBk"]);
        Assert.False(restored.ContainsKey("useMaxFPSBk"));
    }

    [Theory]
    [InlineData(null, "GpuPreference=2;")]
    [InlineData("", "GpuPreference=2;")]
    [InlineData("GpuPreference=1;", "GpuPreference=2;")]
    [InlineData("SwapEffectUpgradeEnable=1;", "SwapEffectUpgradeEnable=1;GpuPreference=2;")]
    [InlineData("GpuPreference=0;SwapEffectUpgradeEnable=1;", "GpuPreference=2;SwapEffectUpgradeEnable=1;")]
    public void Gpu_preference_keeps_other_keys(string? old, string expected)
    {
        Assert.Equal(expected, GpuPreference.WithHighPerformance(old));
        Assert.True(GpuPreference.IsHighPerformance(expected));
    }

    [Fact]
    public void Main_priority_follows_the_main_slot_and_gives_back_the_old_priority()
    {
        var originals = new Dictionary<uint, int>();
        var priorities = new Dictionary<uint, int> { [1] = MainPriority.Normal, [2] = MainPriority.Normal, [3] = 0x4000 /* below normal */ };
        int? Current(uint pid) => priorities.TryGetValue(pid, out var p) ? p : null;
        void Apply(IEnumerable<(uint Pid, int Priority)> changes)
        {
            foreach (var (pid, p) in changes) priorities[pid] = p;
        }

        Apply(MainPriority.Plan([1, 2, 3], 1, originals, Current));
        Assert.Equal(MainPriority.AboveNormal, priorities[1]);
        Assert.Equal(MainPriority.Normal, priorities[2]);

        // swap: client 3 is the main now; 1 gets its own priority back, 3 is raised from below normal
        Apply(MainPriority.Plan([1, 2, 3], 3, originals, Current));
        Assert.Equal(MainPriority.Normal, priorities[1]);
        Assert.Equal(MainPriority.AboveNormal, priorities[3]);

        Assert.Empty(MainPriority.Plan([1, 2, 3], 3, originals, Current));   // nothing new

        Apply(MainPriority.RestoreAll(originals));
        Assert.Equal(0x4000, priorities[3]);
        Assert.Empty(originals);
    }

    [Fact]
    public void A_closed_main_client_is_forgotten()
    {
        var originals = new Dictionary<uint, int> { [7] = MainPriority.Normal };
        Assert.Empty(MainPriority.Plan([1], null, originals, _ => MainPriority.Normal));
        Assert.Empty(originals);
    }
}
