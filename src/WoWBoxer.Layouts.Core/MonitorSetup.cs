using System.Globalization;

namespace WoWBoxer.Layouts.Core;

/// <summary>
/// The monitor setup as a key – how many monitors, their sizes and scaling, which is the primary, left to right – so
/// WoWBoxer can remember the last layout used with each setup (laptop alone, laptop + desk monitor …) and pick it again
/// when Windows switches to that setup (backlog 5). Positions are left out on purpose: moving a monitor in Windows'
/// display settings is still the same setup.
/// </summary>
public static class MonitorSetup
{
    /// <summary>"2:2560x1440@100p|1920x1080@125" – monitors left to right (then top to bottom), "p" = primary.</summary>
    public static string Key(IReadOnlyList<MonitorInfo> monitors) =>
        monitors.Count == 0 ? "" :
        monitors.Count.ToString(CultureInfo.InvariantCulture) + ":" + string.Join("|", monitors
            .OrderBy(m => m.Bounds.X).ThenBy(m => m.Bounds.Y)
            .Select(m => $"{m.Bounds.Width}x{m.Bounds.Height}@{m.ScalePercent}{(m.IsPrimary ? "p" : "")}"));

    /// <summary>A short text for the notice: "2 monitors (2560×1440 + 1920×1080)".</summary>
    public static string Describe(IReadOnlyList<MonitorInfo> monitors) =>
        $"{monitors.Count} monitor{(monitors.Count == 1 ? "" : "s")} ({string.Join(" + ", monitors.OrderBy(m => m.Bounds.X).Select(m => $"{m.Bounds.Width}×{m.Bounds.Height}"))})";

    /// <summary>
    /// What to switch to after the setup changed from <paramref name="before"/> to <paramref name="now"/>: the layout last
    /// used with the new setup, when there is one and it is not the one in use. Null = stay.
    /// </summary>
    public static string? Pick(IReadOnlyDictionary<string, string> remembered, string before, string now, string? current)
    {
        if (now.Length == 0 || now == before) return null;
        return remembered.TryGetValue(now, out var id) && id.Length > 0 && !string.Equals(id, current, StringComparison.Ordinal) ? id : null;
    }

    /// <summary>Remembers <paramref name="layoutId"/> for <paramref name="key"/> (at most 20 setups; the oldest goes).</summary>
    public static void Remember(Dictionary<string, string> remembered, List<string> order, string key, string layoutId)
    {
        if (key.Length == 0 || layoutId.Length == 0) return;
        remembered[key] = layoutId;
        order.Remove(key);
        order.Add(key);
        while (order.Count > 20)
        {
            remembered.Remove(order[0]);
            order.RemoveAt(0);
        }
    }
}
