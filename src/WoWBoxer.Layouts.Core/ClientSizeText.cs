namespace WoWBoxer.Layouts.Core;

/// <summary>Plain words for a client that keeps its own window size.</summary>
public static class ClientSizeText
{
    /// <summary>"Window 2: the game keeps this window at 928×696 instead of 870×696 …" with what to change.</summary>
    /// <param name="onTop">The slot wants "always on top" (the window is then taken off "on top" while it is too big).</param>
    public static string KeepsSize(int window, PixelRect wanted, PixelRect kept, WowGame game, bool onTop = false)
    {
        var size = wanted.Width > 0 ? $"{kept.Width}×{kept.Height} instead of {wanted.Width}×{wanted.Height}" : $"{kept.Width}×{kept.Height}";
        var text = $"Window {window}: the game keeps putting this window back to {size}, so WoWBoxer stopped resizing it (trying again only makes it flip between the two sizes).";
        var muchBigger = wanted.Width > 0 && kept.Width * kept.Height >= wanted.Width * wanted.Height * 3 / 2 && kept.Height > wanted.Height;
        var hint = muchBigger
            ? " That is the game's own window size (its Resolution setting). Press Re-arrange once the client has loaded; if it jumps back again, set Display Mode = Windowed in that client."
            : wanted.Width > 0 && kept.Width > wanted.Width && kept.Height >= wanted.Height
            ? " It does not get narrower than that: pick a wider layout (Layout › Window rules › Minimum width 4:3), or make that window larger."
            : " In WoW set Display Mode = Windowed, then press Re-arrange.";
        var top = onTop && !OnTopRule.Fits(kept, wanted)
            ? " It is bigger than its slot, so it is not kept on top – it can't cover your main window."
            : "";
        return text + top + hint;
    }

    /// <summary>A window that wants "on top" got larger than its slot after it was placed (the game resized it).</summary>
    public static string TooBigForOnTop(int window, PixelRect slot, PixelRect now) =>
        $"Window {window} is {now.Width}×{now.Height}, bigger than its slot ({slot.Width}×{slot.Height}) – the game resized it. "
        + "WoWBoxer took it off \"on top\" and put it behind the main window, so it can't cover your game. Re-arrange puts it back.";
}
