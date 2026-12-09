using System.Runtime.InteropServices;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// The global hotkeys of window swap and layout hotkeys (Settings › Advanced, both off by default). RegisterHotKey asks Windows to send WM_HOTKEY to
/// the app's own window when the combination is pressed; Windows then does not pass that key press to the active window,
/// so the game never sees it. This is not an input hook: the app does not watch, record or send any other key, and it
/// never sends input to any window.
/// </summary>
public static partial class GlobalHotkeys
{
    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_NOREPEAT = 0x4000;
    public const int ErrorAlreadyRegistered = 1409;

    /// <summary>Registers one hotkey for <paramref name="hwnd"/>. Returns 0 on success, else the Windows error (1409 = taken by another program).</summary>
    public static int Register(nint hwnd, int id, Hotkey key)
    {
        if (Sandbox.Active) return 0;
        return RegisterHotKey(hwnd, id, Flags(key), (uint)key.Key) ? 0 : Marshal.GetLastPInvokeError();
    }

    /// <summary>The modifier flags RegisterHotKey gets: the hotkey's modifiers + MOD_NOREPEAT (holding the keys down fires once, not over and over).</summary>
    public static uint Flags(Hotkey key) => (uint)key.Modifiers | MOD_NOREPEAT;

    public static void Unregister(nint hwnd, int id)
    {
        if (!Sandbox.Active) UnregisterHotKey(hwnd, id);
    }

    /// <summary>The window that has the keyboard now (read only; used to pick "the active window's party").</summary>
    public static nint ForegroundWindow() => GetForegroundWindow();

    /// <summary>A message id shared by every WoWBoxer on this PC (RegisterWindowMessage), for the swap-hotkey notices between installs.</summary>
    public static int SharedMessage(string name) => Sandbox.Active ? 0 : (int)RegisterWindowMessageW(name);

    /// <summary>Posts a notice to another WoWBoxer's hotkey window (it never goes to a game window). False if it is gone.</summary>
    public static bool Notify(nint hwnd, int msg, nint wParam) => msg != 0 && hwnd != 0 && PostMessageW(hwnd, (uint)msg, wParam, 0);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessageW(string name);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hWnd, int id);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();
}
