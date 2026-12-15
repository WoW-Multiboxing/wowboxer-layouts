using System.Globalization;
using System.Text.Json;

namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>The supporter thank-you: every name in the website's file, as plain text, and nothing that is not in it.</summary>
public sealed class SupporterTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wbx-supporters-" + Guid.NewGuid().ToString("N"));
    private DateTime _now = DateTime.UtcNow;

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static string Json(params string[] names) =>
        JsonSerializer.Serialize(new { updated = "2026-12-15T12:00:00Z", supporters = names.Select(n => new { name = n }) });

    private DailyFile File_() => new(_folder, "supporters.json", SupporterList.MaxFileLength, () => _now);
    private static bool Usable(string json) => SupporterList.Parse(json) is not null;

    [Fact]
    public void Reads_every_name_in_the_files_order_twins_too() =>
        Assert.Equal(["Mirabel", "Teapot", "a kind stranger", "a kind stranger"], SupporterList.Parse(Json("Mirabel", "Teapot", "a kind stranger", "a kind stranger")));

    [Fact]
    public void Many_names_are_all_there()
    {
        var names = Enumerable.Range(1, 1500).Select(i => $"Supporter {i}").ToArray();
        Assert.Equal(names, SupporterList.Parse(Json(names)));
    }

    [Fact]
    public void An_empty_list_is_a_list_and_shows_nothing()
    {
        Assert.Empty(SupporterList.Parse(Json())!);
        Assert.Equal(SupporterMotion.None, SupporterRoll.Motion(0, true, true));
        Assert.Equal(SupporterMotion.None, SupporterRoll.Motion(0, false, false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<!DOCTYPE html><html>Page not found</html>")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{ "supporters": "Mirabel" }""")]
    public void Anything_else_is_not_a_supporters_file(string? json) => Assert.Null(SupporterList.Parse(json));

    [Fact]
    public void Broken_entries_are_left_out_the_others_stay() =>
        Assert.Equal(["Mirabel", "Teapot"], SupporterList.Parse("""
            { "supporters": [ { "name": "Mirabel" }, { "name": 5 }, "x", null, { "amount": 5 }, { "name": "  " }, { "name": "\ud800" }, { "name": "Teapot", "amount": 5 } ] }
            """));

    [Theory]
    [InlineData("  Mirabel \r\n\t Hood ", "Mirabel Hood")]
    [InlineData("<b>Mirabel</b> {Binding X}", "<b>Mirabel</b> {Binding X}")]   // plain text: shown as typed
    [InlineData("\u202Enibor\u202C", "nibor")]                             // a direction override cannot turn the line around
    [InlineData("Mira\u200Bbel\u0007", "Mirabel")]
    [InlineData("Zoë Łukasz 李雷", "Zoë Łukasz 李雷")]
    [InlineData("\u0301\u200B", "")]
    public void Names_become_one_line_of_plain_text(string name, string shown) => Assert.Equal(shown, SupporterList.Clean(name));

    [Fact]
    public void Long_names_are_cut_between_whole_characters()
    {
        var max = new string('W', SupporterList.MaxNameLength);
        Assert.Equal(max, SupporterList.Clean(max));
        Assert.Equal(new string('W', SupporterList.MaxNameLength - 1) + "…", SupporterList.Clean(max + "W"));

        var emoji = SupporterList.Clean(string.Concat(Enumerable.Repeat("😀", 100)));
        Assert.Equal(SupporterList.MaxNameLength, new StringInfo(emoji).LengthInTextElements);
        Assert.EndsWith("😀…", emoji);

        Assert.True(SupporterList.Clean("Z" + new string('\u0301', 500)).Length <= 4);   // piled-up accents
    }

    [Theory]
    [InlineData(3, true, true, SupporterMotion.Roll)]
    [InlineData(1, true, true, SupporterMotion.Roll)]
    [InlineData(3, false, true, SupporterMotion.Fade)]   // Windows' "Animation effects" off
    [InlineData(3, true, false, SupporterMotion.Fade)]   // the app's Animations off
    [InlineData(1, false, true, SupporterMotion.Still)]
    public void Rolls_only_with_animations_on(int names, bool windows, bool app, SupporterMotion motion) => Assert.Equal(motion, SupporterRoll.Motion(names, windows, app));

    [Fact]
    public void A_round_never_shows_a_name_twice_at_once_and_is_slow()
    {
        Assert.Equal(1400, SupporterRoll.Round(200, 1400));                          // short list: once per line
        Assert.Equal(5000 + SupporterRoll.Gap, SupporterRoll.Round(5000, 1400));     // long list: the whole list, then again
        Assert.Equal(TimeSpan.FromSeconds(100), SupporterRoll.RoundTime(3000));
    }

    [Fact]
    public async Task Is_asked_for_once_a_day_also_after_a_failed_try()
    {
        var asked = 0;
        Task<string> Get() { asked++; return Task.FromResult(Json("Mirabel")); }
        Task<string> Offline() { asked++; throw new HttpRequestException("offline"); }

        Assert.Null(await File_().RefreshAsync(Offline, Usable));
        Assert.Null(await File_().RefreshAsync(Get, Usable));
        Assert.Equal(1, asked);
        Assert.Null(File_().Cached());

        _now += TimeSpan.FromHours(25);
        Assert.NotNull(await File_().RefreshAsync(Get, Usable));
        Assert.Equal(2, asked);
        Assert.Equal(["Mirabel"], SupporterList.Parse(File_().Cached()));
    }

    [Fact]
    public async Task Offline_or_a_broken_answer_keeps_the_last_list_for_14_days()
    {
        await File_().RefreshAsync(() => Task.FromResult(Json("Mirabel")), Usable);
        _now += TimeSpan.FromDays(2);
        Assert.Null(await File_().RefreshAsync(() => throw new TaskCanceledException(), Usable));
        _now += TimeSpan.FromDays(2);
        Assert.Null(await File_().RefreshAsync(() => Task.FromResult("<html>Page not found</html>"), Usable));
        _now += TimeSpan.FromDays(2);
        Assert.Null(await File_().RefreshAsync(() => Task.FromResult(new string(' ', SupporterList.MaxFileLength + 1)), Usable));
        Assert.Equal(["Mirabel"], SupporterList.Parse(File_().Cached(SupporterList.MaxAge)));

        _now += TimeSpan.FromDays(9);
        Assert.Null(File_().Cached(SupporterList.MaxAge));   // older than the 14 days the list stands for
    }

    [Fact]
    public async Task A_list_that_became_empty_takes_the_names_away()
    {
        await File_().RefreshAsync(() => Task.FromResult(Json("Mirabel")), Usable);
        _now += TimeSpan.FromDays(2);
        Assert.NotNull(await File_().RefreshAsync(() => Task.FromResult(Json()), Usable));
        Assert.Empty(SupporterList.Parse(File_().Cached(SupporterList.MaxAge))!);
    }
}
