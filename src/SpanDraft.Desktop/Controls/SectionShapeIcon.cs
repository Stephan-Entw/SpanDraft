using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Controls;

/// <summary>Flat section silhouettes drawn from the same neutral preview as the editor.</summary>
public sealed class SectionShapeIcon : Control
{
    public static readonly StyledProperty<SectionEditorType> TypeProperty = AvaloniaProperty.Register<SectionShapeIcon, SectionEditorType>(nameof(Type));
    // The neutral silhouette depends on the type only, so it is resolved once instead of on every render.
    private static readonly ConcurrentDictionary<SectionEditorType, SectionPreviewGeometry> Silhouettes = new();
    static SectionShapeIcon() => AffectsRender<SectionShapeIcon>(TypeProperty);
    public SectionEditorType Type { get => GetValue(TypeProperty); set => SetValue(TypeProperty,value); }
    public override void Render(DrawingContext context)
    {
        if (Type == SectionEditorType.Contour)
        {
            if (Bounds.Width <= 8 || Bounds.Height <= 8) return;
            var contourBrush = this.TryFindResource("TextPrimary", out var contourResource) && contourResource is IBrush ink ? ink : Brushes.DarkSlateGray;
            var outline = new StreamGeometry();
            var size = new Size(Bounds.Width - 8, Bounds.Height - 8);
            using (var drawing = outline.Open())
            {
                drawing.BeginFigure(new(4, 4), false);
                drawing.LineTo(new(4 + size.Width * .7, 4));
                drawing.LineTo(new(4 + size.Width, 4 + size.Height * .35));
                drawing.LineTo(new(4 + size.Width * .8, 4 + size.Height));
                drawing.LineTo(new(4, 4 + size.Height));
                drawing.EndFigure(true);
            }
            context.DrawGeometry(null, new Pen(contourBrush, 1.5), outline);
            return;
        }
        if (Type == SectionEditorType.Manual)
        {
            var manualBrush = this.TryFindResource("TextPrimary", out var manualResource) && manualResource is IBrush mb ? mb : Brushes.DarkSlateGray;
            context.DrawRectangle(null, new Pen(manualBrush, 1.5), new Rect(4, 4, Math.Max(0, Bounds.Width - 8), Math.Max(0, Bounds.Height - 8)), 2, 2);
            context.DrawLine(new Pen(manualBrush, 1.5), new Point(9, Bounds.Height / 2), new Point(Bounds.Width - 9, Bounds.Height / 2));
            return;
        }
        // Collapsed or still unarranged: there is no room for the silhouette, and the scale would be non-positive.
        if (Bounds.Width <= 4 || Bounds.Height <= 4) return;
        var geometry = Silhouettes.GetOrAdd(Type, type => SectionPreviewGeometryResolver.Resolve(type, new Dictionary<string, double>
        {
            ["h"] = .1, ["b"] = type == SectionEditorType.Rectangle ? .06 : .1,
            ["d"] = .1, ["D"] = .1, ["t"] = .01, ["tw"] = .01, ["tf"] = .01, ["r"] = 0
        }));
        double scale = Math.Min((Bounds.Width-4)/geometry.Width,(Bounds.Height-4)/geometry.Height);
        Point Project(Point p) => new((Bounds.Width-geometry.Width*scale)/2+p.X*scale,(Bounds.Height+geometry.Height*scale)/2-p.Y*scale);
        var path = new StreamGeometry();
        using (var drawing = path.Open())
        {
            drawing.SetFillRule(FillRule.EvenOdd);
            foreach (var contour in geometry.Contours)
            {
                if (contour.Count == 0) continue;
                drawing.BeginFigure(Project(contour[0].Start),true);
                foreach (var segment in contour)
                {
                    if (segment.Center is { } c)
                    {
                        double r=((Vector)(segment.Start-c)).Length*scale;
                        drawing.ArcTo(Project(segment.End),new(r,r),0,Math.Abs(segment.Sweep)>Math.PI,
                            segment.Sweep>0 ? SweepDirection.CounterClockwise : SweepDirection.Clockwise);
                    }
                    else drawing.LineTo(Project(segment.End));
                }
                drawing.EndFigure(true);
            }
        }
        var brush = this.TryFindResource("TextPrimary",out var resource) && resource is IBrush b ? b : Brushes.DarkSlateGray;
        context.DrawGeometry(this.TryFindResource("SurfacePressed", out var fill) && fill is IBrush fillBrush ? fillBrush : Brushes.Transparent,new Pen(brush,1.5),path);
    }
}
