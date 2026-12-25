using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Win10TaskbarOverlay.TaskButtons;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.Flyouts;

/// <summary>
/// Live previews of an app's windows, drawn by the desktop compositor on top of this window.
/// When they do not fit side by side, the titles are listed instead.
/// </summary>
internal sealed class ThumbnailFlyout : FlyoutWindow
{
    private const double PreviewWidth = 200, PreviewHeight = 120, CellPadding = 8, TitleHeight = 36, ListWidth = 288;

    private readonly StackPanel _cells = new();
    private readonly ScrollViewer _scroller;
    private readonly List<(IntPtr Thumbnail, FrameworkElement Area)> _previews = new();

    public TaskItem? Item { get; private set; }

    public ThumbnailFlyout() : base(takesFocus: false)
    {
        Title = "Miniaturas";
        _scroller = new ScrollViewer { Content = _cells, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        Content = new Border
        {
            BorderThickness = new Thickness(1, 1, 1, 0),
            BorderBrush = (Brush)Application.Current.FindResource("FlyoutLineBrush"),
            Background = (Brush)Application.Current.FindResource("MenuBrush"),
            Child = _scroller
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) return;
            Item = null;
            ReleasePreviews();
        };
    }

    public void ShowWindows(TaskItem item, Rect anchor)
    {
        ReleasePreviews();
        _cells.Children.Clear();
        Item = item;
        var windows = item.Group.Windows;
        bool asList = windows.Count * (PreviewWidth + 2 * CellPadding) > SystemParameters.PrimaryScreenWidth;
        _cells.Orientation = asList ? Orientation.Vertical : Orientation.Horizontal;
        _scroller.MaxHeight = anchor.Top;
        foreach (var window in windows) _cells.Children.Add(CreateCell(window, item.Group, asList));
        ShowAbove(anchor);
        UpdateLayout();
        DrawPreviews();
    }

    private FrameworkElement CreateCell(TaskWindow window, AppGroup app, bool titleOnly)
    {
        var close = new Button
        {
            Style = (Style)Application.Current.FindResource("FlatButton"),
            Width = TitleHeight,
            Visibility = Visibility.Hidden,
            Content = Glyph("\uE8BB", 10)
        };
        AutomationProperties.SetName(close, "Fechar");
        DockPanel.SetDock(close, Dock.Right);

        var image = new Image { Source = app.GetIcon(this.ToPixels(16)), Width = 16, Height = 16, Margin = new Thickness(CellPadding, 0, CellPadding, 0) };
        var title = new DockPanel { Height = TitleHeight };
        title.Children.Add(close);
        title.Children.Add(image);
        title.Children.Add(new TextBlock { Text = window.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });

        var layout = new DockPanel();
        DockPanel.SetDock(title, Dock.Top);
        layout.Children.Add(title);
        if (titleOnly)
        {
            layout.Width = ListWidth;
        }
        else
        {
            var preview = CreatePreview(window, app);
            layout.Width = Math.Max(preview.Width, 104) + 2 * CellPadding;
            layout.Children.Add(new Border { Child = preview, Padding = new Thickness(CellPadding, 0, CellPadding, CellPadding) });
        }

        var cell = new Border { Child = layout, Background = Brushes.Transparent };
        cell.MouseEnter += (_, _) => { cell.Background = (Brush)FindResource("HoverBrush"); close.Visibility = Visibility.Visible; };
        cell.MouseLeave += (_, _) => { cell.Background = Brushes.Transparent; close.Visibility = Visibility.Hidden; };
        cell.MouseLeftButtonUp += (_, _) => { Hide(); window.Activate(); };
        cell.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) CloseWindow(); };
        close.Click += (_, _) => CloseWindow();
        return cell;

        void CloseWindow()
        {
            Hide();
            window.Close();
        }
    }

    /// <summary>An empty area of the preview's size; the compositor draws the window's contents over it.</summary>
    private Border CreatePreview(TaskWindow window, AppGroup app)
    {
        var area = new Border { Width = PreviewWidth, Height = PreviewWidth * 9 / 16, VerticalAlignment = VerticalAlignment.Center };
        if (DwmRegisterThumbnail(new WindowInteropHelper(this).EnsureHandle(), window.Handle, out var thumbnail) != 0)
        {
            area.Child = new Image { Source = app.GetIcon(this.ToPixels(48)), Width = 48, Height = 48 };
            return area;
        }

        _previews.Add((thumbnail, area));
        if (DwmQueryThumbnailSourceSize(thumbnail, out var source) == 0 && source is { Width: > 0, Height: > 0 })
        {
            double scale = Math.Min(1, Math.Min(PreviewWidth / source.Width, PreviewHeight / source.Height));
            area.Width = Math.Round(source.Width * scale);
            area.Height = Math.Round(source.Height * scale);
        }
        return area;
    }

    private static TextBlock Glyph(string text, double size) =>
        new() { Text = text, FontSize = size, Style = (Style)Application.Current.FindResource("Icon") };

    private void DrawPreviews()
    {
        var scale = VisualTreeHelper.GetDpi(this);
        foreach (var (thumbnail, area) in _previews)
        {
            const uint destination = 0x1, visible = 0x8;
            var position = area.TransformToAncestor(this).Transform(new Point(0, 0));
            var properties = new ThumbnailProperties
            {
                Flags = destination | visible,
                Destination = new RECT
                {
                    Left = (int)(position.X * scale.DpiScaleX),
                    Top = (int)(position.Y * scale.DpiScaleY),
                    Right = (int)((position.X + area.ActualWidth) * scale.DpiScaleX),
                    Bottom = (int)((position.Y + area.ActualHeight) * scale.DpiScaleY)
                },
                Visible = true
            };
            DwmUpdateThumbnailProperties(thumbnail, ref properties);
        }
    }

    private void ReleasePreviews()
    {
        foreach (var (thumbnail, _) in _previews) DwmUnregisterThumbnail(thumbnail);
        _previews.Clear();
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct ThumbnailProperties
    {
        public uint Flags;
        public RECT Destination, Source;
        public byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool Visible;
        [MarshalAs(UnmanagedType.Bool)] public bool SourceClientAreaOnly;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out SIZE size);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref ThumbnailProperties properties);
}
