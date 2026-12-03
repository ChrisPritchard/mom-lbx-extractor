namespace MomExtract;

/// <summary>
/// Decodes TERRAIN.LBX into the sheet's terrain frames. The tile bank holds two
/// parallel 762-sprite tables (Arcanus then Myrror); the 2-byte spec table and
/// TERRTYPE's join masks decide which sprite ids the game can reference.
/// </summary>
public static class TerrainSheet
{
    public static void Collect(string path, Palette palette,
        List<SheetBuilder.SheetFrame> sheet)
    {
        const int Base = 768, EntryLen = 384, Header = 16, W = 20, H = 18;

        var raw = File.ReadAllBytes(path);
        var lbx = LbxArchive.Parse(raw);
        var specs = lbx.Entries[1].Data; // 2 bytes per sprite: bank + tile-in-bank

        int GfxIndex(int sprite)
        {
            int d0 = specs[sprite * 2];
            int d1 = specs[sprite * 2 + 1];
            return ((d0 & 0x7F) / 3) * 128 + d1 - 2;
        }

        int FrameCount(int sprite) => (specs[sprite * 2] & 0x80) != 0 ? 4 : 1;

        // TERRTYPE.LBX: two 256-entry join tables stored 255 u16s at a time,
        // in an order that starts from NE; reorder to the N-first DirJoin order
        // (N=1, NE=2, E=4, SE=8, S=0x10, SW=0x20, W=0x40, NW=0x80).
        var terrtypePath = Path.Combine(Path.GetDirectoryName(path)!, "TERRTYPE.LBX");
        var tt = File.ReadAllBytes(terrtypePath);
        int[] LoadTerrtype(int off)
        {
            var arr = new int[256];
            for (int c = 0; c < 255; c++)
            {
                int v = tt[off + 2 * c] | (tt[off + 2 * c + 1] << 8);
                int ai = ((c + 1) >> 1) | (((c + 1) & 1) != 0 ? 0x80 : 0x00);
                arr[ai] = v;
            }
            return arr;
        }

        var shoreMap = LoadTerrtype(548 + 2);   // mask -> shore sprite
        var mtnMap = LoadTerrtype(1062);        // mask -> mountain join sprite

        // Compress the 8-dir mask to a 4-bit orthogonal mask (N=1,E=2,S=4,W=8)
        // and map each variant to its sprite index.
        var mountainMasks = new int[16];
        var hillMasks = new int[16];
        mountainMasks[0] = 0x0A4; // single mountain
        hillMasks[0] = 0x0AB;     // single hill
        for (int v = 1; v < 16; v++)
        {
            int rawMask = ((v & 1) != 0 ? 0x01 : 0) | ((v & 2) != 0 ? 0x04 : 0) |
                          ((v & 4) != 0 ? 0x10 : 0) | ((v & 8) != 0 ? 0x40 : 0);
            mountainMasks[v] = mtnMap[rawMask];
            hillMasks[v] = mtnMap[rawMask] + 16;
        }

        // Base terrain variants (name -> sprite indices; first is the "single"
        // tile). Grass/forest/desert/swamp/tundra use these for visual variety;
        // desert and tundra additionally get 8-dir join tiles when adjacent to
        // different terrain.
        var terrainSprites = new Dictionary<string, int[]>
        {
            ["ocean"] = new[] { 0x259 },                       // animated waves variant
            ["grassland"] = new[] { 0x0A2, 0x0AC, 0x0AD, 0x0B4 },
            ["forest"] = new[] { 0x0A3, 0x0B7, 0x0B8 },
            ["desert"] = new[] { 0x0A5, 0x0AE, 0x0AF, 0x0B0 },
            ["swamp"] = new[] { 0x0A6, 0x0B1, 0x0B2 },
            ["tundra"] = new[] { 0x0A7, 0x0B5, 0x0B6 },
            // The volcano tile, identified by the operator from a rendered bank sheet: 0x0B3
            // (the smaller dark crater). The tile above it, 0x0AA, is the chaos node -- a red
            // pool that looks like lava but is map-site art, not terrain. Both are 4-frame
            // animated; the renderer draws terrain statically, so frame 0 is the crater.
            ["volcano"] = new[] { 0x0B3 },
        };

        // Node site art. Rendering 0xA0..0xB8 shows three bright, four-frame variants distinct
        // from the normal terrain: 0xA8 sparkles blue (glittering lake/sorcery),
        // 0xA9 sparkles green (glowing tree/nature), and 0xAA is the red chaos pool.
        var nodeSprites = new Dictionary<string, int[]>
        {
            ["sorcery"] = new[] { 0x0A8 },
            ["nature"] = new[] { 0x0A9 },
            ["chaos"] = new[] { 0x0AA },
        };

        // Desert/tundra joins reuse the shore 8-dir table with a sprite offset.
        var desertMasks = new int[256];
        var tundraMasks = new int[256];
        for (int m = 0; m < 256; m++)
        {
            desertMasks[m] = shoreMap[m] == 0 ? 0 : shoreMap[m] + 290; // -2 + 0x124
            tundraMasks[m] = shoreMap[m] == 0 ? 0 : shoreMap[m] + 600; // -2 + 0x25A
        }

        // Rivers: 43 static sprites, variant 0 always used (openMoM layout).
        var riverSprites = new[]
        {
            0xB9, 0xBA, 0xBB, 0xBC,                        // caps (S, W, N, E)
            0xBD, 0xC1, 0xE9, 0xBF, 0xC3, 0xEB,            // corners NE
            0xBE, 0xC2, 0xEA, 0xC0, 0xC4, 0xEC,            // corners SW/NW
            0xED, 0xEE, 0xEF, 0xF0, 0xF1, 0xF2,            // straights (N-S, E-W)
            0xFB, 0xFC, 0xFD, 0xFE, 0xF7, 0xF8, 0xF9, 0xFA, // t-crosses
            0xFF, 0x100, 0x101, 0x102, 0xF3, 0xF4, 0xF5, 0xF6,
            0x1D4, 0x1D5, 0x1D6, 0x1D7, 0x1D8,               // crosses
        };

        // Orthogonal water-neighbour mask (N=1,E=4,S=0x10,W=0x40) -> river sprite.
        var riverMasks = new int[256];
        riverMasks[0x00] = 0x1D4; // cross (forced fallback for isolated tiles)
        riverMasks[0x01] = 0xBB;  // N cap
        riverMasks[0x04] = 0xBC;  // E cap
        riverMasks[0x10] = 0xB9;  // S cap
        riverMasks[0x40] = 0xBA;  // W cap
        riverMasks[0x05] = 0xBD;  // NE corner
        riverMasks[0x14] = 0xBF;  // SE corner
        riverMasks[0x50] = 0xBE;  // SW corner
        riverMasks[0x41] = 0xC0;  // NW corner
        riverMasks[0x11] = 0xED;  // N-S straight
        riverMasks[0x44] = 0xF0;  // E-W straight
        riverMasks[0x15] = 0xFB;  // N-E-S t-cross
        riverMasks[0x54] = 0xF7;  // S-W-E t-cross
        riverMasks[0x51] = 0xFF;  // N-W-S t-cross
        riverMasks[0x45] = 0xF3;  // N-W-E t-cross
        riverMasks[0x55] = 0x1D4; // cross

        // River mouths: 8 arrays indexed by the shore join mask, defaulting to
        // the normal shore tile (openMoM riverMouths generation).
        var mouthDirs = new[] { "north", "east", "south", "west", "corner_ne", "corner_nw", "corner_se", "corner_sw" };
        var riverMouths = new Dictionary<string, int[]>();
        foreach (var d in mouthDirs)
            riverMouths[d] = (int[])shoreMap.Clone();

        void SetMouth(string dir, int mask, int sprite) => riverMouths[dir][mask] = sprite;
        int Rot2(int m) => ((m << 2) | (m >> 6)) & 0xFF;
        int RotN(int m, int n)
        {
            for (int t = 0; t < n; t++) m = Rot2(m);
            return m;
        }

        // Full lakes.
        SetMouth("west", 0xFF, 0xC5);
        SetMouth("north", 0xFF, 0xC6);
        SetMouth("east", 0xFF, 0xC7);
        SetMouth("south", 0xFF, 0xC8);

        // Shore corners with double river.
        {
            var cdirs = new[] { "corner_nw", "corner_se", "corner_ne", "corner_sw" };
            int[] src = { 0x23, 0x22, 0x25, 0x24 };
            int[] dest = { 0xC9, 0xCA, 0xCB, 0xCC };
            for (int i = 0; i < 4; i++)
            {
                for (int k = 0; k < 4; k++) SetMouth(cdirs[i], src[k], dest[k]);
                for (int k = 0; k < 4; k++) { dest[k] += 4; src[k] += 4; }
            }
        }

        // Shore single edges with single river.
        {
            var dirs = new[] { "south", "west", "north", "east" };
            int[] src = { 0x38, 0x18, 0x30, 0x10 };
            int[] dest = { 0xD9, 0xDA, 0xDB, 0xDC };
            for (int i = 0; i < 4; i++)
            {
                for (int k = 0; k < 4; k++) SetMouth(dirs[i], src[k], dest[k]);
                for (int k = 0; k < 4; k++) { dest[k] += 4; src[k] = Rot2(src[k]); }
            }
        }

        // U shore with river on the opposite side.
        {
            var dirs = new[] { "south", "west", "north", "east" };
            int[] src = { 0x7C, 0xFC, 0x7E, 0xFE };
            int[] dest = { 0x1C4, 0x1C8, 0x1CC, 0x1D0 };
            for (int i = 0; i < 4; i++)
            {
                for (int k = 0; k < 4; k++) SetMouth(dirs[i], src[k], dest[k]);
                for (int k = 0; k < 4; k++) { dest[k] += 1; src[k] = Rot2(src[k]); }
            }
        }

        // U shore with river on one of the sides.
        {
            int[] srcs = { 0x7C, 0xFC, 0x7E, 0xFE };
            int[] sideRiverMasks = { 0x40, 0x04 }; // W, E
            var rmDir = new Dictionary<int, string> { [0x01] = "north", [0x04] = "east", [0x10] = "south", [0x40] = "west" };
            for (int i = 0; i < 32; i++)
            {
                int s = RotN(srcs[(i / 4) % 4], i % 4);
                int rm = RotN(sideRiverMasks[i / 16], i % 4);
                SetMouth(rmDir[rm], s, 0x1F9 + i);
            }
        }

        // Double horizontal edges with rivers north and south.
        {
            int[] top = { 0x83, 0x81, 0x03, 0x01 };
            int[] bottom = { 0x38, 0x30, 0x18, 0x10 };
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    int m = (top[i] | bottom[j]) & 0xFF;
                    SetMouth("north", m, 0x219 + i * 4 + j);
                    SetMouth("south", m, 0x219 + i * 4 + j + 16);
                }
        }

        // Double vertical edges with rivers west and east.
        {
            int[] left = { 0xE0, 0xC0, 0x60, 0x40 };
            int[] right = { 0x04, 0x0C, 0x06, 0x0E };
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    int m = (left[i] | right[j]) & 0xFF;
                    SetMouth("west", m, 0x239 + i * 4 + j);
                    SetMouth("east", m, 0x239 + i * 4 + j + 16);
                }
        }

        // Corners with single rivers.
        {
            int[] src8 =
            {
                0xC1, 0xC3, 0xE1, 0xE3, // CORNER_NW, +NE, +SW, +NE|SW
                0x1C, 0x1E, 0x3C, 0x3E, // CORNER_SE, +NE, +SW, +NE|SW
            };
            int[] rm8 = { 0x40, 0x10, 0x01, 0x10, 0x01, 0x04, 0x04, 0x40 };
            var rmDir = new Dictionary<int, string> { [0x01] = "north", [0x04] = "east", [0x10] = "south", [0x40] = "west" };
            for (int i = 0; i < 32; i++)
            {
                int fj = RotN(src8[i % 8], (i / 8) % 2);
                SetMouth(rmDir[rm8[i / 4]], fj, 0x1D9 + i);
            }
        }

        // Every sprite index the renderer can reference.
        var needed = new SortedSet<int>();
        foreach (var list in terrainSprites.Values)
            foreach (var s in list) needed.Add(s);
        foreach (var list in nodeSprites.Values)
            foreach (var s in list) needed.Add(s);
        foreach (var s in mountainMasks) needed.Add(s);
        foreach (var s in hillMasks) needed.Add(s);
        foreach (var s in riverSprites) needed.Add(s);
        foreach (var arr in riverMouths.Values)
            foreach (var s in arr)
                if (s != 0) needed.Add(s);
        for (int m = 1; m < 256; m++)
        {
            if (shoreMap[m] != 0) needed.Add(shoreMap[m]);
            if (desertMasks[m] != 0) needed.Add(desertMasks[m]);
            if (tundraMasks[m] != 0) needed.Add(tundraMasks[m]);
        }

        // Human-readable labels for the tile bank. Base terrain wins over joins,
        // and a sprite that is merely the fallback shore art is not relabelled as
        // a river mouth. These identify the role, not the exact join mask.
        var labels = new Dictionary<int, string>();
        void Label(int sprite, string name)
        {
            if (sprite > 0)
                labels.TryAdd(sprite, name);
        }

        foreach (var (name, ids) in terrainSprites)
            for (int i = 0; i < ids.Length; i++)
                Label(ids[i], i == 0 ? name : $"{name} variant {i + 1}");
        foreach (var (name, ids) in nodeSprites)
            foreach (int id in ids)
                Label(id, $"{name} node");
        for (int v = 0; v < 16; v++)
        {
            Label(mountainMasks[v], $"mountain mask {v}");
            Label(hillMasks[v], $"hill mask {v}");
        }
        foreach (int id in riverSprites)
            Label(id, $"river tile {id}");
        for (int m = 1; m < 256; m++)
        {
            Label(shoreMap[m], $"shore tile {shoreMap[m]}");
            Label(desertMasks[m], $"desert join tile {desertMasks[m]}");
            Label(tundraMasks[m], $"tundra join tile {tundraMasks[m]}");
        }
        foreach (var masks in riverMouths.Values)
            for (int m = 0; m < 256; m++)
                Label(masks[m], $"river mouth tile {masks[m]}");

        // The bank holds a second, parallel table at +762 for Myrror. Shifting the
        // sprite ids is enough: the mask tables store ids, not indices.
        CollectTerrainSet("TERRAIN", 0);
        CollectTerrainSet("TERRAIN_MYRROR", 762);

        void CollectTerrainSet(string archive, int offset)
        {
            var used = new SortedSet<int>();
            foreach (var s in needed)
                if (offset == 0 || GfxIndex(s + offset) >= 0)
                    used.Add(s + offset);

            foreach (var sprite in used)
            {
                int gfx = GfxIndex(sprite);
                int frames = FrameCount(sprite);
                for (int f = 0; f < frames; f++)
                {
                    int srcOff = Base + EntryLen * (gfx + f) + Header;
                    var frameRgba = new byte[W * H * 4];
                    for (int x = 0; x < W; x++)
                        for (int y = 0; y < H; y++)
                        {
                            int idx = raw[srcOff + y + H * x]; // column-major source
                            int p = idx * 3;
                            int dst = (y * W + x) * 4;
                            frameRgba[dst] = palette.Rgb[p];
                            frameRgba[dst + 1] = palette.Rgb[p + 1];
                            frameRgba[dst + 2] = palette.Rgb[p + 2];
                            frameRgba[dst + 3] = 255;
                        }

                    sheet.Add(new SheetBuilder.SheetFrame
                    {
                        Category = "terrain",
                        Subcategory = "overland_tiles",
                        Archive = archive,
                        Entry = $"tile{sprite}",
                        Group = $"tile{sprite}",
                        Variant = "1",
                        Frame = f,
                        Frames = frames,
                        Width = W,
                        Height = H,
                        Rgba = frameRgba,
                        SortKey = (offset == 0 ? 0 : 1) * 100_000 + sprite,
                        Label = labels.TryGetValue(sprite - offset, out string? label)
                            ? label
                            : $"terrain sprite {sprite}",
                    });
                }
            }
        }
    }
}
