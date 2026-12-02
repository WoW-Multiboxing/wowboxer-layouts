namespace WoWBoxer.Layouts.Core;

/// <summary>
/// An "always on top" window must never be larger than its slot (#help 2026-11-30, Rosenthau: with Overlays the small
/// on-top window sometimes ended at full size – the game had snapped it back to its own size – and covered everything,
/// so only Alt+F4 helped). While a window is bigger than its slot it is not kept on top; once it fits again, it is.
/// </summary>
public static class OnTopRule
{
    /// <summary>Pixels a window may be larger than its slot (rounding, a frame pixel) and still count as fitting.</summary>
    public const int Slack = 8;

    /// <summary>
    /// How much wider or taller than its slot a window may be and still stay on top: a client that keeps a slightly larger
    /// size of its own (Forever keeping 4:3: 928 instead of 870 px) still floats where it should; one the game put back
    /// to its full window size does not.
    /// </summary>
    public const double Allowance = 1.25;

    /// <summary>True when <paramref name="window"/> is not much larger than <paramref name="slot"/> (position does not matter).</summary>
    public static bool Fits(PixelRect window, PixelRect slot) =>
        slot.Width <= 0 || slot.Height <= 0
        || (window.Width <= slot.Width * Allowance + Slack && window.Height <= slot.Height * Allowance + Slack);

    /// <summary>
    /// The z-order to give a window now: <paramref name="wanted"/>, except that a window wanting "on top" while it is
    /// larger than its slot (or while the user has released "on top") is not kept on top.
    /// </summary>
    public static ZOrder Effective(ZOrder wanted, PixelRect window, PixelRect slot, bool released = false) =>
        wanted == ZOrder.Top && (released || !Fits(window, slot)) ? ZOrder.Normal : wanted;

    /// <summary>True when the slot wants "on top" but the window is larger than the slot (so it is sent behind the main).</summary>
    public static bool TooBig(ZOrder wanted, PixelRect window, PixelRect slot) => wanted == ZOrder.Top && !Fits(window, slot);
}

/// <summary>
/// Which new client window may take a slot now (#help 2026-11-30, Rosenthau: the main sometimes landed in the small
/// window). Slots go by launch order – the client started first gets slot 1 – but a client that loads faster used to
/// take the main slot because its window appeared first. Now a new window waits while a client of the squad that was
/// started before it has no window yet, for at most <see cref="WaitLimit"/> after that client started.
/// </summary>
public static class LaunchOrder
{
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(90);

    /// <param name="started">When the new window's client started (null: unknown – never waits).</param>
    /// <param name="windowless">Start times of the squad's clients that have no window yet.</param>
    public static bool MustWait(DateTime? started, IEnumerable<DateTime> windowless, DateTime now) =>
        started is { } s && windowless.Any(w => w < s && now - w < WaitLimit);
}
