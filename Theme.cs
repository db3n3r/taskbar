using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Win10TaskbarOverlay;

/// <summary>The colors that can change while the app runs. The fixed ones are in Theme.xaml.</summary>
internal static class Theme
{
    public const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";

    /// <summary>Text and translucent highlights. Theme.xaml has them in white, for dark backgrounds.</summary>
    private static readonly string[] InkBrushes =
    [
        "TextBrush", "HoverBrush", "PressedBrush", "ActiveBrush", "ActiveHoverBrush", "DividerBrush",
        "SearchBrush", "SearchHoverBrush", "SearchBorderBrush", "SearchTextBrush"
    ];

    private static readonly Color DefaultBlue = Color.FromRgb(0x00, 0x78, 0xD4);

    public static void ApplyAccent(ResourceDictionary resources)
    {
        // For the default blue Windows 11 stores different shades from the ones Windows 10 used.
        var (light2, light1, accent, dark1) = ReadAccent() is { } stored && stored.Accent != DefaultBlue
            ? stored
            : (Color.FromRgb(0x76, 0xB9, 0xED), Color.FromRgb(0x42, 0x9C, 0xE3), Color.FromRgb(0x00, 0x78, 0xD7), Color.FromRgb(0x00, 0x5A, 0x9E));

        resources["AccentLight2Brush"] = Frozen(light2);
        resources["AccentLight1Brush"] = Frozen(light1);
        resources["AccentBrush"] = Frozen(accent);
        resources["AccentDark1Brush"] = Frozen(dark1);
    }

    /// <summary>Paints the bar, with black text and highlights when its color is light.</summary>
    public static void ApplyBarColor(ResourceDictionary bar, Color color, int transparency)
    {
        // Never quite invisible: Windows passes clicks on fully transparent pixels to whatever is behind.
        byte opacity = (byte)Math.Max(1, 255 - 255 * transparency / 100);
        bar["BarBrush"] = Frozen(Color.FromArgb(opacity, color.R, color.G, color.B));

        bool isLight = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B > 140;
        var ink = isLight ? Colors.Black : Colors.White;
        foreach (var name in InkBrushes)
        {
            var white = (SolidColorBrush)Application.Current.Resources[name];
            bar[name] = Frozen(Color.FromArgb(white.Color.A, ink.R, ink.G, ink.B));
        }
    }

    private static (Color Light2, Color Light1, Color Accent, Color Dark1)? ReadAccent()
    {
        using var key = Registry.CurrentUser.OpenSubKey(AccentKey);
        if (key?.GetValue("AccentPalette") is not byte[] { Length: >= 20 } palette) return null;
        Color Shade(int index) => Color.FromRgb(palette[index * 4], palette[index * 4 + 1], palette[index * 4 + 2]);
        return (Shade(1), Shade(2), Shade(3), Shade(4));
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
