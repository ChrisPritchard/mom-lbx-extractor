using System.Buffers.Binary;

namespace MomExtract;

public static class Converters
{
    /// <summary>
    /// Fixed-record data table: u16 count, u16 record size, then records.
    /// Returns null if the header doesn't look like a table.
    /// </summary>
    public static List<byte[]>? ParseDataTable(byte[] data)
    {
        if (data.Length < 4)
            return null;

        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0, 2));
        int recSize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2, 2));
        if (count == 0 || recSize == 0)
            return null;
        if (4L + (long)count * recSize > data.Length + recSize)
            return null;

        var records = new List<byte[]>(count);
        for (int i = 0; i < count; i++)
        {
            int s = 4 + i * recSize;
            int e = Math.Min(s + recSize, data.Length);
            if (s >= data.Length)
                break;
            var rec = new byte[e - s];
            Array.Copy(data, s, rec, 0, rec.Length);
            records.Add(rec);
        }
        return records;
    }
}
