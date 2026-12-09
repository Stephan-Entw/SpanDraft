using System.Collections.Immutable;
using static System.BitConverter;

namespace SpanDraft.Solver.Kernel;

// Internal accuracy policy for ordinary engineering values, independent of display units and rounding.
internal static class EngineeringAccuracy
{
    internal static readonly CandidateFraction One = CandidateFraction.Units(1, 0);
    internal static readonly CandidateFraction Tau = One / 100_000_000;
    internal static readonly CandidateFraction OneMinusTau = One - Tau;
    internal static CandidateFraction Q(double x) => CandidateFraction.From(x);
    internal static CandidateFraction Max(CandidateFraction a, CandidateFraction b) =>
        CandidateFraction.Compare(a, b) >= 0 ? a : b;
    internal static CandidateFraction Min(CandidateFraction a, CandidateFraction b) =>
        CandidateFraction.Compare(a, b) <= 0 ? a : b;
    internal static bool Le(CandidateFraction a, CandidateFraction b) => CandidateFraction.Compare(a, b) <= 0;
    internal static CandidateFraction Error(CandidateFraction value, CandidateFraction low, CandidateFraction high) =>
        Max((value - low).Abs(), (high - value).Abs());

    internal static bool RelativeMaximum(double value, double lower, double upper)
    {
        if (!Binary64.IsFinite(value) || !Binary64.IsFinite(lower) || !Binary64.IsFinite(upper)) return false;
        var v = Q(value); var l = Q(lower); var u = Q(upper);
        if (v.Sign < 0 || l.Sign < 0 || !Le(l, u)) return false;
        return u.IsZero ? v.IsZero : l.Sign > 0 && Le(Error(v, l, u), Tau * l);
    }

    internal static bool MixedMaximum(double value, double lower, double upper, CandidateFraction scale)
    {
        if (!Binary64.IsFinite(value) || !Binary64.IsFinite(lower) || !Binary64.IsFinite(upper)) return false;
        var v = Q(value); var l = Q(lower); var u = Q(upper);
        if (v.Sign < 0 || l.Sign < 0 || !Le(l, u) || scale.Sign < 0) return false;
        if (u.IsZero) return v.IsZero;
        if (v.IsZero) return false;
        var budget = Tau * Max(l, scale);
        return Le(u - l, budget) && Le(Error(v, l, u), budget);
    }

    // sqrt(U2) <= (1 + tau) sqrt(L2), including the exact-zero case.
    internal static bool RelativeWitness(ResultantCertificate c) =>
        Le(c.UpperSquared, c.LowerSquared * (One + Tau) * (One + Tau));

    internal static (double Lower, double Upper) Magnitude(double lt, double ut, double lc, double uc) =>
        (ExactOrder.Max(ExactOrder.Max(0, lt), Binary64.Negate(uc)),
         ExactOrder.Max(ExactOrder.Max(0, ut), Binary64.Negate(lc)));

    // Select a real witness by its proved lower magnitude, not by an upper bound or a noisy nominal value.
    internal static bool PreferTension(double lt, double uc, double xt, FieldSide st, double xc, FieldSide sc)
    {
        int order = ExactOrder.Compare(ExactOrder.Max(0, lt), ExactOrder.Max(0, Binary64.Negate(uc)));
        if (order != 0) return order > 0;
        order = ExactOrder.Compare(xt, xc);
        return order != 0 ? order < 0 : Rank(st) <= Rank(sc);
        static int Rank(FieldSide side) => side == FieldSide.Left ? 0 : side == FieldSide.Right ? 1 : 2;
    }

    internal static double LowerSafety(double strength, double upper)
    {
        if (Binary64.IsZero(upper)) return double.PositiveInfinity;
        CandidateFraction quotient = Q(strength) / Q(upper);
        if (CandidateFraction.Compare(quotient, Q(double.MaxValue)) >= 0) return double.MaxValue;
        double rounded = quotient.Round();
        return CandidateFraction.Compare(Q(rounded), quotient) > 0
            ? UInt64BitsToDouble(DoubleToUInt64Bits(rounded) - 1) : rounded;
    }

    internal sealed record MagnitudeValue(double Lower, double Upper, double Value, bool Tensile, double Safety);
    internal sealed record StressQuality(ImmutableArray<MagnitudeValue> Segments, int MaximumStressIndex,
        int GoverningIndex, CandidateFraction StressLower, CandidateFraction StressUpper,
        CandidateFraction UtilizationLower, CandidateFraction UtilizationUpper, bool Accepted);

    internal static StressQuality Assess(IReadOnlyList<SegmentBendingStress> stresses, IReadOnlyList<double> strengths)
    {
        KernelFailureException.Require(stresses.Count > 0 && stresses.Count == strengths.Count);
        var values = ImmutableArray.CreateBuilder<MagnitudeValue>(stresses.Count);
        CandidateFraction ls = CandidateFraction.Zero, us = ls, lu = ls, uu = ls;
        int largest = 0, governing = 0;
        for (int i = 0; i < stresses.Count; i++)
        {
            var t = stresses[i].MaximumTensileStress;
            var c = stresses[i].MinimumCompressiveStress;
            var (low, high) = Magnitude(t.LowerBound, t.UpperBound, c.LowerBound, c.UpperBound);
            bool tensile = PreferTension(t.LowerBound, c.UpperBound, t.Position, t.Side, c.Position, c.Side);
            // Magnitude of the actual nominal stress at the selected witness; never use the upper bound as a value.
            double value = UInt64BitsToDouble(DoubleToUInt64Bits(tensile ? t.Value : c.Value) & 0x7fff_ffff_ffff_ffffUL);
            var r = Q(strengths[i]); var l = Q(low); var u = Q(high);
            KernelFailureException.Require(r.Sign > 0 && l.Sign >= 0 && Le(l, u));
            values.Add(new(low, high, value, tensile, LowerSafety(strengths[i], high)));
            ls = Max(ls, l); us = Max(us, u); lu = Max(lu, l / r);
            if (i == 0 || CandidateFraction.Compare(u / r, uu) > 0) { uu = u / r; governing = i; }
            if (i == 0 || ExactOrder.Compare(value, values[largest].Value) > 0) largest = i;
        }
        var result = values.MoveToImmutable();
        bool accepted;
        if (us.IsZero)
            accepted = result.All(x => Binary64.IsZero(x.Value));
        else if (ls.Sign <= 0 || lu.Sign <= 0)
            accepted = false;
        else
        {
            accepted = true;
            for (int i = 0; i < result.Length; i++)
            {
                var m = result[i];
                // Local magnitude errors are measured against the actual global stress and utilization.
                // A proved-zero segment must retain its exact zero. A negligible unproved local zero is not a proof.
                if (Binary64.IsZero(m.Upper) && !Binary64.IsZero(m.Value) ||
                    !Le(Error(Q(m.Value), Q(m.Lower), Q(m.Upper)), Tau * Min(ls, Q(strengths[i]) * lu)))
                    accepted = false;
            }
            var s = result[governing].Safety;
            accepted &= Le(Error(Q(result[largest].Value), ls, us), Tau * ls);
            // The chosen stress witness and governing segment must themselves be near-maximizers.
            accepted &= Le(OneMinusTau * us, Q(result[largest].Lower));
            accepted &= Le(OneMinusTau * uu, Q(result[governing].Lower) / Q(strengths[governing]));
            accepted &= Binary64.IsFinite(s) && Q(s).Sign > 0 && Le(Q(s) * uu, One) && Le(OneMinusTau, Q(s) * lu);
        }
        return new(result, largest, governing, ls, us, lu, uu, accepted);
    }
}
