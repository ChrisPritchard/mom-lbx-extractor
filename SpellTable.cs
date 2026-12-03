using System.Buffers.Binary;
using System.Text;

namespace MomExtract;

/// <summary>
/// Decodes SPELLDAT.LBX into a spell table.
///
/// Record layout (36 bytes each, 215 records), reverse-engineered from the data and
/// cross-checked against the original Spellbook text:
///
///   0..19  name (Latin-1, NUL padded)
///   20     unused (always 0)
///   21     spell TYPE: 0=summoning, 1/15=unit enchantment, 2/3=city enchantment,
///                       9=global enchantment, 10=combat enchantment, 4/5/6=instant,
///                       13/14/16=combat creature enchantment (verified against the
///                       Spellbook's own category for all 126 parseable spells)
///   22     sub-index (spell slot inside its realm; unused for now)
///   23     realm        0=Nature 1=Sorcery 2=Chaos 3=Life 4=Death 5=Arcane
///   24     spell kind   1=overland 0/2=unit enchantment 4=instant overland
///                       3=combat enchantment 5=special 254/255=combat
///   25     unused (always 0)
///   26..27 casting cost (mana)          - verified: Spell of Mastery = 5000
///   28..29 research cost (points)       - verified: Spell of Mastery = 60000
///   30..31 effect family id             - the game's own effect dispatch id
///   32..33 effect parameter             - summon unit id for summoning spells,
///                                         otherwise ability/flag bits
///   34..35 trailing flags (unused for now)
///
/// Verification performed against reference/text/spellbook.txt: realm matches for
/// every paired spell, and casting cost matches for 122 of 126 (the four mismatches
/// are spells whose description sits next to another's in the PDF, so the parse, not
/// the data, is wrong). Rarity is derived from the research cost using the manual's
/// published bands ("Common 20-250, uncommon 300-800, rare 880-1700, very rare
/// 1850-6000").
/// </summary>
public static class SpellTable
{
    private static readonly string[] Realms = { "Nature", "Sorcery", "Chaos", "Life", "Death", "Arcane" };

    /// <summary>Effect-family ids that mean "summon the creature in the parameter".</summary>
    private const int SummonFamilyMin = 100, SummonFamilyMax = 110;

    /// <summary>Unit ids start here; ability flags are all small bit values.</summary>
    private const int FirstSummonUnitId = 50;

    public sealed record Spell(
        int Index, string Name, string Realm, string Rarity, bool Combat, int Kind, int Type,
        int CastingCost, int ResearchCost, int EffectFamily, int EffectParam, int Flags,
        int? SummonUnit, string Raw);

    public static List<Spell> Decode(IReadOnlyList<byte[]> records)
    {
        var spells = new List<Spell>();
        for (int i = 0; i < records.Count; i++)
        {
            var r = records[i];
            if (r.Length < 36)
                continue;

            string name = Encoding.Latin1.GetString(r, 0, 20).Split('\0')[0].Trim();
            if (name.Length == 0 || name == "None")
                continue;

            int realm = r[23];
            string realmName = realm >= 0 && realm < Realms.Length ? Realms[realm] : "Arcane";

            int kind = r[24];
            bool combat = kind is 254 or 255 or 3;

            int cast = BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(26));
            int research = BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(28));
            int family = BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(30));
            int param = BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(32));
            int flags = BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(34));

            bool summon = family is >= SummonFamilyMin and <= SummonFamilyMax
                          || (param >= FirstSummonUnitId && param < 512 && !combat);
            int? summonUnit = summon && param >= FirstSummonUnitId ? param : null;

            spells.Add(new Spell(i, name, realmName, RarityOf(research), combat, kind, r[21],
                cast, research, family, param, flags, summonUnit, Convert.ToHexString(r)));
        }
        return spells;
    }

    /// <summary>Rarity from the research cost, using the bands printed in the manual
    /// ("Spell Research").</summary>
    private static string RarityOf(int research) => research switch
    {
        < 300 => "Common",
        < 880 => "Uncommon",
        < 1850 => "Rare",
        _ => "VeryRare",
    };

}
