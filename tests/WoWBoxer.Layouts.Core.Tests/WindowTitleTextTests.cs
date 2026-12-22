namespace WoWBoxer.Layouts.Core.Tests;

public class WindowTitleTextTests
{
    [Theory]
    [InlineData(WindowTitleStyle.Names, "Testpriest", "Priest", "WoW - Testpriest")]
    [InlineData(WindowTitleStyle.Names, "", "Priest", null)]
    [InlineData(WindowTitleStyle.Streamer, "Testpriest", "Priest", "WoWBoxer 2 – Priest")]
    [InlineData(WindowTitleStyle.Streamer, "Testpriest", null, "WoWBoxer 2")]
    [InlineData(WindowTitleStyle.Off, "Testpriest", "Priest", null)]
    public void Titles_per_style(WindowTitleStyle style, string name, string? cls, string? expected) =>
        Assert.Equal(expected, WindowTitleText.For(style, 2, name, cls));

    [Fact]
    public void Streamer_titles_never_show_the_name() =>
        Assert.DoesNotContain("Testpriest", WindowTitleText.For(WindowTitleStyle.Streamer, 1, "Testpriest", "Priest"));
}
