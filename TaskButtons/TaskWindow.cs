using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.TaskButtons;

/// <summary>An open window that belongs on the taskbar.</summary>
internal sealed class TaskWindow(IntPtr handle, string appId)
{
    public IntPtr Handle { get; } = handle;
    public string AppId { get; } = appId;
    public string Title { get; set; } = WindowText(handle);
    public bool IsFlashing { get; set; }
    public long FirstSeen { get; } = Environment.TickCount64;

    /// <summary>The same rules Explorer applies to decide which windows get a button.</summary>
    public static bool BelongsOnTaskbar(IntPtr hwnd)
    {
        if (!IsWindowVisible(hwnd)) return false;

        long style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((style & WS_EX_APPWINDOW) == 0)
        {
            if ((style & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0) return false;
            if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero) return false;
        }

        // Cloaked windows are visible on paper only: suspended apps and windows on other virtual desktops.
        const int cloakedAttribute = 14;
        DwmGetWindowAttribute(hwnd, cloakedAttribute, out int cloaked, sizeof(int));
        if (cloaked != 0) return false;

        return ClassName(hwnd) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow")
               && WindowText(hwnd).Length > 0;
    }

    public void Activate()
    {
        if (IsIconic(Handle)) ShowWindowAsync(Handle, SW_RESTORE);
        SetForegroundWindow(GetLastActivePopup(Handle));
    }

    public void Minimize() => ShowWindowAsync(Handle, SW_MINIMIZE);

    public void Close() => PostMessage(Handle, WM_SYSCOMMAND, SC_CLOSE, IntPtr.Zero);

    /// <summary>Windows have a small and a large icon; this returns the better one for a size in pixels.</summary>
    public ImageSource? GetIcon(int size)
    {
        const int iconSmall = 0, iconBig = 1, classIconSmall = -34, classIconBig = -14;
        const int smallIconWidth = 49; // SM_CXSMICON
        bool preferSmall = size <= GetSystemMetrics(smallIconWidth);
        var small = Find(iconSmall, classIconSmall);
        var big = Find(iconBig, classIconBig);
        var icon = preferSmall && small != IntPtr.Zero || big == IntPtr.Zero ? small : big;
        if (icon == IntPtr.Zero) return null;

        var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        image.Freeze();
        return image;
    }

    private IntPtr Find(int iconType, int classIndex)
    {
        SendMessageTimeout(Handle, WM_GETICON, iconType, IntPtr.Zero, SMTO_ABORTIFHUNG, 100, out var icon);
        return icon != IntPtr.Zero ? icon : GetClassLongPtr(Handle, classIndex);
    }

    [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] private static extern IntPtr GetClassLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
