namespace WoWBoxer.Layouts.Core;

/// <summary>Whether the WoWBoxer AddOn fits the action bars in a window and, if not, what is missing.</summary>
public enum AddonState
{
    /// <summary>No trace of the AddOn: install it.</summary>
    Missing,
    /// <summary>The AddOn runs but is older than 1.3.0, the first version that fits the bars.</summary>
    Old,
    /// <summary>It fits the bars on another WoW account of this install, but has not been seen on this one yet.</summary>
    NotSeen,
    /// <summary>Setup › Fit action bars is off (or Bartender4, Dominos … owns the bars).</summary>
    Off,
    /// <summary>The player chose another Edit Mode layout, so the AddOn paused its own until the setting is ticked again.</summary>
    Paused,
    /// <summary>It fits the bars.</summary>
    On,
}

/// <summary>
/// What to tell a player whose window needs the AddOn (#help 2026-12-15, Tore Andre: "Needs the AddOn" although it was
/// installed). The AddOn's <c>bridge.barFit</c> is <c>"addon"</c> while it fits the bars, <c>false</c> when the setting
/// is off, paused or another bar add-on owns the bars, and missing before 1.3.0 (wowboxer-addon <c>docs/bridge.md</c>).
/// </summary>
public static class AddonAdvice
{
    /// <summary>The state of one account. <paramref name="others"/>: every account of the install.</summary>
    public static AddonState Of(AccountBars? account, IEnumerable<AccountBars> others)
    {
        if (account?.AddonFit is { } fit)
            return fit.Addon ? AddonState.On : fit.Mode == "paused" ? AddonState.Paused : AddonState.Off;
        // add-ons are installed once for every account: a newer one anywhere means this account was not played since
        if (others.Any(a => a.AddonFit is not null)) return AddonState.NotSeen;
        return account?.AddonSeen == true ? AddonState.Old : AddonState.Missing;
    }

    /// <summary>The state when no account is picked for a window (any of them can be in it): the first thing to put right.</summary>
    public static AddonState OfAny(IReadOnlyCollection<AccountBars> accounts)
    {
        if (accounts.Count == 0) return AddonState.Missing;
        var states = accounts.Select(a => Of(a, accounts)).ToHashSet();
        foreach (var s in new[] { AddonState.Off, AddonState.Paused, AddonState.Old, AddonState.NotSeen, AddonState.Missing })
            if (states.Contains(s)) return s;
        return AddonState.On;
    }

    /// <summary>The short label on the map.</summary>
    public static string Short(AddonState state) => state switch
    {
        AddonState.Old => "Update the AddOn",
        AddonState.NotSeen => "AddOn: not seen yet",
        AddonState.Off => "AddOn: bar fit is off",
        AddonState.Paused => "AddOn: bar fit paused",
        AddonState.On => "AddOn fits bars",
        _ => "Needs the AddOn",
    };

    /// <summary>What to do, in one or two sentences ("" when it is on).</summary>
    public static string Text(AddonState state) => state switch
    {
        AddonState.Missing => "Install the WoWBoxer AddOn – it fits the bars in each window.",
        AddonState.Old => "Update the WoWBoxer AddOn to 1.3.0 or newer – from that version it fits the bars in each window.",
        AddonState.NotSeen => "The WoWBoxer AddOn can fit them, but WoWBoxer has not seen it on this window's WoW account yet: pick the account in Your squad (▾), log in there once with the AddOn on, then /reload or log out.",
        AddonState.Off => "The WoWBoxer AddOn is installed, but its bar fit is off: in game turn on Setup › Fit action bars, then /reload. (It stays off while Bartender4, Dominos or another bar add-on owns the bars.)",
        AddonState.Paused => "The WoWBoxer AddOn paused its bar fit because another Edit Mode layout was picked: in game untick and tick Setup › Fit action bars, then /reload.",
        _ => "",
    };
}
