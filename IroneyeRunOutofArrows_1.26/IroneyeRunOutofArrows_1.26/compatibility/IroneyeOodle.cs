using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;

public static class IroneyeOodle
{
    private const string Library = @"__IRONEYE_OODLE_DLL__";
    [DllImport(Library)]
    private static extern long OodleLZ_Decompress(byte[] src, long size, byte[] dst, long expected,
        int fuzz, int crc, int verbosity, IntPtr buffer, long bufferSize, IntPtr callback, IntPtr context,
        IntPtr memory, long memorySize, int phase);
    [DllImport(Library)]
    private static extern long OodleLZ_GetCompressedBufferSizeNeeded(int codec, long length);
    [DllImport(Library)]
    private static extern long OodleLZ_Compress(int codec, byte[] src, long size, byte[] dst, int level,
        IntPtr options, IntPtr dictionary, IntPtr longRangeMatcher, IntPtr scratch, long scratchSize);

    public static byte[] Unwrap(byte[] input)
    {
        if (!input.AsSpan(0x28, 4).SequenceEqual(new byte[]{75,82,65,75}))
            throw new InvalidDataException("Expected a Kraken DCX");
        int size = BinaryPrimitives.ReadInt32BigEndian(input.AsSpan(0x1c, 4));
        int compressed = BinaryPrimitives.ReadInt32BigEndian(input.AsSpan(0x20, 4));
        var result = new byte[size];
        var source = input.AsSpan(0x4c, compressed).ToArray();
        if (OodleLZ_Decompress(source, compressed, result, size, 1, 0, 0, IntPtr.Zero, 0, IntPtr.Zero,
            IntPtr.Zero, IntPtr.Zero, 0, 3) != size) throw new InvalidDataException("Oodle decompression failed");
        return result;
    }

    public static byte[] Pack(byte[] input, byte[] template)
    {
        var buffer = new byte[checked((int)OodleLZ_GetCompressedBufferSizeNeeded(8, input.Length))];
        int compressed = checked((int)OodleLZ_Compress(8, input, input.Length, buffer, template[0x30],
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0));
        if (compressed <= 0) throw new InvalidDataException("Oodle compression failed");
        var result = new byte[(0x4c + compressed + 15) & ~15];
        template.AsSpan(0, 0x4c).CopyTo(result);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(0x1c, 4), input.Length);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(0x20, 4), compressed);
        buffer.AsSpan(0, compressed).CopyTo(result.AsSpan(0x4c));
        if (!Unwrap(result).AsSpan().SequenceEqual(input)) throw new InvalidDataException("DCX round trip failed");
        return result;
    }
}

