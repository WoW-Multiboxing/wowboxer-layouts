using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WoWBoxer.Layouts.App.Dev;

namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>"Reset to first start (Dev only)": what is reset, what is kept, and that the normal app does not have it.</summary>
public class DevResetTests
{
    /// <summary>Every other setting. A new setting must be put here or in DevReset.Keys (see Every_setting_is_either_reset_or_kept).</summary>
    private static readonly string[] Kept =
    [
        // layouts, drafts' choice, squad rows, hotkeys, paths
        "lastProfile", "accounts", "clientSlots", "gameExe", "battleNetExe",
        "swapHotkeys", "swapKeys", "swapScope", "swapOrder", "swapRemember", "swapPositions", "layoutHotkeys", "layoutKeys", "layoutSlots",
        "autoLayoutPerMonitorSetup", "layoutByMonitorSetup", "monitorSetupOrder",
        // original values WoWBoxer must be able to put back: losing them would leave Windows or WoW changed
        "hoverOriginal", "taskbarOriginal", "soundOriginals", "gpuOriginals", "uiScaleRestored",
        // the user's own choices
        "renameWindows", "streamerTitles", "checkForUpdates", "updateChannel", "experimental", "startPlacingOnOpen", "animations",
        "useFewerResourcesInTray", "autoFitActionBar", "showSlotOnNewWindows", "showSupporterThanks", "minimizeNotInUse",
        "restoreHoverOnExit", "turnHoverOffOnExit", "hideTaskbar", "soundFollows", "soundMode", "soundFollowerPercent", "soundMainPercent", "advancedEditing",
        "swapOnDropAdvanced", "snapEnabled", "showGrid", "lockAspect", "fillGap", "fillArrangement", "fillRows", "fillColumns",
        "fillByNumber", "fillAreaPercent", "startPlacingWhenClientAppears", "previewClients", "previewLeft", "previewTop",
        "keepWowOutOfEfficiency", "mainClientAboveNormal", "highPerformanceGpu",
    ];

    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
    private static string AppFile(string name) => File.ReadAllText(Path.Combine(Root(), "src", "WoWBoxer.Layouts.App", name));

    private static void WithFile(string? text, Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory("wbx-dev-reset").FullName;
        try
        {
            var file = Path.Combine(folder, "settings.json");
            if (text is not null) File.WriteAllText(file, text);
            test(file);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Resets_the_first_time_flags_and_keeps_everything_else()
    {
        var before = new JsonObject();
        foreach (var key in DevReset.Keys) before[key] = 7;
        foreach (var key in Kept) before[key] = new JsonObject { ["was"] = key + " æ – \"C:\\Games\"" };
        WithFile(before.ToJsonString(), file =>
        {
            Assert.True(DevReset.Apply(file));
            var after = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            Assert.Equal(Kept, after.Select(p => p.Key));
            Assert.All(Kept, key => Assert.True(JsonNode.DeepEquals(before[key], after[key]), key));
        });
    }

    [Fact]
    public void Layout_and_draft_files_are_not_touched() => WithFile("""{ "firstRunDone": true }""", file =>
    {
        var folder = Path.GetDirectoryName(file)!;
        foreach (var sub in new[] { "profiles", "drafts" })
        {
            Directory.CreateDirectory(Path.Combine(folder, sub));
            File.WriteAllText(Path.Combine(folder, sub, "a.json"), sub);
        }
        Assert.True(DevReset.Apply(file));
        Assert.Equal("profiles", File.ReadAllText(Path.Combine(folder, "profiles", "a.json")));
        Assert.Equal("drafts", File.ReadAllText(Path.Combine(folder, "drafts", "a.json")));
        Assert.Equal(3, Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length);
    });

    [Fact]
    public void No_settings_file_is_a_new_install_already() => WithFile(null, file =>
    {
        Assert.True(DevReset.Apply(file));
        Assert.False(File.Exists(file));
    });

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1]")]
    public void A_broken_file_is_left_as_it_was(string text) => WithFile(text, file =>
    {
        Assert.False(DevReset.Apply(file));
        Assert.Equal(text, File.ReadAllText(file));
    });

    [Fact]
    public void The_switch_is_found_and_taken_out()
    {
        string[] args = ["--tray", "--Reset-First-Start", "--pause"];
        Assert.True(DevReset.Wanted(args));
        Assert.Equal(["--tray", "--pause"], DevReset.Without(args));
        Assert.False(DevReset.Wanted(["--tray"]));
    }

    [Fact]
    public void Every_setting_is_either_reset_or_kept()
    {
        var source = AppFile("AppSettings.cs");
        source = source[..source.IndexOf("class ClientSlotMemory", StringComparison.Ordinal)];
        var settings = Regex.Matches(source, @"^    public (?!static)[^=\r\n(]+? (\w+) \{ get; set; \}", RegexOptions.Multiline)
            .Select(m => char.ToLowerInvariant(m.Groups[1].Value[0]) + m.Groups[1].Value[1..]).ToList();
        Assert.True(settings.Count > 50, "AppSettings.cs was not read");
        Assert.Equal(settings.Order(StringComparer.Ordinal), DevReset.Keys.Concat(Kept).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_normal_app_is_built_without_it()
    {
        Assert.Matches(@"<ItemGroup Condition=""'\$\(WbxDev\)' != 'true'"">\s*(<!--.*?-->\s*)?<Compile Remove=""Dev\\\*\*"" />", AppFile("WoWBoxer.Layouts.App.csproj"));
        foreach (var file in new[] { "App.xaml.cs", "MainWindow.xaml.cs", "MainWindow.xaml", Path.Combine("Views", "SettingsView.xaml.cs") })
        {
            var normal = Regex.Replace(AppFile(file), @"#if WBX_DEV.*?#endif", "", RegexOptions.Singleline);
            Assert.DoesNotContain("DevReset", normal);
            Assert.DoesNotContain("DevFirstStart", normal);
            Assert.DoesNotContain("DevKofiReset", normal);
        }
    }
}
