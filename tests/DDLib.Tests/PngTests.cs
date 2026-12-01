using System.Buffers.Binary;
using System.IO.Compression;
using DDLib.Dev;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the PNG writer used by screenshots.</summary>
public sealed class PngTests
{
    /// <summary>Joins the IDAT chunks of a PNG and inflates them.</summary>
    /// <param name="png">The PNG file.</param>
    /// <returns>The filtered scanlines.</returns>
    private static byte[] Inflate(byte[] png)
    {
        var data = new MemoryStream();
        for (var at = 8; at < png.Length;)
        {
            var len = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            if (png.AsSpan(at + 4, 4).SequenceEqual("IDAT"u8)) data.Write(png, at + 8, len);
            at += 12 + len;
        }
        data.Position = 0;
        using var z = new ZLibStream(data, CompressionMode.Decompress);
        var rows = new MemoryStream();
        z.CopyTo(rows);
        return rows.ToArray();
    }

    /// <summary>The file starts with the PNG signature and IHDR, and ends with the standard IEND chunk.</summary>
    [Fact]
    public void Encode_HasSignatureIhdrAndStandardIend()
    {
        var png = Png.Encode(new byte[3 * 2 * 4], 3, 2);

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        Assert.True(png.AsSpan(12, 4).SequenceEqual("IHDR"u8));
        Assert.Equal(3, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
        Assert.Equal(new byte[] { 8, 6, 0, 0, 0 }, png[24..29]);
        Assert.Equal(new byte[] { 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 }, png[^12..]);
    }

    /// <summary>The image data inflates to each row with filter byte 0 in front.</summary>
    [Fact]
    public void Encode_IdatInflatesToFilteredRows()
    {
        byte[] rgba = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];

        var rows = Inflate(Png.Encode(rgba, 2, 2));

        Assert.Equal(new byte[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 0, 9, 10, 11, 12, 13, 14, 15, 16 }, rows);
    }

    /// <summary>A bottom-up GL frame comes out top-down, at half size, with full alpha.</summary>
    [Fact]
    public void FromGl_FlipsAndHalves()
    {
        // 4x2, bottom row first. Pixel (x, y) is (10 * y + x, 0, 0, 7).
        var rgba = new byte[4 * 2 * 4];
        for (var y = 0; y < 2; y++)
            for (var x = 0; x < 4; x++)
                rgba[(y * 4 + x) * 4] = (byte)(10 * y + x);
        for (var i = 3; i < rgba.Length; i += 4) rgba[i] = 7;

        var png = Png.FromGl(rgba, 4, 2, 2, out var w, out var h);

        Assert.Equal((2, 1), (w, h));
        Assert.Equal(new byte[] { 0, 10, 0, 0, 255, 12, 0, 0, 255 }, Inflate(png));
    }
}
