using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Win10TaskbarOverlay.Interop;

namespace Win10TaskbarOverlay;

/// <summary>Where the user customizes the bar. Every change takes effect, and is saved, right away.</summary>
public partial class SettingsWindow : Window
{
    private readonly Settings _settings;

    internal SettingsWindow(Settings settings)
    {
        InitializeComponent();
        DataContext = _settings = settings;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        const int darkTitleBar = 20;
        int on = 1;
        Win32.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, darkTitleBar, ref on, sizeof(int));
    }

    private void OnSmallClick(object sender, RoutedEventArgs e) => _settings.UseWindows10Size(small: true);

    private void OnNormalClick(object sender, RoutedEventArgs e) => _settings.UseWindows10Size(small: false);

    private void OnResetClick(object sender, RoutedEventArgs e) => _settings.Reset();

    private void OnSwatchClick(object sender, RoutedEventArgs e) => _settings.BarColor = ((SolidColorBrush)((Button)sender).Background).Color;

    private void OnOtherColorClick(object sender, RoutedEventArgs e)
    {
        if (ColorDialog.Show(new WindowInteropHelper(this).Handle, _settings.BarColor) is { } color) _settings.BarColor = color;
    }

    private void OnTrayIconsClick(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true })?.Dispose();
}
