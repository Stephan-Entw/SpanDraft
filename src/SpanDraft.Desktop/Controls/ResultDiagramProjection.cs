using Avalonia;
using System.Globalization;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Layout;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Engineering;
using SpanDraft.Solver;

namespace SpanDraft.Desktop.Controls;

public enum ResultDiagramKind { TransverseDisplacement, ShearForce, BendingMoment }
public sealed record ResultDiagramPoint(Length Position, EvaluationSide Side, double Value, Point Screen, double SiValue);
public sealed record ResultDiagramJump(ResultDiagramPoint Left, ResultDiagramPoint Right);
public sealed record ResultDiagramTick(int Index, double ScreenY);
public enum ResultDiagramExtremumKind { Minimum, Maximum, MinimumAndMaximum }
public sealed record ResultDiagramMarker(ResultDiagramExtremumKind Kind, Length Position,
    EvaluationSide? Side, double Value, Point Screen, double SiValue);

/// <summary>Signed display-unit scale; normalization avoids overflowing a mixed-sign range.</summary>
public sealed class ResultDiagramScale
{
    private static readonly double[] PreferredMantissas = [1, 2, 2.5, 5];
    private readonly double _magnitude;
    private readonly double _normalizedStep;
    private readonly double _top;
    private readonly double _height;
    private readonly bool _zeroAtBottom;

    public ResultDiagramScale(double minimum, double maximum, double top, double height, bool zeroAtBottom = false)
    {
        if (!double.IsFinite(minimum)) throw new ArgumentOutOfRangeException(nameof(minimum));
        if (!double.IsFinite(maximum) || maximum < minimum) throw new ArgumentOutOfRangeException(nameof(maximum));
        if (!double.IsFinite(top)) throw new ArgumentOutOfRangeException(nameof(top));
        if (!double.IsFinite(height) || height <= 0 || !double.IsFinite(top + height))
            throw new ArgumentOutOfRangeException(nameof(height));
        Minimum = minimum;
        Maximum = maximum;
        _magnitude = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
        _top = top;
        _height = height;
        _zeroAtBottom = zeroAtBottom;
        if (IsZero) return;

        // Decompose before rescaling: 10^-324 is not representable as a double,
        // and subtracting large mixed-sign extrema could overflow.
        string scientific = _magnitude.ToString("E16", CultureInfo.InvariantCulture);
        int separator = scientific.IndexOf('E');
        double magnitudeMantissa = double.Parse(scientific.AsSpan(0, separator), CultureInfo.InvariantCulture);
        int magnitudeExponent = int.Parse(scientific.AsSpan(separator + 1), CultureInfo.InvariantCulture);
        double lower = Math.Min(0, minimum / _magnitude), upper = Math.Max(0, maximum / _magnitude);
        int targetTicks = (int)Math.Clamp(Math.Floor(height / 32) + 1, 2, 6);
        double desiredMantissa = magnitudeMantissa * ((upper - lower) / (targetTicks - 1));
        int exponent = magnitudeExponent;
        while (desiredMantissa < 1) { desiredMantissa *= 10; exponent--; }
        while (desiredMantissa >= 10) { desiredMantissa /= 10; exponent++; }
        int preferred = Array.FindIndex(PreferredMantissas, m => m >= desiredMantissa);
        if (preferred < 0) { preferred = 0; exponent++; }
        int minimumTicks = minimum < 0 && maximum > 0 ? 3 : 2;

        // A bounded candidate search, not an open-ended floating-point tick loop.
        for (int attempt = 0; attempt < 12; attempt++)
        {
            double mantissa = PreferredMantissas[preferred];
            double step = mantissa / magnitudeMantissa * Math.Pow(10, exponent - magnitudeExponent);
            int lowerIndex = (int)Math.Floor(lower / step), upperIndex = (int)Math.Ceiling(upper / step);
            // Preserve an arbitrarily small opposite-sign bound even if its
            // ratio to the larger extremum underflows during normalization.
            if (minimum < 0 && lowerIndex == 0) lowerIndex = -1;
            if (maximum > 0 && upperIndex == 0) upperIndex = 1;
            // Multiplication and division may round in opposite directions at
            // an exact step boundary. Check containment after rounding outward.
            if (lowerIndex * step > lower) lowerIndex--;
            if (upperIndex * step < upper) upperIndex++;
            int count = upperIndex - lowerIndex + 1;
            if (count <= 6 && (height / (count - 1) >= 28 || count <= minimumTicks))
            {
                StepMantissa = mantissa;
                StepExponent = exponent;
                LowerTickIndex = lowerIndex;
                UpperTickIndex = upperIndex;
                _normalizedStep = step;
                return;
            }
            if (++preferred == PreferredMantissas.Length) { preferred = 0; exponent++; }
        }
        throw new InvalidOperationException("Cannot construct a bounded diagram scale.");
    }

    public double Minimum { get; }
    public double Maximum { get; }
    public double StepMantissa { get; }
    public int StepExponent { get; }
    public int LowerTickIndex { get; }
    public int UpperTickIndex { get; }
    public bool IsZero => _magnitude == 0;
    public double ZeroY => TickY(0);
    public double ToScreen(double value)
    {
        if (IsZero || value == 0) return ZeroY;
        double lower = LowerTickIndex * _normalizedStep, upper = UpperTickIndex * _normalizedStep;
        return _top + (upper - value / _magnitude) / (upper - lower) * _height;
    }

    private double TickY(int index) => IsZero ? _top + (_zeroAtBottom ? _height : _height / 2) :
        _top + (UpperTickIndex - index) / (double)(UpperTickIndex - LowerTickIndex) * _height;

    public IReadOnlyList<ResultDiagramTick> Ticks()
    {
        return Enumerable.Range(LowerTickIndex, UpperTickIndex - LowerTickIndex + 1).Reverse()
            .Select(index => new ResultDiagramTick(index, TickY(index))).ToArray();
    }
}

/// <summary>Pure plotting projection of an existing solution and the editor's immutable mapping.</summary>
public sealed record ResultDiagramProjection(StationLayoutResult StationLayout, ResultDiagramScale Scale,
    IReadOnlyList<IReadOnlyList<ResultDiagramPoint>> Sections, IReadOnlyList<ResultDiagramJump> Jumps,
    IReadOnlyList<ResultDiagramTick> Ticks, IReadOnlyList<ResultDiagramMarker> Markers, UnitDefinition Unit)
{
    internal AxisTickFormatter TickFormatter { get; } = AxisTickFormatter.Create(
        Scale.LowerTickIndex, Scale.UpperTickIndex, Scale.StepMantissa, Scale.StepExponent);

    public const double MaximumSampleSpacing = 8;
    public const double MaximumChordError = 0.5;
    private const int MaximumDepth = 16;

    public static QuantityKind QuantityOf(ResultDiagramKind kind) => kind switch
    {
        ResultDiagramKind.TransverseDisplacement => QuantityKind.TransverseDisplacement,
        ResultDiagramKind.ShearForce => QuantityKind.TransverseForce,
        ResultDiagramKind.BendingMoment => QuantityKind.Moment,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static ResultDiagramProjection Create(BeamSolution solution, ResultDiagramKind kind,
        StationLayoutResult layout, double plotTop, double plotHeight, UnitProfile? profile = null,
        ResultPlane plane = ResultPlane.Xz, CertifiedResultantMaxima? resultants = null) =>
        CreateProjection(solution, kind, layout, plotTop, plotHeight, profile, plane, resultants, 0, 0);

    private static ResultDiagramProjection CreateProjection(BeamSolution solution, ResultDiagramKind kind,
        StationLayoutResult layout, double plotTop, double plotHeight, UnitProfile? profile,
        ResultPlane plane, CertifiedResultantMaxima? resultants, double scaleFloor, int scalePass)
    {
        ArgumentNullException.ThrowIfNull(solution);
        ArgumentNullException.ThrowIfNull(layout);
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        if (!double.IsFinite(plotTop) || !double.IsFinite(plotHeight) || plotHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(plotHeight));

        var extrema = plane == ResultPlane.Xy ? solution.LateralExtrema
            ?? throw new ArgumentException("Lateral diagrams require installed geometry.", nameof(plane)) : solution.Extrema;
        var unit = (profile ?? UnitProfile.Default)[QuantityOf(kind)];
        bool isResultant = plane == ResultPlane.Resultant;
        if (isResultant && resultants is null)
            throw new ArgumentException("The resultant diagram requires engineering maxima.", nameof(resultants));
        (double minimumSi, double maximumSi, Length minimumPosition, Length maximumPosition,
            EvaluationSide? minimumSide, EvaluationSide? maximumSide) = (kind, isResultant) switch
        {
            (ResultDiagramKind.TransverseDisplacement, true) => (0, resultants!.Displacement.Value.Meters,
                default, resultants.Displacement.Position, null, resultants.Displacement.Side),
            (ResultDiagramKind.ShearForce, true) => (0, resultants!.ShearForce.Value.Newtons,
                default, resultants.ShearForce.Position, null, resultants.ShearForce.Side),
            (ResultDiagramKind.BendingMoment, true) => (0, resultants!.BendingMoment.Value.NewtonMeters,
                default, resultants.BendingMoment.Position, null, resultants.BendingMoment.Side),
            (ResultDiagramKind.TransverseDisplacement, _) => Range(extrema.MinimumTransverseDisplacement,
                extrema.MaximumTransverseDisplacement, value => value.Meters),
            (ResultDiagramKind.ShearForce, _) => Range(extrema.MinimumShearForce,
                extrema.MaximumShearForce, value => value.Newtons),
            _ => Range(extrema.MinimumBendingMoment, extrema.MaximumBendingMoment, value => value.NewtonMeters)
        };
        static (double, double, Length, Length, EvaluationSide?, EvaluationSide?) Range<T>(
            BeamExtremum<T> min, BeamExtremum<T> max, Func<T, double> scalar) =>
            (scalar(min.Value), scalar(max.Value), min.Position, max.Position, min.Side, max.Side);
        // A negligible opposite-sign roundoff tail must not reserve an entire nice-tick interval.
        // Keep genuinely small diagrams and all original samples/analytic extrema intact.
        double plotMinimum = minimumSi < 0 && maximumSi > 0 && -minimumSi < ResultDiagramRegions.ZeroTolerance
            && -minimumSi / maximumSi < 1e-12 ? 0 : minimumSi;
        double plotMaximum = maximumSi > 0 && minimumSi < 0 && maximumSi < ResultDiagramRegions.ZeroTolerance
            && maximumSi / -minimumSi < 1e-12 ? 0 : Math.Max(maximumSi, scaleFloor);
        var scale = new ResultDiagramScale(unit.FromSi(plotMinimum), unit.FromSi(plotMaximum), plotTop, plotHeight, isResultant);
        // Keep the solver's selected representative and side, including zeros and ties.
        // The analytic value places the dot on the corresponding one-sided limit.
        bool isConstant = minimumSi == maximumSi;
        ResultDiagramMarker[] markers = isResultant ? [Marker(ResultDiagramExtremumKind.Maximum, maximumPosition, maximumSide, maximumSi)] : isConstant
            ? [Marker(ResultDiagramExtremumKind.MinimumAndMaximum, minimumPosition, minimumSide, minimumSi)]
            : [Marker(ResultDiagramExtremumKind.Minimum, minimumPosition, minimumSide, minimumSi),
               Marker(ResultDiagramExtremumKind.Maximum, maximumPosition, maximumSide, maximumSi)];
        var sections = new List<IReadOnlyList<ResultDiagramPoint>>();
        var jumps = new List<ResultDiagramJump>();
        // Exact positions only: close but distinct physical stations must remain distinct.
        var breaks = layout.Stations.Select(s => s.PhysicalX)
            .Concat([minimumPosition.Meters, maximumPosition.Meters]).Distinct().Order().ToArray();
        for (int i = 0; i < solution.Nodes.Count - 1; i++)
        {
            double start = solution.Nodes[i].Position.Meters, end = solution.Nodes[i + 1].Position.Meters;
            var positions = new[] { start }.Concat(breaks.Where(x => x > start && x < end)).Append(end).ToArray();
            for (int j = 0; j < positions.Length - 1; j++)
            {
                var left = Evaluate(positions[j], EvaluationSide.Right);
                var right = Evaluate(positions[j + 1], EvaluationSide.Left);
                var points = new List<ResultDiagramPoint> { left };
                Subdivide(left, right, points, 0);
                sections.Add(points.AsReadOnly());
            }
            if (i + 1 < solution.Nodes.Count - 1 && CanJump(i + 1))
            {
                var left = Evaluate(end, EvaluationSide.Left);
                var right = Evaluate(end, EvaluationSide.Right);
                if (left.SiValue != right.SiValue) jumps.Add(new(left, right));
            }
        }
        // The certified witness is nominal; sampled one-sided values may slightly exceed it.
        // Reproject with the observed extent without presenting a certificate bound as a value.
        if (isResultant)
        {
            double observed = sections.SelectMany(section => section).Max(point => point.SiValue);
            if (observed > plotMaximum && scalePass < 3)
                return CreateProjection(solution, kind, layout, plotTop, plotHeight, profile, plane, resultants,
                    observed, scalePass + 1);
            if (observed > plotMaximum)
            {
                scale = new ResultDiagramScale(0, unit.FromSi(observed), plotTop, plotHeight, true);
                ResultDiagramPoint Rescale(ResultDiagramPoint point) => point with
                    { Screen = new(point.Screen.X, scale.ToScreen(point.Value)) };
                sections = sections.Select(section => (IReadOnlyList<ResultDiagramPoint>)section.Select(Rescale).ToArray()).ToList();
                jumps = jumps.Select(jump => new ResultDiagramJump(Rescale(jump.Left), Rescale(jump.Right))).ToList();
                markers = [Marker(ResultDiagramExtremumKind.Maximum, maximumPosition, maximumSide, maximumSi)];
            }
        }
        return new(layout, scale, sections.AsReadOnly(), jumps.AsReadOnly(), scale.Ticks(), Array.AsReadOnly(markers), unit);

        ResultDiagramMarker Marker(ResultDiagramExtremumKind markerKind, Length position, EvaluationSide? side, double siValue)
        {
            double value = unit.FromSi(siValue);
            return new(markerKind, position, side, value,
                new(layout.Transform.PhysicalToScreen(position.Meters), scale.ToScreen(value)), siValue);
        }

        ResultDiagramPoint Evaluate(double x, EvaluationSide side)
        {
            var position = Length.FromMeters(x);
            var result = solution.EvaluateAt(position, side);
            double wz = result.TransverseDisplacement.Meters;
            double siValue = (kind, plane) switch
            {
                (ResultDiagramKind.TransverseDisplacement, ResultPlane.Xz) => wz,
                (ResultDiagramKind.TransverseDisplacement, ResultPlane.Xy) => result.DisplacementY!.Value.Meters,
                (_, ResultPlane.Resultant) => EditorViewModel.ResultantValue(result, kind),
                (ResultDiagramKind.ShearForce, ResultPlane.Xz) => result.ShearForce.Newtons,
                (ResultDiagramKind.ShearForce, ResultPlane.Xy) => result.ShearForceY!.Value.Newtons,
                (ResultDiagramKind.BendingMoment, ResultPlane.Xz) => result.BendingMoment.NewtonMeters,
                (ResultDiagramKind.BendingMoment, ResultPlane.Xy) => result.BendingMomentZ!.Value.NewtonMeters,
                _ => throw new ArgumentOutOfRangeException(nameof(plane))
            };
            double value = unit.FromSi(siValue);
            return new(position, side, value, new(layout.Transform.PhysicalToScreen(x), scale.ToScreen(value)), siValue);
        }

        bool CanJump(int nodeIndex)
        {
            var node = solution.Nodes[nodeIndex];
            bool lateralJump = kind switch
            {
                ResultDiagramKind.ShearForce => node.ReactionForceY is { Newtons: not 0 },
                ResultDiagramKind.BendingMoment => node.ReactionMomentZ is { NewtonMeters: not 0 },
                _ => false
            };
            if (plane == ResultPlane.Xy || plane == ResultPlane.Resultant && lateralJump)
                return lateralJump;
            // Only classify discontinuities here; their values always come from EvaluateAt.
            // UDL boundaries alone cannot create jump lines from numerical residuals.
            return kind switch
            {
                ResultDiagramKind.ShearForce => node.ReactionY is { Newtons: not 0 }
                    || solution.Beam.Loads.OfType<PointForce>().Any(l => l.Position == node.Position),
                ResultDiagramKind.BendingMoment => node.ReactionMoment is { NewtonMeters: not 0 }
                    || solution.Beam.Loads.OfType<PointMoment>().Any(l => l.Position == node.Position),
                _ => false
            };
        }

        void Subdivide(ResultDiagramPoint left, ResultDiagramPoint right, List<ResultDiagramPoint> points, int depth)
        {
            double span = right.Position.Meters - left.Position.Meters;
            double midpoint = left.Position.Meters + span / 2;
            if (depth == MaximumDepth || midpoint <= left.Position.Meters || midpoint >= right.Position.Meters)
            {
                points.Add(right);
                return;
            }
            var middle = Evaluate(midpoint, EvaluationSide.Right);
            bool refine = right.Screen.X - left.Screen.X > MaximumSampleSpacing;
            foreach (double fraction in new[] { 0.25, 0.5, 0.75 })
            {
                double x = left.Position.Meters + span * fraction;
                if (x <= left.Position.Meters || x >= right.Position.Meters) continue;
                var probe = fraction == 0.5 ? middle : Evaluate(x, EvaluationSide.Right);
                double t = (probe.Screen.X - left.Screen.X) / (right.Screen.X - left.Screen.X);
                double chord = left.Screen.Y + (right.Screen.Y - left.Screen.Y) * t;
                refine |= Math.Abs(probe.Screen.Y - chord) > MaximumChordError;
            }
            if (refine)
            {
                Subdivide(left, middle, points, depth + 1);
                Subdivide(middle, right, points, depth + 1);
            }
            else points.Add(right);
        }
    }
}
