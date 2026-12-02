using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MomExtract;

/// <summary>
/// Packs the game's entity art into one deterministic sheet plus a JSON index.
///
/// This sheet is the extractor's only image output: combat units (every frame),
/// unit status icons, monster portraits, city art (screen buildings/walls and
/// map city markers), overland terrain and wizard/hero portraits.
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
        { "unit", "unit_icon", "monster", "city", "terrain", "wizard" };

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Which archives feed the sheet, and where their frames go.</summary>
    public sealed class Source
    {
        public required string Category { get; init; }
        public required string Subcategory { get; init; }
        public required int Rank { get; init; }
        public string[]? OnlyEntries { get; init; }
        public int? OnlyWidth { get; init; }
        public int? OnlyHeight { get; init; }

        public bool Matches(string name, LbxImage image)
        {
            if (OnlyEntries != null
                && !OnlyEntries.Contains(name, StringComparer.OrdinalIgnoreCase))
                return false;
            if (OnlyWidth is { } width && image.Width != width)
                return false;
            if (OnlyHeight is { } height && image.Height != height)
                return false;
            return true;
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

        public int X;
        public int Y;
        public int SheetY;
    }

    private sealed record Band(string Category, int Height, List<SheetFrame> Items);

    private static readonly Dictionary<string, Source> Sources = BuildSources();

    public static Source? SourceFor(string archive) =>
        Sources.TryGetValue(archive, out var source) ? source : null;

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
                blank = f.Width == 1 && f.Height == 1,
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
            version = 1,
            generator = "momextract --sheet",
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

        File.WriteAllText(jsonPath, JsonSerializer.Serialize(document, JsonOpts),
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

    private static Dictionary<string, Source> BuildSources()
    {
        var sources = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);

        for (int i = 1; i <= 9; i++)
            sources[$"FIGURES{i}"] = Unit("combat_figures", i - 1);
        for (int i = 10; i <= 16; i++)
            sources[$"FIGURE{i}"] = Unit("combat_figures", 8 + (i - 9));

        sources["UNITS1"] = new Source
        {
            Category = "unit_icon", Subcategory = "status_icons", Rank = 0,
        };
        sources["UNITS2"] = new Source
        {
            Category = "unit_icon", Subcategory = "status_icons", Rank = 1,
        };

        sources["MONSTER"] = new Source
        {
            Category = "monster", Subcategory = "monster_portraits", Rank = 0,
        };

        sources["CITYSCAP"] = new Source
        {
            Category = "city", Subcategory = "city_art", Rank = 0,
        };
        sources["CITYWALL"] = new Source
        {
            Category = "city", Subcategory = "city_art", Rank = 1,
        };
        sources["MAPBACK"] = new Source
        {
            Category = "city", Subcategory = "map_city_icons", Rank = 2,
            OnlyEntries = new[] { "MAPCITY", "CITYNOWA" },
        };

        sources["WIZARDS"] = new Source
        {
            Category = "wizard", Subcategory = "wizard_and_hero_icons", Rank = 0,
        };
        sources["LILWIZ"] = new Source
        {
            Category = "wizard", Subcategory = "wizard_and_hero_icons", Rank = 1,
        };
        sources["MOODWIZ"] = new Source
        {
            Category = "wizard", Subcategory = "wizard_and_hero_icons", Rank = 2,
        };
        sources["PORTRAIT"] = new Source
        {
            Category = "wizard", Subcategory = "wizard_and_hero_icons", Rank = 3,
        };
        sources["WIZLAB"] = new Source
        {
            Category = "wizard", Subcategory = "wizard_and_hero_icons", Rank = 4,
            OnlyWidth = 84, OnlyHeight = 107,
        };

        return sources;

        static Source Unit(string subcategory, int rank) => new()
        {
            Category = "unit", Subcategory = subcategory, Rank = rank,
        };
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
