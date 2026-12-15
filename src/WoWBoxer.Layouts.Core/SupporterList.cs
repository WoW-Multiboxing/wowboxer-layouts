using System.Globalization;
using System.Text;
using System.Text.Json;

namespace WoWBoxer.Layouts.Core;

/// <summary>
/// The names for the supporter thank-you, from the website's supporters.json (its address is "kofiSupporters" in
/// links.json): the last 14 days, already moderated there.
/// <code>{ "updated": "…", "supporters": [ { "name": "Mirabel" }, … ] }</code>
/// Every name in the file is shown, in its order, all the same; nothing is added. Names are plain text: control and
/// invisible characters are taken out and very long ones are cut.
/// </summary>
public static class SupporterList
{
    /// <summary>Longest name shown, in characters as the reader sees them (an accented letter or an emoji is one).</summary>
    public const int MaxNameLength = 32;

    /// <summary>More than this is not our file.</summary>
    public const int MaxFileLength = 256_000;

    /// <summary>The file covers 14 days, so a copy that could not be renewed for that long is not shown any more.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(14);

    /// <summary>The names in the file (an empty list is a valid answer); null when it is not a supporters file.</summary>
    public static IReadOnlyList<string>? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxFileLength) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("supporters", out var list) || list.ValueKind != JsonValueKind.Array) return null;
            var names = new List<string>();
            foreach (var entry in list.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String) continue;
                string text;
                try
                {
                    text = name.GetString()!;
                }
                catch (InvalidOperationException)
                {
                    continue;   // a broken \\u escape: this one name, not the whole list
                }
                if (Clean(text) is { Length: > 0 } clean) names.Add(clean);
            }
            return names;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>One line of plain text: no line breaks, control, invisible or direction characters, no piled-up accents, at most <see cref="MaxNameLength"/>.</summary>
    public static string Clean(string name)
    {
        var text = new StringBuilder();
        var marks = 0;
        foreach (var rune in name.EnumerateRunes())   // a broken surrogate comes out as U+FFFD
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (Rune.IsWhiteSpace(rune) || category == UnicodeCategory.Control)
            {
                if (text.Length > 0 && text[^1] != ' ') text.Append(' ');
                marks = 0;
                continue;
            }
            if (category is UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned || rune == Rune.ReplacementChar) continue;
            var isMark = category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;
            marks = isMark ? marks + 1 : 0;
            if (isMark && (marks > 3 || text.Length == 0)) continue;
            text.Append(rune.ToString());
        }
        var clean = text.ToString().Trim();
        var info = new StringInfo(clean);
        return info.LengthInTextElements <= MaxNameLength ? clean : info.SubstringByTextElements(0, MaxNameLength - 1).TrimEnd() + "…";
    }
}

/// <summary>How the thank-you line shows the names.</summary>
public enum SupporterMotion
{
    /// <summary>Empty list: no line.</summary>
    None,
    /// <summary>The names roll by, round and round.</summary>
    Roll,
    /// <summary>Animations are off: one name at a time, faded in and out.</summary>
    Fade,
    /// <summary>Animations are off and there is one name: it just stands there.</summary>
    Still,
}

/// <summary>The thank-you line's arithmetic, apart from its drawing.</summary>
public static class SupporterRoll
{
    /// <summary>Pixels per second: slow enough to read every name.</summary>
    public const double Speed = 30;

    /// <summary>Empty room between the last name and the first one of the next round.</summary>
    public const double Gap = 60;

    /// <summary>Without animations: how long one name stays.</summary>
    public static readonly TimeSpan NameTime = TimeSpan.FromSeconds(4);

    /// <summary>Rolls only when both Windows' "Animation effects" and the app's own Animations setting are on.</summary>
    public static SupporterMotion Motion(int names, bool windowsAnimations, bool appAnimations) =>
        names <= 0 ? SupporterMotion.None
        : windowsAnimations && appAnimations ? SupporterMotion.Roll
        : names == 1 ? SupporterMotion.Still : SupporterMotion.Fade;

    /// <summary>
    /// The length of one round. Two copies of the names, this far apart, make an endless line; a list shorter than the line
    /// takes the whole line, so no name is on it twice at the same time.
    /// </summary>
    public static double Round(double namesWidth, double lineWidth) => Math.Max(namesWidth + Gap, lineWidth);

    public static TimeSpan RoundTime(double round) => TimeSpan.FromSeconds(round / Speed);
}
