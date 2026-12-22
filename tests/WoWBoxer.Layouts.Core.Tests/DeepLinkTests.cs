namespace WoWBoxer.Layouts.Core.Tests;

public class DeepLinkTests
{
    private static string Code() => ProfileJson.ToShareCode(Presets.Create(PresetKind.Side, 3, TestMonitors.Reference));

    [Fact]
    public void A_link_gives_its_code_which_imports()
    {
        var code = Code();
        var got = DeepLink.LayoutCode("wowboxer://layout/" + code);
        Assert.Equal(code, got);
        Assert.True(ProfileJson.CheckShareCode(got).Ok);
    }

    [Theory]
    [InlineData("\"wowboxer://layout/{0}/\"")]
    [InlineData("WOWBOXER://Layout/{0}")]
    [InlineData("wowboxer:///layout/{0}?from=site")]
    public void Quotes_case_slashes_and_query_are_ignored(string pattern) =>
        Assert.Equal(Code(), DeepLink.LayoutCode(string.Format(pattern, Code())));

    [Fact]
    public void Browser_escaping_is_undone()
    {
        var code = Code();
        Assert.Equal(code, DeepLink.LayoutCode("wowboxer://layout/" + Uri.EscapeDataString(code)));
    }

    [Theory]
    [InlineData("wowboxer://layout/")]
    [InlineData("wowboxer://layout/hello")]
    [InlineData("wowboxer://start/WBX1:abc")]
    [InlineData("https://wowboxer.com/layout/WBX1:abc")]
    [InlineData("--tray")]
    public void Other_links_give_nothing(string link) => Assert.Null(DeepLink.LayoutCode(link));

    [Fact]
    public void Huge_links_are_refused() => Assert.Null(DeepLink.LayoutCode("wowboxer://layout/WBX1:" + new string('A', DeepLink.MaxLength)));

    [Fact]
    public void Finds_the_link_among_arguments() =>
        Assert.Equal(Code(), DeepLink.FromArgs(["--tray", "wowboxer://layout/" + Code()]));
}
