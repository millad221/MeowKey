using System.Runtime.InteropServices;

namespace MeowKey.Platform;

/// <summary>
/// Knows whether the box you are typing into is a password box, so the cat can cover its eyes.
/// It asks Windows exactly one yes/no question about the focused box (the classic password style,
/// or UI Automation's "is password" flag) and nothing else: it never reads what is in the box or
/// what you type. The question is asked on its own thread, whenever the keyboard focus moves to
/// another box or window, and again after you type or click.
/// </summary>
internal sealed unsafe partial class PasswordWatch : IDisposable
{
    private const int GwlStyle = -16, EsPassword = 0x20;
    private const int FocusedElement = 8, CurrentIsPassword = 35, ReleaseSlot = 2;
    private const uint EventSystemForeground = 0x0003, EventObjectFocus = 0x8005;
    private const uint OutOfContext = 0x0000, SkipOwnProcess = 0x0002;

    private static PasswordWatch? _current;
    private readonly AutoResetEvent _poke = new(false);
    private readonly nint _focusHook, _foregroundHook;
    private volatile bool _stop, _isPassword;
    // Starts out not knowing: keys stay hidden until the first answer is in.
    private int _asked = 1, _answered;

    /// <summary>Skip the classic check and ask UI Automation only (for testing).</summary>
    public bool AutomationOnly { get; init; }

    public bool IsPassword => _isPassword;

    /// <summary>
    /// The focus moved and the answer for the new box isn't in yet. Keys typed meanwhile are
    /// treated as if it were a password box, so not even the first one shows.
    /// </summary>
    public bool Pending => Volatile.Read(ref _asked) != Volatile.Read(ref _answered);

    /// <summary>
    /// Keys must not be shown: the box is a password box, or what it is isn't known yet. Reads
    /// "still waiting" before the answer, so an answer is only trusted once it is current.
    /// </summary>
    public bool HideKeys
    {
        get
        {
            bool pending = Pending;
            return pending || _isPassword;
        }
    }

    /// <summary>Create on a thread with a message loop: Windows tells it when the focus moves.</summary>
    public PasswordWatch()
    {
        _current = this;
        _focusHook = SetWinEventHook(EventObjectFocus, EventObjectFocus, 0, &OnFocusMoved, 0, 0, OutOfContext | SkipOwnProcess);
        _foregroundHook = SetWinEventHook(EventSystemForeground, EventSystemForeground, 0, &OnFocusMoved, 0, 0, OutOfContext | SkipOwnProcess);
        var thread = new Thread(Run) { IsBackground = true, Name = "MeowKey password watch" };
        thread.Start();
        _poke.Set();
    }

    /// <summary>You typed or clicked: look again (and once more a moment later, in case a page changed).</summary>
    public void Poke() => _poke.Set();

    /// <summary>Another box or window has the focus: what it is isn't known until it has been asked.</summary>
    private void FocusMoved()
    {
        Interlocked.Increment(ref _asked);
        _poke.Set();
    }

    [UnmanagedCallersOnly]
    private static void OnFocusMoved(nint hook, uint ev, nint hwnd, int idObject, int idChild, uint thread, uint time) =>
        _current?.FocusMoved();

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
            int asked = Volatile.Read(ref _asked);
            // A box Windows can't say anything about is asked about twice more before it counts
            // as an ordinary box (else the cat could never type along in such an app).
            bool? answer = null;
            for (int attempt = 0; attempt < 3 && answer is null && !_stop; attempt++)
            {
                if (attempt > 0) Thread.Sleep(80);
                try { answer = Check(uia); }
                catch { answer = null; }
            }
            _isPassword = answer ?? false;
            Volatile.Write(ref _answered, asked);
            followUp = poked;
            Thread.Sleep(asked != Volatile.Read(ref _asked) ? 0 : 120);
        }
        if (uia != null) ((delegate* unmanaged[Stdcall]<void*, uint>)(*(void***)uia)[ReleaseSlot])(uia);
    }

    /// <returns>Whether the focused box is a password box; null when Windows couldn't say.</returns>
    private bool? Check(void* uia)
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

        if (uia == null) return null;
        void* element = null;
        var table = *(void***)uia;
        if (((delegate* unmanaged[Stdcall]<void*, void**, int>)table[FocusedElement])(uia, &element) < 0 || element == null) return null;
        int isPassword = 0;
        var et = *(void***)element;
        int hr = ((delegate* unmanaged[Stdcall]<void*, int*, int>)et[CurrentIsPassword])(element, &isPassword);
        ((delegate* unmanaged[Stdcall]<void*, uint>)et[ReleaseSlot])(element);
        return hr >= 0 ? isPassword != 0 : null;
    }

    /// <summary>For testing: what UI Automation says has the focus (control type, class, name).</summary>
    public static string DescribeFocus()
    {
        CoInitializeEx(0, 0);
        void* uia = null;
        var clsid = new Guid("ff48dba4-60ef-4201-aa87-54103eef594e");
        var iid = new Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");
        if (CoCreateInstance(&clsid, 0, 1, &iid, &uia) < 0) return "no automation";
        void* element = null;
        var table = *(void***)uia;
        if (((delegate* unmanaged[Stdcall]<void*, void**, int>)table[FocusedElement])(uia, &element) < 0 || element == null) return "no focus";
        var et = *(void***)element;
        int type = 0, pw = 0;
        ((delegate* unmanaged[Stdcall]<void*, int*, int>)et[21])(element, &type);
        ((delegate* unmanaged[Stdcall]<void*, int*, int>)et[CurrentIsPassword])(element, &pw);
        string cls = Text(element, 30), name = Text(element, 23);
        return $"type {type} class '{cls}' name '{name}' password {pw}";
    }

    private static string Text(void* element, int slot)
    {
        char* b = null;
        ((delegate* unmanaged[Stdcall]<void*, char**, int>)(*(void***)element)[slot])(element, &b);
        if (b == null) return "";
        string r = new(b);
        SysFreeString(b);
        return r;
    }

    public void Dispose()
    {
        if (_focusHook != 0) UnhookWinEvent(_focusHook);
        if (_foregroundHook != 0) UnhookWinEvent(_foregroundHook);
        if (_current == this) _current = null;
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
    [LibraryImport("oleaut32.dll")] private static partial void SysFreeString(char* s);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetGUIThreadInfo(uint thread, GuiThreadInfo* info);
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int GetClassNameW(nint hwnd, char* name, int max);
    [LibraryImport("user32.dll")] private static partial nint GetWindowLongPtrW(nint hwnd, int index);
    [LibraryImport("user32.dll")]
    private static partial nint SetWinEventHook(uint min, uint max, nint module,
        delegate* unmanaged<nint, uint, nint, int, int, uint, uint, void> callback, uint process, uint thread, uint flags);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool UnhookWinEvent(nint hook);
}
