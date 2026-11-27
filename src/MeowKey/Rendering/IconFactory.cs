using System.Buffers.Binary;
using System.Numerics;
using MeowKey.Core.Cat;
using MeowKey.Core.Imaging;
using MeowKey.Platform;
using Vortice.Mathematics;

namespace MeowKey.Rendering;

/// <summary>Renders the cat's head as an icon: HICON for the tray, multi-size .ico for the exe.</summary>
internal static unsafe class IconFactory
{
    // Head + ears region of the cat design box.
    private const float CropX = 40f, CropY = 6f, CropSize = 176f;

    private static byte[] RenderHead(CatAppearance look, int size, out int stride)
    {
        using var gpu = GpuContext.CreateOffscreen(size, size);
        using var cat = new CatRenderer(gpu, look);
        var pose = new CatPose { Breath = 0.5f, PupilDilation = 0.5f, Tail = new TailChain() };
        gpu.Ctx.BeginDraw();
        gpu.Ctx.Transform = Matrix3x2.Identity;
        gpu.Ctx.Clear(new Color4(0, 0, 0, 0));
        cat.DrawHead(pose, Matrix3x2.CreateTranslation(-CropX, -CropY) * Matrix3x2.CreateScale(size / CropSize));
        gpu.EndDrawAndPresent();
        return gpu.ReadPixels(out stride);
    }

    /// <summary>Creates an HICON (caller destroys it with DestroyIcon).</summary>
    public static nint CreateHIcon(CatAppearance look, int size)
    {
        var px = RenderHead(look, size, out int stride);
        var xor = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int s = y * stride + x * 4, d = (y * size + x) * 4;
                byte a = px[s + 3];
                // Icons use straight (non-premultiplied) alpha.
                for (int c = 0; c < 3; c++)
                    xor[d + c] = a == 0 ? (byte)0 : (byte)Math.Min(255, px[s + c] * 255 / a);
                xor[d + 3] = a;
            }
        int andStride = ((size + 15) / 16) * 2;
        var and = new byte[andStride * size];
        fixed (byte* pa = and)
        fixed (byte* px2 = xor)
            return Win32.CreateIcon(Win32.GetModuleHandleW(null), size, size, 1, 32, pa, px2);
    }

    /// <summary>Writes a PNG-compressed multi-resolution .ico file.</summary>
    public static int WriteIco(string path)
    {
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        var pngs = new List<byte[]>();
        foreach (var s in sizes)
        {
            var px = RenderHead(CatAppearance.Default, s, out int stride);
            using var ms = new MemoryStream();
            PngWriter.Write(ms, s, s, px, stride);
            pngs.Add(ms.ToArray());
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var f = File.Create(path);
        Span<byte> hdr = stackalloc byte[6];
        BinaryPrimitives.WriteUInt16LittleEndian(hdr[2..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(hdr[4..], (ushort)sizes.Length);
        f.Write(hdr);
        int offset = 6 + 16 * sizes.Length;
        Span<byte> e = stackalloc byte[16];
        for (int i = 0; i < sizes.Length; i++)
        {
            e.Clear();
            e[0] = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
            e[1] = e[0];
            BinaryPrimitives.WriteUInt16LittleEndian(e[4..], 1);   // planes
            BinaryPrimitives.WriteUInt16LittleEndian(e[6..], 32);  // bpp
            BinaryPrimitives.WriteInt32LittleEndian(e[8..], pngs[i].Length);
            BinaryPrimitives.WriteInt32LittleEndian(e[12..], offset);
            f.Write(e);
            offset += pngs[i].Length;
        }
        foreach (var p in pngs) f.Write(p);
        return 0;
    }
}
