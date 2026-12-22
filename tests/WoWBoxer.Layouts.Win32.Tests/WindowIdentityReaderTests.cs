using System.Runtime.InteropServices;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>
/// The window mark read from windows: identity stays with the client through everything that moves windows, and real
/// Windows pictures of covered, borderless and minimised windows (throwaway windows nobody sees or can click).
/// </summary>
[Collection("Sandbox")]
public class WindowIdentityReaderTests
{
    private static readonly PixelRect Screen = new(0, 0, 2560, 1392);
    private static WindowMark Mark(uint account, string name, string cls, int slot) => new(account, WindowMarkCode.CharacterHash(name), cls, 47, slot);
    // window 1 runs squad slot 2, window 2 slot 3, window 3 the leader
    private static readonly WindowMark[] Marks = [Mark(22, "Bea-Fox", "PRIEST", 2), Mark(33, "Cat-Fox", "WARLOCK", 3), Mark(11, "Ann-Fox", "PALADIN", 1)];

    private static readonly IReadOnlyList<IdentityAccount> Accounts =
        [Of("ALPHA", 11, "Ann-Fox"), Of("BRAVO", 22, "Bea-Fox"), Of("CHARLIE", 33, "Cat-Fox")];

    private static IdentityAccount Of(string account, uint id, string name) => new(account, new BridgeAccount(null, [], 0) { WindowId = id }, [name]);

    private static WindowCapture.Snapshot Shot(WindowMark? mark, int w, int h)
    {
        h = Math.Min(h, 700);
        var p = new byte[w * h * 4];
        if (mark is not null) Draw(p, w, mark);
        return new WindowCapture.Snapshot(w, h, p, "test");
    }

    private static void Draw(byte[] p, int width, WindowMark mark)
    {
        var cells = WindowMarkCode.Encode(mark);
        for (var i = 0; i < cells.Length; i++)
            for (var y = 0; y < 2; y++)
                for (var x = i * 2; x < i * 2 + 2; x++)
                    for (var c = 0; c < 3; c++) p[(y * width + x) * 4 + c] = (byte)((cells[i] >> c & 1) * 40);
    }

    private static (WindowIdentityReader Reader, List<WindowInfo> Windows, Dictionary<nint, WindowMark?> Shown) Start(string? store = null)
    {
        Sandbox.Start([new MonitorInfo(1, @"\\.\DISPLAY1", true, Screen, Screen)]);
        Sandbox.ClientRule = null;
        Sandbox.SetWindowCount(0);
        Sandbox.SetWindowCount(3);
        var windows = WindowFinder.FindGameWindows();
        var shown = windows.Select((w, i) => (w.Handle, Marks[i])).ToDictionary(x => x.Handle, x => (WindowMark?)x.Item2);
        return (Reader(shown, store), windows, shown);
    }

    private static WindowIdentityReader Reader(Dictionary<nint, WindowMark?> shown, string? store = null) => new(store)
    {
        Picture = (h, w, ht) => Sandbox.IsMinimized(h) || !shown.ContainsKey(h) ? null : Shot(shown[h], w, ht),
        Running = c => WindowFinder.FindGameWindows().Any(w => WindowIdentityReader.KeyOf(w) == c),
    };

    private static string[] Names(WindowIdentityReader reader, IEnumerable<WindowInfo> windows)
    {
        var r = reader.Resolve(Accounts);
        return windows.Select(w => r.GetValueOrDefault(WindowIdentityReader.KeyOf(w)!.Value)?.Account ?? "?").ToArray();
    }

    [Fact]
    public void Swaps_layouts_and_minimising_never_change_who_a_window_is()
    {
        var (reader, windows, _) = Start();
        reader.Scan(windows);
        Assert.Equal(["BRAVO", "CHARLIE", "ALPHA"], Names(reader, windows));

        // swap the first and last window's places (hotkey, drag on the map, re-arrange and layouts all end in moves)
        var (a, b) = (WindowFinder.RectOf(windows[0].Handle), WindowFinder.RectOf(windows[2].Handle));
        Sandbox.Move(windows[0].Handle, b);
        Sandbox.Move(windows[2].Handle, a);
        reader.Scan(WindowFinder.FindGameWindows());
        Assert.Equal(["BRAVO", "CHARLIE", "ALPHA"], Names(reader, windows));

        foreach (var kind in new[] { PresetKind.Side, PresetKind.Grid, PresetKind.Overlay })
        {
            var slots = LayoutRects(kind);
            for (var i = 0; i < 3; i++) Sandbox.Move(windows[i].Handle, slots[(i + (int)kind) % slots.Count]);
            reader.Scan(WindowFinder.FindGameWindows());
            Assert.Equal(["BRAVO", "CHARLIE", "ALPHA"], Names(reader, windows));
        }

        Sandbox.Minimize(windows[2].Handle);
        reader.Scan(WindowFinder.FindGameWindows());
        Assert.Equal(["BRAVO", "CHARLIE", "ALPHA"], Names(reader, windows));
        Sandbox.Restore(windows[2].Handle);
    }

    private static List<PixelRect> LayoutRects(PresetKind kind) =>
        Enumerable.Range(0, 3).Select(i => new PixelRect(100 * (int)kind + 300 * i, 50 * i, 800 - 100 * i, 640 - 80 * i)).ToList();

    [Fact]
    public void A_crashed_client_is_forgotten_and_found_again()
    {
        var (reader, windows, shown) = Start();
        reader.Scan(windows);
        Sandbox.SetWindowCount(2);
        reader.Scan(WindowFinder.FindGameWindows());
        Sandbox.SetWindowCount(3);   // the same handle and process id, a new process
        var now = WindowFinder.FindGameWindows();
        shown[now[2].Handle] = null;   // at the login screen
        reader.Scan(now);
        Assert.Equal(["BRAVO", "CHARLIE", "?"], Names(reader, now));
        shown[now[2].Handle] = Marks[2];
        reader.Scan(now);
        Assert.Equal(["BRAVO", "CHARLIE", "ALPHA"], Names(reader, now));
    }

    [Fact]
    public void Two_clients_that_change_accounts_between_two_looks_are_right_at_once()
    {
        var (reader, windows, shown) = Start();
        reader.Scan(windows);
        (shown[windows[0].Handle], shown[windows[2].Handle]) = (Marks[2], Marks[0]);
        reader.Scan(windows);
        Assert.Equal(["ALPHA", "CHARLIE", "BRAVO"], Names(reader, windows));
    }

    [Fact]
    public void Restarting_WoWBoxer_with_a_client_minimised_keeps_it()
    {
        var folder = Directory.CreateTempSubdirectory("wbx-identity-").FullName;
        try
        {
            var store = Path.Combine(folder, "identity.json");
            var (reader, windows, shown) = Start(store);
            reader.Scan(windows);
            Sandbox.Minimize(windows[2].Handle);
            var restarted = Reader(shown, store);
            restarted.Scan(WindowFinder.FindGameWindows());
            Assert.Equal(["BRAVO", "CHARLIE", "ALPHA"], Names(restarted, windows));
            Sandbox.Restore(windows[2].Handle);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData(0x00CF0000)]                 // title bar and borders
    [InlineData(unchecked((int)0x80000000))]   // borderless (popup)
    public void A_covered_real_window_shows_its_own_mark(int style)
    {
        nint below = 0, above = 0;
        try
        {
            below = RealWindow(style, Marks[0]);
            above = RealWindow(style, Marks[1]);   // the same place, on top
            var reader = new WindowIdentityReader { Picture = (h, w, ht) => NativeMethods.IsIconic(h) ? null : WindowCapture.CaptureOwn(h, w, ht) };
            WindowMark? one = null, two = null;
            for (var i = 0; i < 50 && (one is null || two is null); i++)   // Windows shows a new window from its first frame on
            {
                Thread.Sleep(20);
                Assert.True(reader.TryRead(below, out one));
                Assert.True(reader.TryRead(above, out two));
            }
            Assert.Equal((Marks[0], Marks[1]), (one, two));
            ShowWindow(below, 7);   // minimised, without focus
            Assert.False(reader.TryRead(below, out _));
        }
        finally
        {
            if (below != 0) DestroyWindow(below);
            if (above != 0) DestroyWindow(above);
        }
    }

    /// <summary>
    /// A real window that draws the mark: fully transparent and click-through, shown without focus. It must be on a
    /// monitor, because Windows draws nothing for a window outside all of them.
    /// </summary>
    private static unsafe nint RealWindow(int style, WindowMark mark)
    {
        const int w = 500, ht = 400;
        var h = CreateWindowExW(0x080800A0, "STATIC", "WoWBoxer test", style | 0x0E, 0, 0, w, ht, 0, 0, 0, 0);   // layered, click-through, no focus, not in the taskbar
        Assert.NotEqual(0, h);
        SetLayeredWindowAttributes(h, 0, 0, 2);
        var p = new byte[w * ht * 4];
        Draw(p, w, mark);
        var info = new Header { Size = 40, Width = w, Height = -ht, Planes = 1, Bits = 32 };
        var dc = GetDC(h);
        nint bitmap;
        fixed (byte* bits = p) bitmap = CreateDIBitmap(dc, &info, 4, bits, &info, 0);   // CBM_INIT
        ReleaseDC(h, dc);
        SendMessageW(h, 0x172, 0, bitmap);   // STM_SETIMAGE: the window paints it itself, every time
        ShowWindow(h, 4);
        UpdateWindow(h);
        return h;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public int Size, Width, Height;
        public short Planes, Bits;
        public int Compression, ImageSize, X, Y, Used, Important;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(int exStyle, string className, string title, int style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern int DestroyWindow(nint h);
    [DllImport("user32.dll")] private static extern int ShowWindow(nint h, int how);
    [DllImport("user32.dll")] private static extern int UpdateWindow(nint h);
    [DllImport("user32.dll")] private static extern int SetLayeredWindowAttributes(nint h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint h, nint dc);
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint h, uint message, nint w, nint l);
    [DllImport("gdi32.dll")] private static extern unsafe nint CreateDIBitmap(nint dc, Header* header, uint init, byte* bits, Header* info, uint usage);
}
