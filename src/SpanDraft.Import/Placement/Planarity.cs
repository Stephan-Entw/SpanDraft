using System.Collections.Immutable;

namespace SpanDraft.Import.Placement;

internal readonly record struct BoundedPlanePoint(Bounded X, Bounded Y)
{
    internal bool IsFinite => X.IsFinite && Y.IsFinite;
    internal PlaneCoordinate Point => new(X.Value, Y.Value);
}

// Coplanarity is decided with exact arithmetic on the computed points against their propagated bounds.
internal static class Planarity
{
    internal readonly record struct Witness(BoundedVector Point, ImportEntityId Curve);

    private readonly record struct Residual(Dyadic Deviation, Dyadic Allowance, Witness Witness);

    internal static CadPlaneProjectionResult Project(IReadOnlyList<PlacedCurve> curves)
    {
        if (curves.Count == 0)
            return Failure(CadPlaneStatus.Empty);
        var firstCurve = curves[0];
        ArgumentNullException.ThrowIfNull(firstCurve, nameof(curves));
        var space = firstCurve.Entity.Space;
        for (int i = 1; i < curves.Count; i++)
        {
            var curve = curves[i];
            ArgumentNullException.ThrowIfNull(curve, nameof(curves));
            if (curve.Entity.Space != space)
                return Failure(CadPlaneStatus.DifferentDrawingSpaces, new(curve.Id, 0, 0));
        }

        var witnesses = new List<Witness>();
        foreach (var curve in curves)
        {
            if (curve.IsDegenerate)
                return Failure(CadPlaneStatus.DegenerateInput, new(curve.Id, 0, 0));
            foreach (var point in curve is PlacedLine line
                ? [line.StartBounds, line.EndBounds] : ((PlacedConic)curve).Shape.PlaneWitnesses)
                witnesses.Add(new(point, curve.Id));
        }

        var (status, frame, evidence) = Prove(witnesses);
        return frame is { } proved ? Express(curves, proved.Origin, proved.Basis) : Failure(status, evidence);
    }

    internal readonly record struct ProvedFrame(BoundedVector Origin, ObjectBasis Basis)
    {
        internal CadPlaneFrame Frame => new(Origin.Point, Basis.X.Vector, Basis.Y.Vector, Basis.Z.Vector);
        internal BoundedVector Position(BoundedVector point) => BasisComponents(point - Origin);
        internal BoundedVector BasisComponents(BoundedVector vector) =>
            new(vector.Dot(Basis.X), vector.Dot(Basis.Y), vector.Dot(Basis.Z));
    }

    internal static (CadPlaneStatus Status, ProvedFrame? Frame, CadPlaneEvidence? Evidence) Prove(
        List<Witness> witnesses, Action? checkpoint = null)
    {
        if (witnesses.Count == 0)
            return (CadPlaneStatus.Empty, null, null);
        // The spanning points depend on values only, so the frame does not depend on the curve order.
        var origin = witnesses.Aggregate((best, next) =>
        {
            checkpoint?.Invoke();
            return Compare(next.Point, best.Point) < 0 ? next : best;
        }).Point;
        double extent = witnesses.Max(w =>
        {
            checkpoint?.Invoke();
            return Offset(w.Point, origin).Magnitude;
        });
        if (extent == 0)
            return (CadPlaneStatus.PlaneUndetermined, null, null);
        int scale = -Math.ILogB(extent);
        var first = Farthest(witnesses, point => SquaredLength(Offset(point, origin).ScaleB(scale)), checkpoint);
        var axis = Offset(first, origin).ScaleB(scale);
        var second = Farthest(witnesses, point => SquaredLength(Offset(point, origin).ScaleB(scale).Cross(axis)), checkpoint);

        var o = DyadicVector.Values(origin);
        var b = DyadicVector.Values(first) - o;
        var c = DyadicVector.Values(second) - o;
        var originError = DyadicVector.Errors(origin);
        var firstError = DyadicVector.Errors(first);
        var secondError = DyadicVector.Errors(second);
        var bError = firstError + originError;
        var cError = secondError + originError;
        var normal = b.Cross(c);
        var normalBound = b.Abs().CrossBound(bError, c.Abs(), cError);
        if (!normal.X.Abs().Exceeds(normalBound.X) && !normal.Y.Abs().Exceeds(normalBound.Y) &&
            !normal.Z.Abs().Exceeds(normalBound.Z))
            return (CadPlaneStatus.PlaneUndetermined, null, null);
        if (!Conics.IsPrecise(normalBound.Magnitude, b.Magnitude * c.Magnitude))
            return (CadPlaneStatus.InsufficientPrecision, null, null);

        Residual? outside = null, imprecise = null;
        foreach (var witness in witnesses)
        {
            checkpoint?.Invoke();
            var a = DyadicVector.Values(witness.Point) - o;
            var error = DyadicVector.Errors(witness.Point);
            var aError = error + originError;
            var ca = c.Cross(a);
            var ab = a.Cross(b);
            // The gradient of det(a, b, c) with respect to the four points, then the higher-order terms.
            var allowance = normal.Abs().Dot(error) + ca.Abs().Dot(firstError) + ab.Abs().Dot(secondError) +
                (normal + ca + ab).Abs().Dot(originError) +
                Triple(aError, bError, c.Abs()) + Triple(aError, b.Abs(), cError) +
                Triple(a.Abs(), bError, cError) + Triple(aError, bError, cError);
            var residual = new Residual(a.Dot(normal).Abs(), allowance, witness);
            if (residual.Deviation.Exceeds(allowance))
                outside = Worse(outside, residual, residual.Deviation, outside?.Deviation);
            else if (!Conics.IsPrecise(allowance, b.Magnitude * normal.Magnitude))
                imprecise = Worse(imprecise, residual, allowance, imprecise?.Allowance);
        }

        if (outside is { } offender)
            return (CadPlaneStatus.NotCoplanar, null, Evidence(offender));
        if (imprecise is { } vague)
            return (CadPlaneStatus.InsufficientPrecision, null, Evidence(vague));

        // The largest component is positive, with ties resolved in the order z, y, x.
        var magnitude = normal.Abs();
        var pivot = !magnitude.X.Exceeds(magnitude.Z) && !magnitude.Y.Exceeds(magnitude.Z) ? normal.Z
            : !magnitude.X.Exceeds(magnitude.Y) ? normal.Y : normal.X;
        if (pivot.Sign < 0)
            normal = new(-normal.X, -normal.Y, -normal.Z);
        if (ObjectBasis.FromNormal(normal, normalBound) is not { } basis)
            return (CadPlaneStatus.InsufficientPrecision, null, null);
        return (CadPlaneStatus.Projected, new(origin, basis), null);

        CadPlaneEvidence Evidence(Residual residual)
        {
            int shift = -normal.Magnitude.Order;
            double length = new BoundedVector(normal.X.ToDouble(shift), normal.Y.ToDouble(shift),
                normal.Z.ToDouble(shift)).Length().Value;
            return new(residual.Witness.Curve, residual.Deviation.ToDouble(shift) / length,
                residual.Allowance.ToDouble(shift) / length);
        }
    }

    private static CadPlaneProjectionResult Express(IReadOnlyList<PlacedCurve> curves, BoundedVector origin,
        ObjectBasis basis)
    {
        var projected = ImmutableArray.CreateBuilder<PlanarCurve>(curves.Count);
        bool finite = true;
        foreach (var curve in curves)
        {
            if (curve is PlacedLine line)
            {
                projected.Add(new PlanarLine(line, Position(line.StartBounds), Position(line.EndBounds)));
                continue;
            }
            var conic = (PlacedConic)curve;
            var shape = conic.Shape;
            projected.Add(new PlanarConic(conic, Position(shape.Center), Components(shape.U), Components(shape.V),
                shape.Start is { } start ? Position(start) : null, shape.End is { } end ? Position(end) : null));
        }
        if (!finite)
            return Failure(CadPlaneStatus.InsufficientPrecision);
        var frame = new CadPlaneFrame(origin.Point, basis.X.Vector, basis.Y.Vector, basis.Z.Vector);
        return new(CadPlaneStatus.Projected, frame, projected.ToImmutable(), null);

        BoundedPlanePoint Position(BoundedVector point) => Components(point - origin);

        BoundedPlanePoint Components(BoundedVector vector)
        {
            var result = new BoundedPlanePoint(vector.Dot(basis.X), vector.Dot(basis.Y));
            finite &= result.IsFinite;
            return result;
        }
    }

    private static CadPlaneProjectionResult Failure(CadPlaneStatus status, CadPlaneEvidence? evidence = null) =>
        new(status, null, [], evidence);

    private static Dyadic Triple(DyadicVector a, DyadicVector b, DyadicVector c) => a.Dot(b.Permanent(c));

    private static Residual Worse(Residual? current, Residual candidate, Dyadic size, Dyadic? currentSize) =>
        current is not { } best || size.Exceeds(currentSize!.Value) ||
        !currentSize.Value.Exceeds(size) && Compare(candidate.Witness.Point, best.Witness.Point) < 0
            ? candidate : best;

    // Half differences cannot overflow; they only rank points.
    private static BoundedVector Offset(BoundedVector point, BoundedVector origin) =>
        new(point.X.Value * 0.5 - origin.X.Value * 0.5, point.Y.Value * 0.5 - origin.Y.Value * 0.5,
            point.Z.Value * 0.5 - origin.Z.Value * 0.5);

    private static double SquaredLength(BoundedVector v) =>
        v.X.Value * v.X.Value + v.Y.Value * v.Y.Value + v.Z.Value * v.Z.Value;

    private static BoundedVector Farthest(List<Witness> witnesses, Func<BoundedVector, double> measure, Action? checkpoint)
    {
        var best = witnesses[0].Point;
        double distance = measure(best);
        foreach (var witness in witnesses)
        {
            checkpoint?.Invoke();
            double candidate = measure(witness.Point);
            if (candidate > distance || candidate == distance && Compare(witness.Point, best) < 0)
                (best, distance) = (witness.Point, candidate);
        }
        return best;
    }

    // Lexicographic by value, then by bound, so that equal values choose the same point in every order.
    private static int Compare(BoundedVector a, BoundedVector b)
    {
        int result = a.X.Value.CompareTo(b.X.Value);
        if (result == 0)
            result = a.Y.Value.CompareTo(b.Y.Value);
        if (result == 0)
            result = a.Z.Value.CompareTo(b.Z.Value);
        if (result == 0)
            result = a.X.Error.CompareTo(b.X.Error);
        if (result == 0)
            result = a.Y.Error.CompareTo(b.Y.Error);
        return result == 0 ? a.Z.Error.CompareTo(b.Z.Error) : result;
    }
}
