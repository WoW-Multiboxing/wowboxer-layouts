namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>Which character runs in which client: the account behind a mark, and everything that may happen to a client.</summary>
public class WindowIdentityTests
{
    // started in this order; the leader in the last one (the live case of 2026-12-22)
    private static readonly ClientKey One = new(100, 1), Two = new(200, 2), Three = new(300, 3);

    private static WindowMark Mark(uint account, string name, string cls, int? slot = null, int level = 47) => new(account, WindowMarkCode.CharacterHash(name), cls, level, slot);
    private static readonly WindowMark Ann = Mark(11, "Ann-Fox", "PALADIN", 1), Bea = Mark(22, "Bea-Fox", "PRIEST", 2), Cat = Mark(33, "Cat-Fox", "WARLOCK", 3);

    private static IdentityAccount Account(string name, uint? id, (string Name, string Class) last, params string[] folders)
    {
        var c = new BridgeCharacter(last.Name, "", last.Class, 47, null, null, 1);
        return new IdentityAccount(name, new BridgeAccount(c, [c], 1) { WindowId = id }, folders);
    }

    // as on a real PC: the same names also on other accounts
    private static List<IdentityAccount> Accounts(uint? a = 11, uint? b = 22, uint? c = 33) =>
    [
        Account("ALPHA", a, ("Ann", "PALADIN"), "Ann-Fox", "Dot-Hill"),
        Account("BRAVO", b, ("Bea", "PRIEST"), "Bea-Fox", "Cat-Fox"),
        Account("CHARLIE", c, ("Cat", "WARLOCK"), "Ann-Fox", "Bea-Fox", "Cat-Fox"),
    ];

    private static WindowIdentities Trio()
    {
        var w = new WindowIdentities();
        w.Observe(One, Bea);
        w.Observe(Two, Cat);
        w.Observe(Three, Ann);
        return w;
    }

    private static void AssertTrio(IReadOnlyDictionary<ClientKey, WindowIdentity> r, IdentityProof proof)
    {
        Assert.Equal(("BRAVO", "Bea-Fox", "PRIEST", 2), (r[One].Account, r[One].Character, r[One].Class, r[One].Slot));
        Assert.Equal(("CHARLIE", "Cat-Fox", "WARLOCK", 3), (r[Two].Account, r[Two].Character, r[Two].Class, r[Two].Slot));
        Assert.Equal(("ALPHA", "Ann-Fox", "PALADIN", 1), (r[Three].Account, r[Three].Character, r[Three].Class, r[Three].Slot));
        Assert.All(r.Values, i => Assert.Equal(proof, i.Proof));
    }

    [Fact]
    public void The_leader_started_last_is_found_in_the_last_window() => AssertTrio(Trio().Resolve(Accounts()), IdentityProof.AccountNumber);

    [Fact]
    public void First_session_before_the_number_is_saved_uses_the_saved_character_and_class() =>
        AssertTrio(Trio().Resolve(Accounts(null, null, null)), IdentityProof.SavedCharacter);

    [Fact]
    public void A_name_on_two_accounts_alone_gives_the_name_but_no_account()
    {
        var accounts = Accounts(null, null, null).Select(a => a with { Bridge = null }).ToList();
        var r = Trio().Resolve(accounts);
        Assert.Equal((null, "Ann-Fox", IdentityProof.None), (r[Three].Account, r[Three].Character, r[Three].Proof));
        var w = new WindowIdentities();
        w.Observe(One, Mark(9, "Dot-Hill", "ROGUE"));
        Assert.Equal(("ALPHA", IdentityProof.CharacterFolder), (w.Resolve(accounts)[One].Account, w.Resolve(accounts)[One].Proof));   // only there
        Assert.Null(w.Resolve(Accounts())[One].Account);   // ALPHA is known by another number
    }

    [Fact]
    public void Copied_account_files_share_a_number()
    {
        // CHARLIE's files were copied from ALPHA: number 11 in both; the folders tell Dot apart, Ann stays open
        var accounts = Accounts(c: 11);
        var w = new WindowIdentities();
        w.Observe(One, Mark(11, "Dot-Hill", "ROGUE"));
        Assert.Equal("ALPHA", w.Resolve(accounts)[One].Account);
        w = new WindowIdentities();
        w.Observe(One, Ann);
        Assert.Null(w.Resolve(accounts)[One].Account);
        Assert.Equal("Ann-Fox", w.Resolve(accounts)[One].Character);
        w.ObserveWrite(One, "CHARLIE");   // seen writing the files: that settles it
        Assert.Equal(("CHARLIE", IdentityProof.WroteFiles), (w.Resolve(accounts)[One].Account, w.Resolve(accounts)[One].Proof));
    }

    [Fact]
    public void One_account_is_never_shown_in_two_windows()
    {
        var w = new WindowIdentities();
        w.Observe(One, Ann);
        w.Observe(Two, Mark(11, "Dot-Hill", "ROGUE"));
        var r = w.Resolve(Accounts());
        Assert.All(r.Values, i => Assert.Null(i.Account));
        Assert.Equal(["Ann-Fox", "Dot-Hill"], r.Values.Select(i => i.Character));
    }

    [Fact]
    public void A_reload_or_loading_screen_keeps_who_it_was()
    {
        var w = Trio();
        Assert.True(w.Observe(Three, null));   // the mark is gone for a moment
        var r = w.Resolve(Accounts())[Three];
        Assert.Equal(("ALPHA", "Ann-Fox", false), (r.Account, r.Character, r.Live));
        w.Observe(Three, Ann);
        Assert.True(w.Resolve(Accounts())[Three].Live);
        Assert.False(w.Observe(Three, Ann));   // nothing new: nothing to save or show
    }

    [Fact]
    public void Logging_out_to_another_character_changes_the_name_not_the_account()
    {
        var w = Trio();
        w.Observe(Three, null);
        w.Observe(Three, Mark(11, "Dot-Hill", "ROGUE", null, 12));
        var r = w.Resolve(Accounts())[Three];
        Assert.Equal(("ALPHA", "Dot-Hill", "ROGUE", 12, (int?)null), (r.Account, r.Character, r.Class, r.Level, r.Slot));
    }

    [Fact]
    public void An_account_that_logs_in_in_another_window_leaves_the_old_one()
    {
        var w = Trio();
        w.Observe(Three, null);   // kicked to the login screen
        w.Observe(One, Ann);
        var r = w.Resolve(Accounts());
        Assert.Equal("ALPHA", r[One].Account);
        Assert.Null(r[Three].Account);
        Assert.Null(r[Three].Character);
    }

    [Fact]
    public void A_restarted_client_starts_unknown_also_with_the_same_process_id()
    {
        var w = Trio();
        var again = new ClientKey(Three.Pid, 99);
        Assert.True(w.Prune(c => c != Three));
        w.Observe(again, null);   // login screen
        var r = w.Resolve(Accounts());
        Assert.False(r.ContainsKey(Three));
        Assert.False(r.ContainsKey(again));
        w.Observe(again, Ann);
        Assert.Equal("ALPHA", w.Resolve(Accounts())[again].Account);
        Assert.Equal("BRAVO", w.Resolve(Accounts())[One].Account);
    }

    [Fact]
    public void Restarting_WoWBoxer_remembers_and_the_file_holds_no_names()
    {
        var json = Trio().ToJson();
        Assert.DoesNotContain("Ann", json);
        Assert.DoesNotContain("ALPHA", json);
        var w = WindowIdentities.FromJson(json);
        AssertTrio(w.Resolve(Accounts()), IdentityProof.AccountNumber);
        Assert.All(w.Resolve(Accounts()).Values, i => Assert.False(i.Live));   // until it is read again
        Assert.Empty(WindowIdentities.FromJson("{broken").Resolve(Accounts()));
        Assert.Empty(WindowIdentities.FromJson("null").Resolve(Accounts()));
    }

    [Fact]
    public void Written_files_are_the_fallback_without_a_mark_and_the_cross_check_with_one()
    {
        var w = new WindowIdentities();
        w.ObserveWrite(Three, "ALPHA");
        var r = w.Resolve(Accounts())[Three];
        Assert.Equal(("ALPHA", "Ann", IdentityProof.WroteFiles), (r.Account, r.Character, r.Proof));
        w.Observe(Three, Ann);
        Assert.False(w.Resolve(Accounts())[Three].Conflict);
        w.ObserveWrite(Three, "BRAVO");
        r = w.Resolve(Accounts())[Three];
        Assert.Equal(("ALPHA", true), (r.Account, r.Conflict));   // the mark wins, and it is said
    }

    [Fact]
    public void The_bridge_gives_the_number_and_the_names()
    {
        var hash = WindowMarkCode.CharacterHash("Ann-Fox");
        var b = BridgeCharacters.Read($$"""
            WoWBoxerDB = { ["bridge"] = { ["version"] = 1, ["character"] = "Ann", ["realm"] = "", ["class"] = "PALADIN",
              ["window"] = { ["id"] = "0000000b", ["chars"] = { ["{{hash:x6}}"] = { ["name"] = "Ann-Fox", ["class"] = "PALADIN" } } } } }
            """)!;
        Assert.Equal(11u, b.WindowId);
        Assert.Equal("Ann-Fox", b.WindowNames[hash]);
        Assert.Null(BridgeCharacters.Read("""WoWBoxerDB = { ["bridge"] = { ["character"] = "Ann" } }""")!.WindowId);
    }
}
