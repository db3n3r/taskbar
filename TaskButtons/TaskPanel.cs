using System.Windows;
using System.Windows.Controls;

namespace Win10TaskbarOverlay.TaskButtons;

/// <summary>Lays buttons out from the left: icon-only ones have a fixed width, labeled ones share the space up to a maximum.</summary>
public sealed class TaskPanel : Panel
{
    public static readonly DependencyProperty IconWidthProperty = Register(nameof(IconWidth));
    public static readonly DependencyProperty LabelWidthProperty = Register(nameof(LabelWidth));

    /// <summary>Width of the icon-only buttons.</summary>
    public double IconWidth { get => (double)GetValue(IconWidthProperty); set => SetValue(IconWidthProperty, value); }

    /// <summary>Maximum width of the labeled buttons.</summary>
    public double LabelWidth { get => (double)GetValue(LabelWidthProperty); set => SetValue(LabelWidthProperty, value); }

    /// <summary>Width each labeled button gets in the available space.</summary>
    public static double LabeledWidth(double available, double iconWidth, double labelWidth, int iconOnly, int labeled) =>
        labeled == 0 ? 0 : Math.Clamp(Math.Floor((available - iconOnly * iconWidth) / labeled), Math.Min(iconWidth, labelWidth), labelWidth);

    protected override Size MeasureOverride(Size available)
    {
        double total = 0;
        foreach (UIElement child in InternalChildren)
        {
            double width = WidthOf(child, available.Width);
            child.Measure(new Size(width, available.Height));
            total += width;
        }
        return new Size(Math.Min(total, available.Width), double.IsInfinity(available.Height) ? 0 : available.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        foreach (UIElement child in InternalChildren)
        {
            double width = WidthOf(child, final.Width);
            child.Arrange(new Rect(x, 0, width, final.Height));
            x += width;
        }
        return final;
    }

    private double WidthOf(UIElement child, double available)
    {
        if (!IsLabeled(child)) return IconWidth;
        int labeled = InternalChildren.Cast<UIElement>().Count(IsLabeled);
        return LabeledWidth(available, IconWidth, LabelWidth, InternalChildren.Count - labeled, labeled);
    }

    private static bool IsLabeled(UIElement child) => child is ContentPresenter { Content: TaskItem { ShowLabel: true } };

    private static DependencyProperty Register(string name) =>
        DependencyProperty.Register(name, typeof(double), typeof(TaskPanel), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
}
