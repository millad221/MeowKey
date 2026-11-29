using System.Runtime.InteropServices;

namespace MeowKey.Platform;

/// <summary>
/// Knows whether the box you are typing into is a password box, so the cat can cover its eyes.
/// It asks Windows exactly one yes/no question about the focused box (the classic password style,
/// or UI Automation's "is password" flag) and nothing else: it never reads what is in the box or
/// what you type. The question is asked on its own thread, only right after you type or click.
/// </summary>
internal sealed unsafe partial class PasswordWatch : IDisposable
{
    private const int GwlStyle = -16, EsPassword = 0x20;
    private const int FocusedElement = 8, CurrentIsPassword = 35, ReleaseSlot = 2;

    private readonly AutoResetEvent _poke = new(false);
    private volatile bool _stop, _isPassword;

    /// <summary>Skip the classic check and ask UI Automation only (for testing).</summary>
    public bool AutomationOnly { get; init; }

    public bool IsPassword => _isPassword;

    public PasswordWatch()
    {
        var thread = new Thread(Run) { IsBackground = true, Name = "MeowKey password watch" };
        thread.Start();
    }

    /// <summary>You typed or clicked: look again (and once more a moment later, in case a page changed).</summary>
    public void Poke() => _poke.Set();

    private void Run()
    {
        CoInitializeEx(0, 0 /* COINIT_MULTITHREADED */);
        void* uia = null;
        var clsid = new Guid("ff48dba4-60ef-4201-aa87-54103eef594e");
        var iid = new Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");
        if (CoCreateInstance(&clsid, 0, 1 /* CLSCTX_INPROC_SERVER */, &iid, &uia) < 0) uia = null;
        bool followUp = false;
        while (!_stop)
        {
            bool poked = _poke.WaitOne(followUp ? 700 : Timeout.Infinite);
            if (_stop) break;
            _isPassword = Check(uia);
            followUp = poked;
            Thread.Sleep(120);
        }
        if (uia != null) ((delegate* unmanaged[Stdcall]<void*, uint>)(*(void***)uia)[ReleaseSlot])(uia);
    }

    private bool Check(void* uia)
    {
        nint window = GetForegroundWindow();
        if (window == 0) return false;
        uint thread = GetWindowThreadProcessId(window, out uint process);
        if (process == (uint)Environment.ProcessId) return false;

        if (!AutomationOnly)
        {
            var info = new GuiThreadInfo { Size = sizeof(GuiThreadInfo) };
            if (GetGUIThreadInfo(thread, &info) && info.Focus != 0)
            {
                char* name = stackalloc char[16];
                int n = GetClassNameW(info.Focus, name, 16);
                if (n == 4 && new string(name, 0, 4).Equals("Edit", StringComparison.OrdinalIgnoreCase))
                    return (GetWindowLongPtrW(info.Focus, GwlStyle) & EsPassword) != 0;
            }
        }

        if (uia == null) return false;
        void* element = null;
        var table = *(void***)uia;
        if (((delegate* unmanaged[Stdcall]<void*, void**, int>)table[FocusedElement])(uia, &element) < 0 || element == null) return false;
        int isPassword = 0;
        var et = *(void***)element;
        int hr = ((delegate* unmanaged[Stdcall]<void*, int*, int>)et[CurrentIsPassword])(element, &isPassword);
        ((delegate* unmanaged[Stdcall]<void*, uint>)et[ReleaseSlot])(element);
        return hr >= 0 && isPassword != 0;
    }

    public void Dispose()
    {
        _stop = true;
        _poke.Set();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size;
        public int Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int CaretLeft, CaretTop, CaretRight, CaretBottom;
    }

    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint coInit);
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, void** obj);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetGUIThreadInfo(uint thread, GuiThreadInfo* info);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int GetClassNameW(nint hwnd, char* name, int max);
    [LibraryImport("user32.dll")] private static partial nint GetWindowLongPtrW(nint hwnd, int index);
}
