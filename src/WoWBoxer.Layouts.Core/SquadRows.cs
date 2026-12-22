namespace WoWBoxer.Layouts.Core;

/// <summary>What a row of "Your squad" says about the character in its window.</summary>
/// <param name="Account">The user's pick, else the account the window runs ("" = not known).</param>
/// <param name="NotMatched">A window is open, but nobody knows yet who plays in it: no name is shown.</param>
/// <param name="OtherAccount">The account the window really runs, when the user picked another one; else "".</param>
public sealed record SquadRow(string Account, BridgeCharacter? Character, bool NotMatched, string OtherAccount);

/// <summary>
/// The names in Your squad (and with them window titles and previews): each row shows who plays in the window in that row
/// (<see cref="WindowIdentities"/>). The AddOn's squad slot is the order in the group and never picks a row (bug
/// 2026-12-22: the leader ran in window 3, his name stood on row 1).
/// </summary>
public static class SquadRows
{
    /// <param name="picked">The account the user picked per row ("" = none; may be shorter than the rows). Always wins.</param>
    /// <param name="open">Per row: is a window open there.</param>
    /// <param name="windows">Per row: who runs in its window (null = not known).</param>
    /// <param name="bridge">What the AddOn saved per account.</param>
    public static IReadOnlyList<SquadRow> For(IReadOnlyList<string> picked, IReadOnlyList<bool> open, IReadOnlyList<WindowIdentity?> windows, IReadOnlyDictionary<string, BridgeAccount> bridge)
    {
        var accounts = ClientAccounts.ForRows(picked, windows.Select(w => w?.Account).ToList());
        return accounts.Select((account, i) =>
        {
            var who = windows[i];
            var hasPick = i < picked.Count && picked[i].Length > 0;
            var other = hasPick && who?.Account is { } real && !Same(real, account) ? real : "";
            // the window's own character, unless the row stands for another account or its account was picked for another row
            var character = who is not null && (hasPick ? Same(who.Account, account) : who.Account is null || account.Length > 0) ? CharacterOf(who, bridge) : null;
            character ??= account.Length > 0 && bridge.TryGetValue(account, out var saved) ? saved.Last : null;
            return new SquadRow(account, character, open[i] && character is null && account.Length == 0 && bridge.Count > 0, other);
        }).ToList();
    }

    /// <summary>The identity as a character; what the AddOn saved about it adds the plain name and the realm.</summary>
    private static BridgeCharacter? CharacterOf(WindowIdentity who, IReadOnlyDictionary<string, BridgeAccount> bridge)
    {
        if (who.Character is not { Length: > 0 } name) return null;
        var saved = who.Account is { } a && bridge.TryGetValue(a, out var info)
            ? info.Characters.FirstOrDefault(c => Same(c.Name, name) || name.StartsWith(c.Name + "-", StringComparison.OrdinalIgnoreCase)) : null;
        return saved is null
            ? new BridgeCharacter(name, "", who.Class, who.Level, null, who.Slot, 0)
            : saved with { Class = who.Class ?? saved.Class, Level = who.Level ?? saved.Level, Slot = who.Slot };
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
