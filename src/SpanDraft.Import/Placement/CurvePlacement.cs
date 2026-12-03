namespace SpanDraft.Import.Placement;

internal sealed partial class PlacementRun
{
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
        Segment(entity, entity.Id, line.Start, line.End, ref tally);
        return tally.State;
    }

    private PlacedEntityState Polyline(PlacedEntity entity, RawPolyline polyline)
    {
        // Spline-fit and curve-fit vertices and mesh data do not describe straight or bulged source segments.
        const int FittedPolyline = 2 | 4;
        const int FittedVertex = 1 | 8 | 16;
        if (polyline.Kind != RawPolylineKind.ThreeDimensional || !polyline.OrderReliable ||
            (polyline.Flags & FittedPolyline) != 0 || polyline.Vertices.Any(v =>
                (v.Flags & FittedVertex) != 0 || v.Bulge is { HasValue: true, Value: not 0 }))
            return Refuse(CadPlacementIssue.UnsupportedPolylineVariant, entity.Id,
                "The polyline variant does not provide analytic segments.");

        int count = polyline.Vertices.Length;
        int segments = count < 2 ? 0 : (polyline.Flags & 1) != 0 ? count : count - 1;
        if (segments == 0)
            return Refuse(CadPlacementIssue.InvalidCurve, entity.Id, "The polyline has no segment.");

        var tally = new CurveTally();
        for (int i = 0; i < segments; i++)
        {
            Checkpoint();
            Segment(entity, new(entity.Id.Entity, entity.Id.Path, i), polyline.Vertices[i].Point,
                polyline.Vertices[(i + 1) % count].Point, ref tally);
        }
        return tally.State;
    }

    // A straight segment between two owner-frame points.
    private void Segment(PlacedEntity entity, ImportEntityId id, RawPoint start, RawPoint end, ref CurveTally tally)
    {
        if (!IsFinite(start) || !IsFinite(end))
        {
            Reject(CadPlacementIssue.InvalidCurve, id, "The line has a non-finite point.", ref tally);
            return;
        }
        var a = entity.Placement.Point(BoundedVector.Exact(start));
        var b = entity.Placement.Point(BoundedVector.Exact(end));
        var direction = b - a;
        if (!a.IsFinite || !b.IsFinite || !direction.IsFinite)
        {
            Reject(CadPlacementIssue.NonFiniteResult, id, "The placed line is not finite.", ref tally);
            return;
        }
        Charge(PlacementCost.Line, id);
        if (direction.MayBeZero)
        {
            degenerate.Add(new PlacedLine(entity, id, true, a, b));
            Reject(CadPlacementIssue.DegenerateCurve, id, "The line endpoints cannot be told apart.", ref tally);
            return;
        }
        curves.Add(new PlacedLine(entity, id, false, a, b));
        tally.Verified++;
    }

    private void Reject(CadPlacementIssue issue, ImportEntityId id, string description, ref CurveTally tally)
    {
        Report(issue, id, description);
        tally.Refused++;
    }
}
