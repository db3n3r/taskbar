using System.Runtime.InteropServices;
using System.Windows.Media;

namespace Win10TaskbarOverlay.Interop;

/// <summary>The color picker that comes with Windows.</summary>
internal static class ColorDialog
{
    private static readonly int[] CustomColors = new int[16]; // the palette the user builds in the dialog

    /// <summary>Returns the chosen color, or null when the user cancels.</summary>
    public static Color? Show(IntPtr owner, Color initial)
    {
        const int startWithResult = 0x1, fullOpen = 0x2;
        var customColors = GCHandle.Alloc(CustomColors, GCHandleType.Pinned);
        try
        {
            var choice = new CHOOSECOLOR
            {
                lStructSize = Marshal.SizeOf<CHOOSECOLOR>(),
                hwndOwner = owner,
                rgbResult = initial.R | initial.G << 8 | initial.B << 16,
                lpCustColors = customColors.AddrOfPinnedObject(),
                Flags = startWithResult | fullOpen
            };
            if (!ChooseColor(ref choice)) return null;
            return Color.FromRgb((byte)choice.rgbResult, (byte)(choice.rgbResult >> 8), (byte)(choice.rgbResult >> 16));
        }
        finally
        {
            customColors.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CHOOSECOLOR
    {
        public int lStructSize;
        public IntPtr hwndOwner, hInstance;
        public int rgbResult;
        public IntPtr lpCustColors;
        public int Flags;
        public IntPtr lCustData, lpfnHook, lpTemplateName;
    }

    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW")] private static extern bool ChooseColor(ref CHOOSECOLOR choice);
}
