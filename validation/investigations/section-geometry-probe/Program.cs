using System.Text.Json;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

var input = JsonSerializer.Deserialize<ProbeCase[]>(Console.In.ReadToEnd(), JsonSerializerOptions.Web)!;
var output = input.Select(item =>
{
    var definition = new ContourSectionDefinition(new SectionGeometry(
        Contour(item.Contours[0]), item.Contours.Skip(1).Select(Contour)));
    if (item.Rotation is { } angle)
        definition = definition.Rotated(angle);
    var p = definition.GeometryProperties;
    return new
    {
        item.Name,
        Values = new[]
        {
            p.Area.SquareMeters, p.Centroid.Y.Meters, p.Centroid.Z.Meters,
            p.Iy.MetersToTheFourth, p.Iz.MetersToTheFourth, p.Iyz.MetersToTheFourth,
            p.I1.MetersToTheFourth, p.I2.MetersToTheFourth, p.PrincipalAxisAngleRadians,
            p.Axis1PositiveDistance.Meters, p.Axis1NegativeDistance.Meters,
            p.Axis2PositiveDistance.Meters, p.Axis2NegativeDistance.Meters,
            p.W1Positive.CubicMeters, p.W1Negative.CubicMeters, p.W2Positive.CubicMeters, p.W2Negative.CubicMeters
        },
        Axes = definition.Axes.Select(a => new
        {
            Name = a.AxisDesignation.ToString(),
            Values = new[] { a.SecondMomentOfArea.MetersToTheFourth,
                a.PositiveSectionModulus.CubicMeters, a.NegativeSectionModulus.CubicMeters }
        }),
        Vertices = definition.Geometry.OuterContour.Segments.Select(s => new[] { s.Start.Y.Meters, s.Start.Z.Meters })
    };
});
Console.WriteLine(JsonSerializer.Serialize(output, JsonSerializerOptions.Web));

static SectionPoint Point(double[] v) => SectionPoint.FromMeters(v[0], v[1]);

static SectionContour Contour(Segment[] segments) => new(segments.Select(s => s.Center is { } center
    ? (SectionSegment)new SectionArc(Point(center), Point(s.Start), Point(s.End),
        ArcDirection.Counterclockwise, Length.FromMeters(s.Radius))
    : new SectionLine(Point(s.Start), Point(s.End))));

file sealed record Segment(double[] Start, double[] End, double[]? Center, double Radius);
file sealed record ProbeCase(string Name, Segment[][] Contours, double? Rotation);
