namespace MomExtract;

/// <summary>
/// The 35 heroes, in the order the art archives store them.
///
/// Evidence for the order:
///  - The game's 35-hero name list (from the archive's NAMES table) and the first 35
///    unique base names in the FIGURES* archives match this order exactly.
///  - The seven hero records in the unit table (Paladin, Black Knight, Elven Archer, Knight,
///    Necromancer, Chaos Warrior, Chosen) are the last seven heroes here and map to UNITS1
///    frames 29..35 via `icon = record + 29` (see UnitIconTable.cs).
///  - UNITS1 frames 1..28 are therefore the other 28 heroes, in this same order. The art
///    corroborates it (frame 1 is a red-bearded dwarf, frame 20 a golden rider, frame 25 a
///    dark-blue rider with a green flag).
///
/// The wiki's hero list is the independent cross-check:
/// https://masterofmagic.fandom.com/wiki/List_of_Heroes
///
/// `FIGURES2/X` is Mystic X. The wiki describes Mystic X as a blue-cloaked, hooded figure
/// whose green eyes glow, on a brown horse; `PORTRAIT/unknown` is the matching portrait.
/// </summary>
public static class HeroNames
{
    public const string Source = "https://masterofmagic.fandom.com/wiki/List_of_Heroes";

    public sealed record Hero(int Index, string Key, string Name);

    /// <summary>Archive order (0-based Index; UNITS1 frame = Index + 1).</summary>
    public static readonly Hero[] All =
    {
        new(0, "BRAX", "Brax"),
        new(1, "GUNTHER", "Gunther"),
        new(2, "ZALDRON", "Zaldron"),
        new(3, "B_SHAN", "B'Shan"),
        new(4, "RAKIR", "Rakir"),
        new(5, "VALANA", "Valana"),
        new(6, "BAHGTRU", "Bahgtru"),
        new(7, "SERENA", "Serena"),
        new(8, "SHURI", "Shuri"),
        new(9, "THERIA", "Theria"),
        new(10, "GREYFAIR", "Greyfairer"),
        new(11, "TAKI", "Taki"),
        new(12, "REYWIND", "Reywind"),
        new(13, "MALLEUS", "Malleus"),
        new(14, "TUMU", "Tumu"),
        new(15, "JAER", "Jaer"),
        new(16, "MARCUS", "Marcus"),
        new(17, "FANG-1", "Fang"),
        new(18, "MORGANA", "Morgana"),
        new(19, "AUREUS", "Aureus"),
        new(20, "SHIN_BO", "Shin Bo"),
        new(21, "SPYDER", "Spyder"),
        new(22, "SHALLA", "Shalla"),
        new(23, "YRAMRAG", "Yramrag"),
        new(24, "X", "Mystic X"),
        new(25, "AERIE", "Aerie"),
        new(26, "DETHSTRY", "Deth Stryke"),
        new(27, "ELANA", "Elana"),
        new(28, "ROLAND", "Roland"),
        new(29, "MORTU", "Mortu"),
        new(30, "ALORRA", "Alorra"),
        new(31, "HAROLD", "Sir Harold"),
        new(32, "RAVASHAK", "Ravashack"),
        new(33, "WARRAX", "Warrax"),
        new(34, "TORIN", "Torin"),
    };

    private static readonly Dictionary<string, Hero> ByKey =
        All.ToDictionary(h => h.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>Hero for a FIGURES entry base name ("BRAX", "X", "DETHSTRY"), or null.</summary>
    public static Hero? ForFigure(string entryName)
    {
        string key = BaseName(entryName);
        return ByKey.TryGetValue(key, out var hero) ? hero : null;
    }

    /// <summary>Hero for a UNITS1 frame name ("STATFIG1", "STATFIG1_2", ...).</summary>
    public static Hero? ForIconEntry(string entryName)
    {
        if (entryName.Equals("STATFIG1", StringComparison.OrdinalIgnoreCase))
            return All[0];
        const string prefix = "STATFIG1_";
        if (entryName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(entryName[prefix.Length..], out int frame)
            && frame >= 2 && frame <= All.Length)
            return All[frame - 1];
        return null;
    }

    /// <summary>Hero for a UNITS1 icon frame number (1..35), or null.</summary>
    public static Hero? ForIconFrame(int frame) =>
        frame >= 1 && frame <= All.Length ? All[frame - 1] : null;

    /// <summary>
    /// The hero a sheet entry depicts, when the archive name and entry identify one.
    /// Only the Mystic X portrait is mapped by class name; the other PORTRAIT entries
    /// are hero classes, not individual heroes, so they stay unnamed.
    /// </summary>
    public static string? Identify(string archive, string entryName)
    {
        if (archive.StartsWith("FIGURE", StringComparison.OrdinalIgnoreCase))
            return ForFigure(entryName)?.Name;
        if (archive.Equals("UNITS1", StringComparison.OrdinalIgnoreCase))
            return ForIconEntry(entryName)?.Name;
        if (archive.Equals("PORTRAIT", StringComparison.OrdinalIgnoreCase)
            && entryName.Equals("unknown", StringComparison.OrdinalIgnoreCase))
            return All[24].Name;
        return null;
    }

    private static string BaseName(string entryName)
    {
        int i = entryName.Length;
        while (i > 0 && char.IsDigit(entryName[i - 1]))
            i--;
        return i > 0 && i < entryName.Length && entryName[i - 1] == '_'
            ? entryName[..(i - 1)]
            : entryName;
    }
}
