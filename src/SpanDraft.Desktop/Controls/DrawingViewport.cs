using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// Lay out the beam and diagrams at their destination width once. During a panel slide
/// only the render transform follows the moving edges, keeping station layout stable.
/// </summary>
public sealed class DrawingViewport : Grid
{
    private readonly ScaleTransform _scale = new();

    internal PanelHost? LeftPanel { get; set; }
    internal PanelHost? RightPanel { get; set; }

    private double DrawingWidth(double width)
    {
        if (LeftPanel is not { } left || RightPanel is not { } right ||
            (left.Width == left.TargetWidth && right.Width == right.TargetWidth) ||
            Parent is not Grid workspace || workspace.Bounds.Width <= 0)
            return width;

        // Use the workspace rather than summing rounded intermediate column widths.
        return Math.Max(1, workspace.Bounds.Width - EditorViewModel.RailColumnWidth
            - left.TargetWidth - right.TargetWidth);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = DrawingWidth(availableSize.Width);
        var size = base.MeasureOverride(availableSize.WithWidth(width));
        return size.WithWidth(Math.Min(size.Width, availableSize.Width));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = DrawingWidth(finalSize.Width);
        base.ArrangeOverride(finalSize.WithWidth(width));
        var drawing = Children[0];
        if (width == finalSize.Width)
            drawing.RenderTransform = null;
        else
        {
            _scale.ScaleX = finalSize.Width / width;
            drawing.RenderTransform = _scale;
        }
        return finalSize;
    }
}
