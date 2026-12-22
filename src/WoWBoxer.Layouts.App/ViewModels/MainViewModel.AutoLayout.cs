using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// QoL round, item 4 (Settings › Windows; all off by default):
/// <list type="bullet">
/// <item>Layout per monitor setup (backlog 5): the last layout picked with each monitor setup is remembered; when Windows
/// switches to a known setup, that layout is picked – through the same code path as picking it in the app – with a
/// one-line notice and Undo.</item>
/// <item>Start with Windows: a per-user Run entry that starts WoWBoxer in the tray. Removed on Off and on uninstall.</item>
/// <item>Start placing when a WoW client appears: a stopped WoWBoxer starts when a new client of the squad opens; other
/// windows and other games are still never touched.</item>
/// </list>
/// </summary>
public sealed partial class MainViewModel
{
    private string _setupKey = "";
    private string? _pickedId;
    private DispatcherTimer? _setupTimer;
    private LayoutTarget? _setupUndo;
    private string _setupNotice = "";

    // ---------- layout per monitor setup ----------

    public bool AutoLayoutPerMonitorSetup
    {
        get => _settings.AutoLayoutPerMonitorSetup;
        set
        {
            SetSetting(() => _settings.AutoLayoutPerMonitorSetup = value);
            if (value) Status.Info($"Layout per monitor setup: on. WoWBoxer remembers the layout you use with {MonitorSetup.Describe(Monitors)} and picks it again when Windows switches back to these monitors.");
        }
    }

    /// <summary>The one-line notice after an automatic switch ("" = none).</summary>
    public string SetupNotice { get => _setupNotice; private set => Set(ref _setupNotice, value); }

    public ICommand UndoSetupSwitchCommand => _undoSetup ??= new RelayCommand(UndoSetupSwitch);
    private ICommand? _undoSetup;
    public ICommand DismissSetupNoticeCommand => _dismissSetup ??= new RelayCommand(() => SetupNotice = "");
    private ICommand? _dismissSetup;

    /// <summary>The user picked a layout (card, saved layout, layout hotkey): remember it for this monitor setup.</summary>
    private void RememberPicked(LayoutTarget target)
    {
        _pickedId = target.Id;
        var key = MonitorSetup.Key(Monitors);
        if (key.Length == 0) return;
        if (_settings.LayoutByMonitorSetup.TryGetValue(key, out var known) && known == target.Id) return;
        MonitorSetup.Remember(_settings.LayoutByMonitorSetup, _settings.MonitorSetupOrder, key, target.Id);
        _settings.Save();
    }

    /// <summary>
    /// Windows changed the monitors. Monitors blink off and on while Windows wakes up or re-plugs them, so the setup is
    /// judged 3 seconds after the last change.
    /// </summary>
    private void MonitorSetupChanged()
    {
        if (_setupKey.Length == 0)
        {
            _setupKey = MonitorSetup.Key(Monitors);   // the start: nothing to switch from
            return;
        }
        if (_setupTimer is null)
        {
            _setupTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _setupTimer.Tick += (_, _) =>
            {
                _setupTimer.Stop();
                SetupSettled();
            };
        }
        _setupTimer.Stop();
        _setupTimer.Start();
    }

    private void SetupSettled()
    {
        var before = _setupKey;
        var now = MonitorSetup.Key(Monitors);
        _setupKey = now;
        if (!_settings.AutoLayoutPerMonitorSetup || Current is null) return;
        var current = _pickedId ?? CurrentTargetId();
        if (MonitorSetup.Pick(_settings.LayoutByMonitorSetup, before, now, current) is not { } id
            || LayoutTarget.Parse(id) is not { } target || !CanUse(target) || IsChosen(target)) return;
        _setupUndo = LayoutTarget.Parse(current ?? "");
        SwitchTo(target);
        _pickedId = target.Id;
        SetupNotice = $"Monitors changed to {MonitorSetup.Describe(Monitors)}: switched to \"{target.Name}\", the layout you last used with them.";
        Status.Ok(SetupNotice + (_paused ? " Stopped: the windows move when you press Start." : ""));
    }

    private void UndoSetupSwitch()
    {
        SetupNotice = "";
        if (_setupUndo is not { } back || !CanUse(back)) return;
        SwitchTo(back);
        _pickedId = back.Id;
        RememberPicked(back);   // the user chose it for this setup
        Status.Info($"Back to \"{back.Name}\". WoWBoxer uses it for {MonitorSetup.Describe(Monitors)} from now on.");
        _setupUndo = null;
    }

    /// <summary>What is chosen now as a layout id: the selected saved layout, or the preset of the one in use.</summary>
    private string? CurrentTargetId() =>
        _selectedProfile is { } p && Profiles.Contains(p) ? LayoutTarget.OfSaved(p.Name).Id
        : Current?.Preset is { } k ? LayoutTarget.OfPreset(k).Id : null;

    // ---------- start with Windows ----------

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>"Start with Windows" (off by default): a per-user Run entry that opens WoWBoxer in the tray.</summary>
    public bool StartWithWindows
    {
        get => ReadRunEntry() is not null;
        set
        {
            if (value == StartWithWindows || Demo.On) return;
            if (WriteRunEntry(value ? $"\"{LauncherPath()}\" --tray" : null))
                Status.Info(value ? $"{AppFlavor.Name} starts with Windows, in the tray (and as your Start placing setting says)." : $"{AppFlavor.Name} no longer starts with Windows.");
            else Status.Warn("Windows did not let WoWBoxer change its start-up entry.");
            OnPropertyChanged();
        }
    }

    private static string? ReadRunEntry()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(AppFlavor.Name) as string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static bool WriteRunEntry(string? command)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (command is null) k.DeleteValue(AppFlavor.Name, throwOnMissingValue: false);
            else k.SetValue(AppFlavor.Name, command);
            return true;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// The exe that keeps working across updates: Velopack's launcher next to the "current" folder of an installed copy,
    /// else this exe.
    /// </summary>
    public static string LauncherPath()
    {
        var exe = Environment.ProcessPath ?? "";
        var folder = Path.GetDirectoryName(exe);
        if (folder is null || !string.Equals(Path.GetFileName(folder), "current", StringComparison.OrdinalIgnoreCase)
            || Path.GetDirectoryName(folder) is not { } root || !File.Exists(Path.Combine(root, "Update.exe")))
            return exe;
        // Velopack's launcher next to "current": "WoWBoxer.exe", or "WoWBoxer Dev.exe" for the Dev flavour
        var same = Path.Combine(root, Path.GetFileName(exe));
        if (File.Exists(same)) return same;
        return Directory.EnumerateFiles(root, "*.exe")
            .FirstOrDefault(f => !string.Equals(Path.GetFileName(f), "Update.exe", StringComparison.OrdinalIgnoreCase)) ?? exe;
    }

    /// <summary>Velopack's uninstall hook: the start-up entry goes with the app (only if it is ours).</summary>
    public static void RemoveStartupOnUninstall()
    {
        if (ReadRunEntry() is { } cmd && cmd.Contains("WoWBoxer", StringComparison.OrdinalIgnoreCase)) WriteRunEntry(null);
    }

    // ---------- start placing when a WoW client appears ----------

    public bool StartPlacingWhenClientAppears
    {
        get => _settings.StartPlacingWhenClientAppears;
        set => SetSetting(() => _settings.StartPlacingWhenClientAppears = value);
    }

    /// <summary>A new client of the squad opened while WoWBoxer is stopped: start, if the user asked for that.</summary>
    private void StartOnNewClient(int added)
    {
        if (!_paused || added == 0 || !_settings.StartPlacingWhenClientAppears) return;
        Paused = false;
        Status.Ok("A WoW client opened, so WoWBoxer started placing windows (Settings › Windows › Start placing when a WoW client appears). Only this game's windows are placed.");
    }
}
