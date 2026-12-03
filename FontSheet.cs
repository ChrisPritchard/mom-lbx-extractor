namespace MomExtract;

/// <summary>
/// Decodes FONTS.LBX entry 0 ("Fonts Style Data") into the eight bitmap faces
/// the game uses. The layout (confirmed against the historical mom-reborn
/// extraction) is:
///
///   0x16A  8 x u16        glyph height per face
///   0x19A  8 x 96 bytes   glyph width per face (94 widths + 2 zero bytes)
///   0x49A  8 x 96 x u16   per-glyph data offsets (94 offsets + 2 pad u16)
///
/// Glyph data is column-major nibble RLE: 0x8N is a run of N transparent
/// pixels, 0xMN is a run of N pixels of colour M, and a zero-length run ends
/// the column. The eight faces are 94 ASCII glyphs from code 32 (' ') to 125.
/// </summary>
public static class FontSheet
{
    private const int FaceCount = 8;
    private const int GlyphCount = 94;
    private const int FirstCode = 32;
    private const int HeightsOffset = 0x16A;
    private const int WidthsOffset = 0x19A;
    private const int DataOffsetsOffset = 0x49A;

    private static readonly string[] FaceNames =
    {
        "tiny", "small", "medium", "medium_bold",
        "serif", "huge", "tiny_crypt", "serif_crypt",
    };

    public static void Collect(string path, List<SheetBuilder.SheetFrame> sheet)
    {
        var lbx = LbxArchive.Parse(File.ReadAllBytes(path));
        if (lbx.Entries.Count == 0)
            return;

        byte[] data = lbx.Entries[0].Data;

        var heights = new int[FaceCount];
        for (int i = 0; i < FaceCount; i++)
            heights[i] = U16(data, HeightsOffset + i * 2);

        var widths = new int[FaceCount][];
        int p = WidthsOffset;
        for (int i = 0; i < FaceCount; i++)
        {
            widths[i] = new int[GlyphCount];
            for (int j = 0; j < GlyphCount; j++)
                widths[i][j] = data[p + j];
            p += GlyphCount + 2; // two zero control bytes
        }

        var offsets = new int[FaceCount][];
        p = DataOffsetsOffset;
        for (int i = 0; i < FaceCount; i++)
        {
            offsets[i] = new int[GlyphCount];
            for (int j = 0; j < GlyphCount; j++)
                offsets[i][j] = U16(data, p + j * 2);
            p += GlyphCount * 2 + 4; // two pad u16
        }

        for (int face = 0; face < FaceCount; face++)
        {
            int height = heights[face];
            for (int glyph = 0; glyph < GlyphCount; glyph++)
            {
                int width = widths[face][glyph];
                int code = FirstCode + glyph;
                string character = ((char)code).ToString();
                var mask = DecodeGlyph(data, offsets[face][glyph], width, height);

                var rgba = new byte[width * height * 4];
                for (int i = 0; i < mask.Length; i++)
                {
                    if (mask[i] == 0)
                        continue;
                    int o = i * 4;
                    rgba[o] = 255;
                    rgba[o + 1] = 255;
                    rgba[o + 2] = 255;
                    rgba[o + 3] = 255;
                }

                sheet.Add(new SheetBuilder.SheetFrame
                {
                    Category = "font",
                    Subcategory = "bitmap_fonts",
                    Archive = "FONTS",
                    Entry = $"font{face}_{code}",
                    Group = $"font{face}",
                    Variant = "1",
                    Frame = 0,
                    Frames = 1,
                    Width = width,
                    Height = height,
                    Rgba = rgba,
                    SortKey = face * 1000 + code,
                    Label = $"{FaceNames[face]} font '{character}'",
                    FontName = FaceNames[face],
                    FontIndex = face,
                    Character = character,
                    Code = code,
                    Advance = width + 1,
                });
            }
        }
    }

    private static byte[] DecodeGlyph(byte[] data, int offset, int width, int height)
    {
        var mask = new byte[width * height];
        int x = 0, y = 0, p = offset;
        int guard = 0;
        while (x < width && p < data.Length && guard++ < 100_000)
        {
            byte value = data[p++];
            int high = (value >> 4) & 0x0F;
            int low = value & 0x0F;
            int color, strain;
            if (high == 8)
            {
                color = 0;
                strain = low;
            }
            else
            {
                color = low + 4;
                strain = high;
            }

            if (strain == 0)
            {
                x++;
                y = 0;
                continue;
            }

            for (int k = 0; k < strain; k++)
            {
                if (color > 0 && x < width && y < height)
                    mask[y * width + x] = 1;
                y++;
            }
        }
        return mask;
    }

    private static int U16(byte[] data, int offset) =>
        data[offset] | (data[offset + 1] << 8);
}
