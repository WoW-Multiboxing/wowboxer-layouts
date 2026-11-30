namespace WoWBoxer.Layouts.Core.Tests;

/// <summary>Saving never leaves a half-written file, and a zero-filled one (an interrupted save) is named as such.</summary>
public class SafeFileTests
{
    [Fact]
    public void Writes_replaces_and_leaves_no_temp_file()
    {
        var dir = Directory.CreateTempSubdirectory("wbx-safefile-").FullName;
        try
        {
            var path = Path.Combine(dir, "a.json");
            SafeFile.WriteAllText(path, "{\"x\":1}");
            SafeFile.WriteAllText(path, "{\"x\":2}");
            Assert.Equal("{\"x\":2}", File.ReadAllText(path));
            Assert.Equal(["a.json"], Directory.GetFiles(dir).Select(Path.GetFileName));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_zero_filled_layout_is_reported_as_an_interrupted_save()
    {
        var dir = Directory.CreateTempSubdirectory("wbx-safefile-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "Trio.json"), new byte[1202]);
            var errors = new List<string>();
            Assert.Empty(new ProfileStore(dir).LoadAll(errors));
            Assert.Contains("only zero bytes", Assert.Single(errors));
            Assert.True(SafeFile.IsZeroFilled(Path.Combine(dir, "Trio.json")));
        }
        finally { Directory.Delete(dir, true); }
    }
}
