using System.IO;
using System.Text.Json;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.App;

/// <summary>Small per-user settings in %APPDATA%\WoWBoxer\Layouts\settings.json. Nothing leaves the PC.</summary>
public sealed class AppSettings : ISupportCardSettings
{
    public static string Folder => Demo.On ? Path.Combine(Demo.Root, "roaming") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WoWBoxer", AppFlavor.DataFolder);
    public static string ProfilesFolder => Path.Combine(Folder, "profiles");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public bool FirstRunDone { get; set; }
    public string? LastProfile { get; set; }
    /// <summary>The version that last ran; a newer one shows "What's new" once.</summary>
    public string? LastSeenVersion { get; set; }
    public bool RenameWindows { get; set; } = true;
    /// <summary>Streamer titles "WoWBoxer 2 – Priest" instead of character names (Settings › Windows; off by default).</summary>
    public bool StreamerTitles { get; set; }
    /// <summary>Look for a new version on GitHub at start (installed copies only).</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>"Stable" or "Beta" (Settings › Updates); null = the channel this copy was installed from. Read at each update check.</summary>
    public string? UpdateChannel { get; set; }
    /// <summary>Ids of the experimental features the user switched on (Settings › Experimental). Off unless listed.</summary>
    public List<string> Experimental { get; set; } = [];
    /// <summary>Start placing windows when the app opens. Off: it opens stopped and leaves every window alone until Start.</summary>
    public bool StartPlacingOnOpen { get; set; }
    public bool Animations { get; set; } = true;
    /// <summary>In the tray, look for new clients every 5 s instead of every second (Settings › Advanced; off by default).</summary>
    public bool UseFewerResourcesInTray { get; set; }
    public string LastTab { get; set; } = "Setup";
    public string? BattleNetExe { get; set; }
    /// <summary>The last used WoW client exe (any install); updated from the open clients, found automatically when empty.</summary>
    public string? GameExe { get; set; }
    /// <summary>Set WoW's UI Scale automatically (while the clients are closed) so the whole action bar fits.</summary>
    public bool AutoFitActionBar { get; set; } = true;
    /// <summary>Installs (lower-case exe path) whose own UI Scale WoWBoxer put back because the WoWBoxer AddOn fits the bars; said once.</summary>
    public List<string> UiScaleRestored { get; set; } = [];
    /// <summary>WoW account folder per slot (index = slot - 1). Local only, never part of a shared layout.</summary>
    public List<string> Accounts { get; set; } = [];
    /// <summary>Which running client sat in which slot (process id + start time), so restarting WoWBoxer keeps who sits where.</summary>
    public List<ClientSlotMemory> ClientSlots { get; set; } = [];
    /// <summary>Show each new client's slot - and the WoW account picked for it - on its login screen for a few seconds.</summary>
    public bool ShowSlotOnNewWindows { get; set; } = true;
    /// <summary>The line with the supporters' names at the bottom of the window (Settings › Windows).</summary>
    public bool ShowSupporterThanks { get; set; } = true;

    /// <summary>Clients without a slot (fewer slots than clients): minimised instead of behind the main window.</summary>
    public bool MinimizeNotInUse { get; set; }
    /// <summary>The UI Scale notice on the map that the user closed; it shows again only when its text changes.</summary>
    public string? DismissedUiScaleNotice { get; set; }
    /// <summary>The user's own hover-to-activate values from before the app first changed them; null = the app never changed them.</summary>
    public HoverSettings? HoverOriginal { get; set; }
    /// <summary>Put the original hover-to-activate values back when the app quits (wins over <see cref="TurnHoverOffOnExit"/>).</summary>
    public bool RestoreHoverOnExit { get; set; }
    /// <summary>Turn hover to activate off when the app quits (on by default; the delay and bring-to-front stay).</summary>
    public bool TurnHoverOffOnExit { get; set; } = true;
    /// <summary>The note under the hover switch in Setup; off after its "Do not show again" (Settings › Windows shows it again).</summary>
    public bool ShowHoverNote { get; set; } = true;

    /// <summary>Hide the Windows taskbar while WoWBoxer runs (Settings › Windows; off by default).</summary>
    public bool HideTaskbar { get; set; }
    /// <summary>The user's own taskbar auto-hide state while WoWBoxer has it changed; null = nothing to put back.</summary>
    public bool? TaskbarOriginal { get; set; }

    /// <summary>"Sound follows the main window" (off by default): only the main (or active) client plays, through Windows' volume mixer.</summary>
    public bool SoundFollows { get; set; }
    public SoundFollowMode SoundMode { get; set; } = SoundFollowMode.MainSlot;
    /// <summary>The other clients' level in % of their normal level; 0 = muted.</summary>
    public int SoundFollowerPercent { get; set; } = SoundFollower.DefaultFollowerPercent;
    /// <summary>The level of the client that plays, in % of its normal level; 100 = its own level, 0 = muted.</summary>
    public int SoundMainPercent { get; set; } = SoundFollower.DefaultMainPercent;
    /// <summary>Each client exe's mixer level and mute from before WoWBoxer changed it (lower-case exe path); put back when sound following ends.</summary>
    public Dictionary<string, AudioState> SoundOriginals { get; set; } = [];

    /// <summary>Advanced editing on the "Your screens" map (toolbar, multi-selection).</summary>
    public bool AdvancedEditing { get; set; }
    /// <summary>In Advanced editing: dropping a window on another swaps them (off by default there; always on outside).</summary>
    public bool SwapOnDropAdvanced { get; set; }
    public bool SnapEnabled { get; set; } = true;
    public bool ShowGrid { get; set; }
    public bool LockAspect { get; set; }
    /// <summary>Pixels between windows for Fill row / column and the area fills.</summary>
    public int FillGap { get; set; }
    /// <summary>Area fills: row, column or grid; grid rows / columns (0 = automatic); client-number order; typed areas in %.</summary>
    public TileArrangement FillArrangement { get; set; } = TileArrangement.Grid;
    public int FillRows { get; set; }
    public int FillColumns { get; set; }
    public bool FillByNumber { get; set; }
    public bool FillAreaPercent { get; set; }

    /// <summary>Window swap hotkeys (Settings › Advanced). Off by default; only moves windows, never sends input.</summary>
    public bool SwapHotkeys { get; set; }
    /// <summary>Hotkey text per swap action ("Ctrl+Alt+Shift+Right"); missing = the default, "" = no hotkey.</summary>
    public Dictionary<string, string> SwapKeys { get; set; } = [];
    /// <summary>Which clients next / previous walk through.</summary>
    public SwapCycleScope SwapScope { get; set; } = SwapCycleScope.Party1;
    /// <summary>Custom next/previous order (1-based client numbers, may repeat); null = number order.</summary>
    public List<int>? SwapOrder { get; set; }
    /// <summary>Keep swapped positions after a restart (off: the app starts in the home layout).</summary>
    public bool SwapRemember { get; set; }
    /// <summary>The last placement per layout name (client → slot). Always kept, so swapped windows are recognised after a restart.</summary>
    public Dictionary<string, int[]> SwapPositions { get; set; } = [];

    /// <summary>Layout hotkeys (Settings › Advanced): switch layouts with a global hotkey. Off by default; only moves windows, never sends input.</summary>
    public bool LayoutHotkeys { get; set; }
    /// <summary>Hotkey text per layout action ("Ctrl+Alt+Shift+F2"); missing = the default, "" = no hotkey.</summary>
    public Dictionary<string, string> LayoutKeys { get; set; } = [];
    /// <summary>What Layout N switches to ("preset:overlay", "saved:My squad"); missing = the default, "" = nothing.</summary>
    public Dictionary<int, string> LayoutSlots { get; set; } = [];

    /// <summary>Pick the layout last used with a monitor setup when Windows switches to it (Settings › Windows; off by default).</summary>
    public bool AutoLayoutPerMonitorSetup { get; set; }
    /// <summary>Monitor setup key (MonitorSetup.Key) → layout id ("preset:side", "saved:Desk"), the last one picked with it.</summary>
    public Dictionary<string, string> LayoutByMonitorSetup { get; set; } = [];
    /// <summary>The setups in <see cref="LayoutByMonitorSetup"/>, oldest first (at most 20 are kept).</summary>
    public List<string> MonitorSetupOrder { get; set; } = [];
    /// <summary>A stopped WoWBoxer starts placing when a new WoW client of the squad opens (Settings › Windows; off by default).</summary>
    public bool StartPlacingWhenClientAppears { get; set; }

    /// <summary>Live previews (Experimental): the client numbers to show; empty = every follower.</summary>
    public List<int> PreviewClients { get; set; } = [];
    /// <summary>Where the live previews window was dragged to (null = top right of the primary monitor).</summary>
    public double? PreviewLeft { get; set; }
    public double? PreviewTop { get; set; }

    /// <summary>Settings › Performance: keep WoW's processes out of Windows' Efficiency mode (off by default).</summary>
    public bool KeepWowOutOfEfficiency { get; set; }
    /// <summary>Settings › Performance: the client in the main slot runs at Above normal priority (off by default).</summary>
    public bool MainClientAboveNormal { get; set; }
    /// <summary>Settings › Performance: Windows' graphics preference "High performance" for the WoW exes (off by default; only with 2+ graphics cards).</summary>
    public bool HighPerformanceGpu { get; set; }
    /// <summary>Each WoW exe's graphics preference from before WoWBoxer set it (lower-case path → old value, null = none); put back when it is turned off, on exit and on uninstall.</summary>
    public Dictionary<string, string?> GpuOriginals { get; set; } = [];

    /// <summary>How often the app has opened (the Ko-fi card's re-ask after "I've already supported WoWBoxer"). Local only.</summary>
    public int AppOpenCount { get; set; }
    /// <summary>A squad came up complete at least once; the Ko-fi card never shows before that. Local only.</summary>
    public bool SquadStarted { get; set; }
    /// <summary>When "I've already supported WoWBoxer" was last clicked (card or Settings); null = never.</summary>
    public DateTime? SupporterAckAt { get; set; }
    /// <summary><see cref="AppOpenCount"/> when it was clicked.</summary>
    public int SupporterAckAtOpen { get; set; }
    /// <summary>The card stays away this many days after it, or <see cref="SupporterHideOpens"/> further starts, whichever comes first.</summary>
    public int SupporterHideDays { get; set; } = SupportCard.DefaultHideDays;
    public int SupporterHideOpens { get; set; } = SupportCard.DefaultHideOpens;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // settings are a convenience; never crash over them
        }
    }
}

/// <summary>A running client and its slot: the same process (id + start time) gets the same slot after a WoWBoxer restart.</summary>
public sealed class ClientSlotMemory
{
    public uint Pid { get; set; }
    public long StartedTicks { get; set; }
    public int Slot { get; set; }
    public string Layout { get; set; } = "";
}
