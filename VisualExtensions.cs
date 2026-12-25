using System.Windows.Media;

namespace Win10TaskbarOverlay;

internal static class VisualExtensions
{
    /// <summary>Converts a length from WPF units to screen pixels, which differ when Windows scales the display.</summary>
    public static int ToPixels(this Visual visual, double length) => (int)Math.Round(length * VisualTreeHelper.GetDpi(visual).DpiScaleX);
}
