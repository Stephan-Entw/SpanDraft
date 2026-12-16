using Avalonia;
using Avalonia.Controls;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// Footer of an editor flyout: a destructive action on the object (the child named <c>DeleteAction</c>) stands alone at the far
/// left, the remaining actions (Cancel/OK) are right-aligned. Children keep their order, so tab order is unchanged.
/// </summary>
public sealed class FlyoutFooterPanel : StackPanel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double spacing = Spacing;
        var visible = Children.Where(child => child.IsVisible).ToList();
        var leading = visible.FirstOrDefault(child => child.Name == "DeleteAction");
        var trailing = visible.Where(child => !ReferenceEquals(child, leading)).ToList();
        double x = finalSize.Width;
        for (int i = trailing.Count - 1; i >= 0; i--)
        {
            var child = trailing[i];
            x -= child.DesiredSize.Width;
            child.Arrange(new Rect(x, 0, child.DesiredSize.Width, finalSize.Height));
            x -= spacing;
        }
        leading?.Arrange(new Rect(0, 0, leading.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }
}
