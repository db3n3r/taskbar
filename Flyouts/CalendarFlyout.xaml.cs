using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Win10TaskbarOverlay.Flyouts;

/// <summary>The panel behind the clock: time with seconds, the date, and a calendar that zooms out to months and years.</summary>
public partial class CalendarFlyout : FlyoutWindow
{
    private enum Zoom { Days, Months, Years }

    private static readonly CultureInfo Culture = CultureInfo.CurrentCulture;

    private readonly DispatcherTimer _clock;
    private DateTime _shown, _selected;
    private Zoom _zoom;

    public CalendarFlyout()
    {
        InitializeComponent();
        _clock = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => UpdateTime(), Dispatcher);
        _clock.Stop();
        IsVisibleChanged += (_, _) => _clock.IsEnabled = IsVisible;

        for (int i = 0; i < 7; i++)
        {
            var name = Culture.DateTimeFormat.AbbreviatedDayNames[((int)Culture.DateTimeFormat.FirstDayOfWeek + i) % 7];
            WeekdayRow.Children.Add(new TextBlock
            {
                Text = Culture.TextInfo.ToTitleCase(name[..Math.Min(2, name.Length)]),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 5, 0, 0)
            });
        }
        AddCells(DayGrid, 42);
        AddCells(PeriodGrid, 16);
    }

    public void ShowToday(Rect anchor)
    {
        GoToToday();
        UpdateTime();
        ShowAbove(anchor);
    }

    private void AddCells(Panel grid, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var cell = new CalendarCell();
            cell.Click += OnCellClick;
            grid.Children.Add(cell);
        }
    }

    private void UpdateTime()
    {
        var now = DateTime.Now;
        TimeText.Text = now.ToString("T", Culture);
        TodayLink.Content = now.ToString("D", Culture);
    }

    private void GoToToday()
    {
        _zoom = Zoom.Days;
        _shown = _selected = DateTime.Today;
        Render();
    }

    private void Render()
    {
        MonthView.Visibility = _zoom == Zoom.Days ? Visibility.Visible : Visibility.Collapsed;
        PeriodGrid.Visibility = _zoom == Zoom.Days ? Visibility.Collapsed : Visibility.Visible;

        var today = DateTime.Today;
        switch (_zoom)
        {
            case Zoom.Days:
                PeriodButton.Content = _shown.ToString("Y", Culture);
                var firstOfMonth = new DateTime(_shown.Year, _shown.Month, 1);
                int offset = (firstOfMonth.DayOfWeek - Culture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
                Fill(DayGrid, i => firstOfMonth.AddDays(i - offset), date => date.Day.ToString(),
                    (a, b) => a.Date == b.Date, date => date.Month != _shown.Month);
                break;

            case Zoom.Months:
                PeriodButton.Content = _shown.Year.ToString();
                Fill(PeriodGrid, i => new DateTime(_shown.Year, 1, 1).AddMonths(i), date => date.ToString("MMM", Culture).TrimEnd('.'),
                    (a, b) => a.Year == b.Year && a.Month == b.Month, date => date.Year != _shown.Year);
                break;

            case Zoom.Years:
                int decade = _shown.Year / 10 * 10;
                PeriodButton.Content = $"{decade} - {decade + 9}";
                Fill(PeriodGrid, i => new DateTime(decade + i, 1, 1), date => date.Year.ToString(),
                    (a, b) => a.Year == b.Year, date => date.Year >= decade + 10);
                break;
        }

        void Fill(Panel grid, Func<int, DateTime> dateAt, Func<DateTime, string> text, Func<DateTime, DateTime, bool> same, Func<DateTime, bool> outside)
        {
            for (int i = 0; i < grid.Children.Count; i++)
            {
                var cell = (CalendarCell)grid.Children[i];
                cell.Date = dateAt(i);
                cell.Content = text(cell.Date);
                cell.IsToday = same(cell.Date, today);
                cell.IsSelected = _zoom == Zoom.Days && same(cell.Date, _selected);
                cell.IsOutside = outside(cell.Date);
            }
        }
    }

    private void Move(int step)
    {
        _shown = _zoom switch
        {
            Zoom.Days => _shown.AddMonths(step),
            Zoom.Months => _shown.AddYears(step),
            _ => _shown.AddYears(step * 10)
        };
        Render();
    }

    private void OnCellClick(object sender, RoutedEventArgs e)
    {
        var date = ((CalendarCell)sender).Date;
        _shown = date;
        if (_zoom == Zoom.Days) _selected = date;
        else _zoom--;
        Render();
    }

    private void OnPeriodClick(object sender, RoutedEventArgs e)
    {
        if (_zoom == Zoom.Years) return;
        _zoom++;
        Render();
    }

    private void OnTodayClick(object sender, RoutedEventArgs e) => GoToToday();
    private void OnPreviousClick(object sender, RoutedEventArgs e) => Move(-1);
    private void OnNextClick(object sender, RoutedEventArgs e) => Move(1);
    private void OnMouseWheel(object sender, MouseWheelEventArgs e) => Move(e.Delta > 0 ? -1 : 1);
}
