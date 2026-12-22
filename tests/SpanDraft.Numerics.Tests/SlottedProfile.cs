using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;

namespace SpanDraft.Tests;

/// <summary>
/// A generic extruded profile with undercut slots, rounded pockets, bores and open chambers on a square grid: many arcs of
/// which only the four outer corners can carry an extreme stress. The unit is 2^-10 m, so that the outer corners are exact.
/// </summary>
internal sealed class SlottedProfile : IGeometricSectionDefinition
{
    internal const double Unit = 1.0 / 1024, Pitch = 40 * Unit, CornerRadius = 4 * Unit;

    // Half of a slot from its opening to its floor: distance from the slot axis, depth and corner radius.
    private static readonly (double Along, double Depth, double Radius)[] HalfSlot =
        [(4, 0, 1.25), (4, 4.5, 1), (7, 4.5, 0.375), (7, 2, 0.5), (10, 2, 2.375), (10, 7.75, 3.5), (5.5, 12.25, 3.5)];

    internal SlottedProfile(int columns, int rows)
    {
        double width = 40 * columns, height = 40 * rows;
        var outer = new List<(double Y, double Z, double Radius)>();
        Side(0, 0, 1, 0, columns);
        Side(width, 0, 0, 1, rows);
        Side(width, height, -1, 0, columns);
        Side(0, height, 0, -1, rows);
        var holes = new List<SectionContour>();
        for (int i = 0; i < columns; i++)
            for (int j = 0; j < rows; j++)
                holes.Add(Circle(40 * i + 20, 40 * j + 20, 3.5));
        for (int i = 1; i < columns; i++)
            for (int j = 1; j < rows; j++)
                holes.Add(Rounded([(40 * i - 12, 40 * j - 12, 2), (40 * i + 12, 40 * j - 12, 2),
                    (40 * i + 12, 40 * j + 12, 2), (40 * i - 12, 40 * j + 12, 2)]));
        Geometry = new(Rounded(outer), holes);
        GeometryProperties = Geometry.CalculateProperties();

        void Side(double originY, double originZ, double alongY, double alongZ, int slots)
        {
            Corner(0, 0, 4);
            for (int k = 0; k < slots; k++)
            {
                foreach (var (along, depth, radius) in HalfSlot)
                    Corner(40 * k + 20 - along, depth, radius);
                foreach (var (along, depth, radius) in HalfSlot.Reverse())
                    Corner(40 * k + 20 + along, depth, radius);
            }
            void Corner(double along, double depth, double radius) => outer.Add((
                originY + alongY * along - alongZ * depth, originZ + alongZ * along + alongY * depth, radius));
        }
    }

    public SectionGeometry Geometry { get; }
    public SectionGeometryProperties GeometryProperties { get; }
    public Area Area => GeometryProperties.Area;
    public IReadOnlyList<SectionAxisProperties> Axes => [];
    public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => throw new KeyNotFoundException();

    private static SectionPoint Point(double y, double z) => SectionPoint.FromMeters(y * Unit, z * Unit);

    private static SectionContour Circle(double y, double z, double radius)
    {
        SectionPoint right = Point(y + radius, z), left = Point(y - radius, z);
        return new([new SectionArc(Point(y, z), right, left, ArcDirection.Counterclockwise),
            new SectionArc(Point(y, z), left, right, ArcDirection.Counterclockwise)]);
    }

    /// <summary>The counterclockwise polygon with every corner replaced by its tangent arc.</summary>
    private static SectionContour Rounded(IReadOnlyList<(double Y, double Z, double Radius)> corners)
    {
        int count = corners.Count;
        var arcs = new SectionArc[count];
        for (int i = 0; i < count; i++)
        {
            var (y, z, radius) = corners[i];
            var (uy, uz) = Direction(corners[(i + count - 1) % count], corners[i]);
            var (vy, vz) = Direction(corners[i], corners[(i + 1) % count]);
            double cross = uy * vz - uz * vy, dot = uy * vy + uz * vz, side = Math.Sign(cross);
            double tangent = radius * Math.Abs(cross) / (1 + dot);
            arcs[i] = new(Point(y - uy * tangent - side * uz * radius, z - uz * tangent + side * uy * radius),
                Point(y - uy * tangent, z - uz * tangent), Point(y + vy * tangent, z + vz * tangent),
                side > 0 ? ArcDirection.Counterclockwise : ArcDirection.Clockwise);
        }
        return new(arcs.SelectMany((arc, i) => new SectionSegment[]
            { arc, new SectionLine(arc.End, arcs[(i + 1) % count].Start) }));
    }

    private static (double Y, double Z) Direction((double Y, double Z, double Radius) from,
        (double Y, double Z, double Radius) to)
    {
        double y = to.Y - from.Y, z = to.Z - from.Z, length = Math.Sqrt(y * y + z * z);
        return (y / length, z / length);
    }
}
