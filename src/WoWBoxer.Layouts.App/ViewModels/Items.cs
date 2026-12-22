using System.Windows.Input;
using System.Windows.Media;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

public enum AppTab { Setup, Guide, Settings, Help, About }

/// <summary>A saved layout in the "Saved layouts" list.</summary>
public sealed class ProfileItem(StoredProfile stored) : ObservableObject
{
    public string Path { get; set; } = stored.Path;
    public LayoutProfile Profile { get; set; } = stored.Profile;
    public string Name => Profile.Name;
    public string Summary => $"{Profile.Clients} clients · {(Profile.Preset is { } p ? Presets.DisplayName(p) : "custom")}"
        + (Profile.Screens is { Count: > 1 } s ? $" · {s.Count} monitors" : "");

    public void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Summary));
    }

    public override string ToString() => Name;
}

/// <summary>One of the layout cards on the Setup tab, with a live mini preview for the current clients and monitors.</summary>
public sealed class LayoutCard(PresetKind kind, string title, string blurb) : ObservableObject
{
    private LayoutProfile? _preview;
    private bool _isSelected;
    private IReadOnlyList<MonitorInfo> _monitors = [], _screens = [];

    public PresetKind Kind { get; } = kind;
    public string Title { get; } = title;
    public string Blurb { get; } = blurb;
    /// <summary>A click on the card: use this layout.</summary>
    public System.Windows.Input.ICommand? Apply { get; init; }
    public LayoutProfile? Preview { get => _preview; set => Set(ref _preview, value); }
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    /// <summary>For the preview: every monitor, and the chosen ones it is drawn on.</summary>
    public IReadOnlyList<MonitorInfo> Monitors { get => _monitors; set => Set(ref _monitors, value); }
    public IReadOnlyList<MonitorInfo> Screens { get => _screens; set => Set(ref _screens, value); }

    public override string ToString() => Title;
}

/// <summary>A monitor choice: "2 monitors" with which ones ("Primary + right · 2560×1440 + 1920×1080").</summary>
public sealed record MonitorChoice(IReadOnlyList<MonitorInfo> Screens, string Title, string Detail)
{
    public override string ToString() => Title;
}

/// <summary>A slot's window: none yet (Awaiting), being placed (first 30 s), in its slot (Connected), or moved out of it.</summary>
public enum PartyState { Awaiting, Placing, Connected, Moved, Maximized }

/// <summary>
/// One slot of the squad ("Your squad" panel on Setup): the character (name, class – set by hand, never guessed), the WoW account
/// it plays on (picked from the WTF folders), the window currently in that slot and its status.
/// </summary>
public sealed class PartyMember : ObservableObject
{
    private PartyState _state;
    private string _account = "";
    private string _name = "";
    private WowClass _class = WowClasses.Automatic;
    private string _window = "No window yet";
    private bool _dropTarget;

    public int Number { get; init; }
    /// <summary>Name for UI Automation and screen readers: "Window 2".</summary>
    public string AutomationName => $"Window {Number}";
    public int Index => Number - 1;
    public string Role { get; init; } = "";
    /// <summary>"Party 1" / "Party 2" when there are more than 5 clients (rows are grouped by it); "" otherwise.</summary>
    public string PartyName { get; init; } = "";
    /// <summary>1, 2 … within its party (0 for a main).</summary>
    public int FollowerNumber { get; init; }
    public IReadOnlyList<WowClass> Classes { get; } = [WowClasses.Automatic, .. WowClasses.All];
    public IReadOnlyList<string> Accounts { get; init; } = [];
    /// <summary>Last characters per WoW account (from WTF folder times): a hint, never a fact.</summary>
    public IReadOnlyDictionary<string, WtfCharacter?> LastPlayed { get; init; } = new Dictionary<string, WtfCharacter?>();
    public Action<int, string>? NameChanged { get; init; }
    public Action<int, WowClass>? ClassChanged { get; init; }
    public Action<int, string>? AccountChanged { get; init; }
    public ICommand? Identify { get; init; }
    /// <summary>Opens or closes this row's details (class, WoW account, always on top, size).</summary>
    public ICommand? ToggleDetails { get; init; }

    private bool _expanded;

    public bool IsExpanded { get => _expanded; set => Set(ref _expanded, value); }
    public ICommand UseHint => new RelayCommand(() => { if (Hint is { } h) Name = h.Name; }, () => Hint is not null && Hint.Name != Name);

    /// <summary>Character name typed by the user ("" = not set).</summary>
    public string Name
    {
        get => _name;
        set
        {
            value = value.Trim();
            if (!Set(ref _name, value)) return;
            OnPropertyChanged(nameof(NameText));
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(EffectiveName));
            OnPropertyChanged(nameof(Placeholder));
            OnPropertyChanged(nameof(PlaceholderFromAddon));
            OnPropertyChanged(nameof(AddonText));
            NameChanged?.Invoke(Index, value);
        }
    }

    public WowClass Class
    {
        get => _class;
        set
        {
            value ??= WowClasses.Automatic;
            if (!Set(ref _class, value)) return;
            OnPropertyChanged(nameof(ClassBrush));
            OnPropertyChanged(nameof(EffectiveClass));
            OnPropertyChanged(nameof(Title));
            ClassChanged?.Invoke(Index, value);
        }
    }

    /// <summary>The colour of <see cref="EffectiveClass"/>, else neutral.</summary>
    public Brush ClassBrush => (EffectiveClass ?? WowClasses.Automatic).Brush;
    public string Title => EffectiveName.Length > 0 ? EffectiveName : Role == "Main" ? "Main" : $"Follower {FollowerNumber}";

    // ---------- from the WoWBoxer AddOn (read-only; a name or class typed by hand wins, until the window's mark says who plays) ----------

    private SquadRow _row = new("", null, false, "");
    private BridgeCharacter? _addon => _row.Character;
    private bool _notMatched => _row.NotMatched;
    private string _otherAccount => _row.OtherAccount;

    /// <summary>The character the WoWBoxer AddOn saw last on this slot's WoW account (null = none).</summary>
    public BridgeCharacter? Addon => _addon;

    /// <summary>The character the window really plays (its mark), else the name typed by hand, else the AddOn's.</summary>
    public string EffectiveName => _row.NameOr(_name);

    /// <summary>The window's mark names the character: the typed name is kept but not shown.</summary>
    private bool NameIsMarked => _row is { Marked: true, Character.Name.Length: > 0 };

    /// <summary>The name box: what was typed, empty while the window's mark names the character (the placeholder shows it).</summary>
    public string NameText
    {
        get => NameIsMarked ? "" : _name;
        set
        {
            if (!NameIsMarked || !string.IsNullOrWhiteSpace(value)) Name = value;
            OnPropertyChanged();
        }
    }

    /// <summary>The class of the window's mark (null = no mark).</summary>
    public WowClass? MarkedClass => _row.Marked ? WowClasses.FromToken(_addon?.Class) : null;

    /// <summary>"Ann · Priest", else "Main" / "Follower 1" (Identify).</summary>
    public string NameAndClass => EffectiveName.Length > 0 || EffectiveClass is not null ? SlotLabel.Text(EffectiveName, EffectiveClass?.Name) : Title;

    /// <summary>The class of the window's mark, else the one picked by hand, else the AddOn's (null = unknown).</summary>
    public WowClass? EffectiveClass => WowClasses.FromToken(_row.ClassOr(_class == WowClasses.Automatic ? null : _class.Id));

    /// <summary>The empty name box shows this: the AddOn's character with its level, else "Main" / "Follower 1".</summary>
    public string Placeholder => _name.Length > 0 && !NameIsMarked ? Title
        : _addon is { } a ? (a.Level is { } l ? $"{Title}  ·  {l}" : Title)
        : _notMatched ? $"{Title}  ·  not matched" : Title;

    /// <summary>The placeholder is a real name from the AddOn (drawn in the class colour, not faint).</summary>
    public bool PlaceholderFromAddon => (_name.Length == 0 || NameIsMarked) && _addon is not null;

    /// <summary>The line under the row's account: where its name comes from, why it has none, or that the pick looks wrong.</summary>
    public string AddonText => _otherAccount.Length > 0 && _row.Marked
        ? $"You picked {_account} here, but this window runs {_otherAccount}, so its name, class and level are shown. Your pick is kept for the next login – change it above if it is wrong."
        : NameIsMarked && _name.Length > 0 && !string.Equals(_name, EffectiveName, StringComparison.OrdinalIgnoreCase)
        ? $"This window plays {EffectiveName}. The name you set here ({_name}) is kept and shows when the window's character is not known."
        : _otherAccount.Length > 0
        ? $"You picked {_account} here, but this window runs {_otherAccount}. Your pick is kept – change it above if it is wrong."
        : _name.Length > 0 ? ""
        : _notMatched ? "Not matched: WoWBoxer does not know yet which character this window plays. Type /reload in this window, or pick its WoW account above."
        : FromAddonText;

    private string FromAddonText => _addon is { } a
        ? $"From the WoWBoxer AddOn: {a.Name}{(a.Realm.Length > 0 ? $" – {a.Realm}" : "")}{(a.Level is { } l ? $", level {l}" : "")}{(WowClasses.FromToken(a.Class) is { } c ? $" {c.Name}" : "")}.{(_row.Marked ? "" : " A name or class you set here wins.")}"
        : "";

    /// <summary>Sets what is known about the character in this row's window.</summary>
    public void SetAddon(SquadRow row)
    {
        if (_row == row) return;
        _row = row;
        foreach (var p in new[] { nameof(Addon), nameof(NameText), nameof(EffectiveName), nameof(EffectiveClass), nameof(Placeholder), nameof(PlaceholderFromAddon), nameof(AddonText), nameof(ClassBrush), nameof(Title) })
            OnPropertyChanged(p);
    }

    /// <summary>The WoW account folder this slot plays on (local setting, never in shared layouts).</summary>
    public string Account
    {
        get => _account;
        set
        {
            value ??= "";
            if (!Set(ref _account, value)) return;
            OnPropertyChanged(nameof(Hint));
            OnPropertyChanged(nameof(HintText));
            AccountChanged?.Invoke(Index, value);
        }
    }

    public WtfCharacter? Hint => _account.Length > 0 && LastPlayed.TryGetValue(_account, out var c) ? c : null;
    public string HintText => Hint is { } h ? $"Last played here: {h.Display}" : _account.Length > 0 ? "No characters found for this account" : "Pick the WoW account for hints";

    public string Window { get => _window; set => Set(ref _window, value); }

    private bool _onTop;
    private bool? _topNow;
    private bool _inMainSlot;
    private string _swapSlot = "";
    private string _combatRole = "";

    /// <summary>Window swap: this client sits in a main slot now (it was swapped there).</summary>
    public bool InMainSlot { get => _inMainSlot; set => Set(ref _inMainSlot, value); }

    /// <summary>Window swap: "in slot 1" while the client is out of its home slot, else "".</summary>
    public string SwapSlot { get => _swapSlot; set => Set(ref _swapSlot, value); }

    /// <summary>Choices for the optional role: "" (none), Tank, Healer, Damage.</summary>
    public IReadOnlyList<string> CombatRoles { get; } = ["", "Tank", "Healer", "Damage"];
    public Action<int, string>? CombatRoleChanged { get; init; }

    /// <summary>Optional role in the group (Tank / Healer / Damage), used for ready-made window-swap orders.</summary>
    public string CombatRole
    {
        get => _combatRole;
        set
        {
            if (Set(ref _combatRole, value ?? "")) CombatRoleChanged?.Invoke(Index, _combatRole);
        }
    }

    /// <summary>Sets the role without reporting it back (loading the row).</summary>
    public void LoadCombatRole(string role) => Set(ref _combatRole, role, nameof(CombatRole));

    /// <summary>The slot wants "always on top".</summary>
    public bool OnTop
    {
        get => _onTop;
        set
        {
            if (Set(ref _onTop, value)) RaisePin();
        }
    }

    /// <summary>Whether Windows really has this slot's window on top (null = no window open).</summary>
    public bool? TopNow
    {
        get => _topNow;
        set
        {
            if (Set(ref _topNow, value)) RaisePin();
        }
    }

    /// <summary>Pin shown on the row: the slot is "on top", or its window is (when it should not be).</summary>
    public bool ShowPin => _onTop || _topNow == true;

    /// <summary>Gold = on top as wanted; red = differs from the layout (the guard puts it right within a moment).</summary>
    public Brush PinBrush => _topNow is null || _topNow == _onTop ? (Brush)System.Windows.Application.Current.FindResource("GoldHiBrush") : (Brush)System.Windows.Application.Current.FindResource("NoBrush");

    public string PinText => !_onTop ? "Not on top, but Windows has it on top" : _topNow switch
    {
        true => "Always on top – the window is on top",
        false => "Always on top – the window is not on top yet",
        _ => "Always on top (no window open)",
    };

    private void RaisePin()
    {
        OnPropertyChanged(nameof(ShowPin));
        OnPropertyChanged(nameof(PinBrush));
        OnPropertyChanged(nameof(PinText));
    }

    /// <summary>True while a row is dragged over this one (drop highlight).</summary>
    public bool IsDropTarget { get => _dropTarget; set => Set(ref _dropTarget, value); }

    public PartyState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            OnPropertyChanged(nameof(StateText));
            OnPropertyChanged(nameof(StateTip));
        }
    }

    public string StateText => State switch
    {
        PartyState.Connected => "Connected",
        PartyState.Placing => "Placing…",
        PartyState.Moved => "Moved",
        PartyState.Maximized => "Maximised",
        _ => "Awaiting…",
    };

    public string StateTip => State switch
    {
        PartyState.Connected => "The window is open and in its slot",
        PartyState.Placing => "A new window: it is put into its slot while WoW loads",
        PartyState.Moved => "The window left its slot – Re-arrange puts it back",
        PartyState.Maximized => "You maximised this window: WoWBoxer leaves it alone. Restore it and it goes back to its slot",
        _ => "No WoW window in this slot yet – it is placed as soon as one opens",
    };

    /// <summary>Sets values from the layout without calling back (no save loop).</summary>
    public void Load(string name, WowClass cls, string account)
    {
        _name = name;
        _class = cls;
        _account = account;
        foreach (var p in new[] { nameof(Name), nameof(NameText), nameof(Class), nameof(ClassBrush), nameof(Title), nameof(Account), nameof(Hint), nameof(HintText), nameof(EffectiveName), nameof(EffectiveClass), nameof(Placeholder), nameof(PlaceholderFromAddon), nameof(AddonText) }) OnPropertyChanged(p);
    }
}

/// <summary>An open WoW window of the squad and the slot it sits in (1-based; slots may have no window).</summary>
public sealed class GameWindowItem(WindowInfo window) : ObservableObject
{
    private int _slot;
    public WindowInfo Window { get; } = window;
    public int Slot { get => _slot; set => Set(ref _slot, value); }
    public string Process => $"{Window.ProcessName}.exe";
    public string Detail => $"pid {Window.Pid} · {WindowFinder.VisibleRectOf(Window.Handle)}";
}

public sealed record AspectChoice(double Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A client without a slot (fewer slots than clients), greyed in Your squad with its number.</summary>
public sealed record NotInUseItem(int Number, string Text, string Tip);
