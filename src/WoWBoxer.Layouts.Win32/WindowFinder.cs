using System.Diagnostics;
using System.Runtime.InteropServices;
using WoWBoxer.Layouts.Core;
using static WoWBoxer.Layouts.Win32.NativeMethods;

namespace WoWBoxer.Layouts.Win32;

/// <summary>A top-level window and the facts we use to recognise and place it.</summary>
public sealed record WindowInfo(nint Handle, uint Pid, string ProcessName, string ClassName, string Title, PixelRect Rect, int Style)
{
    /// <summary>Full path of the client exe ("" if Windows does not tell us).</summary>
    public string ExePath { get; init; } = "";
    /// <summary>When the client process started (null if Windows does not tell us): sorts the squad oldest first.</summary>
    public DateTime? ProcessStartedUtc { get; init; }
    /// <summary>Which WoW game the window belongs to, from its install folder.</summary>
    public WowGame Game => GameDetection.GameOf(ExePath);
}

/// <summary>
/// Finds World of Warcraft windows. Rules from the launcher: window class <c>GxWindowClass*</c> (older clients), or a
/// big window of a <c>Wow*.exe</c> process (Classic Era 2026: <c>WowClassic.exe</c>, class "waApplication Window"),
/// or of any game exe inside a "World of Warcraft" folder (fallback for an unknown exe name, e.g. Forever).
/// </summary>
public static unsafe class WindowFinder
{
    /// <summary>
    /// Smallest window counted as a game window (a WoW process's small tool windows are not). Must stay below the smallest
    /// slot the layout editor allows (<see cref="SlotEditing.MinSlotSize"/>, shrunk to the narrowest shape): it was
    /// 300×200 from the prototype, so a client placed in a smaller slot – picture in picture on top of the main – stopped
    /// being found and its slot said "Awaiting" (#help 2026-12-08).
    /// </summary>
    public const int MinWidth = 100, MinHeight = 75;

    /// <summary>True when a window of a WoW process is large enough to be a game window (see <see cref="MinWidth"/>).</summary>
    public static bool IsGameSize(PixelRect rect) => rect.Width >= MinWidth && rect.Height >= MinHeight;

    public static bool IsWowProcessName(string? name) => GameDetection.IsWowProcessName(name);

    public static bool IsWowPath(string? path) => GameDetection.IsWowPath(path);

    /// <summary>Visible top-level windows without an owner (real app windows, not tooltips or dialogs).</summary>
    public static List<nint> TopWindows()
    {
        var list = new List<nint>();
        var gc = GCHandle.Alloc(list);
        try
        {
            EnumWindows(&OnWindow, GCHandle.ToIntPtr(gc));
        }
        finally
        {
            gc.Free();
        }
        return list;
    }

    [UnmanagedCallersOnly]
    private static int OnWindow(nint hWnd, nint lParam)
    {
        if (IsWindowVisible(hWnd) && GetWindow(hWnd, GW_OWNER) == 0)
            ((List<nint>)GCHandle.FromIntPtr(lParam).Target!).Add(hWnd);
        return 1;
    }

    /// <summary>
    /// WoW game windows, oldest process first (= the order the user pressed Play). With <paramref name="game"/> only
    /// that game's clients (e.g. a Forever window is never pulled into a Classic Era layout).
    /// </summary>
    public static List<WindowInfo> FindGameWindows(WowGame? game = null)
    {
        if (Sandbox.Active) return Sandbox.GameWindows().Where(w => (game is not { } g || w.Game == g) && IsGameSize(w.Rect)).ToList();
        var wowPids = new HashSet<uint>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (IsWowProcessName(p.ProcessName)) wowPids.Add((uint)p.Id);
                }
                catch (InvalidOperationException)
                {
                    // exited meanwhile
                }
            }
        }

        var found = new List<WindowInfo>();
        var self = (uint)Environment.ProcessId;
        foreach (var h in TopWindows())
        {
            var pid = PidOf(h);
            if (pid == self) continue;   // never our own windows (app, Identify overlays)
            var gx = ClassOf(h).StartsWith("GxWindowClass", StringComparison.Ordinal);
            if (!gx && !wowPids.Contains(pid) && !IsWowPath(ProcessInfo.ImagePath(pid))) continue;
            // a minimised client is judged by its restored size: it is still open and keeps its slot (it used to look
            // closed – about 160×28 – and lose its slot; #help 2026-12-02, clients not in use can be minimised)
            var rect = IsIconic(h) ? RestoredRectOf(h) : RectOf(h);
            if (!gx && !IsGameSize(rect)) continue;
            var info = Describe(h);
            if (game is { } g && info.Game != g) continue;
            found.Add(info);
        }
        return found.OrderBy(w => w.ProcessStartedUtc ?? DateTime.MaxValue).ThenBy(w => w.Handle).ToList();
    }

    /// <summary>
    /// Running WoW game clients (process id, exe, start time), with or without a window yet. Launch order: a client
    /// whose window is not there yet keeps its place in the queue (<see cref="LaunchOrder"/>).
    /// </summary>
    public static List<(uint Pid, string ExePath, DateTime Started)> GameProcesses()
    {
        if (Sandbox.Active) return [.. Sandbox.PendingClients];
        var list = new List<(uint, string, DateTime)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (!IsWowProcessName(p.ProcessName)) continue;
                    var pid = (uint)p.Id;
                    if (ProcessInfo.StartTime(pid) is { } started) list.Add((pid, ProcessInfo.ImagePath(pid), started));
                }
                catch (InvalidOperationException)
                {
                    // exited meanwhile
                }
            }
        }
        return list;
    }

    public static WindowInfo Describe(nint h)
    {
        var pid = PidOf(h);
        return new WindowInfo(h, pid, ProcessInfo.Name(pid), ClassOf(h), TitleOf(h), RectOf(h), GetWindowLong(h, GWL_STYLE)) { ExePath = ProcessInfo.ImagePath(pid), ProcessStartedUtc = ProcessInfo.StartTime(pid) };
    }

    public static uint PidOf(nint h)
    {
        GetWindowThreadProcessId(h, out var pid);
        return pid;
    }

    public static string ClassOf(nint h)
    {
        var buffer = stackalloc char[256];
        var n = GetClassName(h, buffer, 256);
        return new string(buffer, 0, Math.Max(n, 0));
    }

    /// <summary>Reads the title Windows keeps for the window; does not wait for a busy game.</summary>
    public static string TitleOf(nint h)
    {
        var buffer = stackalloc char[512];
        var n = GetWindowText(h, buffer, 512);
        return new string(buffer, 0, Math.Max(n, 0));
    }

    public static PixelRect RectOf(nint h) => Sandbox.Active ? Sandbox.RectOf(h) : GetWindowRect(h, out var r) ? MonitorReader.ToRect(r) : default;

    /// <summary>Where a minimised window goes when it is restored (its normal position), else its rect.</summary>
    public static PixelRect RestoredRectOf(nint h)
    {
        if (Sandbox.Active) return Sandbox.RectOf(h);
        var p = new WINDOWPLACEMENT { Length = (uint)Marshal.SizeOf<WINDOWPLACEMENT>() };
        return GetWindowPlacement(h, ref p) ? MonitorReader.ToRect(p.NormalPosition) : RectOf(h);
    }

    /// <summary>The size the game actually renders at (inside title bar and borders).</summary>
    public static (int Width, int Height) ClientSizeOf(nint h) => Sandbox.Active ? (Sandbox.RectOf(h).Width, Sandbox.RectOf(h).Height) : GetClientRect(h, out var r) ? (r.Right - r.Left, r.Bottom - r.Top) : default;

    /// <summary>The window as the user sees it (no invisible resize borders). Falls back to <see cref="RectOf"/>.</summary>
    public static unsafe PixelRect VisibleRectOf(nint h) => Sandbox.Active ? Sandbox.RectOf(h) :
        DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out var r, sizeof(RECT)) == 0 ? MonitorReader.ToRect(r) : RectOf(h);

    /// <summary>
    /// True while the handle still belongs to the process it was listed for. Windows reuses handles, so a closed client's
    /// handle can come back as another program's window; that one is never moved or restyled.
    /// </summary>
    public static bool StillOwnedBy(WindowInfo window) =>
        Sandbox.Active ? Sandbox.IsSameWindow(window) : window.Pid != 0 && PidOf(window.Handle) == window.Pid;

    public static bool Exists(nint h) => Sandbox.Active ? Sandbox.IsFake(h) : IsWindow(h);
}
