namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>The window mark's code: the AddOn's vector, and that a picture is read right or not at all.</summary>
public class WindowMarkTests
{
    private static readonly WindowMark Ann = new(0x89ABCDEF, WindowMarkCode.CharacterHash("Ann-Fox"), "PALADIN", 47, 1);

    /// <summary>A noisy picture with the mark at a place, drawn as the AddOn does.</summary>
    internal static byte[] Picture(int width, int height, WindowMark? mark, int left = 0, int top = 0, int cell = 2, int on = 40, int off = 0, int seed = 1)
    {
        var p = new byte[width * height * 4];
        new Random(seed).NextBytes(p);
        if (mark is null) return p;
        var cells = WindowMarkCode.Encode(mark);
        for (var i = 0; i < cells.Length; i++)
            for (var y = top; y < top + cell; y++)
                for (var x = left + i * cell; x < left + (i + 1) * cell; x++)
                    for (var c = 0; c < 3; c++) p[(y * width + x) * 4 + c] = (byte)((cells[i] >> c & 1) == 1 ? on : off);
        return p;
    }

    [Fact]
    public void The_same_code_as_the_addon() =>   // wowboxer-addon tests/test_windowmark.lua has the same vector
        Assert.Equal("07042106115274675751241734113617374407", string.Concat(WindowMarkCode.Encode(Ann)));

    [Fact]
    public void Hash_is_fnv1a_over_utf8()
    {
        Assert.Equal(3214735720u, WindowMarkCode.Hash("foobar"));
        Assert.NotEqual(WindowMarkCode.CharacterHash("Søren-Test"), WindowMarkCode.CharacterHash("Soren-Test"));
    }

    [Fact]
    public void Reads_what_was_drawn()
    {
        Assert.Equal(Ann, WindowMarkCode.Read(Picture(164, 16, Ann), 164, 16));
        var empty = new WindowMark(1, 0, null, 0, null);
        Assert.Equal(empty, WindowMarkCode.Read(Picture(164, 16, empty), 164, 16));
        var high = new WindowMark(uint.MaxValue, 0xFFFFFF, "EVOKER", 127, 15);
        Assert.Equal(high, WindowMarkCode.Read(Picture(164, 16, high), 164, 16));
    }

    [Theory]
    [InlineData(1, 1, 2, 40, 0)]     // a pixel off
    [InlineData(3, 0, 3, 40, 0)]     // Windows is stretching the picture
    [InlineData(0, 0, 4, 40, 0)]
    [InlineData(0, 190, 2, 40, 0)]   // black bars above (letterbox)
    [InlineData(0, 0, 2, 90, 30)]    // brightness turned up
    [InlineData(0, 0, 2, 18, 0)]     // turned down
    public void Reads_it_moved_stretched_or_with_other_brightness(int left, int top, int cell, int on, int off) =>
        Assert.Equal(Ann, WindowMarkCode.Read(Picture(200, 300, Ann, left, top, cell, on, off), 200, 300));

    [Fact]
    public void One_wrong_cell_gives_nothing()
    {
        for (var i = 0; i < WindowMarkCode.Cells; i++)
            for (var c = 0; c < 3; c++)
            {
                var p = Picture(164, 2, Ann);
                for (var y = 0; y < 2; y++)
                    for (var x = i * 2; x < i * 2 + 2; x++) p[(y * 164 + x) * 4 + c] = (byte)(40 - p[(y * 164 + x) * 4 + c]);
                Assert.Null(WindowMarkCode.Read(p, 164, 2));
            }
    }

    [Fact]
    public void A_picture_without_a_mark_gives_nothing()
    {
        for (var seed = 0; seed < 40; seed++) Assert.Null(WindowMarkCode.Read(Picture(164, 200, null, seed: seed), 164, 200));
        Assert.Null(WindowMarkCode.Read(new byte[164 * 16 * 4], 164, 16));   // a black loading screen
        Assert.Null(WindowMarkCode.Read(Picture(60, 16, null), 60, 16));     // narrower than the mark
        Assert.Null(WindowMarkCode.Read([], 0, 0));
    }
}
