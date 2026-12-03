namespace MomExtract;

/// <summary>
/// Names for the fourteen fog-of-war edge masks stored in MAPBACK.LBX entries
/// 0-13. The game keeps the overland map entirely black until a tile has been
/// explored; once it has, it draws one of these 20x18 masks over the tile for
/// every neighbouring tile that is still unexplored, so the boundary between
/// explored and unexplored land is a fuzzy dithered edge instead of a hard tile
/// border.
///
/// The thirty-plus-year-old engine draws the opaque black interior of an
/// unexplored tile itself; the fourteen masks are the complete fog art in the
/// archives. The names follow the openMoM viewport mapping (fog_line_* and
/// fog_corner_*): a "line" is one orthogonal or diagonal boundary and a
/// "corner" is the pair of boundaries that meet on that corner.
/// </summary>
public static class FogOfWar
{
    public const string ArchiveName = "MAPBACK";

    private static readonly Dictionary<int, string> Names = new()
    {
        [0] = "fog line NE",
        [1] = "fog line SE",
        [2] = "fog line E",
        [3] = "fog line SW",
        [4] = "fog corner NW+SE",
        [5] = "fog line S",
        [6] = "fog corner SE",
        [7] = "fog line NW",
        [8] = "fog line N",
        [9] = "fog corner SW+NE",
        [10] = "fog corner NE",
        [11] = "fog line W",
        [12] = "fog corner NW",
        [13] = "fog corner SW",
    };

    public static bool IsFog(string archive, int entryIndex) =>
        string.Equals(archive, ArchiveName, StringComparison.OrdinalIgnoreCase)
        && Names.ContainsKey(entryIndex);

    public static string? Identify(string archive, int entryIndex) =>
        IsFog(archive, entryIndex) ? Names[entryIndex] : null;
}
