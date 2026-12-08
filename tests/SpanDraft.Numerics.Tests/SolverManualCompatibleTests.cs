using System.Collections.Immutable;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Releases;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;
using static SpanDraft.Tests.SolverStressReference;
using Polynomial = SpanDraft.Tests.SolverExactRootOracle.Polynomial;
using Rational = SpanDraft.Tests.SolverExactRootOracle.Rational;

namespace SpanDraft.Tests;

/// <summary>
/// Global bending with manual sections (docs/AUTOMATIC_BENDING_COMPATIBILITY.md, sections 4, 5 and 7). The reference
/// beams and their abstract SI values come from validation/investigations/automatic-bending-compatibility. Solver values
/// are checked against their certified intervals; the reference of a geometric section is the exact Hermite oracle of
/// its actually stored E and I.
/// </summary>
public sealed class SolverManualCompatibleTests
{
    private static Length M(double value) => Length.FromMeters(value);

    private static Material Material(double e) =>
        new("Test", Pressure.FromPascals(e), Pressure.FromPascals(235e6), MaterialStrengthType.Re);

    private static BeamSegment Manual(double start, double end, double e, double i, double w = 1) =>
        new(M(start), M(end), Material(e), new ManualSectionDefinition(Area.FromSquareMeters(1),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(i),
                SectionModulus.FromCubicMeters(w))), SectionAxisDesignation.Y);

    private static BeamSegment Installed(double start, double end, double e, IParametricSectionDefinition section,
        double radians = 0) =>
        new(M(start), M(end), Material(e), section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(radians)));

    private static RectangleSectionGeometry Rectangle => new(M(0.04), M(0.08));

    /// <summary>A rectangle segment whose E approximates the vertical stiffness EI = k with its own stored I.</summary>
    private static BeamSegment RectangleOfStiffness(double start, double end, double k)
    {
        double i = InstalledSectionTensor.For(Rectangle, SectionInstallation.Zero).VerticalSecondMoment.MetersToTheFourth;
        return Installed(start, end, k / i, Rectangle);
    }

    private static BeamModel Global(double length, BeamSegment[] segments, Support[] supports, BeamLoad[] loads,
        params double[] releases) => new(BeamMechanics.GlobalBending, M(length), segments, supports, loads,
        releases.Select(x => new MomentRelease(M(x))));

    private static Support Fixed(double x) => new(M(x), SupportType.Fixed);
    private static Support Pinned(double x) => new(M(x), SupportType.Pinned);
    private static Support Roller(double x) => new(M(x), SupportType.Roller);
    private static PointForce Force(double x, double value) => new(M(x), Core.Units.Force.FromNewtons(value));
    private static PointMoment Couple(double x, double value) => new(M(x), Moment.FromNewtonMeters(value));
    private static DistributedLoad Line(double a, double b, double qa, double qb) =>
        new(M(a), M(b), ForcePerLength.FromNewtonsPerMeter(qa), ForcePerLength.FromNewtonsPerMeter(qb));

    private static InstalledResult Solve(BeamModel beam)
    {
        Assert.True(beam.HasManualSection);
        return InstalledSolver.Solve(InstalledBeamModelAdapter.AdaptManualCompatible(beam));
    }

    /// <summary>
    /// The stored operands as an installed test case: a manual section becomes an isotropic section with its selected I,
    /// whose lateral stiffness cannot enter an unloaded lateral direction.
    /// </summary>
    internal static InstalledTestCase Reference(InstalledResult result)
    {
        var input = (ManualCompatibleInput)result.Snapshot;
        return InstalledTestCase.From(new InstalledMechanicalInput(input.Length, input.Sections.Select(s =>
            s is DecoupledGeometrySection geometry ? geometry.Geometry
                : new InstalledSection(s.Start, s.End, s.E, s.VerticalSecondMoment, s.VerticalSecondMoment, 1, 0)),
            input.Primitives));
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Investigation cases
    // -----------------------------------------------------------------------------------------------------------------

    private sealed record Element(double H, double Ei, double Q0 = 0, double Dq = 0, bool Geometry = false);

    private sealed record Node(bool W = false, bool T = false, double Kw = 0, double Kt = 0, double P = 0, double C = 0,
        bool Hinge = false);

    private static readonly Node FixedNode = new(true, true), PinNode = new(true);

    private static (Element[] Elements, Node[] Nodes) Case(int index) => index switch
    {
        0 => ([new(1, 2), new(1, 1, Geometry: true)], [FixedNode, new(), new(P: -1)]),
        1 => ([new(2, 21, -4, 9, true), new(1, 10, 3, -8)], [FixedNode, new(P: -3, C: 5), FixedNode]),
        2 => ([new(1, 6, -5, 1), new(3, 10, -2, 7)], [PinNode, new(P: 4, C: -1), PinNode]),
        3 => ([new(2, 33, 0, -7), new(3, 18, 3, -2, true)], [FixedNode, new(Kw: 7, Kt: 3, P: 2), new(P: -5, C: 3)]),
        4 => ([new(2, 3, 0, -3, true), new(1, 20, 2, -7), new(2, 35, -2, 5, true)],
            [FixedNode, new(Hinge: true), new(P: -2, C: 4), PinNode]),
        _ => Deterministic(index - 5)
    };

    private static (Element[], Node[]) Deterministic(int i) => (
        [
            new(1 + i % 3, (2 + i % 5) * (1 + i % 7), -3 + i % 7, 2 - i % 5, true),
            new(2 + i % 4, (1 + i % 7) * (3 + i % 5), 2 - i % 6, -4 + i % 9)
        ],
        [FixedNode, new(P: i % 5 - 2, C: i % 7 - 3, Kw: 1 + i % 3, Kt: 1 + i % 4), i % 2 == 1 ? PinNode : new(P: -1 - i % 3)]);

    /// <summary>All manual keeps every EI exact (I = 1); mixed installs real rectangles where the case names geometry.</summary>
    internal static BeamModel Build(int index, bool mixed)
    {
        var (elements, nodes) = Case(index);
        var segments = new List<BeamSegment>();
        var supports = new List<Support>();
        var loads = new List<BeamLoad>();
        var releases = new List<double>();
        double x = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            Node node = nodes[i];
            if (node.W)
                supports.Add(node.T ? Fixed(x) : Pinned(x));
            if (node.Kw > 0 || node.Kt > 0)
                supports.Add(Support.CreateSpring(M(x),
                    node.Kw > 0 ? TranslationalStiffness.FromNewtonsPerMeter(node.Kw) : null,
                    node.Kt > 0 ? RotationalStiffness.FromNewtonMetersPerRadian(node.Kt) : null));
            if (node.P != 0)
                loads.Add(Force(x, node.P));
            if (node.C != 0)
                loads.Add(Couple(x, node.C));
            if (node.Hinge)
                releases.Add(x);
            if (i == elements.Length)
                break;
            Element element = elements[i];
            double end = x + element.H;
            segments.Add(mixed && element.Geometry ? RectangleOfStiffness(x, end, element.Ei)
                : Manual(x, end, element.Ei, 1));
            if (element.Q0 != 0 || element.Dq != 0)
                loads.Add(Line(x, end, element.Q0, element.Q0 + element.Dq));
            x = end;
        }
        return Global(x, [.. segments], [.. supports], [.. loads], [.. releases]);
    }

    public static TheoryData<int> AllCases => [.. Enumerable.Range(0, 25)];

    [Theory]
    [MemberData(nameof(AllCases))]
    public void FieldsAndReactionsEncloseTheExactSolutionOfTheStoredOperands(int index)
    {
        foreach (bool mixed in new[] { false, true })
        {
            BeamModel beam = Build(index, mixed);
            // An all-geometric chain would be the installed route; every mixed case keeps a manual section.
            var before = InstalledSolverDiagnostics.PathEntries;
            InstalledResult result = Solve(beam);
            Assert.Equal((before.Scalar + 1, before.Coupled), InstalledSolverDiagnostics.PathEntries);
            string name = $"case {index} {(mixed ? "mixed" : "manual")}";
            Assert.True(CoupledResultChecks.Check(Reference(result), result, name) > 0);
            AssertLateralExactZero(result, name);
        }
    }

    private static void AssertLateralExactZero(InstalledResult result, string name)
    {
        CoupledComponent[] lateral = [CoupledComponent.Wy, CoupledComponent.PsiY, CoupledComponent.Mz, CoupledComponent.Vy];
        void Zero(VerifiedOutput output)
        {
            Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(output.Value));
            Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(output.VerifiedOutputBound));
        }
        foreach (CoupledStation station in result.Stations)
            foreach (CoupledOutputField? side in new[] { station.Left, station.Right })
                if (side is not null)
                    foreach (CoupledComponent component in lateral)
                        Zero(side[component]);
        foreach (CoupledReaction reaction in result.Reactions.Where(r =>
            r.Kind is CoupledReactionKind.ForceY or CoupledReactionKind.MomentZ))
            Zero(reaction.Output);
        Assert.True(result.Reactions.Any(r => r.Kind == CoupledReactionKind.ForceY), name);
    }

    /// <summary>The abstract end fields [w, slope, M, V] and reactions [F, M] per node of result.json.</summary>
    [Theory]
    [InlineData(0, "-3/2 -5/4 0 1", "1 2;0 0;0 0")]
    [InlineData(1, "0 0 198431/928860 96847/154810", "561277/154810 339925/185772;0 0;-96847/154810 198431/928860")]
    [InlineData(2, "0 -3517/10800 0 13/3", "1/3 0;0 0;-13/3 0")]
    public void InvestigationValuesLieInTheCertifiedIntervals(int index, string endField, string reactions)
    {
        BeamModel beam = Build(index, mixed: false);
        InstalledResult result = Solve(beam);
        CoupledOutputField end = result.EvaluateAt(beam.Length.Meters, FieldSide.Left);
        CoupledComponent[] vertical = [CoupledComponent.Wz, CoupledComponent.PsiZ, CoupledComponent.My, CoupledComponent.Vz];
        string[] expected = endField.Split(' ');
        for (int j = 0; j < 4; j++)
            CoupledResultChecks.Encloses(Parse(expected[j]), end[vertical[j]], $"case {index} end {vertical[j]}");
        string[] nodes = reactions.Split(';');
        double x = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            string[] values = nodes[i].Split(' ');
            foreach (var (kind, text) in new[] { (CoupledReactionKind.ForceZ, values[0]), (CoupledReactionKind.MomentY, values[1]) })
            {
                var present = result.Reactions.Where(r => r.Kind == kind && r.Position == x).ToArray();
                // A free direction has no reaction at all; its reference value is zero.
                if (present.Length == 0)
                    Assert.Equal("0", text);
                else
                    CoupledResultChecks.Encloses(Parse(text), Assert.Single(present).Output, $"case {index} node {i} {kind}");
            }
            if (i < beam.Segments.Count)
                x = beam.Segments[i].End.Meters;
        }

        static SolverExactNumber Parse(string text)
        {
            string[] parts = text.Split('/');
            SolverExactNumber numerator = SolverReference.ExactRational.R(int.Parse(parts[0]));
            return parts.Length == 1 ? numerator : numerator / SolverReference.ExactRational.R(int.Parse(parts[1]));
        }
    }

    [Fact]
    public void ReleaseJumpsOnlyTheVerticalSlope()
    {
        InstalledResult result = Solve(Build(4, mixed: true));
        CoupledStation release = Assert.Single(result.Stations, s => s.Position == 2);
        Assert.NotEqual(release.Left![CoupledComponent.PsiZ].Value, release.Right![CoupledComponent.PsiZ].Value);
        Assert.Equal(0, release.Left[CoupledComponent.PsiY].Value);
        Assert.Equal(0, release.Right[CoupledComponent.PsiY].Value);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Stability, range and failure precedence
    // -----------------------------------------------------------------------------------------------------------------

    private static SolverErrorCode Rejected(BeamModel beam)
    {
        var before = InstalledSolverDiagnostics.PathEntries;
        var exception = Assert.Throws<BeamSolverException>(() => new EulerBernoulliBeamSolver().Solve(beam));
        Assert.Equal(before, InstalledSolverDiagnostics.PathEntries);
        return exception.Code;
    }

    private static BeamModel Two(Support[] supports, double e = 1, double i = 1) => Global(2,
        [Manual(0, 1, e, i), Manual(1, 2, e, i)], supports, [Force(1, -1)]);

    [Fact]
    public void LateralStabilityIsRequiredAsForGeometry()
    {
        Support zSpring = Support.CreateSpring(M(2), TranslationalStiffness.FromNewtonsPerMeter(5), null);
        // Vertically stable, but the pin and the z spring leave a lateral rotation about the pin.
        Assert.Equal(SolverErrorCode.UnstableModel, Rejected(Two([Pinned(0), zSpring])));
        Assert.Equal(SolverErrorCode.UnstableModel, Rejected(Two([Pinned(0),
            Support.CreateSpring(M(2), null, RotationalStiffness.FromNewtonMetersPerRadian(5), rigidTranslation: false)])));
        // Axial and vertical mechanisms.
        Assert.Equal(SolverErrorCode.UnstableModel, Rejected(Two([Roller(0), Roller(2)])));
        Assert.Equal(SolverErrorCode.UnstableModel, Rejected(Two([Pinned(0)])));
        new EulerBernoulliBeamSolver().Solve(Two([Fixed(0)]));
        new EulerBernoulliBeamSolver().Solve(Two([Pinned(0), Roller(2)]));
    }

    [Fact]
    public void ValidationPrecedesTheMechanismAndTheMechanismPrecedesTheRange()
    {
        // E I = 1e400 is outside the normal range.
        Assert.Equal(SolverErrorCode.InvalidModel, Rejected(Two([Pinned(3)], 1e200, 1e200)));
        Assert.Equal(SolverErrorCode.UnstableModel, Rejected(Two([Pinned(0)], 1e200, 1e200)));
        Assert.Equal(SolverErrorCode.NumericalFailure, Rejected(Two([Fixed(0)], 1e200, 1e200)));
    }

    [Fact]
    public void ExactProductBelowTheNormalRangeIsRefusedThoughNativeRoundingIsNormal()
    {
        // E I = 2^-1022 (1 - 2^-53), the tie that nearest-even rounds up to the smallest normal number.
        double i = Math.ScaleB(1, -511), e = Math.ScaleB(Math.BitDecrement(1.0), -511);
        Assert.Equal(Math.ScaleB(1, -1022), e * i);
        Assert.Equal(SolverErrorCode.NumericalFailure, Rejected(Two([Fixed(0)], e, i)));
        // Adding a geometric section does not move the refusal to another path.
        Assert.Equal(SolverErrorCode.NumericalFailure, Rejected(Global(2,
            [Manual(0, 1, e, i), Installed(1, 2, 210e9, Rectangle)], [Fixed(0)], [Force(2, -1)])));
    }

    [Fact]
    public void OnlyTheSelectedAxisOfAManualSectionIsRangeChecked()
    {
        var section = new ManualSectionDefinition(Area.FromSquareMeters(1),
            new(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1), SectionModulus.FromCubicMeters(1)),
            new(SectionAxisDesignation.Z, SecondMomentOfArea.FromMetersToTheFourth(1e300), SectionModulus.FromCubicMeters(1)));
        BeamModel With(SectionAxisDesignation axis) => Global(2,
            [new BeamSegment(default, M(2), Material(1e10), section, axis)], [Fixed(0)], [Force(2, -1)]);
        new EulerBernoulliBeamSolver().Solve(With(SectionAxisDesignation.Y));
        Assert.Equal(SolverErrorCode.NumericalFailure, Rejected(With(SectionAxisDesignation.Z)));
    }

    [Fact]
    public void VerticalStiffnessRoundsTheExactStoredProductOnce()
    {
        BeamModel beam = Build(1, mixed: true);
        var input = InstalledBeamModelAdapter.AdaptManualCompatible(beam);
        MechanicalInput vertical = InstalledSolver.VerticalInput(input);
        // IEEE multiplication with a normal result is the exact product of the stored values, rounded once.
        for (int i = 0; i < beam.Segments.Count; i++)
            Assert.Equal(input.Sections[i].E * input.Sections[i].VerticalSecondMoment, vertical.Sections[i].EI);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Resultant and stress certificates
    // -----------------------------------------------------------------------------------------------------------------

    private static ImmutableArray<SegmentBendingStress> Stress(BeamModel beam, InstalledResult result,
        int? maximumSplits = null) =>
        InstalledBendingStress.Find(result, InstalledBeamModelAdapter.AdaptStressGeometry(beam), maximumSplits);

    private static Rational Max(Rational a, Rational b) => a.CompareTo(b) >= 0 ? a : b;
    private static Rational Exact(double value) => Rational.From(SolverExactNumber.From(value));
    private static bool AtMost(Rational a, Rational b) => a.CompareTo(b) <= 0;

    /// <summary>
    /// The exact maxima of every stress side of each manual segment and of |wz| over the beam, from the oracle polynomials.
    /// </summary>
    private static void CheckCertificates(BeamModel beam, InstalledResult result, string name) =>
        CheckCertificates(result, ResultantDisplacement.Find(result), Stress(beam, result), name);

    /// <summary>Checks certificates that were formed elsewhere, for example under another floating-point mode.</summary>
    internal static void CheckCertificates(InstalledResult result, ResultantMaximum maximum,
        ImmutableArray<SegmentBendingStress> stresses, string name)
    {
        CoupledOracleSolutionView view = CoupledOracleSolutionView.Of(Reference(result));
        int segments = stresses.Length;
        var input = (ManualCompatibleInput)result.Snapshot;
        var tension = new Rational?[segments];
        var compression = new Rational?[segments];
        var deflection = (Low: Rational.Zero, High: Rational.Zero);
        for (int e = 0; e < view.Oracle.ElementCount; e++)
        {
            double from = Rational.From(view.Oracle.Position(e)).ToDouble();
            double length = Rational.From(view.Oracle.Length(e)).ToDouble();
            var us = Enumerable.Range(0, 6).Select(k => new Rational(k, 5)).ToArray();
            var fields = Enumerable.Range(0, 6).Select(k => view.Solution.FieldAt(e, SolverReference.ExactRational.Reduced(
                view.Oracle.Length(e) * SolverReference.ExactRational.R(k, 5)))).ToArray();
            Polynomial w = Polynomial.Interpolate(us, [.. fields.Select(f => Rational.From(f.W.Z))]);
            foreach (Polynomial signed in new[] { w, -w })
            {
                var (low, high) = SolverResultantReference.Maximum(signed);
                deflection = (Max(deflection.Low, low), Max(deflection.High, high));
            }
            int segment = Enumerable.Range(0, input.Sections.Length).Single(i =>
                input.Sections[i].Start <= from && from + length / 2 < input.Sections[i].End);
            if (input.Sections[segment] is not ManualSection manual)
                continue;
            Polynomial my = Polynomial.Interpolate(us, [.. fields.Select(f => Rational.From(f.M.Z))]);
            foreach (Polynomial sigma in new[]
            {
                new Polynomial([.. my.Coefficients.Select(c => -c / Exact(manual.PositiveSectionModulus))]),
                new Polynomial([.. my.Coefficients.Select(c => c / Exact(manual.NegativeSectionModulus))])
            })
            {
                Rational top = SolverResultantReference.Maximum(sigma).High;
                Rational bottom = SolverResultantReference.Maximum(-sigma).High;
                tension[segment] = tension[segment] is { } t ? Max(t, top) : top;
                compression[segment] = compression[segment] is { } c ? Max(c, bottom) : bottom;
            }
        }

        Assert.True(AtMost(Exact(maximum.LowerBound), deflection.High) && AtMost(deflection.Low, Exact(maximum.UpperBound)),
            $"{name}: resultant [{maximum.LowerBound:R}, {maximum.UpperBound:R}] misses {deflection.High.ToDouble():R}");

        // The oracle brackets are far below the certificate widths; a relative 1e-30 absorbs them.
        Rational slack = Rational.PowerOfTwo(-100);
        foreach (SegmentBendingStress stress in stresses)
        {
            if (tension[stress.Segment] is not { } expected)
                continue;
            BendingStressExtremum high = stress.MaximumTensileStress, low = stress.MinimumCompressiveStress;
            Assert.IsType<StressWitness.Manual>(high.Witness);
            Assert.IsType<StressWitness.Manual>(low.Witness);
            Assert.True(Contains(high, expected), $"{name} segment {stress.Segment}: tension {high} misses {expected.ToDouble():R}");
            Assert.True(Contains(low, -compression[stress.Segment]!.Value),
                $"{name} segment {stress.Segment}: compression {low} misses {-compression[stress.Segment]!.Value.ToDouble():R}");
        }

        bool Contains(BendingStressExtremum certificate, Rational exact)
        {
            Rational width = slack * Max(Max(exact, -exact), Rational.One);
            return AtMost(Exact(certificate.LowerBound), exact + width) && AtMost(exact - width, Exact(certificate.UpperBound));
        }
    }

    [Theory]
    [MemberData(nameof(AllCases))]
    public void CertificatesEncloseTheExactContinuousExtrema(int index)
    {
        BeamModel beam = Build(index, mixed: true);
        CheckCertificates(beam, Solve(beam), $"case {index}");
    }

    [Fact]
    public void InteriorExtremumOfBothMomentSignsAndJumpsAreFound()
    {
        // Simply supported under +/- uniform loads, with a point moment inside the first and at the segment boundary.
        foreach (double sign in new[] { 1.0, -1.0 })
        {
            BeamModel beam = Global(4, [Manual(0, 2, 7, 3, 0.5), Manual(2, 4, 11, 2, 4)], [Pinned(0), Roller(4)],
                [Line(0, 4, -8 * sign, -8 * sign), Couple(1, 3 * sign), Couple(2, -5 * sign)]);
            CheckCertificates(beam, Solve(beam), $"sign {sign}");
        }
    }

    /// <summary>M in [-2, 3] with W+ = 1 and W- = 2: the tensile maximum is 2, the compressive minimum -3.</summary>
    [Fact]
    public void DirectedModuliKeepTheMomentSigns()
    {
        static ExactInterval Q(long numerator, long denominator = 1) =>
            ExactInterval.Point(CandidateFraction.Quotient(numerator, denominator, 0));
        // sigma+ = -M / 1 and sigma- = M / 2 with M = -2 + 5 t.
        var piece = new StressPiece(0, 1, [new(Q(2), Q(-1)), new(Q(-5), Q(5, 2))], ManualSupport.Instance);
        CandidateFraction tolerance = CandidateFraction.Quotient(1, 100_000_000, 0);
        StressCertificate tension = StressSearch.Find([piece], 1, tolerance, 4096);
        StressCertificate compression = StressSearch.Find([piece], -1, tolerance, 4096);
        Assert.Equal(CandidateFraction.Units(2, 0), tension.Lower);
        Assert.Equal(CandidateFraction.Units(2, 0), tension.Upper);
        Assert.Equal(new StressWitness.Manual(ManualStressSide.Positive), tension.Witness);
        Assert.Equal(CandidateFraction.Units(3, 0), compression.Lower);
        Assert.Equal(CandidateFraction.Units(3, 0), compression.Upper);
        Assert.Equal(new StressWitness.Manual(ManualStressSide.Positive), compression.Witness);
    }

    /// <summary>
    /// q = 2x - 1 as the exact sum of -2^55, +2^55 and 2x - 1 on a cantilever with E = I = 1:
    /// M = 1/6 - x^2/2 + x^3/3, w(1) = 7/120, slope(1) = 1/12.
    /// </summary>
    private static BeamModel Cancellation(double w = 1) => Global(1, [Manual(0, 1, 1, 1, w)], [Fixed(0)],
    [
        Line(0, 1, -Math.ScaleB(1, 55), -Math.ScaleB(1, 55)), Line(0, 1, Math.ScaleB(1, 55), Math.ScaleB(1, 55)),
        Line(0, 1, -1, 1)
    ]);

    [Fact]
    public void LoadCancellationIsCertifiedFromTheOriginalLoads()
    {
        BeamModel beam = Cancellation();
        InstalledResult result = Solve(beam);
        ResultantMaximum maximum = ResultantDisplacement.Find(result);
        SegmentBendingStress stress = Assert.Single(Stress(beam, result));
        Assert.False(result.IsUnloaded);
        Assert.True(AtMost(Exact(maximum.LowerBound), new(7, 120)) && AtMost(new(7, 120), Exact(maximum.UpperBound)));
        Assert.True(AtMost(Exact(stress.MaximumTensileStress.LowerBound), new(1, 6)) &&
            AtMost(new(1, 6), Exact(stress.MaximumTensileStress.UpperBound)));
        Assert.True(AtMost(Exact(stress.MinimumCompressiveStress.LowerBound), new(-1, 6)) &&
            AtMost(new(-1, 6), Exact(stress.MinimumCompressiveStress.UpperBound)));
    }

    [Fact]
    public void RotatedSquareAndCircleUseTheirContourNotTheTabulatedAxis()
    {
        const double a = 0.1, d = 0.1;
        BeamModel beam = Global(3,
        [
            Installed(0, 1, 210e9, new RectangleSectionGeometry(M(a), M(a)), Math.PI / 4),
            Installed(1, 2, 210e9, new CircleSectionGeometry(M(d)), 0.3), Manual(2, 3, 210e9, 1e-5, 2e-4)
        ], [Fixed(0)], [Force(3, -1000)]);
        ImmutableArray<SegmentBendingStress> stress = Stress(beam, Solve(beam));
        // |M| at the left end of each segment: 3000, 2000, 1000 Nm.
        Assert.Equal(3000 * 6 * Math.Sqrt(2) / (a * a * a), stress[0].MaximumTensileStress.UpperBound, 1e-1);
        Assert.Equal(2000 * 32 / (Math.PI * d * d * d), stress[1].MaximumTensileStress.UpperBound, 1e-1);
        Assert.Equal(1000 / 2e-4, stress[2].MaximumTensileStress.UpperBound, 1e-1);
        Assert.IsType<StressWitness.Contour>(stress[0].MaximumTensileStress.Witness);
        Assert.True(stress[1].MaximumTensileStress.Fiber.IsRadial);
        Assert.IsType<StressWitness.Manual>(stress[2].MaximumTensileStress.Witness);
    }

    /// <summary>A downward tip force hogs the cantilever: the +z side is in tension, the -z side in compression.</summary>
    [Fact]
    public void ManualWitnessNamesTheStressedSide()
    {
        BeamModel beam = Global(1, [Manual(0, 1, 1, 1, 0.5)], [Fixed(0)], [Force(1, -8)]);
        SegmentBendingStress stress = Assert.Single(Stress(beam, Solve(beam)));
        Assert.Equal((0d, FieldSide.Right, 16d, new StressWitness.Manual(ManualStressSide.Positive)),
            (stress.MaximumTensileStress.Position, stress.MaximumTensileStress.Side, stress.MaximumTensileStress.Value,
                (StressWitness.Manual)stress.MaximumTensileStress.Witness));
        Assert.Equal((-16d, new StressWitness.Manual(ManualStressSide.Negative)),
            (stress.MinimumCompressiveStress.Value, (StressWitness.Manual)stress.MinimumCompressiveStress.Witness));
    }

    [Fact]
    public void UnloadedBeamGivesExactZerosWithThePositiveManualSide()
    {
        BeamModel beam = Global(2, [Manual(0, 1, 1, 1), Installed(1, 2, 210e9, Rectangle)], [Fixed(0)], []);
        InstalledResult result = Solve(beam);
        Assert.Equal(0, ResultantDisplacement.Find(result).UpperBound);
        ImmutableArray<SegmentBendingStress> stress = Stress(beam, result);
        Assert.Equal(new StressWitness.Manual(ManualStressSide.Positive), stress[0].MaximumTensileStress.Witness);
        Assert.IsType<StressWitness.Contour>(stress[1].MaximumTensileStress.Witness);
        Assert.All(stress, s => Assert.Equal((0d, 0d),
            (s.MaximumTensileStress.UpperBound, s.MinimumCompressiveStress.LowerBound)));
    }

    [Fact]
    public void ManualStressOverflowRefusesAndUnderflowStaysNonzero()
    {
        BeamModel With(double w) => Global(1, [Manual(0, 1, 1, 1, w)], [Fixed(0)], [Force(1, -1e10)]);
        BeamModel overflow = With(double.Epsilon);
        InstalledResult result = Solve(overflow);
        Assert.Equal(KernelFailureCause.NonFinite,
            Assert.Throws<KernelFailureException>(() => Stress(overflow, result)).Cause);

        BeamModel underflow = Global(1, [Manual(0, 1, 1, 1, double.MaxValue)], [Fixed(0)], [Force(1, -1e-30)]);
        SegmentBendingStress tiny = Assert.Single(Stress(underflow, Solve(underflow)));
        Assert.True(tiny.MaximumTensileStress.UpperBound > 0);
        Assert.True(tiny.MinimumCompressiveStress.LowerBound < 0);
    }

    [Fact]
    public void ExhaustedSplitBudgetRefusesWithoutAPartialResult()
    {
        BeamModel beam = Global(1, [Manual(0, 1, 1, 1)], [Pinned(0), Roller(1)], [Line(0, 1, -1, -3)]);
        InstalledResult result = Solve(beam);
        Assert.Equal(KernelFailureCause.Gate,
            Assert.Throws<KernelFailureException>(() => Stress(beam, result, 0)).Cause);
    }
}
