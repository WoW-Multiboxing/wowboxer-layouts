using System.Text.Json;

namespace WoWBoxer.Layouts.Core;

/// <summary>A WoW account of the install as its files describe it (see <see cref="WindowIdentities.Resolve"/>).</summary>
/// <param name="CharacterFolders">Names of its character folders ("Ann-Fox" on Forever, "Ann" elsewhere).</param>
public sealed record IdentityAccount(string Name, BridgeAccount? Bridge, IReadOnlyList<string> CharacterFolders);

/// <summary>How a window's account was found.</summary>
public enum IdentityProof
{
    /// <summary>Not found.</summary>
    None,
    /// <summary>The mark's account number is the one saved in that account's file.</summary>
    AccountNumber,
    /// <summary>First session with the mark (its number is not in a file yet): the only account where the AddOn saw this character and class.</summary>
    SavedCharacter,
    /// <summary>As above, from the only account that has a folder for this character.</summary>
    CharacterFolder,
    /// <summary>No (clear) mark: this client was seen writing that account's files.</summary>
    WroteFiles,
}

/// <summary>Who runs in a window. Every part that is not certain is null.</summary>
/// <param name="Live">The mark was there the last time the window was read (false: login or loading screen, mark off …).</param>
/// <param name="Conflict">The mark says another account than the files this client was seen writing.</param>
public sealed record WindowIdentity(string? Account, string? Character, string? Class, int? Level, int? Slot, bool Live, IdentityProof Proof, bool Conflict)
{
    /// <summary>From the AddOn's mark in the window itself (seen now or remembered), not only from written files.</summary>
    public bool Marked { get; init; }
}

/// <summary>
/// Which character runs in which WoW client. Everything is kept per <b>process</b> (id + start time), never per slot,
/// position or window number, so swaps, layouts, title bars and re-arranging cannot mix it up. The mark
/// (<see cref="WindowMark"/>) is the evidence; the account whose files a client was seen writing
/// (<see cref="ClientAccounts"/>) is the cross-check and the fallback. What is not certain stays unknown.
/// Not thread-safe.
/// </summary>
public sealed class WindowIdentities
{
    private sealed class Entry
    {
        public WindowMark? Mark;
        public bool Live;
        public string? Wrote;
    }

    private readonly Dictionary<ClientKey, Entry> _clients = [];

    /// <summary>
    /// A client's window was read: its mark, or null when there was none. A window that could not be read at all
    /// (minimised) must not be reported here – what is known about it stays. Returns true when something changed.
    /// </summary>
    public bool Observe(ClientKey client, WindowMark? mark)
    {
        if (!_clients.TryGetValue(client, out var e))
        {
            if (mark is null) return false;
            _clients[client] = e = new Entry();
        }
        var changed = e.Live != mark is not null || (mark is not null && mark != e.Mark);
        e.Live = mark is not null;
        if (mark is null) return changed;
        // another account logged in here: what this client wrote before says nothing about now
        if (e.Mark is { } old && old.Account != mark.Account) e.Wrote = null;
        e.Mark = mark;
        // an account plays in one window at a time: a window that only remembers it (login screen) has lost it
        foreach (var (other, o) in _clients)
            if (other != client && !o.Live && o.Mark?.Account == mark.Account)
            {
                (o.Mark, o.Wrote) = (null, null);
                changed = true;
            }
        return changed;
    }

    /// <summary>The client wrote this account's files (<see cref="ClientAccounts.WriterOf"/>).</summary>
    public void ObserveWrite(ClientKey client, string account)
    {
        foreach (var (other, o) in _clients)
            if (other != client && string.Equals(o.Wrote, account, StringComparison.OrdinalIgnoreCase)) o.Wrote = null;
        if (!_clients.TryGetValue(client, out var e)) _clients[client] = e = new Entry();
        e.Wrote = account;
    }

    /// <summary>Forgets clients that no longer run. Returns true when there were any.</summary>
    public bool Prune(Func<ClientKey, bool> running)
    {
        var gone = _clients.Keys.Where(c => !running(c)).ToList();
        foreach (var c in gone) _clients.Remove(c);
        return gone.Count > 0;
    }

    /// <summary>Who runs in each known client, by what the install's files say now.</summary>
    public IReadOnlyDictionary<ClientKey, WindowIdentity> Resolve(IReadOnlyList<IdentityAccount> accounts)
    {
        var result = _clients.ToDictionary(kv => kv.Key, kv => Resolve(kv.Value, accounts));
        // one account in two windows cannot be (copied WTF folders share a number): then neither is certain
        foreach (var twice in result.Where(r => r.Value.Account is not null).GroupBy(r => r.Value.Account!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())
            foreach (var (client, identity) in twice.ToList())
                result[client] = identity with { Account = null, Proof = IdentityProof.None };
        return result;
    }

    private static WindowIdentity Resolve(Entry e, IReadOnlyList<IdentityAccount> accounts)
    {
        var wrote = e.Wrote is null ? null : accounts.FirstOrDefault(a => Same(a.Name, e.Wrote));
        if (e.Mark is not { } mark)
        {
            var last = wrote?.Bridge?.Last;
            return new WindowIdentity(wrote?.Name, last?.Name, last?.Class, last?.Level, last?.Slot, false, wrote is null ? IdentityProof.None : IdentityProof.WroteFiles, false);
        }

        var (candidates, proof) = Candidates(mark, accounts);
        var account = candidates.Count == 1 ? candidates[0] : null;
        if (account is null && wrote is not null && candidates.Contains(wrote)) (account, proof) = (wrote, IdentityProof.WroteFiles);
        var name = (account is null ? accounts : [account]).Select(a => NameOf(mark, a)).FirstOrDefault(n => n is not null)
            ?? accounts.Select(a => NameOf(mark, a)).FirstOrDefault(n => n is not null);
        return new WindowIdentity(account?.Name, name, mark.Class, mark.Level > 0 ? mark.Level : null, mark.Slot, e.Live,
            account is null ? IdentityProof.None : proof, account is not null && wrote is not null && account != wrote) { Marked = true };
    }

    private static (List<IdentityAccount> Found, IdentityProof Proof) Candidates(WindowMark mark, IReadOnlyList<IdentityAccount> accounts)
    {
        var byNumber = accounts.Where(a => a.Bridge?.WindowId == mark.Account).ToList();
        if (byNumber.Count > 1)
        {
            // copied WTF folders: the one that has this character
            var having = byNumber.Where(a => HasFolder(mark, a)).ToList();
            if (having.Count > 0) byNumber = having;
        }
        if (byNumber.Count > 0) return (byNumber, IdentityProof.AccountNumber);
        // the number reaches the file at the first logout or /reload; an account with another number is not this one
        var open = accounts.Where(a => a.Bridge?.WindowId is null && HasFolder(mark, a)).ToList();
        var seen = open.Where(a => a.Bridge?.Characters.Any(c => c.Class is not null && c.Class == mark.Class && HasFolder(mark, a, c.Name)) == true).ToList();
        return seen.Count > 0 ? (seen, IdentityProof.SavedCharacter) : (open, IdentityProof.CharacterFolder);
    }

    private static bool HasFolder(WindowMark mark, IdentityAccount a, string? firstName = null) =>
        a.CharacterFolders.Any(f => WindowMarkCode.CharacterHash(f) == mark.Character
            && (firstName is null || Same(f, firstName) || f.StartsWith(firstName + "-", StringComparison.OrdinalIgnoreCase)));

    private static string? NameOf(WindowMark mark, IdentityAccount a) =>
        a.Bridge?.WindowNames.GetValueOrDefault(mark.Character) ?? a.CharacterFolders.FirstOrDefault(f => WindowMarkCode.CharacterHash(f) == mark.Character);

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // ---------- kept on disk, so restarting WoWBoxer while a client is on a loading screen or minimised keeps it ----------

    private sealed record Saved(uint Pid, long Started, WindowMark? Mark, string? Wrote);

    public string ToJson() => JsonSerializer.Serialize(_clients.Select(kv => new Saved(kv.Key.Pid, kv.Key.StartedTicks, kv.Value.Mark, kv.Value.Wrote)));

    /// <summary>What was known when WoWBoxer closed (not live until read again). Unreadable text gives nothing.</summary>
    public static WindowIdentities FromJson(string json)
    {
        var result = new WindowIdentities();
        try
        {
            foreach (var s in JsonSerializer.Deserialize<List<Saved>>(json) ?? [])
                result._clients[new ClientKey(s.Pid, s.Started)] = new Entry { Mark = s.Mark, Wrote = s.Wrote };
        }
        catch (JsonException)
        {
        }
        return result;
    }
}
