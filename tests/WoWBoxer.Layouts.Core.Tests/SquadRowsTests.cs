namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>Your squad's rows with a start order that is not the squad order. Made-up names only.</summary>
public class SquadRowsTests
{
    private static BridgeAccount Account(string name, string cls, int slot)
    {
        var c = new BridgeCharacter(name, "", cls, 47, null, slot, 1);
        return new BridgeAccount(c, [c], 1);
    }

    // squad: Leader slot 1, Healer slot 2, Caster slot 3
    private static readonly Dictionary<string, BridgeAccount> Bridge = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ACC-L"] = Account("Leader", "PALADIN", 1), ["ACC-H"] = Account("Healer", "PRIEST", 2), ["ACC-C"] = Account("Caster", "WARLOCK", 3),
    };

    private static readonly ClientKey Oldest = new(100, 1), Middle = new(200, 2), Newest = new(300, 3);

    /// <summary>Who runs where, by the written files: Caster in the oldest client, Leader in the middle, Healer in the newest.</summary>
    private static IReadOnlyDictionary<ClientKey, WindowIdentity> Known()
    {
        var known = new WindowIdentities();
        known.ObserveWrite(Oldest, "ACC-C");
        known.ObserveWrite(Middle, "ACC-L");
        known.ObserveWrite(Newest, "ACC-H");
        return known.Resolve(Bridge.Select(b => new IdentityAccount(b.Key, b.Value, [b.Value.Last!.Name])).ToList());
    }

    private static IReadOnlyList<SquadRow> Rows(IReadOnlyList<string> picked, params ClientKey?[] clients)
    {
        var known = Known();
        return SquadRows.For(picked, clients.Select(c => c is not null).ToList(), clients.Select(c => c is { } k ? known.GetValueOrDefault(k) : null).ToList(), Bridge);
    }

    private static string[] Names(IReadOnlyList<SquadRow> rows) => rows.Select(r => r.Character?.Name ?? "-").ToArray();

    [Fact]
    public void Slot_1_in_window_3_is_shown_on_row_3()
    {
        var rows = Rows([], Newest, Oldest, Middle);
        Assert.Equal(["Healer", "Caster", "Leader"], Names(rows));
        Assert.Equal(["PRIEST", "WARLOCK", "PALADIN"], rows.Select(r => r.Character?.Class ?? "-"));   // streamer titles use the class
        Assert.All(rows, r => Assert.False(r.NotMatched));
    }

    [Fact]
    public void Names_go_with_their_windows() => Assert.Equal(["Leader", "Caster", "Healer"], Names(Rows([], Middle, Oldest, Newest)));

    [Fact]
    public void An_unknown_window_has_no_name_and_says_so()
    {
        var rows = Rows([], new ClientKey(999, 9), Oldest, null);
        Assert.Equal(["-", "Caster", "-"], Names(rows));
        Assert.Equal([true, false, false], rows.Select(r => r.NotMatched));   // row 3 has no window at all
    }

    [Fact]
    public void Nothing_known_is_never_filled_from_the_squad_slot()
    {
        var rows = SquadRows.For([], [true, true, true], [null, null, null], Bridge);
        Assert.All(rows, r => Assert.True(r is { Character: null, NotMatched: true, Account: "" }));
    }

    [Fact]
    public void Without_the_addon_nothing_is_said() =>
        Assert.All(SquadRows.For([], [true], [null], new Dictionary<string, BridgeAccount>()), r => Assert.False(r.NotMatched));

    [Fact]
    public void The_users_pick_wins_and_a_different_window_is_named()
    {
        var rows = Rows(["ACC-L"], Newest, Oldest, Middle);
        Assert.Equal(["Leader", "Caster", "-"], Names(rows));   // the pick stays; the leader is not shown twice
        Assert.Equal(["ACC-H", "", ""], rows.Select(r => r.OtherAccount));
    }

    [Fact]
    public void The_character_playing_now_beats_the_last_saved_one()
    {
        var now = new WindowIdentity("ACC-L", "Twink-Fox", "MAGE", 12, null, true, IdentityProof.AccountNumber, false);
        foreach (var picked in new[] { "", "ACC-L" })
        {
            var row = SquadRows.For([picked], [true], [now], Bridge).Single();
            Assert.Equal(("Twink-Fox", "MAGE", 12), (row.Character!.Name, row.Character.Class, row.Character.Level));
        }
    }

    [Fact]
    public void A_name_without_a_certain_account_is_shown()
    {
        var row = SquadRows.For([], [true], [new WindowIdentity(null, "Leader", "PALADIN", 47, 1, true, IdentityProof.None, false)], Bridge).Single();
        Assert.Equal(("Leader", "", false), (row.Character!.Name, row.Account, row.NotMatched));
    }
}
