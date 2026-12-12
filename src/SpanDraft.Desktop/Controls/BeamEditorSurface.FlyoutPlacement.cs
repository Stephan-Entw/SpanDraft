using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The entity flyouts belong to the drawing: each one opens below its entity, wherever it was opened from, and stays
/// inside the drawing's width. Near an edge of the drawing it moves sideways instead of covering a panel.
/// </summary>
public partial class BeamEditorSurface
{
    /// <summary>The least distance between a flyout and the left or right edge of the drawing.</summary>
    public const double FlyoutEdgeMargin = 8;

    private void KeepFlyoutsInsideTheDrawing()
    {
        foreach (var popup in new[] { SupportPopup, MomentReleasePopup, LoadPopup, SelectionPopup, DistributedLoadPopup, SelfWeightPopup })
        {
            popup.Opened += (_, _) =>
            {
                FitInsideTheDrawing(popup);
                if (PanelMotion.Enabled) EditorMotion.Open(popup);
            };
            if (popup.Child is Control child) child.SizeChanged += (_, _) => FitInsideTheDrawing(popup);
        }
        SizeChanged += (_, _) => FitOpenFlyouts();
        LayoutUpdated += (_, _) => FitOpenFlyouts();
    }

    private void FitOpenFlyouts()
    {
        foreach (var popup in new[] { SupportPopup, MomentReleasePopup, LoadPopup, SelectionPopup, DistributedLoadPopup, SelfWeightPopup })
            if (popup.IsOpen) FitInsideTheDrawing(popup);
    }

    // The flyout is centred below its anchor; the horizontal offset moves it back inside the drawing where needed.
    private void FitInsideTheDrawing(Popup popup)
    {
        if (popup.PlacementTarget is not Control anchor || popup.Child is not Control child) return;
        double width = child.Bounds.Width > 0 ? child.Bounds.Width : child.DesiredSize.Width;
        if (width <= 0 || anchor.TranslatePoint(new Point(anchor.Bounds.Width / 2, 0), this) is not { } centre) return;
        double offset = FlyoutOffset(centre.X, width, Bounds.Width);
        if (Math.Abs(popup.HorizontalOffset - offset) > 0.5) popup.HorizontalOffset = offset;
    }

    /// <summary>The horizontal offset that keeps a flyout of the given width, centred on the anchor, inside the drawing.</summary>
    public static double FlyoutOffset(double anchorX, double width, double drawingWidth)
    {
        double left = anchorX - width / 2, min = FlyoutEdgeMargin, max = drawingWidth - FlyoutEdgeMargin;
        if (left < min || width > max - min) return min - left;
        if (left + width > max) return max - (left + width);
        return 0;
    }
}
