using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.Controls;

/// <summary>Cross-section drawing only. All geometry and authoritative axis data arrive as drawing data.</summary>
public sealed class SectionPreviewControl : Control
{
    public static readonly StyledProperty<bool> CompactProperty = AvaloniaProperty.Register<SectionPreviewControl, bool>(nameof(Compact));
    public bool Compact { get => GetValue(CompactProperty); set => SetValue(CompactProperty, value); }
    public static readonly StyledProperty<bool> HideAxesProperty = AvaloniaProperty.Register<SectionPreviewControl, bool>(nameof(HideAxes));
    public static readonly StyledProperty<bool> OrientationPreviewProperty = AvaloniaProperty.Register<SectionPreviewControl, bool>(nameof(OrientationPreview));
    /// <summary>Draws both axis pairs: y/z as usual and, for valid angle sections, u/v dashed plus the angle arc.</summary>
    public static readonly StyledProperty<bool> BothAxisPairsProperty = AvaloniaProperty.Register<SectionPreviewControl, bool>(nameof(BothAxisPairs));
    public bool BothAxisPairs { get => GetValue(BothAxisPairsProperty); set => SetValue(BothAxisPairsProperty, value); }
    /// <summary>Crops the unused margins: the drawing is as large as its content allows in the given height.</summary>
    public static readonly StyledProperty<bool> FitContentProperty = AvaloniaProperty.Register<SectionPreviewControl, bool>(nameof(FitContent));
    public bool FitContent { get => GetValue(FitContentProperty); set => SetValue(FitContentProperty, value); }
    public bool HideAxes { get => GetValue(HideAxesProperty); set => SetValue(HideAxesProperty, value); }
    public bool OrientationPreview { get => GetValue(OrientationPreviewProperty); set => SetValue(OrientationPreviewProperty, value); }
    public const double AxisDashLength = 20, AxisDashGap = 4, AxisDotLength = 1.6;
    public const double AxisSolidEndLength = 26;
    public static readonly StyledProperty<bool> ShowCanvasBoundsProperty = AvaloniaProperty.Register<SectionPreviewControl, bool>(nameof(ShowCanvasBounds));
    public static readonly StyledProperty<SectionPreviewGeometry?> GeometryProperty = AvaloniaProperty.Register<SectionPreviewControl, SectionPreviewGeometry?>(nameof(Geometry));
    public static readonly StyledProperty<SectionAxisDesignation?> SelectedAxisProperty = AvaloniaProperty.Register<SectionPreviewControl, SectionAxisDesignation?>(nameof(SelectedAxis));
    public static readonly StyledProperty<string?> HighlightedParameterProperty = AvaloniaProperty.Register<SectionPreviewControl, string?>(nameof(HighlightedParameter));
    public static readonly StyledProperty<ResultPresentationOptions> PresentationProperty = AvaloniaProperty.Register<SectionPreviewControl, ResultPresentationOptions>(nameof(Presentation), ResultPresentationOptions.Default);
    public static readonly StyledProperty<SectionInstallation?> InstallationProperty =
        AvaloniaProperty.Register<SectionPreviewControl, SectionInstallation?>(nameof(Installation));
    public SectionInstallation? Installation { get => GetValue(InstallationProperty); set => SetValue(InstallationProperty, value); }
    static SectionPreviewControl() => AffectsRender<SectionPreviewControl>(GeometryProperty, SelectedAxisProperty, HighlightedParameterProperty, PresentationProperty, ShowCanvasBoundsProperty, CompactProperty, InstallationProperty, HideAxesProperty, OrientationPreviewProperty, BothAxisPairsProperty, FitContentProperty);
    internal bool AlignOrientationTopLeft { get; init; }
    public bool ShowCanvasBounds { get => GetValue(ShowCanvasBoundsProperty); set => SetValue(ShowCanvasBoundsProperty, value); }
    public SectionPreviewGeometry? Geometry { get => GetValue(GeometryProperty); set => SetValue(GeometryProperty, value); }
    public SectionAxisDesignation? SelectedAxis { get => GetValue(SelectedAxisProperty); set => SetValue(SelectedAxisProperty, value); }
    public string? HighlightedParameter { get => GetValue(HighlightedParameterProperty); set => SetValue(HighlightedParameterProperty, value); }
    /// <summary>Units, significant digits and notation of the dimension labels.</summary>
    public ResultPresentationOptions Presentation { get => GetValue(PresentationProperty); set => SetValue(PresentationProperty, value); }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        // Temporary layout aid: draw inside the actual control bounds without affecting measurement.
        if (ShowCanvasBounds && Bounds.Width > 1 && Bounds.Height > 1)
            context.DrawRectangle(null, new Pen(Brush("TextSecondary", Brushes.Gray), 1),
                new Rect(.5, .5, Bounds.Width - 1, Bounds.Height - 1));
        if (Geometry is not { } geometry || Bounds.Width < (OrientationPreview ? 80 : 180) || Bounds.Height < (OrientationPreview ? 80 : 180)) return;
        var foreground = Brush("TextPrimary", Brushes.DarkSlateGray);
        var secondary = Brush("TextSecondary", Brushes.Gray);
        var accent = Brush("Accent", Brushes.SteelBlue);
        var fill = Brush("SurfacePressed", Brushes.Transparent);
        var (drawingGeometry, orient) = Installation is { } installation
            ? SectionPreviewDrawingLayout.Orient(geometry, installation)
            : (geometry, (Func<Point, Point>)(point => point));
        SectionPreviewDrawingLayout layout;
        double offset = 0;
        if (IsCentered(geometry)) layout = CreateLayout(geometry, Bounds.Size, CenteredMargins(geometry));
        else if (FitContent)
            (layout, offset) = SectionPreviewDrawingLayout.Fit(height => CreateLayout(drawingGeometry, new Size(Bounds.Width, height)),
                Bounds.Height - ContentPadding - (geometry.Centroid is null ? HintHeight : 0));
        else layout = CreateLayout(drawingGeometry, Bounds.Size);
        using var shift = context.PushTransform(Matrix.CreateTranslation(0, FitContent && !IsCentered(geometry) ? offset + ContentPadding / 2 : 0));
        double scale = layout.Scale;
        Point Project(Point p) => layout.Project(orient(p));
        var path = new StreamGeometry();
        using (var drawing = path.Open())
        {
            drawing.SetFillRule(FillRule.EvenOdd);
            foreach (var contour in geometry.Contours)
            {
                if (contour.Count == 0) continue;
                drawing.BeginFigure(Project(contour[0].Start), true);
                foreach (var segment in contour)
                {
                    if (segment.Center is { } center)
                    {
                        double radius = ((Vector)(segment.Start-center)).Length*scale;
                        drawing.ArcTo(Project(segment.End), new Size(radius,radius), 0, Math.Abs(segment.Sweep)>Math.PI,
                            segment.Sweep>0 ? SweepDirection.CounterClockwise : SweepDirection.Clockwise);
                    }
                    else drawing.LineTo(Project(segment.End));
                }
                drawing.EndFigure(true);
            }
        }
        context.DrawGeometry(fill, new Pen(foreground, 1.2, lineJoin: PenLineJoin.Round), path);
        foreach (var dimension in layout.Dimensions)
        {
            bool highlighted = dimension.Key == HighlightedParameter;
            var brush = highlighted ? accent : secondary;
            var pen = new Pen(brush, highlighted ? 1.5 : .8);
            foreach (var line in dimension.Lines) context.DrawLine(pen, line.Start, line.End);
            foreach (var arrow in dimension.Arrows)
                FilledArrow(context, brush, arrow.Points);
            if (dimension.Rotated)
            {
                using var rotation = context.PushTransform(Matrix.CreateRotation(-Math.PI / 2)
                    * Matrix.CreateTranslation(dimension.TextBounds.Left, dimension.TextBounds.Bottom));
                Text(context, dimension.Content, new(0, 0), brush);
            }
            else Text(context, dimension.Content, dimension.TextBounds.TopLeft, brush);
        }
        foreach (var axis in HideAxes ? [] : layout.Axes)
        {
            bool selected = !axis.IsReference && axis.Axis == SelectedAxis;
            var brush = selected ? accent : secondary;
            double thickness = selected ? 1.6 : .9;
            // Dash lengths are stroke-width multiples. Compensate for round caps so
            // the visible 20-DIP dash, gaps and dots stay fixed when selecting an axis.
            var dashStyle = new DashStyle([(AxisDashLength - thickness) / thickness,
                (AxisDashGap + thickness) / thickness, (AxisDotLength - thickness) / thickness,
                (AxisDashGap + thickness) / thickness], 0);
            Vector direction = axis.End - axis.Start; direction /= direction.Length;
            Point solidStart = axis.End - direction * AxisSolidEndLength;
            context.DrawLine(new Pen(brush, thickness, dashStyle, lineCap: PenLineCap.Round), axis.Start, solidStart);
            context.DrawLine(new Pen(brush, thickness), solidStart, axis.SolidEnd(Compact));
            FilledArrow(context, brush, axis.ArrowPoints);
            Text(context, TechnicalSymbols.Axis(axis.Axis.ToString().ToLowerInvariant()), axis.LabelPosition, brush);
        }
        foreach (var axis in HideAxes ? [] : layout.PrincipalAxes)
        {
            context.DrawLine(new Pen(secondary, .9, new DashStyle([5, 4], 0)), axis.Start, axis.End);
            Text(context, TechnicalSymbols.Axis(axis.Axis.ToString().ToLowerInvariant()), axis.LabelPosition, secondary);
        }
        if (layout.AngleArc is { } arc && !HideAxes)
        {
            var arcPath = new StreamGeometry();
            using (var drawing = arcPath.Open())
            {
                drawing.BeginFigure(arc.Start, false);
                drawing.ArcTo(arc.End, new Size(arc.Radius, arc.Radius), 0, false,
                    arc.CounterClockwise ? SweepDirection.CounterClockwise : SweepDirection.Clockwise);
                drawing.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(foreground, .9), arcPath);
            Text(context, new TechnicalText(new TechnicalRun("α", Role: TechnicalRole.Variable)), arc.LabelBounds.TopLeft, foreground);
        }
        if (geometry.Centroid is { } centroid)
            context.DrawEllipse(foreground, new Pen(Brush("AppBackground", Brushes.White), 1), Project(centroid), 3, 3);
        else Text(context, Strings.SectionDefinitionPreviewHint, new(8, Bounds.Height - HintHeight - (FitContent ? offset + ContentPadding / 2 : 0)), secondary);
    }
    private const double ContentPadding = 8, HintHeight = 18;

    // Without dimensions nothing needs more room on one side than on the other.
    private bool IsCentered(SectionPreviewGeometry geometry) =>
        FitContent && Installation is null && geometry is { Dimensions.Count: 0, Centroid: not null };

    private Thickness CenteredMargins(SectionPreviewGeometry geometry) =>
        SectionPreviewDrawingLayout.CenteredMargins((area, margins) => CreateLayout(geometry, area, margins), ContentPadding);

    private SectionPreviewDrawingLayout CreateLayout(SectionPreviewGeometry geometry, Size size, Thickness? margins = null) =>
        SectionPreviewDrawingLayout.Create(geometry, size, Presentation.Profile[QuantityKind.SectionDimension], text =>
        {
            using var formatted = SchematicText.Format(text, AppTypography.Typeface, AppTypography.Size("SecondarySize"), Brushes.Black);
            return new Size(formatted.Width, formatted.Height);
        }, Compact, Presentation, OrientationPreview, AlignOrientationTopLeft, BothAxisPairs, margins);

    /// <summary>The height the content needs once the drawing has reached the full <paramref name="width"/>; more height only adds blank space.</summary>
    public double? HeightAtFullWidth(double width)
    {
        if (Geometry is not { } geometry || width < 180) return null;
        if (IsCentered(geometry))
        {
            var margins = CenteredMargins(geometry);
            return Math.Ceiling(CreateLayout(geometry, new Size(width, 900), margins).ProfileBounds.Height + margins.Top + margins.Bottom);
        }
        return Math.Ceiling(CreateLayout(geometry, new Size(width, 900)).ContentBounds().Height) + ContentPadding + (geometry.Centroid is null ? HintHeight : 0);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(520, availableSize.Width), Math.Min(440, availableSize.Height));
    private IBrush Brush(string name, IBrush fallback) => this.TryFindResource(name,out var resource) && resource is IBrush brush ? brush : fallback;
    private static void Text(DrawingContext context,TechnicalText text,Point point,IBrush brush,double? size=null)
    {
        using var formatted = SchematicText.Format(text,AppTypography.Typeface,size ?? AppTypography.Size("SecondarySize"),brush);
        formatted.Draw(context,point);
    }
    private static void FilledArrow(DrawingContext context, IBrush brush, IReadOnlyList<Point> points)
    {
        var path = new StreamGeometry();
        using (var drawing = path.Open())
        {
            drawing.BeginFigure(points[0], true);
            drawing.LineTo(points[1]); drawing.LineTo(points[2]); drawing.EndFigure(true);
        }
        context.DrawGeometry(brush, null, path);
    }
}
