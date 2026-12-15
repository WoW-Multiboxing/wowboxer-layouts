using WoWBoxer.Layouts.Core;
using static WoWBoxer.Layouts.Win32.NativeMethods;

namespace WoWBoxer.Layouts.Win32;

/// <summary>WoWBoxer's own app window (never a game window): keeps it inside its monitor's work area.</summary>
public static class OwnWindow
{
    /// <summary>
    /// Where the window should be (<see cref="AppWindowFit"/>) and its DPI scale (1.0 = 100 %), or null when it already
    /// lies inside the work area.
    /// </summary>
    public static (PixelRect Rect, double Scale)? Misfit(nint hwnd)
    {
        if (Sandbox.Active || !GetWindowRect(hwnd, out var r)) return null;
        var window = MonitorReader.ToRect(r);
        var fit = AppWindowFit.Fit(window, AppWindowFit.WorkAreaFor(window, MonitorReader.GetMonitors()));
        if (fit == window) return null;
        var dpi = GetDpiForWindow(hwnd);
        return (fit, dpi == 0 ? 1.0 : dpi / 96.0);
    }

    /// <summary>
    /// A second start of the app lets the running WoWBoxer come to the front (Windows allows that only to the program the
    /// user just started, or one it names). About our own window only.
    /// </summary>
    public static void LetOthersComeToFront() => AllowSetForegroundWindow(ASFW_ANY);

    /// <summary>Moves and sizes the app's own window (no z-order change, no activation).</summary>
    public static void MoveTo(nint hwnd, PixelRect rect) =>
        SetWindowPos(hwnd, 0, rect.X, rect.Y, rect.Width, rect.Height, SWP_NOZORDER | SWP_NOACTIVATE);
}
