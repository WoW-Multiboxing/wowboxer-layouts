namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>The WoWBoxer AddOn's bridge, as WoW writes it. Made-up names only.</summary>
public class BridgeCharactersTests
{
    // version 1 (AddOn 0.9+), as in wowboxer-addon docs/bridge.md, plus the bar keys the app already reads
    private const string Version1 = """
        WoWBoxerDB = {
        	["bridge"] = {
        		["version"] = 1,
        		["character"] = "Testpriest",
        		["realm"] = "Test Realm",
        		["class"] = "PRIEST",
        		["level"] = 42,
        		["loggedInAt"] = 1793100000,
        		["savedAt"] = 1793100500,
        		["barFit"] = "addon",
        		["bars"] = {
        			["version"] = 1,
        		},
        	},
        	["settings"] = {
        		["hint"] = "no \"bridge\" here",
        	},
        }
        """;

    // the QoL contract (2026-12-20): every character, the last one, and its squad slot
    private const string Contract = """
        WoWBoxerDB = {
        	["bridge"] = {
        		["v"] = 1,
        		["updated"] = 1793200000,
        		["last"] = "Testmage-Test Realm",
        		["chars"] = {
        			["Testmage-Test Realm"] = {
        				["name"] = "Testmage",
        				["realm"] = "Test Realm",
        				["class"] = "MAGE",
        				["level"] = 60,
        				["faction"] = "Alliance",
        				["slot"] = 2,
        				["lastSeen"] = 1793200000,
        			},
        			["Testalt-Test Realm"] = {
        				["class"] = "DEATHKNIGHT",
        				["level"] = 8,
        				["lastSeen"] = 1793000000,
        			},
        		},
        		["barFit"] = false,
        	},
        }
        """;

    [Fact]
    public void Reads_version_1()
    {
        var info = BridgeCharacters.Read(Version1)!;
        var last = info.Last!;
        Assert.Equal(("Testpriest", "Test Realm", "PRIEST", 42), (last.Name, last.Realm, last.Class, last.Level));
        Assert.Null(last.Slot);
        Assert.Equal(1793100500, last.SeenAt);
        Assert.Single(info.Characters);
    }

    [Fact]
    public void Reads_the_contract_with_every_character_and_the_slot()
    {
        var info = BridgeCharacters.Read(Contract)!;
        Assert.Equal("Testmage", info.Last!.Name);
        Assert.Equal(2, info.Last.Slot);
        Assert.Equal("Alliance", info.Last.Faction);
        Assert.Equal(["Testmage", "Testalt"], info.Characters.Select(c => c.Name));   // newest first
        Assert.Equal("Test Realm", info.Characters[1].Realm);   // from the key
        Assert.Equal(1793200000, info.SavedAt);
    }

    [Fact]
    public void A_version_1_slot_is_read_too() =>
        Assert.Equal(3, BridgeCharacters.Read(Version1.Replace("[\"level\"] = 42,", "[\"level\"] = 42,\n[\"slot\"] = 3,"))!.Last!.Slot);

    [Theory]
    [InlineData("")]
    [InlineData("WoWBoxerDB = nil")]
    [InlineData("WoWBoxerDB = { [\"settings\"] = {} }")]
    [InlineData("WoWBoxerDB = { [\"bridge\"] = { [\"barFit\"] = false } }")]   // bars only, no character
    [InlineData("WoWBoxerDB = { [\"bridge\"] = { [\"character\"] = \"Broken")]   // cut off while WoW was writing
    public void No_character_no_bridge(string text) => Assert.Null(BridgeCharacters.Read(text));

    [Fact]
    public void Strange_values_are_cleaned_or_dropped()
    {
        var text = Version1.Replace("\"Testpriest\"", "\"Test\\nname\\0with a very very very long tail that goes on\"").Replace("42", "9999");
        var last = BridgeCharacters.Read(text)!.Last!;
        Assert.DoesNotContain('\n', last.Name);
        Assert.True(last.Name.Length <= 32);
        Assert.Null(last.Level);
    }

    [Fact]
    public void Slots_from_the_addon_fill_only_empty_slots_and_manual_picks_win()
    {
        var accounts = new Dictionary<string, BridgeAccount>
        {
            ["ACC1"] = BridgeCharacters.Read(Contract)!,   // slot 2
            ["ACC2"] = BridgeCharacters.Read(Contract.Replace("[\"slot\"] = 2", "[\"slot\"] = 1"))!,   // slot 1, but slot 1 is picked by hand
            ["ACC3"] = BridgeCharacters.Read(Contract.Replace("[\"slot\"] = 2", "[\"slot\"] = 9"))!,   // no such slot
        };
        var matches = BridgeCharacters.SlotMatches(["MANUAL", "", ""], 3, accounts);
        Assert.Equal([(2, "ACC1")], matches);
        Assert.Empty(BridgeCharacters.SlotMatches(["", "ACC1", ""], 3, accounts.Where(a => a.Key == "ACC1").ToDictionary()));   // already picked
    }

    [Fact]
    public void Two_accounts_claiming_one_slot_give_it_to_one()
    {
        var accounts = new Dictionary<string, BridgeAccount> { ["B"] = BridgeCharacters.Read(Contract)!, ["A"] = BridgeCharacters.Read(Contract)! };
        Assert.Equal([(2, "A")], BridgeCharacters.SlotMatches([], 3, accounts));
    }

    [Theory]
    [InlineData("Arthas", "A•••••")]
    [InlineData("X", "•")]
    [InlineData("", "")]
    [InlineData("Averyveryverylongname", "A••••••••")]
    public void Log_masks_names(string name, string masked) => Assert.Equal(masked, LogMask.Name(name));
}
