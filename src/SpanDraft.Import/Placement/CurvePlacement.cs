namespace SpanDraft.Import.Placement;

internal sealed partial class PlacementRun
{
    private const string AmbiguousSweep = "The start and end parameter cannot tell an empty arc from a full turn.";

    // Counts the outcome of the curves of one entity.
    private struct CurveTally
    {
        internal int Verified;
        internal int Refused;

        internal readonly PlacedEntityState State =>
            Verified == 0 ? PlacedEntityState.Unavailable
            : Refused == 0 ? PlacedEntityState.Curves : PlacedEntityState.Partial;
    }

    private PlacedEntityState Line(PlacedEntity entity, RawLine line)
    {
        var tally = new CurveTally();
        if (!IsFinite(line.Start) || !IsFinite(line.End))
            Reject(CadPlacementIssue.InvalidCurve, entity.Id, "The line has a non-finite point.", ref tally);
        else
            Segment(entity, entity.Id, entity.Placement.Point(BoundedVector.Exact(line.Start)),
                entity.Placement.Point(BoundedVector.Exact(line.End)), ref tally);
        return tally.State;
    }

    private PlacedEntityState Arc(PlacedEntity entity, RawArc arc)
    {
        if (!IsFinite(arc.Center) || !(arc.Radius > 0) || !double.IsFinite(arc.Radius))
            return Refuse(CadPlacementIssue.InvalidCurve, entity.Id, "The arc centre or radius is not usable.");
        if (!IsSupported(arc.Start) || !IsSupported(arc.End))
            return Refuse(CadPlacementIssue.UnsupportedAngle, entity.Id, "The arc angles are not supported.");
        if (ObjectBasis.FromNormal(BoundedVector.Exact(arc.Normal)) is not { } basis)
            return Refuse(CadPlacementIssue.DegenerateNormal, entity.Id, "The normal defines no object coordinates.");
        if (CounterClockwise(arc.Start.Value, arc.End.Value) is not { } sweep)
            return Refuse(CadPlacementIssue.DegenerateCurve, entity.Id, AmbiguousSweep);
        var (center, u, v) = Circular(entity, basis, arc.Center, arc.Radius);
        return SourceArc(entity, center, u, v, arc.Start.Value, arc.End.Value, sweep);
    }

    private PlacedEntityState Circle(PlacedEntity entity, RawCircle circle)
    {
        if (!IsFinite(circle.Center) || !(circle.Radius > 0) || !double.IsFinite(circle.Radius))
            return Refuse(CadPlacementIssue.InvalidCurve, entity.Id, "The circle centre or radius is not usable.");
        if (ObjectBasis.FromNormal(BoundedVector.Exact(circle.Normal)) is not { } basis)
            return Refuse(CadPlacementIssue.DegenerateNormal, entity.Id, "The normal defines no object coordinates.");
        var (center, u, v) = Circular(entity, basis, circle.Center, circle.Radius);
        var tally = new CurveTally();
        Conic(entity, entity.Id, new(center, u, v, 0, Trigonometry.FullTurn, true, null, null, [center, center + u, center + v]),
            ref tally);
        return tally.State;
    }

    private PlacedEntityState Ellipse(PlacedEntity entity, RawEllipse ellipse)
    {
        if (!IsFinite(ellipse.Center) || !IsFinite(ellipse.MajorAxis) || !(ellipse.Ratio > 0 && ellipse.Ratio <= 1))
            return Refuse(CadPlacementIssue.InvalidCurve, entity.Id, "The ellipse centre, axis or ratio is not usable.");
        double start = ellipse.StartParameter, end = ellipse.EndParameter;
        if (!(Math.Abs(start) <= Trigonometry.MaximumAngle) || !(Math.Abs(end) <= Trigonometry.MaximumAngle))
            return Refuse(CadPlacementIssue.UnsupportedAngle, entity.Id, "The ellipse parameters are not supported.");
        if (BoundedVector.Exact(ellipse.Normal).Normalized() is not { } normal)
            return Refuse(CadPlacementIssue.DegenerateNormal, entity.Id, "The ellipse normal is degenerate.");
        // The centre and major axis are owner-frame values; only the minor axis direction depends on the normal.
        var major = BoundedVector.Exact(ellipse.MajorAxis);
        if (normal.Cross(major).Normalized() is not { } minorDirection)
            return Refuse(CadPlacementIssue.InvalidCurve, entity.Id, "The major axis defines no ellipse plane.");
        if (CounterClockwise(start, end) is not { } sweep)
            return Refuse(CadPlacementIssue.DegenerateCurve, entity.Id, AmbiguousSweep);
        var minor = minorDirection * (major.Length() * ellipse.Ratio);
        return SourceArc(entity, entity.Placement.Point(BoundedVector.Exact(ellipse.Center)),
            entity.Placement.Direction(major), entity.Placement.Direction(minor), start, end, sweep);
    }

    private static (BoundedVector Center, BoundedVector U, BoundedVector V) Circular(
        PlacedEntity entity, ObjectBasis basis, RawPoint center, double radius) =>
        (entity.Placement.Point(basis.ToOwner(BoundedVector.Exact(center))),
            entity.Placement.Direction(basis.X * radius), entity.Placement.Direction(basis.Y * radius));

    // An open or full-turn source arc given by its start and end parameter. Source order is kept.
    private PlacedEntityState SourceArc(PlacedEntity entity, BoundedVector center, BoundedVector u, BoundedVector v,
        double start, double end, (Bounded Angle, bool Full) sweep)
    {
        BoundedVector? first = sweep.Full ? null : At(start);
        BoundedVector? last = sweep.Full ? null : At(end);
        var tally = new CurveTally();
        Conic(entity, entity.Id,
            new(center, u, v, start, sweep.Angle, sweep.Full, first, last, [center, center + u, center + v]), ref tally);
        return tally.State;

        BoundedVector At(double parameter)
        {
            var (sine, cosine) = Trigonometry.SinCos(parameter);
            return center + u * cosine + v * sine;
        }
    }

    // The counter-clockwise sweep in the binary64 period, or null where it cannot be told from zero or a full turn.
    private static (Bounded Angle, bool Full)? CounterClockwise(double start, double end)
    {
        if (start == end)
            return null;
        var difference = (Bounded)end - start;
        if (difference.Error == 0 && difference.Value % Math.Tau == 0)
            return (Trigonometry.FullTurn, true);
        double sweep = difference.Value % Math.Tau;
        if (sweep < 0)
            sweep += Math.Tau;
        double magnitude = Math.Max(Math.Max(Math.Abs(start), Math.Abs(end)), Math.Tau);
        double resolution = 8 * (Math.BitIncrement(magnitude) - magnitude);
        if (sweep <= resolution || Math.Tau - sweep <= resolution)
            return null;

        // The accepted remainder identifies the integer number of turns. Recover the error around the
        // existing Stage-4 value using the original difference and an enclosure of the real period.
        double wraps = Math.Round((sweep - difference.Value) / Math.Tau);
        var residual = difference + Trigonometry.FullTurn * wraps - sweep;
        return (new(sweep, Bounded.Add(Math.Abs(residual.Value), residual.Error)), false);
    }

    private PlacedEntityState Polyline(PlacedEntity entity, RawPolyline polyline)
    {
        // Spline-fit and curve-fit vertices and mesh data do not describe straight or bulged source segments.
        const int FittedPolyline = 2 | 4;
        const int FittedVertex = 1 | 8 | 16;
        bool spatial = polyline.Kind == RawPolylineKind.ThreeDimensional;
        bool historical = spatial || polyline.Kind == RawPolylineKind.TwoDimensional;
        if (!historical && polyline.Kind != RawPolylineKind.Lightweight || !polyline.OrderReliable ||
            historical && ((polyline.Flags & FittedPolyline) != 0 ||
                polyline.Vertices.Any(v => (v.Flags & FittedVertex) != 0)) ||
            spatial && polyline.Vertices.Any(v => v.Bulge is { HasValue: true, Value: not 0 }))
            return Refuse(CadPlacementIssue.UnsupportedPolylineVariant, entity.Id,
                "The polyline variant does not provide analytic segments.");

        int count = polyline.Vertices.Length;
        int segments = count < 2 ? 0 : (polyline.Flags & 1) != 0 ? count : count - 1;
        if (segments == 0)
            return Refuse(CadPlacementIssue.InvalidCurve, entity.Id, "The polyline has no segment.");

        ObjectBasis basis = default;
        double elevation = 0;
        if (!spatial)
        {
            if (polyline.Elevation is not { HasValue: true } height || !double.IsFinite(height.Value) ||
                polyline.Normal is not { HasValue: true } normal)
                return Refuse(CadPlacementIssue.InvalidCurve, entity.Id, "The polyline plane is not available.");
            if (ObjectBasis.FromNormal(BoundedVector.Exact(normal.Value)) is not { } found)
                return Refuse(CadPlacementIssue.DegenerateNormal, entity.Id, "The normal defines no object coordinates.");
            (basis, elevation) = (found, height.Value);
        }

        var tally = new CurveTally();
        for (int i = 0; i < segments; i++)
        {
            Checkpoint();
            var id = new ImportEntityId(entity.Id.Entity, entity.Id.Path, i);
            var first = polyline.Vertices[i];
            RawPoint a = first.Point, b = polyline.Vertices[(i + 1) % count].Point;
            if (!IsFinite(a) || !IsFinite(b))
                Reject(CadPlacementIssue.InvalidCurve, id, "The segment has a non-finite vertex.", ref tally);
            else if (spatial)
                Segment(entity, id, entity.Placement.Point(BoundedVector.Exact(a)),
                    entity.Placement.Point(BoundedVector.Exact(b)), ref tally);
            else if (first.Bulge is not { HasValue: true } bulge || !double.IsFinite(bulge.Value))
                Reject(CadPlacementIssue.InvalidCurve, id, "The segment bulge is not available.", ref tally);
            else if (bulge.Value == 0)
                Segment(entity, id, Vertex(entity, basis, a.X, a.Y, elevation),
                    Vertex(entity, basis, b.X, b.Y, elevation), ref tally);
            else
                Bulge(entity, id, basis, elevation, a, b, bulge.Value, ref tally);
        }
        return tally.State;
    }

    private static BoundedVector Vertex(PlacedEntity entity, ObjectBasis basis, Bounded x, Bounded y, double elevation) =>
        entity.Placement.Point(basis.ToOwner(new(x, y, elevation)));

    // A bulged segment is the circular arc with the signed sweep 4 atan(bulge) from the first to the second vertex.
    private void Bulge(PlacedEntity entity, ImportEntityId id, ObjectBasis basis, double elevation,
        RawPoint a, RawPoint b, double bulge, ref CurveTally tally)
    {
        if (a.X == b.X && a.Y == b.Y)
        {
            Reject(CadPlacementIssue.DegenerateCurve, id, "A bulged segment without a chord defines no arc.", ref tally);
            return;
        }
        Bounded ax = a.X, ay = a.Y, bx = b.X, by = b.Y;
        var dx = bx - ax;
        var dy = by - ay;
        // The centre lies on the perpendicular bisector, offset by chord * (1 / bulge - bulge) / 4.
        var offset = ((Bounded)1 / bulge - bulge).ScaleB(-2);
        var centerX = (ax + bx).ScaleB(-1) - dy * offset;
        var centerY = (ay + by).ScaleB(-1) + dx * offset;
        var ux = ax - centerX;
        var uy = ay - centerY;
        var chord = new BoundedVector(dx, dy, 0).Length();
        var start = Vertex(entity, basis, ax, ay, elevation);
        var end = Vertex(entity, basis, bx, by, elevation);
        // The centre of a flat arc is ill-conditioned, so the plane is witnessed at the scale of the chord.
        BoundedVector[] witnesses =
        [
            start, end,
            start + entity.Placement.Direction(basis.X * chord),
            start + entity.Placement.Direction(basis.Y * chord),
        ];
        var sweep = Trigonometry.ArcTangent(bulge).ScaleB(2);
        Conic(entity, id, new(Vertex(entity, basis, centerX, centerY, elevation),
            entity.Placement.Direction(basis.ToOwner(new(ux, uy, 0))),
            entity.Placement.Direction(basis.ToOwner(new(-uy, ux, 0))),
            0, sweep, false, start, end, witnesses), ref tally);
    }

    private void Segment(PlacedEntity entity, ImportEntityId id, BoundedVector start, BoundedVector end,
        ref CurveTally tally)
    {
        var direction = end - start;
        if (!start.IsFinite || !end.IsFinite || !direction.IsFinite)
        {
            Reject(CadPlacementIssue.NonFiniteResult, id, "The placed line is not finite.", ref tally);
            return;
        }
        Charge(PlacementCost.Line, id);
        bool isDegenerate = direction.MayBeZero;
        Keep(new PlacedLine(entity, id, isDegenerate, start, end), "The line endpoints cannot be told apart.", ref tally);
    }

    private void Conic(PlacedEntity entity, ImportEntityId id, ConicShape shape, ref CurveTally tally)
    {
        if (!shape.IsFinite)
        {
            Reject(CadPlacementIssue.NonFiniteResult, id, "The placed conic is not finite.", ref tally);
            return;
        }
        Charge(PlacementCost.Conic, id);
        bool isDegenerate = !Conics.SpanPlane(shape.U, shape.V) ||
            !shape.IsClosed && (shape.End!.Value - shape.Start!.Value).MayBeZero;
        Keep(new PlacedConic(entity, id, isDegenerate, shape,
                isDegenerate ? null : Conics.CircleRadius(shape.U, shape.V)),
            "The conic basis or its endpoints cannot be told apart.", ref tally);
    }

    // Degenerate geometry stays available as placed source geometry and never as a verified curve.
    private void Keep(PlacedCurve curve, string degeneracy, ref CurveTally tally)
    {
        if (curve.IsDegenerate)
        {
            degenerate.Add(curve);
            Reject(CadPlacementIssue.DegenerateCurve, curve.Id, degeneracy, ref tally);
            return;
        }
        curves.Add(curve);
        tally.Verified++;
    }

    private void Reject(CadPlacementIssue issue, ImportEntityId id, string description, ref CurveTally tally)
    {
        Report(issue, id, description);
        tally.Refused++;
    }
}
