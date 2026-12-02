using System.Text.RegularExpressions;

namespace MomExtract;

/// <summary>
/// Maps every unit record to its small status icon (`UNITS1`/`UNITS2` "STATFIG" frames).
///
/// The mapping is one addition: **icon = record index + 29**, splitting across the two
/// archives at 120.
///
/// Where the 29 comes from, and why it is trustworthy: the icon set opens with the 35 hero
/// pictures, then Trireme, Galley, Catapult and Warship in that order, then the races -
/// barbarians (7 units), beastmen (11), dark elves (9) and so on - in the same order and
/// with the same counts as the unit records. The first race record (index 11, a barbarian
/// spearman) therefore lands on icon 40, which is the first race icon.
///
/// Independent check: the settlers icon appears ten times byte-identically in `UNITS1`
/// (frames 45, 54, 63, 74, 83, 88, 94, 101, 112, 119). Every one of the ten Settlers records
/// below icon 121 lands exactly on one of them - the ten are the settlers of the ten races
/// whose icons fit in `UNITS1`.
///
/// `UNITS1` holds 120 frames (icons 1..120, through the klackons) and `UNITS2` the rest,
/// continuing the numbering: UNITS2 frame 7 is a dragon turtle, which is the seventh
/// lizardman unit. The heroes not in the unit table occupy icons 1..28.
/// </summary>
public static class UnitIconTable
{
    private const int FirstUnitIcon = 29;
    private const int Units1Frames = 120;

    public sealed record Icon(int Record, string Name, string UnitId, int RaceId, string Archive, int Frame);

    public static string Slug(string name) =>
        Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');

    public static List<Icon> Decode(List<UnitTable.Unit> records)
    {
        var icons = new List<Icon>(records.Count);
        foreach (var unit in records)
        {
            int global = unit.Index + FirstUnitIcon;
            bool inFirst = global <= Units1Frames;
            icons.Add(new Icon(
                Record: unit.Index,
                Name: unit.Name,
                UnitId: Slug(unit.Name),
                RaceId: unit.RealmByte,
                Archive: inFirst ? "UNITS1" : "UNITS2",
                Frame: inFirst ? global : global - Units1Frames));
        }
        return icons;
    }

    /// <summary>The atlas frame name for a number, matching the extractor's naming.</summary>
    public static string FrameName(string archive, int frame)
    {
        string prefix = archive == "UNITS2" ? "STATFIG2" : "STATFIG1";
        return frame <= 1 ? prefix : $"{prefix}_{frame}";
    }

}
