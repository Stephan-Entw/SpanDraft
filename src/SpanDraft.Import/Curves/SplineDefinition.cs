using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Curves;

internal sealed class SplineDefinition
{
    private readonly RawSpline raw;
    private readonly int weightScale;

    private SplineDefinition(RawSpline raw, int weightScale) => (this.raw, this.weightScale) = (raw, weightScale);

    internal int Degree => raw.Degree;
    internal int ControlCount => raw.ControlPoints.Length;
    internal double Start => raw.Knots[Degree];
    internal double End => raw.Knots[ControlCount];
    internal bool IsClosed => (raw.Flags.Value & 3) != 0;
    internal double Knot(int index) => raw.Knots[index];

    internal static SplineDefinition Create(RawSpline raw, Action? checkpoint = null)
    {
        if (raw.ControlPoints.IsDefault || raw.Knots.IsDefault)
            throw Invalid("The spline control or knot vector is unavailable.");
        int degree = raw.Degree, count = raw.ControlPoints.Length;
        if (degree is < 1 or > 11)
            throw new CurveRefusal(CadCurveIssue.UnsupportedSpline, "The spline degree must be between 1 and 11.");
        if (count <= degree || raw.Knots.Length != (long)count + degree + 1 || !raw.Flags.HasValue)
            throw Invalid("The spline control count, knot count or flags do not define its basis.");

        for (int i = 0; i < count; i++)
        {
            checkpoint?.Invoke();
            if (!BoundedVector.Exact(raw.ControlPoints[i]).IsFinite)
                throw Invalid("A spline control point is not finite.");
        }

        double start = raw.Knots[degree], end = raw.Knots[count];
        if (!(start < end))
            throw Invalid("The spline knot domain is empty or invalid.");

        double previous = double.NegativeInfinity;
        int multiplicity = 0;
        foreach (double knot in raw.Knots)
        {
            checkpoint?.Invoke();
            if (!double.IsFinite(knot) || knot < previous)
                throw Invalid("Spline knots must be finite and non-decreasing.");
            multiplicity = knot == previous ? multiplicity + 1 : 1;
            if (multiplicity > degree + 1)
                throw Invalid("A knot has multiplicity greater than the spline order.");
            if (knot > start && knot < end && multiplicity > degree)
                throw new CurveRefusal(CadCurveIssue.UnsupportedSpline, "An interior knot permits a jump in the curve.");
            previous = knot;
        }

        bool rational = (raw.Flags.Value & 4) != 0;
        if (raw.Weights.Presence == RawPresence.Unavailable || (rational && !raw.Weights.HasValue))
            throw Invalid("The spline weights are unavailable.");
        if (!raw.Weights.HasValue)
            return new(raw, 0);
        if (raw.Weights.Value.IsDefault || raw.Weights.Value.Length != count)
            throw Invalid("The spline weight count must match the control count.");

        double maximum = 0;
        foreach (double weight in raw.Weights.Value)
        {
            checkpoint?.Invoke();
            if (!double.IsFinite(weight) || (!rational && weight != 1))
                throw Invalid("The spline weights are not finite or disagree with the rational flag.");
            if (!(weight > 0))
                throw new CurveRefusal(CadCurveIssue.UnsupportedSpline, "Rational spline weights must be strictly positive.");
            maximum = Math.Max(maximum, weight);
        }

        // A common power of two does not change the rational curve. Keep weight products below the overflow range.
        int scale = rational ? -Math.ILogB(maximum) : 0;
        if (rational && Math.ScaleB(maximum, scale) > 1)
            scale--;
        return new(raw, scale);
    }

    internal static (SplineDefinition Definition, BoundedVector Start, BoundedVector End) PlaceSource(
        RawSpline raw, AffinePlacement placement, Action checkpoint)
    {
        var source = ValidateSource(raw, checkpoint);
        var (start, end) = source.PlaceEndpoints(placement);
        return (source.Definition, start, end);
    }

    internal static Source ValidateSource(RawSpline raw, Action checkpoint)
    {
        if (raw.ControlPoints.IsDefaultOrEmpty && !raw.FitPoints.IsDefaultOrEmpty)
        {
            FitSpline.Validate(raw, checkpoint);
            throw new CurveRefusal(CadCurveIssue.FitOnlyUnqualified, "The fit-only form awaits independent real-DWG geometry validation.");
        }

        var spline = Create(raw, checkpoint);
        var first = spline.SourceEndpoint(atEnd: false);
        var last = spline.SourceEndpoint(atEnd: true);
        if (spline.IsClosed)
        {
            if (!IsExact(first) || !IsExact(last))
                throw CurveRefusal.Precision("The closure of the spline cannot be proved from its source endpoints.");
            if (first.Point != last.Point)
                throw new CurveRefusal(CadCurveIssue.InvalidSpline, "The closed spline has distinct source endpoints.");
        }

        return new(spline, first, last);
    }

    internal sealed record Source(SplineDefinition Definition, BoundedVector First, BoundedVector Last)
    {
        internal (BoundedVector Start, BoundedVector End) PlaceEndpoints(AffinePlacement placement)
        {
            var start = placement.Point(First);
            var end = Definition.IsClosed ? start : placement.Point(Last);
            if (!start.IsFinite || !end.IsFinite)
                throw CurveRefusal.Precision("The spline endpoints cannot be enclosed after placement.");
            return (start, end);
        }
    }

    private static bool IsExact(BoundedVector v) => v.X.Error == 0 && v.Y.Error == 0 && v.Z.Error == 0;

    private static CurveRefusal Invalid(string message) => new(CadCurveIssue.InvalidSpline, message);

    internal BoundedVector Evaluate(double parameter, AffinePlacement placement)
    {
        if (!(parameter >= Start && parameter <= End))
            throw new ArgumentOutOfRangeException(nameof(parameter));
        int span = FindSpan(parameter);
        return Place(EvaluateBlossom(span, parameter, parameter, 0), placement);
    }

    internal BoundedVector SourceEndpoint(bool atEnd)
    {
        int span = FindSpan(atEnd ? End : Start);
        if (atEnd && Knot(ControlCount + Degree) == End)
            return BoundedVector.Exact(raw.ControlPoints[^1]);
        if (!atEnd && Knot(0) == Start)
            return BoundedVector.Exact(raw.ControlPoints[0]);
        double parameter = atEnd ? End : Start;
        return EvaluateBlossom(span, parameter, parameter, 0).Euclidean();
    }

    internal HomogeneousPoint[] Bezier(int span)
    {
        var controls = new HomogeneousPoint[Degree + 1];
        for (int i = 0; i <= Degree; i++)
            controls[i] = EvaluateBlossom(span, Knot(span), Knot(span + 1), i);
        return controls;
    }

    private int FindSpan(double parameter)
    {
        int first = Degree, last = ControlCount;
        bool atEnd = parameter == End;
        while (last - first > 1)
        {
            int middle = first + (last - first) / 2;
            if (Knot(middle) < parameter || (!atEnd && Knot(middle) == parameter))
                first = middle;
            else
                last = middle;
        }
        return first;
    }

    private HomogeneousPoint EvaluateBlossom(int span, double first, double last, int lastCount)
    {
        // De Boor with one argument per level. Repeating the span boundaries gives its Bézier controls.
        Span<HomogeneousPoint> work = stackalloc HomogeneousPoint[Degree + 1];
        for (int i = 0; i <= Degree; i++)
        {
            int index = span - Degree + i;
            Bounded weight = raw.Weights.HasValue ? ((Bounded)raw.Weights.Value[index]).ScaleB(weightScale) : 1;
            if (!weight.IsFinite || weight.Value <= weight.Error)
                throw CurveRefusal.Precision("The spline weights cannot be represented together with a positive lower bound.");
            var point = BoundedVector.Exact(raw.ControlPoints[index]);
            work[i] = new(weight == (Bounded)1 ? point : point * weight, weight);
        }

        for (int level = 1; level <= Degree; level++)
        {
            double t = level <= Degree - lastCount ? first : last;
            for (int i = Degree; i >= level; i--)
            {
                int index = span - Degree + i;
                var fraction = ParameterFraction(t, Knot(index), Knot(span + i + 1 - level));
                work[i] = HomogeneousPoint.Blend(work[i - 1], work[i], fraction);
            }
        }

        return work[Degree];
    }

    internal static Bounded ParameterFraction(double t, double start, double end)
    {
        if (t == start)
            return 0;
        if (t == end)
            return 1;
        Bounded a = start, b = end, x = t;
        if (!double.IsFinite(end - start))
            (a, b, x) = (a.ScaleB(-1), b.ScaleB(-1), x.ScaleB(-1));
        var width = b - a;
        if (width.MayBeZero)
            throw CurveRefusal.Precision("The parameter interval cannot be resolved.");
        return (x - a) / width;
    }

    internal static BoundedVector Place(HomogeneousPoint point, AffinePlacement placement)
    {
        var placed = placement.Point(point.Euclidean());
        return placed.IsFinite ? placed : throw CurveRefusal.Precision("The placed spline point cannot be enclosed.");
    }
}

internal readonly record struct HomogeneousPoint(BoundedVector Numerator, Bounded Weight)
{
    internal static HomogeneousPoint Blend(HomogeneousPoint a, HomogeneousPoint b, Bounded t)
    {
        if (t.Error == 0 && t.Value == 0)
            return a;
        if (t.Error == 0 && t.Value == 1)
            return b;
        var s = 1 - t;
        var weight = a.Weight == b.Weight && a.Weight.Error == 0 ? a.Weight : a.Weight * s + b.Weight * t;
        return new(a.Numerator * s + b.Numerator * t, weight);
    }

    internal BoundedVector Euclidean()
    {
        if (!Weight.IsFinite || Weight.Value <= Weight.Error)
            throw CurveRefusal.Precision("A homogeneous control weight is not provably positive.");
        var point = Weight == (Bounded)1 ? Numerator : new BoundedVector(Numerator.X / Weight, Numerator.Y / Weight, Numerator.Z / Weight);
        return point.IsFinite ? point : throw CurveRefusal.Precision("The spline point cannot be enclosed.");
    }
}

internal sealed class CurveRefusal(CadCurveIssue issue, string message) : Exception(message)
{
    internal CadCurveIssue Issue { get; } = issue;

    internal static CurveRefusal Precision(string message) => new(CadCurveIssue.InsufficientPrecision, message);
}
