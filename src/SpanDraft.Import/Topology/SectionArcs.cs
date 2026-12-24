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
        if (quarterOutput.TryGetValue(conic.Id, out var quarter))
            return new(joints[new(conic.Id, ImportEndpoint.Start)].Id,
                joints[new(conic.Id, ImportEndpoint.End)].Id, quarter, conic.Id, null);
        var shape = conic.Shape;
        var (center, centerError) = Project(shape.Center);
        var u = frame.BasisComponents(shape.U) with { Z = 0 };
        var v = frame.BasisComponents(shape.V) with { Z = 0 };
        var handedness = u.X * v.Y - u.Y * v.X;
        var radius = Conics.CircleRadius(shape.U, shape.V)!.Value * scale;
        if (!handedness.IsFinite || handedness.MayBeZero || !radius.IsFinite || radius.Value <= radius.Error)
            throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id);

        bool counterclockwise = (handedness.Value > 0) == (shape.SweepBounds.Value > 0);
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
        double aError = RadialError(aPoint);
        double bError = RadialError(bPoint);

        if (!shape.IsClosed)
        {
            if (aPoint == bPoint)
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id);
            var expected = EffectiveSweep(conic, start.Placed, end.Placed);
            var a = Vector(aPoint, center);
            var b = Vector(bPoint, center);
            var orientation = MeterCross(a, b);
            var dot = MeterDot(a, b);
            if (orientation.Sign == 0 && dot.Sign >= 0)
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id);
            int meterSide = orientation.Sign * (counterclockwise ? 1 : -1);
            int expectedSide = Sign(HalfTurn - expected);
            if (expectedSide != 0 && meterSide != 0 && expectedSide != meterSide)
                throw new Refusal(CadSectionImportIssue.ArcSweepChanged, conic.Id);
            if (expectedSide == 0 && dot.Sign >= 0)
                throw new Refusal(CadSectionImportIssue.ArcSweepChanged, conic.Id);
            // Bound angular motion from the two endpoint vector errors. The distance between unit vectors
            // is at most twice the error divided by their proved radial length. Angle <= pi/2 * chord.
            double endpointError = Math.Max(Bounded.Add(aError, start.Error), Bounded.Add(bError, end.Error));
            double radialFloor = Math.BitDecrement(radius.Value - radius.Error);
            double angleError = Bounded.Multiply(4, Math.BitIncrement(Bounded.Add(endpointError, centerError) / radialFloor));
            if (Sign(expected - angleError) != 1 || Sign(Trigonometry.FullTurn - expected - angleError) != 1)
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id);
        }

        // The circularity enclosure covers the difference between the two placed basis radii and
        // their lack of exact orthogonality. This is separate from the stored-point radial guard.
        var ux = u.Length() * scale;
        var vy = v.Length() * scale;
        var skew = (u.Dot(v) / u.Length()) * scale;
        double circleError = Bounded.Add(Up(ux - radius), Bounded.Add(Up(vy - radius), Up(skew)));
        double endpointsError = Math.Max(Bounded.Add(aError, start.Error), Bounded.Add(bError, end.Error));
        double bound = Bounded.Add(centerError, Bounded.Add(radius.Error,
            Bounded.Add(circleError, Bounded.Multiply(4, Bounded.Add(centerError, endpointsError)))));
        conversionBound = Math.Max(conversionBound, bound);
        return new(start.Id, end.Id, new(center, radius.Value, counterclockwise, shape.IsClosed), conic.Id, null);

        double RadialError(CadMeterPoint point)
        {
            var delta = new BoundedVector((Bounded)point.X - center.X, (Bounded)point.Y - center.Y, 0);
            var length = delta.Length();
            var discrepancy = Up(length - radius.Value);
            // The Core takes the radius from the start point. It accepts a larger difference far from the origin of the
            // section, but an arc beyond this limit goes to the certified approximation, whose topology proof is stronger.
            if (!length.IsFinite || length.MayBeZero ||
                discrepancy > Math.ScaleB(Math.Min(radius.Value, length.Value), -47))
                throw new Refusal(CadSectionImportIssue.InsufficientPrecision, conic.Id,
                    radialRepresentation: length.IsFinite && !length.MayBeZero && double.IsFinite(discrepancy));
            return discrepancy;
        }
    }

    private Bounded EffectiveSweep(PlacedConic conic, PlacedPoint start, PlacedPoint end)
    {
        var shape = conic.Shape;
        int direction = Sign(shape.SweepBounds);
        if (direction == 0)
            throw new Refusal(CadSectionImportIssue.ArcSweepChanged, conic.Id);
        var original = shape.SweepBounds * direction;
        bool startMoved = moved.Contains(new(conic.Id, ImportEndpoint.Start));
        bool endMoved = moved.Contains(new(conic.Id, ImportEndpoint.End));
        if (!startMoved && !endMoved)
            return original;
        var startDelta = startMoved ? Shift(shape.Start!.Value, start) * direction : 0;
        var endDelta = endMoved ? Shift(shape.End!.Value, end) * direction : 0;
        var result = original + endDelta - startDelta;
        int oldSide = Sign(HalfTurn - original), newSide = Sign(HalfTurn - result);
        if (!result.IsFinite || Sign(original - startDelta) != 1 || Sign(original + endDelta) != 1 ||
            Sign(result) != 1 || Sign(Trigonometry.FullTurn - result) != 1 || oldSide == 0 || oldSide != newSide)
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
