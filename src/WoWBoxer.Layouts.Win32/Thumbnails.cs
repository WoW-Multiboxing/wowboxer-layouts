using System.Runtime.InteropServices;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// DWM thumbnails (live previews): Windows' compositor draws a scaled copy of another window into one of ours. View
/// only – nothing is read from the game, no input, the source window is never activated, moved or changed.
/// </summary>
public static partial class Thumbnails
{
    private const int DWM_TNP_RECTDESTINATION = 0x1, DWM_TNP_OPACITY = 0x4, DWM_TNP_VISIBLE = 0x8, DWM_TNP_SOURCECLIENTAREAONLY = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Properties
    {
        public int Flags;
        public Rect Destination;
        public Rect Source;
        public byte Opacity;
        public int Visible;
        public int SourceClientAreaOnly;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public int X, Y;
    }

    /// <summary>A thumbnail of <paramref name="source"/> in <paramref name="destination"/> (our top-level window); 0 when DWM refused.</summary>
    public static nint Register(nint destination, nint source) =>
        DwmRegisterThumbnail(destination, source, out var thumb) >= 0 ? thumb : 0;

    public static void Unregister(nint thumb)
    {
        if (thumb != 0) DwmUnregisterThumbnail(thumb);
    }

    /// <summary>Shows the thumbnail in <paramref name="rect"/> (physical pixels, relative to the destination window's client area).</summary>
    public static bool Show(nint thumb, PixelRect rect, bool visible = true)
    {
        var p = new Properties
        {
            Flags = DWM_TNP_RECTDESTINATION | DWM_TNP_OPACITY | DWM_TNP_VISIBLE | DWM_TNP_SOURCECLIENTAREAONLY,
            Destination = new Rect { Left = rect.X, Top = rect.Y, Right = rect.Right, Bottom = rect.Bottom },
            Opacity = 255,
            Visible = visible ? 1 : 0,
            SourceClientAreaOnly = 1,
        };
        return DwmUpdateThumbnailProperties(thumb, ref p) >= 0;
    }

    /// <summary>The source window's size as the thumbnail sees it (pixels); null when unknown.</summary>
    public static (int Width, int Height)? SourceSize(nint thumb) =>
        DwmQueryThumbnailSourceSize(thumb, out var s) >= 0 && s.X > 0 && s.Y > 0 ? (s.X, s.Y) : null;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmRegisterThumbnail(nint destination, nint source, out nint thumb);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmUnregisterThumbnail(nint thumb);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmUpdateThumbnailProperties(nint thumb, ref Properties properties);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmQueryThumbnailSourceSize(nint thumb, out Size size);
}
