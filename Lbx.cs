namespace MomExtract;

/// <summary>
/// Minimal reader for MicroProse ".LBX" archives (Master of Magic / Master of
/// Orion era). Header layout:
///
///   u16 entry_count
///   u32 magic = 0x0000FEAD
///   u16 content_kind (0 image/sound, 1 driver, 2 font, 5 data table)
///   u32 offsets[entry_count]   (absolute, little-endian)
///   u32 end_offset             (= file length)
///   ... zero padding to 0x200 ...
///   name table @ 0x200: 32 bytes/entry = filename[9] + description[23]
///   file data @ offsets[i]
/// </summary>
public sealed class LbxEntry
{
    public int Index;
    public string Name = "";
    public string Description = "";
    public byte[] Data = Array.Empty<byte>();
}

public sealed class LbxArchive
{
    public ushort Kind;
    public List<LbxEntry> Entries = new();

    public static LbxArchive Parse(byte[] raw)
    {
        if (raw.Length < 12)
            throw new InvalidDataException("File too small to be an LBX archive.");

        using var r = new BinaryReader(new MemoryStream(raw));
        int count = r.ReadUInt16();
        uint magic = r.ReadUInt32();
        if (magic != 0xFEAD)
            throw new InvalidDataException($"Bad LBX signature 0x{magic:X8} (expected 0x0000FEAD).");

        ushort kind = r.ReadUInt16();

        var offsets = new uint[count + 1];
        for (int i = 0; i < count + 1; i++)
            offsets[i] = r.ReadUInt32();

        long firstFile = offsets.Length > 0 ? offsets[0] : raw.Length;

        var archive = new LbxArchive { Kind = kind };
        for (int i = 0; i < count; i++)
        {
            long start = offsets[i];
            long end = offsets[i + 1];
            if (start < 0 || end < start || end > raw.Length)
                throw new InvalidDataException($"Entry {i}: bad offsets {start}..{end} (file {raw.Length}).");

            string name = "", desc = "";
            // Name table only where a full 32-byte record fits before the data.
            long recordEnd = 0x200L + (i + 1) * 32;
            if (recordEnd <= firstFile)
            {
                int p = 0x200 + i * 32;
                name = ReadFixedString(raw, p, 9);
                desc = ReadFixedString(raw, p + 9, 23);
            }

            var data = new byte[end - start];
            Array.Copy(raw, start, data, 0, data.Length);
            archive.Entries.Add(new LbxEntry { Index = i, Name = name, Description = desc, Data = data });
        }

        return archive;
    }

    private static string ReadFixedString(byte[] buf, int offset, int length)
    {
        int end = offset + length;
        int nul = offset;
        while (nul < end && nul < buf.Length && buf[nul] != 0)
            nul++;
        int n = Math.Min(nul, end) - offset;
        return n <= 0 ? "" : System.Text.Encoding.Latin1.GetString(buf, offset, n);
    }
}
