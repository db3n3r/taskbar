using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Win10TaskbarOverlay.Explorer;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.Tray;

/// <summary>Identity of a tray icon: its GUID when it registered with one, otherwise window + number.</summary>
internal readonly record struct NotifyIconId(IntPtr Hwnd, uint Uid, Guid Guid);

/// <summary>One Shell_NotifyIcon call. Fields the caller did not provide are null.</summary>
internal sealed record NotifyIconMessage(NotifyIconId Id, bool IsDelete, IntPtr Hwnd, uint Uid)
{
    public uint? CallbackMessage { get; init; }
    public bool HasImage { get; init; }
    public ImageSource? Image { get; init; }
    public string? Tip { get; init; }
    public bool? IsHidden { get; init; }
    public uint? Version { get; init; }
}

/// <summary>
/// Owns a hidden window of class Shell_TrayWnd kept above Explorer's in z-order, so every Shell_NotifyIcon call
/// in the session reaches this process first. Each message is also passed on to Explorer, which keeps its own
/// tray in sync and goes on showing the balloon notifications.
/// The message layouts are undocumented; they were checked on Windows 11 build 26300.
/// </summary>
internal sealed class TrayHost : IDisposable
{
    private const string TrayClass = "Shell_TrayWnd";
    private const int AppBarData = 0, IconData = 1, IconRectQuery = 3; // COPYDATASTRUCT.dwData
    private const int ABM_GETTASKBARPOS = 5;
    private const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    private const uint NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_STATE = 0x8, NIF_GUID = 0x20;
    private const uint NIS_HIDDEN = 1;

    private readonly WindowProc _windowProc; // the field keeps the delegate alive for native code
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _created = new();
    private readonly ConcurrentDictionary<NotifyIconId, RECT> _icons = new(); // known icons and where they are drawn
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private IntPtr _hwnd, _explorer;
    private RECT _barBounds;
    private volatile bool _yielding, _closing;

    /// <summary>Raised on the host's own thread.</summary>
    public event Action<NotifyIconMessage>? IconMessage;

    public TrayHost()
    {
        _windowProc = OnMessage;
        _thread = new Thread(Run) { IsBackground = true, Name = "Tray host" };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    public void Start()
    {
        _thread.Start();
        _created.Wait();
    }

    /// <summary>Bounds of our bar in pixels; apps that ask where the taskbar is get this answer.</summary>
    public void SetBarBounds(RECT bounds)
    {
        _barBounds = bounds;
        if (_hwnd != IntPtr.Zero)
            SetWindowPos(_hwnd, HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, SWP_NOACTIVATE);
    }

    public void SetIconBounds(NotifyIconId id, RECT bounds)
    {
        if (_icons.ContainsKey(id)) _icons[id] = bounds;
    }

    public void Forget(NotifyIconId id) => _icons.TryRemove(id, out _);

    /// <summary>
    /// Runs an action during which Explorer's taskbar is found first again. SHAppBarMessage calls made by this
    /// process need it: through our window they would carry in-process memory that Explorer cannot open.
    /// </summary>
    public void YieldToExplorer(Action action)
    {
        if (_hwnd == IntPtr.Zero)
        {
            action();
            return;
        }
        _yielding = true;
        SetWindowPos(_hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        try
        {
            action();
        }
        finally
        {
            _yielding = false;
            Raise();
        }
    }

    public void Dispose()
    {
        _closing = true;
        if (_hwnd == IntPtr.Zero) return;
        PostMessage(_hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(TimeSpan.FromSeconds(2));
    }

    private void Run()
    {
        _explorer = ExplorerTaskbar.FindWindow();
        var instance = GetModuleHandle(null);
        var windowClass = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_windowProc),
            hInstance = instance,
            lpszClassName = TrayClass
        };
        RegisterClassEx(ref windowClass);
        const uint popup = 0x80000000, topmostToolWindow = 0x88;
        _hwnd = CreateWindowEx(topmostToolWindow, TrayClass, "", popup, _barBounds.Left, _barBounds.Top,
            _barBounds.Width, _barBounds.Height, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);

        // Lets less privileged (sandboxed) apps register icons, as they can with Explorer.
        const uint allow = 1;
        ChangeWindowMessageFilterEx(_hwnd, WM_COPYDATA, allow, IntPtr.Zero);

        // ITaskbarList looks this property up on Shell_TrayWnd to find the window that serves it.
        const string taskband = "TaskbandHWND";
        SetProp(_hwnd, taskband, GetProp(_explorer, taskband));

        Raise();
        _created.Set();

        const uint checkEveryMs = 500;
        SetTimer(_hwnd, 1, checkEveryMs, IntPtr.Zero);

        // Apps answer this by registering their icons again, which is how we learn about the existing ones.
        SendNotifyMessage(HWND_BROADCAST, _taskbarCreated, IntPtr.Zero, IntPtr.Zero);

        while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref message);
        _hwnd = IntPtr.Zero;
    }

    private void Raise() => SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    private IntPtr OnMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        const uint WM_DESTROY = 0x0002;
        switch (message)
        {
            case WM_COPYDATA:
                return OnCopyData(wParam, lParam);
            case WM_TIMER:
                if (!_yielding && FindWindowEx(IntPtr.Zero, IntPtr.Zero, TrayClass, null) != hwnd) Raise();
                return IntPtr.Zero;
            case WM_CLOSE:
                if (_closing) DestroyWindow(hwnd);
                return IntPtr.Zero;
            case WM_DESTROY:
                PostQuitMessage(0);
                return IntPtr.Zero;
        }

        if (message == _taskbarCreated)
        {
            // Explorer restarted (or this is our own broadcast): its taskbar window may be a new one.
            _explorer = ExplorerTaskbar.FindWindow();
            return IntPtr.Zero;
        }
        return message == WM_COMMAND || message >= WM_USER
            ? Forward(message, wParam, lParam)
            : DefWindowProc(hwnd, message, wParam, lParam);
    }

    private IntPtr Forward(uint message, IntPtr wParam, IntPtr lParam)
    {
        SendMessageTimeout(_explorer, message, wParam, lParam, SMTO_ABORTIFHUNG, 2000, out var result);
        return result;
    }

    private IntPtr OnCopyData(IntPtr wParam, IntPtr lParam)
    {
        const int appBarMessageOffset = 40, iconOffset = 8, iconRectQuerySize = 40;
        var copy = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);
        switch ((int)copy.dwData)
        {
            case AppBarData when copy.cbData == 64 && Marshal.ReadInt32(copy.lpData, appBarMessageOffset) == ABM_GETTASKBARPOS
                                 && TryAnswerTaskbarPosition(copy.lpData):
                return 1;
            case IconData when copy.cbData >= iconOffset + Marshal.SizeOf<NOTIFYICONDATA32>():
                return OnIconData(copy.lpData, Forward(WM_COPYDATA, wParam, lParam));
            case IconRectQuery when copy.cbData >= iconRectQuerySize:
                return TryAnswerIconRect(copy.lpData, out var answer) ? answer : Forward(WM_COPYDATA, wParam, lParam);
        }
        return Forward(WM_COPYDATA, wParam, lParam);
    }

    private IntPtr OnIconData(IntPtr data, IntPtr explorerResult)
    {
        int action = Marshal.ReadInt32(data, 4);
        var icon = Marshal.PtrToStructure<NOTIFYICONDATA32>(data + 8);
        bool Has(uint flag) => (icon.uFlags & flag) != 0;

        var hwnd = new IntPtr(unchecked((int)icon.hWnd));
        var id = Has(NIF_GUID) && icon.guidItem != Guid.Empty
            ? new NotifyIconId(IntPtr.Zero, 0, icon.guidItem)
            : new NotifyIconId(hwnd, icon.uID, Guid.Empty);
        bool known = _icons.ContainsKey(id);

        switch (action)
        {
            // An icon from before we started is new to us even though Explorer rejects it as a duplicate.
            case NIM_ADD when !known || explorerResult != IntPtr.Zero:
            // Some apps never re-register, but reveal their icon the next time they update it.
            case NIM_MODIFY when known || explorerResult != IntPtr.Zero:
                _icons.TryAdd(id, default);
                IconMessage?.Invoke(new NotifyIconMessage(id, false, hwnd, icon.uID)
                {
                    CallbackMessage = Has(NIF_MESSAGE) ? icon.uCallbackMessage : null,
                    HasImage = Has(NIF_ICON),
                    Image = Has(NIF_ICON) ? CopyIcon(icon.hIcon) : null,
                    Tip = Has(NIF_TIP) ? icon.szTip : null,
                    IsHidden = Has(NIF_STATE) && (icon.dwStateMask & NIS_HIDDEN) != 0 ? (icon.dwState & NIS_HIDDEN) != 0 : null
                });
                return 1;
            case NIM_SETVERSION when known:
                IconMessage?.Invoke(new NotifyIconMessage(id, false, hwnd, icon.uID) { Version = icon.uVersion });
                return 1;
            case NIM_DELETE when known:
                Forget(id);
                IconMessage?.Invoke(new NotifyIconMessage(id, true, hwnd, icon.uID));
                return 1;
            default:
                return explorerResult;
        }
    }

    /// <summary>The app may destroy its icon as soon as the call returns, so the pixels are copied right away.</summary>
    private static ImageSource? CopyIcon(uint handle)
    {
        if (handle == 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(new IntPtr(unchecked((int)handle)), Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is COMException or ArgumentException)
        {
            return null; // the app passed an invalid icon
        }
    }

    /// <summary>Shell_NotifyIconGetRect asks twice: first for the position, then for the size.</summary>
    private bool TryAnswerIconRect(IntPtr data, out IntPtr answer)
    {
        const int position = 1;
        answer = IntPtr.Zero;
        var guid = Marshal.PtrToStructure<Guid>(data + 24);
        var id = guid != Guid.Empty
            ? new NotifyIconId(IntPtr.Zero, 0, guid)
            : new NotifyIconId(new IntPtr(Marshal.ReadInt32(data, 16)), (uint)Marshal.ReadInt32(data, 20), Guid.Empty);

        if (!_icons.TryGetValue(id, out var bounds)) return false;

        // The bounds are only known after the mouse was over the icon; until then, answer with a spot near the clock.
        if (bounds.Width == 0) bounds = _barBounds with { Left = _barBounds.Right - 200, Right = _barBounds.Right - 176 };
        answer = Marshal.ReadInt32(data, 4) == position ? Pack(bounds.Left, bounds.Top) : Pack(bounds.Width, bounds.Height);
        return true;
    }

    private bool TryAnswerTaskbarPosition(IntPtr message)
    {
        const int edgeOffset = 12, boundsOffset = 16, bottomEdge = 3;
        var handle = Marshal.ReadIntPtr(message, 48);
        uint owner = (uint)Marshal.ReadInt32(message, 56);
        var shared = SHLockShared(handle, owner);
        if (shared == IntPtr.Zero) return false;
        Marshal.WriteInt32(shared, edgeOffset, bottomEdge);
        Marshal.StructureToPtr(_barBounds, shared + boundsOffset, false);
        SHUnlockShared(shared);
        return true;
    }

    internal static IntPtr Pack(int low, int high) => new(unchecked((high << 16) | (low & 0xFFFF)));

    /// <summary>NOTIFYICONDATA as it travels between processes: handles are always 32 bits wide.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct NOTIFYICONDATA32
    {
        public int cbSize;
        public uint hWnd, uID, uFlags, uCallbackMessage, hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public uint hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT point; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    private delegate IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("shlwapi.dll")] private static extern IntPtr SHLockShared(IntPtr handle, uint processId);
    [DllImport("shlwapi.dll")] private static extern bool SHUnlockShared(IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassExW")] private static extern ushort RegisterClassEx(ref WNDCLASSEX windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] private static extern IntPtr DefWindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")] private static extern int GetMessage(out MSG message, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] private static extern IntPtr DispatchMessage(ref MSG message);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int exitCode);
    [DllImport("user32.dll")] private static extern UIntPtr SetTimer(IntPtr hwnd, nuint id, uint intervalMs, IntPtr callback);
    [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint message, uint action, IntPtr status);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetPropW")] private static extern IntPtr GetProp(IntPtr hwnd, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SetPropW")] private static extern bool SetProp(IntPtr hwnd, string name, IntPtr value);
}
