using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Import;

namespace SpanDraft.Engineering;

/// <summary>
/// Turns and mirrors an imported section. The section of the drawing as it was read stays the source of every orientation, so
/// nothing accumulates, and the original orientation is that section itself.
/// </summary>
public static class CadSectionOrientation
{
    /// <summary>
    /// The section in the given orientation. Its elements, their order and their radii are those of the source, and its
    /// position follows from the zero point of the source coordinates.
    /// </summary>
    /// <exception cref="ArgumentException">The Core does not accept the geometry.</exception>
    public static ContourSectionDefinition Orient(ContourSectionDefinition section, CadOrientation orientation)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(orientation);
        if (orientation.IsOriginal) return section;
        return new(new SectionGeometry(Contour(section.Geometry.OuterContour), section.Geometry.Holes.Select(Contour)));

        SectionContour Contour(SectionContour contour)
        {
            var segments = contour.Segments.Select(Segment);
            // Mirroring reverses the direction in which a contour runs. It keeps its own direction.
            return new(orientation.IsMirrored ? segments.Reverse().Select(segment => segment.Reversed()) : segments);
        }

        SectionSegment Segment(SectionSegment segment)
        {
            SectionPoint start = Point(segment.Start), end = Point(segment.End);
            return segment is not SectionArc arc ? new SectionLine(start, end)
                : new SectionArc(Point(arc.Center), start, end, arc.Direction == ArcDirection.Counterclockwise != orientation.IsMirrored
                    ? ArcDirection.Counterclockwise : ArcDirection.Clockwise);
        }

        SectionPoint Point(SectionPoint point)
        {
            var (y, z) = orientation.Apply(point.Y.Meters, point.Z.Meters);
            return SectionPoint.FromMeters(y, z);
        }
    }
}
