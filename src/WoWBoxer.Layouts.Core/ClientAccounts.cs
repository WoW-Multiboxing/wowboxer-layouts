namespace WoWBoxer.Layouts.Core;

/// <summary>One running WoW client: process id and start time (Windows reuses ids, so the id alone is not enough).</summary>
public readonly record struct ClientKey(uint Pid, long StartedTicks);

/// <summary>How many bytes a process had written in all at a moment (Windows' own per-process I/O counter).</summary>
public readonly record struct WriteSample(DateTime At, long Written);

/// <summary>One account's save: the time of its first and last file, and the size of all files written in between.</summary>
public readonly record struct AccountSave(DateTime First, DateTime Last, long Bytes);

/// <summary>
/// Which WoW window runs which WoW account. Windows shows no direct link: every client has the same command line, they
/// share their logs, and the AddOn's squad slot is the order in the group, not the window number (bug 2026-12-22: slot 1
/// ran in window 3 and its name landed on row 1). But at every logout and /reload exactly one client writes that
/// account's files, so the client whose write counter grew by their size in that moment is the one. When it is not
/// clear, there is no answer – never a guess.
/// </summary>
public static class ClientAccounts
{
    /// <summary>How far back from the AddOn's file the other files of the same save are looked for.</summary>
    public static readonly TimeSpan SaveSpan = TimeSpan.FromSeconds(3);

    /// <summary>Samples must lie this far outside the save, so that all of it is counted.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMilliseconds(50);

    /// <summary>The save that ended with a file written at <paramref name="at"/>, from the times and sizes of the account's files; null = none.</summary>
    public static AccountSave? SaveAt(DateTime at, IEnumerable<(DateTime Written, long Size)> files)
    {
        var mine = files.Where(f => f.Written >= at - SaveSpan && f.Written <= at + TimeSpan.FromMilliseconds(500)).ToList();
        return mine.Count == 0 ? null : new AccountSave(mine.Min(f => f.Written), mine.Max(f => f.Written), mine.Sum(f => f.Size));
    }

    /// <summary>
    /// The client that wrote the save: it wrote (nearly) all those bytes in that moment, and no other client even half
    /// of them. Null when several did (two windows saved at once), none did, or a client was not measured the whole time
    /// (WoWBoxer started later, or the client closed meanwhile).
    /// </summary>
    public static ClientKey? WriterOf(AccountSave save, IReadOnlyDictionary<ClientKey, IReadOnlyList<WriteSample>> clients)
    {
        if (save.Bytes <= 0) return null;
        ClientKey? writer = null;
        foreach (var (client, samples) in clients)
        {
            WriteSample? before = null, after = null;
            foreach (var s in samples)
            {
                if (s.At <= save.First - Margin) before = s;
                else if (after is null && s.At >= save.Last + Margin) after = s;
            }
            if (before is not { } from || after is not { } to) return null;
            var written = to.Written - from.Written;
            if (written < save.Bytes * 0.5) continue;
            if (written < save.Bytes * 0.9 || writer is not null) return null;
            writer = client;
        }
        return writer;
    }

    /// <summary>
    /// The account each row shows: the user's own pick always wins; else the one its window was matched to, unless the
    /// user picked that account for another row. "" = not known.
    /// </summary>
    /// <param name="picked">The user's pick per row ("" = none; may be shorter than the rows).</param>
    /// <param name="matched">The matched account of the window in each row (null = no window, or not matched).</param>
    public static IReadOnlyList<string> ForRows(IReadOnlyList<string> picked, IReadOnlyList<string?> matched)
    {
        var taken = new HashSet<string>(picked.Take(matched.Count).Where(a => a.Length > 0), StringComparer.OrdinalIgnoreCase);
        return matched.Select((m, i) => i < picked.Count && picked[i].Length > 0 ? picked[i] : m is { Length: > 0 } && !taken.Contains(m) ? m : "").ToList();
    }
}
