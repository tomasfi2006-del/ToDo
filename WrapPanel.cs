using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Teta;

/// <summary>
/// Lays its children out left to right and starts a new line when the next one doesn't fit, so a
/// row of buttons that grow with what they say never gets cut off.
/// </summary>
public sealed partial class WrapPanel : Panel
{
    private double _horizontalSpacing;
    private double _verticalSpacing;

    public double HorizontalSpacing
    {
        get => _horizontalSpacing;
        set { _horizontalSpacing = value; InvalidateMeasure(); }
    }

    public double VerticalSpacing
    {
        get => _verticalSpacing;
        set { _verticalSpacing = value; InvalidateMeasure(); }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        return Place(availableSize.Width, arrange: false);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Place(finalSize.Width, arrange: true);
        return finalSize;
    }

    // Walks the children line by line; arranges them on the way when asked. Returns the size used.
    private Size Place(double width, bool arrange)
    {
        double x = 0, y = 0, lineHeight = 0, widest = 0;
        var line = new List<(UIElement Child, double X)>();

        void EndLine()
        {
            if (arrange)
                foreach (var (child, left) in line)
                {
                    // Lined up on the middle of the line, each at its own height.
                    var desired = child.DesiredSize;
                    child.Arrange(new Rect(left, y + (lineHeight - desired.Height) / 2, desired.Width, desired.Height));
                }
            line.Clear();
        }

        foreach (var child in Children)
        {
            if (child.Visibility == Visibility.Collapsed)
                continue;
            var size = child.DesiredSize;
            var left = line.Count == 0 ? 0 : x + HorizontalSpacing;
            if (line.Count > 0 && left + size.Width > width)
            {
                EndLine();
                y += lineHeight + VerticalSpacing;
                lineHeight = 0;
                left = 0;
            }
            line.Add((child, left));
            x = left + size.Width;
            lineHeight = Math.Max(lineHeight, size.Height);
            widest = Math.Max(widest, x);
        }
        EndLine();
        return new Size(double.IsInfinity(width) ? widest : Math.Min(widest, width), y + lineHeight);
    }
}
