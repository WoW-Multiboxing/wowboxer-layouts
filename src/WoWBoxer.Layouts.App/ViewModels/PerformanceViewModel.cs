using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Settings › Performance (QoL round, Dev): every switch off by default, changed only on the user's click and put back on
/// Off, when the app quits and on uninstall. Only WoW's own processes and Windows settings for the WoW exes are touched:
/// <list type="bullet">
/// <item>Max Background FPS per install – written into Config.wtf only while every client of that install is closed (backup kept), "Put back" from the backup;</item>
/// <item>Keep WoW out of Efficiency mode – Windows' power throttling (EcoQoS) off for the WoW processes;</item>
/// <item>Main client priority Above normal – the client in the main slot; the others keep their own priority. No CPU affinity;</item>
/// <item>High-performance graphics card – Windows' own per-app graphics preference, only when the PC has two or more.</item>
/// </list>
/// Nothing is ever sent to the game.
/// </summary>
public sealed class PerformanceViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly StatusLog _status;
    private readonly Func<SoundSquad> _squad;
    private readonly Func<(IReadOnlyList<string> Exes, int Clients)> _installs;
    private readonly HashSet<uint> _keptOut = [];
    private readonly Dictionary<uint, int> _priorities = [];
    private IReadOnlyList<string>? _gpus;

    public PerformanceViewModel(AppSettings settings, StatusLog status, Func<SoundSquad> squad, Func<(IReadOnlyList<string>, int)> installs)
    {
        _settings = settings;
        _status = status;
        _squad = squad;
        _installs = installs;
        RefreshCommand = new RelayCommand(RefreshInstalls);
    }

    public const string Note = "Only WoW's own processes and Windows' settings for the WoW programs – nothing is sent to the game. Off puts everything back.";

    public ICommand RefreshCommand { get; }

    // ---------- Efficiency mode ----------

    public bool KeepOutOfEfficiency
    {
        get => _settings.KeepWowOutOfEfficiency;
        set
        {
            if (_settings.KeepWowOutOfEfficiency == value) return;
            _settings.KeepWowOutOfEfficiency = value;
            _settings.Save();
            OnPropertyChanged();
            if (value)
            {
                Now();
                _status.Ok($"Keep WoW out of Efficiency mode: on for {_keptOut.Count} WoW client(s). Windows decides again when you turn it off.");
            }
            else
            {
                var count = ReleaseEfficiency();
                _status.Info($"Keep WoW out of Efficiency mode: off – Windows decides again for {count} WoW client(s).");
            }
        }
    }

    // ---------- main priority ----------

    public bool MainAboveNormal
    {
        get => _settings.MainClientAboveNormal;
        set
        {
            if (_settings.MainClientAboveNormal == value) return;
            _settings.MainClientAboveNormal = value;
            _settings.Save();
            OnPropertyChanged();
            if (value)
            {
                Now();
                _status.Ok("Main client priority: the client in the main slot runs at Above normal; the others keep theirs.");
            }
            else
            {
                RestorePriorities();
                _status.Info("Main client priority: off – every client has its own priority again.");
            }
        }
    }

    // ---------- graphics card ----------

    public IReadOnlyList<string> Gpus => _gpus ??= Demo.On ? [] : SystemFacts.Gpus();

    /// <summary>The switch shows only on PCs with two or more graphics cards.</summary>
    public bool ShowGpu => Gpus.Count >= 2;

    public string GpuText => Gpus.Count >= 2 ? $"Graphics cards: {string.Join(", ", Gpus)}." : "";

    public bool HighPerformanceGpu
    {
        get => _settings.HighPerformanceGpu;
        set
        {
            if (_settings.HighPerformanceGpu == value) return;
            _settings.HighPerformanceGpu = value;
            _settings.Save();
            OnPropertyChanged();
            if (value)
            {
                var count = ApplyGpu();
                _status.Ok($"High-performance graphics card set for {count} WoW program(s) in Windows' graphics settings (old values kept). Clients use it from their next start.");
            }
            else
            {
                var count = RestoreGpu(_settings);
                _status.Info($"Graphics card: Windows' own choice is back for {count} WoW program(s).");
            }
        }
    }

    /// <summary>Writes "high performance" for each known WoW exe, keeping the old value the first time.</summary>
    private int ApplyGpu()
    {
        var count = 0;
        foreach (var exe in _installs().Exes)
        {
            var key = exe.ToLowerInvariant();
            var now = GpuSettings.Read(exe);
            if (!_settings.GpuOriginals.ContainsKey(key)) _settings.GpuOriginals[key] = now;
            if (!GpuPreference.IsHighPerformance(now) && GpuSettings.Write(exe, GpuPreference.WithHighPerformance(now))) count++;
            else if (GpuPreference.IsHighPerformance(now)) count++;
        }
        _settings.Save();
        return count;
    }

    private static int RestoreGpu(AppSettings settings)
    {
        var count = 0;
        foreach (var (exe, old) in settings.GpuOriginals.ToList())
            if (GpuSettings.Write(exe, old))
            {
                settings.GpuOriginals.Remove(exe);
                count++;
            }
        settings.Save();
        return count;
    }

    // ---------- background FPS ----------

    public ObservableCollection<BackgroundFpsItem> BackgroundInstalls { get; } = [];

    /// <summary>Reads each install's background FPS again (Settings opened, a client closed, after a write).</summary>
    public void RefreshInstalls()
    {
        var (exes, clients) = _installs();
        BackgroundInstalls.Clear();
        foreach (var exe in exes)
        {
            var config = ReadConfig(exe);
            var (on, fps) = HealthCheck.ReadBackgroundFps(config);
            var suggest = BackgroundFps.Suggest(Math.Max(2, clients));
            var name = GameDetection.DisplayName(GameDetection.GameOf(exe));
            var now = !on ? "no limit" : fps is { } f ? $"{f} FPS" : "WoW's default";
            var backup = HasBackup(exe);
            BackgroundInstalls.Add(new BackgroundFpsItem(
                $"{name}: Max Background FPS {now}",
                $"Suggested for {clients} clients: {suggest} FPS (never below {BackgroundFps.Minimum}).",
                $"Set {suggest} FPS",
                new RelayCommand(() => WriteFps(exe, name, suggest)),
                new RelayCommand(() => RestoreFps(exe, name), () => backup),
                on && fps == suggest));
        }
    }

    private static Dictionary<string, string> ReadConfig(string exe)
    {
        try
        {
            var path = WowConfig.ConfigPathFor(exe);
            return File.Exists(path) ? WowConfig.Parse(File.ReadAllText(path)) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static bool HasBackup(string exe) => File.Exists(WowConfig.ConfigPathFor(exe) + UiScaleFix.BackupSuffix);

    private void WriteFps(string exe, string name, int fps)
    {
        if (UiScaleFix.EditConfig(exe, text => BackgroundFps.WithFps(text, fps)) is { } error) _status.Warn($"{name}: Max Background FPS not changed – {error}");
        else _status.Ok($"{name}: Max Background FPS set to {fps} in Config.wtf (backup kept). It takes effect when the clients start.");
        RefreshInstalls();
    }

    private void RestoreFps(string exe, string name)
    {
        string original;
        try
        {
            original = File.ReadAllText(WowConfig.ConfigPathFor(exe) + UiScaleFix.BackupSuffix);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _status.Warn($"{name}: no backup of Config.wtf to put back ({e.Message}).");
            return;
        }
        if (UiScaleFix.EditConfig(exe, text => BackgroundFps.WithOriginal(text, original)) is { } error) _status.Warn($"{name}: Max Background FPS not put back – {error}");
        else _status.Ok($"{name}: Max Background FPS is as it was before WoWBoxer changed it.");
        RefreshInstalls();
    }

    // ---------- following the squad ----------

    /// <summary>A client opened or closed, or the main slot changed: keep the switches true for the clients now.</summary>
    public void Now()
    {
        if (Demo.On) return;
        var squad = _squad();
        var pids = squad.Clients.Keys.ToList();
        if (_settings.KeepWowOutOfEfficiency)
            foreach (var pid in pids)
                if (!_keptOut.Contains(pid) && ProcessPower.SetKeepOut(pid, true)) _keptOut.Add(pid);
        _keptOut.RemoveWhere(pid => !pids.Contains(pid) && ProcessInfo.StartTime(pid) is null);
        if (_settings.HighPerformanceGpu && ShowGpu && _installs().Exes.Any(e => !_settings.GpuOriginals.ContainsKey(e.ToLowerInvariant()))) ApplyGpu();
        if (_settings.MainClientAboveNormal)
            foreach (var (pid, priority) in MainPriority.Plan(pids, squad.MainPid, _priorities, ProcessPriority.Get))
                ProcessPriority.Set(pid, priority);
    }

    private int ReleaseEfficiency()
    {
        var count = _keptOut.Count(pid => ProcessPower.SetKeepOut(pid, false));
        _keptOut.Clear();
        return count;
    }

    private void RestorePriorities()
    {
        foreach (var (pid, priority) in MainPriority.RestoreAll(_priorities)) ProcessPriority.Set(pid, priority);
    }

    /// <summary>At start: the graphics preference is set again if the switch is on (it is put back when the app quits).</summary>
    public void OnAppStart()
    {
        if (_settings.HighPerformanceGpu && !Demo.On && ShowGpu) ApplyGpu();
        Now();
    }

    /// <summary>The app quits: every change goes back (Windows decides on Efficiency mode, own priorities, own graphics preference).</summary>
    public void OnAppExit()
    {
        if (Demo.On) return;
        ReleaseEfficiency();
        RestorePriorities();
        if (_settings.GpuOriginals.Count > 0) RestoreGpu(_settings);
    }

    /// <summary>Velopack's uninstall hook: the app goes away, so do its changes.</summary>
    public static void RestoreOnUninstall()
    {
        var settings = AppSettings.Load();
        if (settings.GpuOriginals.Count > 0) RestoreGpu(settings);
        if (!settings.KeepWowOutOfEfficiency && !settings.MainClientAboveNormal) return;
        foreach (var client in SystemFacts.WowClients())
        {
            if (settings.KeepWowOutOfEfficiency) ProcessPower.SetKeepOut(client.Pid, false);
            if (settings.MainClientAboveNormal && ProcessPriority.Get(client.Pid) == MainPriority.AboveNormal) ProcessPriority.Set(client.Pid, MainPriority.Normal);
        }
    }
}

/// <summary>One install's background FPS row in Settings › Performance.</summary>
public sealed record BackgroundFpsItem(string Title, string Detail, string SetLabel, ICommand Set, ICommand Restore, bool IsSuggested);
