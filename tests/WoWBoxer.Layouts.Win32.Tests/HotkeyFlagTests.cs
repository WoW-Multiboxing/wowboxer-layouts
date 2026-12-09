using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.Win32.Tests;

/// <summary>Swap and layout hotkeys are registered with MOD_NOREPEAT: holding the keys fires once, not over and over.</summary>
public class HotkeyFlagTests
{
    public static TheoryData<string> AllDefaults() => [.. Hotkeys.Defaults.Keys, .. LayoutHotkeys.Defaults.Keys];

    [Theory]
    [MemberData(nameof(AllDefaults))]
    public void Every_default_hotkey_is_registered_with_MOD_NOREPEAT(string action)
    {
        var key = Hotkeys.Defaults.TryGetValue(action, out var k) ? k : LayoutHotkeys.Defaults[action];
        var flags = GlobalHotkeys.Flags(key);
        Assert.Equal(0x4000u, flags & GlobalHotkeys.MOD_NOREPEAT);
        Assert.Equal((uint)key.Modifiers, flags & 0xF);   // and exactly its own modifiers
    }
}
