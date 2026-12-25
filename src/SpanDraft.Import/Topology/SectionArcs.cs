using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class SectionImportRun
{
    private static readonly Bounded HalfTurn = Trigonometry.FullTurn.ScaleB(-1);
    private static readonly Bounded QuarterTurn = Trigonometry.FullTurn.ScaleB(-2);

    private CadMeterSegment ExactSegment(PlacedCurve curve)
    {
        if (curve is PlacedLine line)
        {
            var a = joints[new(line.Id, ImportEndpoint.Start)];
            var b = joints[new(line.Id, ImportEndpoint.End)];
            foreach (var endpoint in (ReadOnlySpan<ImportEndpoint>)[ImportEndpoint.Start, ImportEndpoint.End])
            {
                var id = new ImportEndpointId(line.Id, endpoint);
                if (moved.Contains(id))
                    continue;
                var source = endpoint == ImportEndpoint.Start ? line.Start : line.End;
                var joint = joints[id];
                var displacement = Magnitudes(Exact(source) - Exact(joint.Placed));
                double physical = Up(((Dyadic)displacement.X.Value + displacement.Y.Value + displacement.Z.Value) * scale);
                conversionBound = Math.Max(conversionBound, Bounded.Add(joint.Error, physical));
            }
            return new(a.Id, b.Id, null, line.Id, null);
        }

        var conic = (PlacedConic)curve;
        var shape = conic.Shape;
        var (center, centerError) = Project(shape.Center);
        var u = frame.BasisComponents(shape.U) with { Z = 0 };
        var v = frame.BasisComponents(shape.V) with { Z = 0 };
        var handedness = u.X * v.Y - u.Y * v.X;
        var radius = Conics.CircleRadius(shape.U, shape.V)!.Value * scale;
        if (!handedness.IsFinite || handedness.MayBeZero || !radius.IsFinite || radius.Value <= radius.Error)
            throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id);

        bool counterclockwise = (handedness.Value > 0) == (shape.SweepBounds.Value > 0);
        var sourceRadius = radius;
        double refitError = 0;
        Joint start, end;
        if (shape.IsClosed)
        {
            var seam = shape.Center + shape.U;
            var (point, error) = Project(seam);
            start = end = new(AddPoint(point), seam.Point, error);
        }
        else
        {
            start = joints[new(conic.Id, ImportEndpoint.Start)];
            end = joints[new(conic.Id, ImportEndpoint.End)];
        }
        var aPoint = points[start.Id.Value];
        var bPoint = points[end.Id.Value];
        if (keepRoundedArcs && !shape.IsClosed && !(Fits(aPoint) && Fits(bPoint)))
        {
            bool repaired = moved.Contains(new(conic.Id, ImportEndpoint.Start)) || moved.Contains(new(conic.Id, ImportEndpoint.End));
            if (!repaired)
                refitError = Refit();
            else if (refittable.Contains(conic.Id))
            {
                // The limit holds for every point of the arc, not only for its ends. Beyond it the chords take over, whose
                // points move by no more than the ends.
                double displacement = Refit();
                if (!WithinRepairLimit(displacement))
                    throw new Refusal(CadSectionImportIssue.RepairLimitExceeded, conic.Id, radialRepresentation: true);
                refitBound = Math.Max(refitBound, displacement);
            }
        }
        double aError = RadialError(aPoint);
        double bError = RadialError(bPoint);

        if (!shape.IsClosed)
        {
            if (aPoint == bPoint)
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id);
            var expected = EffectiveSweep(conic, Moved(ImportEndpoint.Start, start), Moved(ImportEndpoint.End, end));
            var a = Vector(aPoint, center);
            var b = Vector(bPoint, center);
            var orientation = MeterCross(a, b);
            var dot = MeterDot(a, b);
            if (orientation.Sign == 0 && dot.Sign >= 0)
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id);
            // Bound angular motion from the two endpoint vector errors. The distance between unit vectors
            // is at most twice the error divided by their proved radial length. Angle <= pi/2 * chord.
            double endpointError = Math.Max(Bounded.Add(aError, start.Error), Bounded.Add(bError, end.Error));
            double radialFloor = Math.BitDecrement(radius.Value - radius.Error);
            double angleError = Bounded.Multiply(4, Math.BitIncrement(Bounded.Add(endpointError, centerError) / radialFloor));
            int meterSide = orientation.Sign * (counterclockwise ? 1 : -1);
            // At half a turn the rounded ends may lie on either side of the center. Then they have to face each other.
            int expectedSide = Sign((HalfTurn - expected).Widen(angleError));
            if (expectedSide != 0 && meterSide != 0 && expectedSide != meterSide)
                throw new Refusal(CadSectionImportIssue.ArcSweepChanged, conic.Id);
            if (expectedSide == 0 && dot.Sign >= 0)
                throw new Refusal(CadSectionImportIssue.ArcSweepChanged, conic.Id);
            if (Sign(expected - angleError) != 1 || Sign(Trigonometry.FullTurn - expected - angleError) != 1)
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id);
        }

        // The circularity enclosure covers the difference between the two placed basis radii and
        // their lack of exact orthogonality. This is separate from the stored-point radial guard.
        var ux = u.Length() * scale;
        var vy = v.Length() * scale;
        var skew = (u.Dot(v) / u.Length()) * scale;
        double circleError = Bounded.Add(Up(ux - sourceRadius), Bounded.Add(Up(vy - sourceRadius), Up(skew)));
        double endpointsError = Math.Max(Bounded.Add(aError, start.Error), Bounded.Add(bError, end.Error));
        double bound = Bounded.Add(Bounded.Add(centerError, refitError), Bounded.Add(radius.Error,
            Bounded.Add(circleError, Bounded.Multiply(4, Bounded.Add(centerError, endpointsError)))));
        conversionBound = Math.Max(conversionBound, bound);
        return new(start.Id, end.Id, new(center, radius.Value, counterclockwise, shape.IsClosed), conic.Id, null);

        PlacedPoint? Moved(ImportEndpoint endpoint, Joint joint) => moved.Contains(new(conic.Id, endpoint)) ? joint.Placed : null;

        double RadialError(CadMeterPoint point)
        {
            var (length, discrepancy) = Radial(point);
            if (!Fits(point))
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id,
                    radialRepresentation: length.IsFinite && !length.MayBeZero && double.IsFinite(discrepancy));
            return discrepancy;
        }

        // The Core compares the radii of both arc ends and allows 2^-46 of the largest coordinate or radius, but no more
        // than 2^-30 of the radius. Each end may use half of it, less the rounding of the radii computed there.
        bool Fits(CadMeterPoint point)
        {
            var (length, discrepancy) = Radial(point);
            if (!length.IsFinite || length.MayBeZero)
                return false;
            double reach = Math.Min(radius.Value, length.Value);
            if (discrepancy <= Math.ScaleB(reach, -47))
                return true;
            double coordinate = Math.Max(reach, Math.Max(Math.Abs(point.X), Math.Abs(point.Y)));
            if (!keepRoundedArcs || !(discrepancy <= Math.Min(Math.ScaleB(30 * coordinate, -52), Math.ScaleB(reach, -32))))
                return false;
            return keptRoundedArcs = true;
        }

        (Bounded Length, double Discrepancy) Radial(CadMeterPoint point)
        {
            var length = new BoundedVector((Bounded)point.X - center.X, (Bounded)point.Y - center.Y, 0).Length();
            return (length, Up(length - radius.Value));
        }

        // The similar arc through the stored end points, which differ from the source ends by rounding or by an approved
        // repair. An arc that was lengthened or shortened as well is taken with its new length on the source circle; returns a bound for the displacement of all its points. The similarity takes one pair of ends to the
        // other, so a point p of the source moves by at most (|p - b| da + |p - a| db) / |b - a| for the end displacements
        // da and db. The sum |p - a| + |p - b| is largest at the middle of the arc, which gives max(da, db) / cos(sweep / 4).
        // Either distance alone is at most the chord up to half a turn and the diameter beyond, which is sharper if only one
        // end moves. Beyond a factor of two, two thirds of a turn, the ends do not fix the arc well.
        double Refit()
        {
            PlacedPoint? first = lengthened.TryGetValue(new(conic.Id, ImportEndpoint.Start), out var at) ? at : null;
            PlacedPoint? last = lengthened.TryGetValue(new(conic.Id, ImportEndpoint.End), out at) ? at : null;
            var sweep = EffectiveSweep(conic, first, last);
            var (sine, cosine) = Enclosed(sweep.ScaleB(-1));
            var (_, quarter) = Enclosed(sweep.ScaleB(-2));
            if (Sign(sweep) != 1 || Sign(sine) != 1 || Sign(quarter - .5) != 1)
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id, radialRepresentation: true);
            var from = Meter(aPoint);
            var chord = Meter(bPoint) - from;
            var left = new BoundedVector(-chord.Y, chord.X, 0) * (counterclockwise ? .5 : -.5);
            var middle = from + chord * .5 + left * (cosine / sine);
            radius = chord.Length() * .5 / sine;
            if (!middle.IsFinite || !radius.IsFinite || radius.Value <= radius.Error)
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id, radialRepresentation: true);
            center = new(middle.X.Value, middle.Y.Value);
            centerError = Bounded.Add(middle.X.Error, middle.Y.Error);
            double atStart = Displacement(first is { } a ? Exact(a) : shape.Start!.Value, start), atEnd = Displacement(last is { } b ? Exact(b) : shape.End!.Value, end);
            Bounded reach = Sign(HalfTurn - sweep) == 1 ? 1 : (Bounded)1 / sine;
            keptRoundedArcs = true;
            return Math.Min(Up((Bounded)Math.Max(atStart, atEnd) / quarter), Up(((Bounded)atStart + atEnd) * reach));

            double Displacement(BoundedVector source, Joint joint) =>
                Up((Dyadic)CandidateRun.DistanceUpper(source - Exact(joint.Placed)) * scale);

            static (Bounded Sine, Bounded Cosine) Enclosed(Bounded angle)
            {
                var (sine, cosine) = Trigonometry.SinCos(angle.Value);
                return (sine.Widen(angle.Error), cosine.Widen(angle.Error));
            }
        }
    }

    private Bounded EffectiveSweep(PlacedConic conic, PlacedPoint? start, PlacedPoint? end)
    {
        var shape = conic.Shape;
        int direction = Sign(shape.SweepBounds);
        if (direction == 0)
            throw new Refusal(CadSectionImportIssue.ArcSweepChanged, conic.Id);
        var original = shape.SweepBounds * direction;
        if (start is null && end is null)
            return original;
        var startDelta = start is { } first ? Shift(shape.Start!.Value, first) * direction : 0;
        var endDelta = end is { } last ? Shift(shape.End!.Value, last) * direction : 0;
        var result = original + endDelta - startDelta;
        // Each shift is less than half a turn and unique, so the sweep stays known even if it passes half a turn. Both ends
        // together decide whether anything of the arc is left, because a short part of a divided arc can move as a whole.
        if (!result.IsFinite || Sign(result) != 1 || Sign(Trigonometry.FullTurn - result) != 1)
            throw new Refusal(CadSectionImportIssue.ArcSweepChanged, conic.Id);
        var radius = Conics.CircleRadius(shape.U, shape.V)!.Value;
        CheckRepairBound(Bounded.Multiply(Up(radius), Math.Max(Up(startDelta), Up(endDelta))), conic.Id);
        return result;

        Bounded Shift(BoundedVector from, PlacedPoint to)
        {
            // Compute the target parameter as a signed displacement from the original parameter.
            // atan2's principal branch gives the unique lift within a half turn of the original endpoint.
            var a = Radial(from);
            var b = Radial(Exact(to));
            var dot = a.X * b.X + a.Y * b.Y;
            var cross = a.X * b.Y - a.Y * b.X;
            if (Sign(dot) > 0)
                return Atan(cross / dot);
            int side = Sign(cross);
            if (side == 0)
                throw new Refusal(CadSectionImportIssue.ArcSweepChanged, conic.Id);
            return QuarterTurn * side - Atan(dot / cross);
        }

        BoundedVector Radial(BoundedVector point)
        {
            var radial = point - shape.Center;
            int exponent = -Math.ILogB(shape.U.Magnitude);
            radial = radial.ScaleB(exponent);
            return new(radial.Dot(shape.U.ScaleB(exponent)), radial.Dot(shape.V.ScaleB(exponent)), 0);
        }

        Bounded Atan(Bounded value)
        {
            if (!value.IsFinite)
                throw new Refusal(CadSectionImportIssue.ArcSweepChanged, conic.Id);
            return Trigonometry.ArcTangent(value.Value).Widen(value.Error);
        }
    }

    private static int Sign(Bounded value) => !value.IsFinite || value.MayBeZero ? 0 : Math.Sign(value.Value);
    private static (Dyadic X, Dyadic Y) Vector(CadMeterPoint end, CadMeterPoint start) =>
        ((Dyadic)end.X - start.X, (Dyadic)end.Y - start.Y);
    private static Dyadic MeterDot((Dyadic X, Dyadic Y) a, (Dyadic X, Dyadic Y) b) => a.X * b.X + a.Y * b.Y;
    private static Dyadic MeterCross((Dyadic X, Dyadic Y) a, (Dyadic X, Dyadic Y) b) => a.X * b.Y - a.Y * b.X;
}
