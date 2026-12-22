using System.Diagnostics;
using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>What the open WoW window in a slot really is right now: its game area, the action bar's effective aspect
/// (aspect / UI Scale) and whether Windows has it "always on top".</summary>
public sealed record LiveSlot(int Width, int Height, double Effective, bool Topmost);

/// <summary>What the view model needs from the window (dialogs, clipboard, overlays).</summary>
public interface IUserDialogs
{
    string? Prompt(string title, string message, string initial);
    bool Confirm(string title, string message);
    /// <summary>A question with several answers; returns the index of the button, or -1 when the dialog was closed (Esc).</summary>
    int Choose(string title, string message, IReadOnlyList<string> buttons);
    /// <summary>The import dialog: returns the code when it is valid and the user pressed OK (live check with <paramref name="check"/>).</summary>
    string? AskShareCode(Func<string, (bool Ok, string Message)> check, string? initial = null, Func<string, LayoutProfile?>? preview = null);
    string? OpenFile(string filter);
    string? SaveFile(string filter, string fileName);
    void CopyToClipboard(string text);
    void ShowIdentify(IReadOnlyList<(PixelRect Rect, string Number, string Caption)> labels, TimeSpan? duration = null);
}

/// <summary>
/// The whole app's state. Start/Stop: while started, the app watches for WoW windows and puts each new one in the next
/// free slot. It opens stopped (nothing is touched) unless a shortcut, "--resume" or the Settings switch starts it. Flow: how many clients → pick a layout → pick the monitors → fine-tune on the canvas; the one primary
/// button opens the missing clients or re-arranges. The current layout is always a saved profile (auto-saved); every
/// edit can be undone and moves the open WoW windows right away.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    public const string WebsiteUrl = "https://wowboxer.com";
    public const string WebsiteGuideUrl = WebsiteUrl + "/guides/getting-started/";

    private readonly ProfileStore _store = new(AppSettings.ProfilesFolder);
    private readonly AppSettings _settings;
    private readonly IUserDialogs _dialogs;
    private readonly Stack<UndoStep> _undo = new();

    /// <summary>One undo step: the layout, and for squad reorders also which window and WoW account were in which row.</summary>
    private sealed record UndoStep(LayoutProfile Profile, Dictionary<nint, int>? WindowSlots = null, List<string>? Accounts = null);
    private readonly SemaphoreSlim _liveLock = new(1, 1);
    private ProfileItem? _selectedProfile;
    private LayoutProfile? _current;
    private int _selectedSlotIndex = -1;
    private IReadOnlyList<MonitorInfo> _monitors = [];
    private CancellationTokenSource? _live;
    private bool _busy;
    private AppTab _tab;
    private StatusLine? _lastStatus;
    private bool _loaded;   // opening the app never moves windows; only edits do
    private readonly ClientLauncher _launcher = new();
    private readonly SlotKeeper _keeper = new();   // which open window sits in which slot (always watching)
    private bool _paused;
    private DateTime _openingUntil;                // after "Open N WoW clients": the button says "Awaiting clients" until then

    /// <param name="paused">Open stopped: no window is placed until Start.</param>
    public MainViewModel(AppSettings settings, IUserDialogs dialogs, bool paused = false)
    {
        _paused = paused;
        _settings = settings;
        _dialogs = dialogs;
        _tab = Enum.TryParse<AppTab>(settings.LastTab, out var tab) ? tab : AppTab.Setup;
        Hover = new HoverViewModel(settings, Status, OpenSwitchingGuide, OpenUrl);
        TaskbarHide = new TaskbarViewModel(settings, Status, () =>
        {
            RefreshMonitors();
            OnPropertyChanged(nameof(TaskbarHint));
        });
        Sound = new SoundViewModel(settings, Status, SoundSquadNow, OpenSoundGuide);
        Performance = new PerformanceViewModel(settings, Status, SoundSquadNow, () => (HealthInstallExes(), Current?.Slots.Count ?? 0));
        ReportProblemCommand = new RelayCommand(() => ReportRequested?.Invoke());
        Guide = new GuideViewModel(Hover, new RelayCommand(() => SelectedTab = AppTab.Help), new RelayCommand(() => SelectedTab = AppTab.Settings));

        SetTabCommand = new RelayCommand(p => SelectedTab = Enum.Parse<AppTab>(p!.ToString()!));
        MoreClientsCommand = new RelayCommand(() => ClientCount++, () => ClientCount < Presets.MaxClients);
        FewerClientsCommand = new RelayCommand(() => ClientCount--, () => ClientCount > Presets.MinClients);
        ResetCommand = new RelayCommand(ResetToPreset, () => Current is not null);
        UndoCommand = new RelayCommand(Undo, () => _undo.Count > 0);
        SaveAsCommand = new RelayCommand(SaveAs, () => Current is not null);
        RenameCommand = new RelayCommand(Rename, () => _selectedProfile is not null);
        DeleteCommand = new RelayCommand(Delete, () => _selectedProfile is not null && Profiles.Count > 1);
        CopyCodeCommand = new RelayCommand(CopyCode, () => Current is not null);
        ImportCodeCommand = new RelayCommand(ImportCode);
        ImportFileCommand = new RelayCommand(ImportFile);
        ExportFileCommand = new RelayCommand(ExportFile, () => Current is not null);
        CaptureCommand = new RelayCommand(Capture);
        RefreshWindowsCommand = new RelayCommand(RefreshWindows);
        IdentifyCommand = new RelayCommand(Identify);
        ArrangeCommand = new RelayCommand(() => _ = ArrangeAsync(), () => !_busy && Current is not null && Windows.Count > 0);
        PrimaryCommand = new RelayCommand(Primary, () => !_busy && Current is not null && (_paused || !Opening));
        OpenClientsCommand = new RelayCommand(OpenClients, () => !_busy && Current is not null && Missing > 0);
        OpenBattleNetCommand = new RelayCommand(OpenBattleNet);
        IncludeCommand = new RelayCommand(Include);
        PauseCommand = new RelayCommand(() => Paused = !Paused);
        StartCommand = new RelayCommand(() => Paused = false, () => _paused);
        StopCommand = new RelayCommand(() => Paused = true, () => !_paused);
        RestoreFramesCommand = new RelayCommand(RestoreFrames);
        OpenLogsCommand = new RelayCommand(() => Open(StatusLog.LogFolder));
        OpenLayoutsFolderCommand = new RelayCommand(() => Open(AppSettings.ProfilesFolder));
        ExperimentalSwitches = [.. ExperimentalFeatures.All.Select(f => new ExperimentalSwitch(f, settings, Status, (_, _) =>
        {
            OnPropertyChanged(nameof(LivePreviewsOn));
            UpdatePreviews();
        }))];
        DiagnoseCommand = new RelayCommand(() => _ = DiagnoseAsync(), () => !_busy);
        OpenUrlCommand = new RelayCommand(p => OpenUrl(p as string));
        BrowseBattleNetCommand = new RelayCommand(BrowseBattleNet);
        ShowFirstRunCommand = new RelayCommand(() => FirstRunRequested?.Invoke());
        OpenDiscordCommand = new RelayCommand(() => OpenUrl(Community.Links.Discord));
        OpenYouTubeCommand = new RelayCommand(() => OpenUrl(Community.Links.YouTube));
        OpenWebsiteCommand = new RelayCommand(() => OpenUrl(Community.Links.Website));
        Community.SupportersChanged += OnSupportersChanged;
        Support.CountAppOpen();   // the Ko-fi card's "I've already supported" re-asks after 10 starts (or 14 days)

        Status.Lines.CollectionChanged += (_, _) => LastStatus = Status.Lines.LastOrDefault();
        Layouts =
        [
            Card(PresetKind.Side, "Main + side", "Main big, followers stacked beside it. 2+ monitors: the main fills monitor 1, followers go on the others. 6–10 clients: one block per party."),
            Card(PresetKind.Overlay, "Overlays", "Main fills the screen; followers float in a row along the bottom – one row per party."),
            Card(PresetKind.Grid, "Grid", "Every client the same size, spread evenly over your monitors."),
            Card(PresetKind.Custom, "Custom", "Your own arrangement: keeps what is on the map – drag, resize and line up windows anywhere, across monitors too. Saved as a draft on every change."),
        ];
        FlipSplitCommand = new RelayCommand(FlipSplit, () => HasSplit);
        _monitorCheck.Tick += (_, _) =>
        {
            _monitorCheck.Stop();
            CheckScreens();
        };

        CloseMineCommand = new RelayCommand(() => _launcher.CloseMine(Status), () => _launcher.Started.Count > 0);
        RefreshHintsCommand = new RelayCommand(() =>
        {
            ReadWowAccounts();
            Status.Info($"Read {WowAccounts.Count} WoW account(s) and {WowAccounts.Sum(a => a.Characters.Count)} character(s) from the WTF folder.");
        });
        BrowseGameCommand = new RelayCommand(BrowseGame);
        FitActionBarCommand = new RelayCommand(FitActionBar, () => HasSlot);
        FixUiScaleCommand = new RelayCommand(FixUiScale, () => Current is not null);
        ResetUiScaleCommand = new RelayCommand(ResetUiScale, () => UiScaleNow.Use);

        RefreshMonitors();
        LoadProfiles();
        Profiles.CollectionChanged += (_, _) => RefreshLayoutTargets();   // the Layout N dropdowns list the saved layouts
        RefreshWindows();
        ReadWowAccounts();
        ApplyOnTop();
        // Keeps "on top" right when Windows changes the foreground window or a WoW window moves (listening only).
        _guard = new ZOrderGuard(WantedZOrder, OnZCorrected, OnZFight) { MustNotBeOnTop = h => _onTopReleased || _tooBig.Contains(h) || _keeper.IsNotInUse(h) };
        _keeper.Refused = OnClientKeepsSize;
        _keeper.MaximizedByUser = (_, slot) => Status.Info($"Window {slot + 1} is maximised: WoWBoxer leaves it alone until you restore it, then it goes back to its slot. (If you did not maximise it yourself: in WoW set Display Mode = Windowed.)");
        _lastRunning = RunningClientsNow();
        _loaded = true;
        TickSupport();    // the Ko-fi card (when due) is there the moment the window opens
        ApplyHotkeys();   // window swap (Settings › Advanced): registers its hotkeys only when switched on
        AutoFitUiScale("the app started");
    }

    private readonly ZOrderGuard? _guard;
    private readonly Dictionary<nint, DateTime> _zLogged = [];
    private int _lastRunning;

    /// <summary>
    /// The open WoW windows with the z-order of the slot each one is in. Nothing while paused. A window whose slot wants
    /// "on top" is not kept on top while it is larger than its slot, or while the user has released "on top"
    /// (#help 2026-11-30: a full-size on-top follower covered everything and only Alt+F4 helped).
    /// </summary>
    private IReadOnlyList<(nint Handle, ZOrder Z)> WantedZOrder()
    {
        if (Placed is not { } placed || _paused) return [];
        var rects = _lastPlan is { } plan && plan.Slots.Count == placed.Slots.Count ? plan.Slots.Select(s => s.Rect).ToList() : null;
        var list = new List<(nint, ZOrder)>();
        var tooBig = new List<(GameWindowItem Window, PixelRect Slot, PixelRect Now)>();
        foreach (var w in Windows)
        {
            if (w.Slot - 1 >= placed.Slots.Count || !WindowFinder.StillOwnedBy(w.Window)) continue;
            var z = placed.Slots[w.Slot - 1].Z;
            // maximised by the user: not a resize by the game – its z-order is left alone until it is restored (#help 2026-12-15)
            if (_keeper.LeavesMaximized(w.Window.Handle, rects?[w.Slot - 1])) continue;
            if (z == ZOrder.Top && rects is not null)
            {
                var now = WindowFinder.VisibleRectOf(w.Window.Handle);
                var slot = rects[w.Slot - 1];
                if (OnTopRule.TooBig(z, now, slot)) tooBig.Add((w, slot, now));
                z = OnTopRule.Effective(z, now, slot, _onTopReleased);
            }
            else if (z == ZOrder.Top && _onTopReleased) z = ZOrder.Normal;
            list.Add((w.Window.Handle, z));
        }
        // clients without a slot are never on top – the guard takes it off whatever sets it (#help 2026-12-02)
        foreach (var (h, _) in _keeper.NotInUse) list.Add((h, ZOrder.Normal));
        SendTooBigBack(tooBig, placed);
        return list;
    }

    /// <summary>"Release on top" (tray): no WoW window is kept on top until Re-arrange, Start or another layout.</summary>
    private bool _onTopReleased;

    private readonly HashSet<nint> _tooBig = [];      // wants "on top" but is larger than its slot right now
    private readonly HashSet<nint> _sentBack = [];    // … and was put behind the main window for it
    private readonly Dictionary<nint, DateTime> _tooBigSaid = [];

    /// <summary>
    /// A follower that should be on top got larger than its slot: it goes behind the main window once (so it cannot
    /// cover it) and the user is told once per window every 10 minutes. It comes back on top when it fits again.
    /// </summary>
    private void SendTooBigBack(List<(GameWindowItem Window, PixelRect Slot, PixelRect Now)> tooBig, LayoutProfile placed)
    {
        var now = tooBig.Select(t => t.Window.Window.Handle).ToHashSet();
        _tooBig.Clear();
        _tooBig.UnionWith(now);
        _sentBack.RemoveWhere(h => !now.Contains(h));   // fits again: sent back again if it grows again
        if (tooBig.Count == 0) return;
        var main = MainWindow(placed, now);
        foreach (var (w, slot, rect) in tooBig)
        {
            if (_sentBack.Contains(w.Window.Handle)) continue;
            if (!_paused && _keeper.IsSettling(w.Window.Handle)) continue;   // still being placed: just not on top yet
            _sentBack.Add(w.Window.Handle);
            WindowPlacer.SendBack(w.Window.Handle, main);
            if (_tooBigSaid.TryGetValue(w.Window.Handle, out var at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(10)) continue;
            _tooBigSaid[w.Window.Handle] = DateTime.UtcNow;
            Status.Warn(ClientSizeText.TooBigForOnTop(w.Slot, slot, rect));
        }
    }

    /// <summary>The main window: the biggest squad window in a slot that is not "on top" (0 when there is none).</summary>
    private nint MainWindow(LayoutProfile placed, ICollection<nint>? except = null) =>
        Windows.Where(w => w.Slot - 1 < placed.Slots.Count && placed.Slots[w.Slot - 1].Z != ZOrder.Top && except?.Contains(w.Window.Handle) != true)
            .OrderByDescending(w => { var r = WindowFinder.VisibleRectOf(w.Window.Handle); return (long)r.Width * r.Height; })
            .Select(w => w.Window.Handle).FirstOrDefault();

    // ---------- clients not in use (fewer slots than clients) ----------

    private readonly HashSet<nint> _parkedDone = [];   // not-in-use windows already put behind the main / minimised

    /// <summary>Clients without a slot, greyed in Your squad with their number.</summary>
    public ObservableCollection<NotInUseItem> NotInUse { get; } = [];

    public bool HasNotInUse => NotInUse.Count > 0;

    /// <summary>The note on the map: "2 clients not in use – behind the main window"; "" when none.</summary>
    public string NotInUseText => NotInUse.Count == 0 ? ""
        : $"{NotInUse.Count} client{(NotInUse.Count == 1 ? "" : "s")} not in use – {NotInUsePlace}. Raise the client count to use {(NotInUse.Count == 1 ? "it" : "them")} again.";

    private string NotInUsePlace => _settings.MinimizeNotInUse ? "minimised" : "behind the main window";

    /// <summary>Settings › Windows: 0 = behind the main window (default), 1 = minimise.</summary>
    public int NotInUseChoice
    {
        get => _settings.MinimizeNotInUse ? 1 : 0;
        set
        {
            if ((value == 1) == _settings.MinimizeNotInUse) return;
            SetSetting(() => _settings.MinimizeNotInUse = value == 1);
            _parkedDone.Clear();   // apply the new choice to the clients not in use now
            ParkNotInUse();
            UpdateNotInUseView(force: true);
        }
    }

    /// <summary>
    /// Clients that have no slot (the client count went down, another layout) are never left on top of anything: each is
    /// taken off "always on top" and put behind the main window, or minimised – once when it loses its slot; the z-order
    /// guard keeps it off top after that. Not while paused. They get their slot (and its "on top") back in number order.
    /// </summary>
    private void ParkNotInUse()
    {
        var now = _keeper.NotInUse.Select(n => n.Window).ToHashSet();
        _parkedDone.IntersectWith(now);
        if (_paused || now.Count == 0 || Placed is not { } placed) return;
        var main = MainWindow(placed);
        foreach (var (h, _) in _keeper.NotInUse)
            if (_parkedDone.Add(h)) WindowPlacer.Park(h, main, _settings.MinimizeNotInUse);
    }

    private void UpdateNotInUseView(bool force = false)
    {
        var items = _keeper.NotInUse.Select(n => new NotInUseItem(n.Number, $"Not in use – {NotInUsePlace}",
            $"Client {n.Number} has no slot: the layout has {Current?.Slots.Count ?? 0}. It is never on top; raise the client count to use it again.")).ToList();
        if (!force && items.SequenceEqual(NotInUse)) return;
        NotInUse.Clear();
        foreach (var item in items) NotInUse.Add(item);
        OnPropertyChanged(nameof(HasNotInUse));
        OnPropertyChanged(nameof(NotInUseText));
    }

    /// <summary>
    /// "Release on top" (tray, Setup): takes every WoW window off "always on top" at once – the one-click way out when a
    /// window covers the others. Re-arrange, Start or another layout put "on top" back.
    /// </summary>
    public void ReleaseOnTop()
    {
        _onTopReleased = true;
        ApplyOnTop();
        foreach (var w in Windows) if (WindowFinder.StillOwnedBy(w.Window) && WindowPlacer.IsTopmost(w.Window.Handle)) WindowPlacer.ApplyZOrder(w.Window.Handle, ZOrder.Normal);
        Status.Info("\"On top\" released: no WoW window is kept on top now. Re-arrange (or Start) puts it back.");
        OnPropertyChanged(nameof(OnTopReleased));
    }

    public bool OnTopReleased => _onTopReleased;

    /// <summary>Tray: "on top" as the layout says again (after <see cref="ReleaseOnTop"/>), without moving any window.</summary>
    public void PutOnTopBack()
    {
        ResumeOnTop();
        _guard?.Resume();
        ApplyOnTop();
        Status.Info("\"On top\" is back as the layout says.");
    }

    /// <summary>Re-arrange, Start or another layout: "on top" as the layout says again.</summary>
    private void ResumeOnTop()
    {
        _sentBack.Clear();
        if (!_onTopReleased) return;
        _onTopReleased = false;
        OnPropertyChanged(nameof(OnTopReleased));
    }

    /// <summary>The guard gave up on a window: another program keeps changing its "on top" (#help 2026-11-10, Altsy).</summary>
    private void OnZFight(nint handle)
    {
        var slot = Windows.FirstOrDefault(w => w.Window.Handle == handle)?.Slot ?? 0;
        Status.Warn($"Window {slot}: something else keeps changing its \"on top\" – another window tool (PowerToys Always On Top, a pin or \"keep on top\" app) or a second copy of WoWBoxer. WoWBoxer stopped correcting it, so the windows stop flipping. Turn the other tool off for WoW, then press Re-arrange.");
    }

    private readonly Dictionary<(nint, int, int), DateTime> _keepsSaid = [];

    /// <summary>
    /// The game put a window back to its own size a few times in a row: WoWBoxer stopped resizing it (SlotKeeper.HoldLimit).
    /// Said once per window and size for 10 minutes (each swap or Re-arrange tries again). Called on any thread.
    /// </summary>
    private void OnClientKeepsSize(nint handle, int slot, PixelRect kept)
    {
        var key = (handle, kept.Width, kept.Height);   // the size, not the place: a swap gives the same size in another slot
        lock (_keepsSaid)
        {
            if (_keepsSaid.TryGetValue(key, out var at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(10)) return;
            _keepsSaid[key] = DateTime.UtcNow;
        }
        var plan = _lastPlan;
        var wanted = plan is not null && slot < plan.Slots.Count ? plan.Slots[slot].Rect : default;
        var onTop = plan is not null && slot < plan.Slots.Count && plan.Slots[slot].Slot.Z == ZOrder.Top;
        // a little larger than its slot (Forever's smallest width) is no problem to fix: a note, not a warning
        Status.Report(wanted.Width > 0 && OnTopRule.Fits(kept, wanted) ? StatusLevel.Info : StatusLevel.Warn,
            ClientSizeText.KeepsSize(slot + 1, wanted, kept, plan?.Game ?? WowGame.Unknown, onTop));
    }

    private void OnZCorrected(nint handle, ZOrder z)
    {
        var slot = Windows.FirstOrDefault(w => w.Window.Handle == handle)?.Slot ?? 0;
        // still being placed (a switch to Overlays): a follower gets "on top" only once it has shrunk to its slot
        // (OnTopRule), so the guard may set it first – that is the placement, not something taking it away
        if (z == ZOrder.Top && _keeper.IsSettling(handle)) return;
        if (_zLogged.TryGetValue(handle, out var at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(1)) return;   // log once a minute per window
        _zLogged[handle] = DateTime.UtcNow;
        Status.Info($"Window {slot}: \"on top\" was {(z == ZOrder.Top ? "lost" : "set by something else")} – put right again.");
    }

    /// <summary>How many clients of the squad's install are running (Auto-fit may only write while this is 0).</summary>
    private int RunningClientsNow() =>
        SquadExe is { } exe ? UiScaleFix.RunningClients(Path.GetDirectoryName(exe)!) : -1;

    // =====================================================================================
    // State
    // =====================================================================================

    public StatusLog Status { get; } = new();
    public GuideViewModel Guide { get; }
    public HoverViewModel Hover { get; }
    /// <summary>Settings › Windows: hide the Windows taskbar while WoWBoxer runs.</summary>
    public TaskbarViewModel TaskbarHide { get; }

    /// <summary>"Sound follows the main window" (Settings › Sound, the speaker on Setup).</summary>
    public SoundViewModel Sound { get; }
    /// <summary>Settings › Performance (QoL round): Efficiency mode, main priority, graphics card, background FPS.</summary>
    public PerformanceViewModel Performance { get; }
    public ObservableCollection<ProfileItem> Profiles { get; } = [];
    public ObservableCollection<GameWindowItem> Windows { get; } = [];
    public ObservableCollection<PartyMember> Party { get; } = [];
    /// <summary>The layout cards, each with a live mini preview for the current clients and monitors.</summary>
    public IReadOnlyList<LayoutCard> Layouts { get; }

    private LayoutCard Card(PresetKind kind, string title, string blurb) => new(kind, title, blurb) { Apply = new RelayCommand(() => PickLayout(kind)) };

    /// <summary>A layout card: Custom keeps what is on the map; any other card asks first when leaving unsaved Custom changes.</summary>
    private void PickLayout(PresetKind kind)
    {
        if (Current is null || kind == Current.Preset) return;
        if (kind == PresetKind.Custom)
        {
            ChooseCustom();   // keeps what is on the map – never fixed positions
            return;
        }
        LeaveCustom(switchingLayout: false);
        ApplyKind(kind);
        RememberPicked(LayoutTarget.OfPreset(kind));
    }
    public IReadOnlyList<int> ClientCounts { get; } = Enumerable.Range(Presets.MinClients, Presets.MaxClients - Presets.MinClients + 1).ToList();
    public IReadOnlyList<WowClass> Classes { get; } = [WowClasses.Automatic, .. WowClasses.All];
    public IReadOnlyList<AspectChoice> AspectChoices { get; } =
    [
        new(4.0 / 3, "4:3 – full Classic action bar"),
        new(1.25, "5:4 – a little narrower allowed"),
        new(0, "Off – use the window as drawn"),
    ];

    public event Action? FirstRunRequested;

    /// <summary>"Report a problem" (Guide, Settings, tray): the window shows the report from <see cref="BuildReport"/>.</summary>
    public event Action? ReportRequested;

    /// <summary>The full version, pre-release part included ("0.7.0-beta.1"), without the build's commit id.</summary>
    public static string AppVersion { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";

    public string Version => AppVersion;

    public string WindowTitle => $"{AppFlavor.Name} {Version}";

    /// <summary>A local dev build (tools/dev-build.ps1): DEV badge in the title bar.</summary>
    public bool IsDevBuild => AppFlavor.IsDev;

    public AppTab SelectedTab
    {
        get => _tab;
        set
        {
            if (!Set(ref _tab, value)) return;
            _settings.LastTab = value.ToString();
            _settings.Save();
            if (value == AppTab.Help) _ = RunHealthCheckAsync();
            if (value == AppTab.Settings) Performance.RefreshInstalls();   // read-only; the rows are fresh each time Help opens
        }
    }

    public StatusLine? LastStatus { get => _lastStatus; private set => Set(ref _lastStatus, value); }

    public IReadOnlyList<MonitorInfo> Monitors { get => _monitors; private set => Set(ref _monitors, value); }

    public string MonitorSummary => string.Join("    ", Monitors.Select(m => $"Monitor {m.Index}: {m.Bounds.Width}×{m.Bounds.Height} · {m.ScalePercent} %"));

    public LayoutProfile? Current
    {
        get => _current;
        private set
        {
            // The Offhand companion is off in this build (BuildFeatures): a saved layout whose main spans two monitors is
            // placed with the main on its own monitor, and no add-on monitor data is written.
            if (!BuildFeatures.OffhandCompanion && value is { MainSpans: true }) value = Presets.SpanMain(value, Monitors, on: false);
            if (!Set(ref _current, value)) return;
            SyncSwapToLayout();
            foreach (var name in new[] { nameof(Borderless), nameof(CoverTaskbar), nameof(SelectedAspect), nameof(OptionsDifferText), nameof(OptionsDiffer), nameof(ClientCount), nameof(LayoutTitle), nameof(SavedText), nameof(CurrentLayoutText) })
                OnPropertyChanged(name);
            RefreshScreens();
            if ((value?.Slots.Count ?? 0) != _slotChoices.Count)
            {
                OnPropertyChanged(nameof(SlotChoices));
                RefreshWindows();   // fewer slots free windows, more slots take waiting ones
            }
            RefreshCards();
            RefreshParty();
            RaiseSlotProperties();
        }
    }

    public string LayoutTitle => Current is null ? "No layout" : Current.Name;
    public string SavedText => CustomSavedText;

    public ProfileItem? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (value is null || value == _selectedProfile) return;
            LeaveCustom(switchingLayout: true);   // asks only for an unsaved custom arrangement
            if (_beforeFallback is { } saved && _selectedProfile is not null)
            {
                _selectedProfile.Profile = saved;   // the 1-monitor stand-in was never saved: leave the saved layout behind
                _beforeFallback = null;
            }
            if (!Set(ref _selectedProfile, value)) return;
            _undo.Clear();
            _redo.Clear();
            MonitorNotice = "";
            _guard?.Resume();
            ResumeOnTop();
            Current = value.Profile;
            LoadDraft();
            _selection.Clear();
            RaiseSelection();
            CheckScreens();   // its monitors may be numbered differently now, or not connected
            SelectedSlotIndex = 0;
            LastProfileName = value.Name;
            RememberPicked(LayoutTarget.OfSaved(value.Name));
            ScheduleLive();
        }
    }

    public int SelectedSlotIndex
    {
        get => _selectedSlotIndex;
        set
        {
            if (!Set(ref _selectedSlotIndex, value)) return;
            if (value != _expandedIndex) ExpandedIndex = -1;   // selecting another row closes the open details
            RaiseSlotProperties();
        }
    }

    private int _expandedIndex = -1;

    /// <summary>The squad row whose details are open (-1 = none). Its window is the selected one.</summary>
    public int ExpandedIndex
    {
        get => _expandedIndex;
        set
        {
            if (!Set(ref _expandedIndex, value)) return;
            for (var i = 0; i < Party.Count; i++) Party[i].IsExpanded = i == value;
        }
    }

    private void ToggleDetails(int index)
    {
        if (ExpandedIndex == index)
        {
            ExpandedIndex = -1;
            return;
        }
        SelectedSlotIndex = index;
        ExpandedIndex = index;
    }

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value)) CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Stopped (Start/Stop button, tray): no window is moved or re-stacked until Start.</summary>
    public bool Paused
    {
        get => _paused;
        set
        {
            if (!Set(ref _paused, value)) return;
            if (value)
            {
                _live?.Cancel();
                Status.Info("Stopped: WoW windows are left alone until you press Start.");
            }
            else
            {
                _keeper.Settle();   // windows that opened or moved meanwhile go to their slots now
                _guard?.Resume();
                ResumeOnTop();
                ApplyOnTop();
                Status.Info("Started: every WoW window of the squad goes to its slot.");
            }
            RaiseSquadStatus();
        }
    }

    // =====================================================================================
    // Step 1 + 2: clients and layout
    // =====================================================================================

    /// <summary>How many clients. Changing it re-applies the current layout type for the new number.</summary>
    public int ClientCount
    {
        get => Current?.Clients ?? 3;
        set
        {
            value = Math.Clamp(value, Presets.MinClients, Presets.MaxClients);
            if (Current is null || value == Current.Clients) return;
            ApplyKind(Current.Preset ?? PresetKind.Side, value);
        }
    }

    /// <summary>The current layout's card (none for a captured or imported layout).</summary>
    public LayoutCard? SelectedLayout
    {
        get => Layouts.FirstOrDefault(c => c.Kind == Current?.Preset);
        set
        {
            if (value is not null) PickLayout(value.Kind);
        }
    }

    private void RefreshCards()
    {
        var n = Current?.Clients ?? 3;
        foreach (var card in Layouts)
        {
            card.IsSelected = Current?.Preset == card.Kind;
            card.Monitors = Monitors;
            card.Screens = ChosenScreens;
            // the Custom card shows what choosing it gives: this layout's draft, or the arrangement on the map now
            card.Preview = card.Kind == PresetKind.Custom && Current is not null
                ? (Current.Preset == PresetKind.Custom ? Current : _draft is { } d && d.Custom.Slots.Count == Current.Slots.Count ? d.Custom : Current)
                : TryPreset(card.Kind, n, out var preview, quiet: true) ? preview : null;
        }
        OnPropertyChanged(nameof(SelectedLayout));
    }

    /// <summary>
    /// Applies a layout type, client count or monitor choice (anything not given stays as it is), keeping names and
    /// classes. Undo brings the old one back.
    /// </summary>
    private void ApplyKind(PresetKind kind, int? clients = null, IReadOnlyList<MonitorInfo>? screens = null, PartySplit? split = null, bool? followersOnSecond = null, bool save = true,
        bool? mainSpans = null)
    {
        if (Current is null || !TryPreset(kind, clients ?? Current.Clients, out var preset, quiet: false, screens, split, followersOnSecond, mainSpans: mainSpans)) return;
        ResetSwap(quiet: true);   // a new layout starts at home
        var slots = LayoutHotkeys.KeepSquad(Current, preset).ToList();   // the same rule for a card and a layout hotkey
        // Custom with another number of clients: the windows that exist keep their places
        var keepPlaces = kind == PresetKind.Custom && Current.Preset == PresetKind.Custom && screens is null;
        if (keepPlaces) slots = [.. CustomLayouts.WithCount(Current.Slots, preset)];
        // a new preset brings its own main slot (the large window); Custom keeping its places keeps its crowns
        var mains = keepPlaces ? Current.SwapMainSlots : null;
        Update(Current with { Clients = preset.Clients, Preset = kind, Slots = slots, Screens = preset.Screens, Split = preset.Split, FollowersOnSecond = preset.FollowersOnSecond, SwapMainSlots = mains }, save: save);
        SelectedSlotIndex = 0;
    }

    private void ResetToPreset()
    {
        if (Current is null) return;
        if (Current.Preset is PresetKind.Custom or null)
        {
            // Custom has no fixed positions: back to the layout it was made from (or Main + side)
            if (_draft?.Before is { } before)
            {
                Update(before with { Name = Current.Name });
                Status.Info($"Back to {Presets.DisplayName(before.Preset ?? PresetKind.Side)} as it was before Custom. Your custom arrangement stays as a draft; Ctrl+Z brings it back.");
            }
            else
            {
                ApplyKind(PresetKind.Side);
                Status.Info("Reset to Main + side. Ctrl+Z brings your custom arrangement back.");
            }
            return;
        }
        ApplyKind(Current.Preset.Value);
        Status.Info($"Reset to {Presets.DisplayName(Current.Preset.Value)}. Ctrl+Z brings your changes back.");
    }

    /// <summary>The preset for the chosen monitors (or <paramref name="screens"/>); split and overlay rows as the current layout has them.</summary>
    private bool TryPreset(PresetKind kind, int clients, out LayoutProfile profile, bool quiet, IReadOnlyList<MonitorInfo>? screens = null,
        PartySplit? split = null, bool? followersOnSecond = null, LayoutOptions? options = null, bool? mainSpans = null)
    {
        try
        {
            options ??= Current?.Options ?? LayoutOptions.Defaults;
            screens ??= ChosenScreens.Count > 0 ? ChosenScreens : [Core.Monitors.Primary(Monitors)];
            var span = BuildFeatures.OffhandCompanion && (mainSpans ?? Current?.MainSpans ?? false);
            // the main over both monitors: monitor 1 as chosen, then the next connected one
            if (span && screens.Count == 1 && Presets.CanSpan(kind, clients, 2) && ScreenSet.Ordered(Monitors).FirstOrDefault(m => m.Index != screens[0].Index) is { } next) screens = [screens[0], next];
            profile = Presets.ForScreens(kind, clients, screens, options with { Fit = FitMode.ShrinkAnchor },
                split ?? Current?.Split, followersOnSecond ?? Current?.FollowersOnSecond ?? false, span);
            return true;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            if (!quiet) Status.Warn(e.Message.Split(" (Parameter")[0]);
            profile = null!;
            return false;
        }
    }

    // =====================================================================================
    // Window rules
    // =====================================================================================

    /// <summary>
    /// Remove title bars (Setup and Settings › Window rules; contributed by Limerobin, PR #1). A layout that is still its
    /// preset is rebuilt for the new frame size, so Main + side followers fill their column; a layout whose windows were
    /// moved by hand keeps them (only the option changes). Open windows get the new frame at once – unless the app is
    /// stopped: then nothing is touched until Start.
    /// </summary>
    public bool Borderless
    {
        get => Current?.Options.Borderless ?? false;
        set
        {
            if (Current is null || Current.Options.Borderless == value) return;
            ResetSwap(quiet: true);   // the layout changes at home
            ApplyOptions(Current.Options with { Borderless = value });
            if (_paused)
                Status.Info(value ? "Remove title bars: on. The windows change when you press Start (stopped = every window is left alone)."
                    : "Remove title bars: off. The windows get their title bars back when you press Start.");
            else
                ApplyBorderlessChrome();
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// New window rules for the layout. A layout that is still its preset is rebuilt with them (the preset maths depends
    /// on the frame and the narrowest shape), so it looks exactly like a new layout with these rules; a layout whose
    /// windows were moved by hand keeps them (only the rules change).
    /// </summary>
    private void ApplyOptions(LayoutOptions options)
    {
        if (Current is null) return;
        if (Current.Preset is { } kind && IsUntouchedPreset(kind) && RebuiltPreset(options) is { } rebuilt) Update(rebuilt);
        else EditOptions(_ => options);
    }

    /// <summary>The current layout's preset made anew with these rules on the monitors as they are now; names and classes stay. Null: not possible.</summary>
    private LayoutProfile? RebuiltPreset(LayoutOptions options)
    {
        if (Current?.Preset is not { } kind || !TryPreset(kind, Current.Clients, out var preset, quiet: false, options: options)) return null;
        var slots = preset.Slots
            .Select((s, i) => i < Current.Slots.Count ? s with { Name = Current.Slots[i].Name, Class = Current.Slots[i].Class, CombatRole = Current.Slots[i].CombatRole } : s)
            .ToList();
        return Current with { Options = options, Slots = slots, Screens = preset.Screens, Split = preset.Split, FollowersOnSecond = preset.FollowersOnSecond };
    }

    /// <summary>The rules note in Setup (under the layout cards) and in Settings › Window rules ("" when the rules are the defaults).</summary>
    public string OptionsDifferText => Current is null ? "" : LayoutOptions.RulesNote(Current.Options);

    public bool OptionsDiffer => OptionsDifferText.Length > 0;

    /// <summary>Puts this layout's window rules back to the defaults a new layout gets (an untouched preset is rebuilt with them).</summary>
    public ICommand UseDefaultRulesCommand => new RelayCommand(() =>
    {
        if (Current is null || !OptionsDiffer) return;
        var borderless = Current.Options.Borderless;
        ResetSwap(quiet: true);
        ApplyOptions(LayoutOptions.Defaults);
        if (borderless && !_paused) ApplyBorderlessChrome();
        Status.Ok("Window rules: back to the defaults (narrowest shape 4:3, windows above the taskbar, title bars kept). Ctrl+Z brings yours back.");
    });

    /// <summary>True when every slot still sits exactly where the preset puts it (nothing dragged or resized by hand).</summary>
    private bool IsUntouchedPreset(PresetKind kind)
    {
        if (Current is null || !TryPreset(kind, Current.Clients, out var preset, quiet: true)) return false;
        return preset.Slots.Count == Current.Slots.Count && preset.Slots.Zip(Current.Slots).All(p =>
            p.First.Monitor == p.Second.Monitor && Math.Abs(p.First.X - p.Second.X) < 0.001 && Math.Abs(p.First.Y - p.Second.Y) < 0.001
            && Math.Abs(p.First.W - p.Second.W) < 0.001 && Math.Abs(p.First.H - p.Second.H) < 0.001 && p.First.Z == p.Second.Z
            && p.First.Anchor == p.Second.Anchor && p.First.Fit == p.Second.Fit);
    }

    /// <summary>Use the whole monitor, including the taskbar's area.</summary>
    public bool CoverTaskbar
    {
        get => Current?.Options.UseTaskbarArea ?? false;
        set
        {
            if (Current is null || Current.Options.UseTaskbarArea == value) return;
            ApplyOptions(Current.Options with { UseTaskbarArea = value });
            OnPropertyChanged(nameof(TaskbarHint));
        }
    }

    public string TaskbarHint => Taskbar.AutoHides()
        ? "Your taskbar hides itself, so covering its area gives the windows the full screen."
        : CoverTaskbar
            ? "Your taskbar is always shown and stays on top: it will cover the bottom of the windows. Turn on \"Hide the Windows taskbar while WoWBoxer runs\" (Windows, below), or switch this off."
            : "The strip at the bottom of each monitor is your taskbar. Windows stay above it.";

    public AspectChoice? SelectedAspect
    {
        get => Current is null ? null : AspectChoices.MinBy(c => Math.Abs(c.Value - Current.Options.MinAspect));
        set
        {
            if (value is null || Current is null || Math.Abs(value.Value - Current.Options.MinAspect) < 0.001) return;
            ApplyOptions(Current.Options with { MinAspect = value.Value });
        }
    }

    // =====================================================================================
    // Selected window (inspector)
    // =====================================================================================

    private LayoutSlot? Slot => Placed is { } placed && SelectedSlotIndex >= 0 && SelectedSlotIndex < placed.Slots.Count ? placed.Slots[SelectedSlotIndex] : null;

    private PixelRect SlotRect => Slot is { } s && Monitors.Count > 0
        ? SlotEditing.Raw(s, Core.Monitors.Find(Monitors, s.Monitor) ?? Core.Monitors.Primary(Monitors), Current!.Options)
        : default;

    public bool HasSlot => Slot is not null;

    /// <summary>The squad row of the selected window (its account and Identify, shown in the open details).</summary>
    public PartyMember? SelectedMember => Party.ElementAtOrDefault(SelectedSlotIndex);

    /// <summary>
    /// "Window 1" … for the inspector's window picker (keyboard and UI Automation friendly). A new list only when the
    /// count changes: a new list would make the picker drop its selection on every edit.
    /// </summary>
    public IReadOnlyList<string> SlotChoices
    {
        get
        {
            var n = Current?.Slots.Count ?? 0;
            if (_slotChoices.Count != n) _slotChoices = Enumerable.Range(1, n).Select(i => $"Window {i}").ToList();
            return _slotChoices;
        }
    }

    private IReadOnlyList<string> _slotChoices = [];
    public string SlotHeader => Slot is { } s ? $"Window {s.N}{(s.Role == SlotRole.Main ? " · main" : "")}" : "Click a window";
    public Brush SlotBrush => Slot is { } s ? SelectedMember?.ClassBrush ?? new SolidColorBrush(WowClasses.ColorFor(s.Class)) : Brushes.Gray;

    public string SlotName
    {
        get => Slot?.Name ?? "";
        set => EditSlot(s => s with { Name = string.IsNullOrWhiteSpace(value) ? null : value.Trim() });
    }

    public WowClass SlotClass
    {
        get => WowClasses.Find(SelectedMember?.MarkedClass?.Id) ?? WowClasses.Find(Slot?.Class) ?? WowClasses.Automatic;   // the window's mark first
        set => EditSlot(s => s with { Class = value is null || value == WowClasses.Automatic ? null : value.Id });
    }

    public int SlotX { get => SlotRect.X; set => EditSlotRect(SlotRect with { X = value }); }
    public int SlotY { get => SlotRect.Y; set => EditSlotRect(SlotRect with { Y = value }); }
    public int SlotW { get => SlotRect.Width; set => EditSlotRect(SlotRect with { Width = Math.Max(value, SlotEditing.MinSlotSize) }); }
    public int SlotH { get => SlotRect.Height; set => EditSlotRect(SlotRect with { Height = Math.Max(value, SlotEditing.MinSlotSize) }); }

    public bool SlotOnTop
    {
        get => Slot?.Z == ZOrder.Top;
        set => EditSlot(s => s with { Z = value ? ZOrder.Top : (s.Role == SlotRole.Main ? ZOrder.Bottom : ZOrder.Normal) });
    }

    public bool SlotKeepSize
    {
        get => Slot?.Fit == FitMode.None;
        set => EditSlot(s => s with { Fit = value ? FitMode.None : null });
    }

    public string SlotInfo
    {
        get
        {
            if (Slot is not { } s || Current is null) return "";
            var raw = SlotRect;
            var monitor = Core.Monitors.Find(Monitors, s.Monitor) ?? Core.Monitors.Primary(Monitors);
            var frame = LayoutEngine.FrameSize(Current.Options, monitor.Dpi);
            var fitted = LayoutEngine.Fit(raw, s.Fit ?? Current.Options.Fit, s.Anchor, Current.Options.MinAspect, frame);
            var (gw, gh) = LayoutEngine.GameArea(fitted, frame);
            var aspect = gh == 0 ? 0 : (double)gw / gh;
            var number = ChosenScreens.ToList().FindIndex(m => m.Index == monitor.Index) + 1;
            var text = $"Monitor {(number > 0 ? number : monitor.Index)} · window {fitted.Width} × {fitted.Height} · game draws {gw} × {gh} ({aspect:0.00})";
            if (fitted != raw) text += $"\nShortened from {raw.Width} × {raw.Height} to keep the aspect rule.";
            return text;
        }
    }

    /// <summary>The game-area aspect a slot of the layout gives (title bar excluded).</summary>
    private double PlannedAspect(int index)
    {
        var (w, h) = PlannedArea(index);
        return h == 0 ? 0 : (double)w / h;
    }

    private double SlotGameAspect => PlannedAspect(SelectedSlotIndex);

    /// <summary>
    /// The real action-bar state of the selected window when its WoW window is open: measured from the size the game
    /// really draws at (the same picture "wbx snap" saves) and the UI Scale in Config.wtf. Otherwise the layout's plan.
    /// </summary>
    public string SlotBarText
    {
        get
        {
            var known = ActionBars.Knows(SquadGame);
            if (LiveSlots.TryGetValue(SelectedSlotIndex, out var m))
                return $"Now: game draws {m.Width} × {m.Height}, UI Scale {UiScaleNow.Display} · {(known ? SlotBarsVerdict() : ActionBar.Verdict(m.Effective))}";
            var planned = UiScale.EffectiveAspect(SlotGameAspect, UiScaleNow);
            return $"Planned: aspect {SlotGameAspect:0.00}, UI Scale {UiScaleNow.Display} · {(known ? SlotBarsVerdict() : ActionBar.Verdict(planned))}";
        }
    }

    private double SlotEffectiveAspect => LiveSlots.TryGetValue(SelectedSlotIndex, out var m) ? m.Effective : UiScale.EffectiveAspect(SlotGameAspect, UiScaleNow);

    /// <summary>The fix for a clipped bar: the UI Scale this window needs (one value is shared by every client).</summary>
    public string SlotUiScaleHint
    {
        get
        {
            if (SlotGameAspect <= 0) return "";
            if (!ActionBars.Knows(SquadGame))
                return SlotEffectiveAspect >= 4.0 / 3 - 0.001 ? "" : $"Fix: UI Scale {UiScale.ForFullBar(SlotGameAspect):0.00} or lower (Settings › Action bar), or shorten this window.";
            if (AddonFor(SelectedSlotIndex) is { Addon: true } addon)
            {
                var (aw, ah) = AreaOf(SelectedSlotIndex);
                return addon.FitsIn(aw, ah) == false ? "Make this window wider, move the chat up or turn off a bar – the WoWBoxer AddOn found no way to fit them all." : "";
            }
            if (SlotCheck(SelectedSlotIndex, UiScaleNow).Fits) return "";
            var fit = SlotFitScale(SelectedSlotIndex);
            if (UiScalePolicy.NeedsAddon(fit))
                return "One shared UI Scale can't fit all your action bars in this window. " + AddonAdvice.Text(AddonStateFor(SelectedSlotIndex));
            var (need, _, addonSlots) = SquadFit();
            if (addonSlots > 0)
                return "The WoWBoxer AddOn fits the bars in your other windows, so WoWBoxer leaves UI Scale alone. " + AddonAdvice.Text(AddonStateFor(SelectedSlotIndex));
            return _settings.AutoFitActionBar
                ? $"Auto-fit sets UI Scale {need:0.00} the next time all clients are closed."
                : $"Fix: UI Scale {fit:0.00} or lower (Settings › Action bar), or shorten this window.";
        }
    }

    /// <summary>WoW's UI Scale for the selected game, read from the shared Config.wtf (read-only).</summary>
    public UiScaleSetting UiScaleNow { get; private set; } = UiScaleSetting.Automatic;

    public double UiScaleEffective => UiScaleNow.Effective;

    /// <summary>Slot index → what the open window in that slot really shows (game area and the bar's effective aspect).</summary>
    public IReadOnlyDictionary<int, LiveSlot> LiveSlots { get; private set; } = new Dictionary<int, LiveSlot>();

    /// <summary>Re-reads UI Scale and measures every open window in its slot. Raises only when something changed.</summary>
    private void MeasureBars()
    {
        var exe = SquadExe;
        var scale = exe is null ? UiScaleSetting.Automatic : UiScaleFix.Read(exe);
        var measured = new Dictionary<int, LiveSlot>();
        foreach (var item in Windows)
        {
            var i = item.Slot - 1;
            if (Current is null || i >= Current.Slots.Count) continue;
            var (w, h) = WindowFinder.ClientSizeOf(item.Window.Handle);
            if (w > 0 && h > 0) measured[i] = new LiveSlot(w, h, UiScale.EffectiveAspect((double)w / h, scale), WindowPlacer.IsTopmost(item.Window.Handle));
        }
        if (scale == UiScaleNow && measured.Count == LiveSlots.Count && measured.All(kv => LiveSlots.TryGetValue(kv.Key, out var old) && old == kv.Value)) return;
        UiScaleNow = scale;
        LiveSlots = measured;
        OnPropertyChanged(nameof(UiScaleNow));
        OnPropertyChanged(nameof(UiScaleEffective));
        OnPropertyChanged(nameof(LiveSlots));
        OnPropertyChanged(nameof(UiScaleText));
        OnPropertyChanged(nameof(LayoutAdvice));
        OnPropertyChanged(nameof(BarFit));
        for (var i = 0; i < Party.Count; i++)
        {
            Party[i].OnTop = Placed?.Slots.ElementAtOrDefault(i)?.Z == ZOrder.Top;
            Party[i].TopNow = measured.TryGetValue(i, out var live) ? live.Topmost : null;
        }
        RaiseSlotProperties();
    }

    /// <summary>
    /// "Fix action bar": the one UI Scale at which every window of the layout shows the whole bar. Written to the
    /// install's Config.wtf only while all its clients are closed; otherwise the exact in-game steps are shown.
    /// </summary>
    private void FixUiScale()
    {
        if (Current is null) return;
        ReadBarSetup();
        double? need;
        IReadOnlyList<int> tooSmall = [];
        if (ActionBars.Knows(SquadGame))
        {
            if (!UiScaleNow.Use && AllFitAt(UiScaleNow))
            {
                Status.Ok("Every window of this layout already shows all its action bars – no UI Scale needed.");
                return;
            }
            var (n, needAddon, addonSlots) = SquadFit();
            if (addonSlots > 0)
            {
                // the addon fits those windows itself; a lower shared UI Scale would work against it (owner, 2026-11-12)
                if (SquadExe is { } own && addonSlots >= Current.Slots.Count && RestorableUiScale(own) is not null) RestoreUiScale(own, "Fix action bar");
                else Status.Ok($"The WoWBoxer AddOn fits the action bars in {(addonSlots >= Current.Slots.Count ? "every window" : $"{addonSlots} of {Current.Slots.Count} windows")}, so WoWBoxer leaves UI Scale as it is.{(needAddon.Count > 0 ? " " + NeedAddonText(needAddon) : "")}");
                return;
            }
            tooSmall = needAddon;
            need = n;
        }
        else need = UiScale.ForSquad(Enumerable.Range(0, Current.Slots.Count).Select(PlannedAspect)) is { } v ? Math.Max(v, UiScale.SaneMin) : null;
        if (need is null)
        {
            Status.Ok("Every window of this layout already shows the whole action bar – no UI Scale needed.");
            return;
        }
        if (SquadExe is not { } exe)
        {
            Status.Warn("The WoW client was not found. Set it in Settings › WoW client.");
            return;
        }
        if (tooSmall.Count > 0) Status.Warn(NeedAddonText(tooSmall));
        if (UiScaleNow.Use && UiScaleNow.Scale <= need.Value + 0.001)
        {
            Status.Ok($"UI Scale is already {UiScaleNow.Display}: every window shows all its action bars{(tooSmall.Count > 0 ? " that can fit" : "")} (from each client's next start).");
            return;
        }
        var running = UiScaleFix.RunningClients(Path.GetDirectoryName(exe)!);
        if (running > 0)
        {
            Status.Warn($"UI Scale {need:0.00} makes all action bars fit in every window of \"{Current.Name}\".");
            Status.Info($"Either close all {running} {SquadGameName} client(s) and press Fix action bar again – the app then writes it for you –");
            Status.Info($"or in each client: Options › search \"UI Scale\" › tick Use UI Scale › set {need:0.00}. (One value for all clients; the last client to close saves it.)");
            return;
        }
        if (UiScaleFix.Write(exe, use: true, need.Value) is { } error)
        {
            Status.Warn(error);
            return;
        }
        ForgetUiScaleRestore(exe);
        MeasureBars();
        Status.Ok($"UI Scale set to {need:0.00} in {SquadGameName}'s Config.wtf (a backup was kept). Open your clients: every window shows all its action bars{(tooSmall.Count > 0 ? " that can fit" : "")}.");
    }

    /// <summary>Turns "Use UI Scale" off again (automatic UI size), with the same closed-clients rule.</summary>
    private void ResetUiScale()
    {
        if (SquadExe is not { } exe) return;
        if (UiScaleFix.Write(exe, use: false, UiScaleNow.Scale) is { } error)
        {
            Status.Warn(error + " Or untick Use UI Scale in game.");
            return;
        }
        if (_settings.AutoFitActionBar)
        {
            AutoFitActionBar = false;   // or it would set it again the next time the clients are closed
            OnPropertyChanged(nameof(AutoFitActionBar));
        }
        MeasureBars();
        Status.Ok($"Use UI Scale is off again for {SquadGameName} (automatic UI size). Auto-fit action bar is off too.");
    }

    /// <summary>The squad install's UI Scale, for Settings.</summary>
    public string UiScaleText => SquadExe is null
        ? "WoW was not found."
        : $"{SquadGameName}: UI Scale {UiScaleNow.Display}{(ActionBars.Knows(SquadGame) ? "" : " · Auto-fit runs for Classic Era and Forever only (this game's bars are not verified yet)")}";

    /// <summary>Shortens the selected window just enough for a 4:3 game area (keeps its width and its anchor edge).</summary>
    private void FitActionBar()
    {
        if (Slot is not { } s || Current is null) return;
        var monitor = Core.Monitors.Find(Monitors, s.Monitor) ?? Core.Monitors.Primary(Monitors);
        var frame = LayoutEngine.FrameSize(Current.Options, monitor.Dpi);
        var raw = SlotRect;
        var (gw, gh) = LayoutEngine.GameArea(raw, frame);
        var aspect = ActionBars.Knows(SquadGame) ? NeededAspect(SelectedSlotIndex, gw, gh) : 4.0 / 3;
        var fitted = LayoutEngine.Fit(raw, FitMode.ShrinkAnchor, s.Anchor, aspect, frame);
        if (fitted == raw)
        {
            Status.Info($"Window {s.N} already shows all its action bars.");
            return;
        }
        OnSlotEdited(SelectedSlotIndex, SlotEditing.WithRect(s, fitted, Monitors, Current.Options) with { Fit = FitMode.None });
        Status.Ok($"Window {s.N} is now {fitted.Width} × {fitted.Height}: all its action bars fit.");
    }
    public Brush SlotBarBrush => ActionBars.Knows(SquadGame) && Current is not null && SelectedSlotIndex < Current.Slots.Count
        ? new SolidColorBrush(MarkFor(SelectedSlotIndex).Color)
        : ActionBar.Brush(SlotEffectiveAspect);

    private void RaiseSlotProperties()
    {
        foreach (var name in new[] { nameof(SlotBarText), nameof(SlotBarBrush), nameof(SlotUiScaleHint), nameof(HasSlot), nameof(SelectedMember), nameof(SlotHeader), nameof(SlotBrush), nameof(SlotName), nameof(SlotClass), nameof(SlotX), nameof(SlotY), nameof(SlotW), nameof(SlotH), nameof(SlotOnTop), nameof(SlotKeepSize), nameof(SlotInfo) })
            OnPropertyChanged(name);
    }

    // =====================================================================================
    // Commands
    // =====================================================================================

    public ICommand SetTabCommand { get; }
    public ICommand MoreClientsCommand { get; }
    public ICommand FewerClientsCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand SaveAsCommand { get; }
    public ICommand RenameCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand CopyCodeCommand { get; }
    public ICommand ImportCodeCommand { get; }
    public ICommand ImportFileCommand { get; }
    public ICommand ExportFileCommand { get; }
    public ICommand CaptureCommand { get; }
    public ICommand RefreshWindowsCommand { get; }
    public ICommand IdentifyCommand { get; }
    public ICommand ArrangeCommand { get; }
    /// <summary>The one button: "Open N WoW clients" while slots are empty, else "Re-arrange".</summary>
    public ICommand PrimaryCommand { get; }
    public ICommand OpenClientsCommand { get; }
    public ICommand OpenBattleNetCommand { get; }
    /// <summary>"Include": other installs' windows join the squad (until the app restarts).</summary>
    public ICommand IncludeCommand { get; }
    public ICommand PauseCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand RestoreFramesCommand { get; }
    public ICommand OpenLogsCommand { get; }
    public ICommand OpenLayoutsFolderCommand { get; }
    public ICommand DiagnoseCommand { get; }
    public ICommand OpenUrlCommand { get; }
    public ICommand BrowseBattleNetCommand { get; }
    public ICommand ShowFirstRunCommand { get; }
    public ICommand CloseMineCommand { get; }
    public ICommand RefreshHintsCommand { get; }
    public ICommand BrowseGameCommand { get; }
    public ICommand FitActionBarCommand { get; }
    public ICommand FixUiScaleCommand { get; }
    public ICommand ResetUiScaleCommand { get; }
    public ICommand FlipSplitCommand { get; }
    public ICommand ReportProblemCommand { get; }
    public ICommand OpenDiscordCommand { get; }
    public ICommand OpenYouTubeCommand { get; }
    public ICommand OpenWebsiteCommand { get; }

    // =====================================================================================
    // Saved layouts
    // =====================================================================================

    /// <summary>
    /// Re-reads the monitors (at start, on Windows' display change and before placing). The layout's own monitors are
    /// checked a moment later: monitors blink off and on while Windows wakes up or re-plugs them.
    /// </summary>
    public void RefreshMonitors()
    {
        var monitors = MonitorReader.GetMonitors();
        if (monitors.SequenceEqual(Monitors)) return;
        var first = Monitors.Count == 0;
        var before = Monitors;
        // The taskbar hides, shows or moves: only the usable areas differ. Judged on the old areas: is the layout still its preset?
        var areasOnly = !first && WorkAreas.OnlyTheseChanged(before, monitors);
        var rebuild = areasOnly && _beforeFallback is null && Current?.Preset is { } kind && IsUntouchedPreset(kind);
        Monitors = monitors;
        OnPropertyChanged(nameof(MonitorSummary));
        OnPropertyChanged(nameof(ShowMonitors));
        _monitorCounts = null;
        RefreshScreens();
        RefreshCards();
        if (areasOnly) FitToWorkAreas(before, rebuild);
        RaiseSlotProperties();
        if (!first && Current is not null)
        {
            _monitorCheck.Stop();
            _monitorCheck.Start();
        }
        MonitorSetupChanged();
    }

    /// <summary>
    /// Only the monitors' work areas changed: a layout that is still its preset is rebuilt for them (its maths depends on
    /// the height), any other keeps its shares of the screen. Open windows then go to their slots – not while stopped.
    /// </summary>
    private void FitToWorkAreas(IReadOnlyList<MonitorInfo> before, bool rebuild)
    {
        if (Current is not { } old || Placed is not { } placed) return;
        var was = LayoutEngine.Resolve(placed, before).Select(p => p.Rect).ToList();
        if (rebuild && RebuiltPreset(old.Options) is { } fresh) Update(fresh, pushUndo: false);
        if (LayoutEngine.Resolve(Placed!, Monitors).Select(p => p.Rect).SequenceEqual(was)) return;   // e.g. the layout covers the taskbar anyway
        ArrangeWhenFree();
    }

    private System.Windows.Threading.DispatcherTimer? _whenFree;

    /// <summary>Moves the open windows to the layout as it is now; waits for a running Re-arrange, which has the old places.</summary>
    private void ArrangeWhenFree()
    {
        if (!Busy)
        {
            ScheduleLive();
            return;
        }
        if (_whenFree is null)
        {
            _whenFree = new() { Interval = TimeSpan.FromMilliseconds(500) };
            _whenFree.Tick += (_, _) =>
            {
                if (Busy) return;
                _whenFree.Stop();
                ScheduleLive();
            };
        }
        _whenFree.Start();
    }

    // =====================================================================================
    // Monitors: which of the connected monitors the layout uses
    // =====================================================================================

    private readonly System.Windows.Threading.DispatcherTimer _monitorCheck = new() { Interval = TimeSpan.FromSeconds(2) };
    private IReadOnlyList<MonitorInfo> _chosen = [];
    private IReadOnlyList<MonitorChoice>? _monitorCounts;
    private IReadOnlyList<MonitorChoice> _monitorSets = [];
    private string _monitorNotice = "";

    /// <summary>The monitors the layout uses now, in its order (1 = the main's). The map shows exactly these.</summary>
    public IReadOnlyList<MonitorInfo> ChosenScreens => _chosen;

    /// <summary>The Monitors section shows only when more than one monitor is connected.</summary>
    public bool ShowMonitors => Monitors.Count > 1;

    /// <summary>"1 monitor", "2 monitors" … up to the number connected, each with its default monitors.</summary>
    public IReadOnlyList<MonitorChoice> MonitorCounts => _monitorCounts ??= Enumerable.Range(1, Monitors.Count).Select(k =>
    {
        var set = ScreenSet.Choices(Monitors, k)[0];
        return new MonitorChoice(set, k == 1 ? "1 monitor" : $"{k} monitors", ScreenSet.Describe(set, Monitors));
    }).ToList();

    public MonitorChoice? SelectedMonitorCount
    {
        get => MonitorCounts.FirstOrDefault(c => c.Screens.Count == _chosen.Count);
        set
        {
            if (value is not null && value.Screens.Count != _chosen.Count) ApplyScreens(value.Screens);
        }
    }

    /// <summary>Which monitors, when fewer than all are used (every set of that size; the first is the default).</summary>
    public IReadOnlyList<MonitorChoice> MonitorSets => _monitorSets;

    public bool ShowMonitorSets => _monitorSets.Count > 1;

    public MonitorChoice? SelectedMonitorSet
    {
        get => _monitorSets.FirstOrDefault(c => SameScreens(c.Screens, _chosen));
        set
        {
            if (value is not null && !SameScreens(value.Screens, _chosen)) ApplyScreens(value.Screens);
        }
    }

    /// <summary>A short line after the layout lost a monitor ("" = nothing to say).</summary>
    public string MonitorNotice { get => _monitorNotice; private set => Set(ref _monitorNotice, value); }

    private static bool SameScreens(IReadOnlyList<MonitorInfo> a, IReadOnlyList<MonitorInfo> b) => a.Select(m => m.Index).SequenceEqual(b.Select(m => m.Index));

    private void RefreshScreens()
    {
        IReadOnlyList<MonitorInfo> chosen = Current is null || Monitors.Count == 0 ? [] : ScreenSet.Resolve(Current, Monitors).Chosen;
        if (chosen.Count == 0 && Monitors.Count > 0) chosen = [Core.Monitors.Primary(Monitors)];
        if (chosen.Count != _chosen.Count || !SameScreens(chosen, _chosen) || _monitorCounts is null)
        {
            if (chosen.Count != _chosen.Count || _monitorCounts is null)
                _monitorSets = chosen.Count < Monitors.Count
                    ? ScreenSet.Choices(Monitors, chosen.Count).Select(set => new MonitorChoice(set, ScreenSet.Describe(set, Monitors), "")).ToList()
                    : [];
            _chosen = chosen;
            foreach (var name in new[] { nameof(ChosenScreens), nameof(MonitorCounts), nameof(SelectedMonitorCount), nameof(MonitorSets), nameof(ShowMonitorSets), nameof(SelectedMonitorSet) })
                OnPropertyChanged(name);
        }
        foreach (var name in new[] { nameof(HasSplit), nameof(SplitText), nameof(CanFollowersOnSecond), nameof(FollowersOnSecond), nameof(CanMainSpans), nameof(MainSpans), nameof(CompanionMonitors), nameof(CompanionMonitor), nameof(ShowCompanionMonitors), nameof(LayoutAdvice), nameof(BarFit) })
            OnPropertyChanged(name);
    }

    /// <summary>Uses these monitors (a hand-made layout starts again as Custom on them).</summary>
    private void ApplyScreens(IReadOnlyList<MonitorInfo> screens)
    {
        if (Current is null) return;
        MonitorNotice = "";
        if (Current.Preset is PresetKind.Custom or null && ScreenSet.MoveTo(Current, _chosen, screens, Monitors) is { } moved)
        {
            Update(moved with { Preset = PresetKind.Custom });
            Status.Info("Moved to the chosen monitors – every window keeps its place. Ctrl+Z moves it back.");
            return;
        }
        if (Current.Preset is null) Status.Info("This layout was made by hand: it starts again as Custom on the chosen monitors. Ctrl+Z brings it back.");
        ApplyKind(Current.Preset ?? PresetKind.Custom, screens: screens);
    }

    /// <summary>
    /// After the monitors changed or a layout was opened: monitors Windows numbers differently are followed (by device
    /// ID, else place and size); if one is not connected, the layout goes back to 1 monitor with a short notice.
    /// </summary>
    /// <summary>The saved layout while a 1-monitor stand-in is used because one of its monitors is not connected (#help 2026-11-08: never rewrite a saved layout's monitors without the user).</summary>
    private LayoutProfile? _beforeFallback;

    // older layouts remember no screens: a slot on a monitor that is not there counts as missing too
    private bool MonitorMissing(LayoutProfile p) => ScreenSet.Resolve(p, Monitors).Missing || p.Slots.Any(s => Core.Monitors.Find(Monitors, s.Monitor) is null);

    private void CheckScreens()
    {
        if (Current is null || Monitors.Count == 0) return;
        // the monitor is back: the saved layout returns as it was (the 1-monitor stand-in was never saved)
        if (_beforeFallback is { } saved && !MonitorMissing(saved))
        {
            _beforeFallback = null;
            Update(ScreenSet.Remap(saved, Monitors), pushUndo: false, save: false);
            MonitorNotice = "";
            Status.Ok("The missing monitor is back – the layout is on its own monitors again.");
            return;
        }
        if (MonitorMissing(Current))
        {
            var saved2 = _beforeFallback ?? Current;
            ApplyKind(Current.Preset ?? PresetKind.Custom, screens: [Core.Monitors.Primary(Monitors)], save: false);
            _beforeFallback = saved2;
            MonitorNotice = "A monitor of this layout is not connected, so it is on 1 monitor for now. Your saved layout is not changed and comes back when the monitor does.";
            Status.Warn(MonitorNotice);
            return;
        }
        var remapped = ScreenSet.Remap(Current, Monitors);
        if (ReferenceEquals(remapped, Current)) return;
        Update(remapped, pushUndo: false);
        Status.Info("Windows numbered the monitors differently – the layout stays on its own monitors.");
    }

    /// <summary>6–10 clients on one monitor (Main + side): the parties share it side by side or stacked.</summary>
    public bool HasSplit => Current is { Preset: { } kind } && Presets.HasSplit(kind, Current.Clients, _chosen.Count);

    private PartySplit EffectiveSplit => Current?.Split
        ?? (Current is not null && _chosen.Count > 0 ? Presets.BestSplit(Current.Clients, _chosen[0], Current.Options) : PartySplit.SideBySide);

    public string SplitText => EffectiveSplit == PartySplit.SideBySide ? "Parties side by side" : "Parties stacked, one above the other";

    private void FlipSplit()
    {
        if (!HasSplit) return;
        ApplyKind(Current!.Preset!.Value, split: EffectiveSplit == PartySplit.SideBySide ? PartySplit.Stacked : PartySplit.SideBySide);
        Status.Info($"{SplitText}. Ctrl+Z flips it back.");
    }

    /// <summary>Overlays with up to 5 clients and 2+ monitors: the followers' row can go on monitor 2.</summary>
    public bool CanFollowersOnSecond => Current is { Preset: PresetKind.Overlay, Clients: > 1 and <= Presets.PartySize } && _chosen.Count > 1;

    public bool FollowersOnSecond
    {
        get => Current?.FollowersOnSecond ?? false;
        set
        {
            if (Current is not null && value != Current.FollowersOnSecond) ApplyKind(PresetKind.Overlay, followersOnSecond: value);
        }
    }

    /// <summary>"Main window over both monitors": Main + side or Overlays, 2–5 clients, 2+ monitors connected.</summary>
    public bool CanMainSpans => BuildFeatures.OffhandCompanion && Current is not null && (Current.MainSpans
        || (Current.Preset is { } kind && kind != PresetKind.Custom ? Presets.CanSpan(kind, Current.Clients, Monitors.Count)
            : Current.Clients is > 1 and <= Presets.PartySize && Monitors.Count > 1));

    /// <summary>
    /// The main slot's window covers monitor 1 + monitor 2 (for the WoWBoxer Team Screen add-on, which docks on the part on
    /// monitor 2); the followers stay on monitor 1, on top. The app writes the add-on's monitor data after placing.
    /// </summary>
    public bool MainSpans
    {
        get => Current?.MainSpans ?? false;
        set
        {
            if (Current is null || value == Current.MainSpans) return;
            if (value && !CompanionAddOnReady())
            {
                OnPropertyChanged();
                return;
            }
            if (Current.Preset is not { } kind || kind == PresetKind.Custom || !Presets.CanSpan(kind, Current.Clients, 2))
            {
                // a hand-made layout keeps its places: only its main slot starts or stops spanning
                var changed = Presets.SpanMain(Current, Monitors, value);
                if (!ReferenceEquals(changed, Current)) Update(changed);
                OnPropertyChanged();
                Status.Info(value ? SpanOnText : SpanOffText);
                return;
            }
            // off again: back to the monitor the main is on
            IReadOnlyList<MonitorInfo>? screens = value || _chosen.Count == 0 ? null : [_chosen[0]];
            ApplyKind(kind, screens: screens, mainSpans: value);
            Status.Info(value
                ? SpanOnText
                : SpanOffText);
        }
    }

    private const string SpanOnText = "Offhand companion: on. The leader's window now also covers the companion monitor; the WoWBoxer Team Screen add-on keeps the game on monitor 1 and shows the companion there – /reload in the leader's client (or log in). Ctrl+Z undoes it.";
    private const string SpanOffText = "Offhand companion: off – the leader's window is on its own monitor again. Ctrl+Z turns it back on.";

    public const string TeamScreenUrl = "https://github.com/WoW-Multiboxing/wowboxer-teamscreen";

    /// <summary>
    /// The Offhand companion is drawn by the WoWBoxer Team Screen add-on in the leader's client: true when the squad's
    /// game has it (a version that keeps the game on monitor 1); otherwise asks to install it first.
    /// </summary>
    private bool CompanionAddOnReady()
    {
        var installs = Windows.Select(w => InstallOf(w.Window)).Append(_squadInstall ?? "")
            .Append(Path.GetDirectoryName(GameInstall.FindExe(_settings.GameExe, Current?.GameOrDefault ?? WowGame.ClassicEra) ?? "") ?? "");
        var status = TeamScreenAddOn.Check(installs);
        if (status == TeamScreenStatus.Ready) return true;
        var text = status == TeamScreenStatus.Old
            ? "The Offhand companion needs a newer WoWBoxer Team Screen add-on (one that keeps the game on monitor 1). Update it, then tick the box again."
            : "The Offhand companion is the WoWBoxer Team Screen add-on running in your leader's client. It is not installed for this game yet. Install it (free, MIT), then tick the box again.";
        if (_dialogs.Choose("WoWBoxer Team Screen add-on needed", text, ["Get the add-on", "Cancel"]) == 0) OpenUrl(TeamScreenUrl);
        Status.Info("Offhand companion: waiting for the WoWBoxer Team Screen add-on.");
        return false;
    }

    /// <summary>The monitors the companion can be on (every monitor but the leader's).</summary>
    public IReadOnlyList<CompanionChoice> CompanionMonitors
    {
        get
        {
            if (Current is null || _chosen.Count == 0) return [];
            var first = _chosen[0];
            return ScreenSet.Ordered(Monitors).Where(m => m.Index != first.Index)
                .Select(m => new CompanionChoice(m, $"{char.ToUpperInvariant(ScreenSet.Position(m, Monitors)[0])}{ScreenSet.Position(m, Monitors)[1..]} · {m.Bounds.Width}×{m.Bounds.Height}")).ToList();
        }
    }

    public bool ShowCompanionMonitors => MainSpans && CompanionMonitors.Count > 1;

    /// <summary>Which monitor the Offhand companion is on.</summary>
    public CompanionChoice? CompanionMonitor
    {
        get
        {
            if (Current is null || !Current.MainSpans || _chosen.Count == 0) return null;
            var second = LayoutEngine.SecondScreen(Current, _chosen[0], Monitors);
            return CompanionMonitors.FirstOrDefault(c => c.Monitor.Index == second?.Index);
        }
        set
        {
            if (value is null || Current is null || !Current.MainSpans || _chosen.Count == 0 || value.Monitor.Index == CompanionMonitor?.Monitor.Index) return;
            Update(Current with { Screens = [ScreenSet.ToRef(_chosen[0]), ScreenSet.ToRef(value.Monitor)] });
            Status.Info($"Offhand companion on {value.Text}. Ctrl+Z moves it back.");
        }
    }

    /// <summary>The honest action-bar verdict for the whole layout, and a tip when one monitor holds both parties.</summary>
    public string LayoutAdvice
    {
        get
        {
            if (Current is null || Current.Slots.Count < 2 || Monitors.Count == 0) return "";
            string text;
            if (ActionBars.Knows(SquadGame))
            {
                var count = Current.Slots.Count;
                var fits = Enumerable.Range(0, count).Count(i => AddonFits(i) || SlotCheck(i, UiScaleNow, live: false).Fits);
                var (_, needAddon, addonSlots) = SquadFit();
                text = fits == count
                    ? addonSlots == count ? $"The WoWBoxer AddOn fits the action bars in all {count} windows." : $"All action bars fit in all {count} windows."
                    : needAddon.Count > 0 || addonSlots > 0
                        ? $"All action bars fit in {fits} of {count} windows."
                        : $"All action bars fit in {fits} of {count} windows at UI Scale {UiScaleNow.Display} – Auto-fit or Settings › Fix action bar sets a smaller one.";
                if (needAddon.Count > 0) text += " " + NeedAddonText(needAddon);
            }
            else
            {
                var bars = Enumerable.Range(0, Current.Slots.Count).Select(i => UiScale.EffectiveAspect(PlannedAspect(i), UiScaleNow)).ToList();
                var full = bars.Count(a => a >= 4.0 / 3 - 0.001);
                text = full == bars.Count
                    ? $"The whole action bar fits in all {bars.Count} windows."
                    : $"The whole action bar fits in {full} of {bars.Count} windows at UI Scale {UiScaleNow.Display} – Auto-fit or Settings › Fix action bar sets a smaller one.";
            }
            if (Current.Clients > Presets.PartySize && _chosen.Count == 1)
                text += Monitors.Count > 1
                    ? " Two parties on one monitor make small windows: choose 2 monitors to give each party its own."
                    : " Two parties on one monitor make small windows: a second monitor gives each party its own.";
            return text;
        }
    }

    private void LoadProfiles()
    {
        var errors = new List<string>();
        var stored = _store.LoadAll(errors).ToList();   // layouts work with every WoW install
        foreach (var e in errors) Status.Warn($"Skipped a broken layout file: {e}");
        for (var i = 0; i < stored.Count; i++)
            if (stored[i].Profile.Preset == PresetKind.Dual)   // the old "2 monitors" card is Main + side on two monitors now
            {
                var profile = stored[i].Profile with { Preset = PresetKind.Side };
                stored[i] = new StoredProfile(_store.Save(profile, stored[i].Path), profile);
            }
        if (stored.Count == 0 && Monitors.Count > 0)
        {
            // First start: a ready-to-use layout for 3 clients.
            var name = _store.UniqueName("My squad");
            var profile = Presets.Create(PresetKind.Side, 3, Monitors, options: LayoutOptions.Defaults) with { Name = name };
            stored.Add(new StoredProfile(_store.Save(profile), profile));
        }
        _selectedProfile = null;
        Profiles.Clear();
        foreach (var s in stored) Profiles.Add(new ProfileItem(s));
        SelectedProfile = Profiles.FirstOrDefault(p => p.Name == LastProfileName) ?? Profiles.FirstOrDefault();
    }

    /// <summary>Selects a layout by name (used by "--start NAME" from a desktop shortcut).</summary>
    public bool SelectProfile(string name)
    {
        var item = Profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (item is null) return false;
        SelectedProfile = item;
        return true;
    }

    private string? LastProfileName
    {
        get => _settings.LastProfile;
        set
        {
            _settings.LastProfile = value;
            _settings.Save();
        }
    }

    private void AddAndSelect(LayoutProfile profile)
    {
        profile = profile with { Name = _store.UniqueName(profile.Name), Game = null };   // a layout is for any WoW install
        var item = new ProfileItem(new StoredProfile(_store.Save(profile), profile));
        Profiles.Add(item);
        SelectedProfile = item;
    }

    private void SaveAs()
    {
        if (Current is null) return;
        var name = _dialogs.Prompt("Save as a new layout", "Name for the new layout:", Current.Name + " copy");
        if (string.IsNullOrWhiteSpace(name)) return;
        AddAndSelect(Current with { Name = name.Trim() });
        Status.Ok($"Saved \"{SelectedProfile!.Name}\".");
    }

    private void Rename()
    {
        if (_selectedProfile is null || Current is null) return;
        var name = _dialogs.Prompt("Rename layout", "New name:", Current.Name);
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == Current.Name) return;
        Update(Current with { Name = _store.UniqueName(name, _selectedProfile.Path) }, pushUndo: false);
    }

    private void Delete()
    {
        if (_selectedProfile is null || Profiles.Count <= 1) return;
        if (!_dialogs.Confirm("Delete layout", $"Delete \"{_selectedProfile.Name}\"? This cannot be undone.")) return;
        _store.Delete(_selectedProfile.Path);
        _drafts.Save(_selectedProfile.Name, null);
        RenameLayoutSlots(_selectedProfile.Name, null);   // a Layout N hotkey for it now does nothing
        var index = Profiles.IndexOf(_selectedProfile);
        Profiles.Remove(_selectedProfile);
        _selectedProfile = null;
        SelectedProfile = Profiles[Math.Min(index, Profiles.Count - 1)];
    }

    /// <summary>Every edit goes through here: undo, auto-save, refresh, live apply.</summary>
    private void Update(LayoutProfile profile, bool pushUndo = true, bool save = true)
    {
        if (_selectedProfile is null || Current is null || profile == Current) return;
        if (save) _beforeFallback = null;   // the user changed the layout on purpose: that is the one to keep
        if (pushUndo)
        {
            _undo.Push(new UndoStep(Current));
            _redo.Clear();
        }
        // only a change of the windows' places moves them (a name, class or "on top" change does not)
        var moved = Monitors.Count == 0 || !LayoutEngine.Resolve(Current, Monitors).Select(p => p.Rect).SequenceEqual(LayoutEngine.Resolve(profile, Monitors).Select(p => p.Rect));
        try
        {
            if (save) _selectedProfile.Path = _store.Save(profile, _selectedProfile.Path);
        }
        catch (IOException e)
        {
            Status.Warn($"Could not save the layout: {e.Message}");
        }
        _selectedProfile.Profile = profile;
        _selectedProfile.Refresh();
        if (profile.Name != Current.Name)
        {
            _drafts.Rename(Current.Name, profile.Name);
            RenameLayoutSlots(Current.Name, profile.Name);   // a Layout N hotkey follows its layout
        }
        Current = profile;
        if (profile.Preset == PresetKind.Custom && _draft is { } draft) SaveDraft(draft with { Custom = profile });   // the draft follows every change
        LastProfileName = profile.Name;
        ApplyOnTop();
        if (moved) ScheduleLive();
        if (_loaded) AutoFitUiScale("the layout changed");
    }

    /// <summary>
    /// A slot edited as the user sees it (canvas, details, squad rows): client <paramref name="index"/> as placed now.
    /// With windows swapped, the place change goes to the slot the client sits in and the name/class stay with the client.
    /// </summary>
    public void OnSlotEdited(int index, LayoutSlot slot)
    {
        if (Current is null || index < 0 || index >= Current.Slots.Count) return;
        var home = WindowSwap.Unapply(Current, _swapPos, index, slot);
        if (CustomLayouts.SameGeometry(Current, home)) Update(home);   // a name, class, on top …
        else UserGeometryEdit(home);                                   // moved or resized: a preset becomes Custom
        RaiseSlotProperties();
    }

    private void EditSlot(Func<LayoutSlot, LayoutSlot> change)
    {
        if (Slot is { } s) OnSlotEdited(SelectedSlotIndex, change(s));
    }

    private void EditSlotRect(PixelRect rect)
    {
        if (Slot is { } s && Current is not null) OnSlotEdited(SelectedSlotIndex, SlotEditing.WithRect(s, rect, ChosenScreens.Count > 0 ? ChosenScreens : Monitors, Current.Options));
    }

    private void EditOptions(Func<LayoutOptions, LayoutOptions> change)
    {
        if (Current is not null) Update(Current with { Options = change(Current.Options) });
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        var step = _undo.Pop();
        if (Current is not null) _redo.Push(new UndoStep(Current, step.WindowSlots is null ? null : new Dictionary<nint, int>(_keeper.Slots), step.Accounts is null ? null : _settings.Accounts.ToList()));
        if (step.WindowSlots is { } map)
        {
            // a squad reorder: put the windows and accounts back in their rows too, not only names and classes
            _keeper.Restore(map);
            if (step.Accounts is { } accounts)
            {
                _settings.Accounts = accounts.ToList();
                _settings.Save();
            }
        }
        Update(step.Profile, pushUndo: false);
        if (step.WindowSlots is not null)
        {
            RefreshWindows();
            RefreshParty();
            ApplyOnTop();
            ScheduleLive();
        }
        RaiseSlotProperties();
    }

    private void CopyCode()
    {
        if (Current is null) return;
        _dialogs.CopyToClipboard(ProfileJson.ToShareCode(Current));
        Status.Ok("Layout code copied (WBX1:…). Paste it to a friend or into the website.");
    }

    private void ImportCode() => ImportCode(null);

    /// <summary>
    /// The import dialog; <paramref name="initial"/> = a code from a wowboxer:// layout link. Nothing is applied until the
    /// user presses OK, and then the layout is only added to the saved layouts and selected, as for a pasted code.
    /// </summary>
    public void ImportCode(string? initial)
    {
        var code = _dialogs.AskShareCode(text =>
        {
            var (ok, message, _) = ProfileJson.CheckShareCode(text);
            return (ok, message);
        }, initial, text => ProfileJson.CheckShareCode(text).Profile);
        if (string.IsNullOrWhiteSpace(code)) return;
        try
        {
            AddAndSelect(ProfileJson.FromShareCode(code));
            Status.Ok($"Imported \"{SelectedProfile!.Name}\".");
        }
        catch (FormatException e)
        {
            Status.Warn(e.Message);
        }
    }

    private void ImportFile()
    {
        var path = _dialogs.OpenFile("Layout files (*.json)|*.json");
        if (path is null) return;
        try
        {
            AddAndSelect(ProfileJson.Deserialize(File.ReadAllText(path)));
            Status.Ok($"Imported \"{SelectedProfile!.Name}\" from {Path.GetFileName(path)}.");
        }
        catch (Exception e) when (e is FormatException or IOException)
        {
            Status.Warn(e.Message);
        }
    }

    private void ExportFile()
    {
        if (Current is null) return;
        var path = _dialogs.SaveFile("Layout files (*.json)|*.json", ProfileStore.FileNameFor(Current.Name));
        if (path is null) return;
        File.WriteAllText(path, ProfileJson.Serialize(Current));
        Status.Ok($"Saved {Path.GetFileName(path)}.");
    }

    /// <summary>Makes a new layout from where the WoW windows are now (arranged by hand, Windows Snap …).</summary>
    private void Capture()
    {
        var open = Windows.Select(w => w.Window).ToList();
        if (open.Count == 0)
        {
            Status.Warn("No World of Warcraft windows found to capture. Arrange your game windows first.");
            return;
        }
        var borderless = open.All(w => (w.Style & 0x00C00000) == 0);
        var profile = ProfileCapture.FromWindows(open.Select(w => WindowFinder.VisibleRectOf(w.Handle)).ToList(), Monitors, borderless, "Captured layout");
        profile = profile with { Options = profile.Options with { MinAspect = LayoutOptions.Defaults.MinAspect } };   // the app's rules, as for a new layout
        AddAndSelect(profile);
        Status.Ok($"Captured {open.Count} windows as \"{SelectedProfile!.Name}\".");
    }

    // =====================================================================================
    // Settings
    // =====================================================================================

    public bool RenameWindows
    {
        get => _settings.RenameWindows;
        set
        {
            SetSetting(() => _settings.RenameWindows = value);
            TitlesChanged();
        }
    }

    /// <summary>Settings › Windows: a new client's number, role and account show on its login screen for 10 s (on by default).</summary>
    public bool ShowSlotOnNewWindows
    {
        get => _settings.ShowSlotOnNewWindows;
        set => SetSetting(() => _settings.ShowSlotOnNewWindows = value);
    }

    /// <summary>Settings › Advanced: in the tray, look for new clients every 5 s instead of every second (off by default).</summary>
    public bool UseFewerResourcesInTray
    {
        get => _settings.UseFewerResourcesInTray;
        set => SetSetting(() => _settings.UseFewerResourcesInTray = value);
    }

    public bool Animations
    {
        get => _settings.Animations;
        set => SetSetting(() => _settings.Animations = value);
    }

    /// <summary>Start placing windows as soon as the app opens (off: it opens stopped).</summary>
    public bool StartPlacingOnOpen
    {
        get => _settings.StartPlacingOnOpen;
        set => SetSetting(() => _settings.StartPlacingOnOpen = value);
    }

    public bool CheckForUpdates
    {
        get => _settings.CheckForUpdates;
        set => SetSetting(() => _settings.CheckForUpdates = value);
    }

    public IReadOnlyList<string> UpdateChannelChoices => UpdateChannels.Choices;

    /// <summary>Settings › Updates: Stable or Beta. Counts from the next update check (the next start).</summary>
    public string UpdateChannel
    {
        get => UpdateChannels.Effective(_settings.UpdateChannel, UpdateFinder.InstalledFeed);
        set
        {
            if (value == UpdateChannel) return;
            SetSetting(() => _settings.UpdateChannel = value);
            Status.Ok(value == UpdateChannels.Beta
                ? "Update channel: Beta. From the next start WoWBoxer also installs test versions (pre-releases)."
                : "Update channel: Stable. From the next start only normal releases; you keep this version until a newer stable one is out.");
        }
    }

    /// <summary>Settings › Experimental: one switch per risky feature, all off until the user turns them on.</summary>
    public IReadOnlyList<ExperimentalSwitch> ExperimentalSwitches { get; }

    public bool HasExperimental => ExperimentalSwitches.Count > 0;

    public string BattleNetExe
    {
        get => _settings.BattleNetExe ?? BattleNet.FindExe() ?? "";
        set => SetSetting(() => _settings.BattleNetExe = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    /// <summary>The WoW client the app opens and reads (UI Scale, accounts): the open clients' install, else the last used one.</summary>
    public string GameExe
    {
        get => SquadExe ?? (GameDetection.IsGameExe(_settings.GameExe) ? _settings.GameExe! : "");
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && !GameDetection.IsGameExe(value.Trim()))
            {
                // e.g. WowUp.exe (#help 2026-11-08): only a game exe in a WoW install folder can be the client
                Status.Warn($"{Path.GetFileName(value.Trim())} is not a WoW game client. Pick Wow.exe or WowClassic.exe inside your World of Warcraft folder (e.g. _forever_ or _classic_era_).");
                OnPropertyChanged();
                return;
            }
            SetSetting(() => _settings.GameExe = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
            ReadWowAccounts();
            MeasureBars();
        }
    }

    private void BrowseGame()
    {
        var path = _dialogs.OpenFile("WoW client|Wow*.exe|Programs (*.exe)|*.exe");
        if (path is not null) GameExe = path;
    }

    private void SetSetting(Action change, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        change();
        _settings.Save();
        OnPropertyChanged(name);
    }

    private void BrowseBattleNet()
    {
        var path = _dialogs.OpenFile("Battle.net|Battle.net.exe|Programs (*.exe)|*.exe");
        if (path is not null) BattleNetExe = path;
    }

    // =====================================================================================
    // Squad
    // =====================================================================================

    public string SquadHint => "The first client you start gets window 1 (the main), the next one window 2 … – however fast each one loads. Drag ⋮⋮ to change who sits where – the real windows follow, and WoWBoxer remembers it while the clients run (also after a restart of WoWBoxer). Identify shows each window's number on the game. ▾ opens a window's details: class, WoW account (shown on its login screen), always on top, size.";

    // ---------- which windows: the squad's install, always watching ----------

    private string? _squadExe;   // a client exe of the install the squad follows (null: no squad window open)
    private readonly HashSet<string> _included = new(StringComparer.OrdinalIgnoreCase);   // other installs the user let in
    private List<string> _ignoredInstalls = [];
    private bool _firstSync = true;
    private string? _squadInstall;   // the install folder the squad follows (to notice when it changes)

    /// <summary>
    /// The WoW client the squad uses: the install of the open squad windows, else the last used one, else Classic Era's.
    /// UI Scale, accounts and "Open WoW clients" follow it.
    /// </summary>
    public string? SquadExe => _squadExe ?? (File.Exists(_settings.GameExe) && GameDetection.IsGameExe(_settings.GameExe) ? _settings.GameExe : GameInstall.FindExe(null));

    public WowGame SquadGame => GameDetection.GameOf(SquadExe);

    public string SquadGameName => GameDetection.DisplayName(SquadGame);

    /// <summary>Open WoW windows of other installs, left alone ("1 Forever window ignored"); "" when none.</summary>
    public string IgnoredText { get; private set; } = "";

    /// <summary>More squad windows than slots: the extra ones stay where they are; "" when none.</summary>
    public string ExtraText { get; private set; } = "";

    private static string InstallOf(WindowInfo w) => Path.GetDirectoryName(w.ExePath) ?? "";

    private void Include()
    {
        foreach (var install in _ignoredInstalls) _included.Add(install);
        Status.Info("The other WoW windows join the squad now (until the app restarts).");
        RefreshWindows();
    }

    /// <summary>
    /// Looks at every open WoW window: the squad follows the install with the most windows (tie: the one opened first);
    /// each squad window keeps its slot, a new one takes the slot it already sits in or the next free one. Windows of
    /// other installs are left alone. Placing happens in <see cref="Tick"/> (not while paused).
    /// </summary>
    public void RefreshWindows() => RefreshWindows(updateView: true);

    /// <param name="updateView">False in the tray with "Use fewer resources in the tray": slots and placing only, no texts.</param>
    private void RefreshWindows(bool updateView)
    {
        if (Current is null) return;
        var all = WindowFinder.FindGameWindows();
        var install = GameDetection.SquadInstall(all.Select(w => (InstallOf(w), w.ProcessStartedUtc ?? DateTime.MaxValue)), _squadInstall);
        bool InSquad(WindowInfo w) => string.Equals(InstallOf(w), install, StringComparison.OrdinalIgnoreCase) || _included.Contains(InstallOf(w));
        var squad = all.Where(InSquad).OrderBy(w => w.ProcessStartedUtc ?? DateTime.MaxValue).ToList();
        var ignored = all.Where(w => !InSquad(w)).ToList();

        var exe = squad.FirstOrDefault(w => string.Equals(InstallOf(w), install, StringComparison.OrdinalIgnoreCase))?.ExePath;
        if (!string.Equals(exe ?? _squadExe, _squadExe, StringComparison.OrdinalIgnoreCase))
        {
            _squadExe = exe;
            _settings.GameExe = exe;   // the last used install: "Open WoW clients" uses it when nothing is open
            _settings.Save();
            foreach (var name in new[] { nameof(GameExe), nameof(SquadGame), nameof(SquadGameName) }) OnPropertyChanged(name);
            if (!_firstSync) ReadWowAccounts();
            if (_loaded && exe is not null) AutoFitUiScale($"the squad is now {SquadGameName}");
        }
        _squadExe = exe ?? _squadExe;

        _ignoredInstalls = ignored.Select(InstallOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var switched = install is not null && _squadInstall is not null && !string.Equals(install, _squadInstall, StringComparison.OrdinalIgnoreCase);
        _squadInstall = install ?? _squadInstall;
        var byPid = all.Select(w => w.Pid).ToHashSet();
        List<DateTime>? windowless = null;   // read only when a new window is there
        bool Waits(WindowInfo w)
        {
            windowless ??= WindowFinder.GameProcesses()
                .Where(p => !byPid.Contains(p.Pid) && (string.Equals(Path.GetDirectoryName(p.ExePath), install, StringComparison.OrdinalIgnoreCase) || _included.Contains(Path.GetDirectoryName(p.ExePath) ?? "")))
                .Select(p => p.Started).ToList();
            return LaunchOrder.MustWait(w.ProcessStartedUtc, windowless, DateTime.UtcNow);
        }
        var started = squad.ToDictionary(w => w.Handle, w => w.ProcessStartedUtc);
        // Where a window sits counts only for clients that were open before WoWBoxer started (arranged earlier); a new
        // client goes by launch order, wherever the game opens it (#help 2026-11-30).
        int SitsInIfOld(nint h) => started.GetValueOrDefault(h) is { } t && t < AppStartedUtc ? SitsIn(h) : -1;
        var wasNotInUse = _keeper.NotInUse.Select(n => n.Window).ToHashSet();
        var (added, removed) = _keeper.Sync(squad, Current.Slots.Count, SitsInIfOld, RememberedSlot, Waits);
        _waiting = windowless is null ? 0 : squad.Count(w => !_keeper.Slots.ContainsKey(w.Handle) && !_keeper.IsNotInUse(w.Handle) && LaunchOrder.MustWait(w.ProcessStartedUtc, windowless, DateTime.UtcNow));
        if (_firstSync)
        {
            if (added.Count > 0) Status.Info($"Found {added.Count} open WoW window(s): each keeps its slot or gets the next free one.");
        }
        else if (switched)
        {
            Status.Info($"The squad now follows the {GameDetection.DisplayName(GameDetection.GameOf(exe))} install with the most open windows ({squad.Count}); other WoW windows are left alone.");
        }
        else
        {
            foreach (var (h, slot) in removed)
                Status.Info(_keeper.IsNotInUse(h)
                    ? $"Window {slot + 1} is not in use now (fewer slots than clients): {NotInUsePlace}, never on top. It gets its slot back when there is one again."
                    : $"Window {slot + 1} closed – its slot is free again.");
            foreach (var (h, slot) in added)
                if (wasNotInUse.Contains(h)) Status.Ok($"Client {slot + 1} is in use again → window {slot + 1} ({Party.ElementAtOrDefault(slot)?.Title ?? $"slot {slot + 1}"}).");
                else Status.Ok($"New WoW window → window {slot + 1} ({Party.ElementAtOrDefault(slot)?.Title ?? $"slot {slot + 1}"}).");
            StartOnNewClient(added.Count(a => !wasNotInUse.Contains(a.Window)));
            ShowNewWindowSlots(added.Where(a => !wasNotInUse.Contains(a.Window)).ToList());
        }
        if (_firstSync) AfterFirstSwapSync();
        _firstSync = false;
        if (updateView)
        {
            IgnoredText = string.Join(" · ", ignored.GroupBy(w => w.Game).Select(g => $"{g.Count()} {GameDetection.DisplayName(g.Key)} window{(g.Count() == 1 ? "" : "s")} ignored"));
            // more windows than slots: they are the "Not in use" rows (UpdateNotInUseView); only the waiting ones are said here
            ExtraText = _waiting > 0 ? $"{_waiting} new window{(_waiting == 1 ? "" : "s")} waiting for the client started before {(_waiting == 1 ? "it" : "them")} (launch order: the first client you start gets window 1)" : "";
            OnPropertyChanged(nameof(IgnoredText));
            OnPropertyChanged(nameof(ExtraText));
        }

        // Compared by handle, process and its start time: Windows reuses handles, so a handle alone can mean another client.
        var byHandle = squad.ToDictionary(w => w.Handle);
        var mapping = _keeper.Slots.Where(kv => byHandle.ContainsKey(kv.Key)).OrderBy(kv => kv.Value)
            .Select(kv => (Window: byHandle[kv.Key], Slot: kv.Value + 1)).ToList();
        if (!mapping.Select(m => (m.Window.Handle, m.Window.Pid, m.Window.ProcessStartedUtc, m.Slot))
            .SequenceEqual(Windows.Select(w => (w.Window.Handle, w.Window.Pid, w.Window.ProcessStartedUtc, w.Slot))))
        {
            Windows.Clear();
            foreach (var (window, slot) in mapping) Windows.Add(new GameWindowItem(window) { Slot = slot });
            RememberSlots(mapping);
            FollowClientAccounts();   // the names go with the windows
            CommandManager.InvalidateRequerySuggested();
            Sound.Now();   // a new or closed window: who plays may change
            Performance.Now();
        }
        ParkNotInUse();
        if (added.Count > 0) ApplyOnTop();
        if (updateView)
        {
            UpdatePartyWindows();
            UpdateNotInUseView();
        }
    }

    /// <summary>When this WoWBoxer started: clients started before it may keep the slot they sit in.</summary>
    private static readonly DateTime AppStartedUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime();

    /// <summary>New windows that wait for an earlier-started client's window (launch order).</summary>
    private int _waiting;

    /// <summary>The slot this very client (process id + start) had before WoWBoxer restarted, in this layout; or -1.</summary>
    private int RememberedSlot(WindowInfo w) =>
        w.ProcessStartedUtc is { } t && Current is not null
            ? _settings.ClientSlots.FirstOrDefault(c => c.Pid == w.Pid && c.StartedTicks == t.Ticks && c.Layout == Current.Name)?.Slot ?? -1
            : -1;

    /// <summary>Saves which client sits in which slot, so a WoWBoxer restart (or update) keeps the squad's order.</summary>
    private void RememberSlots(IEnumerable<(WindowInfo Window, int Slot)> mapping)
    {
        if (Current is null) return;
        var list = mapping.Where(m => m.Window.ProcessStartedUtc is not null)
            .Select(m => new ClientSlotMemory { Pid = m.Window.Pid, StartedTicks = m.Window.ProcessStartedUtc!.Value.Ticks, Slot = m.Slot - 1, Layout = Current.Name }).ToList();
        if (list.Select(c => (c.Pid, c.StartedTicks, c.Slot, c.Layout)).SequenceEqual(_settings.ClientSlots.Select(c => (c.Pid, c.StartedTicks, c.Slot, c.Layout)))) return;
        _settings.ClientSlots = list;
        _settings.Save();
    }

    /// <summary>
    /// A new client got its slot: its number, role and the WoW account picked for it show on its login screen for a few
    /// seconds, so the right account goes into the right window (a click-through label; nothing is sent to the game).
    /// </summary>
    private void ShowNewWindowSlots(IReadOnlyList<(nint Window, int Slot)> added)
    {
        if (added.Count == 0 || _paused || !_settings.ShowSlotOnNewWindows || Placed is not { } placed || Monitors.Count == 0) return;
        var rects = LayoutEngine.Resolve(placed, Monitors);
        var labels = added.Where(a => a.Slot < rects.Count).Select(a =>
        {
            var title = Party.ElementAtOrDefault(a.Slot)?.Title ?? $"Window {a.Slot + 1}";
            var account = a.Slot < _settings.Accounts.Count && _settings.Accounts[a.Slot].Length > 0 ? $" – log in as {_settings.Accounts[a.Slot]}" : "";
            return (rects[a.Slot].Rect, (a.Slot + 1).ToString(), title + account);
        }).ToList();
        if (labels.Count > 0) _dialogs.ShowIdentify(labels, TimeSpan.FromSeconds(10));
    }

    /// <summary>The slot a window already sits in exactly (so windows arranged earlier keep their places), or -1.</summary>
    private int SitsIn(nint h)
    {
        if (Placed is not { } layout || Monitors.Count == 0) return -1;
        var placed = LayoutEngine.Resolve(layout, Monitors);
        return Enumerable.Range(0, placed.Count).FirstOrDefault(i => WindowPlacer.IsAt(h, placed[i].Rect), -1);
    }

    private GameWindowItem? WindowAt(int index) => Windows.FirstOrDefault(w => w.Slot == index + 1);

    /// <summary>
    /// Called every second while the app runs (also in the tray): new windows get their slot and are placed, "on top"
    /// stays right, and when the last client of the install closes, Auto-fit may set the UI Scale.
    /// </summary>
    /// <param name="windowVisible">
    /// False while the app is in the tray with "Use fewer resources in the tray" on: new clients are then looked for every
    /// 5 seconds instead of every second (at once while clients are opening or a window is still settling), and texts
    /// that nobody sees are not rebuilt. Hover, sound, swap hotkeys and "on top" keep working as before.
    /// </param>
    public void Tick(bool windowVisible = true)
    {
        Hover.Refresh();   // the Windows setting may change outside the app
        TaskbarHide.Refresh();
        Sound.Tick(refreshHint: windowVisible);
        var now = Environment.TickCount64;
        var scan = windowVisible || now >= _nextTrayScan || Opening || (!_paused && _keeper.Slots.Keys.Any(_keeper.IsSettling));
        if (scan && !Busy) RefreshWindows(updateView: windowVisible);
        if (scan) _ = ScanIdentitiesAsync();
        if (scan && LivePreviewsOn) UpdatePreviews();
        if (!_paused)
        {
            if (scan) KeepTitles();
            _guard?.Reassert();   // safety net next to the event hooks
            if (scan && !Busy && Plan() is { } plan) _ = StepAsync(plan);
        }
        if (!scan)
        {
            TickSupport(windowVisible);
            return;
        }
        _nextTrayScan = now + 5000;
        if (windowVisible) FollowAddonFiles();
        var running = RunningClientsNow();
        if (running == 0 && _lastRunning > 0) AutoFitUiScale("the last client closed");
        _lastRunning = running;
        if (_openingUntil != default && !Opening)
        {
            _openingUntil = default;
            RaiseSquadStatus();
        }
        TickSupport(windowVisible);
    }

    private long _nextTrayScan;   // Environment.TickCount64 of the next client scan in the reduced tray tick

    /// <summary>One slot-keeper step; skipped while another step or a live re-arrange holds <see cref="_liveLock"/>.</summary>
    private async Task StepAsync(SquadPlan plan)
    {
        if (!_liveLock.Wait(0)) return;
        try
        {
            await _keeper.StepAsync(plan, Status);
        }
        finally
        {
            _liveLock.Release();
        }
    }

    // ---------- status and the one button ----------

    /// <summary>Slots whose window is open and in place.</summary>
    public int ConnectedCount => Party.Count(p => p.State == PartyState.Connected);

    /// <summary>Slots without a window yet.</summary>
    public int Missing => Current is null ? 0 : Math.Max(0, Current.Slots.Count - Windows.Count);

    /// <summary>Just after "Open N WoW clients", until the windows are there (or 2 minutes passed).</summary>
    private bool Opening => DateTime.UtcNow < _openingUntil && Missing > 0;

    private int SlotCount => Current?.Slots.Count ?? 0;

    /// <summary>Title bar: "Awaiting clients · 1 of 3 connected" → "All 3 connected".</summary>
    public string HeaderStatus => _paused ? "Stopped – WoW windows are left alone"
        : Missing > 0 ? $"Awaiting clients · {ConnectedCount} of {SlotCount} connected"
        : ConnectedCount == SlotCount ? (SlotCount == 1 ? "Connected" : $"All {SlotCount} connected")
        : $"{ConnectedCount} of {SlotCount} in place · Re-arrange puts them back";

    /// <summary>For the title bar's dot: Paused, Ready (all connected), Awaiting, Moved.</summary>
    public string SquadState => _paused ? "Paused" : Missing > 0 ? "Awaiting" : ConnectedCount == SlotCount ? "Ready" : "Moved";

    /// <summary>Started: windows are placed (the Stop button shows).</summary>
    public bool Placing => !_paused;

    public string PrimaryText => _paused ? "START PLACING WINDOWS"
        : Opening ? $"AWAITING CLIENTS {ConnectedCount}/{SlotCount}"
        : Missing > 0 ? $"OPEN {Missing} WOW CLIENT{(Missing == 1 ? "" : "S")}"
        : "RE-ARRANGE";

    public string PrimaryTip => _paused ? "Starts placing: each WoW window of the squad goes to its slot, as on the map. Until then the app leaves every window alone."
        : Opening ? "Log in to each login screen yourself – each window snaps into its slot as it opens."
        : Missing > 0 ? $"Opens {Missing} {SquadGameName} login screen(s), one per empty slot. You log in to each yourself – nothing is typed for you. (Ctrl+Enter)"
        : "Snaps every WoW window back into its slot (Ctrl+Enter or F5).";

    private void RaiseSquadStatus()
    {
        foreach (var name in new[] { nameof(HeaderStatus), nameof(SquadState), nameof(Placing), nameof(PrimaryText), nameof(PrimaryTip), nameof(ConnectedCount), nameof(Missing), nameof(SlotStates) })
            OnPropertyChanged(name);
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Per slot: Awaiting / Placing / Connected / Moved (the map draws it on each window).</summary>
    public IReadOnlyList<PartyState> SlotStates => Party.Select(p => p.State).ToList();

    private void Primary()
    {
        if (_paused) Paused = false;
        else if (Missing > 0) OpenClients();
        else _ = ArrangeAsync();
    }

    /// <summary>
    /// "Open N WoW clients": one login screen per empty slot, from the squad's install (the open clients' one, else the
    /// last used). The user logs in to each – nothing is typed or clicked for them.
    /// </summary>
    private void OpenClients()
    {
        if (Current is null || Missing == 0) return;
        if (SquadExe is not { } exe)
        {
            Status.Warn("WoW was not found. Set the WoW client in Settings.");
            return;
        }
        AutoFitUiScale("before opening the clients");
        Paused = false;   // opening clients means: place them
        var missing = Missing;
        Status.Title($"Opening {missing} {SquadGameName} login screen(s) for \"{Current.Name}\"");
        if (_launcher.Start(exe, missing, Status) == 0) return;
        _openingUntil = DateTime.UtcNow.AddMinutes(2);
        for (var i = 0; i < Party.Count; i++)
        {
            if (WindowAt(i) is not null) continue;
            var account = i < _settings.Accounts.Count && _settings.Accounts[i].Length > 0 ? $"  ({_settings.Accounts[i]})" : "";
            Status.Info($"   Window {i + 1}: {Party[i].Title}{account}");
        }
        RaiseSquadStatus();
    }

    /// <summary>"Open Battle.net instead": starts it if needed and says what to press. Never clicks anything in it.</summary>
    private void OpenBattleNet()
    {
        SquadWatcher.EnsureBattleNet(Status, _settings.BattleNetExe, ProcessInfo.CurrentElevation() == Elevation.Elevated);
        Status.Info(SquadWatcher.BattleNetInstructions(SquadGame == WowGame.Forever));
        Status.Info("Then press Play once per account – each window snaps into its slot as it opens.");
    }

    // ---------- rows ----------

    /// <summary>
    /// Rows mirror the layout's slots (name, class) plus the local WoW-account choice. Rows are reused when the slot
    /// count is unchanged, so editing one field never rebuilds the list under the cursor.
    /// </summary>
    private void RefreshParty()
    {
        if (Current is null) return;
        if (Party.Count != Current.Slots.Count)
        {
            var accounts = WowAccounts.Select(a => a.Name).Prepend("").ToList();
            var lastPlayed = WowAccounts.ToDictionary(a => a.Name, a => a.LastPlayed, StringComparer.OrdinalIgnoreCase);
            Party.Clear();
            var parties = Current.Slots.Count > Presets.PartySize;
            var followers = new int[3];
            for (var i = 0; i < Current.Slots.Count; i++)
            {
                var index = i;
                var party = Presets.PartyOf(i + 1);
                var main = Current.Slots[i].Role == SlotRole.Main;
                Party.Add(new PartyMember
                {
                    Number = i + 1,
                    Role = main ? "Main" : "Follower",
                    FollowerNumber = main ? 0 : ++followers[party],
                    PartyName = parties ? $"Party {party}" : "",
                    Accounts = accounts,
                    LastPlayed = lastPlayed,
                    Identify = new RelayCommand(() => IdentifySlot(index)),
                    ToggleDetails = new RelayCommand(() => ToggleDetails(index)),
                    NameChanged = (k, name) => EditSlotAt(k, s => s with { Name = name.Length == 0 ? null : name }),
                    ClassChanged = (k, c) => EditSlotAt(k, s => s with { Class = c == WowClasses.Automatic ? null : c.Id }),
                    AccountChanged = SaveAccount,
                    CombatRoleChanged = (k, r) => EditSlotAt(k, s => s with { CombatRole = Enum.TryParse<CombatRole>(r, out var cr) ? cr : null }),
                    IsExpanded = index == ExpandedIndex,
                });
            }
            if (ExpandedIndex >= Party.Count) ExpandedIndex = -1;
        }
        for (var i = 0; i < Party.Count; i++)
        {
            var slot = Current.Slots[i];
            Party[i].Load(slot.Name ?? "", WowClasses.Find(slot.Class) ?? WowClasses.Automatic, i < _settings.Accounts.Count ? _settings.Accounts[i] : "");
            Party[i].LoadCombatRole(slot.CombatRole?.ToString() ?? "");
        }
        ApplyAddonToRows();
        UpdatePartyWindows();
    }

    /// <summary>WoW accounts and characters from the squad install's WTF folder (read-only hints).</summary>
    public IReadOnlyList<WtfAccount> WowAccounts { get; private set; } = [];

    private void ReadWowAccounts()
    {
        try
        {
            WowAccounts = GameInstall.Accounts(SquadExe);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            WowAccounts = [];
        }
        ReadBarSetup();
        ReadBridge();   // names, classes and levels from the WoWBoxer AddOn
        Party.Clear();   // rebuild rows with the new lists
        RefreshParty();
        ApplyBridge();
    }

    private void EditSlotAt(int index, Func<LayoutSlot, LayoutSlot> change)
    {
        if (Current is null || index < 0 || index >= Current.Slots.Count) return;
        OnSlotEdited(index, change(Placed!.Slots[index]));
    }

    /// <summary>
    /// Squad drag and drop: the character in row <paramref name="from"/> (name, class, WoW account and its open window)
    /// moves to slot position <paramref name="to"/>; the others shift. Slot rectangles stay where they are, so the
    /// canvas, the rows and the real windows all follow the same order.
    /// </summary>
    public void MoveCharacter(int from, int to)
    {
        if (Current is null || from == to || from < 0 || to < 0 || from >= Current.Slots.Count || to >= Current.Slots.Count) return;
        ResetSwap(quiet: true);   // rows are reordered at home, never while swapped
        var before = new UndoStep(Current, new Dictionary<nint, int>(_keeper.Slots), _settings.Accounts.ToList());
        var people = Current.Slots.Select(s => (s.Name, s.Class, s.CombatRole)).ToList();
        var person = people[from];
        people.RemoveAt(from);
        people.Insert(to, person);
        var slots = Current.Slots.Select((s, i) => s with { Name = people[i].Name, Class = people[i].Class, CombatRole = people[i].CombatRole }).ToList();

        while (_settings.Accounts.Count < Current.Slots.Count) _settings.Accounts.Add("");
        var account = _settings.Accounts[from];
        _settings.Accounts.RemoveAt(from);
        _settings.Accounts.Insert(to, account);
        _settings.Save();

        _keeper.Move(from, to, Current.Slots.Count);
        _undo.Push(before);   // also when the names did not change (unnamed rows): the windows did
        _redo.Clear();
        Update(Current with { Slots = slots }, pushUndo: false);
        // The window order changed even when names did not (unnamed rows): always refresh and move the windows.
        RefreshWindows();
        RefreshParty();
        ApplyOnTop();
        ScheduleLive();
        Status.Info($"Moved {person.Name ?? $"row {from + 1}"} to slot {to + 1}.");
    }

    /// <summary>
    /// Canvas drag and drop: dropping window <paramref name="a"/> onto window <paramref name="b"/> swaps their places on
    /// screen. Each keeps its number, character and class; the real windows swap too.
    /// </summary>
    public void SwapSlots(int a, int b)
    {
        if (Current is null || a == b || a < 0 || b < 0 || a >= Current.Slots.Count || b >= Current.Slots.Count) return;
        ResetSwap(quiet: true);   // the canvas swap edits the home layout
        LayoutSlot sa = Current.Slots[a], sb = Current.Slots[b];
        var slots = Current.Slots.ToList();
        slots[a] = sa with { Monitor = sb.Monitor, X = sb.X, Y = sb.Y, W = sb.W, H = sb.H, Z = sb.Z, Anchor = sb.Anchor, Fit = sb.Fit };
        slots[b] = sb with { Monitor = sa.Monitor, X = sa.X, Y = sa.Y, W = sa.W, H = sa.H, Z = sa.Z, Anchor = sa.Anchor, Fit = sa.Fit };
        UserGeometryEdit(Current with { Slots = slots });
        SelectedSlotIndex = a;
        Status.Info($"Swapped the places of window {a + 1} and window {b + 1}. Ctrl+Z undoes it.");
        Sound.Now();   // the big window may belong to another client now
        Performance.Now();
    }

    /// <summary>Row statuses from the open windows: Awaiting → Placing → Connected (or Moved when it left its slot).</summary>
    private void UpdatePartyWindows()
    {
        if (Placed is not { } layout || Monitors.Count == 0) return;
        var placed = LayoutEngine.Resolve(layout, Monitors);
        UpdateSwapBadges();
        for (var i = 0; i < Party.Count; i++)
        {
            var w = WindowAt(i);
            Party[i].Window = w is null ? "No window yet" : $"{w.Process} · {w.Detail}";
            Party[i].State = w is null ? PartyState.Awaiting
                : i < placed.Count && WindowPlacer.IsAt(w.Window.Handle, placed[i].Rect) ? PartyState.Connected
                : !_paused && i < placed.Count && _keeper.LeavesMaximized(w.Window.Handle, placed[i].Rect) ? PartyState.Maximized
                : !_paused && _keeper.IsSettling(w.Window.Handle) ? PartyState.Placing
                : PartyState.Moved;
        }
        RaiseSquadStatus();
        MeasureBars();
    }

    private void IdentifySlot(int index)
    {
        RefreshWindows();
        if (WindowAt(index) is not { } w)
        {
            Status.Warn($"Slot {index + 1} has no WoW window yet.");
            return;
        }
        _dialogs.ShowIdentify([(WindowFinder.VisibleRectOf(w.Window.Handle), w.Slot.ToString(), IdentifyCaption(index))]);
    }

    /// <summary>Identify's text under the number: who plays in the window ("Ann · Priest"), as on its row.</summary>
    private string IdentifyCaption(int index) => Party.ElementAtOrDefault(index)?.NameAndClass ?? $"Window {index + 1}";

    public bool AutoFitActionBar
    {
        get => _settings.AutoFitActionBar;
        set
        {
            SetSetting(() => _settings.AutoFitActionBar = value);
            AutoFitUiScale(value ? "Auto-fit was switched on" : "Auto-fit was switched off");
            RaiseSlotProperties();
        }
    }

    private string _autoFitSaid = "";

    /// <summary>
    /// One Activity line each time Auto-fit decides not to write, with the reason (owner, 2026-11-10: it stayed silent).
    /// The same reason is not repeated until something changes (Auto-fit runs on every layout edit).
    /// </summary>
    private void NotWritten(string key, string text, bool warn = false)
    {
        if (key == _autoFitSaid) return;
        _autoFitSaid = key;
        if (warn) Status.Warn(text);
        else Status.Info(text);
    }

    private string _uiScaleNotice = "";

    /// <summary>A short line on the map after Auto-fit changed the UI Scale ("" = nothing to say).</summary>
    public string UiScaleNotice
    {
        get => _uiScaleNotice;
        private set
        {
            if (Set(ref _uiScaleNotice, value)) OnPropertyChanged(nameof(UiScaleNoticeShown));
        }
    }

    /// <summary>
    /// The notice as shown on the map: hidden after its ✕ until its text changes (#help, afkgamer: the UI size message
    /// would not go away – it had no way to close it). The same text stays closed after a restart.
    /// </summary>
    public string UiScaleNoticeShown => _uiScaleNotice.Length > 0 && _uiScaleNotice != _settings.DismissedUiScaleNotice ? _uiScaleNotice : "";

    private void DismissUiScaleNotice()
    {
        _settings.DismissedUiScaleNotice = _uiScaleNotice;
        _settings.Save();
        OnPropertyChanged(nameof(UiScaleNoticeShown));
        Status.Info("UI Scale note closed. It comes back only when there is something new to say (Activity keeps the details).");
    }

    public ICommand DismissUiScaleNoticeCommand => _dismissUiScaleNotice ??= new RelayCommand(DismissUiScaleNotice);
    private ICommand? _dismissUiScaleNotice;

    /// <summary>
    /// "Auto-fit action bar": while no client of the install runs (WoW rewrites Config.wtf when a client closes), set the
    /// one UI Scale at which every window of the current layout shows the whole bar – only if the current one is too big.
    /// </summary>
    private void AutoFitUiScale(string why)
    {
        if (Current is null) return;
        if (!_settings.AutoFitActionBar)
        {
            NotWritten("off", "Auto-fit action bar is off (Settings › Action bar), so the UI Scale is left as it is.");
            return;
        }
        if (SquadExe is not { } exe)
        {
            NotWritten("no-exe", "Auto-fit action bar: the WoW client was not found, so no UI Scale was written. Set it in Settings › WoW client.");
            return;
        }
        // Only where the bars are known (Classic Era, Forever); other games' UI is not known yet – the button still works there.
        if (!ActionBars.Knows(SquadGame))
        {
            NotWritten($"game|{exe}", $"Auto-fit action bar: {SquadGameName}'s action bars are not known yet, so its UI Scale is left as it is (Fix action bar still works).");
            return;
        }
        ReadBarSetup();   // WoW writes which bars are on and the addon's measurement when a client closes
        var now = UiScaleFix.Read(exe);
        var (need, tooSmall, addonSlots) = SquadFit();
        var plan = UiScalePolicy.Decide(now, need, AllFitAt(now), addonSlots, Current.Slots.Count, RestorableUiScale(exe) is not null);
        if (plan.Step == UiScaleStep.Restore)
        {
            RestoreUiScale(exe, why);
            return;
        }
        if (plan.Step == UiScaleStep.Leave)
        {
            UiScaleNotice = tooSmall.Count > 0 ? NeedAddonText(tooSmall) : "";
            NotWritten($"leave|{exe}|{now.Display}|{Current.Name}|{plan.Why}", addonSlots > 0
                ? $"Auto-fit action bar: {plan.Why}, so {SquadGameName}'s UI Scale ({now.Display}) is left as it is ({why})."
                : $"Auto-fit action bar: {SquadGameName}'s UI Scale ({now.Display}) – {plan.Why}; nothing written ({why}).");
            return;
        }
        need = plan.Scale;
        var running = UiScaleFix.RunningClients(Path.GetDirectoryName(exe)!);
        if (running > 0)
        {
            UiScaleNotice = $"Auto-fit sets UI Scale {need:0.00} for {SquadGameName} when all its clients are closed.";
            NotWritten($"running|{exe}|{need:0.00}|{Current.Name}", $"Auto-fit action bar: {SquadGameName} needs UI Scale {need:0.00} for \"{Current.Name}\", but {running} {SquadGameName} client(s) are running. WoW rewrites Config.wtf when a client closes, so WoWBoxer writes it when the last one is closed. Now instead: in each client Options › search \"UI Scale\" › tick Use UI Scale › set {need:0.00}.");
            return;
        }
        if (UiScaleFix.Write(exe, use: true, need) is { } error)
        {
            NotWritten($"error|{exe}|{error}", "Auto-fit action bar: " + error, warn: true);
            return;
        }
        _autoFitSaid = "";
        ForgetUiScaleRestore(exe);
        MeasureBars();
        UiScaleNotice = tooSmall.Count == 0
            ? $"UI Scale set to {need:0.00} so every action bar fits in every window ({why}; backup kept)."
            : $"UI Scale set to {need:0.00}, as small as WoWBoxer goes ({why}; backup kept). {NeedAddonText(tooSmall)}";
        Status.Ok($"Auto-fit action bar: UI Scale set to {need:0.00} in {SquadGameName}'s Config.wtf so {(tooSmall.Count == 0 ? "every enabled action bar fits in every window" : "the bars fit where one shared value can")} of \"{Current.Name}\" ({why}; backup kept).");
        if (tooSmall.Count > 0) Status.Warn("Auto-fit action bar: " + NeedAddonText(tooSmall));
    }

    private static string ExeKey(string exe) => Path.GetFullPath(exe).ToLowerInvariant();

    /// <summary>
    /// The player's own UI Scale to put back, when WoWBoxer changed it and has not put it back yet: the UI Scale lines of
    /// the Config.wtf backup from before WoWBoxer's first change, if they differ from now. Null otherwise.
    /// </summary>
    private UiScaleSetting? RestorableUiScale(string exe)
    {
        if (_settings.UiScaleRestored.Contains(ExeKey(exe)) || UiScaleFix.Original(exe) is not { } original) return null;
        var now = UiScaleFix.Read(exe);
        var differs = original.Use != now.Use || (now.Use && Math.Abs(original.Scale - now.Scale) > 0.005);
        return differs ? original : null;
    }

    /// <summary>After WoWBoxer lowers the UI Scale again, the player's own one may be put back again later.</summary>
    private void ForgetUiScaleRestore(string exe)
    {
        if (_settings.UiScaleRestored.Remove(ExeKey(exe))) _settings.Save();
    }

    /// <summary>
    /// The WoWBoxer AddOn fits the bars in every window: put the player's own UI Scale back (only while the install's
    /// clients are closed; WoW rewrites Config.wtf when one closes) and say so once.
    /// </summary>
    private void RestoreUiScale(string exe, string why)
    {
        if (RestorableUiScale(exe) is not { } original) return;
        var running = UiScaleFix.RunningClients(Path.GetDirectoryName(exe)!);
        if (running > 0)
        {
            UiScaleNotice = $"The WoWBoxer AddOn fits the bars in each window. WoWBoxer puts your own UI Scale ({original.Display}) back when all {SquadGameName} clients are closed.";
            NotWritten($"restore-running|{exe}", $"Auto-fit action bar: the WoWBoxer AddOn fits the bars in each window, so WoWBoxer no longer needs its UI Scale ({UiScaleNow.Display}). It puts your own one ({original.Display}) back when all {running} {SquadGameName} client(s) are closed (WoW rewrites Config.wtf when a client closes).");
            return;
        }
        if (UiScaleFix.Restore(exe) is { } error)
        {
            NotWritten($"error|{exe}|{error}", "Auto-fit action bar: " + error, warn: true);
            return;
        }
        _settings.UiScaleRestored.Add(ExeKey(exe));
        _settings.Save();
        _autoFitSaid = "";
        MeasureBars();
        UiScaleNotice = $"Your own UI Scale ({original.Display}) is back: the WoWBoxer AddOn fits the bars in each window.";
        Status.Ok($"Auto-fit action bar: the WoWBoxer AddOn fits the action bars in each window, so your own UI Scale ({original.Display}) is back in {SquadGameName}'s Config.wtf ({why}). WoWBoxer won't lower it while the AddOn does this.");
    }

    private void SaveAccount(int index, string account)
    {
        while (_settings.Accounts.Count <= index) _settings.Accounts.Add("");
        _settings.Accounts[index] = account.Trim();
        _settings.Save();
        ApplyAddonToRows();
        UpdatePartyWindows();
        OnPropertyChanged(nameof(BarFit));   // another account may have other bars on
        OnPropertyChanged(nameof(LayoutAdvice));
        RaiseSlotProperties();
    }

    private void Identify()
    {
        RefreshWindows();
        if (Windows.Count == 0)
        {
            Status.Warn("No World of Warcraft windows found.");
            return;
        }
        var labels = Windows.Select(w => (WindowFinder.VisibleRectOf(w.Window.Handle), w.Slot.ToString(), IdentifyCaption(w.Slot - 1))).ToList();
        _dialogs.ShowIdentify(labels);
        Status.Info("Showing the number and character on each WoW window. Drag the rows to change who goes where.");
    }

    private SquadPlan? Plan()
    {
        RefreshMonitors();   // first: a changed work area may rebuild the layout
        if (Placed is not { } placed) return null;
        var plan = _lastPlan = new SquadPlan(placed, Monitors, RenameWindows && placed.Slots.Any(s => s.Name is { Length: > 0 })) { NoOnTop = _onTopReleased, TitleFor = TitleFor };
        if (!_paused) plan.SyncTopology(Status, Windows.Select(w => InstallOf(w.Window)));   // the Team Screen's monitor data (files only)
        return plan;
    }

    /// <summary>The last plan made (for messages from other threads).</summary>
    private volatile SquadPlan? _lastPlan;

    /// <summary>The open squad windows with their slot index (slots without a window are left out).</summary>
    private List<(WindowInfo Window, int Slot)> Placements() =>
        Windows.Where(w => WindowFinder.StillOwnedBy(w.Window)).Select(w => (w.Window, w.Slot - 1)).ToList();

    /// <summary>"Re-arrange": snaps every open squad window back into its slot.</summary>
    private async Task ArrangeAsync()
    {
        ResetSwap(quiet: true);   // Re-arrange = every client back in its home slot
        _guard?.Resume();
        ResumeOnTop();
        if (Plan() is not { } plan) return;
        RefreshWindows();
        var placements = Placements();
        Busy = true;
        try
        {
            Status.Title($"Re-arrange: \"{plan.Profile.Name}\"");
            await Task.Run(() => Arranger.ArrangeAsync(plan, placements, Status));
        }
        finally
        {
            Busy = false;
            RefreshWindows();
        }
    }

    /// <summary>
    /// Makes "always on top" of the open windows match their slots right away (set and cleared, no move). Runs at start,
    /// after every edit and after reordering.
    /// </summary>
    private void ApplyOnTop()
    {
        if (Current is null) return;
        if (_guard is not null)
        {
            _guard.Reassert(ours: true);   // through the guard, so it does not mistake our own change for someone else's
            return;
        }
        foreach (var (h, z) in WantedZOrder()) WindowPlacer.ApplyZOrder(h, z);
    }

    /// <summary>After an edit, move the open WoW windows to the new layout (debounced, quiet). Not while paused.</summary>
    private void ScheduleLive()
    {
        if (!_loaded || _paused || Busy) return;
        _live?.Cancel();
        _live = new CancellationTokenSource();
        _ = LiveAsync(_live.Token);
    }

    private async Task LiveAsync(CancellationToken cancel)
    {
        try
        {
            await Task.Delay(350, cancel);
            if (Windows.Count == 0 || Plan() is not { } plan) return;
            // a window the user maximised stays as it is when its own slot did not change
            var placements = Placements().Where(p => p.Slot >= plan.Slots.Count || !_keeper.LeavesMaximized(p.Window.Handle, plan.Slots[p.Slot].Rect)).ToList();
            if (placements.Count == 0) return;
            await _liveLock.WaitAsync(cancel);
            try
            {
                var quiet = new QuietSink(Status);
                var ok = await Task.Run(() => Arranger.ArrangeAsync(plan, placements, quiet, cancel), cancel);
                // a layout hotkey already wrote its one line ("Layout: Overlays (Ctrl+Alt+Shift+F2)")
                if (ok && !TakeQuietMove()) Status.Ok($"Moved {placements.Count} WoW window(s) to \"{plan.Profile.Name}\".");
                RefreshWindows();
            }
            finally
            {
                _liveLock.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // a newer edit replaced this one
        }
        catch (Exception e)
        {
            Status.Report(StatusLevel.Error, $"Moving the windows failed: {e.Message}");
        }
    }

    /// <summary>Only warnings and errors get through (live moves would otherwise flood the activity list).</summary>
    private sealed class QuietSink(IStatusSink inner) : IStatusSink
    {
        public void Report(StatusLevel level, string message)
        {
            if (level is StatusLevel.Warn or StatusLevel.Error or StatusLevel.Detail) inner.Report(level, message);
        }
    }

    /// <summary>Desktop shortcut ("--start NAME"): that layout, and the missing clients' login screens.</summary>
    public void StartLayout(string name)
    {
        if (!SelectProfile(name)) return;
        Paused = false;   // a layout shortcut means: start
        RefreshWindows();
        if (Missing > 0) OpenClients();
        else _ = ArrangeAsync();
    }

    private void RestoreFrames()
    {
        var open = Windows.Select(w => w.Window).Where(WindowFinder.StillOwnedBy).ToList();
        foreach (var w in open) WindowPlacer.RestoreFrame(w.Handle);
        Status.Info($"Gave {open.Count} WoW window(s) their title bars back.");
    }

    /// <summary>
    /// Applies or restores window frames on mapped WoW windows right away (even while paused).
    /// Later Start / Re-arrange keep using Profile.Options.Borderless.
    /// </summary>
    private void ApplyBorderlessChrome()
    {
        if (Current is null || Plan() is not { } plan) return;
        RefreshWindows();
        var placements = Placements();
        if (placements.Count == 0) return;
        foreach (var (window, slot) in placements)
            plan.Place(window.Handle, slot);
        Status.Info(Current.Options.Borderless
            ? $"Removed title bars on {placements.Count} WoW window(s)."
            : $"Restored title bars on {placements.Count} WoW window(s).");
    }

    /// <summary>Writes the Diagnose report (the same as "wbx diagnose") to the logs folder.</summary>
    private async Task DiagnoseAsync()
    {
        if (Plan() is not { } plan) return;
        RefreshWindows();
        var path = Path.Combine(StatusLog.LogFolder, $"diagnose-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        var report = new ReportSink();
        Busy = true;
        try
        {
            Status.Title("Diagnose: writing a report and trying one placement per window …");
            var windows = Windows.Select(w => w.Window).ToList();
            await Task.Run(() => Diagnostics.RunAsync(plan, windows, report, $"WoWBoxer {Version}", "per-monitor aware"));
            report.Report(StatusLevel.Title, "Health check (Help tab)");
            report.Report(StatusLevel.Info, SafeHealthText());
            Directory.CreateDirectory(StatusLog.LogFolder);
            File.WriteAllText(path, report.Text.Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase));
            Status.Ok($"Diagnose report saved: {path}");
            Open(StatusLog.LogFolder);
        }
        finally
        {
            Busy = false;
            RefreshWindows();
        }
    }

    private sealed class ReportSink : IStatusSink
    {
        private readonly System.Text.StringBuilder _text = new();

        public string Text
        {
            get
            {
                lock (_text) return _text.ToString();
            }
        }

        public void Report(StatusLevel level, string message)
        {
            lock (_text) _text.AppendLine((level == StatusLevel.Title ? Environment.NewLine : "") + message);
        }
    }

    // =====================================================================================
    // Report a problem (Discord only; the user sees and pastes everything – nothing is sent)
    // =====================================================================================

    /// <summary>What must not be in a report: the Windows user folder and name, WoW account and character names.</summary>
    public ProblemReport.Secrets ReportSecrets() => new(
        [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)],
        [Environment.UserName],
        [.. WowAccounts.Select(a => a.Name), .. _settings.Accounts.Where(a => a.Length > 0)],
        [.. WowAccounts.SelectMany(a => a.Characters.Select(c => c.Name)), .. Current?.Slots.Select(s => s.Name ?? "") ?? [], .. Party.Select(p => p.Name),
         .. _bridge.Values.SelectMany(b => b.Characters.Select(c => c.Name))]);

    /// <summary>The short report: version, Windows, layout, monitors, windows, action bar, hover, the last 50 log lines – redacted.</summary>
    public string BuildReport()
    {
        RefreshWindows();
        var hover = HoverActivation.Read();
        var items = new List<(string, string)>
        {
            ("App", $"WoWBoxer {Version} · {(_paused ? "stopped" : "placing windows")}"),
            ("Windows", $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription} · {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} · admin: {ProcessInfo.CurrentElevation()}"),
            ("Layout", Current is null ? "none"
                : $"{(Current.Preset is { } p ? Presets.DisplayName(p) : "custom")} · {Current.Clients} clients · {ChosenScreens.Count} of {Monitors.Count} monitor(s)"
                  + $"{(HasSplit ? " · " + SplitText.ToLowerInvariant() : "")}{(Current.Options.Borderless ? " · borderless" : "")}{(Current.Options.UseTaskbarArea ? " · covers taskbar" : "")}"),
            ("Monitors", string.Join(" · ", Monitors.Select(m =>
                $"{m.Bounds.Width}×{m.Bounds.Height} {m.ScalePercent} %{(m.IsPrimary ? " primary" : "")}{(ChosenScreens.Any(c => c.Index == m.Index) ? " (used)" : "")}"))),
            ("Game", $"{SquadGameName} · {Windows.Count} window(s){(IgnoredText.Length > 0 ? " · " + IgnoredText : "")}{(ExtraText.Length > 0 ? " · " + ExtraText : "")}"),
            ("Slots", string.Join(" · ", Party.Select((m, i) => $"{m.Number} {m.StateText.TrimEnd('…', '.')}{(LiveSlots.TryGetValue(i, out var l) ? $" {l.Width}×{l.Height}{(l.Topmost ? " top" : "")}" : "")}"))),
            ("Action bar", $"UI Scale {UiScaleNow.Display} · auto-fit {(_settings.AutoFitActionBar ? "on" : "off")} · {LayoutAdvice}"),
            ("Hover", hover.Describe()),
            ("Taskbar", $"{(Taskbar.AutoHides() ? "hides itself" : "always shown")} · hide while WoWBoxer runs: {(TaskbarHide.Enabled ? "on" : "off")}"),
            ("Health check", HealthSummaryLine()),
        };
        var report = ProblemReport.Lines(items) + "Last log lines:\n" + string.Join("\n", LastLogLines(50));
        return ProblemReport.Redact(report, ReportSecrets());
    }

    private static IEnumerable<string> LastLogLines(int count)
    {
        try
        {
            using var stream = new FileStream(StatusLog.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            var lines = new Queue<string>();
            while (reader.ReadLine() is { } line)
            {
                if (line.Length == 0) continue;
                lines.Enqueue(line);
                if (lines.Count > count) lines.Dequeue();
            }
            return lines;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ["(no log yet)"];
        }
    }

    /// <summary>
    /// The full report for "Post in Discord": the (edited) short report, a read-only Diagnose (no window is moved) and
    /// the last 300 log lines, redacted, saved in the logs folder. Returns the file's path.
    /// </summary>
    public string SaveFullReport(string shortReport)
    {
        var diagnose = new ReportSink();
        if (Plan() is { } plan)
            Diagnostics.RunAsync(plan, Windows.Select(w => w.Window).ToList(), diagnose, $"WoWBoxer {Version}", "per-monitor aware", tryPlacement: false)
                .GetAwaiter().GetResult();
        var text = shortReport.TrimEnd() + "\n\n===== Health check =====\n" + SafeHealthText() + "\n===== Diagnose (read-only) =====\n" + diagnose.Text + "\n===== Log (last 300 lines) =====\n" + string.Join("\n", LastLogLines(300));
        var path = Path.Combine(StatusLog.LogFolder, $"wowboxer-report-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        Directory.CreateDirectory(StatusLog.LogFolder);
        File.WriteAllText(path, ProblemReport.Redact(text, ReportSecrets()));
        Status.Info($"Problem report saved: {Path.GetFileName(path)} (in the logs folder).");
        return path;
    }

    /// <summary>The Guide chapter about switching windows (from the hover notice).</summary>
    /// <summary>Settings › Advanced's link: the Guide chapter "Swap windows (advanced)".</summary>
    public ICommand OpenSwapGuideCommand => new RelayCommand(() =>
    {
        Guide.Current = Guide.Chapters.First(c => c.Number == GuideViewModel.SwapChapter);
        SelectedTab = AppTab.Guide;
    });

    public string SwapNote => GuideViewModel.SwapNote;

    private void OpenSoundGuide()
    {
        Guide.Current = Guide.Chapters.First(c => c.Number == GuideViewModel.SoundChapter);
        SelectedTab = AppTab.Guide;
    }

    /// <summary>The squad for "Sound follows the main window": each open client's process and exe, and who sits in the main slot.</summary>
    private SoundSquad SoundSquadNow()
    {
        var clients = new Dictionary<uint, string>();
        var numbers = new Dictionary<uint, int>();
        foreach (var w in Windows)
        {
            if (w.Window.Pid == 0 || w.Window.ExePath.Length == 0) continue;
            clients.TryAdd(w.Window.Pid, w.Window.ExePath);
            numbers.TryAdd(w.Window.Pid, w.Slot);
        }
        var main = Current is null ? -1 : SoundFollower.MainClient(Current, _swapPos);
        var mainPid = main >= 0 ? WindowAt(main)?.Window.Pid : null;
        var exe = Windows.Select(w => w.Window.ExePath).FirstOrDefault(p => p.Length > 0) ?? _settings.GameExe;
        return new SoundSquad(clients, mainPid, numbers, exe);
    }

    private void OpenSwitchingGuide()
    {
        Guide.Current = Guide.Chapters.First(c => c.Number == GuideViewModel.SwitchingChapter);
        SelectedTab = AppTab.Guide;
    }

    private static void Open(string folder)
    {
        Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
    }

    private static void OpenUrl(string? url)
    {
        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }
}
