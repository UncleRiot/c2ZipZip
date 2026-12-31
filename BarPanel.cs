using System.Windows;
using System.Windows.Controls;

namespace C2ZipZip;

// ANCHOR BAR_PANEL: the 30 days of a job share the width; a wider gap stands before each new week.
public sealed class BarPanel : Panel
{
    private const double WeekGap = 3;

    private static bool StartsWeek(UIElement child) => child is FrameworkElement { DataContext: WeekDay { WeekStart: true } };

    private double CellWidth(double width) =>
        Math.Max(0, width - InternalChildren.Cast<UIElement>().Skip(1).Count(StartsWeek) * WeekGap) / Math.Max(1, InternalChildren.Count);

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 0 : available.Width, cell = CellWidth(width), height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(cell, available.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double cell = CellWidth(size.Width), x = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            if (i > 0 && StartsWeek(child)) x += WeekGap;
            child.Arrange(new Rect(x, 0, cell, size.Height));
            x += cell;
        }
        return size;
    }
}
