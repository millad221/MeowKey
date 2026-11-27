using System.Runtime.InteropServices;

namespace MeowKey.Platform;

/// <summary>
/// Records 16 kHz mono from the default microphone into a ring of buffers that the app loop
/// collects (no extra thread). Nothing is written to disk.
/// </summary>
internal sealed unsafe partial class Microphone : IDisposable
{
    private const int Buffers = 16, Samples = 1600; // 16 × 100 ms
    private const uint WHDR_DONE = 1, WAVE_MAPPER = 0xFFFFFFFF;

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag, nChannels;
        public uint nSamplesPerSec, nAvgBytesPerSec;
        public ushort nBlockAlign, wBitsPerSample, cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public nint lpData;
        public uint dwBufferLength, dwBytesRecorded;
        public nint dwUser;
        public uint dwFlags, dwLoops;
        public nint lpNext, reserved;
    }

    [LibraryImport("winmm.dll")] private static partial uint waveInOpen(nint* handle, uint device, WAVEFORMATEX* format, nint callback, nint instance, uint flags);
    [LibraryImport("winmm.dll")] private static partial uint waveInPrepareHeader(nint handle, WAVEHDR* header, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInUnprepareHeader(nint handle, WAVEHDR* header, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInAddBuffer(nint handle, WAVEHDR* header, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInStart(nint handle);
    [LibraryImport("winmm.dll")] private static partial uint waveInReset(nint handle);
    [LibraryImport("winmm.dll")] private static partial uint waveInClose(nint handle);

    private nint _handle;
    private WAVEHDR* _headers;
    private nint _data;
    private int _next;

    public bool IsOpen => _handle != 0;

    public static Microphone? Open()
    {
        var m = new Microphone();
        var fmt = new WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = 16000, nAvgBytesPerSec = 32000, nBlockAlign = 2, wBitsPerSample = 16 };
        nint h;
        if (waveInOpen(&h, WAVE_MAPPER, &fmt, 0, 0, 0) != 0) return null;
        m._handle = h;
        m._headers = (WAVEHDR*)NativeMemory.AllocZeroed((nuint)(Buffers * sizeof(WAVEHDR)));
        m._data = (nint)NativeMemory.AllocZeroed((nuint)(Buffers * Samples * 2));
        for (int i = 0; i < Buffers; i++)
        {
            var hdr = &m._headers[i];
            hdr->lpData = m._data + i * Samples * 2;
            hdr->dwBufferLength = Samples * 2;
            waveInPrepareHeader(h, hdr, (uint)sizeof(WAVEHDR));
            waveInAddBuffer(h, hdr, (uint)sizeof(WAVEHDR));
        }
        if (waveInStart(h) != 0)
        {
            m.Dispose();
            return null;
        }
        return m;
    }

    /// <summary>Hands every filled buffer to <paramref name="sink"/> (in order) and queues it again.</summary>
    public void Poll(Action<ReadOnlySpan<short>> sink)
    {
        if (_handle == 0) return;
        for (int n = 0; n < Buffers; n++)
        {
            var hdr = &_headers[_next];
            if ((hdr->dwFlags & WHDR_DONE) == 0) return;
            sink(new ReadOnlySpan<short>((void*)hdr->lpData, (int)hdr->dwBytesRecorded / 2));
            hdr->dwFlags &= ~WHDR_DONE;
            hdr->dwBytesRecorded = 0;
            waveInAddBuffer(_handle, hdr, (uint)sizeof(WAVEHDR));
            _next = (_next + 1) % Buffers;
        }
    }

    public void Dispose()
    {
        if (_handle != 0)
        {
            waveInReset(_handle);
            for (int i = 0; i < Buffers; i++) waveInUnprepareHeader(_handle, &_headers[i], (uint)sizeof(WAVEHDR));
            waveInClose(_handle);
            _handle = 0;
        }
        if (_headers != null) { NativeMemory.Free(_headers); _headers = null; }
        if (_data != 0) { NativeMemory.Free((void*)_data); _data = 0; }
    }
}
