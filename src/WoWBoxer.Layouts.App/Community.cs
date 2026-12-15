using System.IO;
using System.Net.Http;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// The community links (Discord, Discord help, YouTube, website, Ko-fi) and the supporter names. The links are compiled in,
/// and replaced by the website's <see cref="LinksUrl"/>; the names come only from the file that links.json points to
/// ("kofiSupporters"). Each file is read at most once a day and kept on this PC. Plain web requests that send nothing; they
/// follow the "Check for updates" switch, so switching that off means no network at all.
/// </summary>
internal static class Community
{
    public const string LinksUrl = "https://wowboxer.com/links.json";

    private static string Folder => Demo.On ? Path.Combine(Demo.Root, "local") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WoWBoxer", AppFlavor.DataFolder);
    private static DailyFile LinksFile => new(Folder, "links.json", 16_000);
    private static DailyFile SupportersFile => new(Folder, "supporters.json", SupporterList.MaxFileLength);

    public static CommunityLinks Links { get; private set; } = LinksFile.Cached() is { } json ? CommunityLinks.Parse(json) : CommunityLinks.Defaults;

    /// <summary>The names for the thank-you line and About, in the file's order. Empty without a list.</summary>
    public static IReadOnlyList<string> Supporters { get; private set; } = CachedSupporters();

    public static event Action? SupportersChanged;

    private static IReadOnlyList<string> CachedSupporters() =>
        Links.Supporters.Length == 0 ? [] : SupporterList.Parse(SupportersFile.Cached(SupporterList.MaxAge)) ?? [];

    /// <summary>Reads links.json and then the supporters file, each if it was not asked for in the last 24 hours. Quiet when offline.</summary>
    public static async Task RefreshAsync(bool allowed)
    {
        if (!allowed) return;
        if (await LinksFile.RefreshAsync(() => GetAsync(LinksUrl, 16_000)) is { } links) Links = CommunityLinks.Parse(links);
        if (Links.Supporters.Length > 0)
            await SupportersFile.RefreshAsync(() => GetAsync(Links.Supporters, SupporterList.MaxFileLength), json => SupporterList.Parse(json) is not null);
        var names = CachedSupporters();
        if (names.SequenceEqual(Supporters)) return;
        Supporters = names;
        SupportersChanged?.Invoke();
    }

    private static async Task<string> GetAsync(string url, int maxLength)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = maxLength * 4L };
        return await http.GetStringAsync(url);
    }

    /// <summary>"--demo --supporters FILE": a supporters file from this PC, to look at the thank-you line without the website.</summary>
    public static void UseDemoFile(string path)
    {
        if (Demo.On) Supporters = SupporterList.Parse(File.ReadAllText(path)) ?? [];
    }
}
