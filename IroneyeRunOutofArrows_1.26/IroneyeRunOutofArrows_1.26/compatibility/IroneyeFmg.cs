using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public static class IroneyeFmg
{
    public static SortedDictionary<int,string> Read(byte[] bytes)
    {
        if (BitConverter.ToInt32(bytes, 0) != 0x20000) throw new InvalidDataException("FMG format");
        var strings = new SortedDictionary<int,string>();
        int count = BitConverter.ToInt32(bytes, 12);
        int entries = BitConverter.ToInt32(bytes, 16);
        int table = checked((int)BitConverter.ToInt64(bytes, 24));
        for (int i = 0; i < count; i++)
        {
            int group = 40 + 16 * i;
            int index = BitConverter.ToInt32(bytes, group);
            int first = BitConverter.ToInt32(bytes, group + 4);
            int last = BitConverter.ToInt32(bytes, group + 8);
            for (int id = first; id <= last; id++)
            {
                int offset = checked((int)BitConverter.ToInt64(bytes, table + 8 * index++));
                string text = null;
                if (offset != 0)
                {
                    int end = offset;
                    while (end + 1 < bytes.Length && (bytes[end] != 0 || bytes[end + 1] != 0)) end += 2;
                    if (end + 1 >= bytes.Length) throw new InvalidDataException("Unterminated FMG string");
                    text = Encoding.Unicode.GetString(bytes, offset, end - offset);
                }
                strings.Add(id, text);
            }
        }
        if (strings.Count != entries) throw new InvalidDataException("FMG entries");
        return strings;
    }

    public static byte[] Write(byte[] template, SortedDictionary<int,string> strings)
    {
        var groups = new List<(int Index, int First, int Last)>();
        var offsets = new List<long>();
        using var text = new MemoryStream();
        foreach (var pair in strings)
        {
            if (groups.Count > 0 && groups[^1].Last + 1 == pair.Key)
            {
                var group = groups[^1];
                groups[^1] = (group.Index, group.First, pair.Key);
            }
            else groups.Add((offsets.Count, pair.Key, pair.Key));
            offsets.Add(pair.Value == null ? -1 : text.Length);
            if (pair.Value == null) continue;
            text.Write(Encoding.Unicode.GetBytes(pair.Value));
            text.WriteByte(0);
            text.WriteByte(0);
        }
        int table = 40 + 16 * groups.Count;
        int start = table + 8 * offsets.Count;
        var header = template.AsSpan(0, 40).ToArray();
        BitConverter.GetBytes(checked(start + (int)text.Length)).CopyTo(header, 4);
        BitConverter.GetBytes(groups.Count).CopyTo(header, 12);
        BitConverter.GetBytes(offsets.Count).CopyTo(header, 16);
        BitConverter.GetBytes((long)table).CopyTo(header, 24);
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(header);
        foreach (var group in groups)
        {
            writer.Write(group.Index);
            writer.Write(group.First);
            writer.Write(group.Last);
            writer.Write(0);
        }
        foreach (long offset in offsets) writer.Write(offset < 0 ? 0L : start + offset);
        text.WriteTo(output);
        var result = output.ToArray();
        var check = Read(result);
        foreach (var pair in strings)
            if (!check.TryGetValue(pair.Key, out string value) || value != pair.Value) throw new InvalidDataException("FMG round trip");
        return result;
    }
}
