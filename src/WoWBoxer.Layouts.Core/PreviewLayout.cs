namespace WoWBoxer.Layouts.Core;

/// <summary>One tile of the live previews window: which client, its label, and the source window's size.</summary>
public sealed record PreviewTile(int Number, string Label, string? ClassId, int SourceWidth, int SourceHeight);

/// <summary>Where the live previews go in their window (pure, unit-tested).</summary>
public static class PreviewLayout
{
    public const int Gap = 6, LabelHeight = 18, Border = 2;

    /// <summary>
    /// The clients to preview: the ones the user picked (<paramref name="picked"/>; client numbers), or every follower
    /// when none is picked. Only clients that have a window.
    /// </summary>
    public static IReadOnlyList<int> Clients(IReadOnlyCollection<int> picked, IReadOnlyCollection<int> open, IReadOnlyCollection<int> mains) =>
        (picked.Count > 0 ? picked.Where(open.Contains) : open.Where(n => !mains.Contains(n))).Distinct().OrderBy(n => n).ToList();

    /// <summary>
    /// Tiles side by side, each <paramref name="tileWidth"/> wide and as high as its window's shape; returns each tile's
    /// picture rectangle (inside its border, above its label) and the window's total size, in the same units.
    /// </summary>
    public static (IReadOnlyList<PixelRect> Pictures, int Width, int Height) Arrange(IReadOnlyList<PreviewTile> tiles, int tileWidth)
    {
        var pictures = new List<PixelRect>();
        var x = Gap;
        var height = 0;
        foreach (var t in tiles)
        {
            var h = t.SourceWidth > 0 && t.SourceHeight > 0 ? (int)Math.Round(tileWidth * (double)t.SourceHeight / t.SourceWidth) : tileWidth * 3 / 4;
            pictures.Add(new PixelRect(x + Border, Gap + Border, tileWidth, h));
            height = Math.Max(height, h);
            x += tileWidth + 2 * Border + Gap;
        }
        return (pictures, Math.Max(x, 2 * Gap), Gap + 2 * Border + height + LabelHeight + Gap);
    }
}
