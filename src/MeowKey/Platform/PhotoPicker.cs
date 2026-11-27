using System.Runtime.InteropServices;

namespace MeowKey.Platform;

/// <summary>
/// Lets the user pick a photo and decodes it with the Windows Imaging Component (JPEG, PNG, BMP,
/// GIF, TIFF, HEIC/WebP when the system has the codec), scaled down to a small BGRA buffer.
/// </summary>
internal static unsafe partial class PhotoPicker
{
    private const uint OFN_FILEMUSTEXIST = 0x1000, OFN_PATHMUSTEXIST = 0x800, OFN_EXPLORER = 0x80000, OFN_NOCHANGEDIR = 0x8;

    [StructLayout(LayoutKind.Sequential)]
    private struct OPENFILENAMEW
    {
        public uint lStructSize;
        public nint hwndOwner, hInstance;
        public char* lpstrFilter, lpstrCustomFilter;
        public uint nMaxCustFilter, nFilterIndex;
        public char* lpstrFile;
        public uint nMaxFile;
        public char* lpstrFileTitle;
        public uint nMaxFileTitle;
        public char* lpstrInitialDir, lpstrTitle;
        public uint Flags;
        public ushort nFileOffset, nFileExtension;
        public char* lpstrDefExt;
        public nint lCustData, lpfnHook;
        public char* lpTemplateName;
        public void* pvReserved;
        public uint dwReserved, FlagsEx;
    }

    [LibraryImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetOpenFileName(OPENFILENAMEW* ofn);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint coInit);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, void** obj);

    /// <summary>Shows the system "Open" dialog for pictures. Null if cancelled.</summary>
    public static string? Pick(nint owner, string title, string filterName)
    {
        const int max = 1024;
        char* file = stackalloc char[max];
        file[0] = '\0';
        string filter = filterName + "\0*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic\0\0";
        fixed (char* f = filter)
        fixed (char* t = title)
        {
            var ofn = new OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = f,
                nFilterIndex = 1,
                lpstrFile = file,
                nMaxFile = max,
                lpstrTitle = t,
                Flags = OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_EXPLORER | OFN_NOCHANGEDIR,
            };
            return GetOpenFileName(&ofn) ? new string(file) : null;
        }
    }

    /// <summary>Decodes a picture into 32-bit BGRA, its longer side scaled to at most <paramref name="maxSide"/>.</summary>
    public static bool TryLoad(string path, int maxSide, out byte[] pixels, out int width, out int height)
    {
        pixels = Array.Empty<byte>();
        width = height = 0;
        CoInitializeEx(0, 2 /* COINIT_APARTMENTTHREADED */);

        var clsid = new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a");   // CLSID_WICImagingFactory
        var iid = new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70");     // IID_IWICImagingFactory
        void* factory = null, decoder = null, frame = null, scaler = null, converter = null;
        try
        {
            if (CoCreateInstance(&clsid, 0, 1 /* CLSCTX_INPROC_SERVER */, &iid, &factory) < 0) return false;
            fixed (char* p = path)
            {
                // IWICImagingFactory::CreateDecoderFromFilename(path, vendor, GENERIC_READ, cache on demand, out decoder)
                var create = (delegate* unmanaged[Stdcall]<void*, char*, Guid*, uint, int, void**, int>)Slot(factory, 3);
                if (create(factory, p, null, 0x80000000, 0, &decoder) < 0) return false;
            }
            // IWICBitmapDecoder::GetFrame(0, out frame)
            if (((delegate* unmanaged[Stdcall]<void*, uint, void**, int>)Slot(decoder, 13))(decoder, 0, &frame) < 0) return false;
            uint w, h;
            if (((delegate* unmanaged[Stdcall]<void*, uint*, uint*, int>)Slot(frame, 3))(frame, &w, &h) < 0 || w == 0 || h == 0) return false;

            float k = MathF.Min(1f, maxSide / (float)Math.Max(w, h));
            uint sw = Math.Max(1u, (uint)(w * k)), sh = Math.Max(1u, (uint)(h * k));
            // IWICImagingFactory::CreateBitmapScaler, then IWICBitmapScaler::Initialize(source, w, h, Fant)
            if (((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(factory, 11))(factory, &scaler) < 0) return false;
            if (((delegate* unmanaged[Stdcall]<void*, void*, uint, uint, int, int>)Slot(scaler, 8))(scaler, frame, sw, sh, 3) < 0) return false;
            // IWICImagingFactory::CreateFormatConverter, then IWICFormatConverter::Initialize(→ 32bppBGRA)
            if (((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(factory, 10))(factory, &converter) < 0) return false;
            var bgra = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc90f");
            var init = (delegate* unmanaged[Stdcall]<void*, void*, Guid*, int, void*, double, int, int>)Slot(converter, 8);
            if (init(converter, scaler, &bgra, 0, null, 0.0, 0) < 0) return false;

            uint stride = sw * 4, size = stride * sh;
            var buffer = new byte[size];
            fixed (byte* b = buffer)
            {
                // IWICBitmapSource::CopyPixels(all, stride, size, buffer)
                var copy = (delegate* unmanaged[Stdcall]<void*, void*, uint, uint, byte*, int>)Slot(converter, 7);
                if (copy(converter, null, stride, size, b) < 0) return false;
            }
            pixels = buffer;
            width = (int)sw;
            height = (int)sh;
            return true;
        }
        catch (Exception e) when (e is COMException or SEHException or ArgumentException)
        {
            return false;
        }
        finally
        {
            Release(converter);
            Release(scaler);
            Release(frame);
            Release(decoder);
            Release(factory);
        }
    }

    private static void* Slot(void* obj, int index) => (*(void***)obj)[index];

    private static void Release(void* obj)
    {
        if (obj != null) ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(obj, 2))(obj);
    }
}
