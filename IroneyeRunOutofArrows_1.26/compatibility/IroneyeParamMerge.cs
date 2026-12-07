using System;
using System.Collections.Generic;
using System.Linq;

public sealed class IroneyeParamMerge
{
    private sealed class Param
    {
        public readonly byte[] Bytes;
        public readonly int Tail;
        public readonly int RowSize;
        public readonly int FirstData;
        public readonly SortedDictionary<(int Id, int Occurrence),(int Offset, long Name, int Extra)> Rows = new();
        public Param(byte[] bytes)
        {
            Bytes = bytes;
            int count = BitConverter.ToUInt16(bytes, 10);
            Tail = BitConverter.ToInt32(bytes, 0);
            FirstData = checked((int)BitConverter.ToUInt64(bytes, 0x30));
            if (count == 0 || bytes[0x2d] != 0x85 || bytes[0x2e] != 7 ||
                Tail != BitConverter.ToInt64(bytes, 0x10) || Tail > bytes.Length ||
                FirstData < 64 + 24 * count || FirstData >= 80 + 24 * count || Tail <= FirstData ||
                (Tail - FirstData) % count != 0)
                throw new InvalidOperationException($"Unsupported PARAM layout: count={count}, flags={bytes[0x2d]:X2}/{bytes[0x2e]:X2}, first={FirstData}, table={64+24*count}, tail={Tail}, type={BitConverter.ToInt64(bytes, 0x10)}, file={bytes.Length}");
            RowSize = (Tail - FirstData) / count;
            var occurrences = new Dictionary<int, int>();
            for (int i = 0; i < count; i++)
            {
                int entry = 64 + 24 * i;
                int id = BitConverter.ToInt32(bytes, entry);
                int offset = checked((int)BitConverter.ToUInt64(bytes, entry + 8));
                long name = BitConverter.ToInt64(bytes, entry + 16);
                if (offset < FirstData || offset > Tail - RowSize ||
                    (offset - FirstData) % RowSize != 0 || (name != 0 && (name < Tail || name >= bytes.Length)))
                    throw new InvalidOperationException($"Invalid PARAM row {id}");
                occurrences.TryGetValue(id, out int occurrence);
                occurrences[id] = occurrence + 1;
                Rows.Add((id, occurrence), (offset, name, BitConverter.ToInt32(bytes, entry + 4)));
            }
        }
        public byte[] Row((int Id, int Occurrence) id) =>
            Rows.TryGetValue(id, out var row) ? Bytes.AsSpan(row.Offset, RowSize).ToArray() : null;
    }

    private static bool Equal(byte[] left, byte[] right) =>
        left == right || (left != null && right != null && left.AsSpan().SequenceEqual(right));

    public sealed record ByteEdit(int Offset, byte Before, byte After);
    public sealed record RowDelta(int Id, int Occurrence, string AddedBytes, bool Removed, ByteEdit[] Edits);
    public sealed record TableDelta(int RowSize, RowDelta[] Rows);

    public static TableDelta Describe(byte[] vanilla, byte[] mod)
    {
        var baseline = new Param(vanilla);
        var changed = new Param(mod);
        if (baseline.RowSize != changed.RowSize)
            throw new InvalidOperationException("Cannot describe a patch across different PARAM layouts");
        var rows = new List<RowDelta>();
        foreach (var id in baseline.Rows.Keys.Union(changed.Rows.Keys).OrderBy(id => id))
        {
            var before = baseline.Row(id);
            var after = changed.Row(id);
            if (Equal(before, after)) continue;
            string added = before == null ? Convert.ToBase64String(after) : null;
            var edits = new List<ByteEdit>();
            if (before != null && after != null)
            {
                for (int i = 0; i < before.Length; i++)
                    if (before[i] != after[i]) edits.Add(new ByteEdit(i, before[i], after[i]));
            }
            rows.Add(new RowDelta(id.Id, id.Occurrence, added, after == null, edits.ToArray()));
        }
        return new TableDelta(changed.RowSize, rows.ToArray());
    }

    public static byte[] Merge(string table, byte[] vanilla, byte[] ironeye, byte[] moreWeapons)
    {
        var b = new Param(vanilla);
        var a = new Param(ironeye);
        var m = new Param(moreWeapons);
        if (b.RowSize != a.RowSize || a.RowSize != m.RowSize)
            throw new InvalidOperationException($"{table} row sizes differ: vanilla={b.RowSize} ironeye={a.RowSize} moreWeapons={m.RowSize}");
        var rows = new SortedDictionary<(int Id, int Occurrence),byte[]>();
        foreach (var id in a.Rows.Keys.Union(b.Rows.Keys).Union(m.Rows.Keys))
        {
            var baseline = b.Row(id);
            var iron = a.Row(id);
            var weapons = m.Row(id);
            byte[] row = weapons;
            if (!Equal(iron, baseline) && !Equal(iron, weapons))
            {
                if (Equal(weapons, baseline)) row = iron;
                else
                {
                    if (baseline == null || iron == null || weapons == null)
                        throw new InvalidOperationException($"{table} row {id} added or removed by both mods");
                    for (int j = 0; j < baseline.Length; j++)
                    {
                        if (iron[j] == baseline[j] || iron[j] == weapons[j]) continue;
                        if (weapons[j] != baseline[j])
                            throw new InvalidOperationException($"{table} row {id}, offset {j}: both mods changed this field ({baseline[j]}, {iron[j]}, {weapons[j]})");
                        row[j] = iron[j];
                    }
                }
            }
            if (row != null) rows.Add(id, row);
        }
        return Write(m, rows);
    }

    public static byte[] RemoveRow(byte[] bytes, int id)
    {
        var param = new Param(bytes);
        var rows = new SortedDictionary<(int Id, int Occurrence),byte[]>();
        if (!param.Rows.ContainsKey((id, 0)) || param.Rows.ContainsKey((id, 1)))
            throw new InvalidOperationException($"Expected one PARAM row {id}");
        foreach (var key in param.Rows.Keys)
            if (key.Id != id) rows.Add(key, param.Row(key));
        return Write(param, rows);
    }

    public static void ReplaceInt32(byte[] bytes, int id, int offset, int expected, int value)
    {
        var param = new Param(bytes);
        if (!param.Rows.TryGetValue((id, 0), out var row) || param.Rows.ContainsKey((id, 1)) ||
            offset < 0 || offset > param.RowSize - sizeof(int) ||
            BitConverter.ToInt32(bytes, row.Offset + offset) != expected)
            throw new InvalidOperationException($"Unexpected PARAM row {id} at offset {offset}");
        BitConverter.GetBytes(value).CopyTo(bytes, row.Offset + offset);
    }

    private static byte[] Write(Param m, SortedDictionary<(int Id, int Occurrence),byte[]> rows)
    {
        int first = (64 + rows.Count * 24 + 15) & ~15;
        int tail = first + rows.Count * m.RowSize;
        var output = new byte[tail + m.Bytes.Length - m.Tail];
        Array.Copy(m.Bytes, output, 64);
        m.Bytes.AsSpan(m.Tail).CopyTo(output.AsSpan(tail));
        BitConverter.GetBytes(tail).CopyTo(output, 0);
        BitConverter.GetBytes(checked((ushort)rows.Count)).CopyTo(output, 10);
        BitConverter.GetBytes((long)tail).CopyTo(output, 0x10);
        BitConverter.GetBytes((long)first).CopyTo(output, 0x30);
        int index = 0;
        foreach (var pair in rows)
        {
            int entry = 64 + index * 24;
            int data = first + index * m.RowSize;
            BitConverter.GetBytes(pair.Key.Id).CopyTo(output, entry);
            BitConverter.GetBytes((long)data).CopyTo(output, entry + 8);
            if (m.Rows.TryGetValue(pair.Key, out var old))
            {
                BitConverter.GetBytes(old.Extra).CopyTo(output, entry + 4);
                if (old.Name != 0)
                    BitConverter.GetBytes(old.Name + tail - m.Tail).CopyTo(output, entry + 16);
            }
            pair.Value.CopyTo(output, data);
            index++;
        }
        return output;
    }
}
