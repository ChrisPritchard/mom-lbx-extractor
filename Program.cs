using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MomExtract;

/// <summary>
/// Standalone Master of Magic LBX extractor.
///
/// One output mode: decode the entity art into a single sheet, write its JSON
/// index, and write the decoded game statistics as a separate JSON file. The
/// tool has no game-engine dependency and writes no per-archive files.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        var opts = ParseArgs(args);
        if (opts == null)
            return 1;

        var data = FindLbxData(opts.GamePath);
        if (data == null || data.Value.Files.Count == 0)
        {
            Console.Error.WriteLine($"No .LBX files found under {opts.GamePath}");
            return 1;
        }
        var (dataDir, lbxFiles) = data.Value;

        Directory.CreateDirectory(opts.OutDir);

        // The main image palette is FONTS.LBX entry 2. The archives that feed the
        // sheet all use it; no per-archive screen palette is selected.
        var fontsFile = lbxFiles.FirstOrDefault(f =>
            string.Equals(Path.GetFileNameWithoutExtension(f), "FONTS", StringComparison.OrdinalIgnoreCase));
        var fontPalettes = new Dictionary<int, Palette>();
        if (fontsFile != null)
        {
            var fonts = LbxArchive.Parse(File.ReadAllBytes(fontsFile));
            foreach (var e in fonts.Entries)
            {
                if (e.Index >= 2 && e.Index <= 8 && e.Data.Length >= 768
                    && LooksLikePalette(e.Data.AsSpan(0, 768)))
                    fontPalettes[e.Index] = Palette.FromVga(e.Data.AsSpan(0, 768));
            }
        }

        var defaultPalette = fontPalettes.TryGetValue(2, out var main) ? main : new Palette();

        Console.WriteLine($"Extracting from: {opts.GamePath}");
        Console.WriteLine($"Data directory: {dataDir}");
        Console.WriteLine($"Found {lbxFiles.Count} LBX archives.");
        return Run(opts, dataDir, lbxFiles, defaultPalette);
    }

    private static int Run(Options opts, string dataDir, List<string> lbxFiles, Palette defaultPalette)
    {
        var sheetFrames = new List<SheetBuilder.SheetFrame>();
        var iconLabels = StatsBuilder.BuildIconLabels(dataDir);

        foreach (var file in lbxFiles)
        {
            try
            {
                if (Path.GetFileNameWithoutExtension(file)
                    .Equals("TERRAIN", StringComparison.OrdinalIgnoreCase))
                {
                    TerrainSheet.Collect(file, defaultPalette, sheetFrames);
                    Console.WriteLine($"  {Path.GetFileName(file),-18} terrain tiles decoded");
                    continue;
                }

                if (Path.GetFileNameWithoutExtension(file)
                    .Equals("FONTS", StringComparison.OrdinalIgnoreCase))
                {
                    FontSheet.Collect(file, sheetFrames);
                    Console.WriteLine($"  {Path.GetFileName(file),-18} 8 bitmap fonts decoded");
                    continue;
                }

                CollectArchiveFrames(file, defaultPalette, sheetFrames, iconLabels);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"  {Path.GetFileName(file)}: ERROR {ex.Message}");
            }
        }

        Console.WriteLine($"\nPacking {sheetFrames.Count} frames into the combined sheet...");
        var sheet = SheetBuilder.Write(sheetFrames, opts.OutDir);
        Console.WriteLine($"  {sheet.Png}");
        Console.WriteLine($"  {sheet.Width}x{sheet.Height}, {sheet.Sprites} sprites");

        var stats = StatsBuilder.Write(opts.OutDir, dataDir, lbxFiles);

        var manifest = new
        {
            source = opts.GamePath,
            data = dataDir,
            mode = "sheet-and-stats",
            sheet = Relative(opts.OutDir, sheet.Png).Replace('\\', '/'),
            sprites = Relative(opts.OutDir, sheet.Json).Replace('\\', '/'),
            stats = Relative(opts.OutDir, stats.Path).Replace('\\', '/'),
            counts = new
            {
                sprites = sheet.Sprites,
                units = stats.Units,
                buildings = stats.Buildings,
                terrainTypes = stats.TerrainTypes,
                spells = stats.Spells,
            },
        };

        string manifestPath = Path.Combine(opts.OutDir, "manifest.json");
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, JsonOutput.Options),
            new UTF8Encoding(false));
        Console.WriteLine($"\nWrote manifest: {manifestPath}");
        return 0;
    }

    /// <summary>Decode one archive's selected frames without writing per-entry files.</summary>
    private static void CollectArchiveFrames(string path, Palette defaultPalette,
        List<SheetBuilder.SheetFrame> sheet, IReadOnlyDictionary<string, string>? iconLabels)
    {
        string archiveName = Path.GetFileNameWithoutExtension(path);
        var plan = SheetBuilder.SourceFor(archiveName);
        if (plan == null)
            return;

        var archive = LbxArchive.Parse(File.ReadAllBytes(path));
        if (archive.Kind == 5)
            return;

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int failures = 0;

        foreach (var entry in archive.Entries)
        {
            string name = UniqueName(Sanitize(!string.IsNullOrEmpty(entry.Description)
                ? entry.Description
                : !string.IsNullOrEmpty(entry.Name) ? entry.Name : $"entry_{entry.Index:000}"), usedNames);

            LbxImage? img;
            try
            {
                if (!LbxImage.TryDecode(entry.Data, defaultPalette, out img))
                    continue; // empty placeholder or not an image entry
            }
            catch (Exception ex)
            {
                failures++;
                if (failures <= 3)
                    Console.Error.WriteLine(
                        $"  {archiveName} entry {entry.Index}: {ex.Message}");
                continue;
            }

            var source = plan.Match(entry, img!);
            if (source == null)
                continue;

            var (group, variant) = SheetBuilder.SplitVariant(name);
            string label = BuildLabel(entry);
            if (iconLabels != null
                && iconLabels.TryGetValue($"{archiveName}:{entry.Index}", out string? iconLabel))
                label = iconLabel;
            if (FogOfWar.Identify(archiveName, entry.Index) is { } fogLabel)
                label = fogLabel;
            else if (variant != "1" && IsCodeLike(label))
                label = $"{label} {variant}";

            for (int fi = 0; fi < img!.FrameCount; fi++)
            {
                sheet.Add(new SheetBuilder.SheetFrame
                {
                    Category = source.Category,
                    Subcategory = source.Subcategory,
                    Archive = archiveName,
                    Entry = name,
                    Group = group,
                    Variant = variant,
                    Frame = fi,
                    Frames = img.FrameCount,
                    Width = img.Width,
                    Height = img.Height,
                    Rgba = img.ToRgba(img.Frames[fi], img.IsFullScreen),
                    SortKey = source.Rank * 100_000 + entry.Index,
                    Label = label,
                });
            }
        }

        if (failures > 0)
            Console.Error.WriteLine($"  {archiveName}: skipped {failures} undecodable entries");
    }

    // ------------------------------------------------------------------ CLI

    private sealed class Options
    {
        public string GamePath = "";
        public string OutDir = "extract_output";
    }

    private static Options? ParseArgs(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--game" when i + 1 < args.Length:
                    o.GamePath = args[++i];
                    break;
                case "--out" when i + 1 < args.Length:
                    o.OutDir = args[++i];
                    break;
                case "-h" or "--help":
                    Console.WriteLine("Usage: momextract [--game PATH] [--out DIR]");
                    Console.WriteLine("  writes out/manifest.json, out/sheet/mom_sprites.png,");
                    Console.WriteLine("  out/sheet/mom_sprites.json and out/sheet/mom_stats.json");
                    return null;
            }
        }

        if (string.IsNullOrEmpty(o.GamePath))
            o.GamePath = AutoDetectGamePath();

        if (string.IsNullOrEmpty(o.GamePath))
        {
            Console.Error.WriteLine("Could not locate the game. Pass --game PATH.");
            return null;
        }
        return o;
    }

    private static string AutoDetectGamePath()
    {
        string[] candidates =
        {
            @"C:\Program Files (x86)\Steam\steamapps\common\Master of Magic Classic",
            @"C:\Program Files (x86)\GOG Galaxy\Games\Master of Magic",
            @"C:\GOG Games\Master of Magic",
            @"C:\Games\Master of Magic",
        };
        return candidates.FirstOrDefault(Directory.Exists) ?? "";
    }

    /// <summary>
    /// Pick one data directory and use it for both the archives and the
    /// executable. A Steam install ships an "Official Release" and a
    /// "Community Patch" folder with equal archive counts; the ordinal path
    /// tie-break makes the choice deterministic (Community Patch first) instead
    /// of depending on directory enumeration order.
    /// </summary>
    private static (string Directory, List<string> Files)? FindLbxData(string gamePath)
    {
        var byDir = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.EnumerateFiles(gamePath, "*.LBX", SearchOption.AllDirectories))
        {
            string dir = Path.GetDirectoryName(f)!;
            if (!byDir.TryGetValue(dir, out var list))
                byDir[dir] = list = new List<string>();
            list.Add(f);
        }

        var best = byDir
            .OrderByDescending(kv => kv.Value.Count)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        if (best.Value == null)
            return null;

        var files = best.Value.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
        return (best.Key, files);
    }

    // ---------------------------------------------------------------- helpers

    private static bool LooksLikePalette(ReadOnlySpan<byte> p)
    {
        if (p.Length < 768)
            return false;
        if (p[0] > 8 || p[1] > 8 || p[2] > 8)
            return false;
        int distinct = 0;
        var seen = new bool[64];
        for (int i = 0; i < 768; i++)
        {
            if (p[i] > 63)
                return false;
            if (!seen[p[i]])
            {
                seen[p[i]] = true;
                distinct++;
            }
        }
        return distinct >= 30;
    }

    private static string Sanitize(string name)
    {
        name = Regex.Replace(name, @"[^A-Za-z0-9._-]+", "_").Trim('_', '.');
        return string.IsNullOrEmpty(name) ? "unnamed" : name;
    }

    /// <summary>
    /// A human-readable label for a sprite. The description is preferred when it
    /// is real text; purely numeric descriptions (the FIGURES/CMB tile tables use
    /// these for variants) fall back to the archive's internal name.
    /// </summary>
    private static string BuildLabel(LbxEntry entry)
    {
        string description = entry.Description.Trim();
        string raw = entry.Name.Trim();
        if (description.Length > 0 && !description.All(char.IsDigit))
            return Prettify(description);
        if (raw.Length > 0)
            return description.Length > 0 ? $"{Prettify(raw)} {description}" : Prettify(raw);
        return $"entry {entry.Index}";
    }

    private static string Prettify(string value) =>
        Regex.Replace(value.Replace('_', ' '), @"\s+", " ").Trim();

    /// <summary>True when a label is still an internal code (no lowercase text).</summary>
    private static bool IsCodeLike(string label) =>
        label.Length > 0 && label.All(c => !char.IsLower(c));

    private static string UniqueName(string baseName, HashSet<string> used)
    {
        string candidate = baseName;
        int i = 2;
        while (!used.Add(candidate))
        {
            candidate = baseName.Contains('.')
                ? $"{Path.GetFileNameWithoutExtension(baseName)}_{i}{Path.GetExtension(baseName)}"
                : $"{baseName}_{i}";
            i++;
        }
        return candidate;
    }

    private static string Relative(string outDir, string path) => Path.GetRelativePath(outDir, path);
}
