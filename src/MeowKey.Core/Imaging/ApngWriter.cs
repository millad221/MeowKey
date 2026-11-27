using System.Buffers.Binary;
using System.IO.Compression;

namespace MeowKey.Core.Imaging;

/// <summary>Minimal animated PNG (APNG) encoder: full frames, RGBA8, fixed frame delay.</summary>
public static class ApngWriter
{
    /// <param name="frames">Each frame as BGRA premultiplied pixels with the given stride.</param>
    /// <param name="fps">Playback rate; the animation loops forever.</param>
    public static void Write(Stream s, int width, int height, IReadOnlyList<byte[]> frames, int stride, int fps)
    {
        if (frames.Count == 0) throw new ArgumentException("No frames", nameof(frames));
        s.Write([137, 80, 78, 71, 13, 10, 26, 10]);

        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..], height);
        ihdr[8] = 8; ihdr[9] = 6;
        PngWriter.WriteChunk(s, "IHDR"u8, ihdr);

        Span<byte> actl = stackalloc byte[8];
        BinaryPrimitives.WriteInt32BigEndian(actl, frames.Count);
        BinaryPrimitives.WriteInt32BigEndian(actl[4..], 0); // loop forever
        PngWriter.WriteChunk(s, "acTL"u8, actl);

        int seq = 0;
        Span<byte> fctl = stackalloc byte[26];
        for (int f = 0; f < frames.Count; f++)
        {
            BinaryPrimitives.WriteInt32BigEndian(fctl, seq++);
            BinaryPrimitives.WriteInt32BigEndian(fctl[4..], width);
            BinaryPrimitives.WriteInt32BigEndian(fctl[8..], height);
            BinaryPrimitives.WriteInt32BigEndian(fctl[12..], 0);
            BinaryPrimitives.WriteInt32BigEndian(fctl[16..], 0);
            BinaryPrimitives.WriteUInt16BigEndian(fctl[20..], 1);
            BinaryPrimitives.WriteUInt16BigEndian(fctl[22..], (ushort)fps);
            fctl[24] = 0; // dispose: none
            fctl[25] = 0; // blend: source
            PngWriter.WriteChunk(s, "fcTL"u8, fctl);

            var data = Compress(PngWriter.ToRgbaRows(width, height, frames[f], stride));
            if (f == 0)
            {
                PngWriter.WriteChunk(s, "IDAT"u8, data);
            }
            else
            {
                var fdat = new byte[data.Length + 4];
                BinaryPrimitives.WriteInt32BigEndian(fdat, seq++);
                data.CopyTo(fdat, 4);
                PngWriter.WriteChunk(s, "fdAT"u8, fdat);
            }
        }
        PngWriter.WriteChunk(s, "IEND"u8, ReadOnlySpan<byte>.Empty);
    }

    private static byte[] Compress(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw);
        return ms.ToArray();
    }
}
