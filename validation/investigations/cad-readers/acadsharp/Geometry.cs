using ACadSharp.Entities;
using CSMath;

readonly record struct P(double X, double Y, double Z)
{
    public static P Zero => new(0, 0, 0);
    public static P XAxis => new(1, 0, 0);
    public static P YAxis => new(0, 1, 0);
    public static P ZAxis => new(0, 0, 1);
    public static P Of(XYZ value) => new(value.X, value.Y, value.Z);
    public XYZ ToCad() => new(X,Y,Z);
    public static P operator +(P a, P b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static P operator -(P a, P b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static P operator *(double factor, P a) => new(factor * a.X, factor * a.Y, factor * a.Z);
    public double Dot(P b) => X * b.X + Y * b.Y + Z * b.Z;
    public P Cross(P b) => new(Y*b.Z-Z*b.Y, Z*b.X-X*b.Z, X*b.Y-Y*b.X);
    public double Length() => double.Hypot(double.Hypot(X, Y), Z);
    public bool Finite() => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);
    public P Unit()
    {
        double length = Length();
        if (!(length > 0) || !double.IsFinite(length))
            throw new InvalidDataException("Zero vector or invalid axis vector");
        return (1 / length) * this;
    }
}

readonly record struct Affine(P Origin, P X, P Y, P Z)
{
    public static Affine Identity => new(P.Zero, P.XAxis, P.YAxis, P.ZAxis);
    public P Vector(P v) => v.X * X + v.Y * Y + v.Z * Z;
    public P Point(P p) => Origin + Vector(p);
    public Affine Then(Affine local) => new(Point(local.Origin), Vector(local.X), Vector(local.Y), Vector(local.Z));
    public double Determinant() => X.Dot(Y.Cross(Z));

    public static Affine Ocs(P normal)
    {
        P z = normal.Unit();
        P x = (Math.Abs(z.X) < 1d / 64 && Math.Abs(z.Y) < 1d / 64 ? P.YAxis : P.ZAxis).Cross(z).Unit();
        return new(P.Zero, x, z.Cross(x), z);
    }

    public static Affine ForInsert(Insert insert, int row, int column)
    {
        var (s, c) = Math.SinCos(insert.Rotation);
        var x = new P(c, s, 0);
        var y = new P(-s, c, 0);
        P location = P.Of(insert.InsertPoint) + (column * insert.ColumnSpacing) * x + (row * insert.RowSpacing) * y;
        var linear = new Affine(location, insert.XScale * x, insert.YScale * y, insert.ZScale * P.ZAxis);
        var basePoint = P.Of(insert.Block?.BlockEntity?.BasePoint ?? XYZ.Zero);
        return Ocs(P.Of(insert.Normal)).Then(linear with { Origin = location - linear.Vector(basePoint) });
    }
}

// Only the information required by this spike. No topology or import model.
record Shape(string Path, string Scope, string Handle, string Layer, string Kind, int Segment, bool Closed,
    P A, P B, P? Center = null, P? U = null, P? V = null,
    double Start = 0, double Sweep = 0, P[]? Samples = null, bool FitChord = false, bool PolylineClosed = false)
{
    public P At(double t)
    {
        if (Center is { } center && U is { } u && V is { } v)
        {
            var (sin, cos) = Math.SinCos(Start + t*Sweep);
            return center + cos*u + sin*v;
        }
        return A + t * (B-A);
    }

    public Shape Map(Affine m) => this with
    {
        A = m.Point(A), B = m.Point(B), Center = Center is { } c ? m.Point(c) : null,
        U = U is { } u ? m.Vector(u) : null, V = V is { } v ? m.Vector(v) : null,
        Samples = Samples?.Select(m.Point).ToArray()
    };

    public P[] Preview()
    {
        if (Samples is not null) return Samples;
        if (Center is null) return [A, B];
        int n = Math.Max(2, (int)Math.Ceiling(128 * Math.Abs(Sweep) / Math.Tau));
        return [A, .. Enumerable.Range(1, n-1).Select(i => At((double)i/n)), B];
    }
}

static class Geometry
{
    public static double Sweep(double start, double end)
    {
        double sweep = (end - start) % Math.Tau;
        return sweep <= 0 ? sweep + Math.Tau : sweep;
    }

    public static Shape[] Read(Entity e, string path, string scope, Action<string> note)
    {
        var shape = new Shape(path, scope, e.Handle.ToString("X"), e.Layer?.Name ?? "", "LINE", 0, false, P.Zero, P.Zero);
        switch (e)
        {
            case Line line:
                return [shape with { A = P.Of(line.StartPoint), B = P.Of(line.EndPoint) }];
            case Arc arc:
                if (arc.StartAngle == arc.EndAngle)
                    throw new InvalidDataException("ARC with identical start and end angles");
                return [Circle(shape with { Kind = "ARC" }, arc, arc.StartAngle, Sweep(arc.StartAngle, arc.EndAngle))];
            case Circle circle:
                return [Circle(shape with { Kind = "CIRCLE", Closed = true }, circle, 0, Math.Tau)];
            case Ellipse ellipse:
                P u = P.Of(ellipse.MajorAxisEndPoint);
                P v = (u.Length() * ellipse.RadiusRatio) * P.Of(ellipse.Normal).Cross(u).Unit();
                return [Conic(shape with { Kind = "ELLIPSE", Closed = ellipse.IsFullEllipse },
                    P.Of(ellipse.Center), u, v, ellipse.StartParameter, Sweep(ellipse.StartParameter, ellipse.EndParameter))];
            case LwPolyline poly:
                if (poly.ConstantWidth != 0 || poly.Vertices.Any(vtx => vtx.StartWidth != 0 || vtx.EndWidth != 0))
                    note("Polyline width is recorded. The preview shows its centerline.");
                return Polyline(shape, poly.Vertices.Select(vtx => (new P(vtx.Location.X, vtx.Location.Y, poly.Elevation), vtx.Bulge)).ToArray(),
                    poly.IsClosed, Affine.Ocs(P.Of(poly.Normal)));
            case Polyline2D poly:
                if (((int)poly.Flags & (2 | 4)) != 0)
                    throw new NotSupportedException("Curve-fit or spline-fit POLYLINE");
                if (poly.Vertices.Any(vtx => vtx.StartWidth != 0 || vtx.EndWidth != 0))
                    note("Polyline width is recorded. The preview shows its centerline.");
                return Polyline(shape, poly.Vertices.Select(vtx => (new P(vtx.Location.X, vtx.Location.Y, poly.Elevation), vtx.Bulge)).ToArray(),
                    poly.IsClosed, Affine.Ocs(P.Of(poly.Normal)));
            case Polyline3D poly:
                note("3D-POLYLINE · WCS-XY-Projektion");
                return Polyline(shape, poly.Vertices.Select(vtx => (P.Of(vtx.Location), 0d)).ToArray(), poly.IsClosed, Affine.Identity);
            case Spline spline:
                if (spline.ControlPoints.Count == 0 && spline.FitPoints.Count >= 2)
                {
                    note("Fit spline without control points. The preview only connects the fit points.");
                    var fit = spline.FitPoints.Select(P.Of).ToArray();
                    return [shape with { Kind = "SPLINE", A = fit[0], B = fit[^1], Samples = fit, FitChord = true }];
                }
                var samples = spline.PolygonalVertexes(129).Select(P.Of).ToList();
                if (spline.IsClosed || spline.IsPeriodic) samples.Add(samples[0]);
                return [shape with { Kind = "SPLINE", A = samples[0], B = samples[^1],
                    Closed = spline.IsClosed || spline.IsPeriodic, Samples = samples.ToArray() }];
            default:
                throw new NotSupportedException("The audit has no preview for this entity");
        }
    }

    static Shape Circle(Shape shape, Circle e, double start, double sweep)
    {
        var ocs = Affine.Ocs(P.Of(e.Normal));
        return Conic(shape, ocs.Point(P.Of(e.Center)), e.Radius * ocs.X, e.Radius * ocs.Y, start, sweep);
    }

    static Shape Conic(Shape shape, P center, P u, P v, double start, double sweep)
    {
        var result = shape with { Center = center, U = u, V = v, Start = start, Sweep = sweep };
        P a = result.At(0);
        return result with { A = a, B = shape.Closed ? a : result.At(1) };
    }

    static Shape[] Polyline(Shape shape, (P Point, double Bulge)[] vertices, bool closed, Affine ocs)
    {
        if (vertices.Length < 2) throw new InvalidDataException("Polyline with fewer than two vertices");
        var segments = new Shape[closed ? vertices.Length : vertices.Length - 1];
        for (int i = 0; i < segments.Length; i++)
        {
            var (a, bulge) = vertices[i];
            P b = vertices[(i+1) % vertices.Length].Point;
            if (a == b && bulge != 0) throw new InvalidDataException("Arc bulge without a chord");
            var segment = shape with { Segment = i, A = a, B = b, PolylineClosed = closed };
            if (bulge != 0)
            {
                P chord = b - a;
                P center = a + .5 * chord + ((1 / bulge - bulge) / 4) * new P(-chord.Y, chord.X, 0);
                P u = a - center;
                segment = segment with { Kind = "ARC", Center = center, U = u, V = new P(-u.Y, u.X, 0),
                    Sweep = 4 * Math.Atan(bulge) };
            }
            segments[i] = segment.Map(ocs);
        }
        return segments;
    }
}
