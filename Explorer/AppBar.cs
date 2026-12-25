using System.Runtime.InteropServices;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.Explorer;

/// <summary>Reserves the strip at the bottom of the screen, so maximized windows stop above the bar.</summary>
internal sealed class AppBar(IntPtr hwnd)
{
    private const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_SETPOS = 3, ABM_GETSTATE = 4, ABM_SETSTATE = 10;
    private const uint ABE_BOTTOM = 3;

    /// <summary>Notifications (wParam) that arrive at the window through <see cref="CallbackMessage"/>.</summary>
    public const int PositionChanged = 1, FullscreenApp = 2;

    public static readonly uint CallbackMessage = RegisterWindowMessage("Win10TaskbarOverlay.AppBar");

    public void Register() => Send(ABM_NEW, hwnd, callback: CallbackMessage);

    public void Reserve(RECT bounds) => Send(ABM_SETPOS, hwnd, bounds: bounds);

    public void Unregister() => Send(ABM_REMOVE, hwnd);

    public static int GetTaskbarState(IntPtr taskbar) => Send(ABM_GETSTATE, taskbar).ToInt32();

    public static void SetTaskbarState(IntPtr taskbar, int state) => Send(ABM_SETSTATE, taskbar, state: state);

    private static IntPtr Send(uint message, IntPtr hwnd, uint callback = 0, RECT bounds = default, int state = 0)
    {
        var data = new APPBARDATA
        {
            cbSize = Marshal.SizeOf<APPBARDATA>(),
            hWnd = hwnd,
            uCallbackMessage = callback,
            uEdge = ABE_BOTTOM,
            rc = bounds,
            lParam = new IntPtr(state)
        };
        return SHAppBarMessage(message, ref data);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage, uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(uint message, ref APPBARDATA data);
}
