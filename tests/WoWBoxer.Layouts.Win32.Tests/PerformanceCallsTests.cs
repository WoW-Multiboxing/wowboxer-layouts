using System.Diagnostics;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>The Performance switches' Windows calls, on a throwaway process and a made-up exe path – never on WoW.</summary>
public class PerformanceCallsTests
{
    private static Process Child() => Process.Start(new ProcessStartInfo("ping.exe", "-n 30 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;

    [Fact]
    public void Efficiency_mode_can_be_kept_off_and_handed_back()
    {
        using var p = Child();
        try
        {
            var pid = (uint)p.Id;
            Assert.True(ProcessPower.SetKeepOut(pid, true));
            Assert.False(ProcessPower.IsEfficiencyMode(pid));
            Assert.True(ProcessPower.SetKeepOut(pid, false));
        }
        finally
        {
            p.Kill();
        }
    }

    [Fact]
    public void Priority_goes_up_and_back()
    {
        using var p = Child();
        try
        {
            var pid = (uint)p.Id;
            var before = ProcessPriority.Get(pid);
            Assert.True(ProcessPriority.Set(pid, MainPriority.AboveNormal));
            Assert.Equal(MainPriority.AboveNormal, ProcessPriority.Get(pid));
            Assert.True(ProcessPriority.Set(pid, before!.Value));
            Assert.Equal(before, ProcessPriority.Get(pid));
        }
        finally
        {
            p.Kill();
        }
    }

    [Fact]
    public void Gpu_preference_is_written_and_removed()
    {
        var exe = $@"C:\WoWBoxerTest\{Guid.NewGuid():N}\Wow.exe";
        try
        {
            Assert.Null(GpuSettings.Read(exe));
            Assert.True(GpuSettings.Write(exe, GpuPreference.WithHighPerformance(null)));
            Assert.Equal("GpuPreference=2;", GpuSettings.Read(exe));
            Assert.True(SystemFacts.GpuPreferences().ContainsKey(exe.ToLowerInvariant()));
        }
        finally
        {
            GpuSettings.Write(exe, null);
        }
        Assert.Null(GpuSettings.Read(exe));
    }

    [Fact]
    public void System_facts_read_without_errors()
    {
        _ = SystemFacts.SmartAppControl();
        _ = SystemFacts.Gpus();   // a CI machine may have none
        Assert.All(SystemFacts.WowClients(), c => Assert.True(c.Pid > 0));
    }
}
