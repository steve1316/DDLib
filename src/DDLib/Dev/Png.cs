using System.Buffers.Binary;
using System.IO.Compression;

namespace DDLib.Dev;

/// <summary>Writes screenshots as PNG files. Only what screenshots need: 8-bit RGBA, no filtering.</summary>
public static class Png
{
    /// <summary>CRC-32 table for chunk checksums.</summary>
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Builds the standard CRC-32 table.</summary>
    /// <returns>256 entries.</returns>
    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    /// <summary>Encodes an 8-bit RGBA image, top row first.</summary>
    /// <param name="rgba">Pixels, 4 bytes each.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <returns>The PNG file.</returns>
    public static byte[] Encode(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var stride = width * 4;
        var deflated = new MemoryStream();
        using (var z = new ZLibStream(deflated, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (var y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(rgba.Slice(y * stride, stride));
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 6;

        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR"u8, header);
        WriteChunk(png, "IDAT"u8, deflated.GetBuffer().AsSpan(0, (int)deflated.Length));
        WriteChunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    /// <summary>Encodes a frame read with `glReadPixels`: flips it upright, shrinks it and makes it opaque.</summary>
    /// <param name="rgba">Pixels, bottom row first.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="scale">2 keeps every second pixel. Anything else keeps all of them.</param>
    /// <param name="outW">Width of the PNG.</param>
    /// <param name="outH">Height of the PNG.</param>
    /// <returns>The PNG file.</returns>
    public static byte[] FromGl(ReadOnlySpan<byte> rgba, int width, int height, int scale, out int outW, out int outH)
    {
        if (scale != 2) scale = 1;
        outW = width / scale;
        outH = height / scale;
        var pixels = new byte[outW * outH * 4];
        for (var y = 0; y < outH; y++)
        {
            var src = rgba.Slice((height - 1 - y * scale) * width * 4);
            var dst = pixels.AsSpan(y * outW * 4);
            for (var x = 0; x < outW; x++)
            {
                src.Slice(x * scale * 4, 3).CopyTo(dst.Slice(x * 4));
                dst[x * 4 + 3] = 255;
            }
        }
        return Encode(pixels, outW, outH);
    }

    /// <summary>Writes one chunk: length, type, data and CRC.</summary>
    /// <param name="png">Output.</param>
    /// <param name="type">Four-letter chunk type.</param>
    /// <param name="data">Chunk data.</param>
    private static void WriteChunk(Stream png, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        png.Write(word);
        png.Write(type);
        png.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~Crc(Crc(0xFFFFFFFF, type), data));
        png.Write(word);
    }

    /// <summary>Feeds bytes into a running CRC-32.</summary>
    /// <param name="crc">CRC so far.</param>
    /// <param name="bytes">More bytes.</param>
    /// <returns>The updated CRC.</returns>
    private static uint Crc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
