using System.Diagnostics;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>Real Windows counters: of two real processes, the one that wrote an account's files is found.</summary>
public class ClientWriteSamplerTests
{
    [Fact]
    public async Task Finds_the_process_that_wrote_the_files()
    {
        var folder = Directory.CreateTempSubdirectory("wbx-writes-").FullName;
        // the writer waits, writes 3 MB in two files and stays open; the other one only waits
        using var writer = Start($"Start-Sleep 3; [IO.File]::WriteAllBytes('{folder}\\a.lua', (New-Object byte[] 2000000)); [IO.File]::WriteAllBytes('{folder}\\WoWBoxer.lua', (New-Object byte[] 1000000)); Start-Sleep 60");
        using var other = Start("Start-Sleep 60");
        try
        {
            ClientKey Key(Process p) => new((uint)p.Id, ProcessInfo.StartTime((uint)p.Id)!.Value.Ticks);
            using var sampler = new ClientWriteSampler();
            sampler.Follow([Key(other), Key(writer)]);
            var file = new FileInfo(Path.Combine(folder, "WoWBoxer.lua"));
            for (var i = 0; i < 150 && !(file.Exists && file.Length == 1_000_000); i++)
            {
                await Task.Delay(200);
                file.Refresh();
            }
            await Task.Delay(1000);
            file.Refresh();
            var save = ClientAccounts.SaveAt(file.LastWriteTimeUtc, new DirectoryInfo(folder).EnumerateFiles().Select(f => (f.LastWriteTimeUtc, f.Length)))!.Value;
            Assert.Equal(3_000_000, save.Bytes);
            Assert.Equal(Key(writer), ClientAccounts.WriterOf(save, sampler.Samples()));
        }
        finally
        {
            writer.Kill();
            other.Kill();
            writer.WaitForExit();
            Directory.Delete(folder, true);
        }
    }

    private static Process Start(string script) => Process.Start(new ProcessStartInfo("powershell.exe") { ArgumentList = { "-NoProfile", "-Command", script }, CreateNoWindow = true, UseShellExecute = false })!;
}
