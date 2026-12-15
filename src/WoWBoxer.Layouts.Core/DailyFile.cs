namespace WoWBoxer.Layouts.Core;

/// <summary>
/// A small file from the website that the app asks for at most once a day and keeps on this PC: links.json and
/// supporters.json. "name.checked" next to it says when the website was last asked – also after a failed try, so it is
/// never asked more than once a day. Offline, the copy on this PC stays.
/// </summary>
public sealed class DailyFile(string folder, string name, int maxLength, Func<DateTime>? clock = null)
{
    private readonly Func<DateTime> _clock = clock ?? (() => DateTime.UtcNow);

    private string CacheFile => Path.Combine(folder, name);
    private string CheckedFile => Path.ChangeExtension(CacheFile, ".checked");

    /// <summary>The copy on this PC; null when there is none, or when it was last read longer than <paramref name="maxAge"/> ago.</summary>
    public string? Cached(TimeSpan? maxAge = null)
    {
        try
        {
            if (!File.Exists(CacheFile)) return null;
            if (maxAge is { } max && _clock() - File.GetLastWriteTimeUtc(CacheFile) > max) return null;
            return File.ReadAllText(CacheFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Asks the website with <paramref name="get"/> if that was not done in the last 24 hours, and keeps the answer when it
    /// is small enough and <paramref name="usable"/>. Null when nothing new was read; quiet when offline.
    /// </summary>
    public async Task<string?> RefreshAsync(Func<Task<string>> get, Func<string, bool>? usable = null)
    {
        try
        {
            if (File.Exists(CheckedFile) && _clock() - File.GetLastWriteTimeUtc(CheckedFile) < TimeSpan.FromDays(1)) return null;
            Directory.CreateDirectory(folder);
            File.WriteAllText(CheckedFile, _clock().ToString("O"));
            var text = await get();
            if (text.Length > maxLength || usable?.Invoke(text) == false) return null;   // not our small file
            File.WriteAllText(CacheFile, text);
            return text;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            return null;   // offline, or the file is not on the website: keep what we have
        }
    }
}
