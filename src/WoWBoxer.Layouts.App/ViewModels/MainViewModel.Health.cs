using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Help › Health check ("Fix my setup"): read-only checks of the things that most often spoil a squad – display mode,
/// administrator rights, display scaling, Smart App Control, action bars, Max Background FPS, Efficiency mode and the
/// graphics card. A Fix button only where WoWBoxer may fix it itself, on the user's click (plain Windowed in Config.wtf
/// while that install's clients are closed, backup kept), otherwise a how-to. The rows also go into Diagnose and Report a
/// problem. Nothing is sent to the game.
/// </summary>
public sealed partial class MainViewModel
{
    public ObservableCollection<HealthRowItem> HealthRows { get; } = [];

    private string _healthSummary = "Not checked yet.";
    private bool _healthBusy;

    public string HealthSummary { get => _healthSummary; private set => Set(ref _healthSummary, value); }

    public ICommand RunHealthCheckCommand => _runHealth ??= new RelayCommand(() => _ = RunHealthCheckAsync(), () => !_healthBusy);
    private ICommand? _runHealth;

    /// <summary>The facts, gathered read-only. Process and registry reads run off the UI thread.</summary>
    private Task<HealthFacts> HealthFactsAsync()
    {
        var (installs, monitors, bars, keepOut) = (HealthInstallExes(), Monitors.ToList(), ActionBarVerdict(), KeepOutOfEfficiencyOn);
        return Task.Run(() => GatherHealth(installs, monitors, bars, keepOut));
    }

    private static HealthFacts GatherHealth(List<string> installs, List<MonitorInfo> monitors, (int, int, string)? bars, bool keepOut) => Demo.On
        ? new HealthFacts
        {
            Installs = [new HealthInstall("Classic Era", @"C:\Games\World of Warcraft\_classic_era_\WowClassic.exe", new Dictionary<string, string> { ["gxMaximize"] = "0", ["maxFPSBk"] = "30" }, 3)],
            Monitors = monitors,
            SmartAppControl = SmartAppControlState.Off,
            ActionBars = bars,
            Gpus = ["Demo graphics card"],
        }
        : new()
    {
        Installs = installs.Select(ReadInstall).ToList(),
        Clients = SystemFacts.WowClients(),
        AppElevated = ProcessInfo.CurrentElevation() == Elevation.Elevated,
        Monitors = monitors,
        SmartAppControl = SystemFacts.SmartAppControl(),
        ActionBars = bars,
        Gpus = SystemFacts.Gpus(),
        GpuPreferences = SystemFacts.GpuPreferences(),
        KeepOutOfEfficiency = keepOut,
    };

    /// <summary>Settings › Performance's Efficiency switch (item 2); false until that exists.</summary>
    private bool KeepOutOfEfficiencyOn => _settings.KeepWowOutOfEfficiency;

    /// <summary>The squad's install and every install with an open client.</summary>
    private List<string> HealthInstallExes()
    {
        var exes = new List<string>();
        if (SquadExe is { } squad) exes.Add(squad);
        foreach (var w in Windows)
            if (w.Window.ExePath is { Length: > 0 } exe && !exes.Contains(exe, StringComparer.OrdinalIgnoreCase)) exes.Add(exe);
        return exes;
    }

    private static HealthInstall ReadInstall(string exe)
    {
        IReadOnlyDictionary<string, string> config;
        try
        {
            var path = WowConfig.ConfigPathFor(exe);
            config = File.Exists(path) ? WowConfig.Parse(File.ReadAllText(path)) : new Dictionary<string, string>();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            config = new Dictionary<string, string>();
        }
        var name = GameDetection.DisplayName(GameDetection.GameOf(exe));
        return new HealthInstall(name, exe, config, Sandbox.Active ? 0 : UiScaleFix.RunningClients(Path.GetDirectoryName(exe)!));
    }

    /// <summary>The action-bar verdict of the current layout (the same as the map's), or null when there is nothing to judge.</summary>
    private (int Fit, int Count, string Text)? ActionBarVerdict()
    {
        if (Current is null || Current.Slots.Count < 2 || Monitors.Count == 0 || !ActionBars.Knows(SquadGame)) return null;
        var count = Current.Slots.Count;
        var fits = Enumerable.Range(0, count).Count(i => AddonFits(i) || SlotCheck(i, UiScaleNow, live: false).Fits);
        return (fits, count, LayoutAdvice);
    }

    public async Task RunHealthCheckAsync()
    {
        if (_healthBusy) return;
        _healthBusy = true;
        HealthSummary = "Checking …";
        try
        {
            var rows = HealthCheck.Rows(await HealthFactsAsync());
            HealthRows.Clear();
            foreach (var r in rows) HealthRows.Add(new HealthRowItem(r, new RelayCommand(() => FixHealth(r))));
            var warnings = rows.Count(r => r.Level == HealthLevel.Warning);
            HealthSummary = warnings == 0
                ? $"Everything looks right ({rows.Count} checks, {DateTime.Now:HH:mm})."
                : $"{warnings} thing{(warnings == 1 ? "" : "s")} to look at ({DateTime.Now:HH:mm}).";
        }
        finally
        {
            _healthBusy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>The Health check as text for Diagnose and the full report (read-only, synchronous).</summary>
    public string HealthText() => HealthCheck.Text(HealthCheck.Rows(GatherHealth(HealthInstallExes(), Monitors.ToList(), ActionBarVerdict(), KeepOutOfEfficiencyOn)));

    /// <summary>The Health check for reports; a failure never stops a report.</summary>
    private string SafeHealthText()
    {
        try
        {
            return HealthText();
        }
        catch (Exception e)
        {
            return "(Health check failed: " + e.Message + ")\n";
        }
    }

    /// <summary>One line for the short report.</summary>
    private string HealthSummaryLine()
    {
        try
        {
            return HealthCheck.Summary(HealthCheck.Rows(GatherHealth(HealthInstallExes(), Monitors.ToList(), ActionBarVerdict(), KeepOutOfEfficiencyOn)));
        }
        catch (Exception e)
        {
            return "failed: " + e.Message;
        }
    }

    private void FixHealth(HealthRow row)
    {
        if (row.FixId is not { } fix) return;
        if (fix.StartsWith(HealthCheck.FixWindowed, StringComparison.Ordinal))
            MakeWindowed(fix[HealthCheck.FixWindowed.Length..]);
        else if (fix == HealthCheck.FixEfficiency)
            FixEfficiencyFromHealth();
        else if (fix == HealthCheck.FixPerformance)
            SelectedTab = AppTab.Settings;
        _ = RunHealthCheckAsync();
    }

    /// <summary>Health check's Efficiency fix; item 2 turns on the Performance switch.</summary>
    private void FixEfficiencyFromHealthCore() => Performance.KeepOutOfEfficiency = true;

    private void FixEfficiencyFromHealth()
    {
        FixEfficiencyFromHealthCore();
        SelectedTab = AppTab.Settings;
    }

    /// <summary>
    /// "Make windowed" (backlog 2b): plain Windowed (gxWindow 1, gxMaximize 0) in the install's Config.wtf – only while
    /// all its clients are closed, because WoW rewrites the file when a client closes. A one-time backup is kept.
    /// </summary>
    private void MakeWindowed(string exe)
    {
        var name = GameDetection.DisplayName(GameDetection.GameOf(exe));
        var error = UiScaleFix.EditConfig(exe, text => WowConfig.WithValue(WowConfig.WithValue(text, "gxWindow", "1"), "gxMaximize", "0"));
        if (error is null) Status.Ok($"{name}: Display Mode set to Windowed in Config.wtf (backup kept). It takes effect when the clients start.");
        else Status.Warn($"{name}: Display Mode not changed – {error}");
    }
}

/// <summary>A Health check row for the Help tab, with its Fix button.</summary>
public sealed class HealthRowItem(HealthRow row, ICommand fix)
{
    public HealthRow Row { get; } = row;
    public string Title => Row.Title;
    public string Detail => Row.Detail;
    public string HowTo => Row.HowTo;
    public bool HasHowTo => Row.HowTo.Length > 0;
    public string LevelText => Row.LevelText;
    public HealthLevel Level => Row.Level;
    public bool HasFix => Row.FixId is not null;
    public string FixLabel => Row.FixLabel ?? "Fix";
    public ICommand Fix { get; } = fix;
}
