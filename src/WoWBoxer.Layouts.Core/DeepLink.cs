namespace WoWBoxer.Layouts.Core;

/// <summary>
/// Layout links from the website (backlog 14): <c>wowboxer://layout/WBX1:…</c>. A link only opens WoWBoxer's normal
/// import dialog with the code filled in and its preview – it never applies a layout by itself.
/// </summary>
public static class DeepLink
{
    public const string Scheme = "wowboxer";
    public const string Prefix = Scheme + "://";
    /// <summary>Longer than any real share code; a longer link is refused before it is read.</summary>
    public const int MaxLength = 16 * 1024;

    public static bool IsLink(string? arg) => arg is not null && arg.TrimStart('"').StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The WBX1 code in a link, or null when the link is not a layout link (unknown kind, no code, too long).</summary>
    public static string? LayoutCode(string? link)
    {
        if (link is null || link.Length > MaxLength) return null;
        var text = link.Trim().Trim('"');
        if (!text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;
        text = text[Prefix.Length..].TrimStart('/');
        const string kind = "layout/";
        if (!text.StartsWith(kind, StringComparison.OrdinalIgnoreCase)) return null;
        text = text[kind.Length..];
        try
        {
            text = Uri.UnescapeDataString(text);   // browsers may encode ":" and "+"
        }
        catch (UriFormatException)
        {
            return null;
        }
        text = text.Trim().TrimEnd('/');
        var query = text.IndexOfAny(['?', '#']);
        if (query >= 0) text = text[..query];
        return text.StartsWith(ProfileJson.SharePrefix, StringComparison.OrdinalIgnoreCase) && text.Length > ProfileJson.SharePrefix.Length ? text : null;
    }

    /// <summary>The first layout link among start arguments, or null.</summary>
    public static string? FromArgs(IEnumerable<string> args) => args.Where(IsLink).Select(LayoutCode).FirstOrDefault(c => c is not null);
}
