namespace WoWBoxer.Layouts.Core;

/// <summary>Tells a changed taskbar (hidden, shown, moved) from changed monitors.</summary>
public static class WorkAreas
{
    /// <summary>The same monitors, sizes, places and scaling; only a usable area (without the taskbar) is different.</summary>
    public static bool OnlyTheseChanged(IReadOnlyList<MonitorInfo> before, IReadOnlyList<MonitorInfo> now) =>
        before.Count == now.Count && !before.SequenceEqual(now)
        && before.Zip(now).All(p => p.First with { WorkArea = p.Second.WorkArea } == p.Second);
}
