using System;
using System.Windows;
using AvalonDock.Controls;

namespace Culto.Desktop;

/// <summary>
/// Wraps grouped AvalonDock source tabs onto compact rows so every source stays
/// visible in one click without a horizontal scrollbar, while retaining native
/// AnchorablePaneTabPanel identity and drag behavior.
/// </summary>
public sealed class WrappingAnchorableTabPanel : AnchorablePaneTabPanel
{
    private const double HorizontalGap = 2;
    private const double VerticalGap = 2;

    protected override Size MeasureOverride(Size availableSize)
    {
        var maxWidth = double.IsInfinity(availableSize.Width) || availableSize.Width <= 0
            ? double.PositiveInfinity
            : availableSize.Width;

        double x = 0, y = 0, rowHeight = 0, maxLineWidth = 0;
        var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);

        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(infinite);
            var desired = child.DesiredSize;
            var needed = x > 0 ? HorizontalGap + desired.Width : desired.Width;
            if (x > 0 && x + needed > maxWidth)
            {
                maxLineWidth = Math.Max(maxLineWidth, x);
                x = 0;
                y += rowHeight + VerticalGap;
                rowHeight = 0;
            }
            x += x > 0 ? HorizontalGap + desired.Width : desired.Width;
            rowHeight = Math.Max(rowHeight, desired.Height);
        }

        maxLineWidth = Math.Max(maxLineWidth, x);
        var totalHeight = y + rowHeight;
        return new Size(double.IsInfinity(maxWidth) ? maxLineWidth : Math.Min(maxWidth, maxLineWidth), totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var maxWidth = finalSize.Width > 0 ? finalSize.Width : double.PositiveInfinity;
        double x = 0, y = 0, rowHeight = 0;

        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            var desired = child.DesiredSize;
            var needed = x > 0 ? HorizontalGap + desired.Width : desired.Width;
            if (x > 0 && x + needed > maxWidth)
            {
                x = 0;
                y += rowHeight + VerticalGap;
                rowHeight = 0;
            }
            if (x > 0) x += HorizontalGap;
            var width = Math.Min(desired.Width, Math.Max(0, maxWidth - x));
            child.Arrange(new Rect(x, y, width, desired.Height));
            x += width;
            rowHeight = Math.Max(rowHeight, desired.Height);
        }

        return new Size(finalSize.Width, y + rowHeight);
    }
}
