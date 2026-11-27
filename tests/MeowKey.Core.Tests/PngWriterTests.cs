using System.IO.Compression;
using MeowKey.Core.Imaging;

namespace MeowKey.Core.Tests;

public class PngWriterTests
{
    [Fact]
    public void WritesValidSignatureAndChunks()
    {
        var px = new byte[2 * 2 * 4];
        px[0] = 255; px[3] = 255; // opaque blue pixel (BGRA)
        using var ms = new MemoryStream();
        PngWriter.Write(ms, 2, 2, px, 8);
        var b = ms.ToArray();
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, b[..8]);
        Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(b, 12, 4));
        Assert.Equal("IEND", System.Text.Encoding.ASCII.GetString(b, b.Length - 8, 4));
    }

    [Fact]
    public void Apng_HasAnimationControl_AndOneFrameControlPerFrame()
    {
        var frames = Enumerable.Range(0, 3).Select(i => Enumerable.Repeat((byte)(i * 80), 2 * 2 * 4).ToArray()).ToList();
        using var ms = new MemoryStream();
        ApngWriter.Write(ms, 2, 2, frames, 8, fps: 25);
        var text = System.Text.Encoding.ASCII.GetString(ms.ToArray());
        Assert.Contains("acTL", text);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(text, "fcTL").Count);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(text, "fdAT").Count);
        Assert.EndsWith("IEND", text[..^4]);
    }

    [Fact]
    public void Crc32_KnownValue() => Assert.Equal(0xCBF43926u, PngWriter.Crc32("123456789"u8));

    [Fact]
    public void PixelData_Unpremultiplied_AsRgba()
    {
        // One half-transparent premultiplied red pixel: B=0 G=0 R=128 A=128 → straight R=255.
        var px = new byte[] { 0, 0, 128, 128 };
        using var ms = new MemoryStream();
        PngWriter.Write(ms, 1, 1, px, 4);
        var b = ms.ToArray();
        // IDAT starts after signature(8) + IHDR chunk(25): length(4) type(4) data...
        int idatLen = (b[33] << 24) | (b[34] << 16) | (b[35] << 8) | b[36];
        using var z = new ZLibStream(new MemoryStream(b, 41, idatLen), CompressionMode.Decompress);
        var raw = new byte[5];
        z.ReadExactly(raw);
        Assert.Equal(new byte[] { 0, 255, 0, 0, 128 }, raw);
    }
}
