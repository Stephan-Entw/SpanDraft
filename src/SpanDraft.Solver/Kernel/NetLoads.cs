using System.Collections.Immutable;
using System.Numerics;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>The exact net intensity (N/m) at the two ends of one open event piece.</summary>
internal readonly record struct NetLinePiece(CandidateFraction Start, CandidateFraction End)
{
    internal bool IsZero => Start.IsZero && End.IsZero;
    internal CandidateFraction Change => End - Start;
}

/// <summary>
/// The exact net load description of a global bending beam in SI units (docs/NUMERICS.md#exact-net-loads-and-zero-proofs): the
/// point forces and couples summed per position, and per open event piece the sum of the affine intensities of every
/// original line load that covers it. Nothing is rounded and the saved loads are not changed; event positions and
/// identities are those of the original model. It also holds the two zero proofs that follow from these data and the
/// supports. The planar reference solver does not use it.
/// </summary>
internal sealed class NetLoads
{
    private readonly Dictionary<double, CandidateFraction> forces;
    private readonly Dictionary<double, CandidateFraction> moments;
    private readonly Dictionary<double, NetLinePiece> lines;

    private NetLoads(MechanicalPrimitives primitives, Dictionary<double, CandidateFraction> forces,
        Dictionary<double, CandidateFraction> moments, Dictionary<double, NetLinePiece> lines,
        ImmutableArray<(double Start, double End)> linePieces)
    {
        Primitives = primitives;
        this.forces = forces;
        this.moments = moments;
        this.lines = lines;
        LinePieces = linePieces;
    }

    /// <summary>The original loads, for the geometry checks that stay on them.</summary>
    internal MechanicalPrimitives Primitives { get; }

    /// <summary>The event pieces with a nonzero net intensity, ascending.</summary>
    internal ImmutableArray<(double Start, double End)> LinePieces { get; }

    internal IEnumerable<CandidateFraction> Forces => forces.Values;
    internal IEnumerable<CandidateFraction> Moments => moments.Values;

    /// <summary>True when every net force, couple and intensity is exactly zero.</summary>
    internal bool IsZero => forces.Count == 0 && moments.Count == 0 && lines.Count == 0;

    /// <summary>
    /// True when the net loads are not zero but do no work on any admissible displacement: no line load, every force on a
    /// rigid transverse restraint and every couple on a rigid rotational restraint. The stable beam's unique bending state
    /// is then exactly zero; the reactions oppose the loads.
    /// </summary>
    internal bool IsZeroBending { get; private init; }

    /// <summary>For a loaded beam, both bending moments vanish everywhere. Unlike IsZeroBending,
    /// the beam may have a nonzero piecewise affine displacement. Implies IsZeroShear.</summary>
    internal bool IsZeroMoment { get; private init; }

    /// <summary>
    /// True when statics or exact mechanical symmetry proves both shear components zero everywhere. The force
    /// reactions then oppose the forces of their station exactly.
    /// </summary>
    internal bool IsZeroShear { get; private init; }

    internal CandidateFraction Force(double position) => forces.GetValueOrDefault(position, CandidateFraction.Zero);

    internal CandidateFraction Moment(double position) => moments.GetValueOrDefault(position, CandidateFraction.Zero);

    /// <summary>The net intensity of the open event piece that starts at the position.</summary>
    internal NetLinePiece Line(double start) =>
        lines.GetValueOrDefault(start, new(CandidateFraction.Zero, CandidateFraction.Zero));

    internal static NetLoads Create(StationModel model, MechanicalPrimitives primitives, RegularInput? input = null, int zeroProofOperations = ZeroProofBudget.DefaultOperations)
    {
        ExactPositionComparer exact = ExactPositionComparer.Instance;
        var forces = new Dictionary<double, CandidateFraction>(exact);
        var moments = new Dictionary<double, CandidateFraction>(exact);
        var lines = new Dictionary<double, NetLinePiece>(exact);
        var linePieces = ImmutableArray.CreateBuilder<(double, double)>();
        // The line loads that cover the current piece; every load end is an event, so a load covers a piece or misses it.
        var active = new List<TransverseLineLoad>();
        ImmutableArray<EventStation> events = model.EventStations;
        for (int i = 0; i < events.Length; i++)
        {
            EventStation station = events[i];
            Add(forces, station.Position, station.PointForces.Select(f => f.Newtons));
            Add(moments, station.Position, station.PointMoments.Select(m => m.NewtonMeters));
            foreach (TransverseLineLoad ended in station.LineLoadEnds)
                active.Remove(ended);
            active.AddRange(station.LineLoadStarts);
            if (i + 1 == events.Length || active.Count == 0)
                continue;
            double end = events[i + 1].Position;
            var (intensity, change) = CoupledPiece.ExactIntensity(active, station.Position, end, 0);
            var piece = new NetLinePiece(intensity, intensity + change);
            if (piece.IsZero)
                continue;
            lines.Add(station.Position, piece);
            linePieces.Add((station.Position, end));
        }

        var supports = model.MechanicalStations.ToDictionary(s => s.Position, exact);
        bool loaded = forces.Count > 0 || moments.Count > 0 || lines.Count > 0;
        bool zeroBending = loaded && lines.Count == 0 &&
            forces.Keys.All(x => supports.TryGetValue(x, out MechanicalStation s) && s.RigidW) &&
            moments.Keys.All(x => supports.TryGetValue(x, out MechanicalStation s) && s.RigidTheta);
        int transverse = model.MechanicalStations.Count(s => s.ConstrainsW);
        bool zeroShear = loaded && lines.Count == 0 &&
            forces.Keys.All(x => supports.TryGetValue(x, out MechanicalStation s) && s.ConstrainsW) &&
            (transverse == 1 || transverse == 2 && !model.MechanicalStations.Any(s => s.ConstrainsTheta) &&
                moments.Values.Aggregate(CandidateFraction.Zero, (sum, c) => sum + c).IsZero);
        bool zeroMoment = zeroBending;
        if (loaded && !zeroBending && input is not null && lines.Count == 0 &&
            forces.Keys.All(x => supports.TryGetValue(x, out MechanicalStation s) && s.ConstrainsW))
        {
            // Cheap two-state proof first; a failed/budget-limited proof must not change the ordinary solve.
            zeroMoment = ZeroFieldProof.Moment(model, forces, moments, hasLine: false, maxOperations: zeroProofOperations) == ZeroProofResult.Proved;
            if (!zeroMoment && !zeroShear)
            {
                ZeroProofResult proof = ZeroFieldProof.Shear(model, input, forces, moments, hasLine: false, maxOperations: zeroProofOperations);
                zeroShear = proof == ZeroProofResult.Proved || proof == ZeroProofResult.BudgetExceeded &&
                    SymmetricZeroShear(model, input, forces, moments, lines);
            }
        }
        zeroShear |= zeroMoment;
        return new(primitives, forces, moments, lines, linePieces.ToImmutable())
        {
            IsZeroBending = zeroBending,
            IsZeroMoment = zeroMoment,
            IsZeroShear = zeroShear
        };

        static void Add(Dictionary<double, CandidateFraction> sums, double position, IEnumerable<double> values)
        {
            CandidateFraction sum = values.Aggregate(CandidateFraction.Zero, (s, v) => s + CandidateFraction.From(v));
            if (!sum.IsZero)
                sums.Add(position, sum);
        }
    }

    // Symmetry and equilibrium prove constant shear to be zero, without rounding reflected positions.
    private static bool SymmetricZeroShear(StationModel model, RegularInput input,
        Dictionary<double, CandidateFraction> forces, Dictionary<double, CandidateFraction> moments,
        Dictionary<double, NetLinePiece> lines)
    {
        if (lines.Count != 0 || input.Primitives.MomentReleases.Length != 0) return false;
        var stations = model.MechanicalStations;
        var left = stations[0]; var right = stations[^1];
        if (!left.RigidW || !right.RigidW || stations.Count(s => s.ConstrainsW) != 2 ||
            left.RigidTheta != right.RigidTheta || !ExactOrder.Equal(left.Springs.Rotational, right.Springs.Rotational) ||
            stations.Skip(1).SkipLast(1).Any(s => s.ConstrainsW || s.ConstrainsTheta || s.Release)) return false;
        BigInteger length = ExactUnits(input.Length);
        if (forces.Keys.Any(x => !ExactUnits(x).IsZero && ExactUnits(x) != length)) return false;
        var exactMoments = moments.ToDictionary(pair => ExactUnits(pair.Key), pair => pair.Value);
        foreach (var (position, value) in exactMoments)
            if (!(value + exactMoments.GetValueOrDefault(length - position, CandidateFraction.Zero)).IsZero) return false;

        var spans = input.Spans;
        // Preserve the earlier proof on a general-proof budget refusal. Linear merge of the
        // ascending original and reflected partitions; every positive overlap is checked.
        int i = 0, j = spans.Length - 1;
        while (i < spans.Length && j >= 0)
        {
            BigInteger endA = ExactUnits(spans[i].End), endB = length - ExactUnits(spans[j].Start);
            BigInteger start = BigInteger.Max(ExactUnits(spans[i].Start), length - ExactUnits(spans[j].End));
            BigInteger end = BigInteger.Min(endA, endB);
            if (start < end && i != j && !SameStiffness(input, i, j)) return false;
            if (endA <= endB) i++;
            if (endB <= endA) j--;
        }
        return true;
    }

    private static bool SameStiffness(RegularInput input, int i, int j)
    {
        if (input is InstalledMechanicalInput geometric)
        {
            var a = CoupledCompliance.Exact(geometric.Sections[i]);
            var b = CoupledCompliance.Exact(geometric.Sections[j]);
            return a.Nyy * b.D == b.Nyy * a.D && a.Nyz * b.D == b.Nyz * a.D &&
                a.Nzz * b.D == b.Nzz * a.D;
        }
        var sections = ((ManualCompatibleInput)input).Sections;
        return ExactUnits(sections[i].E) * ExactUnits(sections[i].VerticalSecondMoment) ==
            ExactUnits(sections[j].E) * ExactUnits(sections[j].VerticalSecondMoment);
    }

    /// <summary>
    /// The excitation of the net loads, sum |F| + sum |C| / L + integral |q| dx, which does not depend on how the loads are
    /// split: its binary exponent and the directed bounds of its mantissa. Zero net loads have no excitation.
    /// </summary>
    internal ExcitationBounds Excitation(double length)
    {
        if (IsZero)
            return default;
        CandidateFraction sum = ExcitationExact(length, null);
        long exponent = ExactExponent(sum.Numerator, sum.Denominator) + sum.Exponent;
        if (exponent is < int.MinValue / 4 or > int.MaxValue / 4)
            throw new NumericalRangeException("The excitation exponent exceeds the integer range.");
        CandidateFraction mantissa = sum with { Exponent = sum.Exponent - exponent };
        double upper = ExactBounds.RoundUp(mantissa);
        double lower = CandidateFraction.Compare(CandidateFraction.From(upper), mantissa) == 0
            ? upper : Math.BitDecrement(upper);
        return new((int)exponent, lower, upper);
    }
    internal CandidateFraction EffectiveExcitation(double length, StationModel model) => ExcitationExact(length, model);

    private CandidateFraction ExcitationExact(double length, StationModel? model)
    {
        var supports = model?.MechanicalStations.ToDictionary(s => s.Position, ExactPositionComparer.Instance);
        CandidateFraction sum = forces.Where(p => supports is null || !supports.TryGetValue(p.Key, out var station) || !station.RigidW)
            .Aggregate(CandidateFraction.Zero, (s, p) => s + p.Value.Abs());
        CandidateFraction couples = moments.Where(p => supports is null || !supports.TryGetValue(p.Key, out var station) || !station.RigidTheta)
            .Aggregate(CandidateFraction.Zero, (s, p) => s + p.Value.Abs());
        if (!couples.IsZero)
            sum += couples / CandidateFraction.From(length);
        foreach (var (a, b) in LinePieces)
        {
            NetLinePiece q = Line(a);
            CandidateFraction width = CandidateFraction.Units(ExactUnits(b) - ExactUnits(a), UnitExponent);
            // Without a sign change the trapezoid, otherwise the two triangles at the root.
            sum += q.Start.Sign * q.End.Sign >= 0
                ? width * (q.Start.Abs() + q.End.Abs()) / 2
                : width * (q.Start * q.Start + q.End * q.End) / (q.Start.Abs() + q.End.Abs()) / 2;
        }
        return sum;
    }

}

internal static class ExactBounds
{
    /// <summary>The smallest double not below a nonnegative exact value; a value above the finite range is refused.</summary>
    internal static double RoundUp(CandidateFraction value)
    {
        double rounded = value.Round();
        if (IsFinite(rounded) && CandidateFraction.Compare(CandidateFraction.From(rounded), value) < 0)
            rounded = Math.BitIncrement(rounded);
        if (!IsFinite(rounded))
            throw new NumericalRangeException("An exact load bound is outside the finite range.");
        return rounded;
    }

    /// <summary>A nonzero exact normalized load value under the normal range rule, as its once-rounded bounded value.</summary>
    internal static Bounded Load(CandidateFraction value, int exponent)
    {
        if (value.IsZero)
            return default;
        double rounded = ExactRange.RoundInRange(value.Numerator, value.Denominator, value.Exponent + exponent,
            "normalized net load");
        CandidateFraction scaled = value with { Exponent = value.Exponent + exponent };
        return CandidateFraction.Compare(CandidateFraction.From(rounded), scaled) == 0
            ? new(rounded)
            : new(rounded, ConversionError(Abs(rounded)), Math.BitIncrement(Abs(rounded)));
    }

    /// <summary>The bound u B + lambda of one conversion of an exact value of magnitude at most B.</summary>
    internal static double ConversionError(double bound) => Directed.Add(Directed.Multiply(U, bound, true), Lambda, true);
}

/// <summary>
/// One integrated net load P_p of one open event piece as an exact polynomial in the local SI distance s, already in
/// normalized units: coefficient k is Numerators[k] 2^Exponents[k] / Denominator. Every query evaluates it exactly and
/// rounds once. <see cref="Error"/> and <see cref="Magnitude"/> hold for every s of the closed piece, from the Bernstein
/// control values of the polynomial, so they serve as the uniform majorant of the piece.
/// </summary>
internal sealed record ExactLoadPolynomial(ImmutableArray<BigInteger> Numerators, ImmutableArray<long> Exponents,
    BigInteger Denominator, double Error, double Magnitude)
{
    private static readonly int[][] Binomial =
        [[1], [1, 1], [1, 2, 1], [1, 3, 3, 1], [1, 4, 6, 4, 1], [1, 5, 10, 10, 5, 1]];

    /// <summary>The identically zero polynomial: an exact zero value without any bound.</summary>
    private static readonly ExactLoadPolynomial Zero = new([], [], BigInteger.One, 0, 0);

    internal static ExactLoadPolynomial Create(IReadOnlyList<CandidateFraction> coefficients, CandidateFraction width,
        long scaleExponent)
    {
        if (coefficients.All(c => c.IsZero))
            return Zero;
        CandidateFraction[] scaled = [.. coefficients.Select(c => c.IsZero ? c : c with { Exponent = c.Exponent + scaleExponent })];
        int degree = scaled.Length - 1;
        // The Bernstein control values on t = s / width in [0, 1] enclose the polynomial by their convex hull.
        var powers = new CandidateFraction[degree + 1];
        CandidateFraction power = CandidateFraction.Units(BigInteger.One, 0);
        for (int k = 0; k <= degree; k++)
        {
            powers[k] = scaled[k] * power;
            power *= width;
        }
        CandidateFraction largest = CandidateFraction.Zero;
        for (int i = 0; i <= degree; i++)
        {
            CandidateFraction control = CandidateFraction.Zero;
            for (int k = 0; k <= i; k++)
                control += powers[k] * CandidateFraction.Units(Binomial[i][k], 0) / Binomial[degree][k];
            if (CandidateFraction.Compare(control.Abs(), largest) > 0)
                largest = control.Abs();
        }
        double bound = ExactBounds.RoundUp(largest);
        double error = ExactBounds.ConversionError(bound);
        double magnitude = Directed.Add(bound, error, true);
        if (!IsFinite(magnitude))
            throw new NumericalRangeException("The load integral bound is outside the finite range.");

        BigInteger denominator = scaled.Aggregate(BigInteger.One,
            (lcm, c) => lcm / BigInteger.GreatestCommonDivisor(lcm, c.Denominator) * c.Denominator);
        return new([.. scaled.Select(c => c.Numerator * (denominator / c.Denominator))],
            [.. scaled.Select(c => c.Exponent)], denominator, error, magnitude);
    }

    /// <summary>The value at s = distance 2^exponent, rounded once, with the uniform bounds of the piece.</summary>
    internal Bounded Evaluate(BigInteger distance, long exponent)
    {
        if (Numerators.IsEmpty)
            return default;
        long least = long.MaxValue;
        for (int k = 0; k < Numerators.Length; k++)
            if (!Numerators[k].IsZero && (k == 0 || !distance.IsZero))
                least = Math.Min(least, Exponents[k] + k * exponent);
        BigInteger sum = BigInteger.Zero, power = BigInteger.One;
        for (int k = 0; k < Numerators.Length; k++)
        {
            if (!Numerators[k].IsZero && (k == 0 || !distance.IsZero))
                sum += Numerators[k] * power << checked((int)(Exponents[k] + k * exponent - least));
            power *= distance;
        }
        return new(sum.IsZero ? 0 : RoundExact(sum, Denominator, least), Error, Magnitude);
    }
}

/// <summary>One open event piece of a mechanical interval: its integrals P1 to P4 and its normalized net intensity.</summary>
internal sealed record ExactLoadPiece(double Start, double End, ImmutableArray<ExactLoadPolynomial> Integrals,
    NetLinePiece Intensity);

/// <summary>
/// The integrated net loads of one mechanical interval. P1 to P4 start at zero at the interval start; loads at the
/// interval ends are station loads. An interior force adds to P1 and an interior couple subtracts from P2, with the field
/// side rules of the stations.
/// </summary>
internal sealed record ExactSegmentLoads(ImmutableArray<ExactLoadPiece> Pieces)
{
    /// <summary>The pieces of the interval whose ordered event positions are given, ends included.</summary>
    internal static ExactSegmentLoads Create(NetLoads net, IReadOnlyList<double> events, int lengthExponent,
        int forceExponent, int lineLoadExponent)
    {
        var pieces = ImmutableArray.CreateBuilder<ExactLoadPiece>(events.Count - 1);
        var start = new CandidateFraction[4];
        Array.Fill(start, CandidateFraction.Zero);
        for (int i = 0; i + 1 < events.Count; i++)
        {
            double a = events[i], b = events[i + 1];
            if (i > 0)
            {
                start[0] += net.Force(a);
                start[1] -= net.Moment(a);
            }
            CandidateFraction width = CandidateFraction.Units(ExactUnits(b) - ExactUnits(a), UnitExponent);
            NetLinePiece q = net.Line(a);
            CandidateFraction slope = q.Change.IsZero ? CandidateFraction.Zero : q.Change / width;
            var integrals = ImmutableArray.CreateBuilder<ExactLoadPolynomial>(4);
            var end = new CandidateFraction[4];
            for (int p = 1; p <= 4; p++)
            {
                // P_p(a + s) = sum_j P_j(a+) s^(p-j)/(p-j)! + q0 s^p/p! + d s^(p+1)/(p+1)!
                var c = new CandidateFraction[p + 2];
                for (int j = 1; j <= p; j++)
                    c[p - j] = start[j - 1] / Factorial(p - j);
                c[p] = q.Start / Factorial(p);
                c[p + 1] = slope / Factorial(p + 1);
                end[p - 1] = c.Reverse().Aggregate(CandidateFraction.Zero, (value, k) => value * width + k);
                // Normalized P_p = SI P_p 2^(e_F - (p - 1) l).
                integrals.Add(ExactLoadPolynomial.Create(c, width, forceExponent - (p - 1L) * lengthExponent));
            }
            pieces.Add(new(a, b, integrals.MoveToImmutable(), new(Scale(q.Start, lineLoadExponent),
                Scale(q.End, lineLoadExponent))));
            start = end;
        }
        return new(pieces.MoveToImmutable());

        static CandidateFraction Scale(CandidateFraction value, int exponent) =>
            value.IsZero ? value : value with { Exponent = value.Exponent + exponent };
        static int Factorial(int n) => n switch { 0 or 1 => 1, 2 => 2, 3 => 6, 4 => 24, _ => 120 };
    }

    internal Bounded Integral(double x, int p, FieldSide side)
    {
        if (!ExactOrder.Greater(x, Pieces[0].Start))
            return default;
        ExactLoadPiece piece = Pieces[IndexOf(x, side)];
        CandidateFraction s = CandidateFraction.Units(ExactUnits(x) - ExactUnits(piece.Start), UnitExponent);
        return piece.Integrals[p - 1].Evaluate(s.Numerator, s.Exponent);
    }

    /// <summary>The piece of a position: on a boundary the following one from the right, otherwise the preceding one.</summary>
    private int IndexOf(double x, FieldSide side)
    {
        int low = 0, high = Pieces.Length - 1;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            bool beyond = side == FieldSide.Right
                ? ExactOrder.GreaterOrEqual(x, Pieces[middle].End)
                : ExactOrder.Greater(x, Pieces[middle].End);
            if (beyond) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    /// <summary>The normalized net intensity of the event piece that contains [x0, x1].</summary>
    internal NetLinePiece Intensity(double x0, double x1)
    {
        ExactLoadPiece piece = Pieces[IndexOf(x0, FieldSide.Right)];
        KernelFailureException.Require(ExactOrder.LessOrEqual(piece.Start, x0) && ExactOrder.GreaterOrEqual(piece.End, x1));
        return piece.Intensity;
    }
}
