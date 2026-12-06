using System.Numerics;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Solver.Kernel;
using Xunit;
using static System.BitConverter;

namespace SpanDraft.Tests;

[CollectionDefinition(nameof(FloatingPointModeCollection), DisableParallelization = true)]
public sealed class FloatingPointModeCollection;

/// <summary>
/// Managed floating-point modes (E8, block 1 part "E8a"): x86-64 runs gradual, DAZ, FTZ and DAZ+FTZ; AArch64 runs gradual
/// and FPCR.FZ. Every input is created in gradual mode before the scope, every operation is warmed up in gradual mode,
/// and the assertions run after the scope. Stored-bit decisions, exact coefficients and the Error/Magnitude bounds of the
/// directed arithmetic must not depend on the mode (DEV-96 plan, sections 5.1, 5.4 and L1(e)).
/// </summary>
[Collection(nameof(FloatingPointModeCollection))]
public sealed class SolverCoupledFloatingPointModeTests
{
    private static readonly double Epsilon = double.Epsilon;
    private static readonly double Lambda = UInt64BitsToDouble(1UL << 52);
    private static readonly double Tiny = Math.ScaleB(1.0, -1023);

    public static TheoryData<FloatingPointMode> Modes => new(FloatingPointControl.Modes);

    [Fact]
    public void HelperIsAvailableOnEveryRequiredPlatform()
    {
        if (!FloatingPointControl.IsRequiredPlatform)
            Assert.Skip($"Not a required E8 platform: {FloatingPointControl.Environment}.");
        Assert.True(FloatingPointControl.IsAvailable,
            $"The native helper {FloatingPointControl.HelperName} is missing on {FloatingPointControl.Environment}.");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ModeIsActiveDuringManagedWorkAndTheRegisterIsRestored(FloatingPointMode mode)
    {
        RequireHelper();
        ulong before = FloatingPointControl.Read();
        List<string> log;
        using (var scope = new FloatingPointModeScope(mode))
        {
            // Managed work between the checks: the mode must still be active afterwards.
            double sum = 0;
            for (int i = 1; i < 1000; i++)
                sum += 1.0 / i;
            scope.VerifyActive($"after managed work ({sum:R})");
            log = scope.Log;
        }
        Assert.Equal(before, FloatingPointControl.Read());
        Assert.All(log, entry => Assert.Contains("register", entry));
        TestContext.Current.TestOutputHelper?.WriteLine($"{FloatingPointControl.Environment}, {mode}: {string.Join("; ", log)}");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void DirectionClassificationReadsStoredBitsInEveryMode(FloatingPointMode mode)
    {
        RequireHelper();
        InstalledSection[] coupled = [Section(1, Tiny), Section(1, Epsilon), Section(Epsilon, 1), Section(0.6, 0.8)];
        InstalledSection[] decoupled = [Section(1, 0), Section(1, -0d), Section(-0d, 1), Section(0, -1)];
        InstalledSectionTensor tensor = InstalledSectionTensor.FromPrincipal(SecondMomentOfArea.FromMetersToTheFourth(Math.ScaleB(1.0, 1023)),
            SecondMomentOfArea.FromMetersToTheFourth(Math.ScaleB(1.0, -1000)), Tiny, SectionInstallation.Zero);
        Warm();

        bool[] coupledDecoupled, decoupledDecoupled;
        bool core, nativeZero;
        using (var scope = new FloatingPointModeScope(mode))
        {
            coupledDecoupled = coupled.Select(InstalledClassification.IsDecoupled).ToArray();
            decoupledDecoupled = decoupled.Select(InstalledClassification.IsDecoupled).ToArray();
            core = tensor.IsDecoupled;
            nativeZero = FloatingPointProbe.NativeEqualsZero(Tiny);
            scope.VerifyActive("after classification");
        }
        Assert.All(coupledDecoupled, Assert.False);
        Assert.All(decoupledDecoupled, Assert.True);
        Assert.False(core, "Core must classify the subnormal direction as coupled");
        // M18: where the mode flushes inputs, a floating comparison misreads the stored subnormal component as zero.
        Assert.Equal(FloatingPointControl.Effect(mode).InputsFlushed, nativeZero);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void RangeDecisionsAndExactCoefficientsAreModeIndependent(FloatingPointMode mode)
    {
        RequireHelper();
        InstalledSection n2 = new(0, 1, 1, Math.ScaleB(1.0, 1023), Math.ScaleB(1.0, -1000), 1, Tiny);
        InstalledSection c52 = new(0, 1, 1, double.MaxValue, Epsilon, 1, Epsilon);
        InstalledSection subnormalMoments = new(0, 1, Math.ScaleB(1.0, 1000), 2 * Epsilon, Epsilon, Math.Cos(0.3), Math.Sin(0.3));
        BigInteger length = Binary64.ExactUnits(0.6);
        var expected = Coefficients(subnormalMoments, length);
        Assert.Throws<NumericalRangeException>(() => InstalledRange.CheckSections([n2]));

        bool n2Rejected = false, c52Rejected = false;
        ulong[] actual;
        using (var scope = new FloatingPointModeScope(mode))
        {
            try { InstalledRange.CheckSections([n2]); } catch (NumericalRangeException) { n2Rejected = true; }
            try { InstalledRange.CheckSections([c52]); } catch (NumericalRangeException) { c52Rejected = true; }
            actual = Coefficients(subnormalMoments, length);
            scope.VerifyActive("after coefficients");
        }
        Assert.True(n2Rejected, "N2: the normalized weak stiffness must be rejected before dispatch");
        Assert.True(c52Rejected, "C5: K2 = Epsilon must be rejected");
        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void DirectedBoundsAreModeIndependent(FloatingPointMode mode)
    {
        // L1(e): Error and Magnitude of every Bounded result and every directed operation are the same bits in every mode;
        // only the Value of a Bounded result may differ where the hardware flushes it.
        RequireHelper();
        var expected = BoundBits();
        ulong[] actual;
        using (var scope = new FloatingPointModeScope(mode))
        {
            actual = BoundBits();
            scope.VerifyActive("after directed arithmetic");
        }
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; i++)
            Assert.True(expected[i] == actual[i], $"bound {i}: 0x{expected[i]:X} in gradual mode, 0x{actual[i]:X} in {mode}");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void CancelledSumStaysEnclosedWhenTheModeFlushesItsSubnormalOperand(FloatingPointMode mode)
    {
        // Regression for B1-F1, managed: the exact sum lambda + (-(lambda - Epsilon)) is Epsilon. Gradual mode gives Epsilon,
        // a flushed subnormal operand gives lambda (DAZ, DAZ+FTZ, AArch64 FZ), and a flushed subnormal result alone gives
        // zero (FTZ). Magnitude and Error keep their bits in every mode and enclose each of the three values.
        RequireHelper();
        Bounded left = new(Lambda), right = new(-CancellingOperand);
        Bounded expected = left + right;
        Bounded actual;
        using (var scope = new FloatingPointModeScope(mode))
        {
            actual = left + right;
            scope.VerifyActive("after the cancelling sum");
        }
        var (inputsFlushed, resultsFlushed) = FloatingPointControl.Effect(mode);
        double value = inputsFlushed ? Lambda : resultsFlushed ? 0 : double.Epsilon;
        Assert.Equal(DoubleToUInt64Bits(value), DoubleToUInt64Bits(actual.Value));
        Assert.Equal(DoubleToUInt64Bits(expected.Magnitude), DoubleToUInt64Bits(actual.Magnitude));
        Assert.Equal(DoubleToUInt64Bits(expected.Error), DoubleToUInt64Bits(actual.Error));
        SolverExactNumber exact = SolverExactNumber.From(double.Epsilon);
        foreach (double possible in new[] { 0, double.Epsilon, Lambda })
        {
            SolverExactNumber candidate = SolverExactNumber.From(possible);
            Assert.True(candidate.Abs().CompareTo(SolverExactNumber.From(actual.Magnitude)) <= 0,
                $"{possible:R} exceeds the magnitude {actual.Magnitude:R}");
            Assert.True((candidate - exact).Abs().CompareTo(SolverExactNumber.From(actual.Error)) <= 0,
                $"{possible:R} is not enclosed by the error {actual.Error:R}");
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void GradualArithmeticAndExactOrderReproduceGradualResults(FloatingPointMode mode)
    {
        RequireHelper();
        double[] values = Values();
        var expected = ArithmeticBits(values, native: true);
        double[] sorted = values.OrderBy(v => v, ExactPositionComparer.Instance).ToArray();
        Warm();
        ulong[] actual;
        double[] sortedInMode;
        using (var scope = new FloatingPointModeScope(mode))
        {
            actual = ArithmeticBits(values, native: false);
            sortedInMode = values.OrderBy(v => v, ExactPositionComparer.Instance).ToArray();
            scope.VerifyActive("after arithmetic");
        }
        Assert.Equal(expected, actual);
        Assert.Equal(sorted.Select(DoubleToUInt64Bits), sortedInMode.Select(DoubleToUInt64Bits));
    }

    private static InstalledSection Section(double dy, double dz) => new(0, 1, 1, 4, 1, dy, dz);

    private static void RequireHelper()
    {
        if (FloatingPointControl.IsAvailable)
            return;
        if (!FloatingPointControl.IsRequiredPlatform)
            Assert.Skip($"Not a required E8 platform: {FloatingPointControl.Environment}.");
        Assert.Fail($"The native helper {FloatingPointControl.HelperName} is missing on {FloatingPointControl.Environment}.");
    }

    // JIT and static initialization of everything used inside a scope happen in gradual mode.
    private static void Warm()
    {
        _ = BoundBits();
        _ = ArithmeticBits(Values(), native: false);
        _ = Coefficients(new(0, 1, 1, 4, 1, 0.6, 0.8), Binary64.ExactUnits(1));
        _ = InstalledClassification.IsDecoupled(Section(1, 0));
        _ = FloatingPointProbe.NativeEqualsZero(1);
    }

    private static ulong[] Coefficients(InstalledSection section, BigInteger length)
    {
        int k = InstalledRange.CheckSections([section]);
        SectionCompliance compliance = CoupledCompliance.Exact(section);
        IntervalCoefficients c = CoupledCompliance.Interval(compliance, length, 0, k);
        var bits = new List<ulong> { (ulong)k, DoubleToUInt64Bits(c.T.Value) };
        for (int j = 0; j < 2; j++)
            for (int m = 0; m < 2; m++)
                bits.AddRange([DoubleToUInt64Bits(CoupledCompliance.Compliance(compliance, j, m, k).Value),
                    DoubleToUInt64Bits(c.C1[j, m].Value), DoubleToUInt64Bits(c.C2[j, m].Value), DoubleToUInt64Bits(c.C3[j, m].Value)]);
        return [.. bits];
    }

    // All inputs are formed once in gradual mode by the static initializer, never inside a scope: under FZ even 3 * Epsilon
    // evaluates to zero.
    private static readonly double[] ValueSet =
    [
        0, -0d, Epsilon, 3 * Epsilon, -Epsilon, Tiny, Math.BitDecrement(Lambda), Lambda, Math.BitIncrement(Lambda),
        3 * Lambda, 0.6, 0.8, 1, 1.5, Math.ScaleB(1.0, -1000), Math.ScaleB(1.0, 1000), -2
    ];

    private static readonly Bounded[] ExtraOperands =
        [new Bounded(0, 0, 2), new Bounded(Epsilon), new Bounded(Tiny, 1e-300), new Bounded(0.75, 1e-17, 1)];

    private static readonly Bounded[] Divisors = [new(2), new(6), new(4 * Lambda), new(0.375, 1e-17)];

    private static readonly (double X, double Origin)[] DistancePairs =
        [(Math.BitIncrement(Lambda), Lambda), (3 * Epsilon, Epsilon), (1.0, Tiny), (0.6, 0.0)];

    private static readonly double[] SiBounds = [0, Lambda, 1e-300, 1];

    private static readonly double CancellingOperand = Math.BitDecrement(Lambda);

    private static readonly double[] GateDenominators = [Math.ScaleB(1.0, 1022), Math.ScaleB(1.0, 100), 1];

    private static double[] Values() => ValueSet;

    private static ulong[] ArithmeticBits(double[] values, bool native)
    {
        var bits = new List<ulong>();
        foreach (double a in values)
            foreach (double b in values)
            {
                bits.Add(DoubleToUInt64Bits(native ? a + b : GradualArithmetic.Add(a, b)));
                bits.Add(DoubleToUInt64Bits(native ? a - b : GradualArithmetic.Subtract(a, b)));
                bits.Add(DoubleToUInt64Bits(native ? a * b : GradualArithmetic.Multiply(a, b)));
                bits.Add((ulong)(long)ExactOrder.Compare(a, b));
            }
        return [.. bits];
    }

    // Error and Magnitude of Bounded results and the results of directed operations, including subnormal operands and
    // results, operations whose exact result lies near lambda, protected distances and the SI conversion and gate.
    private static ulong[] BoundBits()
    {
        var bits = new List<ulong>();
        double[] values = Values();
        Bounded[] operands = values.Where(double.IsFinite)
            .Select(v => new Bounded(v, Binary64.IsZero(v) ? 0 : Lambda))
            .Concat(ExtraOperands)
            .ToArray();
        Bounded[] divisors = Divisors;
        // A range exception (a value overflow) is recorded as a result of its own and must not depend on the mode either.
        void Record(Func<Bounded> operation)
        {
            try
            {
                Bounded r = operation();
                bits.AddRange([DoubleToUInt64Bits(r.Magnitude), DoubleToUInt64Bits(r.Error)]);
            }
            catch (NumericalRangeException)
            {
                bits.AddRange([ulong.MaxValue, ulong.MaxValue]);
            }
        }
        foreach (Bounded a in operands)
        {
            foreach (Bounded b in operands)
            {
                Record(() => a + b);
                Record(() => a - b);
                Record(() => a * b);
            }
            foreach (Bounded d in divisors)
                Record(() => a / d);
        }
        double[] nonnegative = values.Where(v => !Binary64.IsNegative(v)).ToArray();
        foreach (double a in nonnegative)
            foreach (double b in nonnegative)
                foreach (bool upper in new[] { true, false })
                {
                    bits.Add(DoubleToUInt64Bits(Directed.Add(a, b, upper)));
                    bits.Add(DoubleToUInt64Bits(Directed.Multiply(a, b, upper)));
                    if (!Binary64.IsZero(b))
                        bits.Add(DoubleToUInt64Bits(Directed.Divide(a, b, upper)));
                }
        foreach (double v in nonnegative)
            foreach (int e in new[] { -1100, -1022, -60, 0, 60 })
            {
                bits.Add(DoubleToUInt64Bits(Directed.DirectedScale(v, e, true)));
                bits.Add(DoubleToUInt64Bits(Directed.DirectedScale(v, e, false)));
            }
        foreach (var (x, origin) in DistancePairs)
            foreach (int l in new[] { -968, 0, 3 })
            {
                Bounded d = RoundCounted.BoundedDistance(x, origin, l);
                bits.AddRange([DoubleToUInt64Bits(d.Value), DoubleToUInt64Bits(d.Magnitude), DoubleToUInt64Bits(d.Error)]);
            }
        int[] exponents = [-1022, -100, 0];
        foreach (double bound in SiBounds)
            for (int i = 0; i < exponents.Length; i++)
            {
                VerifiedOutput output = BendingFields.ToSi(Epsilon, bound, exponents[i]);
                bits.Add(DoubleToUInt64Bits(output.VerifiedOutputBound));
                bits.Add(DoubleToUInt64Bits(BendingOutputQuality.Check(bound, GateDenominators[i], exponents[i]).BoundSI));
            }
        return [.. bits];
    }
}
