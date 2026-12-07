using SpanDraft.Solver.Kernel;
using Xunit;
using static System.BitConverter;

namespace SpanDraft.Tests;

/// <summary>
/// SI output gate of the coupled solver (DEV-96 plan, section 5.11 and revision 3, R2) and the isolated gate witnesses
/// M21-M23 of docs/COUPLED_SOLVER_VERIFICATION.md. These are gate-input fixtures, not beam solutions.
/// </summary>
public sealed class SolverCoupledOutputGateTests
{
    private static readonly double Lambda = UInt64BitsToDouble(1UL << 52);
    private static readonly double LambdaPlus = Math.BitIncrement(Lambda);

    [Fact]
    public void UpwardScalingIsNotMonotoneAtTheNormalBoundary()
    {
        // Regression for R2: a smaller bound may scale to a larger upper value, so L4 cannot rest on monotonicity.
        Assert.Equal(LambdaPlus, Directed.DirectedScale(Math.BitDecrement(1), -1022, true));
        Assert.Equal(Lambda, Directed.DirectedScale(1, -1022, true));
    }

    [Fact]
    public void UpwardScalingStaysWithinItsMonotoneEnvelope()
    {
        // Lemma L4a: v 2^e <= DirectedScale(v, e, up) <= max(v 2^e, nextUp(lambda)) for v zero or normal.
        foreach (double v in Bounds())
            foreach (int e in Exponents())
            {
                double scaled = Directed.DirectedScale(v, e, true);
                SolverExactNumber exact = SolverExactNumber.From(v) * Pow2(e);
                if (!double.IsFinite(scaled))
                    continue;
                Assert.True(SolverExactNumber.From(scaled).CompareTo(exact) >= 0);
                SolverExactNumber envelope = exact.CompareTo(SolverExactNumber.From(LambdaPlus)) >= 0
                    ? exact : SolverExactNumber.From(LambdaPlus);
                Assert.True(SolverExactNumber.From(scaled).CompareTo(envelope) <= 0, $"v={v:R}, e={e}");
            }
    }

    [Fact]
    public void BothLambdaSumsRoundToTheSameUpperBound()
    {
        // Lemma L4b: lambda + lambda is exact, nextUp(lambda) + lambda is a tie that rounds to the even 2 lambda.
        Assert.Equal(DoubleToUInt64Bits(Directed.Add(Lambda, Lambda, true)),
            DoubleToUInt64Bits(Directed.Add(LambdaPlus, Lambda, true)));
        Assert.Equal(Math.BitIncrement(2 * Lambda), Directed.Add(Lambda, Lambda, true));
    }

    [Fact]
    public void GateBudgetMajorizesTheReportedSiBoundOfEverySmallerBound()
    {
        // Theorem L4: beta <= B implies ToSi(value, beta, e).Bound <= Check(B, D, e).BoundSI, for both value branches.
        double[] bounds = Bounds().ToArray();
        int compared = 0, boundaryBudgets = 0, nonMonotoneScalings = 0;
        foreach (int e in Exponents())
        {
            double denominator = Binary64.ScaleByPowerOfTwo(1, Math.Clamp(-e, -1000, 1000));
            foreach (double upper in bounds)
            {
                OutputGateCheck check;
                try
                {
                    check = BendingOutputQuality.Check(upper, denominator, e);
                }
                catch (NumericalRangeException)
                {
                    continue;
                }
                if (check.BoundSI == Directed.Add(Lambda, Lambda, true))
                    boundaryBudgets++;
                foreach (double lower in bounds.Where(b => b <= upper))
                    foreach (double value in new[] { 0, double.Epsilon, 1, -0.75 })
                    {
                        VerifiedOutput output;
                        try
                        {
                            output = BendingFields.ToSi(value, lower, e);
                        }
                        catch (NumericalRangeException)
                        {
                            continue;
                        }
                        compared++;
                        double inflated = Directed.Add(lower, Lambda, true), budget = Directed.Add(upper, Lambda, true);
                        if (Directed.DirectedScale(inflated, e, true) > Directed.DirectedScale(budget, e, true))
                            nonMonotoneScalings++;
                        Assert.True(output.VerifiedOutputBound <= check.BoundSI,
                            $"beta={lower:R} B={upper:R} e={e} value={value:R}: {output.VerifiedOutputBound:R} > {check.BoundSI:R}");
                    }
            }
        }
        // The cases must reach the lambda budget branch and an actual non-monotone scaling, not just pass vacuously.
        Assert.True(compared > 10_000, $"{compared} comparisons");
        Assert.True(boundaryBudgets > 0, "no budget at the lambda boundary");
        Assert.True(nonMonotoneScalings > 0, "no non-monotone scaling among the compared bounds");
    }

    [Fact]
    public void ThresholdRejectsTheExactBoundaryAndAcceptsItsPredecessor()
    {
        // M23, isolated: b = RN(1/10^8) must fail b <= ThresholdDown(1); the nearest division would accept it.
        double r = 1.0 / 100_000_000;
        Assert.False(r <= Binary64.ThresholdDown(1));
        Assert.True(Math.BitDecrement(r) <= Binary64.ThresholdDown(1));
        Assert.True(r <= 1.0 / 100_000_000, "the nearest-division mutant accepts the boundary");
    }

    [Fact]
    public void OutputGateRejectsTheBoundaryWitnessAfterItsLambdaInflation()
    {
        // M23, actual gate with denominator 1 and exponent 0: two outward lambda additions move r - 2 ulp to r.
        double r = 1.0 / 100_000_000;
        double twoBelow = Math.BitDecrement(Math.BitDecrement(r)), threeBelow = Math.BitDecrement(twoBelow);
        OutputGateCheck rejected = BendingOutputQuality.Check(twoBelow, 1, 0);
        Assert.Equal(r, rejected.BoundSI);
        Assert.Equal(1, rejected.DenominatorSI);
        Assert.False(rejected.Passed);
        Assert.True(rejected.BoundSI <= rejected.DenominatorSI / 100_000_000, "the nearest-division mutant accepts it");
        OutputGateCheck accepted = BendingOutputQuality.Check(threeBelow, 1, 0);
        Assert.Equal(Math.BitDecrement(r), accepted.BoundSI);
        Assert.True(accepted.Passed);
    }

    [Fact]
    public void LowerRotationScaleUsesTheStiffestSection()
    {
        // M21: L = F = S_M = 1, Kmax = 100, Kmin = 1, A_psi = 0 and a rotation error of 5e-9. The correct scale
        // S_psi = S_M L / Kmax = 0.01 rejects; a Kmin-based scale of 1 would accept.
        double[] scales = CoupledScales.Lower(0, 0, 1, 1, 1, 1, 100);
        Assert.True(scales[1] <= 0.01);
        Assert.True(scales[1] >= Math.BitDecrement(Math.BitDecrement(0.01)));
        Assert.False(BendingOutputQuality.Check(5e-9, scales[1], 0).Passed);
        double[] kmin = CoupledScales.Lower(0, 0, 1, 1, 1, 1, 1);
        Assert.True(BendingOutputQuality.Check(5e-9, kmin[1], 0).Passed, "the Kmin mutant accepts");
    }

    [Theory]
    [InlineData("K4 oblique cantilever, rho 10^4", true)]
    [InlineData("C13a fixed-fixed, two oblique sections, rho 10^4", false)]
    public void ProductionLowerScalesUseTheStiffestSectionAndTheirOwnDirection(string name, bool directionsDiffer)
    {
        // M21, M22 at the production site (block 6: the isolated witnesses above do not reach CoupledQuality.Scales). The
        // lower scales of the solved beam are recomputed from plan section 5.10: per direction j the largest certified
        // lower magnitudes A of its own components over all event sides, and an upper bound of the largest normalized
        // principal stiffness. Preconditions assert that a Kmin-based scale differs and, on K4, a direction-merged one (the
        // C13a sides give both directions the same scales), so the comparison distinguishes both mutants.
        CoupledResult result = CoupledKernel.Solve(SolverCoupledStateProofTests.Fixtures[name]().Snapshot());
        CoupledFields fields = result.Fields;
        CoupledPreparation preparation = fields.Preparation;
        double[] lowA = new double[8];
        foreach (double x in fields.EventPositions)
            foreach (FieldSide side in BendingOutputQuality.PhysicalSides(x, fields.Length))
            {
                NormalizedCoupledField field = fields.EvaluateNormalized(x, side);
                for (int c = 0; c < 8; c++)
                    lowA[c] = Math.Max(lowA[c], Directed.Subtract(Math.Abs(field.Values[c]), field.Bounds[c], false));
            }
        double[] upper = [.. preparation.Stiffnesses.SelectMany(k => new[] { k.K1, k.K2 })
            .Select(k => Directed.Add(k, RoundCounted.ComputedBound(1, k), true))];
        double kmax = upper.Max(), kmin = upper.Min();
        double ln = Binary64.ScaleByPowerOfTwo(fields.Length, -fields.EL);
        double ld = Directed.Outward(ln, false), lu = Directed.Outward(ln, true);
        double excitation = preparation.Scaling.Excitation.Lower;
        double[] Expected(Func<int, int, double> a, double stiffness)
        {
            var low = new double[8];
            for (int j = 0; j < 2; j++)
            {
                double[] lower = CoupledScales.Lower(a(0, j), a(1, j), a(2, j), excitation, ld, lu, stiffness);
                for (int q = 0; q < 4; q++)
                    low[CoupledSystem.Component(q, j)] = lower[q];
            }
            return low;
        }
        double[] expected = Expected((q, j) => lowA[2 * q + j], kmax);
        Assert.Equal(expected.Select(DoubleToUInt64Bits), result.Quality.ScalesLow.Select(DoubleToUInt64Bits));
        Assert.True(kmin < kmax, $"{name}: the Kmin precondition");
        Assert.NotEqual(expected.Select(DoubleToUInt64Bits), Expected((q, j) => lowA[2 * q + j], kmin).Select(DoubleToUInt64Bits));
        if (directionsDiffer)
            Assert.NotEqual(expected.Select(DoubleToUInt64Bits),
                Expected((q, _) => Math.Max(lowA[2 * q], lowA[2 * q + 1]), kmax).Select(DoubleToUInt64Bits));
    }

    [Fact]
    public void EachDirectionIsGatedAgainstItsOwnScale()
    {
        // M22: S_y = 1, S_z = 100 and B_y = 5e-8: the own y scale rejects, a shared maximum would accept.
        Assert.False(BendingOutputQuality.Check(5e-8, 1, 0).Passed);
        Assert.True(BendingOutputQuality.Check(5e-8, Math.Max(1, 100), 0).Passed, "the merged-scale mutant accepts");
    }

    private static IEnumerable<int> Exponents() =>
        [-2045, -2000, -1100, -1074, -1060, -1023, -1022, -1021, -1000, -600, -60, -1, 0, 1, 60, 900];

    // Zero and normal bounds around the powers of two whose scaled value reaches lambda for the exponents above.
    private static IEnumerable<double> Bounds()
    {
        yield return 0;
        var random = new Random(9623);
        foreach (int k in new[] { -1022, -1021, -1001, -1000, -999, -60, -2, -1, 0, 1, 2, 21, 22, 23, 60, 422, 600, 1000, 1023 })
        {
            double p = Binary64.ScaleByPowerOfTwo(1, k);
            foreach (double v in new[] { p, Math.BitIncrement(p), Math.BitDecrement(p), Math.BitDecrement(Math.BitDecrement(p)),
                p * 1.5, p * (1 + random.NextDouble()) })
                if (Binary64.IsNormal(v))
                    yield return v;
        }
    }

    private static SolverExactNumber Pow2(int exponent) => SolverExactNumber.PowerOfTwo(exponent);
}
