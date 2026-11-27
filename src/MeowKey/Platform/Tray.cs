using System.Runtime.InteropServices;

namespace MeowKey.Platform;

/// <summary>Notification-area icon. Clicks arrive at the owner window as <see cref="CallbackMessage"/>.</summary>
internal sealed unsafe partial class Tray : IDisposable
{
    public const uint CallbackMessage = Win32.WM_APP + 1;
    private const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    private const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_INFO = 0x10;
    /// <summary>The user clicked the notification balloon.</summary>
    public const uint BalloonClicked = 0x0405;

    [StructLayout(LayoutKind.Sequential)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        public fixed char szTip[128];
        public uint dwState, dwStateMask;
        public fixed char szInfo[256];
        public uint uTimeoutOrVersion;
        public fixed char szInfoTitle[64];
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShellNotifyIcon(uint message, NOTIFYICONDATAW* data);

    private readonly nint _hwnd;
    private nint _icon;
    private string _tip;
    private bool _added;

    /// <summary>Explorer broadcasts this after restarting; the icon must be added again.</summary>
    public static readonly uint TaskbarCreated = Win32.RegisterWindowMessageW("TaskbarCreated");

    public Tray(nint hwnd, nint icon, string tip)
    {
        _hwnd = hwnd;
        _icon = icon;
        _tip = tip;
        Add();
    }

    private NOTIFYICONDATAW Data()
    {
        var d = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = _hwnd,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = CallbackMessage,
            hIcon = _icon,
        };
        var tip = _tip.AsSpan(0, Math.Min(_tip.Length, 127));
        for (int i = 0; i < tip.Length; i++) d.szTip[i] = tip[i];
        return d;
    }

    public void Add()
    {
        var d = Data();
        _added = ShellNotifyIcon(NIM_ADD, &d);
    }

    public void Update(nint icon, string tip)
    {
        _icon = icon;
        _tip = tip;
        var d = Data();
        if (!ShellNotifyIcon(NIM_MODIFY, &d)) Add();
    }

    /// <summary>A Windows notification from the tray icon.</summary>
    public void Notify(string title, string text)
    {
        var d = Data();
        d.uFlags |= NIF_INFO;
        d.dwInfoFlags = 1; // NIIF_INFO
        var t = title.AsSpan(0, Math.Min(title.Length, 63));
        for (int i = 0; i < t.Length; i++) d.szInfoTitle[i] = t[i];
        var b = text.AsSpan(0, Math.Min(text.Length, 255));
        for (int i = 0; i < b.Length; i++) d.szInfo[i] = b[i];
        ShellNotifyIcon(NIM_MODIFY, &d);
    }

    public void Dispose()
    {
        if (!_added) return;
        var d = Data();
        ShellNotifyIcon(NIM_DELETE, &d);
        _added = false;
    }
}
