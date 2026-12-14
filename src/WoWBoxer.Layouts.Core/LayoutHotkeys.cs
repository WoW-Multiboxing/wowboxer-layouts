namespace WoWBoxer.Layouts.Core;

/// <summary>
/// The layout-hotkey actions (Settings › Advanced › Layout hotkeys, off by default; owner's decision 2026-12-08): switch
/// to another layout with a global hotkey, exactly as picking it in the app does. Like the swap hotkeys they only move
/// and resize windows – nothing is sent to the game, no window is activated.
/// </summary>
public static class LayoutActions
{
    public const string Next = "layout:next";
    public const string Previous = "layout:previous";
    public const int MaxSlots = 10;
    public static string Slot(int n) => $"layout:{n}";

    /// <summary>Every action in the order the hotkey editor lists them.</summary>
    public static IReadOnlyList<string> All { get; } = [Next, Previous, .. Enumerable.Range(1, MaxSlots).Select(Slot)];

    public static string Describe(string action) => action switch
    {
        Next => "Next layout",
        Previous => "Previous layout",
        _ when SlotNumber(action) is { } n => $"Layout {n}",
        _ => action,
    };

    /// <summary>1–10 for "layout:N", else null.</summary>
    public static int? SlotNumber(string action) =>
        action.StartsWith("layout:", StringComparison.Ordinal) && int.TryParse(action.AsSpan(7), out var n) && n is >= 1 and <= MaxSlots ? n : null;

    public static bool IsLayoutAction(string action) => action.StartsWith("layout:", StringComparison.Ordinal);
}

/// <summary>
/// What a Layout N slot switches to: one of the presets (the layout cards: the current layout becomes that preset, as a
/// click on its card does) or one of the user's saved layouts (selected as in the layout list). Stored as text:
/// "preset:overlay" or "saved:My squad".
/// </summary>
public sealed record LayoutTarget(PresetKind? Preset, string? Saved)
{
    public static LayoutTarget OfPreset(PresetKind kind) => new(kind, null);
    public static LayoutTarget OfSaved(string name) => new(null, name);

    /// <summary>The presets a slot can pick, in the order of the layout cards.</summary>
    public static IReadOnlyList<PresetKind> PresetChoices { get; } = [PresetKind.Side, PresetKind.Overlay, PresetKind.Grid, PresetKind.Custom];

    public string Id => Preset is { } k ? "preset:" + k.ToString().ToLowerInvariant() : "saved:" + Saved;

    /// <summary>The name in the status line ("Overlays", "My squad").</summary>
    public string Name => Preset is { } k ? Presets.DisplayName(k) : Saved ?? "";

    public override string ToString() => Id;

    public static LayoutTarget? Parse(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        if (id.StartsWith("saved:", StringComparison.Ordinal)) return id.Length > 6 ? OfSaved(id[6..]) : null;
        if (id.StartsWith("preset:", StringComparison.Ordinal))
        {
            var kind = PresetChoices.FirstOrDefault(k => k.ToString().Equals(id[7..], StringComparison.OrdinalIgnoreCase), (PresetKind)(-1));
            return (int)kind >= 0 ? OfPreset(kind) : null;
        }
        return null;
    }

    /// <summary>Is this what is chosen now? <paramref name="selectedSaved"/>: the name of the selected saved layout.</summary>
    public bool Matches(LayoutProfile? current, string? selectedSaved) =>
        Preset is { } k ? current?.Preset == k || (k == PresetKind.Side && current?.Preset == PresetKind.Dual)
            : string.Equals(Saved, selectedSaved, StringComparison.OrdinalIgnoreCase);
}

public static class LayoutHotkeys
{
    private const HotkeyModifiers Cas = HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift;

    /// <summary>The recommended defaults: Ctrl+Alt+Shift with Up / Down and F1 … F10 (none of them used by Windows, WoW or the swap hotkeys).</summary>
    public static IReadOnlyDictionary<string, Hotkey> Defaults { get; } = BuildDefaults();

    private static Dictionary<string, Hotkey> BuildDefaults()
    {
        var d = new Dictionary<string, Hotkey>
        {
            [LayoutActions.Next] = new(Cas, Hotkeys.VkUp),
            [LayoutActions.Previous] = new(Cas, Hotkeys.VkDown),
        };
        for (var n = 1; n <= LayoutActions.MaxSlots; n++) d[LayoutActions.Slot(n)] = new(Cas, Hotkeys.VkF1 + n - 1);
        return d;
    }

    /// <summary>The slots filled out of the box: 1 Main + side, 2 Overlays, 3 Grid; 4–10 empty until the user picks one.</summary>
    public static IReadOnlyDictionary<int, LayoutTarget> DefaultSlots { get; } = new Dictionary<int, LayoutTarget>
    {
        [1] = LayoutTarget.OfPreset(PresetKind.Side),
        [2] = LayoutTarget.OfPreset(PresetKind.Overlay),
        [3] = LayoutTarget.OfPreset(PresetKind.Grid),
    };

    /// <summary>The hotkeys in effect: the user's text per action (missing = the default, empty = cleared).</summary>
    public static IReadOnlyDictionary<string, Hotkey> Effective(IReadOnlyDictionary<string, string>? user) => Hotkeys.Effective(user, LayoutActions.All, Defaults);

    /// <summary>Layout actions whose combination is used twice among the layout hotkeys: action → the earlier action.</summary>
    public static IReadOnlyDictionary<string, string> Duplicates(IReadOnlyDictionary<string, Hotkey> keys) => Hotkeys.Duplicates(keys, LayoutActions.All);

    /// <summary>Hotkeys of one set that use a combination of the other set: action → the other set's action.</summary>
    public static IReadOnlyDictionary<string, string> ClashesWith(IReadOnlyDictionary<string, Hotkey> keys, IReadOnlyDictionary<string, Hotkey> other)
    {
        var byKey = new Dictionary<Hotkey, string>();
        foreach (var (action, key) in other) byKey.TryAdd(key, action);
        return keys.Where(kv => byKey.ContainsKey(kv.Value)).ToDictionary(kv => kv.Key, kv => byKey[kv.Value]);
    }

    /// <summary>The target per slot: the user's id per slot (missing = the default, "" = empty). Unreadable ids count as empty.</summary>
    public static IReadOnlyDictionary<int, LayoutTarget> Slots(IReadOnlyDictionary<int, string>? user)
    {
        var result = new Dictionary<int, LayoutTarget>();
        for (var n = 1; n <= LayoutActions.MaxSlots; n++)
        {
            if (user is not null && user.TryGetValue(n, out var id))
            {
                if (LayoutTarget.Parse(id) is { } t) result[n] = t;
            }
            else if (DefaultSlots.TryGetValue(n, out var d)) result[n] = d;
        }
        return result;
    }

    /// <summary>
    /// The slots Next / Previous go through, in slot order: those with a target that can be used (a saved layout that no
    /// longer exists is skipped).
    /// </summary>
    public static IReadOnlyList<int> Cycle(IReadOnlyDictionary<int, LayoutTarget> slots, Func<LayoutTarget, bool> usable) =>
        slots.Where(kv => usable(kv.Value)).Select(kv => kv.Key).Order().ToList();

    /// <summary>
    /// The slot Next / Previous goes to. <paramref name="current"/>: the slot that is chosen now (the last one switched to
    /// while it still matches, else the first that matches; 0 = none matches – Next then starts at the first slot,
    /// Previous at the last). Wraps around. 0 when the cycle is empty.
    /// </summary>
    public static int Step(IReadOnlyList<int> cycle, int current, bool forward)
    {
        if (cycle.Count == 0) return 0;
        var i = cycle.ToList().IndexOf(current);
        if (i < 0) return forward ? cycle[0] : cycle[^1];
        return cycle[(i + (forward ? 1 : cycle.Count - 1)) % cycle.Count];
    }

    /// <summary>
    /// Which slot is chosen now: <paramref name="last"/> (the slot the last switch went to) while its target still
    /// matches, else the first slot whose target matches; 0 = none.
    /// </summary>
    public static int CurrentSlot(IReadOnlyDictionary<int, LayoutTarget> slots, int last, Func<LayoutTarget, bool> matches)
    {
        if (last > 0 && slots.TryGetValue(last, out var t) && matches(t)) return last;
        return slots.Where(kv => matches(kv.Value)).Select(kv => kv.Key).Order().FirstOrDefault();
    }

    /// <summary>The slots after a saved layout was renamed (or deleted: <paramref name="newName"/> null leaves the slot empty).</summary>
    public static Dictionary<int, string> Renamed(IReadOnlyDictionary<int, string>? user, string oldName, string? newName)
    {
        var result = user is null ? [] : new Dictionary<int, string>(user);
        foreach (var (n, id) in result.ToList())
            if (LayoutTarget.Parse(id) is { Saved: { } s } && string.Equals(s, oldName, StringComparison.OrdinalIgnoreCase))
                result[n] = newName is null ? "" : LayoutTarget.OfSaved(newName).Id;
        return result;
    }

    /// <summary>
    /// A preset picked by a hotkey or by its card: the current layout becomes that preset, keeping each slot's character
    /// (name, class, role) – the one rule for both, so both give the same placement.
    /// </summary>
    public static IReadOnlyList<LayoutSlot> KeepSquad(LayoutProfile current, LayoutProfile preset) =>
        preset.Slots.Select((s, i) => i < current.Slots.Count ? s with { Name = current.Slots[i].Name, Class = current.Slots[i].Class, CombatRole = current.Slots[i].CombatRole } : s).ToList();
}
