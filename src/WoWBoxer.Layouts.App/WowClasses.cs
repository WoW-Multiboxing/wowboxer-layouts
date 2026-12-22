using System.Windows.Media;

namespace WoWBoxer.Layouts.App;

/// <summary>A WoW class for colour accents (official class colours, as on the website). Names only, no Blizzard art.</summary>
public sealed record WowClass(string Id, string Name, Color Color)
{
    public SolidColorBrush Brush { get; } = Freeze(new SolidColorBrush(Color));

    private static SolidColorBrush Freeze(SolidColorBrush b)
    {
        b.Freeze();
        return b;
    }

    public override string ToString() => Name;
}

public static class WowClasses
{
    /// <summary>"No class set": shown as unknown in a neutral colour – the app never guesses a class.</summary>
    public static readonly WowClass Automatic = new("", "Unknown", Color.FromRgb(0x7A, 0x84, 0x99));

    public static readonly IReadOnlyList<WowClass> All =
    [
        new("warrior", "Warrior", Color.FromRgb(0xC6, 0x9B, 0x6D)),
        new("paladin", "Paladin", Color.FromRgb(0xF4, 0x8C, 0xBA)),
        new("hunter", "Hunter", Color.FromRgb(0xAA, 0xD3, 0x72)),
        new("rogue", "Rogue", Color.FromRgb(0xFF, 0xF4, 0x68)),
        new("priest", "Priest", Color.FromRgb(0xFF, 0xFF, 0xFF)),
        new("shaman", "Shaman", Color.FromRgb(0x00, 0x70, 0xDD)),
        new("mage", "Mage", Color.FromRgb(0x3F, 0xC7, 0xEB)),
        new("warlock", "Warlock", Color.FromRgb(0x87, 0x88, 0xEE)),
        new("druid", "Druid", Color.FromRgb(0xFF, 0x7C, 0x0A)),
    ];

    /// <summary>Classes the picker does not list (not in Classic), for names that come from the WoWBoxer AddOn.</summary>
    private static readonly IReadOnlyList<WowClass> Others =
    [
        new("deathknight", "Death Knight", Color.FromRgb(0xC4, 0x1E, 0x3A)),
        new("monk", "Monk", Color.FromRgb(0x00, 0xFF, 0x98)),
        new("demonhunter", "Demon Hunter", Color.FromRgb(0xA3, 0x30, 0xC9)),
        new("evoker", "Evoker", Color.FromRgb(0x33, 0x93, 0x7F)),
    ];

    /// <summary>The class for the AddOn's file token ("PALADIN", "DEATHKNIGHT"); null when unknown.</summary>
    public static WowClass? FromToken(string? token) =>
        token is null ? null : Find(token) ?? Others.FirstOrDefault(c => string.Equals(c.Id, token, StringComparison.OrdinalIgnoreCase));

    public static WowClass? Find(string? id) => All.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The slot's class colour, or the neutral "unknown" colour when no class is set.</summary>
    public static Color ColorFor(string? id) => (Find(id) ?? Automatic).Color;
}
