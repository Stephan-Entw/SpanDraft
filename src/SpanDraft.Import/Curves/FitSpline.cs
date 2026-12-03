using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Curves;

// The exact-interpolation candidates are available for qualification. The public derivation gate stays closed.
internal sealed class FitSpline(
    ImmutableArray<RawPoint> points, Bounded[] widths, BoundedVector[] derivatives, AffinePlacement placement)
{
    private const int ClosedPeriodicOrRational = 1 | 2 | 4;
    private const int ControlFrameVisible = 2;
    private const int FitPointsWithKnotMode = 1 | 8;

    internal int SpanCount => widths.Length;

    internal static bool Validate(RawSpline raw, Action checkpoint)
    {
        if (raw.Degree != 3 || !raw.Flags.HasValue || (raw.Flags.Value & ClosedPeriodicOrRational) != 0 ||
            !raw.ControlPoints.IsDefaultOrEmpty || !raw.Knots.IsDefaultOrEmpty ||
            raw.Weights.Presence != RawPresence.Missing)
            throw Unsupported("Only open cubic polynomial fit-only definitions are candidates.");
        if (raw.KnotParameterization != RawField<int>.Stored(0) ||
            raw.AdditionalFlags.Presence != RawPresence.Stored || (raw.AdditionalFlags.Value & ~ControlFrameVisible) != FitPointsWithKnotMode)
            throw Unsupported("The source does not establish a fit-point definition with chord parameterization.");
        if (raw.FitPoints.IsDefaultOrEmpty || raw.FitPoints.Length < 2)
            throw Invalid("The fit spline needs at least two points.");
        if (raw.FitTolerance.HasValue && (!double.IsFinite(raw.FitTolerance.Value) || raw.FitTolerance.Value < 0))
            throw Invalid("The fit tolerance is invalid.");

        bool natural = raw.StartTangent.Presence == RawPresence.Missing && raw.EndTangent.Presence == RawPresence.Missing;
        if (!natural && (!UsableTangent(raw.StartTangent) || !UsableTangent(raw.EndTangent)))
            throw Unsupported("The two endpoint tangents must both be absent or both be stored, finite and nonzero.");

        for (int i = 0; i < raw.FitPoints.Length; i++)
        {
            checkpoint();
            if (!BoundedVector.Exact(raw.FitPoints[i]).IsFinite)
                throw Invalid("A fit point is not finite.");
            if (i > 0 && raw.FitPoints[i] == raw.FitPoints[i - 1])
                throw Invalid("Consecutive fit points coincide and have no chord parameter interval.");
        }

        return !natural;
    }

    private static bool UsableTangent(RawField<RawVector> tangent) =>
        tangent.Presence == RawPresence.Stored && BoundedVector.Exact(tangent.Value) is { IsFinite: true, MayBeZero: false };

    private static CurveRefusal Unsupported(string message) => new(CadCurveIssue.UnsupportedFitOnly, message);
    private static CurveRefusal Invalid(string message) => new(CadCurveIssue.InvalidSpline, message);

    internal static FitSpline Reconstruct(PlacedEntity source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var raw = (RawSpline)source.Source.Geometry;
        var placement = source.Placement;
        bool clamped = Validate(raw, token.ThrowIfCancellationRequested);
        var points = raw.FitPoints;
        // Widths, forward coefficients and derivative rows cost up to 80 bytes per fit point plus array overhead.
        if (128L * points.Length > CurveDerivationLimits.Default.Budget)
            throw new CurveRefusal(CadCurveIssue.ResourceLimit, "The fit reconstruction data budget was exceeded.");

        var widths = new Bounded[points.Length - 1];
        var coefficients = new Bounded[points.Length];
        var derivatives = new BoundedVector[points.Length];
        for (int i = 0; i < widths.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var width = Offset(i).Length();
            RequirePositive(width);
            widths[i] = width;
        }

        for (int i = 0; i < points.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            bool first = i == 0, last = i == points.Length - 1;
            Bounded lower, upper, diagonal = 2;
            BoundedVector rhs;
            if (clamped && (first || last))
            {
                lower = upper = 0;
                diagonal = 1;
                // With unnormalized chord parameters the ezdxf reference's total-chord derivative scale is one.
                var tangent = first ? raw.StartTangent.Value : raw.EndTangent.Value;
                rhs = BoundedVector.Exact(tangent).Normalized() ??
                    throw CurveRefusal.Precision("The endpoint tangent direction cannot be enclosed.");
            }
            else if (first || last)
            {
                lower = first ? 0 : 1;
                upper = first ? 1 : 0;
                rhs = Secant(first ? 0 : i - 1) * 3;
            }
            else
            {
                var previous = widths[i - 1];
                var next = widths[i];
                var total = previous + next;
                if (!total.IsFinite)
                {
                    previous = previous.ScaleB(-1);
                    next = next.ScaleB(-1);
                    total = previous + next;
                }

                RequirePositive(total);
                lower = next / total;
                upper = previous / total;
                // Equality of the second derivatives at the common knot gives this tridiagonal row.
                rhs = (Secant(i - 1) * lower + Secant(i) * upper) * 3;
            }

            var pivot = first ? diagonal : diagonal - lower * coefficients[i - 1];
            RequirePositive(pivot);
            coefficients[i] = upper / pivot;
            derivatives[i] = Divide(first ? rhs : rhs - derivatives[i - 1] * lower, pivot);
        }

        for (int i = derivatives.Length - 2; i >= 0; i--)
        {
            token.ThrowIfCancellationRequested();
            derivatives[i] -= derivatives[i + 1] * coefficients[i];
            if (!derivatives[i].IsFinite)
                throw CurveRefusal.Precision("The fit derivative cannot be enclosed.");
        }

        token.ThrowIfCancellationRequested();
        return new(points, widths, derivatives, placement);

        BoundedVector Offset(int span)
        {
            var offset = BoundedVector.Exact(points[span + 1]) - BoundedVector.Exact(points[span]);
            return offset.IsFinite ? offset : throw CurveRefusal.Precision("The fit chord cannot be enclosed.");
        }

        BoundedVector Secant(int span) => Divide(Offset(span), widths[span]);
    }

    internal BoundedVector[] PlacedBezier(int span)
    {
        var a = BoundedVector.Exact(points[span]);
        var b = BoundedVector.Exact(points[span + 1]);
        var third = widths[span] / 3;
        BoundedVector[] controls =
        [
            placement.Point(a), placement.Point(a + derivatives[span] * third),
            placement.Point(b - derivatives[span + 1] * third), placement.Point(b),
        ];
        return Array.TrueForAll(controls, control => control.IsFinite) ? controls :
            throw CurveRefusal.Precision("The placed fit-spline controls cannot be enclosed.");
    }

    private static void RequirePositive(Bounded value)
    {
        if (!value.IsFinite || value.Value <= value.Error)
            throw CurveRefusal.Precision("A fit chord interval or elimination pivot is not provably positive.");
    }

    private static BoundedVector Divide(BoundedVector value, Bounded denominator)
    {
        var result = new BoundedVector(value.X / denominator, value.Y / denominator, value.Z / denominator);
        return result.IsFinite ? result : throw CurveRefusal.Precision("The fit derivative system cannot be enclosed.");
    }
}
