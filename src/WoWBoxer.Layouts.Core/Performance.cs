using System.Globalization;
using System.Text.RegularExpressions;

namespace WoWBoxer.Layouts.Core;

/// <summary>
/// WoW's Max Background FPS (<c>maxFPSBk</c>, <c>useMaxFPSBk</c> in the install's Config.wtf): what to suggest for a
/// squad, and the text changes. Written only while every client of the install is closed (UiScaleFix.EditConfig, backup).
/// </summary>
public static class BackgroundFps
{
    /// <summary>Never suggest less: below 30 FPS followers' casts and movement visibly lag (WoWBoxer's video).</summary>
    public const int Minimum = 30;
    public const int Maximum = 60;

    /// <summary>
    /// A background limit for <paramref name="clients"/> windows: about 120 frames shared by the clients in the
    /// background, at least 30 and at most 60, in steps of 5. 2 → 60, 3 → 60, 4 → 40, 5 and more → 30.
    /// </summary>
    public static int Suggest(int clients)
    {
        var background = Math.Max(1, clients - 1);
        var fps = (int)Math.Floor(120.0 / background / 5) * 5;
        return Math.Clamp(fps, Minimum, Maximum);
    }

    /// <summary>The config text with the limit on and set to <paramref name="fps"/> (other lines stay).</summary>
    public static string WithFps(string text, int fps) =>
        WowConfig.WithValue(WowConfig.WithValue(text, "useMaxFPSBk", "1"), "maxFPSBk", Math.Max(Minimum, fps).ToString(CultureInfo.InvariantCulture));

    /// <summary>The background FPS lines as they were in <paramref name="original"/> (the backup): put back, or removed when the backup had none.</summary>
    public static string WithOriginal(string text, string original)
    {
        var before = WowConfig.Parse(original);
        foreach (var name in new[] { "useMaxFPSBk", "maxFPSBk" })
            text = before.TryGetValue(name, out var v) ? WowConfig.WithValue(text, name, v) : WowConfig.WithoutValue(text, name);
        return text;
    }
}

/// <summary>
/// Windows' per-app graphics preference (<c>HKCU\Software\Microsoft\DirectX\UserGpuPreferences</c>, value = exe path,
/// data like <c>"GpuPreference=2;"</c>; 2 = high performance). Other keys in the same value stay.
/// </summary>
public static partial class GpuPreference
{
    public const string HighPerformance = "GpuPreference=2;";

    public static bool IsHighPerformance(string? value) => value is not null && Preference().Match(value) is { Success: true } m && m.Groups[1].Value == "2";

    /// <summary>The value with GpuPreference=2 (replacing another preference, keeping other keys).</summary>
    public static string WithHighPerformance(string? old)
    {
        if (string.IsNullOrWhiteSpace(old)) return HighPerformance;
        if (Preference().IsMatch(old)) return Preference().Replace(old, "GpuPreference=2;", 1);
        return old.TrimEnd().EndsWith(';') ? old.TrimEnd() + HighPerformance : old.TrimEnd() + ";" + HighPerformance;
    }

    [GeneratedRegex(@"GpuPreference=(\d+);?", RegexOptions.IgnoreCase)]
    private static partial Regex Preference();
}

/// <summary>
/// "Main client priority Above normal": the client in the main slot runs at Above normal, every other client WoWBoxer
/// raised before goes back to the priority it had. No CPU affinity, nothing else.
/// </summary>
public static class MainPriority
{
    /// <summary>Windows' priority classes WoWBoxer uses (the values of System.Diagnostics.ProcessPriorityClass).</summary>
    public const int Normal = 0x20, AboveNormal = 0x8000;

    /// <summary>
    /// What to set: (pid, priority) changes for the clients now, given the main client and the priorities WoWBoxer
    /// changed before (<paramref name="originals"/>: pid → priority before WoWBoxer; updated in place).
    /// </summary>
    public static IReadOnlyList<(uint Pid, int Priority)> Plan(IReadOnlyCollection<uint> clients, uint? main, Dictionary<uint, int> originals, Func<uint, int?> current)
    {
        var changes = new List<(uint, int)>();
        foreach (var pid in originals.Keys.ToList())
        {
            if (pid == main) continue;
            if (clients.Contains(pid)) changes.Add((pid, originals[pid]));   // a follower now: back to what it had
            originals.Remove(pid);
        }
        if (main is { } m && clients.Contains(m) && !originals.ContainsKey(m) && current(m) is { } now && now != AboveNormal)
        {
            originals[m] = now;
            changes.Add((m, AboveNormal));
        }
        return changes;
    }

    /// <summary>Everything back: each client WoWBoxer raised gets its own priority again.</summary>
    public static IReadOnlyList<(uint Pid, int Priority)> RestoreAll(Dictionary<uint, int> originals)
    {
        var changes = originals.Select(kv => (kv.Key, kv.Value)).ToList();
        originals.Clear();
        return changes;
    }
}
