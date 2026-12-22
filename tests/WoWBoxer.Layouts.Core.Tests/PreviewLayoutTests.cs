namespace WoWBoxer.Layouts.Core.Tests;

public class PreviewLayoutTests
{
    [Fact]
    public void Followers_by_default_or_the_ticked_ones()
    {
        Assert.Equal([2, 3], PreviewLayout.Clients([], [1, 2, 3], [1]));
        Assert.Equal([1, 3], PreviewLayout.Clients([3, 1, 5], [1, 2, 3], [1]));   // 5 has no window
        Assert.Empty(PreviewLayout.Clients([], [1], [1]));
    }

    [Fact]
    public void Tiles_side_by_side_keep_each_windows_shape()
    {
        var (pictures, width, height) = PreviewLayout.Arrange([new(2, "2", null, 870, 696), new(3, "3", null, 1600, 900)], 200);
        Assert.Equal(new PixelRect(PreviewLayout.Gap + PreviewLayout.Border, PreviewLayout.Gap + PreviewLayout.Border, 200, 160), pictures[0]);
        Assert.Equal(112, pictures[1].Height);   // 16:9 (112.5, rounded to even)
        Assert.True(pictures[1].X > pictures[0].Right);
        Assert.Equal(pictures[1].Right + PreviewLayout.Border + PreviewLayout.Gap, width);
        Assert.Equal(PreviewLayout.Gap + 2 * PreviewLayout.Border + 160 + PreviewLayout.LabelHeight + PreviewLayout.Gap, height);
    }
}
