using System.Collections.ObjectModel;
using System.Windows;
using Win10TaskbarOverlay.Tray;

namespace Win10TaskbarOverlay.Flyouts;

/// <summary>The grid of icons behind the "show hidden icons" arrow.</summary>
public partial class OverflowFlyout : FlyoutWindow
{
    public static readonly DependencyProperty ColumnsProperty =
        DependencyProperty.Register(nameof(Columns), typeof(int), typeof(OverflowFlyout), new PropertyMetadata(1));

    private readonly ObservableCollection<TrayIcon> _icons;

    public int Columns { get => (int)GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }

    internal OverflowFlyout(ObservableCollection<TrayIcon> icons)
    {
        _icons = icons;
        InitializeComponent();
        Icons.ItemsSource = icons;
    }

    public void ShowIcons(Rect anchor)
    {
        Columns = (int)Math.Ceiling(Math.Sqrt(_icons.Count));
        ShowAbove(anchor);
    }
}
