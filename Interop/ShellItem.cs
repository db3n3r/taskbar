using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.Interop;

/// <summary>Something the Windows shell can show and open: a program, a shortcut or a Start menu app.</summary>
internal sealed class ShellItem
{
    private static readonly PropertyKey AppUserModelId = new() { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
    private static readonly PropertyKey LinkTarget = new() { Format = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), Id = 2 };

    // Undocumented, but it is what Explorer itself uses to decide which windows belong to which taskbar button.
    private static readonly IApplicationResolver Resolver =
        (IApplicationResolver)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("660b90c8-73a9-4b58-8cae-355b7f55341b"))!)!;

    private readonly IShellItem2 _item;

    private ShellItem(IShellItem2 item) => _item = item;

    public static ShellItem? FromPidl(byte[] pidl)
    {
        var pinned = GCHandle.Alloc(pidl, GCHandleType.Pinned);
        try
        {
            var iid = typeof(IShellItem2).GUID;
            return SHCreateItemFromIDList(pinned.AddrOfPinnedObject(), ref iid, out var item) == 0 ? new ShellItem(item) : null;
        }
        finally
        {
            pinned.Free();
        }
    }

    public static ShellItem? FromPath(string path)
    {
        var iid = typeof(IShellItem2).GUID;
        return SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var item) == 0 ? new ShellItem(item) : null;
    }

    /// <summary>Finds an app by the identity its windows report, or by its program file.</summary>
    public static ShellItem? FromApp(string appId, string programPath) =>
        FromPath(@"shell:AppsFolder\" + appId) ?? (programPath.Length > 0 ? FromPath(programPath) : null);

    /// <summary>Identity of the app a window belongs to, comparable with <see cref="AppId"/>.</summary>
    public static string AppIdOfWindow(IntPtr hwnd) =>
        Resolver.GetAppIDForWindow(hwnd, out var id, out _, out _, out _) == 0 ? id : ProcessPath(ProcessId(hwnd));

    public string AppId => ReadString(AppUserModelId)
                           ?? (Resolver.GetAppIDForShortcut(_item, out var id) == 0 ? id : null)
                           ?? ReadString(LinkTarget)
                           ?? "";

    public string DisplayName => _item.GetDisplayName(0, out var name) == 0 ? name : "";

    public ImageSource? GetIcon(int size)
    {
        const int iconOnly = 0x4;
        if (((IShellItemImageFactory)_item).GetImage(new SIZE { Width = size, Height = size }, iconOnly, out var bitmap) != 0) return null;
        try
        {
            return ToImage(bitmap);
        }
        finally
        {
            DeleteObject(bitmap);
        }
    }

    public void Open()
    {
        if (SHGetIDListFromObject(_item, out var pidl) != 0) return;
        AllowSetForegroundWindow(ASFW_ANY);

        // Starting a program can block for a while, and shell extensions expect an STA thread.
        var thread = new Thread(() =>
        {
            const uint invokeIdList = 0xC;
            var info = new SHELLEXECUTEINFO { cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(), fMask = invokeIdList, lpIDList = pidl, nShow = SW_SHOWNORMAL };
            ShellExecuteEx(ref info);
            Marshal.FreeCoTaskMem(pidl);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private string? ReadString(PropertyKey key) => _item.GetString(ref key, out var value) == 0 ? value : null;

    /// <summary>
    /// Keeps the alpha channel, which WPF's own HBITMAP conversion drops. The shell does not multiply the colors
    /// by it: read as Pbgra32, the soft edges of the icons would turn solid and look jagged.
    /// </summary>
    private static BitmapSource ToImage(IntPtr bitmap)
    {
        GetObject(bitmap, Marshal.SizeOf<DIBSECTION>(), out var dib);
        var image = BitmapSource.Create(dib.Width, dib.Height, 96, 96, PixelFormats.Bgra32, null, dib.Bits, dib.WidthBytes * dib.Height, dib.WidthBytes);
        bool bottomUp = dib.HeaderHeight > 0;
        var result = bottomUp ? new CachedBitmap(new TransformedBitmap(image, new ScaleTransform(1, -1)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad) : image;
        result.Freeze();
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Format; public int Id; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DIBSECTION
    {
        // BITMAP
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPixel;
        public IntPtr Bits;
        // BITMAPINFOHEADER
        public int HeaderSize, HeaderWidth, HeaderHeight;
        public ushort HeaderPlanes, HeaderBitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
        // Remaining DIBSECTION fields
        public int Red, Green, Blue;
        public IntPtr Section;
        public int Offset;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string? lpVerb, lpFile, lpParameters, lpDirectory;
        public int nShow;
        public IntPtr hInstApp, lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon, hProcess;
    }

    [DllImport("shell32.dll")] private static extern int SHCreateItemFromIDList(IntPtr pidl, ref Guid iid, out IShellItem2 item);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IShellItem2 item);
    [DllImport("shell32.dll")] private static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object item, out IntPtr pidl);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "ShellExecuteExW")] private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(IntPtr handle, int size, out DIBSECTION dib);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
    }

    [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem2
    {
        [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
        [PreserveSig] int GetParent(out IntPtr parent);
        [PreserveSig] int GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int GetAttributes(uint mask, out uint attributes);
        [PreserveSig] int Compare(IntPtr item, uint hint, out int order);
        [PreserveSig] int GetPropertyStore(int flags, ref Guid iid, out IntPtr store);
        [PreserveSig] int GetPropertyStoreWithCreateObject(int flags, IntPtr factory, ref Guid iid, out IntPtr store);
        [PreserveSig] int GetPropertyStoreForKeys(IntPtr keys, uint count, int flags, ref Guid iid, out IntPtr store);
        [PreserveSig] int GetPropertyDescriptionList(ref PropertyKey key, ref Guid iid, out IntPtr list);
        [PreserveSig] int Update(IntPtr context);
        [PreserveSig] int GetProperty(ref PropertyKey key, IntPtr value);
        [PreserveSig] int GetCLSID(ref PropertyKey key, out Guid value);
        [PreserveSig] int GetFileTime(ref PropertyKey key, out long value);
        [PreserveSig] int GetInt32(ref PropertyKey key, out int value);
        [PreserveSig] int GetString(ref PropertyKey key, [MarshalAs(UnmanagedType.LPWStr)] out string value);
    }

    [ComImport, Guid("DE25675A-72DE-44b4-9373-05170450C140"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationResolver
    {
        [PreserveSig] int GetAppIDForShortcut(IShellItem2 item, [MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetAppIDForShortcutObject(IntPtr link, IShellItem2 item, [MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetAppIDForWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] out string id, out bool pinningPrevented, out bool isExplicit, out bool embeddedShortcut);
    }
}
