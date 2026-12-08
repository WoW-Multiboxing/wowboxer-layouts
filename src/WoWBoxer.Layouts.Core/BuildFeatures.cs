namespace WoWBoxer.Layouts.Core;

/// <summary>
/// Features that are in the code but switched off at build time (not a user setting – see
/// <see cref="ExperimentalFeatures"/> for those). Build with <c>-p:DefineConstants=OFFHAND_COMPANION</c> to turn one on.
/// </summary>
public static class BuildFeatures
{
    /// <summary>
    /// The WoWBoxer Offhand companion ("main window over both monitors" + the WoWBoxer Team Screen add-on's monitor data).
    /// Off since v0.7.3-beta.4 (owner, 2026-12-02): no checkbox, no canvas note, no CLI switch, no add-on data is written,
    /// and a saved layout whose main spans two monitors is placed on its own monitor. The code stays for the planned
    /// integration with the official Offhand add-on (docs/offhand.md).
    /// </summary>
    public static bool OffhandCompanion { get; } =
#if OFFHAND_COMPANION
        true;
#else
        false;
#endif
}
