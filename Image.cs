using System.Buffers.Binary;

namespace MomExtract;

/// <summary>
/// Decoder for the LBX "cat" image format used by Master of Magic.
///
/// Header (18 bytes, 9 × int16):
///   [0] width, [2] height, [4] unused, [6] frame count,
///   [8..12] unused ×3, [14] palette-info offset (0 = no embedded palette),
///   [16] unused.
/// Then (frameCount + 1) × int32 frame end-offsets (absolute in entry).
///
/// Pixel data is column-major RLE. Each frame's first byte is a flag
/// (1 = reset canvas); later frames are delta-encoded over the previous one.
/// Per column: a 4-byte record header (rle mode, next-record offset,
/// paint-block length, start y), then paint blocks of literal/run
/// instructions. Run threshold for mode 0x00 is firstPaletteIndex +
/// paletteColourCount (from the palette info); mode 0x80 uses 0xE0.
///
/// Unpainted pixels are tracked with sentinel -1 and rendered transparent
/// (sprites) or black (full-screen 320×200). Palette index 255 is a real
/// colour and must be honoured (it is only "background" in the default
/// EMPERATO palette, not universally).
/// </summary>
public sealed class Palette
{
    public byte[] Rgb = new byte[256 * 3];

    public Palette() { }

    public Palette Clone()
    {
        var p = new Palette();
        Array.Copy(Rgb, p.Rgb, Rgb.Length);
        return p;
    }

    public void Set(int index, byte r6, byte g6, byte b6)
    {
        if (index < 0 || index > 255) return;
        Rgb[index * 3] = (byte)(r6 * 4);
        Rgb[index * 3 + 1] = (byte)(g6 * 4);
        Rgb[index * 3 + 2] = (byte)(b6 * 4);
    }

    /// <summary>Load 768 bytes of 6-bit VGA RGB triples.</summary>
    public static Palette FromVga(ReadOnlySpan<byte> data)
    {
        var p = new Palette();
        int n = Math.Min(256, data.Length / 3);
        for (int i = 0; i < n; i++)
            p.Set(i, data[i * 3], data[i * 3 + 1], data[i * 3 + 2]);
        return p;
    }
}

public sealed class LbxImage
{
    public int Width;
    public int Height;
    public int FrameCount;
    public int[][] Frames = Array.Empty<int[]>(); // -1 = unpainted/background
    public Palette Palette = new();               // palette incl. embedded overrides

    public bool IsFullScreen => Width == 320 && Height == 200;

    public static bool TryDecode(byte[] data, Palette basePalette, out LbxImage? image)
    {
        image = null;
        if (data.Length < 22)
            return false;

        int w = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(0));
        int h = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(2));
        int frames = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(6));
        if (w <= 0 || w > 640 || h <= 0 || h > 480 || frames < 1 || frames > 512)
            return false;

        int palInfoOffset = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(14));

        var offsets = new int[frames + 1];
        for (int i = 0; i <= frames; i++)
        {
            int off = 18 + i * 4;
            if (off + 4 > data.Length) return false;
            offsets[i] = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(off));
        }

        // Build the effective palette: archive base + embedded overrides.
        var pal = basePalette.Clone();
        int firstIdx = 0;
        int count = 255;
        if (palInfoOffset > 0 && palInfoOffset + 8 <= data.Length)
        {
            int po = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(palInfoOffset));
            int first = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(palInfoOffset + 2));
            int cnt = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(palInfoOffset + 4));
            if (po > 0 && cnt > 0 && po + cnt * 3 <= data.Length)
            {
                firstIdx = first;
                count = cnt;
                for (int j = 0; j < cnt; j++)
                {
                    int idx = first + j;
                    if (idx >= 0 && idx < 256)
                        pal.Set(idx, data[po + j * 3], data[po + j * 3 + 1], data[po + j * 3 + 2]);
                }
            }
        }

        int rleValMode0 = firstIdx + count; // 255 for default, can be 256 for embedded

        var canvas = new int[w * h];
        Array.Fill(canvas, -1);
        var result = new int[frames][];

        for (int i = 0; i < frames; i++)
        {
            int start = offsets[i];
            int end = offsets[i + 1];
            if (start < 0 || end < start || end > data.Length)
                return false;

            if (i == 0 && end > start && data[start] == 1)
                Array.Fill(canvas, -1);

            DecodeFrame(canvas, w, h, data.AsSpan(start, end - start), rleValMode0);
            result[i] = (int[])canvas.Clone();
        }

        image = new LbxImage { Width = w, Height = h, FrameCount = frames, Frames = result, Palette = pal };
        return true;
    }

    private static void DecodeFrame(int[] canvas, int w, int h, ReadOnlySpan<byte> data, int rleValMode0)
    {
        int ptr = 1;
        int x = 0;
        while (x < w && ptr < data.Length)
        {
            if (data[ptr] == 0xFF)
            {
                // Empty column.
                ptr++;
                x++;
                continue;
            }

            if (ptr + 4 > data.Length)
                break;

            int rleIndicator = data[ptr];
            int nextCtl = ptr + 2 + data[ptr + 1];
            int paintLen = data[ptr + 2];
            int y = data[ptr + 3];

            int rleVal = rleIndicator switch
            {
                0x00 => rleValMode0,
                0x80 => 0xE0,
                _ => throw new InvalidDataException($"Unrecognised RLE indicator 0x{rleIndicator:X2}.")
            };

            ptr += 4;
            int blockStart = ptr;
            int blockLen = paintLen;
            int nr = ptr;

            while (nr < nextCtl && nr < data.Length)
            {
                while (nr < blockStart + blockLen && nr < nextCtl && nr < data.Length)
                {
                    int b = data[nr];
                    if (b >= rleVal)
                    {
                        int runLen = b - rleVal + 1;
                        int colour = nr + 1 < data.Length ? data[nr + 1] : 0;
                        for (int k = 0; k < runLen; k++)
                        {
                            if (y >= 0 && y < h)
                                canvas[y * w + x] = colour;
                            y++;
                        }
                        nr += 2;
                    }
                    else
                    {
                        if (y >= 0 && y < h)
                            canvas[y * w + x] = b;
                        nr++;
                        y++;
                    }
                }

                if (nr < nextCtl && nr + 1 < data.Length)
                {
                    y += data[nr + 1];
                    blockStart = nr + 2;
                    blockLen = data[nr];
                    nr += 2;
                }
            }

            ptr = nextCtl;
            x++;
        }
    }

    /// <summary>
    /// Convert a decoded frame to RGBA8 using this image's palette.
    /// Unpainted (-1) becomes transparent for sprites and opaque black for
    /// full-screen (320×200) images.
    /// </summary>
    public byte[] ToRgba(int[] pixels, bool fullScreen)
    {
        var rgba = new byte[pixels.Length * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            int idx = pixels[i];
            int o = i * 4;
            if (idx < 0)
            {
                if (fullScreen)
                {
                    rgba[o] = 0;
                    rgba[o + 1] = 0;
                    rgba[o + 2] = 0;
                    rgba[o + 3] = 255;
                }
                // else: all zero == transparent
            }
            else
            {
                int p = idx * 3;
                rgba[o] = Palette.Rgb[p];
                rgba[o + 1] = Palette.Rgb[p + 1];
                rgba[o + 2] = Palette.Rgb[p + 2];
                rgba[o + 3] = 255;
            }
        }
        return rgba;
    }
}
