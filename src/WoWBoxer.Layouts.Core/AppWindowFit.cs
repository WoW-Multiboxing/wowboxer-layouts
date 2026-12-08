namespace WoWBoxer.Layouts.Core;

/// <summary>
/// WoWBoxer's own window always opens inside the usable area of its monitor (#help 2026-12-08, Rosenthau: on the first
/// start on a new laptop the title bar and the menu were above the screen, so the window could hardly be moved). The app
/// opens at 1440×900 (at least 1120×700); a small or highly scaled screen has less room than that.
/// </summary>
public static class AppWindowFit
{
    /// <summary>
    /// <paramref name="window"/> made no larger than <paramref name="work"/> and moved the least needed to lie inside it.
    /// Unchanged when it already fits.
    /// </summary>
    public static PixelRect Fit(PixelRect window, PixelRect work)
    {
        if (work.Width <= 0 || work.Height <= 0) return window;
        var w = Math.Min(window.Width, work.Width);
        var h = Math.Min(window.Height, work.Height);
        var x = Math.Clamp(window.X, work.X, work.Right - w);
        var y = Math.Clamp(window.Y, work.Y, work.Bottom - h);
        return new PixelRect(x, y, w, h);
    }

    /// <summary>The monitor work area the window belongs to: the one it overlaps most, else the primary's.</summary>
    public static PixelRect WorkAreaFor(PixelRect window, IReadOnlyList<MonitorInfo> monitors)
    {
        if (monitors.Count == 0) return default;
        static long Overlap(PixelRect a, PixelRect b)
        {
            long w = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X), h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
            return w > 0 && h > 0 ? w * h : 0;
        }
        var best = monitors.OrderByDescending(m => Overlap(window, m.Bounds)).ThenByDescending(m => m.IsPrimary).First();
        return Overlap(window, best.Bounds) > 0 ? best.WorkArea : Monitors.Primary(monitors).WorkArea;
    }
}
