using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.Win32;

/// <summary>
/// Read-only facts about this PC for the Health check: Smart App Control, the graphics cards, Windows' graphics
/// preference per exe, and the running WoW clients (Efficiency mode, administrator). Nothing here changes anything.
/// </summary>
public static unsafe partial class SystemFacts
{
    /// <summary>Windows' own per-app graphics preference (Settings › System › Display › Graphics).</summary>
    public const string GpuPreferencesKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    public static SmartAppControlState SmartAppControl()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CI\Policy");
            return k?.GetValue("VerifiedAndReputablePolicyState") is int v
                ? v switch { 0 => SmartAppControlState.Off, 1 => SmartAppControlState.On, 2 => SmartAppControlState.Evaluation, _ => SmartAppControlState.Unknown }
                : SmartAppControlState.Unknown;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return SmartAppControlState.Unknown;
        }
    }

    /// <summary>Graphics card names from DXGI (hardware adapters only, each once).</summary>
    public static IReadOnlyList<string> Gpus()
    {
        var names = new List<string>();
        try
        {
            var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");   // IDXGIFactory1
            if (CreateDXGIFactory1(&iid, out var factory) < 0 || factory == 0) return names;
            try
            {
                var vtable = *(nint**)factory;
                var enumAdapters1 = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)vtable[12];
                for (uint i = 0; i < 16; i++)
                {
                    nint adapter;
                    if (enumAdapters1(factory, i, &adapter) < 0 || adapter == 0) break;
                    try
                    {
                        var avt = *(nint**)adapter;
                        var getDesc1 = (delegate* unmanaged[Stdcall]<nint, AdapterDesc1*, int>)avt[10];
                        AdapterDesc1 desc;
                        if (getDesc1(adapter, &desc) >= 0 && (desc.Flags & 2) == 0)   // not DXGI_ADAPTER_FLAG_SOFTWARE
                        {
                            var name = new string(desc.Description).TrimEnd('\0').Trim();
                            if (name.Length > 0 && !names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
                        }
                    }
                    finally
                    {
                        Release(adapter);
                    }
                }
            }
            finally
            {
                Release(factory);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
        }
        return names;
    }

    private static void Release(nint unknown)
    {
        var vtable = *(nint**)unknown;
        ((delegate* unmanaged[Stdcall]<nint, uint>)vtable[2])(unknown);
    }

    /// <summary>Windows' graphics preference per exe (lower-case path → value text).</summary>
    public static Dictionary<string, string> GpuPreferences()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(GpuPreferencesKey);
            if (k is null) return result;
            foreach (var name in k.GetValueNames())
                if (k.GetValue(name) is string v) result[name.ToLowerInvariant()] = v;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }
        return result;
    }

    /// <summary>Every running WoW client process: exe, Efficiency mode and administrator (null = could not be read).</summary>
    public static IReadOnlyList<HealthClient> WowClients()
    {
        var list = new List<HealthClient>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                string name;
                try
                {
                    name = p.ProcessName;
                }
                catch (InvalidOperationException)
                {
                    continue;
                }
                if (!GameDetection.IsWowProcessName(name)) continue;
                var pid = (uint)p.Id;
                var elevation = ProcessInfo.ElevationOf(pid);
                list.Add(new HealthClient(pid, ProcessInfo.ImagePath(pid), ProcessPower.IsEfficiencyMode(pid),
                    elevation == Elevation.Unknown ? null : elevation == Elevation.Elevated));
            }
        }
        return list;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDesc1
    {
        public fixed char Description[128];
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [LibraryImport("dxgi.dll")]
    private static partial int CreateDXGIFactory1(Guid* riid, out nint factory);
}

/// <summary>
/// Windows' power throttling for a process (Efficiency mode / EcoQoS). Reading needs only limited query rights; the
/// setter is used by Settings › Performance on WoW's own processes only.
/// </summary>
public static unsafe partial class ProcessPower
{
    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 0x1;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, PROCESS_SET_INFORMATION = 0x0200;

    [StructLayout(LayoutKind.Sequential)]
    private struct ThrottlingState
    {
        public uint Version, ControlMask, StateMask;
    }

    /// <summary>True when the process runs in Efficiency mode (EcoQoS switched on for it); null when unknown.</summary>
    public static bool? IsEfficiencyMode(uint pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == 0) return null;
        try
        {
            var s = new ThrottlingState { Version = 1 };
            if (!GetProcessInformation(h, ProcessPowerThrottling, &s, (uint)sizeof(ThrottlingState))) return null;
            return (s.ControlMask & ExecutionSpeed) != 0 && (s.StateMask & ExecutionSpeed) != 0;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    /// <summary>
    /// Keep the process out of Efficiency mode (<paramref name="keepOut"/> = true: EXECUTION_SPEED controlled and off), or
    /// hand the decision back to Windows (false: nothing controlled – Windows' default). True when Windows took it.
    /// </summary>
    public static bool SetKeepOut(uint pid, bool keepOut)
    {
        var h = OpenProcess(PROCESS_SET_INFORMATION, false, pid);
        if (h == 0) return false;
        try
        {
            var s = new ThrottlingState { Version = 1, ControlMask = keepOut ? ExecutionSpeed : 0, StateMask = 0 };
            return SetProcessInformation(h, ProcessPowerThrottling, &s, (uint)sizeof(ThrottlingState));
        }
        finally
        {
            CloseHandle(h);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint h);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessInformation(nint process, int infoClass, void* info, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(nint process, int infoClass, void* info, uint size);
}

/// <summary>Windows' own graphics preference for one exe (HKCU, per user). Read and written only on the user's click.</summary>
public static class GpuSettings
{
    /// <summary>The value for <paramref name="exe"/>, or null when Windows decides.</summary>
    public static string? Read(string exe)
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(SystemFacts.GpuPreferencesKey);
            return k?.GetValue(exe) as string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>Sets the value (null = removes it: Windows decides again). False when the registry refused.</summary>
    public static bool Write(string exe, string? value)
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(SystemFacts.GpuPreferencesKey);
            if (value is null) k.DeleteValue(exe, throwOnMissingValue: false);
            else k.SetValue(exe, value, Microsoft.Win32.RegistryValueKind.String);
            return true;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}

/// <summary>A process's priority class (WoW clients only, for "Main client priority Above normal").</summary>
public static class ProcessPriority
{
    public static int? Get(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return (int)p.PriorityClass;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    public static bool Set(uint pid, int priority)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            p.PriorityClass = (ProcessPriorityClass)priority;
            return true;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
