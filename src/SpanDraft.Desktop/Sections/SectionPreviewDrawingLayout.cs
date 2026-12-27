using Avalonia;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.Sections;

public sealed record PreviewDrawingLine(Point Start, Point End);
public sealed record PreviewDrawingArrow(Point Tip, Vector TailDirection)
{
    public const double Length = 13.2, HalfWidth = 2;
    public IReadOnlyList<Point> Points => [Tip, Tip + TailDirection * Length + new Vector(-TailDirection.Y, TailDirection.X) * HalfWidth,
        Tip + TailDirection * Length - new Vector(-TailDirection.Y, TailDirection.X) * HalfWidth];
    public Rect Bounds => new(Points.Min(p => p.X), Points.Min(p => p.Y), Points.Max(p => p.X) - Points.Min(p => p.X), Points.Max(p => p.Y) - Points.Min(p => p.Y));
}
public sealed record PreviewDrawingDimension(string Key, TechnicalText Content, Rect TextBounds,
    IReadOnlyList<PreviewDrawingLine> Lines, IReadOnlyList<PreviewDrawingArrow> Arrows, bool Rotated = false)
{
    public string Text => Content.PlainText;
}
public sealed record PreviewDrawingAxis(SectionAxisDesignation Axis, Point Start, Point End, Rect LabelBounds, bool IsReference = false)
{
    /// <summary>A principal axis drawn dashed next to the y/z axes (both axis pairs); it has no arrow head.</summary>
    public bool IsPrincipal { get; init; }
    public Point LabelPosition => LabelBounds.TopLeft;
    internal const double ArrowLength = 12, ArrowHalfWidth = 3;
    internal Vector Direction { get { Vector direction = End - Start; return direction / direction.Length; } }
    internal Point ArrowBase => End - Direction * ArrowLength;
    internal IReadOnlyList<Point> ArrowPoints => [End,
        ArrowBase + new Vector(-Direction.Y, Direction.X) * ArrowHalfWidth,
        ArrowBase - new Vector(-Direction.Y, Direction.X) * ArrowHalfWidth];
    internal Rect ArrowBounds => new(ArrowPoints.Min(p => p.X), ArrowPoints.Min(p => p.Y),
        ArrowPoints.Max(p => p.X) - ArrowPoints.Min(p => p.X), ArrowPoints.Max(p => p.Y) - ArrowPoints.Min(p => p.Y));
    internal Point SolidEnd(bool compact) => compact ? ArrowBase : End;
}

/// <summary>The arc of the principal-axis angle from +y to +u with its caption; Sweep is the signed screen sweep in radians.</summary>
public sealed record PreviewDrawingArc(Point Center, double Radius, Point Start, Point End, bool CounterClockwise, Rect LabelBounds);

/// <summary>Screen-space annotation layout. Physical contours, thicknesses and engineering values are never changed.</summary>
public sealed class SectionPreviewDrawingLayout
{
    public const double AxisStartOverhang = 6, AxisEndOverhang = 20;
    public const double WebCaptionGap = 28;
    private static readonly (double Along, double Across) BesideArrow = (-7, 13);
    /// <summary>
    /// The distance of the width dimension line from the profile, and of its caption from that line. The gap clears the ends of the
    /// extension lines. The width lies below the profile, for a T section above its flange: from below, its extension lines would run
    /// along the whole web and take the room of the other dimensions.
    /// </summary>
    public const double WidthLineOffset = 28, WidthCaptionGap = 6;
    public const double WebHeightFraction = .70, TWebHeightFraction = .25;
    public const double RadiusLeaderAngleDegrees = 35, RadiusLeaderLength = 32;
    private static class CompactMetrics
    {
        internal const double Left = 48, Right = 60, DetailGap = RadiusLeaderLength + 8, Top = 25;
        internal const double Clearance = 2, HeightCaptionGap = 6, ViewportInset = 4;
        internal const double FlangeCaptionGap = 3, FlangeExtension = PreviewDrawingArrow.Length + Clearance;
        internal const double FlangeOffset = 22;
    }
    private SectionPreviewDrawingLayout(double scale, Rect profileBounds, double height)
    { Scale = scale; ProfileBounds = profileBounds; _height = height; }
    private readonly double _height;
    public double Scale { get; }
    public Rect ProfileBounds { get; }
    public IReadOnlyList<PreviewDrawingDimension> Dimensions { get; private set; } = [];
    public IReadOnlyList<PreviewDrawingAxis> Axes { get; private set; } = [];
    /// <summary>Angle sections with both axis pairs: u and v dashed in addition to y and z.</summary>
    public IReadOnlyList<PreviewDrawingAxis> PrincipalAxes { get; private set; } = [];

    /// <summary>The rectangle actually covered by the profile, the dimensions, the axes and the angle arc.</summary>
    public Rect ContentBounds()
    {
        var content = ProfileBounds;
        void Add(Rect rect) => content = content.Union(rect);
        void Point(Point point) => Add(new Rect(point, new Size(.5, .5)));
        foreach (var dimension in Dimensions)
        {
            Add(dimension.TextBounds);
            foreach (var line in dimension.Lines) { Point(line.Start); Point(line.End); }
            foreach (var arrow in dimension.Arrows) Add(arrow.Bounds);
        }
        foreach (var axis in Axes.Concat(PrincipalAxes)) { Point(axis.Start); Point(axis.End); Add(axis.LabelBounds); }
        foreach (var axis in Axes) Add(axis.ArrowBounds);
        if (AngleArc is { } arc) { Point(arc.Start); Point(arc.End); Add(arc.LabelBounds); }
        return content;
    }

    /// <summary>
    /// The largest drawing whose content still fits <paramref name="height"/>: the margins the layout reserves but does not use
    /// are given to the profile. The drawing itself is unchanged; the returned offset centres its content in the available height.
    /// </summary>
    public static (SectionPreviewDrawingLayout Layout, double OffsetY) Fit(Func<double, SectionPreviewDrawingLayout> create, double height)
    {
        double low = height, high = height + 300;
        var best = create(height);
        for (int step = 0; step < 12; step++)
        {
            double middle = (low + high) / 2;
            var candidate = create(middle);
            if (candidate.ContentBounds().Height <= height) { low = middle; best = candidate; }
            else high = middle;
        }
        var content = best.ContentBounds();
        return (best, content.Height <= height ? (height - content.Height) / 2 - content.Top : 0);
    }
    public PreviewDrawingArc? AngleArc { get; private set; }
    public Point Project(Point point) => new(ProfileBounds.Left + point.X * Scale, ProfileBounds.Top + (_height - point.Y) * Scale);

    internal static (SectionPreviewGeometry Geometry, Func<Point, Point> Project) Orient(
        SectionPreviewGeometry geometry, SectionInstallation installation)
    {
        var (cos, sin) = installation.Direction();
        Point Rotate(Point point) => new(cos * point.X - sin * point.Y, sin * point.X + cos * point.Y);
        Point[] corners = [new(0, 0), new(geometry.Width, 0), new(0, geometry.Height), new(geometry.Width, geometry.Height)];
        var envelope = corners.Select(Rotate).ToArray();
        double minY = envelope.Min(point => point.X), minZ = envelope.Min(point => point.Y);
        Point Project(Point point) => Rotate(point) - new Vector(minY, minZ);

        // The input dimensions describe the stored profile; global axes describe its installed orientation.
        return (geometry with
        {
            Width = envelope.Max(point => point.X) - minY,
            Height = envelope.Max(point => point.Y) - minZ,
            Centroid = geometry.Centroid is { } centroid ? Project(centroid) : null,
            Dimensions = new Dictionary<string, PreviewDimension>(),
            PrincipalAngle = null
        }, Project);
    }

    public static SectionPreviewDrawingLayout Create(SectionPreviewGeometry geometry, Size size, UnitDefinition unit, Func<TechnicalText, Size> measure, bool compact = false,
        ResultPresentationOptions? presentation = null, bool orientationPreview = false, bool alignOrientationTopLeft = false,
        bool bothAxisPairs = false)
    {
        presentation ??= ResultPresentationOptions.Default;
        TechnicalText Label(PreviewDimension dimension) => (dimension.Key is "d" or "D" ? TechnicalSymbols.Diameter : TechnicalSymbols.SectionInput(dimension.Key))
            + (dimension.IsMeasured ? QuantityFormatter.FormatResultEquation("", dimension.Value, QuantityKind.SectionDimension, unit, presentation)
                : dimension.IsConfirmed || dimension.IsPending ? QuantityFormatter.FormatInputEquation("", dimension.Value, unit, presentation) : "");
        var labels = geometry.Dimensions.Values.ToDictionary(d => d.Key, Label);
        var textSizes = labels.ToDictionary(p => p.Key, p => measure(p.Value));
        bool nestedFlange = compact && geometry.Dimensions.ContainsKey("tf");
        double heightOffset = nestedFlange
            ? CompactMetrics.FlangeOffset + textSizes["h"].Height + CompactMetrics.FlangeCaptionGap + 2 * CompactMetrics.Clearance : 22;
        // Preserve the physical drawing envelope when changing the radius caption.
        double detailWidth = geometry.Dimensions.Values.Where(IsDetail).Select(d => d.Key == "r" && (d.IsConfirmed || d.IsPending)
            ? measure("R" + QuantityFormatter.FormatInput(d.Value, unit, presentation)).Width : textSizes[d.Key].Width).DefaultIfEmpty(48).Max();
        double left = compact ? CompactMetrics.Left : geometry.Dimensions.ContainsKey("h") ? Math.Max(58, textSizes["h"].Width + 34) : 58;
        double right = compact ? Math.Max(CompactMetrics.Right, detailWidth + CompactMetrics.DetailGap) : Math.Max(100, detailWidth + 52);
        if (nestedFlange)
        {
            // Transfer only the missing caption space from right to left;
            // the viewport and the profile's available width stay unchanged.
            double transfer = Math.Max(0, heightOffset + textSizes["h"].Height + CompactMetrics.HeightCaptionGap
                + CompactMetrics.ViewportInset - left);
            left += transfer; right -= transfer;
        }
        // The caption of the width must fit below its line; otherwise the viewport would push it back onto the line.
        double widthCaptionHeight = geometry.Dimensions.Values.Where(d => d.Key is "b" or "d" or "D").Select(d => textSizes[d.Key].Height).DefaultIfEmpty().Max();
        double top = compact ? CompactMetrics.Top : 52;
        double bottom = compact ? WidthLineOffset + WidthCaptionGap + widthCaptionHeight + CompactMetrics.ViewportInset : 90;
        bool widthAbove = geometry.Type == SectionEditorType.TSection && geometry.Dimensions.ContainsKey("b");
        if (widthAbove)
        {
            top = WidthLineOffset + WidthCaptionGap + widthCaptionHeight + CompactMetrics.ViewportInset;
            bottom = compact ? 12 : 52;
            // The flange measure needs room beyond the name of the y axis.
            if (!compact) right = Math.Max(right, detailWidth + 60);
        }
        if (orientationPreview) { left = 38; right = 38; top = 40; bottom = 32; }
        bool topLeft = orientationPreview && alignOrientationTopLeft;
        if (topLeft)
        {
            // Reserve room for the negative axis stub and its stroke at the two canvas edges.
            right += left - (AxisStartOverhang + 2);
            left = AxisStartOverhang + 2;
        }
        double width = Math.Max(1, size.Width - left - right), height = Math.Max(1, size.Height - top - bottom);
        // Match the reference's generous drawing space without enlarging the physical profile indefinitely.
        double scale = Math.Min(Math.Min(width / geometry.Width, height / geometry.Height),
            310 / Math.Max(geometry.Width, geometry.Height));
        double profileLeft = topLeft ? left : left + (width - geometry.Width * scale) / 2;
        double profileTop = topLeft ? top : top + (height - geometry.Height * scale) / 2;
        var bounds = new Rect(profileLeft, profileTop, geometry.Width * scale, geometry.Height * scale);
        var layout = new SectionPreviewDrawingLayout(scale, bounds, geometry.Height);
        var dimensions = new List<PreviewDrawingDimension>();
        Point Project(Point point) => layout.Project(point);
        // Along the axis from its tip, and across it.
        Rect AxisName(PreviewDrawingAxis axis, Size name, (double Along, double Across) offset)
        {
            Vector direction = axis.Direction;
            Point center = axis.End + direction * offset.Along + new Vector(-direction.Y, direction.X) * offset.Across;
            return FitText(new Rect(center - new Vector(name.Width / 2, name.Height / 2), name), size);
        }
        Rect Caption(string key, Point point, bool centered = false)
        {
            var textSize = textSizes[key];
            return FitText(new Rect(new Point(point.X - (centered ? textSize.Width / 2 : 0), point.Y), textSize), size);
        }
        foreach (var dimension in geometry.Dimensions.Values.Where(d => !IsDetail(d)))
        {
            Point start = Project(dimension.Start), end = Project(dimension.End);
            bool vertical = dimension.Key == "h";
            if (geometry.Type == SectionEditorType.TSection && vertical)
                start = new(Project(geometry.Dimensions["tw"].Start).X, start.Y);
            bool above = widthAbove && !vertical;
            if (above) { start = bounds.TopLeft; end = bounds.TopRight; }
            double measureY = above ? bounds.Top - WidthLineOffset : bounds.Bottom + WidthLineOffset;
            Point a = vertical ? new(bounds.Left - heightOffset, start.Y) : new(start.X, measureY);
            Point b = vertical ? new(bounds.Left - heightOffset, end.Y) : new(end.X, measureY);
            var normal = vertical ? new Vector(-5, 0) : new Vector(0, above ? -5 : 5);
            var lines = new List<PreviewDrawingLine> { new(start + normal, a + normal), new(end + normal, b + normal) };
            var arrows = new List<PreviewDrawingArrow>();
            AddDimension(a, b, lines, arrows);
            var caption = Caption(dimension.Key, vertical
                ? new(a.X - textSizes[dimension.Key].Width - 8, (a.Y + b.Y - textSizes[dimension.Key].Height) / 2)
                : new((a.X + b.X) / 2, above ? a.Y - WidthCaptionGap - textSizes[dimension.Key].Height : a.Y + WidthCaptionGap), !vertical);
            if (compact && vertical)
            {
                var textSize = textSizes[dimension.Key];
                caption = FitText(new Rect(a.X - textSize.Height - CompactMetrics.HeightCaptionGap,
                    (a.Y + b.Y - textSize.Width) / 2, textSize.Height, textSize.Width), size);
            }
            dimensions.Add(new(dimension.Key, labels[dimension.Key], caption, lines, arrows, compact && vertical));
        }
        {
            // Incomplete drawings use the envelope's center as a drawing reference,
            // never as a calculated centroid or principal-axis result.
            bool reference = geometry.Centroid is null;
            Point center = geometry.Centroid is { } centroid ? Project(centroid) : bounds.Center;
            bool principal = !bothAxisPairs && !reference && geometry.Type == SectionEditorType.Angle && geometry.PrincipalAngle is not null;
            double angle = principal ? geometry.PrincipalAngle!.Value : 0;
            var axes = new List<PreviewDrawingAxis>();
            PreviewDrawingAxis Axis(SectionAxisDesignation axis, Vector direction)
            {
                double DistanceToEdge(Vector ray)
                {
                    double horizontal = Math.Abs(ray.X) < 1e-12 ? double.PositiveInfinity : ((ray.X > 0 ? bounds.Right : bounds.Left) - center.X) / ray.X;
                    double vertical = Math.Abs(ray.Y) < 1e-12 ? double.PositiveInfinity : ((ray.Y > 0 ? bounds.Bottom : bounds.Top) - center.Y) / ray.Y;
                    return Math.Min(horizontal, vertical);
                }
                Point start = center - direction * (DistanceToEdge(-direction) + AxisStartOverhang);
                Point end = center + direction * (DistanceToEdge(direction) + AxisEndOverhang);
                Size labelSize = measure(TechnicalSymbols.Axis(axis.ToString().ToLowerInvariant()));
                Point labelCenter = end + direction * 10;
                return new(axis, start, end, FitText(new Rect(labelCenter - new Vector(labelSize.Width / 2, labelSize.Height / 2), labelSize), size), reference);
            }
            axes.Add(Axis(principal ? SectionAxisDesignation.U : SectionAxisDesignation.Y, new(Math.Cos(angle), -Math.Sin(angle))));
            axes.Add(Axis(principal ? SectionAxisDesignation.V : SectionAxisDesignation.Z, new(-Math.Sin(angle), -Math.Cos(angle))));
            layout.Axes = axes;
        }
        Vector RadiusDirection(PreviewDimension dimension)
        {
            Vector direction = Project(dimension.Start) - Project(dimension.End);
            if (geometry.Type == SectionEditorType.RectangularHollow) direction = -direction;
            if (direction.Length == 0) direction = geometry.Type == SectionEditorType.TSection ? new Vector(1, 1) : new Vector(1, -1);
            return direction / direction.Length;
        }
        bool hasFixedWebDimension = geometry.Type is SectionEditorType.ISection or SectionEditorType.USection or SectionEditorType.TSection;
        bool IsFixedWebMeasure(string key) => hasFixedWebDimension && key == "tw";
        bool CaptionCoversMaterial(Rect text)
        {
            if (!bounds.Intersects(text)) return false;
            if (geometry.Type is not (SectionEditorType.ISection or SectionEditorType.USection or SectionEditorType.TSection or SectionEditorType.Angle)) return true;
            bool angle = geometry.Type == SectionEditorType.Angle;
            bool upperFlange = !angle, lowerFlange = geometry.Type != SectionEditorType.TSection;
            double flange = geometry.Dimensions[angle ? "t" : "tf"].Value * scale;
            double webRight = angle ? bounds.Left + flange : Project(geometry.Dimensions["tw"].End).X;
            double upper = bounds.Top + (upperFlange ? flange : 0), lower = bounds.Bottom - (lowerFlange ? flange : 0);
            if (text.Top < upper || text.Bottom > lower || text.Left <= webRight) return true;
            double radius = geometry.Dimensions["r"].Value * scale;
            if (radius <= 0 || text.Left >= webRight + radius) return false;
            // Concave fillets add material outside their quarter circles.
            double x = text.Left - webRight - radius;
            double topY = text.Top - upper - radius, bottomY = text.Bottom - lower + radius;
            return (upperFlange && topY < 0 && x * x + topY * topY > radius * radius)
                || (lowerFlange && bottomY > 0 && x * x + bottomY * bottomY > radius * radius);
        }
        IEnumerable<PreviewDrawingDimension> Candidates(PreviewDimension dimension)
        {
            Point start = Project(dimension.Start), end = Project(dimension.End);
            if (dimension.Key == "r")
            {
                Vector opening = RadiusDirection(dimension);
                // Prefer a short technical leader attached to the actual arc point.
                // Alternatives remain straight and geometry-relative when labels collide.
                double[] angles = [RadiusLeaderAngleDegrees, 45, 20, 55, 10, 65, 5, 75, 2];
                double[] lengths = [RadiusLeaderLength, 34, 36, 40, 48, 64, 80, 96, 112, 144, 176, 208, 240, 280, 320];
                // The y axis of a T section lies close to the radius: there a short leader matters more than its angle.
                var leaders = widthAbove
                    ? new[] { angles.Where(a => a is >= 20 and <= 65), angles.Where(a => a is < 20 or > 65) }
                        .SelectMany(group => lengths.SelectMany(length => group.Select(angle => (angle, length))))
                    : angles.SelectMany(angle => lengths.Select(length => (angle, length)));
                foreach (var (angle, length) in leaders)
                {
                    double radians = angle * Math.PI / 180;
                    var direction = new Vector(Math.Cos(radians), Math.Sign(opening.Y) * Math.Sin(radians));
                    var leaderEnd = end + direction * length;
                    var caption = new Rect(new Point(leaderEnd.X + 4, leaderEnd.Y - textSizes["r"].Height / 2), textSizes["r"]);
                    if (!new Rect(size).Contains(caption) || direction.X * opening.X + direction.Y * opening.Y <= 0) continue;
                    yield return new("r", labels["r"], caption, [new(end, leaderEnd)], [new(end, direction)]);
                }
                yield break;
            }
            bool vertical = dimension.Start.X == dimension.End.X;
            bool leftFlange = compact && dimension.Key == "tf" && hasFixedWebDimension;
            if (leftFlange)
            {
                // Project the same flange surfaces onto the left silhouette.
                start = new(bounds.Left, start.Y); end = new(bounds.Left, end.Y);
            }
            // A web continues through the profile: moving its measure a fixed distance
            // can still put the filled arrows on material. Include positions beyond
            // the actual profile envelope, independently of its aspect ratio.
            var horizontalOffsets = IsFixedWebMeasure(dimension.Key)
                ? new[] { bounds.Bottom - bounds.Height * (geometry.Type == SectionEditorType.TSection ? TWebHeightFraction : WebHeightFraction) - start.Y }
                : new[] { -24d, 24d, -40d, 40d, -56d, 56d, -72d, 72d, -88d, 88d, -104d, 104d }
                    .Concat(new[] { 12d, 20d, 36d, 52d, 68d }.SelectMany(gap => new[] { bounds.Bottom + gap - start.Y, bounds.Top - gap - start.Y }));
            var verticalOffsets = hasFixedWebDimension || compact
                ? new[] { 32d, 36d, 38d, 46d, 60d, 6d, 10d, 14d, 18d, 22d, 26d,
                    size.Width - bounds.Right - PreviewDrawingArrow.HalfWidth - 4 }
                : new[] { 32d, 36d, 38d, 46d, 60d };
            if (leftFlange)
            {
                verticalOffsets = [CompactMetrics.FlangeOffset];
            }
            foreach (double offset in vertical ? verticalOffsets : horizontalOffsets)
            {
                double measureX = leftFlange ? bounds.Left - offset : bounds.Right + offset;
                Point a = vertical ? new(measureX, start.Y) : start + new Vector(0, offset);
                Point b = vertical ? new(measureX, end.Y) : end + new Vector(0, offset);
                var lines = new List<PreviewDrawingLine>(); var arrows = new List<PreviewDrawingArrow>();
                if (vertical)
                {
                    double side = leftFlange ? -1 : 1;
                    double contourGap = leftFlange ? CompactMetrics.Clearance : 4;
                    lines.Add(new(start + new Vector(side * contourGap, 0), a + new Vector(side * 5, 0)));
                    lines.Add(new(end + new Vector(side * contourGap, 0), b + new Vector(side * 5, 0)));
                }
                else
                {
                    var separation = new Vector(0, Math.Sign(offset) * 4);
                    lines.Add(new(start + separation, a + separation)); lines.Add(new(end + separation, b + separation));
                }
                AddDimension(a, b, lines, arrows);
                if (leftFlange)
                {
                    var textSize = textSizes[dimension.Key];
                    var rotatedSize = new Size(textSize.Height, textSize.Width);
                    // Keep the actual flange endpoints and outside arrows; extend the
                    // measure beside the full rotated caption rather than its short thickness.
                    double outerCenter = Math.Max(CompactMetrics.ViewportInset + rotatedSize.Height / 2,
                        Math.Min(a.Y, b.Y) - CompactMetrics.FlangeExtension - rotatedSize.Height / 2);
                    double axisY = layout.Axes.Single(axis => axis.Axis == SectionAxisDesignation.Y).Start.Y;
                    IEnumerable<double> captionCenters = new[] { outerCenter,
                        axisY - CompactMetrics.Clearance - rotatedSize.Height / 2,
                        bounds.Top + CompactMetrics.Clearance + rotatedSize.Height / 2,
                        CompactMetrics.ViewportInset + rotatedSize.Height / 2 };
                    if (widthAbove)
                    {
                        // Between the extension lines of the height, directly below the flange arrow; above the flange only without room there.
                        double arrowEnd = Math.Max(a.Y, b.Y) + PreviewDrawingArrow.Length, half = rotatedSize.Height / 2;
                        double lowest = bounds.Bottom - CompactMetrics.Clearance - half, inside = Math.Min(arrowEnd + CompactMetrics.Clearance + half, lowest);
                        if (inside - half >= arrowEnd + .5) captionCenters = captionCenters.Prepend(inside);
                        // A long caption may begin beside the arrow rather than be left out.
                        captionCenters = captionCenters.Append(lowest);
                    }
                    foreach (double centerY in captionCenters)
                    {
                        var caption = new Rect(new Point(a.X - CompactMetrics.FlangeCaptionGap - rotatedSize.Width,
                            centerY - rotatedSize.Height / 2), rotatedSize);
                        if (!new Rect(size).Contains(caption)) continue;
                        var extended = lines.ToArray();
                        // The measure line ends before the lower extension line of the height.
                        double captionEnd = caption.Bottom + CompactMetrics.Clearance;
                        if (widthAbove && caption.Bottom < bounds.Bottom) captionEnd = Math.Min(captionEnd, bounds.Bottom - CompactMetrics.Clearance);
                        extended[^1] = new(new(a.X, Math.Min(Math.Min(lines[^1].Start.Y, lines[^1].End.Y), caption.Top - CompactMetrics.Clearance)),
                            new(a.X, Math.Max(Math.Max(lines[^1].Start.Y, lines[^1].End.Y), captionEnd)));
                        if (arrows.Any(arrow => arrow.Bounds.Intersects(caption))
                            || extended.Any(line => IntersectsText(line, caption))) continue;
                        yield return new(dimension.Key, labels[dimension.Key], caption, extended, arrows, true);
                    }
                    continue;
                }
                // Anchor the web caption to its right edge, independently of flange width.
                foreach (double gap in IsFixedWebMeasure(dimension.Key)
                    ? Enumerable.Range((int)WebCaptionGap, Math.Max(1,
                        (int)Math.Floor(size.Width - b.X - textSizes[dimension.Key].Width - 4) - (int)WebCaptionGap + 1))
                        .Select(gap => (double)gap) : new[] { 18d })
                foreach (bool captionOnLeft in vertical && hasFixedWebDimension ? new[] { false, true } : new[] { false })
                foreach (double captionOffset in vertical && hasFixedWebDimension
                    ? new[] { 0d, -textSizes[dimension.Key].Height - 8, textSizes[dimension.Key].Height + 8 } : new[] { 0d })
                {
                    var caption = Caption(dimension.Key, new(vertical
                        ? captionOnLeft ? a.X - gap - textSizes[dimension.Key].Width : a.X + gap
                        : (IsFixedWebMeasure(dimension.Key) ? b.X : bounds.Right) + gap,
                        (a.Y + b.Y - textSizes[dimension.Key].Height) / 2 + captionOffset));
                    if (captionOnLeft ? caption.Right > a.X - 12
                        : caption.Left < (vertical ? a.X + 12 : b.X + PreviewDrawingArrow.Length + 4)) continue;
                    var candidateLines = lines.ToArray();
                    if (!vertical) candidateLines[^1] = candidateLines[^1] with { End = new(caption.Left - 4, a.Y) };
                    yield return new(dimension.Key, labels[dimension.Key], caption, candidateLines, arrows);
                }
            }
        }
        bool ConflictingLines(PreviewDrawingDimension first, PreviewDrawingDimension second)
        {
            // A fixed web measure can intersect the straight radius leader; keep
            // its endpoint extensions protected and check all captions and heads.
            var firstLines = IsFixedWebMeasure(first.Key) && second.Key == "r" ? first.Lines.Take(2) : first.Lines;
            var secondLines = IsFixedWebMeasure(second.Key) && first.Key == "r" ? second.Lines.Take(2) : second.Lines;
            return firstLines.Any(line => secondLines.Any(other => LinesCross(line, other)));
        }
        bool allowLeaderCrossings = false;
        // The centroid of a T section lies near its flange, where the dimensions gather. Its axis names therefore take their
        // places first, y at the tip and z beside the arrow below the width, and the other dimensions keep clear of them.
        PreviewDrawingAxis[]? namedAxes = widthAbove ? layout.Axes.Select(axis => axis with { LabelBounds = AxisName(axis, axis.LabelBounds.Size,
            axis.Axis == SectionAxisDesignation.Z ? BesideArrow : (10, 0)) }).ToArray() : null;
        if (namedAxes is not null && namedAxes.Any(axis => dimensions.Any(d => d.TextBounds.Inflate(2).Intersects(axis.LabelBounds)
            || d.Lines.Any(line => IntersectsText(line, axis.LabelBounds)) || d.Arrows.Any(arrow => arrow.Bounds.Intersects(axis.LabelBounds))))) namedAxes = null;
        bool ObstructsAxis(PreviewDrawingDimension candidate, PreviewDrawingAxis axis)
        {
            Rect name = axis.LabelBounds.Inflate(1);
            return candidate.TextBounds.Intersects(name.Inflate(2)) || candidate.TextBounds.Intersects(axis.ArrowBounds.Inflate(2))
                || IntersectsText(new(axis.Start, axis.End), candidate.TextBounds.Inflate(1))
                || candidate.Lines.Any(line => IntersectsText(line, name)) || candidate.Arrows.Any(a => a.Bounds.Intersects(name))
                || candidate.Key == "r" && IntersectsText(candidate.Lines[0], axis.ArrowBounds.Inflate(1));
        }
        bool Fits(PreviewDrawingDimension candidate)
        {
            if (candidate.Lines.Any(line => IntersectsText(line, candidate.TextBounds))
                || namedAxes is not null && namedAxes.Any(axis => ObstructsAxis(candidate, axis))) return false;
            var text = candidate.TextBounds.Inflate(2);
            // Web and radius captions can use the empty space beside the web.
            if (IsFixedWebMeasure(candidate.Key) || candidate.Key == "r"
                ? CaptionCoversMaterial(text) : bounds.Intersects(text)) return false;
            var viewport = new Rect(size);
            if (compact && (!viewport.Contains(candidate.TextBounds)
                || layout.Axes.Any(axis => axis.ArrowBounds.Inflate(CompactMetrics.Clearance).Intersects(candidate.TextBounds)
                    || IntersectsText(new(axis.Start, axis.End), candidate.TextBounds)))) return false;
            if (candidate.Arrows.Any(arrow => !viewport.Contains(arrow.Bounds))
                || candidate.Lines.Any(line => !viewport.Contains(line.Start) || !viewport.Contains(line.End))) return false;
            var measureLine = candidate.Key == "r" ? candidate.Lines[0] : candidate.Lines[2];
            if (candidate.Key != "r" && !IsFixedWebMeasure(candidate.Key) && (IntersectsText(measureLine, bounds.Inflate(1))
                || candidate.Arrows.Any(arrow => arrow.Bounds.Intersects(bounds.Inflate(1))))) return false;
            // Even subpixel separation from the centroid axis must not move the
            // web away from its prescribed relative height.
            if (!IsFixedWebMeasure(candidate.Key) && layout.Axes.Any(axis => LiesOnAxis(measureLine, axis))) return false;
            return !dimensions.Any(other => text.Intersects(other.TextBounds.Inflate(2))
                || candidate.Lines.Any(line => IntersectsText(line, other.TextBounds))
                || other.Lines.Any(line => IntersectsText(line, candidate.TextBounds))
                || (!allowLeaderCrossings && (candidate.Key == "r" || other.Key == "r") && ConflictingLines(candidate, other))
                || candidate.Arrows.Any(arrow => arrow.Bounds.Intersects(other.TextBounds))
                || other.Arrows.Any(arrow => arrow.Bounds.Intersects(candidate.TextBounds)));
        }
        // Resolve the fixed web and its straight radius line before the flange's
        // flexible outer annotation, so impossible radius positions are tried once.
        var details = geometry.Dimensions.Values.Where(IsDetail).OrderBy(d => hasFixedWebDimension
            ? d.Key switch { "tw" => 0, "r" => 1, _ => 2 } : d.Key == "r" ? 1 : 0).ToArray();
        var candidates = details.Select(d => Candidates(d)
            .DistinctBy(candidate => (candidate.TextBounds, candidate.Lines[0], candidate.Lines[^1])).ToArray()).ToArray();
        var sourceAxes = layout.Axes;
        var axisSizes = sourceAxes.ToDictionary(a => a.Axis, a => measure(TechnicalSymbols.Axis(a.Axis.ToString().ToLowerInvariant())));
        bool preferAxisTip = compact;
        bool PlaceAxisLabels()
        {
            if (namedAxes is not null) { layout.Axes = namedAxes; return true; }
            var placed = new List<PreviewDrawingAxis>();
            bool Next(int index)
            {
                if (index == sourceAxes.Count) { layout.Axes = placed.ToArray(); return true; }
                var axis = sourceAxes[index];
                Size labelSize = axisSizes[axis.Axis];
                var distances = new[] { 10d, 26d, 42d };
                var offsets = new[] { 0d, 20d, -20d, 40d, -40d, 60d, -60d };
                // Prefer another tip gap on the horizontal axis before moving y
                // vertically. Keep the editor's and other axes' candidate order.
                var positions = compact && axis.Axis == SectionAxisDesignation.Y
                    ? offsets.SelectMany(offset => distances.Select(distance => (distance, offset)))
                    : distances.SelectMany(distance => offsets.Select(offset => (distance, offset)));
                if (preferAxisTip && axis.Axis == SectionAxisDesignation.Y) positions = positions.Take(1);
                foreach (var (distance, offset) in positions)
                {
                    var label = AxisName(axis, labelSize, (distance, offset));
                    if (compact && sourceAxes.Any(other => other.ArrowBounds.Inflate(CompactMetrics.Clearance).Intersects(label)
                        || IntersectsText(new(other.Start, other.End), label.Inflate(CompactMetrics.Clearance)))) continue;
                    if (bounds.Intersects(label) || placed.Any(a => a.LabelBounds.Inflate(4).Intersects(label))
                        || dimensions.Any(d => d.TextBounds.Inflate(compact ? CompactMetrics.Clearance : 4).Intersects(label)
                            || d.Lines.Any(line => IntersectsText(line, label))
                            || d.Arrows.Any(arrow => arrow.Bounds.Intersects(label)))) continue;
                    placed.Add(axis with { LabelBounds = label });
                    if (Next(index + 1)) return true;
                    placed.RemoveAt(placed.Count - 1);
                }
                return false;
            }
            return Next(0);
        }
        PreviewDrawingDimension[][] usable = [];
        bool Search()
        {
            // What collides with the fixed dimensions never fits. Sorting it out once keeps the search short.
            usable = candidates.Select(group => group.Where(Fits).ToArray()).ToArray();
            return usable.All(group => group.Length > 0) && Place(0);
        }
        bool Place(int index)
        {
            if (index == details.Length) return PlaceAxisLabels();
            foreach (var candidate in usable[index].Where(Fits))
            {
                dimensions.Add(candidate);
                if (Place(index + 1)) return true;
                dimensions.RemoveAt(dimensions.Count - 1);
            }
            return false;
        }
        bool placed = Search();
        if (!placed && namedAxes is not null)
        {
            // Without room for every dimension the names give way as for the other forms.
            namedAxes = null;
            placed = Search();
        }
        if (!placed && preferAxisTip)
        {
            // Try the existing dimension alternatives before moving y away
            // from its tip; relax that preference only if none of them fit.
            preferAxisTip = false;
            placed = Search();
        }
        if (!placed)
        {
            // In extreme aspect ratios a leader may have to cross another thin line.
            // Keep text and arrow heads clear instead of falling back to overlapping labels.
            allowLeaderCrossings = true;
            placed = Search();
        }
        if (!placed)
        {
            // Keep the direct topology even in viewports too small to fit every annotation.
            foreach (var group in candidates) if (group.Length > 0) dimensions.Add(group[0]);
            PlaceAxisLabels();
        }
        layout.Dimensions = dimensions;
        if (bothAxisPairs && (geometry.Type == SectionEditorType.Angle || geometry.IsContour) && geometry.PrincipalAngle is { } alpha && geometry.Centroid is { } centroidPoint)
            layout.AddPrincipalAnnotations(Project(centroidPoint), alpha, bounds, size, measure);
        return layout;
    }

    /// <summary>
    /// Principal axes u and v (dashed) and the angle arc from +y to +u. The angle is the signed one of the properties: the arc
    /// turns the same way and ends on the drawn +u axis. Captions avoid the existing dimension texts and axis labels.
    /// </summary>
    private void AddPrincipalAnnotations(Point center, double alpha, Rect bounds, Size size, Func<TechnicalText, Size> measure)
    {
        var uDirection = new Vector(Math.Cos(alpha), -Math.Sin(alpha));
        var vDirection = new Vector(-Math.Sin(alpha), -Math.Cos(alpha));
        var occupied = new List<Rect>(Dimensions.Select(d => d.TextBounds.Inflate(2)));
        occupied.AddRange(Axes.Select(a => a.LabelBounds.Inflate(2)));
        Rect? Place(Point anchor, Vector direction, Size label, double[] distances, double[] offsets, bool required = true)
        {
            var normal = new Vector(-direction.Y, direction.X);
            Rect first = default;
            foreach (var distance in distances)
            foreach (var offset in offsets)
            {
                var c = anchor + direction * distance + normal * offset;
                var rect = FitText(new Rect(c - new Vector(label.Width / 2, label.Height / 2), label), size);
                if (first == default) first = rect;
                if (!occupied.Any(o => o.Intersects(rect)) && !Dimensions.Any(d => d.Lines.Any(line => IntersectsText(line, rect.Inflate(2)))
                    || d.Arrows.Any(arrow => arrow.Bounds.Intersects(rect))))
                { occupied.Add(rect.Inflate(2)); return rect; }
            }
            if (!required) return null;
            occupied.Add(first.Inflate(2));
            return first;
        }
        double Edge(Vector ray)
        {
            double horizontal = Math.Abs(ray.X) < 1e-12 ? double.PositiveInfinity : ((ray.X > 0 ? bounds.Right : bounds.Left) - center.X) / ray.X;
            double vertical = Math.Abs(ray.Y) < 1e-12 ? double.PositiveInfinity : ((ray.Y > 0 ? bounds.Bottom : bounds.Top) - center.Y) / ray.Y;
            return Math.Min(horizontal, vertical);
        }
        var axes = new List<PreviewDrawingAxis>();
        foreach (var (designation, direction) in new[] { (SectionAxisDesignation.U, uDirection), (SectionAxisDesignation.V, vDirection) })
        {
            Point start = center - direction * (Edge(-direction) + AxisStartOverhang);
            Point end = center + direction * (Edge(direction) + AxisEndOverhang);
            var text = TechnicalSymbols.Axis(designation.ToString().ToLowerInvariant());
            // The caption belongs to the positive end unless that end is crowded: the height dimension sits at the left, so an axis
            // pointing left carries its caption at the free negative end (lower right), as in the reference.
            var size2 = measure(text);
            var ends = direction.X < -.3 ? new[] { (start, -direction), (end, direction) } : new[] { (end, direction), (start, -direction) };
            var label = Place(ends[0].Item1, ends[0].Item2, size2, [10, 22], [0, 14, -14], required: false)
                ?? Place(ends[1].Item1, ends[1].Item2, size2, [10, 22], [0, 14, -14], required: false)
                ?? Place(end, direction, size2, [10, 22, 34], [0, 14, -14]);
            axes.Add(new PreviewDrawingAxis(designation, start, end, label!.Value) { IsPrincipal = true });
        }
        PrincipalAxes = axes;
        double radius = Math.Clamp(Math.Min(bounds.Width, bounds.Height) * .5, 22, 34);
        var alphaText = new TechnicalText(new TechnicalRun("α", Role: TechnicalRole.Variable));
        var middle = new Vector(Math.Cos(alpha / 2), -Math.Sin(alpha / 2));
        var captionRect = Place(center, middle, measure(alphaText), [radius + 9, radius + 16, radius + 24], [0, 8, -8])!.Value;
        AngleArc = new(center, radius, center + new Vector(radius, 0), center + uDirection * radius, alpha > 0, captionRect);
    }
    private static bool IsDetail(PreviewDimension dimension) => dimension.Key is "t" or "tw" or "tf" or "r";
    private static Rect FitText(Rect rect, Size viewport) => new(new Point(
        Math.Clamp(rect.Left, 4, Math.Max(4, viewport.Width - rect.Width - 4)),
        Math.Clamp(rect.Top, 4, Math.Max(4, viewport.Height - rect.Height - 4))), rect.Size);

    private static bool IntersectsText(PreviewDrawingLine line, Rect rect)
    {
        double low = 0, high = 1;
        Vector delta = line.End - line.Start;
        bool Clip(double direction, double distance)
        {
            if (Math.Abs(direction) < 1e-12) return distance >= 0;
            double fraction = distance / direction;
            if (direction < 0) low = Math.Max(low, fraction); else high = Math.Min(high, fraction);
            return low <= high;
        }
        return Clip(-delta.X, line.Start.X - rect.Left) && Clip(delta.X, rect.Right - line.Start.X)
            && Clip(-delta.Y, line.Start.Y - rect.Top) && Clip(delta.Y, rect.Bottom - line.Start.Y) && high > low;
    }

    private static bool LinesCross(PreviewDrawingLine first, PreviewDrawingLine second)
    {
        Vector a = first.End - first.Start, b = second.End - second.Start, gap = second.Start - first.Start;
        double Cross(Vector p, Vector q) => p.X * q.Y - p.Y * q.X;
        double determinant = Cross(a, b);
        if (Math.Abs(determinant) < 1e-10) return false;
        double t = Cross(gap, b) / determinant, u = Cross(gap, a) / determinant;
        return t > 1e-8 && t < 1 - 1e-8 && u > 1e-8 && u < 1 - 1e-8;
    }

    private static bool LiesOnAxis(PreviewDrawingLine line, PreviewDrawingAxis axis)
    {
        Vector ray = axis.End - axis.Start, direction = line.End - line.Start;
        if (ray.Length == 0 || direction.Length == 0) return false;
        double length = ray.Length; ray /= length; direction /= direction.Length;
        double Cross(Vector a, Vector b) => a.X * b.Y - a.Y * b.X;
        if (Math.Abs(Cross(ray, direction)) > .01) return false;
        Vector start = line.Start - axis.Start, end = line.End - axis.Start;
        double projectionStart = start.X * ray.X + start.Y * ray.Y, projectionEnd = end.X * ray.X + end.Y * ray.Y;
        return Math.Max(projectionStart, projectionEnd) >= 0 && Math.Min(projectionStart, projectionEnd) <= length
            && Math.Min(Math.Abs(Cross(start, ray)), Math.Abs(Cross(end, ray))) < 6;
    }

    private static void AddDimension(Point start, Point end, List<PreviewDrawingLine> lines, List<PreviewDrawingArrow> arrows)
    {
        Vector direction = end - start;
        double length = direction.Length;
        if (length <= 0) return;
        direction /= length;
        bool outside = length < 2 * PreviewDrawingArrow.Length + 8;
        double extension = PreviewDrawingArrow.Length + 3;
        lines.Add(new(outside ? start - direction * extension : start, outside ? end + direction * extension : end));
        arrows.Add(new(start, outside ? -direction : direction));
        arrows.Add(new(end, outside ? direction : -direction));
    }
}
