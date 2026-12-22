using System.Globalization;

namespace WoWBoxer.Layouts.Core;

/// <summary>A character the WoWBoxer AddOn saw on one WoW account (from its SavedVariables; read-only).</summary>
/// <param name="Class">The class file token, upper case ("PALADIN"); null when not written.</param>
/// <param name="Slot">The character's place in the WoWBoxer squad (1 = main), when the AddOn knows it.</param>
/// <param name="SeenAt">Unix seconds of the AddOn's last write about it (0 = unknown).</param>
public sealed record BridgeCharacter(string Name, string Realm, string? Class, int? Level, string? Faction, int? Slot, long SeenAt)
{
    public string Key => $"{Name}-{Realm}";
}

/// <summary>What the AddOn says about one account: the character logged in last, and every character it lists.</summary>
public sealed record BridgeAccount(BridgeCharacter? Last, IReadOnlyList<BridgeCharacter> Characters, long SavedAt)
{
    /// <summary>The account's number in the AddOn's window mark (<see cref="WindowMark"/>); null before the AddOn saved one.</summary>
    public uint? WindowId { get; init; }
    /// <summary>The window mark's character hash → full name ("Ann-Fox" on Forever).</summary>
    public IReadOnlyDictionary<int, string> WindowNames { get; init; } = new Dictionary<int, string>();
}

/// <summary>
/// Names, classes and levels from the WoWBoxer AddOn (wowboxer-addon <c>docs/bridge.md</c>): the account's
/// <c>WTF\Account\&lt;ACCOUNT&gt;\SavedVariables\WoWBoxer.lua</c>, variable <c>WoWBoxerDB.bridge</c>. Reads both shapes:
/// <list type="bullet">
/// <item>version 1 since AddOn 0.9: <c>{version, character, realm, class, level, loggedInAt, savedAt}</c> (+ optional <c>slot</c>);</item>
/// <item>the QoL contract (2026-12-20): <c>{v = 1, updated, chars = {["Name-Realm"] = {name, realm, class, level, faction, slot, lastSeen}}, last = "Name-Realm"}</c>.</item>
/// </list>
/// WoW writes the file only at logout and /reload, so this is the state from then – stale or missing data is normal.
/// </summary>
public static class BridgeCharacters
{
    public const string FileName = "WoWBoxer.lua";

    /// <summary>The account's SavedVariables file in an install folder.</summary>
    public static string PathFor(string installFolder, string account) =>
        Path.Combine(installFolder, "WTF", "Account", account, "SavedVariables", FileName);

    /// <summary>Reads the bridge from a SavedVariables text; null when there is none.</summary>
    public static BridgeAccount? Read(string savedVariablesText)
    {
        var bridge = LuaData.Get(LuaData.ParseFile(savedVariablesText).GetValueOrDefault("WoWBoxerDB"), "bridge");
        if (bridge is not Dictionary<string, object?>) return null;
        var list = new List<BridgeCharacter>();
        if (LuaData.Get(bridge, "chars") is Dictionary<string, object?> chars)
            foreach (var (key, value) in chars)
                if (Character(value, key, "lastSeen") is { } c) list.Add(c);
        var saved = (long)(LuaData.Number(bridge, "updated") ?? LuaData.Number(bridge, "savedAt") ?? 0);
        BridgeCharacter? last = null;
        if (LuaData.Text(bridge, "last") is { Length: > 0 } lastKey)
            last = list.FirstOrDefault(c => string.Equals(c.Key, lastKey, StringComparison.OrdinalIgnoreCase));
        // version 1 (AddOn 0.9+): the last character's fields straight in bridge
        if (last is null && Character(bridge, null, "savedAt") is { } flat)
        {
            last = flat;
            var same = list.FindIndex(c => string.Equals(c.Key, flat.Key, StringComparison.OrdinalIgnoreCase));
            if (same >= 0) last = list[same] with { Slot = list[same].Slot ?? flat.Slot };
            else list.Add(flat);
        }
        if (last is null && list.Count > 0) last = list.MaxBy(c => c.SeenAt);
        if (last is null) return null;
        return new BridgeAccount(last, list.OrderByDescending(c => c.SeenAt).ToList(), saved)
        {
            WindowId = uint.TryParse(LuaData.Text(bridge, "window", "id"), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var id) && id != 0 ? id : null,
            WindowNames = WindowNames(LuaData.Get(bridge, "window", "chars")),
        };
    }

    private static Dictionary<int, string> WindowNames(object? chars)
    {
        var names = new Dictionary<int, string>();
        if (chars is Dictionary<string, object?> t)
            foreach (var (key, value) in t)
                if (int.TryParse(key, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hash) && LuaData.Text(value, "name") is { Length: > 0 } name) names[hash] = Clean(name);
        return names;
    }

    private static BridgeCharacter? Character(object? t, string? key, string seenField)
    {
        var name = LuaData.Text(t, "name") ?? LuaData.Text(t, "character");
        var realm = LuaData.Text(t, "realm");
        if (key is not null && (name is null || realm is null) && key.Split('-', 2) is [var kn, var kr])
        {
            name ??= kn;
            realm ??= kr;
        }
        if (string.IsNullOrWhiteSpace(name)) return null;
        var level = LuaData.Number(t, "level");
        var slot = LuaData.Number(t, "slot");
        var seen = LuaData.Number(t, seenField) ?? LuaData.Number(t, "savedAt") ?? LuaData.Number(t, "loggedInAt") ?? 0;
        return new BridgeCharacter(
            Clean(name), Clean(realm ?? ""), LuaData.Text(t, "class")?.Trim().ToUpperInvariant() is { Length: > 0 } c ? c : null,
            level is > 0 and < 1000 ? (int)level : null, LuaData.Text(t, "faction"),
            slot is >= 1 and <= 99 ? (int)slot : null, (long)seen);
    }

    /// <summary>One line, no control characters, at most 32 characters (the file is the player's, not ours).</summary>
    private static string Clean(string s)
    {
        var text = new string(s.Where(ch => !char.IsControl(ch) && char.GetUnicodeCategory(ch) != UnicodeCategory.Format).ToArray()).Trim();
        return text.Length > 32 ? text[..32] : text;
    }

    /// <summary>
    /// Which account goes to which slot by the AddOn's <c>slot</c>: for each account whose last character has a slot that is
    /// still free (no account picked) and that the account is not picked for elsewhere. Manual picks always win.
    /// </summary>
    /// <param name="picked">The account per slot now (index = slot − 1, "" = none).</param>
    public static IReadOnlyList<(int Slot, string Account)> SlotMatches(IReadOnlyList<string> picked, int slots, IReadOnlyDictionary<string, BridgeAccount> accounts)
    {
        var taken = new HashSet<string>(picked.Where(a => a.Length > 0), StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<int>();
        var result = new List<(int, string)>();
        foreach (var (account, info) in accounts.OrderBy(a => a.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (info.Last?.Slot is not { } slot || slot > slots || taken.Contains(account) || used.Contains(slot)) continue;
            if (slot - 1 < picked.Count && picked[slot - 1].Length > 0) continue;
            used.Add(slot);
            taken.Add(account);
            result.Add((slot, account));
        }
        return result;
    }
}

/// <summary>Names in the activity log: never in full (the log stays local, but reports and screenshots travel).</summary>
public static class LogMask
{
    /// <summary>"Arthas" → "A•••••"; one letter stays so the player can still tell rows apart.</summary>
    public static string Name(string? name) =>
        string.IsNullOrEmpty(name) ? "" : name.Length == 1 ? "•" : name[..1] + new string('•', Math.Min(name.Length - 1, 8));
}
