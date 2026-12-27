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
    /// The distance of the width dimension line from the profile. The width lies below the profile, for a T section above its flange:
    /// from below, its extension lines would run along the whole web and take the room of the other dimensions.
    /// </summary>
    public const double WidthLineOffset = 28;
    public const double WebHeightFraction = .70, TWebHeightFraction = .25;
    public const double RadiusLeaderAngleDegrees = 35, RadiusLeaderLength = 32;
    private const double SideMargin = 48, ViewportInset = 4, Clearance = 2, ExtensionOverrun = 5;
    /// <summary>The room above the profile for the arrow and the name of its vertical axis.</summary>
    private const double AxisNameRoom = 42;
    /// <summary>The gaps between a dimension line and the caption above it; the larger ones clear the ends of the extension lines.</summary>
    private const double CaptionGap = 3, HeightCaptionGap = 6, WidthCaptionGap = 6;
    /// <summary>The lines of thicknesses that stand between the profile and its height or width.</summary>
    private const double ThicknessOffset = 22, AngleThicknessOffset = 30, WebLineOffset = 26, WallLineOffset = 14;
    private const double TubeLineOffset = 16, TubeCaptionGap = 18;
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

    /// <summary>
    /// The one dimensioned drawing of the application and the report. Height and flange or leg thickness stand beside each other on
    /// the left, the width below with the web or wall thickness between it and the profile: the smaller dimension lies inside, and
    /// every caption stands above its line. The space inside the profile is left to the radius and the axes.
    /// </summary>
    public static SectionPreviewDrawingLayout Create(SectionPreviewGeometry geometry, Size size, UnitDefinition unit, Func<TechnicalText, Size> measure,
        ResultPresentationOptions? presentation = null, bool orientationPreview = false, bool alignOrientationTopLeft = false,
        bool bothAxisPairs = false)
    {
        presentation ??= ResultPresentationOptions.Default;
        TechnicalText Label(PreviewDimension dimension) => (dimension.Key is "d" or "D" ? TechnicalSymbols.Diameter : TechnicalSymbols.SectionInput(dimension.Key))
            + (dimension.IsMeasured ? QuantityFormatter.FormatResultEquation("", dimension.Value, QuantityKind.SectionDimension, unit, presentation)
                : dimension.IsConfirmed || dimension.IsPending ? QuantityFormatter.FormatInputEquation("", dimension.Value, unit, presentation) : "");
        var labels = geometry.Dimensions.Values.ToDictionary(d => d.Key, Label);
        var textSizes = labels.ToDictionary(p => p.Key, p => measure(p.Value));
        bool Has(string key) => geometry.Dimensions.ContainsKey(key);
        bool angleSection = geometry.Type == SectionEditorType.Angle && Has("t");
        bool webInside = geometry.Type is SectionEditorType.ISection or SectionEditorType.TSection && Has("tw");
        bool webBelow = geometry.Type == SectionEditorType.USection && Has("tw");
        bool wallBelow = geometry.Type == SectionEditorType.RectangularHollow && Has("t");
        bool widthAbove = geometry.Type == SectionEditorType.TSection && Has("b");
        string? leftThickness = angleSection ? "t" : Has("tf") ? "tf" : null;
        // The second axis pair of an angle or a contour needs room for the name of v between the profile and the first line beside it.
        double thicknessOffset = angleSection ? AngleThicknessOffset : ThicknessOffset;
        double heightOffset = leftThickness is not null ? thicknessOffset + textSizes["h"].Height + CaptionGap + 2 * Clearance
            : bothAxisPairs && geometry.IsContour && geometry.PrincipalAngle is not null ? AngleThicknessOffset + Clearance : ThicknessOffset;
        double widthOffset = WidthLineOffset + (webBelow ? 23 : wallBelow ? 12 : 0);

        double scale, profileLeft, profileTop;
        if (orientationPreview)
        {
            double left = 38, right = 38;
            const double top = 40, bottom = 32;
            if (alignOrientationTopLeft)
            {
                // Reserve room for the negative axis stub and its stroke at the two canvas edges.
                right += left - (AxisStartOverhang + 2);
                left = AxisStartOverhang + 2;
            }
            double width = Math.Max(1, size.Width - left - right), height = Math.Max(1, size.Height - top - bottom);
            scale = LargestScale(width, height);
            profileLeft = alignOrientationTopLeft ? left : left + (width - geometry.Width * scale) / 2;
            profileTop = alignOrientationTopLeft ? top : top + (height - geometry.Height * scale) / 2;
        }
        else
        {
            double top = widthAbove ? WidthLineOffset + WidthCaptionGap + textSizes["b"].Height + ViewportInset : AxisNameRoom;
            double bottom = widthAbove ? 12 : widthOffset + ExtensionOverrun + ViewportInset;
            double left = Has("h") ? heightOffset + textSizes["h"].Height + HeightCaptionGap + ViewportInset : SideMargin;
            double height = Math.Max(1, size.Height - top - bottom);
            // A wide profile gives up a little of its size to stand in the middle, but not as much as the narrow report sketch would take.
            double available = Math.Max(1, size.Width - left - SideMargin), centered = size.Width - 2 * Math.Max(left, SideMargin);
            scale = LargestScale(centered >= .85 * available ? centered : available, height);
            // The captions on the right depend on the width of the drawn profile, and this in turn on their room.
            for (int step = 0; step < 50 && geometry.Width * scale > size.Width - left - RoomOnTheRight() + 1e-12; step++)
                scale = Math.Max(1, size.Width - left - RoomOnTheRight()) / geometry.Width;
            // Otherwise it leaves the middle only where a caption beside it needs the room.
            double width = geometry.Width * scale;
            profileLeft = Math.Max(left, Math.Min((size.Width - width) / 2, size.Width - RoomOnTheRight() - width));
            profileTop = top + (height - geometry.Height * scale) / 2;
        }
        // Match the reference's generous drawing space without enlarging the physical profile indefinitely.
        double LargestScale(double width, double height) => Math.Min(Math.Min(width / geometry.Width, height / geometry.Height),
            310 / Math.Max(geometry.Width, geometry.Height));
        double RoomOnTheRight()
        {
            double width = geometry.Width * scale, room = SideMargin;
            void Reserve(double gap, string key) => room = Math.Max(room, gap + textSizes[key].Width + ViewportInset);
            const double besideArrow = PreviewDrawingArrow.Length + Clearance;
            if (!widthAbove)
                foreach (string key in new[] { "b", "d", "D" }.Where(Has))
                    if (!FitsBetween(key, width)) Reserve(ArrowsStandOutside(width) ? besideArrow : ExtensionOverrun, key);
            if (webBelow && geometry.Dimensions["tw"].Value * scale + besideArrow + textSizes["tw"].Width + ViewportInset > width) Reserve(ExtensionOverrun, "tw");
            if (webInside) Reserve(WebCaptionGap - (width - geometry.Dimensions["tw"].Value * scale) / 2, "tw");
            if (wallBelow) { Reserve(besideArrow, "t"); Reserve(RadiusLeaderLength, "r"); }
            if (geometry.Type == SectionEditorType.CircularHollow) Reserve(TubeCaptionGap, "t");
            return room;
        }
        bool FitsBetween(string key, double length) => textSizes[key].Width + 2 * Clearance <= length;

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
        // Without room between the extension lines the caption stands beside the profile, above the extended line.
        Rect CaptionAbove(string key, Point a, Point b, List<PreviewDrawingLine> lines, bool centered)
        {
            var text = textSizes[key];
            double y = a.Y - CaptionGap - text.Height, besideArrow = b.X + PreviewDrawingArrow.Length + Clearance;
            if (centered && FitsBetween(key, b.X - a.X)) return new(new Point((a.X + b.X - text.Width) / 2, y), text);
            double x = besideArrow;
            if (centered || besideArrow + text.Width + ViewportInset > bounds.Right)
                x = Math.Max(bounds.Right + ExtensionOverrun, centered && !ArrowsStandOutside(b.X - a.X) ? 0 : besideArrow);
            lines[^1] = lines[^1] with { End = new(x + text.Width, a.Y) };
            return new(new Point(x, y), text);
        }
        foreach (var dimension in geometry.Dimensions.Values.Where(d => !IsDetail(d)))
        {
            Point start = Project(dimension.Start), end = Project(dimension.End);
            var text = textSizes[dimension.Key];
            bool vertical = dimension.Key == "h";
            if (vertical && widthAbove) start = new(Project(geometry.Dimensions["tw"].Start).X, start.Y);
            if (!vertical && widthAbove) { start = bounds.TopLeft; end = bounds.TopRight; }
            double measureY = widthAbove ? bounds.Top - WidthLineOffset : bounds.Bottom + widthOffset;
            Point a = vertical ? new(bounds.Left - heightOffset, start.Y) : new(start.X, measureY);
            Point b = vertical ? new(bounds.Left - heightOffset, end.Y) : new(end.X, measureY);
            var normal = vertical ? new Vector(-ExtensionOverrun, 0) : new Vector(0, widthAbove ? -ExtensionOverrun : ExtensionOverrun);
            var lines = new List<PreviewDrawingLine> { new(start + normal, a + normal), new(end + normal, b + normal) };
            var arrows = new List<PreviewDrawingArrow>();
            AddDimension(a, b, lines, arrows);
            Rect caption = vertical
                ? FitText(new Rect(a.X - text.Height - HeightCaptionGap, (a.Y + b.Y - text.Width) / 2, text.Height, text.Width), size)
                : widthAbove ? FitText(new Rect(new Point((a.X + b.X - text.Width) / 2, a.Y - WidthCaptionGap - text.Height), text), size)
                : CaptionAbove(dimension.Key, a, b, lines, centered: true);
            dimensions.Add(new(dimension.Key, labels[dimension.Key], caption, lines, arrows, vertical));
        }
        {
            // Incomplete drawings use the envelope's center as a drawing reference,
            // never as a calculated centroid or principal-axis result.
            bool reference = geometry.Centroid is null;
            Point center = geometry.Centroid is { } centroid ? Project(centroid) : bounds.Center;
            bool principal = !bothAxisPairs && !reference && geometry.Type == SectionEditorType.Angle && geometry.PrincipalAngle is not null;
            double angle = principal ? geometry.PrincipalAngle!.Value : 0;
            PreviewDrawingAxis Axis(SectionAxisDesignation axis, Vector direction)
            {
                var line = AxisLine(center, direction, bounds);
                Size labelSize = measure(TechnicalSymbols.Axis(axis.ToString().ToLowerInvariant()));
                Point labelCenter = line.End + direction * 10;
                return new(axis, line.Start, line.End, FitText(new Rect(labelCenter - new Vector(labelSize.Width / 2, labelSize.Height / 2), labelSize), size), reference);
            }
            layout.Axes =
            [
                Axis(principal ? SectionAxisDesignation.U : SectionAxisDesignation.Y, new(Math.Cos(angle), -Math.Sin(angle))),
                Axis(principal ? SectionAxisDesignation.V : SectionAxisDesignation.Z, new(-Math.Sin(angle), -Math.Cos(angle)))
            ];
        }
        // The second axis pair is drawn last, but the radius caption keeps clear of it.
        var principalAxes = bothAxisPairs && (geometry.Type == SectionEditorType.Angle || geometry.IsContour)
            && geometry.PrincipalAngle is { } alpha && geometry.Centroid is { } principalCenter
            ? new PrincipalAxisPair(Project(principalCenter), alpha, bounds, measure(AngleSymbol)) : null;

        Vector RadiusDirection(PreviewDimension dimension)
        {
            Vector direction = Project(dimension.Start) - Project(dimension.End);
            if (geometry.Type == SectionEditorType.RectangularHollow) direction = -direction;
            if (direction.Length == 0) direction = geometry.Type == SectionEditorType.TSection ? new Vector(1, 1) : new Vector(1, -1);
            return direction / direction.Length;
        }
        bool IsWebInside(string key) => webInside && key == "tw";
        bool CaptionCoversMaterial(Rect text)
        {
            if (!bounds.Intersects(text)) return false;
            if (geometry.Type is not (SectionEditorType.ISection or SectionEditorType.USection or SectionEditorType.TSection or SectionEditorType.Angle)) return true;
            bool upperFlange = !angleSection, lowerFlange = geometry.Type != SectionEditorType.TSection;
            double flange = geometry.Dimensions[angleSection ? "t" : "tf"].Value * scale;
            double webRight = angleSection ? bounds.Left + flange : Project(geometry.Dimensions["tw"].End).X;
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
        // In the inner corner of an angle section and of a channel the radius shares its room with the axes.
        PreviewDrawingLine[] cornerLines = geometry.Type is SectionEditorType.Angle or SectionEditorType.USection
            ? [.. layout.Axes.Select(axis => new PreviewDrawingLine(axis.Start, axis.End)), .. principalAxes?.Lines ?? []] : [];
        IEnumerable<(double Angle, double Length)> RadiusLeaders(Point tip)
        {
            if (cornerLines.Length > 0)
            {
                // The shortest leader that crosses the fewest of these lines. A steep one runs along the web.
                double Cost((double Angle, double Length) leader)
                {
                    double radians = leader.Angle * Math.PI / 180;
                    var line = new PreviewDrawingLine(tip, tip + new Vector(Math.Cos(radians), -Math.Sin(radians)) * leader.Length);
                    return leader.Length + 25 * cornerLines.Count(other => LinesCross(other, line))
                        + .4 * Math.Abs(leader.Angle - RadiusLeaderAngleDegrees) + (leader.Angle > 50 ? 200 : 0);
                }
                return Enumerable.Range(1, 42).SelectMany(step => Enumerable.Range(0, 60).Select(i => (Angle: step * 2d, Length: 24d + 3 * i))).OrderBy(Cost);
            }
            // Prefer a short technical leader attached to the actual arc point.
            // Alternatives remain straight and geometry-relative when labels collide.
            double[] angles = [RadiusLeaderAngleDegrees, 45, 20, 55, 10, 65, 5, 75, 2];
            double[] lengths = [RadiusLeaderLength, 34, 36, 40, 48, 64, 80, 96, 112, 144, 176, 208, 240, 280, 320];
            // The y axis of a T section lies close to the radius: there a short leader matters more than its angle.
            return widthAbove
                ? new[] { angles.Where(a => a is >= 20 and <= 65), angles.Where(a => a is < 20 or > 65) }
                    .SelectMany(group => lengths.SelectMany(length => group.Select(angle => (angle, length))))
                : angles.SelectMany(angle => lengths.Select(length => (angle, length)));
        }
        IEnumerable<PreviewDrawingDimension> RadiusCandidates(PreviewDimension dimension)
        {
            Point tip = Project(dimension.End);
            Vector opening = RadiusDirection(dimension);
            foreach (var (angle, length) in RadiusLeaders(tip))
            {
                double radians = angle * Math.PI / 180;
                var direction = new Vector(Math.Cos(radians), Math.Sign(opening.Y) * Math.Sin(radians));
                var leaderEnd = tip + direction * length;
                var caption = new Rect(new Point(leaderEnd.X + 4, leaderEnd.Y - textSizes["r"].Height / 2), textSizes["r"]);
                if (!new Rect(size).Contains(caption) || direction.X * opening.X + direction.Y * opening.Y <= 0) continue;
                yield return new("r", labels["r"], caption, [new(tip, leaderEnd)], [new(tip, direction)]);
            }
        }
        // Flange or leg thickness beside the left silhouette, between the extension lines of the height.
        IEnumerable<PreviewDrawingDimension> LeftThicknessCandidates(PreviewDimension dimension)
        {
            Point start = new(bounds.Left, Project(dimension.Start).Y), end = new(bounds.Left, Project(dimension.End).Y);
            Point a = start - new Vector(thicknessOffset, 0), b = end - new Vector(thicknessOffset, 0);
            var lines = new List<PreviewDrawingLine>
            {
                new(start - new Vector(Clearance, 0), a - new Vector(ExtensionOverrun, 0)),
                new(end - new Vector(Clearance, 0), b - new Vector(ExtensionOverrun, 0))
            };
            var arrows = new List<PreviewDrawingArrow>();
            AddDimension(a, b, lines, arrows);
            var text = new Size(textSizes[dimension.Key].Height, textSizes[dimension.Key].Width);
            double half = text.Height / 2, upper = Math.Min(a.Y, b.Y), lower = Math.Max(a.Y, b.Y);
            double aboveArrow = Math.Max(ViewportInset + half, upper - PreviewDrawingArrow.Length - Clearance - half);
            // Keep the actual flange endpoints and outside arrows; extend the
            // measure beside the full rotated caption rather than its short thickness.
            var centers = new List<double> { aboveArrow, bounds.Top + Clearance + half, (bounds.Top + upper) / 2, ViewportInset + half };
            if (widthAbove)
            {
                // The flange lies on top: directly below its arrow; above the flange only without room there.
                double belowArrow = lower + PreviewDrawingArrow.Length, lowest = bounds.Bottom - Clearance - half;
                double inside = Math.Min(belowArrow + Clearance + half, lowest);
                centers = [aboveArrow, ViewportInset + half];
                if (inside - half >= belowArrow + .5) centers.Insert(0, inside);
                // A long caption may begin beside the arrow rather than be left out.
                centers.Add(lowest);
            }
            foreach (double center in centers)
            {
                var caption = new Rect(new Point(a.X - CaptionGap - text.Width, center - half), text);
                if (!new Rect(size).Contains(caption)) continue;
                // The measure line ends before the lower extension line of the height.
                double captionEnd = caption.Bottom + Clearance;
                if (widthAbove && caption.Bottom < bounds.Bottom) captionEnd = Math.Min(captionEnd, bounds.Bottom - Clearance);
                PreviewDrawingLine[] extended = [lines[0], lines[1],
                    new(new(a.X, Math.Min(Math.Min(lines[2].Start.Y, lines[2].End.Y), caption.Top - Clearance)),
                        new(a.X, Math.Max(Math.Max(lines[2].Start.Y, lines[2].End.Y), captionEnd)))];
                if (arrows.Any(arrow => arrow.Bounds.Intersects(caption)) || extended.Any(line => IntersectsText(line, caption))) continue;
                yield return new(dimension.Key, labels[dimension.Key], caption, extended, arrows, true);
            }
        }
        // Web or wall thickness between the profile and its width.
        PreviewDrawingDimension ThicknessBelow(PreviewDimension dimension, double offset)
        {
            double y = bounds.Bottom + offset;
            Point a = new(Project(dimension.Start).X, y), b = new(Project(dimension.End).X, y);
            var overrun = new Vector(0, ExtensionOverrun);
            var lines = new List<PreviewDrawingLine> { new(new Point(a.X, bounds.Bottom) + overrun, a + overrun), new(new Point(b.X, bounds.Bottom) + overrun, b + overrun) };
            var arrows = new List<PreviewDrawingArrow>();
            AddDimension(a, b, lines, arrows);
            return new(dimension.Key, labels[dimension.Key], CaptionAbove(dimension.Key, a, b, lines, centered: false), lines, arrows);
        }
        // The web of I and T sections at a prescribed relative height, the wall of a tube above it: the caption stands at the end of the line.
        IEnumerable<PreviewDrawingDimension> ThicknessAcrossCandidates(PreviewDimension dimension)
        {
            Point start = Project(dimension.Start), end = Project(dimension.End);
            double y = webInside ? bounds.Bottom - bounds.Height * (geometry.Type == SectionEditorType.TSection ? TWebHeightFraction : WebHeightFraction)
                : bounds.Top - TubeLineOffset;
            Point a = new(start.X, y), b = new(end.X, y);
            var separation = new Vector(0, Math.Sign(y - start.Y) * 4);
            var lines = new List<PreviewDrawingLine> { new(start + separation, a + separation), new(end + separation, b + separation) };
            var arrows = new List<PreviewDrawingArrow>();
            AddDimension(a, b, lines, arrows);
            var text = textSizes[dimension.Key];
            double first = webInside ? b.X + WebCaptionGap : bounds.Right + TubeCaptionGap;
            // Anchor the web caption to its right edge, independently of flange width.
            int further = webInside ? Math.Max(0, (int)Math.Floor(size.Width - first - text.Width - ViewportInset)) : 0;
            for (int gap = 0; gap <= further; gap++)
            {
                var caption = FitText(new Rect(new Point(first + gap, y - text.Height / 2), text), size);
                if (caption.Left < b.X + PreviewDrawingArrow.Length + 4) continue;
                yield return new(dimension.Key, labels[dimension.Key], caption, [lines[0], lines[1], lines[2] with { End = new(caption.Left - 4, y) }], arrows);
            }
        }
        IEnumerable<PreviewDrawingDimension> Candidates(PreviewDimension dimension) =>
            dimension.Key == "r" ? RadiusCandidates(dimension)
            : dimension.Key == leftThickness ? LeftThicknessCandidates(dimension)
            : webBelow ? [ThicknessBelow(dimension, WebLineOffset)]
            // Beside a very flat tube the caption gives way to the arrow of y.
            : wallBelow ? new[] { WallLineOffset, 17, 20, 23 }.Select(offset => ThicknessBelow(dimension, offset))
            : ThicknessAcrossCandidates(dimension);

        bool ConflictingLines(PreviewDrawingDimension first, PreviewDrawingDimension second)
        {
            // A fixed web measure can intersect the straight radius leader; keep
            // its endpoint extensions protected and check all captions and heads.
            var firstLines = IsWebInside(first.Key) && second.Key == "r" ? first.Lines.Take(2) : first.Lines;
            var secondLines = IsWebInside(second.Key) && first.Key == "r" ? second.Lines.Take(2) : second.Lines;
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
        bool ObstructsCorner(PreviewDrawingDimension radius)
        {
            var leader = radius.Lines[0];
            return cornerLines.Any(line => IntersectsText(line, radius.TextBounds.Inflate(1.5)))
                || layout.Axes.Any(axis => IntersectsText(leader, axis.ArrowBounds.Inflate(1)))
                || principalAxes?.AngleName is { } name && (name.Inflate(1).Intersects(radius.TextBounds) || IntersectsText(leader, name))
                || geometry.Centroid is { } centroid && IntersectsText(leader, new Rect(Project(centroid) - new Vector(5, 5), new Size(10, 10)));
        }
        bool Fits(PreviewDrawingDimension candidate)
        {
            if (candidate.Lines.Any(line => IntersectsText(line, candidate.TextBounds))
                || namedAxes is not null && namedAxes.Any(axis => ObstructsAxis(candidate, axis))
                || candidate.Key == "r" && cornerLines.Length > 0 && ObstructsCorner(candidate)) return false;
            var text = candidate.TextBounds.Inflate(2);
            // Web and radius captions can use the empty space beside the web.
            if (IsWebInside(candidate.Key) || candidate.Key == "r"
                ? CaptionCoversMaterial(text) : bounds.Intersects(text)) return false;
            var viewport = new Rect(size);
            if (!viewport.Contains(candidate.TextBounds)
                || layout.Axes.Any(axis => axis.ArrowBounds.Inflate(Clearance).Intersects(candidate.TextBounds)
                    || IntersectsText(new(axis.Start, axis.End), candidate.TextBounds))) return false;
            if (candidate.Arrows.Any(arrow => !viewport.Contains(arrow.Bounds))
                || candidate.Lines.Any(line => !viewport.Contains(line.Start) || !viewport.Contains(line.End))) return false;
            // Even subpixel separation from the centroid axis must not move the
            // web away from its prescribed relative height.
            if (candidate.Key == "r" && layout.Axes.Any(axis => LiesOnAxis(candidate.Lines[0], axis))) return false;
            return !dimensions.Any(other => text.Intersects(other.TextBounds.Inflate(2))
                || candidate.Lines.Any(line => IntersectsText(line, other.TextBounds))
                || other.Lines.Any(line => IntersectsText(line, candidate.TextBounds))
                || (!allowLeaderCrossings && (candidate.Key == "r" || other.Key == "r") && ConflictingLines(candidate, other))
                || candidate.Arrows.Any(arrow => arrow.Bounds.Intersects(other.TextBounds))
                || other.Arrows.Any(arrow => arrow.Bounds.Intersects(candidate.TextBounds)));
        }
        // The thicknesses have few places; the radius takes what they leave.
        var details = geometry.Dimensions.Values.Where(IsDetail).OrderBy(d => d.Key == "r").ToArray();
        var candidates = details.Select(d => Candidates(d)
            .DistinctBy(candidate => (candidate.TextBounds, candidate.Lines[0], candidate.Lines[^1])).ToArray()).ToArray();
        var sourceAxes = layout.Axes;
        var axisSizes = sourceAxes.ToDictionary(a => a.Axis, a => measure(TechnicalSymbols.Axis(a.Axis.ToString().ToLowerInvariant())));
        bool preferAxisTip = true;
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
                // Prefer another tip gap on the horizontal axis before moving y vertically.
                var positions = axis.Axis == SectionAxisDesignation.Y
                    ? offsets.SelectMany(offset => distances.Select(distance => (distance, offset)))
                    : distances.SelectMany(distance => offsets.Select(offset => (distance, offset)));
                if (axis.Axis is SectionAxisDesignation.U or SectionAxisDesignation.V) positions = BesideTheEndNext(positions);
                if (preferAxisTip && axis.Axis == SectionAxisDesignation.Y) positions = positions.Take(1);
                foreach (var position in positions)
                {
                    var label = AxisName(axis, labelSize, position);
                    if (sourceAxes.Any(other => other.ArrowBounds.Inflate(Clearance).Intersects(label)
                        || IntersectsText(new(other.Start, other.End), label.Inflate(Clearance)))) continue;
                    if (bounds.Intersects(label) || placed.Any(a => a.LabelBounds.Inflate(4).Intersects(label))
                        || dimensions.Any(d => d.TextBounds.Inflate(Clearance).Intersects(label)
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
        if (!placed)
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
            foreach (var group in candidates) if (group.Length > 0) dimensions.Add(group.FirstOrDefault(Fits) ?? group[0]);
            PlaceAxisLabels();
        }
        layout.Dimensions = dimensions;
        if (principalAxes is not null)
        {
            double leg = angleSection ? geometry.Dimensions["t"].Value * scale : 0;
            Rect[] material = angleSection
                ? [new(bounds.Left, bounds.Top, leg, bounds.Height), new(bounds.Left, bounds.Bottom - leg, bounds.Width, leg)] : [bounds];
            layout.AddPrincipalAnnotations(principalAxes, material, size, measure);
        }
        return layout;
    }

    private static readonly TechnicalText AngleSymbol = new(new TechnicalRun("α", Role: TechnicalRole.Variable));

    /// <summary>First the given place at the end of an axis, then beside this end, only then the places farther away.</summary>
    private static IEnumerable<(double Along, double Across)> BesideTheEndNext(IEnumerable<(double Along, double Across)> places) =>
        places.Take(1).Concat([BesideArrow, (BesideArrow.Along, -BesideArrow.Across)]).Concat(places.Skip(1));

    /// <summary>An axis through the center that leaves the profile's envelope at both ends.</summary>
    private static PreviewDrawingLine AxisLine(Point center, Vector direction, Rect bounds)
    {
        double DistanceToEdge(Vector ray)
        {
            double horizontal = Math.Abs(ray.X) < 1e-12 ? double.PositiveInfinity : ((ray.X > 0 ? bounds.Right : bounds.Left) - center.X) / ray.X;
            double vertical = Math.Abs(ray.Y) < 1e-12 ? double.PositiveInfinity : ((ray.Y > 0 ? bounds.Bottom : bounds.Top) - center.Y) / ray.Y;
            return Math.Min(horizontal, vertical);
        }
        return new(center - direction * (DistanceToEdge(-direction) + AxisStartOverhang), center + direction * (DistanceToEdge(direction) + AxisEndOverhang));
    }

    /// <summary>The lines of the principal axes u and v and of the arc from +y to +u, with the preferred place of its caption.</summary>
    private sealed class PrincipalAxisPair
    {
        internal PrincipalAxisPair(Point center, double alpha, Rect bounds, Size angleName)
        {
            Center = center; Alpha = alpha;
            Radius = Math.Clamp(Math.Min(bounds.Width, bounds.Height) * .5, 22, 34);
            U = AxisLine(center, new(Math.Cos(alpha), -Math.Sin(alpha)), bounds);
            V = AxisLine(center, new(-Math.Sin(alpha), -Math.Cos(alpha)), bounds);
            Point named = center + Middle * (Radius + 9);
            AngleName = new Rect(named - new Vector(angleName.Width / 2, angleName.Height / 2), angleName);
        }
        internal Point Center { get; }
        internal double Alpha { get; }
        internal double Radius { get; }
        internal PreviewDrawingLine U { get; }
        internal PreviewDrawingLine V { get; }
        internal Rect AngleName { get; }
        internal Vector Middle => new(Math.Cos(Alpha / 2), -Math.Sin(Alpha / 2));
        internal Point OnArc(double part) => Center + new Vector(Math.Cos(Alpha * part), -Math.Sin(Alpha * part)) * Radius;
        internal IEnumerable<PreviewDrawingLine> Lines =>
            [U, V, .. Enumerable.Range(0, 6).Select(i => new PreviewDrawingLine(OnArc(i / 6d), OnArc((i + 1) / 6d)))];
    }

    /// <summary>
    /// Principal axes u and v (dashed) and the angle arc from +y to +u. The angle is the signed one of the properties: the arc
    /// turns the same way and ends on the drawn +u axis. Captions avoid the profile, the axes and the existing captions.
    /// </summary>
    private void AddPrincipalAnnotations(PrincipalAxisPair pair, IReadOnlyList<Rect> material, Size size, Func<TechnicalText, Size> measure)
    {
        var occupied = new List<Rect>(Dimensions.Select(d => d.TextBounds.Inflate(2)));
        occupied.AddRange(Axes.Select(a => a.LabelBounds.Inflate(2)));
        Rect? Place(Point anchor, Vector direction, Size label, double[] distances, double[] offsets, bool required = true)
        {
            var normal = new Vector(-direction.Y, direction.X);
            Rect first = default;
            foreach (var (distance, offset) in BesideTheEndNext(distances.SelectMany(distance => offsets.Select(offset => (distance, offset)))))
            {
                var c = anchor + direction * distance + normal * offset;
                var rect = FitText(new Rect(c - new Vector(label.Width / 2, label.Height / 2), label), size);
                if (first == default) first = rect;
                if (!occupied.Any(o => o.Intersects(rect)) && !material.Any(m => m.Inflate(1).Intersects(rect))
                    && !IntersectsText(pair.U, rect) && !IntersectsText(pair.V, rect)
                    && !Axes.Any(a => IntersectsText(new(a.Start, a.End), rect.Inflate(1)) || a.ArrowBounds.Inflate(1).Intersects(rect))
                    && !Dimensions.Any(d => d.Lines.Any(line => IntersectsText(line, rect.Inflate(2))) || d.Arrows.Any(arrow => arrow.Bounds.Intersects(rect))))
                { occupied.Add(rect.Inflate(2)); return rect; }
            }
            if (!required) return null;
            occupied.Add(first.Inflate(2));
            return first;
        }
        var axes = new List<PreviewDrawingAxis>();
        foreach (var (designation, line) in new[] { (SectionAxisDesignation.U, pair.U), (SectionAxisDesignation.V, pair.V) })
        {
            Vector direction = line.End - line.Start; direction /= direction.Length;
            var label = measure(TechnicalSymbols.Axis(designation.ToString().ToLowerInvariant()));
            // The caption belongs to the positive end unless that end is crowded.
            Rect name = Place(line.End, direction, label, [10, 22], [0, 14, -14], required: false)
                ?? Place(line.Start, -direction, label, [10, 22], [0, 14, -14], required: false)
                ?? Place(line.End, direction, label, [10, 22, 34], [0, 14, -14])!.Value;
            axes.Add(new PreviewDrawingAxis(designation, line.Start, line.End, name) { IsPrincipal = true });
        }
        PrincipalAxes = axes;
        // A small angle leaves no room between its axes: then the caption stands above them.
        var caption = Place(pair.Center, pair.Middle, measure(AngleSymbol), [pair.Radius + 9, pair.Radius + 16, pair.Radius + 24], [0, 8, -8, -20, 20])!.Value;
        AngleArc = new(pair.Center, pair.Radius, pair.OnArc(0), pair.OnArc(1), pair.Alpha > 0, caption);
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

    private static bool ArrowsStandOutside(double length) => length < 2 * PreviewDrawingArrow.Length + 8;

    private static void AddDimension(Point start, Point end, List<PreviewDrawingLine> lines, List<PreviewDrawingArrow> arrows)
    {
        Vector direction = end - start;
        double length = direction.Length;
        if (length <= 0) return;
        direction /= length;
        bool outside = ArrowsStandOutside(length);
        double extension = PreviewDrawingArrow.Length + 3;
        lines.Add(new(outside ? start - direction * extension : start, outside ? end + direction * extension : end));
        arrows.Add(new(start, outside ? -direction : direction));
        arrows.Add(new(end, outside ? direction : -direction));
    }
}
