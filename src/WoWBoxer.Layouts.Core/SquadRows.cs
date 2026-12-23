namespace WoWBoxer.Layouts.Core;

/// <summary>What a row of "Your squad" says about the character in its window.</summary>
/// <param name="Account">The account the window's mark shows, else the user's pick, else the account seen writing ("" = not known).</param>
/// <param name="NotMatched">A window is open, but nobody knows yet who plays in it: no name is shown.</param>
/// <param name="OtherAccount">The account the window really runs, when the user picked another one; else "".</param>
public sealed record SquadRow(string Account, BridgeCharacter? Character, bool NotMatched, string OtherAccount)
{
    /// <summary>Read from the AddOn's mark in the window: a fact about this window, so it beats what was typed or picked for the row.</summary>
    public bool Marked { get; init; }

    /// <summary>The name to show everywhere: the marked character, else the typed name, else the AddOn's ("" = none).</summary>
    public string NameOr(string typed) => Marked && Character?.Name is { Length: > 0 } real ? real : typed.Length > 0 ? typed : Character?.Name ?? "";

    /// <summary>The class to show everywhere (id or token): the marked one, else the one picked by hand, else the AddOn's.</summary>
    public string? ClassOr(string? typed) => Marked && Character?.Class is { } real ? real : typed ?? Character?.Class;
}

/// <summary>What the map writes on a window: the same name and class as its row in Your squad.</summary>
public sealed record SlotLabel(string Name, string? ClassId)
{
    /// <summary>"Ann · Priest", or the one that is known ("" = neither).</summary>
    public static string Text(string name, string? className) => string.Join(" · ", new[] { name, className ?? "" }.Where(s => s.Length > 0));
}

/// <summary>
/// The names in Your squad (and with them window titles and previews): each row shows who plays in the window in that row
/// (<see cref="WindowIdentities"/>). The AddOn's squad slot is the order in the group and never picks a row (bug
/// 2026-12-22: the leader ran in window 3, his name stood on row 1).
/// An account whose AddOn has never drawn a mark (older than 1.3.2) works as before the marks: only the account, name and
/// class set by hand count in an open window. Its files say who played last, not who plays in this window now.
/// </summary>
public static class SquadRows
{
    /// <param name="picked">The account the user picked per row ("" = none; may be shorter than the rows). It is what the row
    /// is meant to log in with: it stands until the window's mark says who really plays there (bug 2026-12-22, second part:
    /// picks 1-2-3 hid the marks of windows started in the order 3-1-2).</param>
    /// <param name="open">Per row: is a window open there.</param>
    /// <param name="windows">Per row: who runs in its window (null = not known).</param>
    /// <param name="bridge">What the AddOn saved per account.</param>
    public static IReadOnlyList<SquadRow> For(IReadOnlyList<string> picked, IReadOnlyList<bool> open, IReadOnlyList<WindowIdentity?> windows, IReadOnlyDictionary<string, BridgeAccount> bridge)
    {
        bool HasMark(string? account) => account is not null && bridge.TryGetValue(account, out var b) && b.WindowId is not null;
        windows = windows.Select(w => w is { Marked: false } && !HasMark(w.Account) ? null : w).ToList();
        var anyMark = bridge.Values.Any(b => b.WindowId is not null);
        // a marked window has its own account, and no other row may stand for that account
        var marked = new HashSet<string>(windows.Where(w => w is { Marked: true, Account: not null }).Select(w => w!.Account!), StringComparer.OrdinalIgnoreCase);
        var wanted = windows.Select((w, i) => w is { Marked: true, Account: { } real } ? real : i < picked.Count && !marked.Contains(picked[i]) ? picked[i] : "").ToList();
        var accounts = ClientAccounts.ForRows(wanted, windows.Select(w => w?.Account).ToList());
        return accounts.Select((account, i) =>
        {
            var who = windows[i];
            var other = i < picked.Count && picked[i].Length > 0 && who?.Account is { } real && !Same(real, picked[i]) ? real : "";
            if (who is { Marked: true }) return new SquadRow(account, CharacterOf(who, bridge), false, other) { Marked = true };
            var hasPick = wanted[i].Length > 0;
            // the window's own character, unless the row stands for another account or its account was picked for another row
            var character = who is not null && (hasPick ? Same(who.Account, account) : who.Account is null || account.Length > 0) ? CharacterOf(who, bridge) : null;
            character ??= account.Length > 0 && bridge.TryGetValue(account, out var saved) && (!open[i] || HasMark(account)) ? saved.Last : null;
            return new SquadRow(account, character, open[i] && character is null && account.Length == 0 && anyMark, other);
        }).ToList();
    }

    /// <summary>The identity as a character; what the AddOn saved about it adds the plain name and the realm.</summary>
    private static BridgeCharacter? CharacterOf(WindowIdentity who, IReadOnlyDictionary<string, BridgeAccount> bridge)
    {
        if (who.Character is not { Length: > 0 } name) return who.Marked ? new BridgeCharacter("", "", who.Class, who.Level, null, who.Slot, 0) : null;
        var saved = who.Account is { } a && bridge.TryGetValue(a, out var info)
            ? info.Characters.FirstOrDefault(c => Same(c.Name, name) || name.StartsWith(c.Name + "-", StringComparison.OrdinalIgnoreCase)) : null;
        return saved is null
            ? new BridgeCharacter(name, "", who.Class, who.Level, null, who.Slot, 0)
            : saved with { Class = who.Class ?? saved.Class, Level = who.Level ?? saved.Level, Slot = who.Slot };
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
