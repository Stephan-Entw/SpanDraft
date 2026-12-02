namespace SpanDraft.Core.Sections.Geometry;

internal readonly record struct GeometryVector(GeometryBounds Y, GeometryBounds Z)
{
    internal static GeometryVector Point(SectionPoint p, int precision) =>
        new(GeometryBounds.Exact(p.Y.Meters, precision), GeometryBounds.Exact(p.Z.Meters, precision));

    internal GeometryBounds Dot(GeometryVector other) => Y * other.Y + Z * other.Z;
    internal GeometryBounds Cross(GeometryVector other) => Y * other.Z - Z * other.Y;
    internal GeometryBounds Squared => Y.Square() + Z.Square();
    internal GeometryVector Perpendicular => new(-Z, Y);
    internal GeometryVector ScaleB(int exponent) => new(Y.ScaleB(exponent), Z.ScaleB(exponent));

    public static GeometryVector operator +(GeometryVector a, GeometryVector b) => new(a.Y + b.Y, a.Z + b.Z);
    public static GeometryVector operator -(GeometryVector a, GeometryVector b) => new(a.Y - b.Y, a.Z - b.Z);
    public static GeometryVector operator *(GeometryVector a, GeometryBounds b) => new(a.Y * b, a.Z * b);
}

internal sealed class BoundaryVertex
{
    private readonly SectionArc? radial;
    private readonly SectionArc? other;
    private readonly int root;
    private readonly Lazy<GeometryVector>? workingValue;

    internal BoundaryVertex(SectionPoint stored, SectionArc? radial = null, SectionArc? other = null, int root = 0)
    {
        Stored = stored;
        this.radial = radial;
        this.other = other;
        this.root = root;
        if (radial is not null)
            workingValue = new(() => Compute(128));
    }

    internal SectionPoint Stored { get; }
    internal bool IsInputPoint => radial is null;

    internal GeometryVector Evaluate(int precision) =>
        precision == 128 && workingValue is not null ? workingValue.Value : Compute(precision);

    private GeometryVector Compute(int precision)
    {
        if (radial is null)
            return GeometryVector.Point(Stored, precision);
        if (other is { } second)
            return GeometryBoundary.CircleRoot(radial, second, root, precision);

        var center = GeometryVector.Point(radial.Center, precision);
        var point = GeometryVector.Point(Stored, precision);
        var v = point - center;
        var radius = GeometryBounds.Exact(radial.Radius.Meters, precision);
        if (v.Y.Sign == 0)
            return new(center.Y, center.Z + (v.Z.Sign == -1 ? -radius : radius));
        if (v.Z.Sign == 0)
            return new(center.Y + (v.Y.Sign == -1 ? -radius : radius), center.Z);

        var squared = GeometryBoundary.DistanceSquared(Stored, radial.Center);
        var difference = GeometryDyadic.FromDouble(radial.Radius.Meters);
        difference = difference * difference - squared;
        if (difference.Sign == 0)
            return point;
        var length = GeometryBounds.Exact(squared, precision).Sqrt();
        return point + v * (GeometryBounds.Exact(difference, precision) / (length * (radius + length)));
    }

    internal GeometryVector DirectionFrom(SectionArc circle, int precision) =>
        (radial is not null && other is null && GeometryBoundary.SameSupport(radial, circle)
            ? GeometryVector.Point(Stored, precision)
            : Evaluate(precision)) - GeometryVector.Point(circle.Center, precision);

    internal bool LiesOn(SectionArc circle) =>
        radial is not null && GeometryBoundary.SameSupport(radial, circle) ||
        other is not null && GeometryBoundary.SameSupport(other, circle) ||
        radial is null && GeometryBoundary.OnCircle(Stored, circle);

    // At P = C + r*v/|v|, the sign of (Q-P)·(P-C) is the
    // sign of (Q-C)·v - r*|v|. Q is an input vertex here.
    internal int? TangentDirectionSign(SectionArc circle, BoundaryVertex end)
    {
        if (!end.IsInputPoint || radial is null || other is not null || !GeometryBoundary.SameSupport(circle, radial))
            return null;
        var (y, z) = GeometryBoundary.Difference(Stored, circle.Center);
        var (dy, dz) = GeometryBoundary.Difference(end.Stored, circle.Center);
        var dot = y * dy + z * dz;
        var r = GeometryDyadic.FromDouble(circle.Radius.Meters);
        return dot.Sign <= 0 ? -1 : (dot * dot - r * r * (y * y + z * z)).Sign;
    }
}

internal readonly record struct BoundarySegment(BoundaryVertex Start, BoundaryVertex End,
    SectionArc? Arc = null, bool FullCircle = false);

internal static class GeometryBoundary
{
    internal static bool SameSupport(SectionArc a, SectionArc b) => a.Center == b.Center && a.Radius == b.Radius;

    internal static BoundarySegment[] Resolve(IReadOnlyList<SectionSegment> segments)
    {
        var vertices = new BoundaryVertex[segments.Count];
        for (var i = 0; i < vertices.Length; i++)
            vertices[i] = ResolveVertex(segments[i].Start, segments[(i + segments.Count - 1) % segments.Count] as SectionArc,
                segments[i] as SectionArc);
        return segments.Select((segment, i) => new BoundarySegment(vertices[i], vertices[(i + 1) % vertices.Length],
            segment as SectionArc, segment is SectionArc && segment.Start == segment.End)).ToArray();
    }

    private static BoundaryVertex ResolveVertex(SectionPoint point, SectionArc? a, SectionArc? b)
    {
        if (a is null || b is null || SameSupport(a, b))
            return new(point, a ?? b);
        if (OnCircle(point, a) && OnCircle(point, b))
            return new(point);
        var separation = CircleRelations(a, b);
        if (separation.External > 0 || separation.Internal < 0 || a.Center == b.Center)
            throw new ArgumentException("The analytic circles at a declared contour join have no common point.");

        return Decide(precision =>
        {
            var stored = GeometryVector.Point(point, precision);
            var candidates = separation.External == 0 || separation.Internal == 0 ? new[] { 0 } : new[] { 1, -1 };
            BoundaryVertex? match = null;
            foreach (var root in candidates)
            {
                var displacement = CircleRoot(a, b, root, precision) - stored;
                var cap = GeometryBounds.Exact(Math.Min(a.Radius.Meters, b.Radius.Meters), precision).ScaleB(-46);
                var sign = (displacement.Squared - cap.Square()).Sign ?? throw new GeometryIndeterminateException();
                if (sign <= 0)
                {
                    if (match is not null)
                        throw new ArgumentException("Two analytic circle intersections match the declared contour join.");
                    match = new(point, a, b, root);
                }
            }
            return match ?? throw new ArgumentException("The analytic circles have no intersection at the declared join.");
        });
    }

    internal static T Decide<T>(Func<int, T> operation)
    {
        try
        {
            return operation(128);
        }
        catch (GeometryIndeterminateException)
        {
            try
            {
                return operation(256);
            }
            catch (GeometryIndeterminateException cause)
            {
                throw new ArgumentException("The analytic boundary cannot be decided at the supported precision.", cause);
            }
        }
    }

    internal static (GeometryDyadic Y, GeometryDyadic Z) Difference(SectionPoint a, SectionPoint b) =>
        (GeometryDyadic.FromDouble(a.Y.Meters) - GeometryDyadic.FromDouble(b.Y.Meters),
         GeometryDyadic.FromDouble(a.Z.Meters) - GeometryDyadic.FromDouble(b.Z.Meters));

    internal static GeometryDyadic DistanceSquared(SectionPoint a, SectionPoint b)
    {
        var (y, z) = Difference(a, b);
        return y * y + z * z;
    }

    internal static bool OnCircle(SectionPoint point, SectionArc circle)
    {
        var r = GeometryDyadic.FromDouble(circle.Radius.Meters);
        return (DistanceSquared(point, circle.Center) - r * r).Sign == 0;
    }

    internal static (int External, int Internal) CircleRelations(SectionArc a, SectionArc b)
    {
        var q = DistanceSquared(a.Center, b.Center);
        var ra = GeometryDyadic.FromDouble(a.Radius.Meters);
        var rb = GeometryDyadic.FromDouble(b.Radius.Meters);
        var sum = ra + rb;
        var difference = ra - rb;
        return ((q - sum * sum).Sign, (q - difference * difference).Sign);
    }

    internal static GeometryVector CircleRoot(SectionArc a, SectionArc b, int root, int precision)
    {
        var center = GeometryVector.Point(a.Center, precision);
        var (y, z) = Difference(b.Center, a.Center);
        var d = new GeometryVector(GeometryBounds.Exact(y, precision), GeometryBounds.Exact(z, precision));
        var q = y * y + z * z;
        var ra = GeometryDyadic.FromDouble(a.Radius.Meters);
        var rb = GeometryDyadic.FromDouble(b.Radius.Meters);
        var denominator = GeometryBounds.Exact(q, precision).ScaleB(1);
        var along = GeometryBounds.Exact(ra * ra - rb * rb + q, precision) / denominator;
        var point = center + d * along;
        if (root == 0)
            return point;

        var sum = ra + rb;
        var difference = ra - rb;
        var height = GeometryBounds.Exact((sum * sum - q) * (q - difference * difference), precision).Sqrt() / denominator;
        return point + d.Perpendicular * (root > 0 ? height : -height);
    }

    internal static bool OnArc(BoundarySegment segment, GeometryVector direction, int precision, bool strict = false)
    {
        if (segment.FullCircle)
            return true;
        var arc = segment.Arc!;
        var start = segment.Start.DirectionFrom(arc, precision);
        var end = segment.End.DirectionFrom(arc, precision);
        var orientation = arc.Direction == ArcDirection.Counterclockwise ? 1 : -1;
        var sweep = Sign(start.Cross(end)) * orientation;
        if (sweep == 0 && Sign(start.Dot(end)) >= 0)
            throw new ArgumentException("The resolved arc endpoints define the same radial direction.");
        var first = Included(start.Cross(direction));
        if (sweep == 0)
            return first ?? throw new GeometryIndeterminateException();
        var last = Included(direction.Cross(end));
        if (sweep > 0)
            return first == false || last == false ? false : first == true && last == true ? true :
                throw new GeometryIndeterminateException();
        return first == true || last == true ? true : first == false && last == false ? false :
            throw new GeometryIndeterminateException();

        bool? Included(GeometryBounds cross)
        {
            if (orientation < 0)
                cross = -cross;
            if (strict ? cross.Lower.Sign > 0 : cross.Lower.Sign >= 0)
                return true;
            if (strict ? cross.Upper.Sign <= 0 : cross.Upper.Sign < 0)
                return false;
            return null;
        }
    }

    internal static int Sign(GeometryBounds bound) => bound.Sign ?? throw new GeometryIndeterminateException();
}
