using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Curves;

internal sealed record CurveDerivationLimits(long Budget, int Depth = 64, Action? Checkpoint = null)
{
    internal static CurveDerivationLimits Default { get; } = new(64L << 20);
}

internal sealed class CurveDerivationRun(double tolerance, CurveDerivationLimits limits, CancellationToken token)
{
    // Charges include builder capacity and the immutable result. A segment retains one point and
    // three doubles. A spline split additionally allocates two arrays of bounded homogeneous controls.
    private const int ExactReferenceCost = 32;
    private const int ApproximationCost = 192;
    private const int SegmentCost = 160;
    private const int DiagnosticCost = 256;
    private const int BoundedControlCost = 64;
    private const int ArrayCost = 32;

    private sealed class BudgetExhausted(ImportEntityId subject) : Exception
    {
        internal ImportEntityId Subject { get; } = subject;
    }

    private readonly ImmutableArray<PlacedCurve>.Builder exact = ImmutableArray.CreateBuilder<PlacedCurve>();
    private readonly ImmutableArray<CadCurveApproximation>.Builder approximations = ImmutableArray.CreateBuilder<CadCurveApproximation>();
    private readonly ImmutableArray<CadCurveDiagnostic>.Builder diagnostics = ImmutableArray.CreateBuilder<CadCurveDiagnostic>();
    private long charged;
    private long working;

    internal static CadCurveDerivationResult Run(CadPlacementResult placement, double tolerance, CurveDerivationLimits limits,
        CancellationToken token)
    {
        var run = new CurveDerivationRun(tolerance, limits, token);
        try
        {
            run.Checkpoint();
            if (placement.Status == CadPlacementStatus.Cancelled)
                return Cancelled();
            if (placement.Status == CadPlacementStatus.Failed)
                return new(CadCurveDerivationStatus.Failed, [], [], [new(CadCurveIssue.PlacementFailed, null, "Placement failed.")]);

            foreach (var curve in placement.Curves)
            {
                run.Checkpoint();
                if (curve is PlacedConic { CircleRadius: null } general)
                    run.Derive(curve.Id, () => run.Conic(general));
                else
                {
                    run.Charge(ExactReferenceCost, curve.Id);
                    run.exact.Add(curve);
                }
            }

            foreach (var entity in placement.Entities)
            {
                run.Checkpoint();
                if (entity.State == PlacedEntityState.Deferred && entity.Source.Role == RawEntityRole.Drawing &&
                    entity.Source.Geometry is RawSpline spline)
                    run.Derive(entity.Id, () => run.Spline(entity, spline));
            }

            run.Checkpoint();
            var status = placement.Status == CadPlacementStatus.Partial || run.diagnostics.Count != 0
                ? CadCurveDerivationStatus.Partial : CadCurveDerivationStatus.Complete;
            var result = new CadCurveDerivationResult(status, run.exact.ToImmutable(), run.approximations.ToImmutable(),
                run.diagnostics.ToImmutable());
            token.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Cancelled();
        }
        catch (BudgetExhausted exhausted)
        {
            return new(CadCurveDerivationStatus.Failed, [], [],
                [new(CadCurveIssue.ResourceLimit, exhausted.Subject, "The curve derivation data budget was exceeded.")]);
        }
    }

    private static CadCurveDerivationResult Cancelled() =>
        new(CadCurveDerivationStatus.Cancelled, [], [], [new(CadCurveIssue.Cancelled, null, "Derivation was cancelled.")]);

    private void Checkpoint()
    {
        limits.Checkpoint?.Invoke();
        token.ThrowIfCancellationRequested();
    }

    private void Charge(long cost, ImportEntityId subject, bool temporary = false)
    {
        if (cost > limits.Budget - charged - working)
            throw new BudgetExhausted(subject);
        if (temporary)
            working += cost;
        else
            charged += cost;
    }

    private void Derive(ImportEntityId id, Func<CadCurveApproximation> derive)
    {
        long prior = charged;
        try
        {
            Charge(ApproximationCost, id);
            approximations.Add(derive());
        }
        catch (CurveRefusal refusal)
        {
            charged = prior;
            Charge(DiagnosticCost, id);
            diagnostics.Add(new(refusal.Issue, id, refusal.Message));
        }
    }

    private sealed class Approximation(PlacedPoint start)
    {
        private readonly ImmutableArray<PlacedPoint>.Builder nodes = ImmutableArray.CreateBuilder<PlacedPoint>();
        private readonly ImmutableArray<CadApproximationSegment>.Builder segments = ImmutableArray.CreateBuilder<CadApproximationSegment>();
        private double maximum;

        internal void Add(double a, double b, PlacedPoint end, double bound)
        {
            if (nodes.Count == 0)
                nodes.Add(start);
            nodes.Add(end);
            segments.Add(new(a, b, bound));
            maximum = Math.Max(maximum, bound);
        }

        internal CadCurveApproximation Finish(PlacedEntity entity, ImportEntityId id, bool isClosed) =>
            new(entity, id, isClosed, nodes.ToImmutable(), segments.ToImmutable(), maximum);
    }

    private void Retain(Approximation output, ImportEntityId id, double a, double b, PlacedPoint end, double bound)
    {
        Charge(SegmentCost, id);
        output.Add(a, b, end, bound);
    }

    private double SplitParameter(double a, double b, int depth)
    {
        double width = b - a;
        double middle = double.IsFinite(width) ? a + width * .5 : a * .5 + b * .5;
        if (depth >= limits.Depth || !(a < middle && middle < b))
            throw CurveRefusal.Precision("The tolerance cannot be proved within the parameter resolution and subdivision depth.");
        return middle;
    }

    private readonly record struct Sample(PlacedPoint Point, double Error);

    private CadCurveApproximation Conic(PlacedConic curve)
    {
        var shape = curve.Shape;
        var sweep = new Bounded(shape.Sweep, shape.SweepError);
        Dyadic widthBound = UpperAbsolute(sweep);
        Dyadic acceleration = (LengthBound(shape.U) + LengthBound(shape.V)) * widthBound * widthBound;

        var first = At(0, curve.Start);
        var last = At(1, curve.IsClosed ? first.Point : curve.End);
        var output = new Approximation(first.Point);
        Subdivide(0, 1, first, last, 0);
        return output.Finish(curve.Entity, curve.Id, curve.IsClosed);

        Sample At(double fraction, PlacedPoint? supplied = null)
        {
            Bounded angle = shape.StartParameter + sweep * fraction;
            if (Math.Abs(angle.Value) > Trigonometry.MaximumAngle)
            {
                // A wrapped Stage-4 interval may extend beyond the supported evaluation range by one turn.
                double turnError = 4 * Bounded.Add(Math.Abs(Trigonometry.QuarterTurnMiddle),
                    Bounded.Add(Math.Abs(Trigonometry.QuarterTurnLow), Trigonometry.QuarterTurnError));
                angle -= new Bounded(Math.CopySign(Math.Tau, angle.Value), turnError);
            }

            var (sin, cos) = Trigonometry.SinCos(angle.Value);
            var evaluated = shape.Center + shape.U * cos.Widen(angle.Error) + shape.V * sin.Widen(angle.Error);
            if (!evaluated.IsFinite)
                throw CurveRefusal.Precision("The conic point cannot be enclosed.");
            var point = supplied ?? evaluated.Point;
            var difference = evaluated - Exact(point);
            return new(point, difference.IsFinite ? RoundUp(LengthBound(difference)) : double.PositiveInfinity);
        }

        void Subdivide(double a, double b, Sample start, Sample end, int depth)
        {
            Checkpoint();
            Dyadic width = (Dyadic)b - a;
            // The theorem uses the second derivative in the normalized source parameter.
            double bound = RoundUp(acceleration * width * width * .125, Math.Max(start.Error, end.Error));
            if (bound <= tolerance && start.Point != end.Point)
            {
                Retain(output, curve.Id, a, b, end.Point, bound);
                return;
            }

            double middle = SplitParameter(a, b, depth);
            var midpoint = At(middle);
            Subdivide(a, middle, start, midpoint, depth + 1);
            Subdivide(middle, b, midpoint, end, depth + 1);
        }
    }

    private CadCurveApproximation Spline(PlacedEntity entity, RawSpline raw)
    {
        if (raw.ControlPoints.IsDefaultOrEmpty && !raw.FitPoints.IsDefaultOrEmpty)
            throw new CurveRefusal(CadCurveIssue.FitOnlyUnqualified, "Fit-only spline reconstruction has not been qualified.");

        var spline = SplineDefinition.Create(raw, Checkpoint);
        var first = spline.SourceEndpoint(atEnd: false);
        var last = spline.SourceEndpoint(atEnd: true);
        if (spline.IsClosed)
        {
            if (!IsExact(first) || !IsExact(last))
                throw CurveRefusal.Precision("The closure of the spline cannot be proved from its source endpoints.");
            if (first.Point != last.Point)
                throw new CurveRefusal(CadCurveIssue.InvalidSpline, "The closed spline has distinct source endpoints.");
        }

        var start = entity.Placement.Point(first);
        var end = spline.IsClosed ? start : entity.Placement.Point(last);
        if (!start.IsFinite || !end.IsFinite)
            throw CurveRefusal.Precision("The spline endpoints cannot be enclosed after placement.");
        var output = new Approximation(start.Point);
        PlacedPoint left = start.Point;
        int pieceCost = ArrayCost + (spline.Degree + 1) * BoundedControlCost;
        for (int span = spline.Degree; span < spline.ControlCount; span++)
        {
            Checkpoint();
            double a = spline.Knot(span), b = spline.Knot(span + 1);
            if (a == b)
                continue;
            Charge(pieceCost, entity.Id, temporary: true);
            try
            {
                var controls = spline.Bezier(span);
                var right = b == spline.End ? end.Point : SplineDefinition.Place(controls[^1], entity.Placement).Point;
                SubdivideSpline(output, entity, controls, a, b, left, right, 0, pieceCost);
                left = right;
            }
            finally
            {
                working -= pieceCost;
            }
        }

        return output.Finish(entity, entity.Id, spline.IsClosed);
    }

    private void SubdivideSpline(Approximation output, PlacedEntity entity, HomogeneousPoint[] controls,
        double a, double b, PlacedPoint start, PlacedPoint end, int depth, int pieceCost)
    {
        Checkpoint();
        var origin = Exact(start);
        var target = Exact(end);
        var chord = target - origin;
        double bound = 0;
        foreach (var control in controls)
        {
            var point = SplineDefinition.Place(control, entity.Placement);
            bound = Math.Max(bound, ChordDistance(point, origin, target, chord));
        }

        if (bound <= tolerance && start != end)
        {
            Retain(output, entity.Id, a, b, end, bound);
            return;
        }

        double middle = SplitParameter(a, b, depth);
        var fraction = SplineDefinition.ParameterFraction(middle, a, b);
        Charge(2L * pieceCost, entity.Id, temporary: true);
        try
        {
            var (left, right) = Split(controls, fraction);
            var point = SplineDefinition.Place(left[^1], entity.Placement).Point;
            SubdivideSpline(output, entity, left, a, middle, start, point, depth + 1, pieceCost);
            SubdivideSpline(output, entity, right, middle, b, point, end, depth + 1, pieceCost);
        }
        finally
        {
            working -= 2L * pieceCost;
        }
    }

    private static (HomogeneousPoint[] Left, HomogeneousPoint[] Right) Split(HomogeneousPoint[] source, Bounded fraction)
    {
        var left = new HomogeneousPoint[source.Length];
        var right = new HomogeneousPoint[source.Length];
        Span<HomogeneousPoint> work = stackalloc HomogeneousPoint[source.Length];
        source.CopyTo(work);
        left[0] = work[0];
        right[^1] = work[^1];
        for (int row = 1; row < work.Length; row++)
        {
            int remaining = work.Length - row;
            for (int i = 0; i < remaining; i++)
                work[i] = HomogeneousPoint.Blend(work[i], work[i + 1], fraction);
            left[row] = work[0];
            right[remaining - 1] = work[remaining - 1];
        }

        return (left, right);
    }

    private static double ChordDistance(BoundedVector point, BoundedVector origin, BoundedVector target, BoundedVector chord)
    {
        var offset = point - origin;
        double fraction = 0;
        if (chord.IsFinite && chord.Magnitude > 0)
        {
            int scale = -Math.ILogB(chord.Magnitude);
            var direction = chord.ScaleB(scale);
            double candidate = offset.ScaleB(scale).Dot(direction).Value / direction.Dot(direction).Value;
            if (!double.IsNaN(candidate))
                fraction = Math.Clamp(candidate, 0, 1);
        }

        // Any exact binary64 fraction in [0, 1] gives a witness on the finite chord.
        var difference = fraction == 0 ? offset : fraction == 1 ? point - target : offset - chord * fraction;
        return difference.IsFinite ? RoundUp(LengthBound(difference)) : double.PositiveInfinity;
    }

    private static bool IsExact(BoundedVector v) => v.X.Error == 0 && v.Y.Error == 0 && v.Z.Error == 0;
    private static BoundedVector Exact(PlacedPoint p) => new(p.X, p.Y, p.Z);

    // L1 bounds the Euclidean norm. Dyadics let products such as M * width^2 avoid intermediate overflow/underflow.
    private static Dyadic LengthBound(BoundedVector v) => UpperAbsolute(v.X) + UpperAbsolute(v.Y) + UpperAbsolute(v.Z);
    private static Dyadic UpperAbsolute(Bounded x) => (Dyadic)Math.Abs(x.Value) + x.Error;

    private static double RoundUp(Dyadic bound, double extra = 0)
    {
        if (!double.IsFinite(extra))
            return double.PositiveInfinity;
        bound += extra;
        double value = bound.ToDouble();
        return double.IsFinite(value) && bound.Exceeds(value) ? Math.BitIncrement(value) : value;
    }
}
