using System.Runtime.InteropServices;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>WoWBoxer's window titles on a throwaway window of the test itself: set, changed, and the own title put back.</summary>
public class WindowTitlesTests
{
    [Fact]
    public void Titles_are_set_once_and_the_own_title_comes_back()
    {
        var h = CreateWindowExW(0, "STATIC", "World of Warcraft", 0, 0, 0, 100, 100, 0, 0, 0, 0);
        Assert.NotEqual(0, h);
        try
        {
            Assert.True(WindowTitles.Apply(h, "WoWBoxer 2 – Priest"));
            Assert.Equal("WoWBoxer 2 – Priest", WindowFinder.TitleOf(h));
            Assert.False(WindowTitles.Apply(h, "WoWBoxer 2 – Priest"));   // unchanged: nothing written
            Assert.True(WindowTitles.Apply(h, "WoW - Testpriest"));
            Assert.Equal(1, WindowTitles.RestoreAll());
            Assert.Equal("World of Warcraft", WindowFinder.TitleOf(h));
            Assert.Equal(0, WindowTitles.Count);
        }
        finally
        {
            DestroyWindow(h);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(int exStyle, string className, string title, int style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint h);
}
