using System.Runtime.CompilerServices;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;

namespace SpanDraft.Desktop.Sections;

/// <summary>
/// The turns about its centroid that leave the shape of a section as it is. They follow from the boundary alone, whatever
/// form a section has and however its boundary is divided into elements. This says how a section looks, not how it bends: no
/// mechanical decision reads it. See docs/DESKTOP.md#rotational-symmetry.
/// </summary>
internal sealed class RotationalSymmetry
{
    /// <summary>
    /// The deviation relative to the size of a section below which two contours count as the same shape: 0.01 mm at 100 mm.
    /// Coordinates of a contour are data of limited resolution, while the dimensions of a parametric section are exact.
    /// </summary>
    internal const double ContourResolution = 1e-4;
    private const double Rounding = 1e-11;

    private static readonly ConditionalWeakTable<SectionGeometry, RotationalSymmetry> Known = [];

    private readonly double resolution;

    private RotationalSymmetry(int folds, bool isRound, double resolution) =>
        (Folds, IsRound, this.resolution) = (folds, isRound, resolution);

    /// <summary>How many of the eight turns by a multiple of 45 degrees keep the shape: 1, 2, 4 or 8.</summary>
    internal int Folds { get; }

    /// <summary>Whether every turn keeps the shape, as for concentric circles.</summary>
    internal bool IsRound { get; }

    /// <summary>Whether a turn by this angle keeps the shape, as far as <see cref="Folds"/> tells.</summary>
    internal bool Contains(double radians) =>
        IsRound || Math.Abs(Math.IEEERemainder(radians, Math.Tau / Folds)) <= resolution;

    /// <summary>The symmetry of a section. It is determined once for each geometry.</summary>
    internal static RotationalSymmetry Of(IGeometricSectionDefinition section)
    {
        ArgumentNullException.ThrowIfNull(section);
        double resolution = section is ContourSectionDefinition ? ContourResolution : Rounding;
        return Known.GetValue(section.Geometry, geometry => Determine(geometry, section.GeometryProperties, resolution));
    }

    private static RotationalSymmetry Determine(SectionGeometry geometry, SectionGeometryProperties properties, double resolution)
    {
        SectionContour[] contours = [geometry.OuterContour, .. geometry.Holes];
        var (_, contact) = GeometryFrame.ForContacts(contours);
        var frame = GeometryFrame.Create(contours);
        BoundaryElement[] elements = [.. contours.SelectMany(contour => BoundaryElement.Resolve(contour, frame, contact.Distance))];
        var box = elements.Select(element => element.Bounds).Aggregate(BoundaryBox.Union);
        double tolerance = resolution * Math.Max(box.MaxY - box.MinY, box.MaxZ - box.MinZ);
        // The unrounded centroid: far from the coordinate origin the rounded one would be too coarse.
        var centroid = properties.CentroidFrame;
        Point2 center = new(centroid.YHigh + centroid.YLow, centroid.ZHigh + centroid.ZLow);

        if (elements.All(element => element.IsArc && Distance(element.Center, center) <= tolerance))
            return new(8, true, resolution);
        int folds = 1;
        while (folds < 8 && new Turn(elements, center, Math.Tau / (2 * folds), tolerance).KeepsShape()) folds *= 2;
        return new(folds, false, resolution);
    }

    private static double Distance(Point2 a, Point2 b) => GeometryMath.Hypot(a.Y - b.Y, a.Z - b.Z);

    /// <summary>
    /// Decides whether every point of the turned boundary lies within the tolerance of the boundary. As a turn of finite order
    /// it then maps the boundary onto itself in the other direction as well. Pieces of the turned elements are compared with
    /// single elements and divided where no single one accounts for them, so the division of the boundary does not matter.
    /// </summary>
    private sealed class Turn(BoundaryElement[] elements, Point2 center, double angle, double tolerance)
    {
        private readonly double cosine = Math.Cos(angle), sine = Math.Sin(angle);
        // Far more pieces than any shape needs whose elements coincide. Without a proof the shape counts as changed.
        private int remaining = 1000 + 100 * elements.Length;

        internal bool KeepsShape()
        {
            foreach (var element in elements)
            {
                // An arc of more than a quarter turn says too little about the points between its ends.
                int parts = element.IsArc ? Math.Max(1, (int)Math.Ceiling(element.Sweep / (Math.PI / 2))) : 1;
                for (int i = 0; i < parts; i++)
                    if (!IsCovered(element, (double)i / parts, (double)(i + 1) / parts, elements))
                        return false;
            }
            return true;
        }

        private bool IsCovered(BoundaryElement element, double from, double to, BoundaryElement[] candidates)
        {
            if (--remaining < 0)
                return false;
            Point2 start = At(element, from), middle = At(element, (from + to) / 2), end = At(element, to);
            double length = element.IsArc ? element.Radius * element.Sweep * (to - from) : Distance(start, end);
            double height = element.IsArc ? Height(length, element.Radius) : 0;
            BoundaryBox piece = new(Math.Min(start.Y, end.Y) - height, Math.Max(start.Y, end.Y) + height,
                Math.Min(start.Z, end.Z) - height, Math.Max(start.Z, end.Z) + height);
            var near = Array.FindAll(candidates, other => !other.Bounds.IsApart(piece, tolerance));
            bool reached = false;
            foreach (var other in near)
            {
                double distance = other.DistanceTo(middle);
                if (distance > tolerance)
                    continue;
                reached = true;
                distance = Math.Max(distance, Math.Max(other.DistanceTo(start), other.DistanceTo(end)));
                if (distance > tolerance || other.IsArc && !RunsAlong(other, start, middle, end))
                    continue;
                // Two arcs of one circle stay together all the way. Otherwise both curves leave the chords between these three
                // points by no more than their heights.
                if (element.IsArc && other.IsArc &&
                    Distance(Turned(element.Center), other.Center) + Math.Abs(element.Radius - other.Radius) <= tolerance)
                    return true;
                if (distance + height + (other.IsArc ? Height(length, other.Radius) : 0) <= tolerance)
                    return true;
            }
            if (!reached)
                return false;
            if (length <= tolerance / 16)
                return true;
            double half = (from + to) / 2;
            return IsCovered(element, from, half, near) && IsCovered(element, half, to, near);
        }

        /// <summary>
        /// Whether the arc passes the three points one after the other. Points on both sides of the opening of an arc are close
        /// to it as well, but it does not run between them.
        /// </summary>
        private static bool RunsAlong(BoundaryElement arc, Point2 start, Point2 middle, Point2 end)
        {
            if (arc.IsFullTurn)
                return true;
            double at = Along(middle);
            return Math.Abs(Along(start) - at) <= Math.PI / 2 && Math.Abs(Along(end) - at) <= Math.PI / 2;

            // A point can lie beyond an end by the tolerance.
            double Along(Point2 point)
            {
                double parameter = arc.ParameterOf(point);
                return parameter <= arc.Sweep ? parameter : parameter - arc.Sweep <= Math.Tau - parameter ? arc.Sweep : 0;
            }
        }

        // An upper bound for the height of an arc of this length above its chord.
        private static double Height(double length, double radius) => length * length / (8 * radius);

        private Point2 At(BoundaryElement element, double part) => Turned(element.IsArc
            ? part == 0 ? element.Start : part == 1 ? element.End : element.PointAt(part * element.Sweep)
            : element.Start + (element.End - element.Start) * part);

        private Point2 Turned(Point2 point)
        {
            var arm = point - center;
            return new(center.Y + cosine * arm.Y - sine * arm.Z, center.Z + sine * arm.Y + cosine * arm.Z);
        }
    }
}
