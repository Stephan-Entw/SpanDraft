using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.Persistence;

internal static class SectionWire
{
    internal static SectionV2 Write(ISectionDefinition section) =>
        SectionDefinitionCompatibility.Normalize(section) switch
        {
            RectangleSectionGeometry s => new RectangleSectionV2
            { Width = s.Width.Meters, Height = s.Height.Meters },
            RectangularHollowSectionGeometry s => new RectangularHollowSectionV2
            { Width = s.Width.Meters, Height = s.Height.Meters, WallThickness = s.WallThickness.Meters, OuterRadius = s.OuterRadius.Meters },
            CircleSectionGeometry s => new CircleSectionV2
            { Diameter = s.Diameter.Meters },
            CircularHollowSectionGeometry s => new CircularHollowSectionV2
            { OuterDiameter = s.OuterDiameter.Meters, WallThickness = s.WallThickness.Meters },
            ISectionGeometry s => new ISectionV2
            { Height = s.Height.Meters, Width = s.Width.Meters, WebThickness = s.WebThickness.Meters, FlangeThickness = s.FlangeThickness.Meters, Radius = s.Radius.Meters },
            USectionGeometry s => new USectionV2
            { Height = s.Height.Meters, Width = s.Width.Meters, WebThickness = s.WebThickness.Meters, FlangeThickness = s.FlangeThickness.Meters, Radius = s.Radius.Meters },
            TSectionGeometry s => new TSectionV2
            { Height = s.Height.Meters, Width = s.Width.Meters, WebThickness = s.WebThickness.Meters, FlangeThickness = s.FlangeThickness.Meters, Radius = s.Radius.Meters },
            AngleSectionGeometry s => new AngleSectionV2
            { Width = s.Width.Meters, Height = s.Height.Meters, Thickness = s.Thickness.Meters, InnerRadius = s.InnerRadius.Meters },
            ManualSectionDefinition s => new ManualSectionV2
            {
                Area = s.Area.SquareMeters,
                Axes = s.Axes.Select(a => new ManualAxisV2 { Designation = SectionAxisWire.Write(a.AxisDesignation),
                    SecondMomentOfArea = a.SecondMomentOfArea.MetersToTheFourth,
                    SectionModulus = a.PositiveSectionModulus.CubicMeters }).ToArray()
            },
            ContourSectionDefinition s => WriteContour(s),
            _ => throw new ArgumentException("Unknown section type.", nameof(section))
        };

    internal static ISectionDefinition Read(SectionV2 section, bool allowContour) => section switch
    {
        RectangleSectionV2 s => new RectangleSectionGeometry(L(s.Width, "width"), L(s.Height, "height")),
        RectangularHollowSectionV2 s => new RectangularHollowSectionGeometry(L(s.Width, "width"), L(s.Height, "height"), L(s.WallThickness, "wallThickness"), L(s.OuterRadius, "outerRadius")),
        CircleSectionV2 s => new CircleSectionGeometry(L(s.Diameter, "diameter")),
        CircularHollowSectionV2 s => new CircularHollowSectionGeometry(L(s.OuterDiameter, "outerDiameter"), L(s.WallThickness, "wallThickness")),
        ISectionV2 s => new ISectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        USectionV2 s => new USectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        TSectionV2 s => new TSectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        AngleSectionV2 s => new AngleSectionGeometry(L(s.Width, "width"), L(s.Height, "height"), L(s.Thickness, "thickness"), L(s.InnerRadius, "innerRadius")),
        ManualSectionV2 s => ManualFromDto(s),
        ContourSectionWire s when allowContour => ReadContour(s),
        ContourSectionWire => throw new ArgumentException("Contours are unsupported in this format version.", nameof(section)),
        _ => throw new ArgumentException("Unknown section type.", nameof(section))
    };

    private static ManualSectionDefinition ManualFromDto(ManualSectionV2 section)
    {
        var axes = Required(section.Axes, "axes");
        if (axes.Length is < 1 or > 2) throw new ArgumentException("Manual sections require one or two axes.", nameof(section));
        ManualSectionAxis Map(ManualAxisV2 entry)
        {
            var a = Required(entry, "axis");
            return new(SectionAxisWire.Read(a.Designation),
                SecondMomentOfArea.FromMetersToTheFourth(Number(a.SecondMomentOfArea, "secondMomentOfArea")),
                SectionModulus.FromCubicMeters(Number(a.SectionModulus, "sectionModulus")));
        }
        return new(Area.FromSquareMeters(Number(section.Area, "area")), Map(axes[0]), axes.Length == 2 ? Map(axes[1]) : null);
    }

    private static ContourSectionWire WriteContour(ContourSectionDefinition section) => new()
    {
        OuterContour = WriteLoop(section.Geometry.OuterContour),
        Holes = section.Geometry.Holes.Select(WriteLoop).ToArray(),
        ImportTolerance = section.ImportTolerance?.Meters,
        ImportDeviation = section.ImportDeviation?.Meters
    };

    private static ContourSegmentWire[] WriteLoop(SectionContour contour) => contour.Segments.Select(segment =>
        segment is SectionArc arc
            ? new ContourSegmentWire
            {
                Type = "arc", Start = Point(arc.Start), End = Point(arc.End), Center = Point(arc.Center),
                Radius = arc.Radius.Meters,
                Direction = arc.Direction == ArcDirection.Clockwise ? "clockwise" : "counterclockwise"
            }
            : new ContourSegmentWire { Type = "line", Start = Point(segment.Start), End = Point(segment.End) }).ToArray();

    private static ContourSectionDefinition ReadContour(ContourSectionWire section) => new(
        new SectionGeometry(ReadLoop(Required(section.OuterContour, "outerContour")),
            Required(section.Holes, "holes").Select(hole => ReadLoop(Required(hole, "hole")))),
        section.ImportTolerance is { } tolerance ? L(tolerance, "importTolerance") : null,
        section.ImportDeviation is { } deviation ? L(deviation, "importDeviation") : null);

    private static SectionContour ReadLoop(ContourSegmentWire[] loop) => new(loop.Select(entry =>
    {
        var segment = Required(entry, "segment");
        var start = Point(Required(segment.Start, "start"));
        var end = Point(Required(segment.End, "end"));
        return segment.Type switch
        {
            "line" => (SectionSegment)new SectionLine(start, end),
            "arc" => new SectionArc(Point(Required(segment.Center, "center")), start, end,
                segment.Direction switch
                {
                    "clockwise" => ArcDirection.Clockwise,
                    "counterclockwise" => ArcDirection.Counterclockwise,
                    _ => throw new ArgumentException("Missing or invalid arc direction.")
                }, L(segment.Radius, "radius")),
            _ => throw new ArgumentException("Missing or invalid contour segment type.")
        };
    }));

    private static SectionPointWire Point(SectionPoint point) => new() { Y = point.Y.Meters, Z = point.Z.Meters };
    private static SectionPoint Point(SectionPointWire point) => SectionPoint.FromMeters(Number(point.Y, "y"), Number(point.Z, "z"));

    private static T Required<T>(T? value, string field) where T : class =>
        value ?? throw new ArgumentException("Missing or null field: " + field);
    private static double Number(double? value, string field) => value is { } number && double.IsFinite(number)
        ? number : throw new ArgumentException("Missing or non-finite number: " + field);
    private static Length L(double? value, string field) => Length.FromMeters(Number(value, field));
}

public sealed record ContourSectionWire : SectionV2
{
    public override string Type => "contour";
    public required ContourSegmentWire[] OuterContour { get; init; }
    public required ContourSegmentWire[][] Holes { get; init; }
    public double? ImportTolerance { get; init; }
    public double? ImportDeviation { get; init; }
}

public sealed record ContourSegmentWire
{
    public required string Type { get; init; }
    public required SectionPointWire Start { get; init; }
    public required SectionPointWire End { get; init; }
    public SectionPointWire? Center { get; init; }
    public double? Radius { get; init; }
    public string? Direction { get; init; }
}

public sealed record SectionPointWire
{
    public required double Y { get; init; }
    public required double Z { get; init; }
}
