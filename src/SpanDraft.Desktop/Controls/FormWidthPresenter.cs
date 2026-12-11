using Avalonia;
using Avalonia.Controls;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// Hosts a field that takes the width of the form around it without contributing to that width: a wrapping text never
/// widens an unconstrained flyout. The child is measured with the width of the last arrangement, so its height follows
/// the wrapped content.
/// </summary>
public sealed class FormWidthPresenter : Decorator
{
    private double _width = double.NaN;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is not { } child) return default;
        double width = double.IsNaN(_width) ? 0 : _width;
        if (!double.IsInfinity(availableSize.Width)) width = Math.Min(width, availableSize.Width);
        child.Measure(new Size(Math.Max(0, width), availableSize.Height));
        return new Size(0, child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize.Width != _width)
        {
            _width = finalSize.Width;
            InvalidateMeasure();
        }
        Child?.Arrange(new Rect(finalSize));
        return finalSize;
    }
}
