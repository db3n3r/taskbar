using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.Flyouts;

/// <summary>A panel that opens above the bar and closes when the user clicks elsewhere or presses Esc.</summary>
public class FlyoutWindow : Window
{
    private readonly bool _takesFocus;

    public FlyoutWindow() : this(takesFocus: true) { }

    protected FlyoutWindow(bool takesFocus)
    {
        _takesFocus = takesFocus;
        SetResourceReference(StyleProperty, "ShellWindow");
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = takesFocus;
        Topmost = true;
    }

    /// <summary>Centers the flyout over the anchor (screen coordinates), keeping it inside the screen.</summary>
    public void ShowAbove(Rect anchor)
    {
        var content = (FrameworkElement)Content;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = content.DesiredSize; // read once: changing Width lays the window out again and alters it
        Width = size.Width;
        Height = size.Height;
        Left = Math.Clamp(anchor.Left + (anchor.Width - Width) / 2, 0, Math.Max(0, SystemParameters.PrimaryScreenWidth - Width));
        Top = anchor.Top - Height;
        Show();

        if (!_takesFocus) return;
        Activate();
        SlideIn(content);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        AddExtendedStyle(hwnd, _takesFocus ? WS_EX_TOOLWINDOW : WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

        const int cornerPreference = 33;
        int square = 1;
        DwmSetWindowAttribute(hwnd, cornerPreference, ref square, sizeof(int));
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (_takesFocus) Hide();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) Hide();
    }

    private static void SlideIn(FrameworkElement content)
    {
        var duration = TimeSpan.FromMilliseconds(180);
        var slide = new TranslateTransform();
        content.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(40, 0, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        content.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
    }
}
