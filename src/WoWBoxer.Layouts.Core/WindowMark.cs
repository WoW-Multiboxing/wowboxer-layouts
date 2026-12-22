using System.Text;

namespace WoWBoxer.Layouts.Core;

/// <summary>What the WoWBoxer AddOn's window mark says about the character in a window. No name: only hashes.</summary>
/// <param name="Account">The AddOn's random number for the WoW account (saved in <c>WoWBoxerDB.bridge.window.id</c>).</param>
/// <param name="Character">24-bit hash of the character's name as its WTF folder is called ("Ann-Fox" on Forever).</param>
/// <param name="Class">The class file token ("PALADIN"); null when unknown.</param>
/// <param name="Slot">Place in the WoWBoxer squad (1 = leader); null = in no squad.</param>
public sealed record WindowMark(uint Account, int Character, string? Class, int Level, int? Slot);

/// <summary>
/// The window mark's code (<c>docs/window-identity.md</c>; drawn by the AddOn's <c>WindowMark.lua</c>): one row of 38
/// cells of 2×2 pixels in the top left corner of the game's picture. Each cell holds three bits (red, green, blue: off,
/// or a little on). Header black–all–black–red–green–blue, then version (4 bits), account (32), character (24), class
/// (4), level (7), slot (4), CRC-16 (16), 2 spare bits, and an "all" cell at the end. A picture that does not pass every
/// check gives nothing – never a guess.
/// </summary>
public static class WindowMarkCode
{
    public const int Version = 1, CellPixels = 2, Cells = 38, DataBits = 93;

    /// <summary>The corner that is enough for a mark at the usual place (any cell size and offset the reader accepts).</summary>
    public const int CornerWidth = Cells * MaxCell + MaxOffset, CornerHeight = 8;

    private const int MaxCell = 4, MaxOffset = 3, MinContrast = 12;
    private static readonly int[] Header = [0, 7, 0, 4, 2, 1];

    private static readonly string?[] Classes =
        [null, "WARRIOR", "PALADIN", "HUNTER", "ROGUE", "PRIEST", "DEATHKNIGHT", "SHAMAN", "MAGE", "WARLOCK", "MONK", "DRUID", "DEMONHUNTER", "EVOKER"];

    /// <summary>FNV-1a, 32 bits, over the UTF-8 bytes (the AddOn's <c>WM.hash</c>).</summary>
    public static uint Hash(string text)
    {
        var h = 2166136261u;
        foreach (var b in Encoding.UTF8.GetBytes(text)) h = unchecked((h ^ b) * 16777619u);
        return h;
    }

    /// <summary>The mark's hash of a character name (WTF folder name).</summary>
    public static int CharacterHash(string folderName) => (int)(Hash(folderName) & 0xFFFFFF);

    /// <summary>The 38 cells (0–7) for a mark: what the AddOn draws (for tests).</summary>
    public static int[] Encode(WindowMark mark)
    {
        var bits = new List<int>(DataBits);
        void Put(uint value, int count)
        {
            for (var i = count - 1; i >= 0; i--) bits.Add((int)(value >> i) & 1);
        }
        Put(Version, 4);
        Put(mark.Account, 32);
        Put((uint)mark.Character, 24);
        Put((uint)Math.Max(0, mark.Class is null ? 0 : Array.IndexOf(Classes, mark.Class)), 4);
        Put((uint)Math.Clamp(mark.Level, 0, 127), 7);
        Put((uint)(mark.Slot is >= 1 and <= 15 ? mark.Slot.Value : 0), 4);
        Put(Crc(bits, bits.Count), 16);
        Put(0, 2);
        return [.. Header, .. Enumerable.Range(0, DataBits / 3).Select(i => bits[3 * i] * 4 + bits[3 * i + 1] * 2 + bits[3 * i + 2]), 7];
    }

    /// <summary>
    /// Finds and reads the mark at the left edge of a picture (BGRA, top row first). The AddOn draws it at the very top
    /// left; other rows are tried for a letterboxed picture, other cell sizes for one that Windows is stretching.
    /// </summary>
    public static WindowMark? Read(ReadOnlySpan<byte> bgra, int width, int height)
    {
        if (width <= 0 || height <= 0 || bgra.Length < (long)width * height * 4) return null;
        for (var y = 0; y < height; y++)
            for (var x = 0; x <= MaxOffset; x++)
                for (var cell = CellPixels; cell <= MaxCell; cell++)
                    if (x + Cells * cell <= width && y + cell <= height && ReadAt(bgra, width, x, y, cell) is { } mark) return mark;
        return null;
    }

    private static WindowMark? ReadAt(ReadOnlySpan<byte> bgra, int width, int x, int y, int cell)
    {
        Span<int> off = stackalloc int[3], on = stackalloc int[3], half = stackalloc int[3];
        Average(bgra, width, x, y, cell, off);
        Average(bgra, width, x + cell, y, cell, on);
        for (var c = 0; c < 3; c++)
        {
            if (on[c] - off[c] < MinContrast) return null;   // nearly every place in a game picture ends here
            half[c] = (on[c] + off[c]) / 2;
        }
        Span<int> cells = stackalloc int[Cells], v = stackalloc int[3];
        for (var i = 0; i < Cells; i++)
        {
            Average(bgra, width, x + i * cell, y, cell, v);
            cells[i] = (v[0] > half[0] ? 4 : 0) + (v[1] > half[1] ? 2 : 0) + (v[2] > half[2] ? 1 : 0);
            if (i < Header.Length && cells[i] != Header[i]) return null;
        }
        if (cells[Cells - 1] != 7) return null;
        var bits = new int[DataBits];
        for (var i = 0; i < DataBits; i++) bits[i] = (cells[Header.Length + i / 3] >> (2 - i % 3)) & 1;
        var at = 0;
        uint Take(int count)
        {
            var value = 0u;
            for (var i = 0; i < count; i++) value = value << 1 | (uint)bits[at++];
            return value;
        }
        if (Take(4) != Version) return null;
        var account = Take(32);
        var character = (int)Take(24);
        var cls = (int)Take(4);
        var level = (int)Take(7);
        var slot = (int)Take(4);
        if (Crc(bits, at) != Take(16) || Take(2) != 0 || account == 0 || cls >= Classes.Length) return null;
        return new WindowMark(account, character, Classes[cls], level, slot == 0 ? null : slot);
    }

    /// <summary>The mean red, green and blue of a cell.</summary>
    private static void Average(ReadOnlySpan<byte> bgra, int width, int x, int y, int cell, Span<int> rgb)
    {
        rgb.Clear();
        for (var dy = 0; dy < cell; dy++)
            for (var dx = 0; dx < cell; dx++)
            {
                var i = ((y + dy) * width + x + dx) * 4;
                rgb[0] += bgra[i + 2];
                rgb[1] += bgra[i + 1];
                rgb[2] += bgra[i];
            }
        for (var c = 0; c < 3; c++) rgb[c] /= cell * cell;
    }

    /// <summary>CRC-16/CCITT-FALSE over the first <paramref name="count"/> bits.</summary>
    private static uint Crc(IReadOnlyList<int> bits, int count)
    {
        var crc = 0xFFFFu;
        for (var i = 0; i < count; i++)
        {
            var top = crc >> 15 & 1;
            crc = crc << 1 & 0xFFFF;
            if (top != (uint)bits[i]) crc ^= 0x1021;
        }
        return crc;
    }
}
