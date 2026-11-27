using System.Buffers.Binary;
using System.IO.Compression;

namespace MeowKey.Core.Imaging;

/// <summary>Minimal PNG encoder (RGBA8, no filtering) for snapshot output.</summary>
public static class PngWriter
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <param name="bgraPremultiplied">Pixel rows in BGRA, premultiplied alpha (Direct2D format).</param>
    public static void Write(Stream s, int width, int height, ReadOnlySpan<byte> bgraPremultiplied, int stride)
    {
        s.Write([137, 80, 78, 71, 13, 10, 26, 10]);

        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..], height);
        ihdr[8] = 8;  // bit depth
        ihdr[9] = 6;  // color type RGBA
        ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
        WriteChunk(s, "IHDR"u8, ihdr);

        var raw = ToRgbaRows(width, height, bgraPremultiplied, stride);
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(raw);
        WriteChunk(s, "IDAT"u8, compressed.ToArray());
        WriteChunk(s, "IEND"u8, ReadOnlySpan<byte>.Empty);
    }

    public static uint Crc32(ReadOnlySpan<byte> data) => ~UpdateCrc(0xFFFFFFFFu, data);

    /// <summary>Un-premultiplies BGRA rows into PNG scanlines (filter byte + RGBA).</summary>
    internal static byte[] ToRgbaRows(int width, int height, ReadOnlySpan<byte> bgraPremultiplied, int stride)
    {
        var raw = new byte[height * (1 + width * 4)];
        int o = 0;
        for (int y = 0; y < height; y++)
        {
            raw[o++] = 0; // filter: none
            var row = bgraPremultiplied.Slice(y * stride, width * 4);
            for (int x = 0; x < width; x++)
            {
                byte b = row[x * 4], g = row[x * 4 + 1], r = row[x * 4 + 2], a = row[x * 4 + 3];
                if (a is > 0 and < 255)
                {
                    r = (byte)Math.Min(255, (r * 255 + a / 2) / a);
                    g = (byte)Math.Min(255, (g * 255 + a / 2) / a);
                    b = (byte)Math.Min(255, (b * 255 + a / 2) / a);
                }
                raw[o++] = r; raw[o++] = g; raw[o++] = b; raw[o++] = a;
            }
        }
        return raw;
    }

    internal static void WriteChunk(Stream s, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buf, data.Length);
        s.Write(buf);
        s.Write(type);
        s.Write(data);
        uint crc = ~UpdateCrc(UpdateCrc(0xFFFFFFFFu, type), data);
        BinaryPrimitives.WriteUInt32BigEndian(buf, crc);
        s.Write(buf);
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }
}
