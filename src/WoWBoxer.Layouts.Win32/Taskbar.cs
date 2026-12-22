using System.Runtime.InteropServices;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// The Windows taskbar's "Automatically hide the taskbar", read and set through the documented shell call
/// (SHAppBarMessage: ABM_GETSTATE / ABM_SETSTATE). A visible taskbar stays on top of game windows, so covering its area
/// only makes sense when Windows hides it. Per user, no admin; one state for the taskbars on all monitors. Windows then
/// changes every monitor's work area. This changes a Windows setting only – it sends nothing to any window of the game.
/// </summary>
public sealed partial class Taskbar : ITaskbar
{
    private const uint ABM_GETSTATE = 4, ABM_SETSTATE = 10;
    private const int ABS_AUTOHIDE = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public nint hWnd;
        public uint uCallbackMessage, uEdge;
        public int left, top, right, bottom;
        public nint lParam;
    }

    [LibraryImport("shell32.dll")]
    private static partial nuint SHAppBarMessage(uint message, ref APPBARDATA data);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindow(string className, string? title);

    private static nint Handle => FindWindow("Shell_TrayWnd", null);

    private static int State()
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        return (int)SHAppBarMessage(ABM_GETSTATE, ref data);
    }

    public static bool AutoHides() => Sandbox.Active ? Sandbox.TaskbarAutoHides : (State() & ABS_AUTOHIDE) != 0;

    /// <summary>Null while there is no taskbar (Explorer restarts): its state would read as "always shown".</summary>
    bool? ITaskbar.AutoHides() => Sandbox.Active || Handle != 0 ? AutoHides() : null;

    /// <summary>Only the auto-hide bit changes. ABM_SETSTATE always answers TRUE, so the state is read back.</summary>
    public bool SetAutoHide(bool on)
    {
        if (Sandbox.Active)
        {
            Sandbox.TaskbarAutoHides = on;
            return true;
        }
        var handle = Handle;
        if (handle == 0) return false;
        var state = State();
        var data = new APPBARDATA
        {
            cbSize = Marshal.SizeOf<APPBARDATA>(),
            hWnd = handle,
            lParam = on ? state | ABS_AUTOHIDE : state & ~ABS_AUTOHIDE,
        };
        SHAppBarMessage(ABM_SETSTATE, ref data);
        return AutoHides() == on;
    }
}
