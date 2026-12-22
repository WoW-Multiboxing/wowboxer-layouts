namespace WoWBoxer.Layouts.Core;

/// <summary>A risky feature that ships switched off (Settings › Experimental) until it has proven itself.</summary>
/// <param name="Id">Stable id kept in settings.json; never reuse an id for a different feature.</param>
public sealed record ExperimentalFeature(string Id, string Title, string Description);

/// <summary>
/// Feature flags (docs/release-process.md). A new risky feature is registered here, checks <see cref="IsOn(IEnumerable{string}?, string)"/>
/// before it does anything, and is off for everyone until the user switches it on – so it can be switched off again
/// without a release. When it has proven itself, the check and the entry are removed (it becomes a normal feature).
/// </summary>
public static class ExperimentalFeatures
{
    /// <summary>Every experimental feature in this build, in the order Settings lists them. Empty = nothing to try.</summary>
    public static IReadOnlyList<ExperimentalFeature> All { get; } =
    [
        new("live-previews", "Live previews",
            "A small always-on-top WoWBoxer window with live pictures of your followers (or the windows you tick below), each with its name and class colour – Windows' own window thumbnails. View only: a click on it does nothing, it never takes the focus and nothing is sent to the game. Drag it where you like."),
    ];

    public static bool IsOn(IEnumerable<string>? enabled, string id) => IsOn(enabled, id, All);

    /// <summary>On only if the user switched it on and this build still has it (a removed feature is simply off).</summary>
    public static bool IsOn(IEnumerable<string>? enabled, string id, IReadOnlyList<ExperimentalFeature> known) =>
        enabled is not null
        && known.Any(f => string.Equals(f.Id, id, StringComparison.Ordinal))
        && enabled.Contains(id, StringComparer.Ordinal);

    /// <summary>The enabled list after switching <paramref name="id"/> on or off (no duplicates, unknown ids kept so a downgrade/upgrade does not lose them).</summary>
    public static List<string> Set(IEnumerable<string>? enabled, string id, bool on)
    {
        var list = (enabled ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToList();
        list.RemoveAll(x => string.Equals(x, id, StringComparison.Ordinal));
        if (on) list.Add(id);
        return list;
    }
}
