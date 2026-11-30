using System.Text;

namespace WoWBoxer.Layouts.Core;

/// <summary>
/// Writes a small text file so that a power cut or crash leaves either the old file or the new one – never a file of
/// zero bytes (seen 2026-11-30: a layout and its draft written at 01:22 the night before were 1202 bytes of 0x00). The
/// text goes to "name.tmp", is flushed to the disk, and only then replaces the file (a rename).
/// </summary>
public static class SafeFile
{
    public static void WriteAllText(string path, string text)
    {
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = new UTF8Encoding(false).GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>A file that holds nothing but zero bytes: what an interrupted write leaves behind.</summary>
    public static bool IsZeroFilled(string path)
    {
        var bytes = File.ReadAllBytes(path);
        return bytes.Length > 0 && bytes.All(b => b == 0);
    }
}
