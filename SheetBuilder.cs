using System.Text;
using System.Text.Json;

namespace MomExtract;

/// <summary>
/// Packs the game's entity art into one deterministic sheet plus a JSON index.
///
/// This sheet is the extractor's only image output: combat units (every frame),
/// unit status icons, monster portraits, item icons, city art (screen buildings/
/// walls and map markers), city-view resource icons, overland terrain, map
/// features (sites, ores, nodes, roads), battle terrain and city-combat tiles,
/// battle missiles/spell effects, overland spell effects, event and lair cards,
/// and wizard/hero portraits.
///
/// Items are grouped into horizontal bands by category, then shelf-packed at
/// 4096 px wide with 2 px padding. Within a band the ordering is height, then
/// archive rank, then entry index, then frame, so an animation's frames end up
/// next to each other and the result is reproducible run to run.
/// </summary>
public static class SheetBuilder
{
    public const int DefaultWidth = 4096;
    public const int Padding = 2;
    public const int Gutter = 8;

    private static readonly string[] CategoryOrder =
    {
        "unit", "unit_icon", "monster", "item", "city", "city_icon",
        "terrain", "map_feature", "battle_terrain", "projectile",
        "battle_effect", "spell_effect", "event", "wizard", "font",
    };

    /// <summary>Which archives feed the sheet, and where their frames go.</summary>
    public sealed class Source
    {
        public required string Category { get; init; }
        public required string Subcategory { get; init; }
        public required int Rank { get; init; }
        public string[]? OnlyEntryNames { get; init; }
        public string[]? OnlyEntryNamePrefixes { get; init; }
        public string[]? ExcludeEntryNames { get; init; }
        public int? OnlyWidth { get; init; }
        public int? OnlyHeight { get; init; }

        public bool Matches(LbxEntry entry, LbxImage image)
        {
            if (OnlyEntryNames != null
                && !OnlyEntryNames.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
                return false;
            if (OnlyEntryNamePrefixes != null
                && !OnlyEntryNamePrefixes.Any(p => entry.Name.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                return false;
            if (ExcludeEntryNames != null
                && ExcludeEntryNames.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
                return false;
            if (OnlyWidth is { } width && image.Width != width)
                return false;
            if (OnlyHeight is { } height && image.Height != height)
                return false;
            return true;
        }
    }

    /// <summary>
    /// One archive can feed more than one band. Rules are tried in order, so a
    /// narrow rule (for example MAPBACK's city markers) wins over the catch-all.
    /// </summary>
    public sealed class ArchivePlan
    {
        public required Source[] Rules { get; init; }

        public Source? Match(LbxEntry entry, LbxImage image)
        {
            foreach (var rule in Rules)
                if (rule.Matches(entry, image))
                    return rule;
            return null;
        }
    }

    public sealed class SheetFrame
    {
        public required string Category { get; init; }
        public required string Subcategory { get; init; }
        public required string Archive { get; init; }
        public required string Entry { get; init; }
        public required string Group { get; init; }
        public required string Variant { get; init; }
        public required int Frame { get; init; }
        public required int Frames { get; init; }
        public required int Width { get; init; }
        public required int Height { get; init; }
        public required byte[] Rgba { get; init; }
        public required int SortKey { get; init; }
        public string? Label { get; init; }
        public string? FontName { get; init; }
        public int? FontIndex { get; init; }
        public string? Character { get; init; }
        public int? Code { get; init; }
        public int? Advance { get; init; }

        public int X;
        public int Y;
        public int SheetY;
    }

    private sealed record Band(string Category, int Height, List<SheetFrame> Items);

    private static readonly Dictionary<string, ArchivePlan> Sources = BuildSources();

    public static ArchivePlan? SourceFor(string archive) =>
        Sources.TryGetValue(archive, out var plan) ? plan : null;

    public static (string Png, string Json, int Sprites, int Width, int Height) Write(
        IReadOnlyList<SheetFrame> frames, string outDir, string baseName = "mom_sprites",
        int maxWidth = DefaultWidth)
    {
        if (frames.Count == 0)
            throw new InvalidOperationException("No frames were collected for the sheet.");

        // A duplicate id means two archive entries collapsed to one name; fail loudly
        // rather than emit a JSON index that cannot address both.
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var frame in frames)
        {
            string id = $"{frame.Archive}/{frame.Entry}/{frame.Frame}";
            if (!ids.Add(id))
                throw new InvalidOperationException($"Duplicate sheet frame id: {id}");
            if (frame.Rgba.Length != frame.Width * frame.Height * 4)
                throw new InvalidOperationException($"Bad RGBA length for {id}");
            if (frame.Width + Padding > maxWidth)
                throw new InvalidOperationException($"Frame {id} is wider than the sheet.");
        }

        var bands = new List<Band>();
        foreach (string category in CategoryOrder)
        {
            // OrderBy is stable, so same-size items keep archive/entry order.
            var items = frames
                .Where(f => f.Category == category)
                .OrderByDescending(f => f.Height)
                .ThenBy(f => f.SortKey)
                .ThenBy(f => f.Frame)
                .ToList();
            if (items.Count == 0)
                continue;

            int x = 0, y = 0, shelf = 0;
            foreach (var frame in items)
            {
                if (x + frame.Width + Padding > maxWidth)
                {
                    y += shelf;
                    x = 0;
                    shelf = 0;
                }
                frame.X = x;
                frame.Y = y;
                x += frame.Width + Padding;
                shelf = Math.Max(shelf, frame.Height + Padding);
            }
            bands.Add(new Band(category, y + shelf, items));
        }

        int height = bands.Sum(b => b.Height) + Gutter * (bands.Count - 1);
        height = RoundUp(height, 4);
        var rgba = new byte[maxWidth * height * 4];

        int yOffset = 0;
        foreach (var band in bands)
        {
            foreach (var frame in band.Items)
            {
                frame.SheetY = yOffset + frame.Y;
                Blit(rgba, maxWidth, frame);
            }
            yOffset += band.Height + Gutter;
        }

        string dir = Path.Combine(outDir, "sheet");
        Directory.CreateDirectory(dir);
        string pngPath = Path.Combine(dir, baseName + ".png");
        string jsonPath = Path.Combine(dir, baseName + ".json");

        PngWriter.Write(pngPath, maxWidth, height, rgba);

        var counts = CategoryOrder.ToDictionary(
            c => c, c => frames.Count(f => f.Category == c));
        counts["total"] = frames.Count;

        var sprites = frames
            .OrderBy(f => Array.IndexOf(CategoryOrder, f.Category))
            .ThenBy(f => f.SheetY)
            .ThenBy(f => f.X)
            .Select(f => new
            {
                id = $"{f.Archive}/{f.Entry}/{f.Frame}",
                name = HeroNames.Identify(f.Archive, f.Entry),
                category = f.Category,
                subcategory = f.Subcategory,
                archive = f.Archive,
                entry = f.Entry,
                group = f.Group,
                variant = f.Variant,
                frame = f.Frame,
                frames = f.Frames,
                x = f.X,
                y = f.SheetY,
                w = f.Width,
                h = f.Height,
                label = HeroNames.Identify(f.Archive, f.Entry)
                    ?? FigureNames.Identify(f.Group)
                    ?? f.Label,
                font = f.FontName,
                fontIndex = f.FontIndex,
                character = f.Character,
                code = f.Code,
                advance = f.Advance,
                blank = f.Width == 1 && f.Height == 1,
                empty = Array.TrueForAll(f.Rgba, b => b == 0),
            }).ToArray();

        var categories = CategoryOrder
            .Where(c => counts[c] > 0)
            .Select(c => new
            {
                key = c,
                count = counts[c],
                subcategories = frames
                    .Where(f => f.Category == c)
                    .Select(f => f.Subcategory)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(s => s, StringComparer.Ordinal)
                    .ToArray(),
            })
            .ToArray();

        var document = new
        {
            version = 2,
            generator = "momextract",
            sheet = new
            {
                file = Path.GetFileName(pngPath),
                width = maxWidth,
                height,
                padding = Padding,
            },
            counts,
            categories,
            sprites,
        };

        File.WriteAllText(jsonPath, JsonSerializer.Serialize(document, JsonOutput.Options),
            new UTF8Encoding(false));

        return (pngPath, jsonPath, frames.Count, maxWidth, height);
    }

    /// <summary>
    /// Split "BRAX_2" into ("BRAX", "2"). A trailing number without an
    /// underscore ("AIRELEM2") is part of the name, not a variant. The variant
    /// is not called a figure count: the FIGURES art shows eight orientations,
    /// not eight stack sizes.
    /// </summary>
    public static (string Group, string Variant) SplitVariant(string name)
    {
        int i = name.Length;
        while (i > 0 && char.IsDigit(name[i - 1]))
            i--;
        if (i > 0 && i < name.Length && name[i - 1] == '_')
            return (name[..(i - 1)], name[i..]);
        return (name, "1");
    }

    private static Dictionary<string, ArchivePlan> BuildSources()
    {
        var sources = new Dictionary<string, ArchivePlan>(StringComparer.OrdinalIgnoreCase);

        void Add(string archive, params Source[] rules) =>
            sources[archive] = new ArchivePlan { Rules = rules };

        static Source Rule(string category, string subcategory, int rank,
            string[]? entryNames = null, string[]? entryNamePrefixes = null,
            string[]? excludeEntryNames = null, int? width = null, int? height = null) => new()
        {
            Category = category,
            Subcategory = subcategory,
            Rank = rank,
            OnlyEntryNames = entryNames,
            OnlyEntryNamePrefixes = entryNamePrefixes,
            ExcludeEntryNames = excludeEntryNames,
            OnlyWidth = width,
            OnlyHeight = height,
        };

        static Source Unit(string subcategory, int rank) =>
            Rule("unit", subcategory, rank);

        // Combat figures: 216 art sets over the 16 archives.
        for (int i = 1; i <= 9; i++)
            Add($"FIGURES{i}", Unit("combat_figures", i - 1));
        for (int i = 10; i <= 16; i++)
            Add($"FIGURE{i}", Unit("combat_figures", 8 + (i - 9)));

        Add("UNITS1", Rule("unit_icon", "status_icons", 0));
        Add("UNITS2", Rule("unit_icon", "status_icons", 1));

        Add("MONSTER", Rule("monster", "monster_portraits", 0));

        // Item art: the 116 inventory pictures, then the power/slot/tile overlays.
        Add("ITEMS", Rule("item", "item_icons", 0));
        Add("ITEMISC", Rule("item", "item_misc", 1));

        // City screen: isometric buildings, walls, and the population/resource icons.
        Add("CITYSCAP", Rule("city", "city_art", 0));
        Add("CITYWALL", Rule("city", "city_art", 1));
        Add("BACKGRND", Rule("city_icon", "city_view_icons", 0,
            entryNamePrefixes: new[] { "CITYICON", "CITYICO2", "CITYICO3" }));

        // Overland map features. MAPBACK's city markers stay in the city band;
        // the fourteen 20x18 fog-of-war edges (entries 0-13, all named MASK) get
        // their own subcategory; everything else (sites, ores, nodes, roads) is
        // map art.
        Add("MAPBACK",
            Rule("city", "map_city_icons", 2,
                entryNames: new[] { "MAPCITY", "CITYNOWA" }),
            Rule("map_feature", "fog_of_war", 0,
                entryNames: new[] { "MASK" }),
            Rule("map_feature", "map_features", 0,
                excludeEntryNames: new[] { "MAPCITY", "CITYNOWA" }));

        // Resource carries the chaos water/river tiles and the curse animations
        // that are not in CMBTFX; the old per-archive extraction identified these.
        Add("RESOURCE",
            Rule("battle_effect", "combat_curses", 1,
                entryNames: new[] { "CURSES", "WEB" }),
            Rule("map_feature", "map_animations", 1,
                entryNames: new[] { "CHAOSRIV", "CHAOSWAT" }));

        // CHRIVER repeats the chaos water/curses but also holds the nine-frame
        // volcano animation, which the overland renderer raises with the spell.
        Add("CHRIVER", Rule("map_feature", "map_animations", 2,
            entryNamePrefixes: new[] { "VOLCA" }));

        // Battle scene: terrain tiles, city-combat tiles, walls and wall rising.
        Add("COMBAT", Rule("battle_terrain", "combat_terrain", 0));
        Add("DESERT", Rule("battle_terrain", "combat_terrain_alt", 1));
        Add("TUNDRA", Rule("battle_terrain", "combat_terrain_alt", 2));
        Add("CMBGRASS", Rule("battle_terrain", "combat_terrain_variants", 3));
        Add("CMBGRASC", Rule("battle_terrain", "combat_terrain_variants", 4));
        Add("CMBDESRT", Rule("battle_terrain", "combat_terrain_variants", 5));
        Add("CMBDESRC", Rule("battle_terrain", "combat_terrain_variants", 6));
        Add("CMBMOUNT", Rule("battle_terrain", "combat_terrain_variants", 7));
        Add("CMBMOUNC", Rule("battle_terrain", "combat_terrain_variants", 8));
        Add("CMBTUNDR", Rule("battle_terrain", "combat_terrain_variants", 9));
        Add("CMBTUNDC", Rule("battle_terrain", "combat_terrain_variants", 10));
        Add("CMBTCITY", Rule("battle_terrain", "combat_city", 11));
        Add("CMBTWALL", Rule("battle_terrain", "combat_walls", 12));
        Add("WALLRISE", Rule("battle_terrain", "combat_walls", 13));

        // Combat missiles and spell effects.
        Add("CMBMAGIC", Rule("projectile", "combat_missiles", 0));
        Add("CMBTFX", Rule("battle_effect", "combat_spell_effects", 0));

        // Overland spell effects and global-enchantment icons.
        Add("SPECFX", Rule("spell_effect", "overland_spell_effects", 0));

        // Random-event cards, then the lair/dungeon encounter illustrations.
        Add("EVENTS", Rule("event", "random_events", 0));
        Add("RELOAD", Rule("event", "lair_encounters", 1,
            entryNames: new[] { "LAIR", "CHAOS", "NATURE", "WATER", "TREASUR2" }));

        // Wizard and hero portraits.
        Add("WIZARDS", Rule("wizard", "wizard_and_hero_icons", 0));
        Add("LILWIZ", Rule("wizard", "wizard_and_hero_icons", 1));
        Add("MOODWIZ", Rule("wizard", "wizard_and_hero_icons", 2));
        Add("PORTRAIT", Rule("wizard", "wizard_and_hero_icons", 3));
        Add("WIZLAB", Rule("wizard", "wizard_and_hero_icons", 4, width: 84, height: 107));

        return sources;
    }

    private static void Blit(byte[] dst, int dstWidth, SheetFrame frame)
    {
        int srcStride = frame.Width * 4;
        int dstStride = dstWidth * 4;
        for (int y = 0; y < frame.Height; y++)
            Buffer.BlockCopy(frame.Rgba, y * srcStride, dst,
                ((frame.SheetY + y) * dstWidth + frame.X) * 4, srcStride);
    }

    private static int RoundUp(int value, int align) => (value + align - 1) / align * align;
}
