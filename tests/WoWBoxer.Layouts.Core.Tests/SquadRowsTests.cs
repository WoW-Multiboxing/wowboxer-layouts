namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>Your squad's rows with a start order that is not the squad order. Made-up names only.</summary>
public class SquadRowsTests
{
    private static BridgeAccount Account(string name, string cls, int slot, uint? mark = 1)
    {
        var c = new BridgeCharacter(name, "", cls, 47, null, slot, 1);
        return new BridgeAccount(c, [c], 1) { WindowId = mark };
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
        var row = SquadRows.For([], [true], [new WindowIdentity(null, "Leader", "PALADIN", 47, 1, true, IdentityProof.None, false) { Marked = true }], Bridge).Single();
        Assert.Equal(("Leader", "", false), (row.Character!.Name, row.Account, row.NotMatched));
    }

    // ---------- the live case of 2026-12-22 15:01: started warlock, paladin, priest; picks and typed class still 1-2-3 ----------

    private static readonly string[] SquadOrder = ["ACC-L", "ACC-H", "ACC-C"];

    private static WindowMark Mark(uint account, string name, string cls, int slot) => new(account, WindowMarkCode.CharacterHash(name), cls, 48, slot);

    /// <summary>The rows for windows in this order, everything read from marks (level 48; the files still say 47).</summary>
    private static IReadOnlyList<SquadRow> MarkedRows(IReadOnlyList<string> picked, params ClientKey?[] clients)
    {
        var known = new WindowIdentities();
        known.Observe(Oldest, Mark(33, "Caster", "WARLOCK", 3));
        known.Observe(Middle, Mark(11, "Leader", "PALADIN", 1));
        known.Observe(Newest, Mark(22, "Healer", "PRIEST", 2));
        var ids = new Dictionary<string, uint> { ["ACC-L"] = 11, ["ACC-H"] = 22, ["ACC-C"] = 33 };
        var bridge = Bridge.ToDictionary(b => b.Key, b => b.Value with { WindowId = ids[b.Key] }, StringComparer.OrdinalIgnoreCase);
        var who = known.Resolve(bridge.Select(b => new IdentityAccount(b.Key, b.Value, [b.Value.Last!.Name])).ToList());
        return SquadRows.For(picked, clients.Select(c => c is not null).ToList(), clients.Select(c => c is { } k ? who.GetValueOrDefault(k) : null).ToList(), bridge);
    }

    [Fact]
    public void Marks_beat_the_picks_when_warlock_paladin_priest_were_started_in_that_order()
    {
        var rows = MarkedRows(SquadOrder, Oldest, Middle, Newest);
        Assert.Equal(["Caster", "Leader", "Healer"], Names(rows));
        Assert.Equal(["WARLOCK", "PALADIN", "PRIEST"], rows.Select(r => r.Character!.Class!));
        Assert.All(rows, r => Assert.Equal(48, r.Character!.Level));   // from the mark, not the saved 47
        Assert.Equal(["ACC-C", "ACC-L", "ACC-H"], rows.Select(r => r.Account));   // each window's own action bars
        Assert.Equal(["ACC-C", "ACC-L", "ACC-H"], rows.Select(r => r.OtherAccount));   // the row says that the pick differs
    }

    [Fact]
    public void Marks_beat_the_class_and_name_saved_in_the_layout()
    {
        var rows = MarkedRows(SquadOrder, Oldest, Middle, Newest);
        Assert.Equal("WARLOCK", rows[0].ClassOr("paladin"));   // the layout has "paladin" on slot 1: the map said Paladin
        Assert.Equal("Caster", rows[0].NameOr("Leader"));
        Assert.Equal("Caster · Warlock", SlotLabel.Text(rows[0].NameOr(""), "Warlock"));   // Identify and the map
        Assert.Equal(["WoW - Caster", "WoW - Leader", "WoW - Healer"], rows.Select((r, i) => WindowTitleText.For(WindowTitleStyle.Names, i + 1, r.NameOr(""), r.ClassOr(null))));
    }

    [Fact]
    public void The_main_slot_badge_is_on_the_row_of_the_character_in_the_big_window()
    {
        // client 2 (Leader) has the big place, client 3 top right, client 1 bottom right
        LayoutSlot Slot(int n, double x, double y, double w, double h) => new() { N = n, Role = n == 1 ? SlotRole.Main : SlotRole.Follower, X = x, Y = y, W = w, H = h };
        var layout = new LayoutProfile { Name = "Trio", Preset = PresetKind.Custom, Slots = [Slot(1, 63.75, 50, 36.25, 50), Slot(2, 0, 0, 63.75, 100), Slot(3, 63.75, 0, 36.25, 50)] };
        var rows = MarkedRows(SquadOrder, Oldest, Middle, Newest);
        Assert.Equal(["Leader"], WindowSwap.MainClients(layout, WindowSwap.Home(3)).Select(c => rows[c].Character!.Name));
        // after a swap hotkey the badge and the previews' "every follower" follow
        Assert.Equal(["Healer"], WindowSwap.MainClients(layout, WindowSwap.ToMain(WindowSwap.Home(3), 2, 1)).Select(c => rows[c].Character!.Name));
    }

    [Fact]
    public void A_pick_never_shows_a_character_that_a_mark_has_seen_in_another_window()
    {
        // row 1: a window without a mark, picked as the leader's – who plays in row 2's window
        var rows = MarkedRows(["ACC-L", "", ""], new ClientKey(999, 9), Middle, null);
        Assert.Equal(["-", "Leader", "-"], Names(rows));
        Assert.True(rows[0].NotMatched);
    }

    [Fact]
    public void Without_a_mark_typed_names_picks_and_classes_stay()
    {
        var row = Rows(["ACC-C"], Oldest).Single();
        Assert.False(row.Marked);
        Assert.Equal(("My name", "mage"), (row.NameOr("My name"), row.ClassOr("mage")));
        Assert.Equal(("Caster", "WARLOCK"), (row.NameOr(""), row.ClassOr(null)));
    }

    [Fact]
    public void A_mark_without_a_known_name_still_gives_class_and_level()
    {
        var w = new WindowIdentity(null, null, "ROGUE", 48, 2, true, IdentityProof.None, false) { Marked = true };
        var row = SquadRows.For(["ACC-L"], [true], [w], Bridge).Single();
        Assert.Equal(("", "ROGUE", 48, false), (row.NameOr(""), row.ClassOr("paladin"), row.Character!.Level, row.NotMatched));
        Assert.Equal("Rogue", SlotLabel.Text("", "Rogue"));
    }

    // ---------- an AddOn from before the window mark (1.3.1 or older): as before the marks, never a guess ----------

    private static readonly Dictionary<string, BridgeAccount> OldAddon = Bridge.ToDictionary(b => b.Key, b => b.Value with { WindowId = null }, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Old_addon_picked_accounts_put_no_names_on_open_windows()
    {
        // the clients may have been started in another order than the picks: nobody can tell, so nothing is claimed
        var rows = SquadRows.For(SquadOrder, [true, true, true], [null, null, null], OldAddon);
        Assert.All(rows, r => Assert.True(r is { Character: null, NotMatched: false, OtherAccount: "", Marked: false }));
        Assert.Equal(SquadOrder, rows.Select(r => r.Account));   // the picks still choose each slot's action bars
        Assert.Equal(("My name", "mage"), (rows[0].NameOr("My name"), rows[0].ClassOr("mage")));
        Assert.Equal("", rows[0].NameOr(""));   // "Main", as before
        Assert.Null(rows[0].ClassOr(null));
    }

    [Fact]
    public void Old_addon_a_saved_file_does_not_name_the_window()
    {
        // logged out (files saved), then another character or account logs in: the file still has the first one
        var known = new WindowIdentities();
        known.ObserveWrite(Oldest, "ACC-C");
        var who = known.Resolve(OldAddon.Select(b => new IdentityAccount(b.Key, b.Value, [b.Value.Last!.Name])).ToList())[Oldest];
        Assert.Equal("Caster", who.Character);
        foreach (var picked in new[] { "", "ACC-L" })
        {
            var row = SquadRows.For([picked], [true], [who], OldAddon).Single();
            Assert.True(row is { Character: null, NotMatched: false, OtherAccount: "" });
            Assert.Equal(picked, row.Account);
        }
    }

    [Fact]
    public void Old_addon_an_empty_row_still_tells_who_played_last_on_its_account() =>
        Assert.Equal("Leader", SquadRows.For(["ACC-L"], [false], [null], OldAddon).Single().Character?.Name);

    [Fact]
    public void Just_updated_addon_is_read_from_its_mark_before_its_first_save()
    {
        // the number is in no file yet; one window is on the new AddOn, the other still on the old one
        var known = new WindowIdentities();
        known.Observe(Oldest, Mark(33, "Caster", "WARLOCK", 3));
        var who = known.Resolve(OldAddon.Select(b => new IdentityAccount(b.Key, b.Value, [b.Value.Last!.Name])).ToList())[Oldest];
        var rows = SquadRows.For(SquadOrder, [true, true], [who, null], OldAddon);
        Assert.Equal(["Caster", "-"], Names(rows));
        Assert.False(rows[1].NotMatched);
    }
}
