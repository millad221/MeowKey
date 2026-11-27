using System.Runtime.InteropServices;
using MeowKey.Core.Desk;

namespace MeowKey.Platform;

/// <summary>Receives keyboard/mouse events from Raw Input (no hooks; never slows the system).</summary>
internal interface IInputSink
{
    void KeyDown(ushort scancode);
    void KeyUp(ushort scancode);
    void MouseMove(int dx, int dy);
    void MouseButton(MouseButton button, bool down);
    void Wheel(int delta);
}

/// <summary>
/// Raw Input registration and WM_INPUT parsing. With RIDEV_INPUTSINK the window receives input
/// even while another app has focus. Only the scancode is read; text is never reconstructed.
/// </summary>
internal static unsafe partial class RawInput
{
    public const uint WM_INPUT = 0x00FF;
    private const uint RIDEV_INPUTSINK = 0x00000100;
    private const uint RID_INPUT = 0x10000003;
    private const uint RIM_TYPEMOUSE = 0, RIM_TYPEKEYBOARD = 1;
    private const ushort RI_KEY_BREAK = 1, RI_KEY_E0 = 2, RI_KEY_E1 = 4;
    private const ushort MOUSE_MOVE_ABSOLUTE = 1, MOUSE_VIRTUAL_DESKTOP = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public nint Target; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER { public uint Type, Size; public nint Device, WParam; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWMOUSE
    {
        public ushort Flags;
        private ushort _pad;
        public ushort ButtonFlags, ButtonData;
        public uint RawButtons;
        public int LastX, LastY;
        public uint Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWKEYBOARD { public ushort MakeCode, Flags, Reserved, VKey; public uint Message, Extra; }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterRawInputDevices(RAWINPUTDEVICE* devices, uint count, uint size);

    [LibraryImport("user32.dll")]
    private static partial uint GetRawInputData(nint rawInput, uint command, void* data, uint* size, uint headerSize);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    private static int _lastAbsX = int.MinValue, _lastAbsY;

    public static bool Register(nint hwnd)
    {
        var devs = stackalloc RAWINPUTDEVICE[2];
        devs[0] = new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = RIDEV_INPUTSINK, Target = hwnd }; // keyboard
        devs[1] = new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = RIDEV_INPUTSINK, Target = hwnd }; // mouse
        return RegisterRawInputDevices(devs, 2, (uint)sizeof(RAWINPUTDEVICE));
    }

    public static void Handle(nint lParam, IInputSink sink)
    {
        const int Max = 64;
        byte* buf = stackalloc byte[Max];
        uint size = Max;
        uint header = (uint)sizeof(RAWINPUTHEADER);
        if (GetRawInputData(lParam, RID_INPUT, buf, &size, header) == unchecked((uint)-1)) return;

        var h = (RAWINPUTHEADER*)buf;
        if (h->Type == RIM_TYPEKEYBOARD)
        {
            var k = (RAWKEYBOARD*)(buf + header);
            if ((k->Flags & RI_KEY_E1) != 0 || k->MakeCode == 0) return; // Pause/Break, fake keys
            ushort code = KeyboardLayout.Combine(k->MakeCode, (k->Flags & RI_KEY_E0) != 0);
            if ((k->Flags & RI_KEY_BREAK) != 0) sink.KeyUp(code); else sink.KeyDown(code);
        }
        else if (h->Type == RIM_TYPEMOUSE)
        {
            var m = (RAWMOUSE*)(buf + header);
            int dx = m->LastX, dy = m->LastY;
            if ((m->Flags & MOUSE_MOVE_ABSOLUTE) != 0)
            {
                // Remote desktop / tablets report absolute 0..65535 positions; turn them into deltas.
                bool virt = (m->Flags & MOUSE_VIRTUAL_DESKTOP) != 0;
                int w = GetSystemMetrics(virt ? 78 : 0), hh = GetSystemMetrics(virt ? 79 : 1);
                int ax = (int)(m->LastX / 65535.0 * w), ay = (int)(m->LastY / 65535.0 * hh);
                if (_lastAbsX == int.MinValue) { dx = 0; dy = 0; }
                else { dx = ax - _lastAbsX; dy = ay - _lastAbsY; }
                _lastAbsX = ax; _lastAbsY = ay;
            }
            if (dx != 0 || dy != 0) sink.MouseMove(dx, dy);

            ushort f = m->ButtonFlags;
            if ((f & 0x0001) != 0) sink.MouseButton(MouseButton.Left, true);
            if ((f & 0x0002) != 0) sink.MouseButton(MouseButton.Left, false);
            if ((f & 0x0004) != 0) sink.MouseButton(MouseButton.Right, true);
            if ((f & 0x0008) != 0) sink.MouseButton(MouseButton.Right, false);
            if ((f & 0x0010) != 0) sink.MouseButton(MouseButton.Middle, true);
            if ((f & 0x0020) != 0) sink.MouseButton(MouseButton.Middle, false);
            if ((f & 0x0400) != 0) sink.Wheel((short)m->ButtonData);
        }
    }
}
