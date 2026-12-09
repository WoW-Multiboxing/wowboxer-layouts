namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>Layout hotkeys (Settings › Advanced, owner's decision 2026-12-08): defaults, slots, the cycle and the hard rules.</summary>
public class LayoutHotkeyTests
{
    // ---------- defaults ----------

    [Fact]
    public void Every_layout_action_has_a_default()
    {
        Assert.Equal(12, LayoutActions.All.Count);
        foreach (var action in LayoutActions.All) Assert.True(LayoutHotkeys.Defaults.ContainsKey(action), action);
        Assert.Equal("Ctrl+Alt+Shift+Up", LayoutHotkeys.Defaults[LayoutActions.Next].ToString());
        Assert.Equal("Ctrl+Alt+Shift+Down", LayoutHotkeys.Defaults[LayoutActions.Previous].ToString());
        for (var n = 1; n <= 10; n++) Assert.Equal($"Ctrl+Alt+Shift+F{n}", LayoutHotkeys.Defaults[LayoutActions.Slot(n)].ToString());
    }

    [Fact]
    public void Defaults_do_not_clash_with_each_other_or_the_swap_defaults()
    {
        Assert.Empty(LayoutHotkeys.Duplicates(LayoutHotkeys.Defaults));
        Assert.Empty(LayoutHotkeys.ClashesWith(LayoutHotkeys.Defaults, Hotkeys.Defaults));
        Assert.Empty(LayoutHotkeys.ClashesWith(Hotkeys.Defaults, LayoutHotkeys.Defaults));
        var all = LayoutHotkeys.Defaults.Values.Concat(Hotkeys.Defaults.Values).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void Defaults_are_not_on_the_reserved_list()
    {
        foreach (var (action, key) in LayoutHotkeys.Defaults)
        {
            Assert.Empty(Hotkeys.Warnings(key));
            Assert.Null(Hotkeys.KnownWindowsShortcut(key));
            Assert.Null(Hotkeys.KnownOverlayShortcut(key));
            Assert.True(key.ModifierCount >= 3, action);
        }
    }

    public static TheoryData<string> DefaultActions() => [.. LayoutActions.All];

    [Theory]
    [MemberData(nameof(DefaultActions))]
    public void Every_default_parses_and_formats_round_trip(string action)
    {
        var key = LayoutHotkeys.Defaults[action];
        var text = key.ToString();
        Assert.True(Hotkeys.TryParse(text, out var back));
        Assert.Equal(key, back);
        Assert.Equal(text, back.ToString());
        Assert.True(Hotkeys.TryParse(text.ToLowerInvariant().Replace("ctrl", "control"), out var loose));
        Assert.Equal(key, loose);
    }

    [Fact]
    public void User_hotkeys_override_or_clear_the_defaults()
    {
        var keys = LayoutHotkeys.Effective(new Dictionary<string, string>
        {
            [LayoutActions.Next] = "Ctrl+Alt+PageUp",
            [LayoutActions.Slot(2)] = "",
            [LayoutActions.Slot(3)] = "nonsense",
        });
        Assert.Equal("Ctrl+Alt+PageUp", keys[LayoutActions.Next].ToString());
        Assert.False(keys.ContainsKey(LayoutActions.Slot(2)));
        Assert.False(keys.ContainsKey(LayoutActions.Slot(3)));
        Assert.Equal("Ctrl+Alt+Shift+F1", keys[LayoutActions.Slot(1)].ToString());
    }

    [Fact]
    public void A_layout_hotkey_on_a_swap_combination_is_found()
    {
        var layout = LayoutHotkeys.Effective(new Dictionary<string, string> { [LayoutActions.Next] = "Ctrl+Alt+Shift+Right" });
        var clashes = LayoutHotkeys.ClashesWith(layout, Hotkeys.Defaults);
        Assert.Equal(SwapActions.Next, clashes[LayoutActions.Next]);
        Assert.Single(clashes);
    }

    [Fact]
    public void The_same_combination_twice_among_layout_hotkeys_is_found()
    {
        var layout = LayoutHotkeys.Effective(new Dictionary<string, string> { [LayoutActions.Slot(5)] = "Ctrl+Alt+Shift+F1" });
        Assert.Equal(LayoutActions.Slot(1), LayoutHotkeys.Duplicates(layout)[LayoutActions.Slot(5)]);
    }

    // ---------- slots ----------

    [Fact]
    public void Default_slots_are_the_three_presets()
    {
        var slots = LayoutHotkeys.Slots(null);
        Assert.Equal([1, 2, 3], slots.Keys.Order());
        Assert.Equal(PresetKind.Side, slots[1].Preset);
        Assert.Equal(PresetKind.Overlay, slots[2].Preset);
        Assert.Equal(PresetKind.Grid, slots[3].Preset);
        Assert.Equal("Overlays", slots[2].Name);
    }

    [Fact]
    public void Slots_take_saved_layouts_and_can_be_emptied()
    {
        var slots = LayoutHotkeys.Slots(new Dictionary<int, string> { [1] = "", [4] = "saved:Raid night", [5] = "preset:custom", [6] = "rubbish" });
        Assert.False(slots.ContainsKey(1));
        Assert.Equal("Raid night", slots[4].Saved);
        Assert.Equal(PresetKind.Custom, slots[5].Preset);
        Assert.False(slots.ContainsKey(6));
        Assert.Equal([2, 3, 4, 5], slots.Keys.Order());
    }

    [Theory]
    [InlineData("preset:side")]
    [InlineData("preset:overlay")]
    [InlineData("preset:grid")]
    [InlineData("preset:custom")]
    [InlineData("saved:My squad")]
    [InlineData("saved:Raid: night + 2")]
    public void Target_ids_round_trip(string id) => Assert.Equal(id, LayoutTarget.Parse(id)!.Id);

    [Fact]
    public void A_renamed_or_deleted_saved_layout_is_followed()
    {
        var user = new Dictionary<int, string> { [4] = "saved:Raid", [5] = "saved:Other" };
        var renamed = LayoutHotkeys.Renamed(user, "raid", "Raid night");
        Assert.Equal("saved:Raid night", renamed[4]);
        Assert.Equal("saved:Other", renamed[5]);
        var deleted = LayoutHotkeys.Renamed(renamed, "Raid night", null);
        Assert.Equal("", deleted[4]);
        Assert.False(LayoutHotkeys.Slots(deleted).ContainsKey(4));
    }

    // ---------- the cycle ----------

    [Fact]
    public void Next_and_previous_go_through_the_slots_that_have_a_layout_in_slot_order()
    {
        var slots = LayoutHotkeys.Slots(new Dictionary<int, string> { [2] = "", [7] = "saved:Raid", [5] = "saved:Gone" });
        var cycle = LayoutHotkeys.Cycle(slots, t => t.Saved != "Gone");
        Assert.Equal([1, 3, 7], cycle);
        Assert.Equal(3, LayoutHotkeys.Step(cycle, 1, forward: true));
        Assert.Equal(7, LayoutHotkeys.Step(cycle, 3, forward: true));
        Assert.Equal(1, LayoutHotkeys.Step(cycle, 7, forward: true));    // wraps
        Assert.Equal(7, LayoutHotkeys.Step(cycle, 1, forward: false));   // wraps back
        Assert.Equal(1, LayoutHotkeys.Step(cycle, 0, forward: true));    // nothing chosen: the first
        Assert.Equal(7, LayoutHotkeys.Step(cycle, 0, forward: false));   // … or the last
        Assert.Equal(0, LayoutHotkeys.Step([], 0, forward: true));
    }

    [Fact]
    public void The_current_slot_is_the_last_one_switched_to_while_it_still_matches()
    {
        var slots = LayoutHotkeys.Slots(new Dictionary<int, string> { [4] = "preset:overlay" });   // 2 and 4 are both Overlays
        bool IsOverlay(LayoutTarget t) => t.Preset == PresetKind.Overlay;
        Assert.Equal(2, LayoutHotkeys.CurrentSlot(slots, 0, IsOverlay));
        Assert.Equal(4, LayoutHotkeys.CurrentSlot(slots, 4, IsOverlay));
        Assert.Equal(2, LayoutHotkeys.CurrentSlot(slots, 1, IsOverlay));   // slot 1 (Main + side) is not chosen any more
        Assert.Equal(0, LayoutHotkeys.CurrentSlot(slots, 0, _ => false));
    }

    [Fact]
    public void A_target_matches_the_layout_in_use()
    {
        var layout = Presets.ForScreens(PresetKind.Overlay, 3, TestMonitors.Reference) with { Name = "My squad" };
        Assert.True(LayoutTarget.OfPreset(PresetKind.Overlay).Matches(layout, "My squad"));
        Assert.False(LayoutTarget.OfPreset(PresetKind.Grid).Matches(layout, "My squad"));
        Assert.True(LayoutTarget.OfSaved("my squad").Matches(layout, "My squad"));
        Assert.False(LayoutTarget.OfSaved("Raid").Matches(layout, "My squad"));
        Assert.True(LayoutTarget.OfPreset(PresetKind.Side).Matches(layout with { Preset = PresetKind.Dual }, null));
    }

    // ---------- the same placement as the picker ----------

    [Theory]
    [InlineData(PresetKind.Side, PresetKind.Overlay, 3)]
    [InlineData(PresetKind.Overlay, PresetKind.Grid, 5)]
    [InlineData(PresetKind.Grid, PresetKind.Side, 8)]
    public void A_hotkey_switch_and_a_picker_switch_give_the_same_placement(PresetKind from, PresetKind to, int clients)
    {
        var screens = TestMonitors.Reference;
        var current = Presets.ForScreens(from, clients, screens);
        current = current with { Slots = current.Slots.Select(s => s with { Name = $"Char{s.N}", Class = "mage" }).ToList() };
        var preset = Presets.ForScreens(to, clients, screens);

        // the hotkey: its target names the preset, which goes through the one rule the layout card uses (ApplyKind)
        var target = LayoutHotkeys.Slots(new Dictionary<int, string> { [1] = LayoutTarget.OfPreset(to).Id })[1];
        Assert.Equal(to, target.Preset);
        var byHotkey = current with { Preset = target.Preset, Slots = LayoutHotkeys.KeepSquad(current, Presets.ForScreens(target.Preset!.Value, clients, screens)) };
        var byPicker = current with { Preset = to, Slots = LayoutHotkeys.KeepSquad(current, preset) };

        Assert.Equal(LayoutEngine.Resolve(byPicker, screens).Select(p => p.Rect), LayoutEngine.Resolve(byHotkey, screens).Select(p => p.Rect));
        Assert.Equal(preset.Slots.Select(s => s.Z), byHotkey.Slots.Select(s => s.Z));   // on top as the layout says
        Assert.All(byHotkey.Slots.Take(clients), s => Assert.Equal($"Char{s.N}", s.Name));   // client 1 stays client 1 …
    }

    // ---------- the hard rules ----------

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WoWBoxer.Layouts.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    /// <summary>The code of the layout and swap hotkeys: none of it may activate a window or send input.</summary>
    public static TheoryData<string> FeatureFiles() =>
    [
        "src/WoWBoxer.Layouts.Core/LayoutHotkeys.cs",
        "src/WoWBoxer.Layouts.Core/Hotkeys.cs",
        "src/WoWBoxer.Layouts.Win32/GlobalHotkeys.cs",
        "src/WoWBoxer.Layouts.App/SwapHotkeyHost.cs",
        "src/WoWBoxer.Layouts.App/ViewModels/MainViewModel.LayoutHotkeys.cs",
        "src/WoWBoxer.Layouts.App/ViewModels/MainViewModel.Swap.cs",
    ];

    [Theory]
    [MemberData(nameof(FeatureFiles))]
    public void The_feature_never_activates_a_window_or_sends_input(string file)
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), file));
        foreach (var forbidden in new[] { "SetForegroundWindow", "SetActiveWindow", "SendInput", "keybd_event", "mouse_event", "SetFocus", "AttachThreadInput", "BringWindowToTop", "SwitchToThisWindow", "SetWindowsHookEx", "PostMessage(game", "SendMessage" })
            Assert.DoesNotContain(forbidden, code);
    }

    [Fact]
    public void No_source_file_sends_input_or_steals_focus()
    {
        var src = Path.Combine(RepoRoot(), "src");
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var code = File.ReadAllText(file);
            foreach (var forbidden in new[] { "SendInput", "keybd_event", "mouse_event", "SetWindowsHookEx" })
                Assert.False(code.Contains(forbidden + "("), $"{Path.GetFileName(file)} calls {forbidden}");
        }
    }

    [Fact]
    public void Hotkeys_are_registered_with_MOD_NOREPEAT()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "src/WoWBoxer.Layouts.Win32/GlobalHotkeys.cs"));
        Assert.Contains("MOD_NOREPEAT = 0x4000", code);
        Assert.Contains("RegisterHotKey(hwnd, id, Flags(key)", code);
        Assert.Contains("=> (uint)key.Modifiers | MOD_NOREPEAT", code);
    }
}
