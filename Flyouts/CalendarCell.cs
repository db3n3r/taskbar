using System.Windows;
using System.Windows.Controls;

namespace Win10TaskbarOverlay.Flyouts;

/// <summary>A day, month or year in the calendar. Its look is defined in CalendarFlyout.xaml.</summary>
public sealed class CalendarCell : Button
{
    public static readonly DependencyProperty IsTodayProperty = Register(nameof(IsToday));
    public static readonly DependencyProperty IsSelectedProperty = Register(nameof(IsSelected));
    public static readonly DependencyProperty IsOutsideProperty = Register(nameof(IsOutside));

    public DateTime Date { get; set; }
    public bool IsToday { get => (bool)GetValue(IsTodayProperty); set => SetValue(IsTodayProperty, value); }
    public bool IsSelected { get => (bool)GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }

    /// <summary>Belongs to the previous or next month, year or decade.</summary>
    public bool IsOutside { get => (bool)GetValue(IsOutsideProperty); set => SetValue(IsOutsideProperty, value); }

    private static DependencyProperty Register(string name) =>
        DependencyProperty.Register(name, typeof(bool), typeof(CalendarCell), new PropertyMetadata(false));
}
