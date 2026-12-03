using System.Text;
using System.Text.Json;

namespace MomExtract;

/// <summary>
/// Builds the combined game-stat file (`sheet/mom_stats.json`) from the original
/// archives and MAGIC.EXE. This is deliberately separate from the sprite mapping:
/// the sheet JSON says where a picture is, this file says what the rule data is.
///
/// Only decoded fields are emitted. The unit table, building offsets, TERRSTAT
/// layout and spell layout are the verified layouts for the original data;
/// nothing here is inferred from a name.
/// </summary>
public static class StatsBuilder
{
    /// <summary>
    /// Status-icon labels for the sheet: "UNITS1:28" (entry index) -> unit name.
    /// Hero frames 1..35 are resolved separately by HeroNames; this covers the
    /// roster icons that follow them.
    /// </summary>
    public static Dictionary<string, string>? BuildIconLabels(string dataDir)
    {
        string? exe = FindExe(dataDir);
        var units = exe != null ? UnitTable.Decode(exe) : null;
        if (units == null)
            return null;

        var icons = UnitIconTable.Decode(units);
        var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < icons.Count && i < units.Count; i++)
            labels.TryAdd($"{icons[i].Archive}:{icons[i].Frame - 1}", units[i].Name);
        return labels;
    }

    public static (string Path, int Units, int Buildings, int TerrainTypes, int Spells) Write(
        string outDir, string dataDir, IReadOnlyList<string> lbxFiles)
    {
        var archives = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in lbxFiles)
        {
            string name = Path.GetFileNameWithoutExtension(file);
            archives.TryAdd(name, file);
        }

        string? exe = FindExe(dataDir);
        var units = exe != null ? UnitTable.Decode(exe) : null;
        var icons = units != null ? UnitIconTable.Decode(units) : new List<UnitIconTable.Icon>();
        var roster = exe != null ? UnitNames.Decode(exe) : null;

        var unitRecords = new List<object>();
        if (units != null)
        {
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                var icon = i < icons.Count ? icons[i] : null;
                string? hero = icon is { Archive: "UNITS1" }
                    ? HeroNames.ForIconFrame(icon.Frame)?.Name
                    : null;
                string? iconKey = icon == null
                    ? null
                    : $"{icon.Archive}:{UnitIconTable.FrameName(icon.Archive, icon.Frame)}";

                unitRecords.Add(new
                {
                    index = u.Index,
                    name = u.Name,
                    hero,
                    icon = iconKey,
                    melee = u.Melee,
                    ranged = u.Ranged,
                    defense = u.Defense,
                    resistance = u.Resistance,
                    movement = u.Movement,
                    cost = u.Cost,
                    upkeep = u.Upkeep,
                    hits = u.Hits,
                    figures = u.Figures,
                    realmByte = u.RealmByte,
                    raw = u.Raw,
                });
            }
        }

        var buildingRecords = DecodeBuildings(EntryData(archives, "BUILDDAT"));
        var terrainRecords = DecodeTerrain(EntryData(archives, "TERRSTAT"));
        var spellRecords = DecodeSpells(EntryData(archives, "SPELLDAT"));

        var document = new
        {
            version = 2,
            generator = "momextract",
            source = dataDir,
            counts = new
            {
                units = unitRecords.Count,
                buildings = buildingRecords.Count,
                terrainTypes = terrainRecords.Count,
                spells = spellRecords.Count,
            },
            units = new
            {
                source = "MAGIC.EXE",
                recordSize = 36,
                note = "Fields from the decoded 170x36 unit table: melee +16, ranged +17, "
                     + "defense +21, resistance +22, movement +23, cost +24, upkeep +26, "
                     + "realmByte +27, hits +32, figures +35. cost is production for normal "
                     + "units and magic power for summons. realmByte is the raw byte; for "
                     + "normal units it indexes the race list, for summons it is a realm/"
                     + "category. hero/icon identify the unit's UNITS1/UNITS2 status picture. "
                     + "raw is the full 36-byte record, so undecoded bytes are preserved.",
                records = unitRecords,
            },
            buildings = new
            {
                source = "BUILDDAT.LBX",
                recordSize = 52,
                note = "20-byte name, prerequisite A +22, prerequisite B +24 (0/0xFFFF = "
                     + "none), upkeep +32 (stored negative), production cost +44, category "
                     + "+50. The first record (None) is skipped. Per-turn economic effects "
                     + "are a manual-sourced overlay, not BUILDDAT. raw is the full 52-byte "
                     + "record.",
                records = buildingRecords,
            },
            terrain = new
            {
                source = "TERRSTAT.LBX entry 0",
                recordSize = 6,
                note = "770 six-byte records indexed by the original terrain-type id. "
                     + "+1 foot, +2 forester, +3 mountainwalk, +4 swimming, +5 sailing. "
                     + "Values are half movement points; 255 means impassable. The mapping "
                     + "from these ids to named terrain types is not decoded; city "
                     + "food/production yields are a manual-sourced overlay, not TERRSTAT. "
                     + "raw is the full 6-byte record.",
                records = terrainRecords,
            },
            spells = new
            {
                source = "SPELLDAT.LBX",
                recordSize = 36,
                note = "Decoded by SpellTable: name, realm, rarity, combat, kind, type, "
                     + "casting/research cost, effect family and summon unit. effectParam is "
                     + "the raw effect-family parameter (summon unit id for summons, otherwise "
                     + "ability/flag bits); flags is the trailing u16; raw is the full 36-byte "
                     + "record. Spell effects are a manual-sourced overlay, not in this archive.",
                records = spellRecords,
            },
            vocabulary = new
            {
                source = "MAGIC.EXE name block",
                note = "Names only; the statistics are in units.records.",
                units = roster?.Units,
                races = roster?.Races,
                realms = roster?.Realms,
                retorts = roster?.Retorts,
            },
        };

        string dir = Path.Combine(outDir, "sheet");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "mom_stats.json");
        File.WriteAllText(path, JsonSerializer.Serialize(document, JsonOutput.Options),
            new UTF8Encoding(false));

        Console.WriteLine($"  stats: {unitRecords.Count} units, {buildingRecords.Count} buildings, "
            + $"{terrainRecords.Count} terrain records, {spellRecords.Count} spells");
        return (path, unitRecords.Count, buildingRecords.Count, terrainRecords.Count,
            spellRecords.Count);
    }

    private static List<object> DecodeBuildings(byte[]? data)
    {
        var records = data == null ? null : Converters.ParseDataTable(data);
        var result = new List<object>();
        if (records == null || records.Count == 0)
            return result;

        var names = records.Select(RecordName).ToList();
        for (int i = 0; i < records.Count; i++)
        {
            byte[] b = records[i];
            string name = names[i];
            if (b.Length < 52 || name.Length == 0 || name == "None")
                continue;

            int cost = b[44] | (b[45] << 8);
            int upkeep = Math.Max(0, -(short)(b[32] | (b[33] << 8)));
            int category = b[50] | (b[51] << 8);
            var prereqs = new List<string>();
            AddPrereq(prereqs, b[22] | (b[23] << 8), names);
            AddPrereq(prereqs, b[24] | (b[25] << 8), names);

            result.Add(new
            {
                index = i,
                name,
                cost,
                upkeep,
                prerequisites = prereqs,
                category,
                raw = Convert.ToHexString(b),
            });
        }
        return result;
    }

    private static List<object> DecodeTerrain(byte[]? data)
    {
        var records = data == null ? null : Converters.ParseDataTable(data);
        var result = new List<object>();
        if (records == null)
            return result;

        for (int i = 0; i < records.Count; i++)
        {
            byte[] b = records[i];
            if (b.Length < 6)
                continue;
            result.Add(new
            {
                terrainType = i,
                foot = b[1],
                forester = b[2],
                mountainwalk = b[3],
                swimming = b[4],
                sailing = b[5],
                raw = Convert.ToHexString(b),
            });
        }
        return result;
    }

    private static List<object> DecodeSpells(byte[]? data)
    {
        var records = data == null ? null : Converters.ParseDataTable(data);
        if (records == null)
            return new List<object>();

        return SpellTable.Decode(records).Select(s => (object)new
        {
            index = s.Index,
            name = s.Name,
            realm = s.Realm,
            rarity = s.Rarity,
            combat = s.Combat,
            kind = s.Kind,
            type = s.Type,
            castingCost = s.CastingCost,
            researchCost = s.ResearchCost,
            effectFamily = s.EffectFamily,
            effectParam = s.EffectParam,
            flags = s.Flags,
            summonUnit = s.SummonUnit,
            raw = s.Raw,
        }).ToList();
    }

    private static byte[]? EntryData(IReadOnlyDictionary<string, string> archives,
        string archive, int index = 0)
    {
        if (!archives.TryGetValue(archive, out string? path))
            return null;
        var lbx = LbxArchive.Parse(File.ReadAllBytes(path));
        return index < lbx.Entries.Count ? lbx.Entries[index].Data : null;
    }

    private static string? FindExe(string dataDir)
    {
        foreach (string name in new[] { "MAGIC.EXE", "MOM.EXE" })
        {
            // The data directory used for the archives is authoritative; only
            // search below it as a fallback for unusual layouts.
            string direct = Path.Combine(dataDir, name);
            if (File.Exists(direct))
                return direct;

            string? exe = Directory
                .EnumerateFiles(dataDir, name, SearchOption.AllDirectories)
                .FirstOrDefault();
            if (exe != null)
                return exe;
        }
        return null;
    }

    private static string RecordName(byte[] b)
    {
        if (b.Length < 20)
            return "";
        return Encoding.Latin1.GetString(b, 0, 20).Split('\0')[0].Trim();
    }

    private static void AddPrereq(List<string> prereqs, int index, List<string> names)
    {
        if (index <= 0 || index >= names.Count)
            return;
        string name = names[index];
        if (name.Length > 0 && name != "None" && !prereqs.Contains(name))
            prereqs.Add(name);
    }
}
