using System.Runtime.InteropServices;

namespace MeowKey.Platform;

/// <summary>
/// Reads the first camera with Media Foundation on a background thread, about twelve times a
/// second, and keeps only a tiny greyscale copy of the newest frame (64 × 48) for gesture
/// detection. Frames are never stored or sent anywhere.
/// </summary>
internal sealed unsafe partial class Webcam : IDisposable
{
    public const int Width = 64, Height = 48;

    private static readonly Guid SourceType = new("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");      // MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE
    private static readonly Guid VidCap = new("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");          // ..._SOURCE_TYPE_VIDCAP_GUID
    private static readonly Guid IidMediaSource = new("279a808d-aec7-40c8-9c6b-a6b492c78a66");
    private static readonly Guid VideoProcessing = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"); // MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING
    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");       // MF_MT_MAJOR_TYPE
    private static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");           // MFMediaType_Video
    private static readonly Guid SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");         // MF_MT_SUBTYPE
    private static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");           // MFVideoFormat_RGB32
    private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");       // MF_MT_FRAME_SIZE
    private static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");   // MF_MT_DEFAULT_STRIDE
    private const uint FirstVideoStream = 0xFFFFFFFC;

    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint coInit);
    [LibraryImport("ole32.dll")] private static partial void CoUninitialize();
    [LibraryImport("ole32.dll")] private static partial void CoTaskMemFree(void* p);
    [LibraryImport("mfplat.dll")] private static partial int MFStartup(uint version, uint flags);
    [LibraryImport("mfplat.dll")] private static partial int MFShutdown();
    [LibraryImport("mfplat.dll")] private static partial int MFCreateAttributes(void** attributes, uint size);
    [LibraryImport("mfplat.dll")] private static partial int MFCreateMediaType(void** type);
    [LibraryImport("mf.dll")] private static partial int MFEnumDeviceSources(void* attributes, void*** devices, uint* count);
    [LibraryImport("mfreadwrite.dll")] private static partial int MFCreateSourceReaderFromMediaSource(void* source, void* attributes, void** reader);

    private readonly object _gate = new();
    private Thread? _thread;
    private volatile bool _stop;
    private byte[]? _latest;
    private int _sequence, _taken;

    /// <summary>Set when no camera could be opened.</summary>
    public volatile bool Failed;
    public bool Running => _thread is { IsAlive: true };

    public void Start()
    {
        if (Running) return;
        _stop = false;
        Failed = false;
        _thread = new Thread(Loop) { IsBackground = true, Name = "camera", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>The newest frame if there is one the caller hasn't seen.</summary>
    public byte[]? TakeNewest()
    {
        lock (_gate)
        {
            if (_sequence == _taken || _latest is null) return null;
            _taken = _sequence;
            return _latest;
        }
    }

    private static void* Slot(void* o, int i) => (*(void***)o)[i];
    private static void Release(void* o) { if (o != null) ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(o, 2))(o); }
    private static int SetGuid(void* attrs, Guid key, Guid value) =>
        ((delegate* unmanaged[Stdcall]<void*, Guid*, Guid*, int>)Slot(attrs, 24))(attrs, &key, &value);
    private static int SetUInt32(void* attrs, Guid key, uint value) =>
        ((delegate* unmanaged[Stdcall]<void*, Guid*, uint, int>)Slot(attrs, 21))(attrs, &key, value);

    private void Loop()
    {
        CoInitializeEx(0, 0 /* COINIT_MULTITHREADED */);
        bool mf = MFStartup(0x20070, 0) >= 0;
        void* attrs = null, readerAttrs = null, source = null, reader = null, type = null, current = null;
        void** devices = null;
        uint count = 0;
        try
        {
            if (!mf || MFCreateAttributes(&attrs, 1) < 0 || SetGuid(attrs, SourceType, VidCap) < 0
                || MFEnumDeviceSources(attrs, &devices, &count) < 0 || count == 0)
            {
                Failed = true;
                return;
            }
            var iid = IidMediaSource;
            int hr = ((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Slot(devices[0], 33))(devices[0], &iid, &source);
            for (uint i = 0; i < count; i++) Release(devices[i]);
            if (hr < 0 || MFCreateAttributes(&readerAttrs, 1) < 0 || SetUInt32(readerAttrs, VideoProcessing, 1) < 0
                || MFCreateSourceReaderFromMediaSource(source, readerAttrs, &reader) < 0 || MFCreateMediaType(&type) < 0)
            {
                Failed = true;
                return;
            }
            SetGuid(type, MajorType, Video);
            SetGuid(type, SubType, Rgb32);
            // IMFSourceReader::SetCurrentMediaType / GetCurrentMediaType
            if (((delegate* unmanaged[Stdcall]<void*, uint, uint*, void*, int>)Slot(reader, 7))(reader, FirstVideoStream, null, type) < 0
                || ((delegate* unmanaged[Stdcall]<void*, uint, void**, int>)Slot(reader, 6))(reader, FirstVideoStream, &current) < 0)
            {
                Failed = true;
                return;
            }
            ulong size = 0;
            uint strideRaw = 0;
            var fs = FrameSize;
            var ds = DefaultStride;
            ((delegate* unmanaged[Stdcall]<void*, Guid*, ulong*, int>)Slot(current, 8))(current, &fs, &size);
            bool hasStride = ((delegate* unmanaged[Stdcall]<void*, Guid*, uint*, int>)Slot(current, 7))(current, &ds, &strideRaw) >= 0;
            int w = (int)(size >> 32), h = (int)(size & 0xFFFFFFFF);
            if (w <= 0 || h <= 0)
            {
                Failed = true;
                return;
            }
            int stride = hasStride ? (int)strideRaw : w * 4;

            var gray = new byte[Width * Height];
            long last = 0;
            while (!_stop)
            {
                uint actual, flags;
                long ts;
                void* sample = null;
                // IMFSourceReader::ReadSample (blocks until the next frame).
                hr = ((delegate* unmanaged[Stdcall]<void*, uint, uint, uint*, uint*, long*, void**, int>)Slot(reader, 9))(
                    reader, FirstVideoStream, 0, &actual, &flags, &ts, &sample);
                if (hr < 0 || (flags & 0x3) != 0) { Failed = true; break; }
                if (sample == null) continue;
                long now = Environment.TickCount64;
                if (now - last >= 80)
                {
                    last = now;
                    void* buffer = null;
                    // IMFSample::ConvertToContiguousBuffer, IMFMediaBuffer::Lock / Unlock
                    if (((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(sample, 41))(sample, &buffer) >= 0)
                    {
                        byte* data;
                        uint max, len;
                        if (((delegate* unmanaged[Stdcall]<void*, byte**, uint*, uint*, int>)Slot(buffer, 3))(buffer, &data, &max, &len) >= 0)
                        {
                            Shrink(data, w, h, stride, gray);
                            ((delegate* unmanaged[Stdcall]<void*, int>)Slot(buffer, 4))(buffer);
                            lock (_gate)
                            {
                                _latest = (byte[])gray.Clone();
                                _sequence++;
                            }
                        }
                        Release(buffer);
                    }
                }
                Release(sample);
            }
        }
        catch (Exception e) when (e is SEHException or DllNotFoundException or EntryPointNotFoundException)
        {
            Failed = true;
        }
        finally
        {
            Release(current);
            Release(type);
            Release(reader);
            if (source != null)
            {
                ((delegate* unmanaged[Stdcall]<void*, int>)Slot(source, 12))(source); // IMFMediaSource::Shutdown
                Release(source);
            }
            Release(readerAttrs);
            Release(attrs);
            if (devices != null) CoTaskMemFree(devices);
            if (mf) MFShutdown();
            CoUninitialize();
        }
    }

    /// <summary>Averages the BGRA frame down to a small greyscale picture (top row first).</summary>
    private static void Shrink(byte* data, int w, int h, int stride, byte[] gray)
    {
        int abs = Math.Abs(stride);
        for (int gy = 0; gy < Height; gy++)
        {
            int y0 = gy * h / Height, y1 = Math.Max(y0 + 1, (gy + 1) * h / Height);
            for (int gx = 0; gx < Width; gx++)
            {
                int x0 = gx * w / Width, x1 = Math.Max(x0 + 1, (gx + 1) * w / Width);
                int sum = 0, n = 0;
                for (int y = y0; y < y1; y += 2)
                {
                    // A negative stride means the rows are stored bottom-up.
                    byte* row = stride >= 0 ? data + y * abs : data + (h - 1 - y) * abs;
                    for (int x = x0; x < x1; x += 2)
                    {
                        byte* p = row + x * 4;
                        sum += (p[0] * 29 + p[1] * 150 + p[2] * 77) >> 8;
                        n++;
                    }
                }
                gray[gy * Width + gx] = (byte)(n > 0 ? sum / n : 0);
            }
        }
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(1500);
        _thread = null;
    }
}
