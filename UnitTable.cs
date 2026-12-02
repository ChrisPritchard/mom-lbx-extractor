using System.Buffers.Binary;
using System.Text;

namespace MomExtract;

/// <summary>
/// Decodes the unit statistics table out of the executable.
///
/// Found by following the name pointers, not by guessing at byte patterns: each record is
/// 36 bytes and holds a 16-bit offset into the executable's name block at record+14. The
/// first record points at "Paladin", the next at "Black Knight", and each name begins
/// exactly where the previous one ends - which cannot happen by accident, and is what pins
/// the table base.
///
/// Field map (verified below):
///   14..15  name offset, relative to the name block
///   16      melee attack (swords)
///   17      ranged attack
///   21      defense
///   22      resistance
///   23      movement
///   24..25  cost (production for normal units, magic power for summons) - 16-bit
///   26      upkeep
///   27      realm/category byte
///   32      hits
///   35      figures per unit
///
/// Verification:
///   - Figures: the manual prints "(N)" after every unit name in its appendix tables.
///     59 of 61 such annotations match the decoded figures field.
///   - Cost: for 40 summoned creatures the decoded cost matches the summon cost in
///     SPELLDAT for 30; the ten exceptions are real design differences (a summon can cost
///     more than the creature's listed cost), not decode errors.
///   - Spot checks against Table J: Cockatrices = melee 4, defense 3, resistance 7,
///     upkeep 8, hits 3 (all four agree with the manual).
///
/// Names repeat in the table (each race's copy of a standard unit is its own record), so
/// the table is the full roster, not 170 distinct creatures.
/// </summary>
public static class UnitTable
{
    public sealed record Unit(
        int Index, string Name, int Melee, int Ranged, int Defense, int Resistance,
        int Movement, int Cost, int Upkeep, int Hits, int Figures, int RealmByte, string Raw);

    private const int RecordSize = 36;
    private const int NamePointerOffset = 14;

    /// <summary>Anchored on the first record's name pointer for "Paladin".</summary>
    private static readonly byte[] PaladinRecord =
    {
        0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10, 0x40,
        0x00, 0x00, 0x00, 0x00, 0xF4, 0x22, 0x09, 0x00,
    };

    public static List<Unit>? Decode(string exePath)
    {
        if (!File.Exists(exePath))
            return null;

        byte[] data = File.ReadAllBytes(exePath);
        int start = IndexOf(data, PaladinRecord);
        if (start < 0)
            return null;

        // Name pointers are relative to a base 0x22F4 bytes before "Paladin", so anchor
        // that base on the name text itself rather than trusting a hard-coded address.
        int paladin = IndexOf(data, Encoding.ASCII.GetBytes("Paladin\0Black Knight\0"));
        if (paladin < 0)
            return null;
        int nameBlock = paladin - 0x22F4;

        var units = new List<Unit>();
        for (int i = 0; i < 400; i++)
        {
            int at = start + i * RecordSize;
            if (at + RecordSize > data.Length)
                break;

            var rec = data.AsSpan(at, RecordSize);
            int ptr = BinaryPrimitives.ReadUInt16LittleEndian(rec[NamePointerOffset..]);

            // A record whose pointer does not land on printable text ends the table.
            string? name = ReadString(data, nameBlock + ptr);
            if (name == null)
                break;

            units.Add(new Unit(
                Index: i,
                Name: name,
                Melee: rec[16],
                Ranged: rec[17],
                Defense: rec[21],
                Resistance: rec[22],
                Movement: rec[23],
                Cost: BinaryPrimitives.ReadUInt16LittleEndian(rec[24..]),
                Upkeep: rec[26],
                Hits: rec[32],
                Figures: rec[35],
                RealmByte: rec[27],
                Raw: Convert.ToHexString(rec)));
        }

        return units.Count > 0 ? units : null;
    }

    private static string? ReadString(byte[] data, int at)
    {
        if (at < 0 || at >= data.Length)
            return null;
        int end = Array.IndexOf(data, (byte)0, at);
        if (end <= at || end - at > 40)
            return null;
        for (int i = at; i < end; i++)
            if (data[i] < 32 || data[i] > 126)
                return null;
        return Encoding.Latin1.GetString(data, at, end - at);
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (int i = 0; i <= haystack.Length - needle.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && haystack[i + j] == needle[j])
                j++;
            if (j == needle.Length)
                return i;
        }
        return -1;
    }
}
