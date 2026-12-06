using System.Numerics;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// Exact coefficient formation of the coupled solver (C1-C6 of docs/COUPLED_SOLVER_VERIFICATION.md, DEV-96 plan 5.3/5.4).
/// The expectation inverts the exact, unrounded tensor J = (I2 d d^T + I1 d_perp d_perp^T) / |d|^2 of the stored bits
/// in test-only rational arithmetic; neither the rounded projection nor the production formula is the reference.
/// </summary>
public sealed class SolverCoupledCoefficientTests
{
    private static readonly double Epsilon = double.Epsilon;
    private static readonly double Lambda = BitConverter.UInt64BitsToDouble(1UL << 52);
    private static readonly double IndefiniteDirectionZ = Math.BitDecrement(Math.ScaleB(1.0, -27));

    public static TheoryData<string, double, double, double, double, double> Sections => new()
    {
        // The frozen rectangle (J0 scaled by 6) at +alpha with the integer, non-unit direction (-3, 4) of length 5.
        { "rectangle alpha, |d| = 5", 1, 4, 1, -3, 4 },
        { "stored oblique direction", 1, 4, 1, 0.6, 0.8 },
        { "mirrored direction", 2.5, 4, 1, 0.6, -0.8 },
        { "strong anisotropy", 1, 1e150, 1e-150, 0.6, 0.8 },
        { "extreme exponents", Math.ScaleB(1.0, -500), Math.ScaleB(1.0, 400), Math.ScaleB(1.0, 300), 1, Math.ScaleB(1.0, -30) },
        { "near isotropy", 1, Math.BitIncrement(1), 1, 0.6, 0.8 },
        // Stage 1 fixture (E = 1, I1 = 1, I2 = 1e-40, d = (1, a)): the rounded projection has determinant -2^-160.
        { "indefinite projection", 1, 1, 1e-40, 1, IndefiniteDirectionZ },
        // C5: subnormal principal moments with a normal exact product and a projected Iyz of zero.
        { "subnormal moments", Math.ScaleB(1.0, 1000), 2 * Epsilon, Epsilon, Math.Cos(0.3), Math.Sin(0.3) },
    };

    [Theory]
    [MemberData(nameof(Sections))]
    public void NormalizedComplianceIsTheNearestRoundingOfTheExactInverse(string name, double e, double i1, double i2,
        double dy, double dz)
    {
        InstalledSection section = new(0, 1, e, i1, i2, dy, dz);
        int k = InstalledRange.CheckSections([section]);
        Symmetric2 h = ExactCompliance(e, i1, i2, dy, dz).Scale(SolverExactNumber.PowerOfTwo(k));
        SectionCompliance compliance = CoupledCompliance.Exact(section);
        for (int j = 0; j < 2; j++)
            for (int m = 0; m < 2; m++)
                AssertCoefficient(CoupledCompliance.Compliance(compliance, j, m, k), Entry(h, j, m), $"{name} H{j}{m}");
    }

    [Theory]
    [MemberData(nameof(Sections))]
    public void TransferCoefficientsAreTheNearestRoundingsOfTheExactPowers(string name, double e, double i1, double i2,
        double dy, double dz)
    {
        InstalledSection section = new(0, 1, e, i1, i2, dy, dz);
        int k = InstalledRange.CheckSections([section]);
        Symmetric2 h = ExactCompliance(e, i1, i2, dy, dz).Scale(SolverExactNumber.PowerOfTwo(k));
        SectionCompliance compliance = CoupledCompliance.Exact(section);
        int accepted = 0;
        foreach (var (x0, x1, l) in new[] { (0d, 1d, 0), (0.25, 0.5, 0), (1.1, 3.0, 1), (0d, 0.6, -1) })
        {
            BigInteger length = Binary64.ExactUnits(x1) - Binary64.ExactUnits(x0);
            IntervalCoefficients c;
            try
            {
                c = CoupledCompliance.Interval(compliance, length, l, k);
            }
            catch (NumericalRangeException)
            {
                // Only acceptable when an exact nonzero coefficient lies outside the normal range.
                Assert.True(OutOfRange(h, x0, x1, l), $"{name}: unexpected range rejection");
                continue;
            }
            SolverExactNumber t = (SolverExactNumber.From(x1) - SolverExactNumber.From(x0)) * SolverExactNumber.PowerOfTwo(-l);
            accepted++;
            AssertCoefficient(c.T, t, $"{name} t");
            for (int j = 0; j < 2; j++)
                for (int m = 0; m < 2; m++)
                {
                    SolverExactNumber hjm = Entry(h, j, m);
                    AssertCoefficient(c.C1[j, m], t * hjm, $"{name} C1");
                    AssertCoefficient(c.C2[j, m], t * t * hjm / SolverExactNumber.Integer(2), $"{name} C2");
                    AssertCoefficient(c.C3[j, m], t * t * t * hjm / SolverExactNumber.Integer(6), $"{name} C3");
                }
        }
        Assert.True(accepted > 0, $"{name}: every interval was rejected");
    }

    [Fact]
    public void ExactZeroNumeratorsAreStructuralZerosWithoutDataError()
    {
        foreach (InstalledSection section in new InstalledSection[]
        {
            new(0, 1, 1, 4, 1, 1, 0), new(0, 1, 1, 4, 1, -0d, 1), new(0, 1, 1, 3, 3, 0.6, 0.8)
        })
        {
            int k = InstalledRange.CheckSections([section]);
            RoundCounted coupling = CoupledCompliance.Compliance(CoupledCompliance.Exact(section), 0, 1, k);
            Assert.Equal(new RoundCounted(0), coupling);
            IntervalCoefficients c = CoupledCompliance.Interval(CoupledCompliance.Exact(section), Binary64.ExactUnits(1), 0, k);
            Assert.Equal(new RoundCounted(0), c.C3[1, 0]);
            Assert.Equal(1, c.C3[1, 1].Count);
        }
        // An exactly representable coefficient still carries its one rounding.
        InstalledSection unit = new(0, 1, 1, 1, 1, 1, 0);
        Assert.Equal(new RoundCounted(1, 1), CoupledCompliance.Compliance(CoupledCompliance.Exact(unit), 0, 0, 0));
    }

    [Fact]
    public void CoefficientRangeIsDecidedOnTheExactValueAndAfterRounding()
    {
        BigInteger one = BigInteger.One;
        // Exactly lambda: not strictly above it.
        Assert.Throws<NumericalRangeException>(() => CoupledCompliance.Coefficient(one, one, -1022, "c"));
        Assert.Equal(Math.BitIncrement(Lambda),
            CoupledCompliance.Coefficient((one << 52) + 1, one << 52, -1022, "c").Value);
        // Exactly above lambda but rounding to lambda: the rounded value is rejected as well.
        Assert.Throws<NumericalRangeException>(() => CoupledCompliance.Coefficient((one << 60) + 1, one << 60, -1022, "c"));
        // An exact nonzero coefficient below lambda never becomes a stored zero.
        Assert.Throws<NumericalRangeException>(() => CoupledCompliance.Coefficient(one, one, -1060, "c"));
        // MaxDouble itself is admitted, anything exactly above it is rejected before rounding back to MaxDouble.
        BigInteger max = (one << 53) - 1;
        Assert.Equal(double.MaxValue, CoupledCompliance.Coefficient(max, one, 971, "c").Value);
        Assert.Throws<NumericalRangeException>(() => CoupledCompliance.Coefficient((max << 10) + 1, one << 10, 971, "c"));
        Assert.Throws<NumericalRangeException>(() => CoupledCompliance.Coefficient(-((max << 10) + 1), one << 10, 971, "c"));
        Assert.Equal(-double.MaxValue, CoupledCompliance.Coefficient(-max, one, 971, "c").Value);
    }

    [Fact]
    public void SectionRangeChecksExactAndNormalizedPrincipalStiffnesses()
    {
        // C5: I1 = MaxDouble, I2 = Epsilon, d = (1, Epsilon): K2 = Epsilon is below lambda.
        Assert.Throws<NumericalRangeException>(() =>
            InstalledRange.CheckSections([new(0, 1, 1, double.MaxValue, Epsilon, 1, Epsilon)]));
        // N2: both SI stiffnesses normal, K2 / K* = 2^-2023 is not.
        Assert.Throws<NumericalRangeException>(() =>
            InstalledRange.CheckSections([new(0, 1, 1, Math.ScaleB(1.0, 1023), Math.ScaleB(1.0, -1000), 1, Math.ScaleB(1.0, -1023))]));
        // Subnormal moments with normal exact products are admitted; k follows the largest product.
        Assert.Equal(-73, InstalledRange.CheckSections([new(0, 1, Math.ScaleB(1.0, 1000), 2 * Epsilon, Epsilon, 1, 0)]));
        Assert.Equal(3, InstalledRange.CheckSections([new(0, 1, 1, 4, 1, 1, 0), new(1, 2, 2, 7.5, 2, 0, 1)]));
        foreach (InstalledSection invalid in new InstalledSection[]
        {
            new(0, 1, 0, 1, 1, 1, 0), new(0, 1, 1, -1, 1, 1, 0), new(0, 1, 1, 1, double.NaN, 1, 0),
            new(0, 1, double.PositiveInfinity, 1, 1, 1, 0), new(0, 1, 1, 1, 1, 0, -0d), new(0, 1, 1, 1, 1, double.NaN, 1)
        })
            Assert.Throws<NumericalRangeException>(() => InstalledRange.CheckSections([invalid]));
    }

    [Fact]
    public void IndefiniteProjectionFixtureIsTheStageOneReferenceCase()
    {
        // C4: the Core projection of I1 = 1, I2 = 1e-40 installed at a = 2^-27 - 2^-80 has the exact determinant -2^-160,
        // while the coefficients above come from the positive definite principal tensor of the same stored bits.
        InstalledSectionTensor tensor = InstalledSectionTensor.FromPrincipal(SecondMomentOfArea.FromMetersToTheFourth(1),
            SecondMomentOfArea.FromMetersToTheFourth(1e-40), 0, SectionInstallation.FromRadians(IndefiniteDirectionZ));
        Assert.Equal((1.0, 1e-40), (tensor.I1.MetersToTheFourth, tensor.I2.MetersToTheFourth));
        Assert.Equal((BitConverter.DoubleToUInt64Bits(1.0), BitConverter.DoubleToUInt64Bits(IndefiniteDirectionZ)),
            (BitConverter.DoubleToUInt64Bits(tensor.Axis1Y), BitConverter.DoubleToUInt64Bits(tensor.Axis1Z)));
        SolverExactNumber iz = SolverExactNumber.From(tensor.Projection.Iz.MetersToTheFourth);
        SolverExactNumber iyz = SolverExactNumber.From(tensor.Projection.Iyz.MetersToTheFourth);
        SolverExactNumber iy = SolverExactNumber.From(tensor.Projection.Iy.MetersToTheFourth);
        Assert.Equal(0, (iz * iy - iyz * iyz).CompareTo(SolverExactNumber.Integer(0) - SolverExactNumber.PowerOfTwo(-160)));
        Symmetric2 h = ExactCompliance(1, 1, 1e-40, 1, IndefiniteDirectionZ);
        Assert.True(h.A11.CompareTo(SolverExactNumber.Integer(0)) > 0 && h.Determinant.CompareTo(SolverExactNumber.Integer(0)) > 0);
    }

    [Fact]
    public void ClassificationReadsStoredDirectionBits()
    {
        double tiny = Math.ScaleB(1.0, -1023);
        foreach (var (dy, dz) in new[] { (1d, 0d), (1d, -0d), (0d, 1d), (-0d, -1d), (-1d, 0d) })
            Assert.True(InstalledClassification.IsDecoupled(new(0, 1, 1, 4, 1, dy, dz)));
        foreach (var (dy, dz) in new[] { (1d, tiny), (1d, Epsilon), (Epsilon, 1d), (0.6, 0.8) })
            Assert.False(InstalledClassification.IsDecoupled(new(0, 1, 1, 4, 1, dy, dz)));
        Assert.Equal(4, InstalledClassification.VerticalSecondMoment(new(0, 1, 1, 4, 1, 1, -0d)));
        Assert.Equal(1, InstalledClassification.VerticalSecondMoment(new(0, 1, 1, 4, 1, -0d, 1)));
        Assert.Throws<KernelFailureException>(() => InstalledClassification.VerticalSecondMoment(new(0, 1, 1, 4, 1, 1, tiny)));
    }

    [Fact]
    public void CouplingWithAProjectedZeroProductMomentIsStillCoupled()
    {
        // C5 positive fixture: I1 = 2 Epsilon, I2 = Epsilon, beta = 0.3. The rounded projection loses Iyz entirely, but the
        // stored direction is oblique, so the section is coupled and its normalized compliance is finite and normal (M17).
        InstalledSectionTensor tensor = InstalledSectionTensor.FromPrincipal(SecondMomentOfArea.FromMetersToTheFourth(2 * Epsilon),
            SecondMomentOfArea.FromMetersToTheFourth(Epsilon), 0.3, SectionInstallation.Zero);
        Assert.Equal(0, tensor.Projection.Iyz.MetersToTheFourth);
        InstalledSection section = new(0, 1, Math.ScaleB(1.0, 1000), tensor.I1.MetersToTheFourth, tensor.I2.MetersToTheFourth,
            tensor.Axis1Y, tensor.Axis1Z);
        Assert.False(InstalledClassification.IsDecoupled(section));
        int k = InstalledRange.CheckSections([section]);
        RoundCounted coupling = CoupledCompliance.Compliance(CoupledCompliance.Exact(section), 0, 1, k);
        Assert.True(Binary64.IsNormal(coupling.Value));
        Assert.Equal(1, coupling.Count);
    }

    internal static Symmetric2 ExactCompliance(double e, double i1, double i2, double dy, double dz)
    {
        SolverExactNumber y = SolverExactNumber.From(dy), z = SolverExactNumber.From(dz);
        SolverExactNumber a = SolverExactNumber.From(i1), b = SolverExactNumber.From(i2), n = y * y + z * z;
        Symmetric2 j = Symmetric2.Of((b * y * y + a * z * z) / n, (b - a) * y * z / n, (b * z * z + a * y * y) / n);
        return j.Inverse().Scale(ExactRational.One / SolverExactNumber.From(e));
    }

    internal static SolverExactNumber Entry(Symmetric2 h, int j, int k) =>
        (j, k) switch { (0, 0) => h.A11, (1, 1) => h.A22, _ => h.A12 };

    private static bool OutOfRange(Symmetric2 h, double x0, double x1, int l)
    {
        SolverExactNumber t = (SolverExactNumber.From(x1) - SolverExactNumber.From(x0)) * SolverExactNumber.PowerOfTwo(-l);
        SolverExactNumber lambda = SolverExactNumber.From(Lambda), max = SolverExactNumber.From(double.MaxValue);
        foreach (SolverExactNumber hjm in new[] { h.A11, h.A12, h.A22 })
            foreach (SolverExactNumber c in new[] { t * hjm, t * t * hjm / SolverExactNumber.Integer(2),
                t * t * t * hjm / SolverExactNumber.Integer(6) })
                if (!ExactRational.IsZero(c) && (c.Abs().CompareTo(lambda) <= 0 || c.Abs().CompareTo(max) > 0))
                    return true;
        return false;
    }

    // The rounded value is the nearest Binary64 neighbour of the exact one, within the one-round data bound, and an exact
    // zero is a structural zero.
    internal static void AssertCoefficient(RoundCounted actual, SolverExactNumber exact, string what)
    {
        if (ExactRational.IsZero(exact))
        {
            Assert.Equal(new RoundCounted(0), actual);
            return;
        }
        Assert.Equal(1, actual.Count);
        double v = actual.Value;
        SolverExactNumber distance = (exact - SolverExactNumber.From(v)).Abs();
        foreach (double neighbour in new[] { Math.BitIncrement(v), Math.BitDecrement(v) })
            if (double.IsFinite(neighbour))
                Assert.True(distance.CompareTo((exact - SolverExactNumber.From(neighbour)).Abs()) <= 0, $"{what} is not nearest");
        Assert.True(distance.CompareTo(SolverExactNumber.From(RoundCounted.ComputedBound(1, v))) <= 0, $"{what} exceeds its bound");
    }
}
