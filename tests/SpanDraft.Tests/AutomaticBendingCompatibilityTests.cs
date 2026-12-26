using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using SpanDraft.Engineering;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/DOMAIN.md#segment-bending: the compatibility rule, the explicit beam contract in model,
/// document, project and recovery formats, the setup and section dialog, the legacy upgrade and the result summary.
/// The mechanical reference values of the solver are checked in SpanDraft.Numerics.Tests.
/// </summary>
public sealed class AutomaticBendingCompatibilityTests
{
    private static readonly Material Steel = new("Steel", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6),
        MaterialStrengthType.Re, MassDensity.FromKilogramsPerCubicMeter(7850));

    private static ManualSectionDefinition Manual(double i = 1e-5, double w = 1e-4, SectionAxisDesignation axis = SectionAxisDesignation.Y) =>
        new(Area.FromSquareMeters(.003), new ManualSectionAxis(axis, SecondMomentOfArea.FromMetersToTheFourth(i),
            SectionModulus.FromCubicMeters(w)));

    private static RectangleSectionGeometry Rectangle => new(M(.04), M(.08));
    private static RectangleSectionGeometry Square => new(M(.05), M(.05));
    private static CircleSectionGeometry Circle => new(M(.06));
    private static AngleSectionGeometry Angle => new(M(.1), M(.06), M(.008), M(.01));

    private static SegmentBending Y => new SegmentBending.PlanarAxis(SectionAxisDesignation.Y);
    private static SegmentBending.InstalledGeometry Turned(double radians) => new(SectionInstallation.FromRadians(radians));
    private static SectionDescription ManualDescription => new(Manual(), Y);
    private static SectionDescription Installed(IGeometricSectionDefinition section, double radians) => new(section, Turned(radians));

    private static BendingCompatibility Evaluate(params SectionDescription[] sections) =>
        BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, sections);

    // ---- The single rule ------------------------------------------------------------------------------------------

    public static TheoryData<string, bool> WithManual => new()
    {
        { "rectangle 0", true }, { "rectangle 90", true }, { "rectangle 180", true }, { "rectangle 30", false },
        { "rectangle near 0", false }, { "rectangle near 90", false }, { "square 45", true }, { "circle any", true },
        { "angle principal u", true }, { "angle stored", false }, { "thin plate near 90", false }
    };

    private static SectionDescription Candidate(string name) => name switch
    {
        "rectangle 0" => Installed(Rectangle, 0),
        "rectangle 90" => Installed(Rectangle, Math.PI / 2),
        "rectangle 180" => Installed(Rectangle, Math.PI),
        "rectangle 30" => Installed(Rectangle, Math.PI / 6),
        "rectangle near 0" => Installed(Rectangle, 1e-9),
        "rectangle near 90" => Installed(Rectangle, Math.PI / 2 + 1e-9),
        "square 45" => Installed(Square, Math.PI / 4),
        "circle any" => Installed(Circle, 1.2345678901234567),
        "angle principal u" => new(Angle, new SegmentBending.InstalledGeometry(
            SectionInstallation.FromPlanarAxis(Angle, SectionAxisDesignation.U))),
        "angle stored" => Installed(Angle, 0),
        "thin plate near 90" => Installed(new RectangleSectionGeometry(M(1e-6), M(1)), Math.PI / 2 + 1e-9),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    [Theory]
    [MemberData(nameof(WithManual))]
    public void ManualSectionsAcceptExactlyTheDecoupledInstallationsInEitherOrder(string name, bool compatible)
    {
        var geometry = Candidate(name);
        foreach (var chain in new[] { new[] { ManualDescription, geometry }, [geometry, ManualDescription] })
        {
            var result = Evaluate(chain);
            Assert.Equal(compatible, result.IsValid);
            Assert.True(result.HasManual);
            Assert.Equal(!compatible, result.HasCoupled);
            if (!compatible)
                Assert.Equal(new BendingIssue(BendingIncompatibility.CoupledWithManual, Array.IndexOf(chain, geometry)),
                    Assert.Single(result.Issues));
        }
        // Without a manual section every installation is allowed.
        Assert.True(Evaluate(geometry, Installed(Rectangle, Math.PI / 6)).IsValid);
    }

    [Fact]
    public void UnsupportedDescriptionsAreRejectedAndAnEmptyPartialChainRestrictsNothing()
    {
        Assert.True(Evaluate().IsValid);
        BendingIncompatibility Only(BeamMechanics mechanics, SectionDescription description) =>
            Assert.Single(BendingCompatibility.Evaluate(mechanics, [description]).Issues).Reason;
        Assert.Equal(BendingIncompatibility.AxisSectionNotManual, Only(BeamMechanics.GlobalBending, new(Rectangle, Y)));
        Assert.Equal(BendingIncompatibility.InstalledSectionNotGeometric, Only(BeamMechanics.GlobalBending, new(Manual(), Turned(0))));
        Assert.Equal(BendingIncompatibility.InstalledInLegacyPlanar, Only(BeamMechanics.LegacyPlanar, new(Rectangle, Turned(0))));
        Assert.Equal(BendingIncompatibility.MissingAxis, Only(BeamMechanics.GlobalBending, new(Manual(axis: SectionAxisDesignation.Z), Y)));
        Assert.Equal(BendingIncompatibility.UnsupportedDescription, Only(BeamMechanics.GlobalBending, default));
        Assert.Equal(BendingIncompatibility.UnknownMechanics, Only((BeamMechanics)7, ManualDescription));
        Assert.True(BendingCompatibility.Evaluate(BeamMechanics.LegacyPlanar, [new(Rectangle, Y), ManualDescription]).IsValid);
    }

    private static BeamSegment Segment(double start, double end, SectionDescription description, Material? material = null) =>
        new(M(start), M(end), material ?? Steel, description.Section, description.Bending);

    private static BeamModel Model(BeamMechanics mechanics, params BeamSegment[] segments) =>
        new(mechanics, segments[^1].End, segments, [new Support(M(0), SupportType.Fixed)], []);

    [Fact]
    public void TheBeamContractIsExplicitAndTheModelEnforcesTheSameRule()
    {
        var mixed = new[] { Segment(0, 1, ManualDescription), Segment(1, 2, Installed(Rectangle, 0)) };
        Assert.Equal(BeamMechanics.GlobalBending, Model(BeamMechanics.GlobalBending, mixed).Mechanics);
        Assert.Throws<ArgumentException>(() => new BeamModel(M(2), mixed, [], []));
        Assert.Throws<ArgumentException>(() => Model(BeamMechanics.GlobalBending,
            Segment(0, 1, ManualDescription), Segment(1, 2, Installed(Rectangle, Math.PI / 6))));
        Assert.Equal(BeamMechanics.LegacyPlanar, new BeamModel(M(1), [Segment(0, 1, new(Rectangle, Y))], [], []).Mechanics);
        Assert.Equal(BeamMechanics.GlobalBending, new BeamModel(M(1), [Segment(0, 1, Installed(Rectangle, .3))], [], []).Mechanics);
        var manualOnly = Model(BeamMechanics.GlobalBending, Segment(0, 1, ManualDescription));
        Assert.True(manualOnly.HasManualSection);
        Assert.False(BeamModelMechanicalComparer.AreEquivalent(manualOnly, Model(BeamMechanics.LegacyPlanar, Segment(0, 1, ManualDescription))));
    }

    [Fact]
    public void TheSelectedManualAxisAndItsModulusAreMechanical()
    {
        var both = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)),
            new ManualSectionAxis(SectionAxisDesignation.Z, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(2e-4)));
        BeamModel With(ISectionDefinition section, SectionAxisDesignation axis) => Model(BeamMechanics.GlobalBending,
            Segment(0, 1, new(section, new SegmentBending.PlanarAxis(axis))));
        Assert.False(BeamModelMechanicalComparer.AreEquivalent(With(both, SectionAxisDesignation.Y), With(both, SectionAxisDesignation.Z)));
        Assert.False(BeamModelMechanicalComparer.AreEquivalent(With(Manual(), SectionAxisDesignation.Y), With(Manual(w: 2e-4), SectionAxisDesignation.Y)));
        Assert.True(BeamModelMechanicalComparer.AreEquivalent(With(Manual(), SectionAxisDesignation.Y), With(Manual(), SectionAxisDesignation.Y)));
    }

    [Fact]
    public void CoreAndTheSolverNameTheSameVerticalPrincipalMomentBitForBit()
    {
        foreach (var (section, radians) in new (IGeometricSectionDefinition, double)[]
            { (Rectangle, 0), (Rectangle, Math.PI / 2), (Rectangle, -Math.PI / 2), (Square, .7), (Circle, 2),
              (Angle, SectionInstallation.FromPlanarAxis(Angle, SectionAxisDesignation.U).Radians),
              (Angle, SectionInstallation.FromPlanarAxis(Angle, SectionAxisDesignation.V).Radians) })
        {
            var beam = Model(BeamMechanics.GlobalBending, Segment(0, 1, ManualDescription), Segment(1, 2, Installed(section, radians)));
            var core = InstalledSectionTensor.For(section, SectionInstallation.FromRadians(radians)).VerticalSecondMoment;
            Assert.Equal(BitConverter.DoubleToInt64Bits(core.MetersToTheFourth), BitConverter.DoubleToInt64Bits(
                InstalledBeamModelAdapter.AdaptManualCompatible(beam).Sections[1].VerticalSecondMoment));
        }
        Assert.Throws<InvalidOperationException>(() =>
            InstalledSectionTensor.For(Rectangle, SectionInstallation.FromRadians(.3)).VerticalSecondMoment);
    }

    // ---- Analysis and Engineering ---------------------------------------------------------------------------------

    // Investigation case 0: cantilever, two unit elements with EI = 2 and 1, a unit force downwards at the tip.
    private static BeamModel Cantilever(bool mixed)
    {
        var unit = new Material("Unit", Pressure.FromPascals(1), Pressure.FromPascals(10), MaterialStrengthType.Re);
        double inertia = InstalledSectionTensor.For(Rectangle, SectionInstallation.Zero).VerticalSecondMoment.MetersToTheFourth;
        var second = mixed
            ? Segment(1, 2, Installed(Rectangle, 0), new Material("Scaled", Pressure.FromPascals(1 / inertia),
                Pressure.FromPascals(235e6), MaterialStrengthType.Re))
            : Segment(1, 2, new(Manual(1, 1), Y), unit);
        return new(BeamMechanics.GlobalBending, M(2), [Segment(0, 1, new(Manual(2, 1), Y), unit), second],
            [new Support(M(0), SupportType.Fixed)], [new PointForce(M(2), Force.FromNewtons(-1))]);
    }

    private static BeamAnalysisResult Analyze(BeamModel beam)
    {
        var outcome = BeamAnalysis.Analyze(beam, allowInstalledGeometry: true);
        Assert.True(outcome.IsSuccess, outcome.Failure?.Code.ToString());
        return outcome.Result!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMixedCantileverRunsThroughAnalysisWithZeroLateralFields(bool mixed)
    {
        var result = Analyze(Cantilever(mixed));
        var tip = result.Solution.Nodes[^1];
        Assert.Equal(-1.5, tip.TransverseDisplacement.Meters, 12);
        Assert.Equal(-1.25, tip.RotationRadians, 12);
        Assert.Equal(0d, tip.DisplacementY!.Value.Meters);
        var support = result.Solution.Nodes[0];
        Assert.Equal(1, support.ReactionY!.Value.Newtons, 12);
        Assert.Equal(2, support.ReactionMoment!.Value.NewtonMeters, 12);
        var maximum = result.Engineering.ResultantDisplacement!;
        Assert.InRange(1.5, maximum.LowerBound.Meters - 1e-12, maximum.UpperBound.Meters + 1e-12);

        // Segment 0: |M| = 2 on W = 1 and yield 10 gives the exact factor 5; it governs and its witness is a side.
        Assert.Equal(0, result.Engineering.GoverningSegmentIndex);
        Assert.InRange(result.Engineering.SafetyFactor, 5 - 1e-6, 5);
        var first = result.Engineering.SegmentAssessments[0].InstalledStress!.GoverningWitness;
        Assert.NotNull(first.ManualSide);
        Assert.Null(first.Fiber);
        var second = result.Engineering.SegmentAssessments[1].InstalledStress!.GoverningWitness;
        Assert.Equal(mixed, second.Fiber is not null);
        Assert.Equal(!mixed, second.ManualSide is not null);
    }

    [Fact]
    public void EqualSafetyGovernsTheFirstSegment()
    {
        var beam = new BeamModel(BeamMechanics.GlobalBending, M(2),
            [Segment(0, 1, ManualDescription), Segment(1, 2, ManualDescription)],
            [new Support(M(0), SupportType.Fixed)], [new PointMoment(M(2), Moment.FromNewtonMeters(100))]);
        Assert.Equal(0, Analyze(beam).Engineering.GoverningSegmentIndex);
    }

    [Fact]
    public void TheInstalledSummaryShowsNominalMaximaAndCertifiedSafety()
    {
        // A rotated rectangle couples both planes.
        var beam = new BeamModel(BeamMechanics.GlobalBending, M(2), [Segment(0, 2, Installed(Rectangle, .6))],
            [new Support(M(0), SupportType.Fixed)], [new PointForce(M(2), Force.FromNewtons(-1234.5))]);
        var result = Analyze(beam);
        var state = new AnalysisPresentationState(AnalysisPresentationKind.Success, result);
        var assessment = result.Engineering.GoverningSegment;
        var row = state.FormatAssessment(assessment, showHeading: false);
        Assert.Equal(QuantityFormatter.FormatResult(result.Engineering.TransverseDisplacementMagnitude.Meters, QuantityKind.TransverseDisplacement, state.Options), state.Displacement);
        Assert.Equal(QuantityFormatter.FormatResult(result.Engineering.BendingMomentMagnitude.NewtonMeters, QuantityKind.Moment, state.Options), state.Moment);
        Assert.Equal(QuantityFormatter.FormatResult(assessment.MaximumBendingStress.Pascals, QuantityKind.Stress, state.Options), row.Stress);
        Assert.InRange(result.Engineering.SafetyFactor, 2.075, 2.08);
        Assert.Equal(2.07.ToString(System.Globalization.CultureInfo.CurrentCulture), row.SafetyFactor);
        Assert.Null(row.StressToolTip);
        Assert.Null(row.SafetyToolTip);
    }

    [Fact]
    public void NominalMaximaRemainOnTheirSideOfADisplayRoundingBoundary()
    {
        var beam = new BeamModel(BeamMechanics.GlobalBending, M(1), [Segment(0, 1, Installed(Rectangle, 0))],
            [new Support(M(0), SupportType.Fixed)], []);
        var result = Analyze(beam);
        var original = result.Engineering;
        // The narrow certificate straddles the three-digit rounding boundary in mm and N·m.
        var displacement = new ResultantMaximum(1, FieldSide.Left, .001234999999, .001234999999, .001235000001, 2e-12);
        var moment = new ResultantMaximum(1, FieldSide.Left, 1.234999999, 1.234999999, 1.235000001, 2e-9);
        var maxima = new CertifiedResultantMaxima(new(displacement, moment, moment));
        var engineering = new BeamEngineeringResult(original.CriticalTransverseDisplacement, original.CriticalBendingMoment,
            original.SegmentAssessments, 0, maxima);
        using var culture = new UiCultureScope("en-US");
        var state = new AnalysisPresentationState(AnalysisPresentationKind.Success, new(result.Solution, engineering));
        Assert.Equal("1.23 mm", state.Displacement);
        Assert.Equal("1.23 N·m", state.Moment);
        Assert.Equal("1.24 mm", QuantityFormatter.FormatResult(displacement.UpperBound, QuantityKind.TransverseDisplacement, state.Options));
        Assert.Equal("1.24 N·m", QuantityFormatter.FormatResult(moment.UpperBound, QuantityKind.Moment, state.Options));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void InstalledSegmentRowsDistinguishProofLocalAccuracyAndSaturation(string locale)
    {
        using var culture = new UiCultureScope(locale);
        var state = new AnalysisPresentationState(AnalysisPresentationKind.Success, null,
            new(UnitProfile.UnitedStates, 3));
        ProjectOverviewSegmentAssessment Row(double value, double lower, double upper, double factor)
        {
            var tension = new BendingStressExtremum(0, FieldSide.Right,
                new StressWitness.Manual(ManualStressSide.Positive), value, lower, upper, upper - lower);
            var compression = new BendingStressExtremum(0, FieldSide.Right,
                new StressWitness.Manual(ManualStressSide.Negative), -value, -upper, -lower, upper - lower);
            var stress = new InstalledSegmentStress(new(tension), new(compression));
            return state.FormatAssessment(new(0, new(Moment.FromNewtonMeters(0), M(0), EvaluationSide.Right), Pressure.FromPascals(value), factor, stress), false);
        }

        string unit = state.Options.Profile[QuantityKind.Stress].Symbol;
        var zero = Row(0, 0, 0, double.PositiveInfinity);
        Assert.Equal("0 " + unit, zero.Stress);
        Assert.Equal("∞", zero.SafetyFactor);
        Assert.Null(zero.StressToolTip);
        Assert.Null(zero.SafetyToolTip);

        var unproved = Row(0, 0, 1.23, 1.2);
        Assert.Equal("≤ " + QuantityFormatter.FormatBound(1.23, QuantityKind.Stress, state.Options, upper: true), unproved.Stress);
        Assert.Equal(locale == "de-DE" ? "≥ 1,19" : "≥ 1.19", unproved.SafetyFactor);
        Assert.Contains(locale == "de-DE" ? "Spannungsgrenze" : "stress limit", unproved.StressToolTip!);
        Assert.NotEmpty(unproved.SafetyToolTip!);
        Assert.True(Row(1, 1, 1.01, 1).HasStressBound);

        var saturated = Row(1, 1, 1, double.MaxValue);
        Assert.False(saturated.HasStressBound);
        Assert.Equal("≥ 179" + "\u00a0·\u00a010³⁰⁶", saturated.SafetyFactor);
        Assert.NotEmpty(saturated.SafetyToolTip!);

        var subnormal = Row(1, 1, 1, double.Epsilon);
        Assert.False(subnormal.HasStressBound);
        Assert.Equal((locale == "de-DE" ? "≥ 4,94" : "≥ 4.94") + " · 10⁻³²⁴", subnormal.SafetyFactor);
        Assert.False(Row(1, 1, 1, Math.ScaleB(1, -1022)).HasSafetyBound);
    }

    [Theory]
    [InlineData(EngineeringNotation.Automatic)]
    [InlineData(EngineeringNotation.Off)]
    public void CertifiedSafetyDigitsStayBelowTheStoredBinary64Value(EngineeringNotation notation)
    {
        using var culture = new UiCultureScope("en-US");
        for (int digits = 1; digits <= 5; digits++)
        {
            var options = new ResultPresentationOptions(significantDigits: digits, notation: notation);
            foreach (double value in new[] { 1.2, double.Epsilon, double.MaxValue })
            {
                string text = QuantityFormatter.FormatCertifiedSafetyFactor(value, options);
                string[] parts = text.Replace("\u202f", "").Split("\u00a0·\u00a010");
                int exponent = parts.Length == 1 ? 0 : value == double.Epsilon ? -324 : 306;
                if (parts.Length > 1)
                    Assert.Equal(value == double.Epsilon ? "⁻³²⁴" : "³⁰⁶", parts[1]);
                Assert.Equal(notation == EngineeringNotation.Automatic && value != 1.2, parts.Length == 2);
                var shown = PresentationNumber.Parse(parts[0]) * PresentationNumber.PowerOfTen(exponent);
                Assert.False(shown.IsZero);
                Assert.True(shown.CompareTo(PresentationNumber.FromBinary64(value)) <= 0, text);
            }
        }
        var normal = new ResultPresentationOptions(significantDigits: 2);
        Assert.Equal("1.1", QuantityFormatter.FormatCertifiedSafetyFactor(1.2, normal));
        Assert.Equal("1.2", QuantityFormatter.FormatResult(1.2, QuantityKind.SafetyFactor, normal));
    }

    [Theory]
    [InlineData(EngineeringNotation.Off)]
    [InlineData(EngineeringNotation.Automatic)]
    public void ATinyCertifiedBoundIsNotShownAsZero(EngineeringNotation notation)
    {
        // The summary relies on result rounding keeping a nonzero bound nonzero.
        var options = new ResultPresentationOptions(significantDigits: 3, notation: notation);
        Assert.NotEqual("0", QuantityFormatter.FormatResultNumber(1e-3, QuantityKind.Stress, options));
        Assert.NotEqual("0", QuantityFormatter.FormatResultNumber(1e-12, QuantityKind.TransverseDisplacement, options));
    }

    [Fact]
    public void SegmentAssessmentsSeparateLargestStressFromGoverningSafety()
    {
        var strong = new Material("Strong", Steel.YoungsModulus, Pressure.FromPascals(2000e6), MaterialStrengthType.Re);
        // The cantilever moment is larger in the first segment; its reserve is nevertheless larger than the second's.
        var beam = new BeamModel(BeamMechanics.GlobalBending, M(2),
            [Segment(0, 1, new(Manual(1e-5, 1e-4), Y), strong), Segment(1, 2, new(Manual(1e-5, 1e-4), Y))],
            [new Support(M(0), SupportType.Fixed)], [new PointForce(M(2), Force.FromNewtons(-1000))]);
        var result = Analyze(beam);
        Assert.Equal(1, result.Engineering.GoverningSegmentIndex);
        var state = new AnalysisPresentationState(AnalysisPresentationKind.Success, result);
        // The first segment reaches 20 MPa, the governing second one 10 MPa.
        Assert.InRange(result.Engineering.SegmentAssessments[0].InstalledStress!.MagnitudeLowerBound.Pascals, 19.9e6, 20.1e6);
        Assert.InRange(result.Engineering.GoverningSegment.MaximumBendingStress.Pascals, 9.9e6, 10.1e6);
        var first = state.FormatAssessment(result.Engineering.SegmentAssessments[0], showHeading: true);
        var second = state.FormatAssessment(result.Engineering.SegmentAssessments[1], showHeading: true);
        Assert.StartsWith("20 ", first.Stress);
        Assert.StartsWith("10 ", second.Stress);
        Assert.False(first.IsGoverning);
        Assert.True(second.IsGoverning);
    }

    [Fact]
    public void ACancellingLoadIsNotPresentedAsProvenZero()
    {
        var unit = new Material("Unit", Pressure.FromPascals(1), Pressure.FromPascals(235e6), MaterialStrengthType.Re);
        double large = Math.Pow(2, 55);
        DistributedLoad Line(double a, double b) => new(M(0), M(1), ForcePerLength.FromNewtonsPerMeter(a), ForcePerLength.FromNewtonsPerMeter(b));
        var beam = new BeamModel(BeamMechanics.GlobalBending, M(1), [Segment(0, 1, new(Manual(1, 1), Y), unit)],
            [new Support(M(0), SupportType.Fixed)], [Line(-large, -large), Line(large, large), Line(-1, 1)]);
        var result = Analyze(beam);
        var state = new AnalysisPresentationState(AnalysisPresentationKind.Success, result);
        var stress = result.Engineering.SegmentAssessments[0].InstalledStress!;
        Assert.False(stress.IsZeroStressProven);
        Assert.InRange(1d / 6, stress.MagnitudeLowerBound.Pascals, stress.MagnitudeUpperBound.Pascals);
        Assert.InRange(7d / 120, result.Engineering.ResultantDisplacement!.LowerBound.Meters, result.Engineering.ResultantDisplacement.UpperBound.Meters);
        Assert.NotEqual("[0; 0] MPa", state.FormatAssessment(result.Engineering.GoverningSegment, false).Stress);
        Assert.True(double.IsFinite(result.Engineering.SafetyFactor));
    }

    // ---- Document, project format and setup recovery ---------------------------------------------------------------

    private const double Quarter = Math.PI / 2;

    private static EditorSegment Piece(ISectionDefinition section, SegmentBending bending, double length = 1) =>
        new(Steel, section, bending) { Length = M(length) };

    private static EditorDocument Global(params EditorSegment[] segments) => new(segments,
        [new EditorSupport(Guid.NewGuid(), M(0), SupportType.Fixed, "A")], mechanics: BeamMechanics.GlobalBending);

    private static EditorDocument Mixed() => Global(Piece(Manual(), Y), Piece(Rectangle, Turned(Quarter)));

    private static JsonNode Wire(EditorDocument document) => JsonNode.Parse(ProjectFileCodec.Serialize(new(document, new())))!;
    private static ProjectState Read(JsonNode root) => ProjectFileCodec.Deserialize(Encoding.UTF8.GetBytes(root.ToJsonString()));

    [Fact]
    public void MixedAndManualOnlyProjectsRoundTripWithTheirContract()
    {
        var mixed = Mixed();
        var wire = Wire(mixed);
        Assert.Equal(ProjectFileCodec.Version, wire["formatVersion"]!.GetValue<int>());
        Assert.Null(wire["document"]!["mechanics"]);
        Assert.Equal("y", wire["document"]!["bendingAxis"]!.GetValue<string>());
        Assert.Equal(1, wire["document"]!["furtherSegments"]![0]!["installation"]!["quarterTurns"]!.GetValue<int>());
        Assert.Equal(0d, wire["document"]!["furtherSegments"]![0]!["installation"]!["offsetRadians"]!.GetValue<double>());
        var read = Read(wire).Document;
        Assert.True(ProjectState.DocumentContentEquals(mixed, read));
        Assert.Equal(BeamMechanics.GlobalBending, read.Mechanics);

        var global = Global(Piece(Manual(), Y));
        var legacy = new EditorDocument(global.Segments, global.Supports);
        Assert.Equal(BeamMechanics.LegacyPlanar, legacy.Mechanics);
        Assert.NotEqual(global, legacy);
        Assert.False(BeamModelMechanicalComparer.AreEquivalent(global.ToBeamModel(), legacy.ToBeamModel()));
        Assert.Equal(EditorChangeKind.Mechanical, EditorChangeClassifier.Classify(new(legacy, new()), new(global, new())));
        Assert.Equal(BeamMechanics.GlobalBending, Read(Wire(global)).Document.Mechanics);
        Assert.Equal(BeamMechanics.GlobalBending, Read(Wire(legacy)).Document.Mechanics);
    }

    [Theory]
    [InlineData("obsolete mechanics")]
    [InlineData("unknown mechanics")]
    [InlineData("both representations")]
    [InlineData("no representation")]
    [InlineData("coupled with manual")]
    [InlineData("installed manual")]
    [InlineData("geometric axis")]
    [InlineData("installed in planar")]
    public void MalformedCurrentProjectsAreFormatErrors(string defect)
    {
        var root = Wire(Mixed());
        var document = root["document"]!.AsObject();
        var further = document["furtherSegments"]![0]!.AsObject();
        switch (defect)
        {
            case "obsolete mechanics": document["mechanics"] = null; break;
            case "unknown mechanics": document["mechanics"] = "spatial"; break;
            case "both representations": further["bendingAxis"] = "y"; break;
            case "no representation": further.Remove("installation"); break;
            case "coupled with manual": further["installation"]!["offsetRadians"] = .3; break;
            case "installed manual": document.Remove("bendingAxis"); document["installation"] = new JsonObject { ["quarterTurns"] = 0, ["offsetRadians"] = 0 }; break;
            case "geometric axis": further.Remove("installation"); further["bendingAxis"] = "y"; break;
            case "installed in planar": document["mechanics"] = "legacyPlanar"; break;
        }
        Assert.Throws<ProjectFormatException>(() => Read(root));
    }

    [Fact]
    public void VersionSixNamesItsContractByAHomogeneousChainAndStaysInvalidWhenMixed()
    {
        JsonNode Six(EditorDocument document)
        {
            var root = Wire(document);
            root["formatVersion"] = 6;
            var wire = root["document"]!;
            var segments = (wire["furtherSegments"]?.AsArray() ?? []).Prepend(wire).Zip(document.Segments);
            foreach (var (node, segment) in segments)
            {
                node!.AsObject().Remove("installation");
                if (segment.Bending is SegmentBending.InstalledGeometry installed)
                    node["installationAngleRadians"] = installed.Installation.Radians;
                else
                    node["bendingAxis"] = SectionAxisWire.Write(segment.BendingAxis);
            }
            return root;
        }
        Assert.Equal(BeamMechanics.GlobalBending, Read(Six(Global(Piece(Rectangle, Turned(.3))))).Document.Mechanics);
        Assert.Equal(BeamMechanics.GlobalBending, Read(Six(new EditorDocument([Piece(Rectangle, Y)]))).Document.Mechanics);
        Assert.Throws<ProjectFormatException>(() => Read(Six(Mixed())));
    }

    private static readonly DateTimeOffset Written = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private static ProjectSetupDraft PartialDraft() => new(M(1), Steel, Manual(), Y, FurtherSegments:
    [
        new(null, null, null, new SegmentBending.InstalledGeometry(SectionInstallation.Zero), null),
        new(M(2), Steel, Rectangle, Turned(Quarter), "Bar")
    ], Mechanics: BeamMechanics.GlobalBending);

    [Fact]
    public void SetupRecoveryKeepsConfirmedFieldsAndWritesNoPlaceholderAxis()
    {
        var draft = PartialDraft();
        var bytes = ProjectSetupRecovery.Encode(new(draft, Written));
        var root = JsonNode.Parse(bytes)!;
        Assert.Equal(6, root["recoveryVersion"]!.GetValue<int>());
        var empty = root["draft"]!["furtherSegments"]![0]!.AsObject();
        Assert.False(empty.ContainsKey("bendingAxis"));
        Assert.False(empty.ContainsKey("installation"));
        var restored = ProjectSetupRecovery.Decode(bytes).Draft;
        Assert.True(draft.ContentEquals(restored));
        Assert.Equal(BeamMechanics.GlobalBending, restored.Mechanics);

        var nothing = new ProjectSetupDraft(Mechanics: BeamMechanics.GlobalBending);
        var emptyRoot = JsonNode.Parse(ProjectSetupRecovery.Encode(new(nothing, Written)))!["draft"]!.AsObject();
        Assert.False(emptyRoot.ContainsKey("bendingAxis"));
        Assert.True(nothing.ContentEquals(ProjectSetupRecovery.Decode(ProjectSetupRecovery.Encode(new(nothing, Written))).Draft));
        Assert.False(nothing.ContentEquals(new ProjectSetupDraft(Mechanics: BeamMechanics.LegacyPlanar)));
    }

    [Theory]
    [InlineData("obsolete mechanics")]
    [InlineData("coupled with manual")]
    [InlineData("confirmed without bending")]
    [InlineData("installed in planar")]
    public void MalformedSetupRecoveryFiveIsRejected(string defect)
    {
        var root = JsonNode.Parse(ProjectSetupRecovery.Encode(new(PartialDraft(), Written)))!;
        var draft = root["draft"]!.AsObject();
        var bar = draft["furtherSegments"]![1]!.AsObject();
        switch (defect)
        {
            case "obsolete mechanics": draft["mechanics"] = null; break;
            case "coupled with manual": bar["installation"]!["offsetRadians"] = .3; break;
            case "confirmed without bending": bar.Remove("installation"); break;
            case "installed in planar": draft["mechanics"] = "legacyPlanar"; break;
        }
        Assert.Throws<ProjectFormatException>(() => ProjectSetupRecovery.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
    }

    [Fact]
    public void SetupRecoveryThreeStaysGlobalGeometry()
    {
        var draft = new ProjectSetupDraft(M(1), Steel, Rectangle, Turned(.3), Mechanics: BeamMechanics.GlobalBending);
        var root = JsonNode.Parse(ProjectSetupRecovery.Encode(new(draft, Written)))!;
        root["recoveryVersion"] = 3;
        root["draft"]!.AsObject().Remove("installation");
        root["draft"]!["installationAngleRadians"] = .3;
        var restored = ProjectSetupRecovery.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).Draft;
        Assert.Equal(BeamMechanics.GlobalBending, restored.Mechanics);
        Assert.True(draft.ContentEquals(restored));
    }

    [Fact]
    public void EveryDocumentChangeKeepsTheContract()
    {
        var document = Global(Piece(Manual(), Y), Piece(Rectangle, Turned(Quarter)));
        var first = document.Segments[0].Id;
        Assert.All(new[]
        {
            document.WithSupports(document.Supports), document.WithLoads([]), document.WithDistributedLoads([]),
            document.WithMomentReleases([]), document with { Length = M(3) }, document with { SelfWeight = new(Guid.NewGuid(), true) },
            document.ResizeSegment(first, M(2)).Document!, document.DuplicateSegment(first).Document!,
            document.RemoveSegment(first).Document!
        }, changed => Assert.Equal(BeamMechanics.GlobalBending, changed.Mechanics));
        // A coupled section next to a manual one rejects the change and leaves the document as it is.
        var rejected = document.AddSegment(Piece(Rectangle, Turned(.3)));
        Assert.Equal(GeometryRejection.IncompatibleSections, rejected.Rejection);
        Assert.Null(rejected.Document);
        Assert.Equal(Strings.CoupledWithManualBlocked, rejected.Message);
    }

    // ---- Setup and section dialog ----------------------------------------------------------------------------------

    private static MainWindowViewModel NewProject()
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        return main;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewProjectIsRegularWhateverItsFirstSectionAndOffersNoUpgrade(bool manualFirst)
    {
        var main = NewProject();
        main.Setup.SelectedSection = manualFirst ? Manual() : Rectangle;
        CompleteSetup(main);
        Assert.Equal(BeamMechanics.GlobalBending, main.Setup.Mechanics);
        Assert.True(await main.Setup.ConfirmAsync());
        Assert.Equal(BeamMechanics.GlobalBending, main.Editor!.Document.Mechanics);
        main.EditProject();
    }

    // The setup of a new project with a second segment, which is selected.
    private static MainWindowViewModel TwoSegments(ISectionDefinition first)
    {
        var main = NewProject();
        main.Setup.SelectedSection = first;
        CompleteSetup(main);
        main.Setup.AddSegmentCommand.Execute(null);
        main.Setup.SelectedSegmentIndex = 1;
        return main;
    }

    private static void Type(SectionDefinitionInput input, string text) { input.PendingText = text; input.Commit(); }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void ARestrictedOrientationUsesResultPrecisionOnTheSegmentCardWithoutChangingTheExactChoice(string language)
    {
        using var culture = new UiCultureScope(language);
        var main = TwoSegments(Manual());
        main.Setup.SelectedSection = Angle;
        var card = main.Setup.SelectedCard;
        Assert.True(card.DiscreteInstallation);
        var exact = card.Choices.First(c => c.Installation.OffsetRadians != 0).Installation;
        card.ApplyAngle(exact);
        var coarse = card.AngleText;
        Assert.DoesNotContain("≈", coarse);

        main.Setup.ApplyResultPresentation(new SpanDraft.Desktop.Presentation.ResultPresentationOptions(significantDigits: 5));

        Assert.NotEqual(coarse, card.AngleText);
        Assert.DoesNotContain("≈", card.AngleText);
        Assert.Equal(exact, Assert.IsType<SegmentBending.InstalledGeometry>(main.Setup.Bending).Installation);
    }

    [Fact]
    public async Task ReopeningAndChangingDisplayPrecisionPreserveTheExactInstallation()
    {
        foreach (var original in new[] { SectionInstallation.FromRadians(Math.PI / 6), SectionInstallation.FromParts(1, -double.Epsilon) })
        {
            var reopened = Read(Wire(Global(Piece(Rectangle, new SegmentBending.InstalledGeometry(original))))).Document;
            var saved = Assert.IsType<SegmentBending.InstalledGeometry>(reopened.Segments[0].Bending).Installation;
            Assert.Equal(original, saved);
            var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(saved)));
            model.ApplyResultPresentation(new SpanDraft.Desktop.Presentation.ResultPresentationOptions(significantDigits: 5));
            Assert.False(model.CanUndo);
            SectionInstallation? accepted = null;
            model.CloseRequested += result => accepted = Assert.IsType<SegmentBending.InstalledGeometry>(result!.Bending).Installation;
            Assert.True(await model.ConfirmAsync());
            Assert.Equal(original, accepted);
        }
    }

    [Fact]
    public async Task AnotherFormGetsItsStandardOrientationAndTheOpenedFormKeepsItsExactInstallation()
    {
        var exact = SectionInstallation.FromParts(1, .123456789012345);
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(exact)), otherSections: []);
        model.SelectForm(SectionEditorType.Circle);
        Type(model.Parameters.Single(p => p.Key == "d"), "60");
        Assert.Equal(SectionInstallation.Zero, model.PreviewInstallation);
        model.SelectForm(SectionEditorType.Rectangle);
        Assert.Equal(exact, model.PreviewInstallation);
        Assert.False(model.HasCompatibilityMessage);
        model.SelectForm(SectionEditorType.Circle);
        SectionDefinitionResult? result = null;
        model.CloseRequested += value => result = value;
        Assert.True(await model.ConfirmAsync());
        Assert.Equal(SectionInstallation.Zero, Assert.IsType<SegmentBending.InstalledGeometry>(result!.Bending).Installation);
    }

    [Fact]
    public async Task DimensionHistoryKeepsTheExactInstallationOfTheOpenedSection()
    {
        var exact = SectionInstallation.FromParts(1, .123456789012345);
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(exact)), otherSections: []);
        Type(model.Parameters.Single(p => p.Key == "h"), "90");
        Assert.Equal(exact, model.PreviewInstallation);
        Assert.True(model.Undo());
        Assert.Equal(exact, model.PreviewInstallation);
        Assert.False(model.CanUndo);
        Assert.True(model.Redo());
        SectionDefinitionResult? result = null;
        model.CloseRequested += value => result = value;
        Assert.True(await model.ConfirmAsync());
        Assert.Equal(exact, Assert.IsType<SegmentBending.InstalledGeometry>(result!.Bending).Installation);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NewProfileStartsOnItsOwnAxesAndUndoRestoresThePreviousInstallation(bool manual)
    {
        var before = SectionInstallation.Zero.AddQuarterTurns(3);
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(before)),
            otherSections: manual ? [ManualDescription] : []);
        model.SelectForm(SectionEditorType.Angle);
        var expected = manual ? SectionInstallation.FromPlanarAxis(Angle, SectionAxisDesignation.U) : SectionInstallation.Zero;
        foreach (var input in model.Parameters)
        {
            input.PendingText = input.Key switch { "b" => "100", "h" => "60", "t" => "8", "r" => "10", _ => throw new InvalidOperationException() };
            if (input == model.Parameters.Last())
            {
                Assert.Equal(expected, model.PreviewInstallation);
                // A new profile starts at 0°; where that is not possible, the editor says so.
                Assert.Equal(manual ? Announced(Strings.OrientationAdjusted, 0, expected.Radians) : null, model.CompatibilityMessage);
                Assert.False(model.IsCompatibilityBlocking);
            }
            Assert.True(input.Commit());
        }
        Assert.Equal(expected, model.PreviewInstallation);
        Assert.True(model.CanConfirm);
        while (model.Type == SectionEditorType.Angle) Assert.True(model.Undo());
        Assert.Equal(before, model.PreviewInstallation);
        while (model.CanRedo) Assert.True(model.Redo());
        Assert.Equal(expected, model.PreviewInstallation);
        model.SelectForm(SectionEditorType.Rectangle);
        Assert.Equal(before, model.PreviewInstallation);
        model.SelectForm(SectionEditorType.Angle);
        Assert.Equal(expected, model.PreviewInstallation);
    }

    [Fact]
    public void ContinuousCompatibilityUsesTheAuthoritativeCriterion()
    {
        var square = new SectionDefinitionViewModel(initialState: new(Square, Turned(.3)), otherSections: [ManualDescription]);
        Assert.False(InstallationSelection.RequiresDiscrete(true, Square));
        Assert.Equal(Turned(.3).Installation, square.PreviewInstallation);
        Assert.True(square.CanConfirm);
        var rectangle = new SectionDefinitionViewModel(initialState: new(Rectangle, Turned(.3)), otherSections: [ManualDescription]);
        Assert.True(InstallationSelection.RequiresDiscrete(true, Rectangle));
        Assert.Equal(SectionInstallation.Zero, rectangle.PreviewInstallation);
        Assert.True(rectangle.CanConfirm);
        var nearSquare = new RectangleSectionGeometry(M(.05), M(Math.BitIncrement(.05)));
        var tensor = InstalledSectionTensor.For(nearSquare, SectionInstallation.Zero);
        Assert.NotEqual(tensor.I1, tensor.I2);
        Assert.True(InstalledSectionTensor.IsRoundoffCoupling(tensor.I1.MetersToTheFourth, tensor.I2.MetersToTheFourth, 1, 1));
        var near = new SectionDefinitionViewModel(initialState: new(nearSquare, Turned(.3)), otherSections: [ManualDescription]);
        Assert.False(InstallationSelection.RequiresDiscrete(true, nearSquare));
        Assert.Equal(Turned(.3).Installation, near.PreviewInstallation);
    }

    [Fact]
    public void ACompatibleInstallationIsKeptAndAnIncompatibleOneIsReplacedWithANotice()
    {
        var existing = SectionInstallation.FromParts(0, double.Epsilon);
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(existing)), otherSections: [ManualDescription]);
        Assert.Equal(existing, model.PreviewInstallation);
        Assert.False(model.HasCompatibilityMessage);
        Assert.True(model.CanConfirm);

        var angle = SectionInstallation.FromRadians(.3);
        var square = new SectionDefinitionViewModel(initialState: new(Square, new SegmentBending.InstalledGeometry(angle)), otherSections: [ManualDescription]);
        Type(square.Parameters.Single(p => p.Key == "h"), "80");
        Assert.Equal(SectionInstallation.Zero, square.PreviewInstallation);
        Assert.Equal(Announced(Strings.OrientationAdjusted, .3, 0), square.CompatibilityMessage);
        Assert.False(square.IsCompatibilityBlocking);
        Assert.True(square.CanConfirm);
        // Back at the stored shape the stored angle applies again.
        Assert.True(square.Undo());
        Assert.Equal(angle, square.PreviewInstallation);
        Assert.False(square.HasCompatibilityMessage);
    }

    private static string Announced(string format, double from, double to) => string.Format(CultureInfo.CurrentCulture, format,
        QuantityFormatter.FormatInstallationAngle(from, ResultPresentationOptions.Default), QuantityFormatter.FormatInstallationAngle(to, ResultPresentationOptions.Default));

    /// <summary>docs/DESKTOP.md#contour-sections: every way to give a segment a section tells about an installation it had to change.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANewCoupledSectionAnnouncesItsInstallationInEveryChoiceAndOnTheCard(bool contour)
    {
        IGeometricSectionDefinition profile = contour ? new ContourSectionDefinition(Angle.Geometry) : Angle;
        var files = new Files();
        var main = new MainWindowViewModel(files: files, services: TestServices.Create(sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        Assert.Null(await main.SaveSectionAsync(new("Profile", profile)));
        main.NewCommand.Execute(null);
        main.Setup.SelectedSection = Manual();
        main.Setup.AddSegmentCommand.Execute(null);
        main.Setup.SelectedSegmentIndex = 1;
        var setup = main.Setup;
        double angle = setup.SectionPlacement(profile).Adjustment!.To.Radians;
        Assert.NotEqual(0, angle);

        main.OpenLibrary(true, forSelection: true);
        var list = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        list.Selected = list.Entries.Single(e => e.Entry.Name == "Profile");
        Assert.Equal(Announced(Strings.OrientationAdjusted, 0, angle), list.Message);
        main.CloseLibrary();

        setup.ShowSections(true);
        var editor = setup.Definition!;
        Assert.True(editor.LoadTemplate(profile, "Profile"));
        Assert.Equal(Announced(Strings.OrientationAdjusted, 0, angle), editor.CompatibilityMessage);
        Assert.False(editor.IsCompatibilityBlocking);
        Assert.True(await editor.ConfirmAsync());

        var card = setup.SelectedCard;
        string notice = Announced(Strings.OrientationWasAdjusted, 0, angle) + " " + Strings.DiscreteAnglesOnly;
        Assert.Equal(angle, card.Installation.Radians);
        Assert.Equal(notice, card.InstallationInfo);
        // Chosen again, the section fits as it is. Turned by the user, the change is no longer the present state.
        Assert.Null(setup.SectionPlacement(profile).Adjustment);
        card.ApplyAngle(card.Choices.First(c => c.Installation != card.Installation).Installation);
        Assert.Equal(Strings.DiscreteAnglesOnly, card.InstallationInfo);

        // The direct choice says the same as the way through the editor.
        setup.SelectedSection = Rectangle;
        Assert.Equal(Strings.DiscreteAnglesOnly, card.InstallationInfo);
        Assert.True(setup.PickSection(profile, "Profile"));
        Assert.Equal(notice, card.InstallationInfo);
    }

    [Fact]
    public void AnInstallationThatFitsOrReadsTheSameIsNotAnnounced()
    {
        var alone = NewProject().Setup;
        Assert.Null(alone.SectionPlacement(Angle).Adjustment);
        Assert.Null(TwoSegments(Manual()).Setup.SectionPlacement(Rectangle).Adjustment);
        var tiny = InstallationAdjustment.Of(SectionInstallation.FromRadians(.5), SectionInstallation.FromRadians(.5 + 1e-9))!;
        Assert.Null(tiny.Text(Strings.OrientationWasAdjusted, ResultPresentationOptions.Default));
        Assert.Null(InstallationAdjustment.Of(SectionInstallation.QuarterTurn, SectionInstallation.QuarterTurn));
    }

    [Fact]
    public async Task NextToAManualSectionOnlyDecoupledOrientationsReachTheProject()
    {
        var main = TwoSegments(Manual());
        main.Setup.ShowSections();
        var definition = main.Setup.Definition!;
        definition.SelectForm(SectionEditorType.Rectangle);
        Type(definition.Parameters.Single(p => p.Key == "b"), "40");
        Type(definition.Parameters.Single(p => p.Key == "h"), "80");
        Assert.True(definition.CanConfirm);
        Assert.Equal(SectionInstallation.Zero, definition.PreviewInstallation);
        Assert.Null(main.Setup.Draft.FurtherSegments![0].Section);
        Assert.True(await definition.ConfirmAsync());

        var card = main.Setup.SelectedCard;
        Assert.True(card.DiscreteInstallation);
        card.ApplyAngle(Turned(Math.PI / 6).Installation);
        Assert.Equal(SectionInstallation.Zero, Assert.IsType<SegmentBending.InstalledGeometry>(main.Setup.Bending).Installation);
        card.Slide(90, 300);
        var turned = Assert.IsType<SegmentBending.InstalledGeometry>(main.Setup.Bending);
        Assert.Equal(BitConverter.DoubleToInt64Bits(Quarter), BitConverter.DoubleToInt64Bits(turned.Installation.Radians));
    }

    [Fact]
    public async Task ACompatibleAngleStaysBitForBitThroughTheDialog()
    {
        var main = TwoSegments(Manual());
        main.Setup.SelectedSection = Square;
        var angle = Turned(.12345678901234567);
        main.Setup.Bending = angle;
        main.Setup.ShowSections();
        Assert.True(await main.Setup.Definition!.ConfirmAsync());
        Assert.Equal(angle, main.Setup.Bending);
    }

    [Fact]
    public async Task ACoupledSectionBlocksManualValuesOnlyInTheOtherSegments()
    {
        var main = TwoSegments(Rectangle);
        main.Setup.SelectedSegmentIndex = 0;
        var coupled = Turned(.3);
        main.Setup.Bending = coupled;
        main.Setup.SelectedSegmentIndex = 1;
        main.Setup.ShowSections();
        var definition = main.Setup.Definition!;
        Assert.False(definition.CanChooseManual);
        Assert.True(definition.IsManualBlocked);
        definition.SelectForm(SectionEditorType.Manual);
        Assert.False(definition.HasDefinition);
        definition.CancelCommand.Execute(null);
        Assert.Throws<ArgumentException>(() => main.Setup.SelectedSection = Manual());
        var previous = main.Setup.SelectedSection;
        Assert.NotNull(main.Setup.SectionRejection(Manual()));
        Assert.False(main.Setup.PickSection(new("Manual", Manual())));
        Assert.Same(previous, main.Setup.SelectedSection);

        // Replacing the coupled section itself is not restricted by it.
        main.Setup.SelectedSegmentIndex = 0;
        main.Setup.ShowSections();
        definition = main.Setup.Definition!;
        Assert.True(definition.CanChooseManual);
        definition.CancelCommand.Execute(null);
        // With the coupled segment removed, the restriction is gone.
        main.Setup.AddSegmentCommand.Execute(null);
        main.Setup.RemoveSegment(main.Setup.Cards[0].Id);
        main.Setup.SelectedSection = Manual();
        main.Setup.ShowSections();
        Assert.True(await main.Setup.Definition!.ConfirmAsync());
        Assert.IsType<ManualSectionDefinition>(main.Setup.SelectedSection);
    }

    [Fact]
    public void ReplacingTheSoleManualSectionAllowsACoupledOne()
    {
        var main = TwoSegments(Manual());
        main.Setup.SelectedSection = Rectangle;
        Assert.Throws<ArgumentException>(() => main.Setup.Bending = Turned(.3));
        main.Setup.SelectedSegmentIndex = 0;
        main.Setup.SelectedSection = Circle;
        main.Setup.SelectedSegmentIndex = 1;
        main.Setup.Bending = Turned(.3);
        Assert.Equal(Turned(.3), main.Setup.Bending);
    }

    [Fact]
    public void MigrationPreservesManualDefinitionsAndStartsWithCleanHistory()
    {
        var document = new EditorDocument([Piece(Manual(), Y)], [new EditorSupport(Guid.NewGuid(), M(0), SupportType.Fixed, "A")]);
        var migrated = ProjectFileCodec.MigrateToCurrent(new(document, new EditorPresentationState())).Document;
        var editor = new EditorViewModel(migrated, () => { });
        Assert.Equal(BeamMechanics.GlobalBending, editor.Document.Mechanics);
        Assert.Equal(document.Segments[0].Bending, editor.Document.Segments[0].Bending);
        Assert.Equal(document.Segments[0].Section.GetAxis(SectionAxisDesignation.Y), editor.Document.Segments[0].Section.GetAxis(SectionAxisDesignation.Y));
        Assert.Empty(editor.Session.UndoHistory);
        // A manual axis bends purely vertically: the lateral fields are proven zero and no plane is offered.
        Assert.False(editor.CanSwitchPlane);
        Assert.False(editor.ShowGlobalAxesNote);
    }

    [Fact]
    public void ARotationalSpringKeepsTheMigratedModelStable()
    {
        var document = new EditorDocument([Piece(Rectangle, Y)],
        [
            new EditorSupport(Guid.NewGuid(), M(0), SupportType.Pinned, "A"),
            new EditorSupport(Guid.NewGuid(), M(1), SupportType.Spring, "B",
                new(null, RotationalStiffness.FromNewtonMetersPerRadian(1000)))
        ]);
        Assert.True(new EditorViewModel(document, () => { }).Presentation.IsSuccess);
        var reopened = ProjectFileCodec.Deserialize(ProjectFileCodec.Serialize(new(document, new EditorPresentationState())));
        Assert.True(new EditorViewModel(reopened.Document, () => { }).Presentation.IsSuccess);
        Assert.Equal(BeamMechanics.GlobalBending, reopened.Document.Mechanics);
    }

    // A section that names only a y axis, on the geometry of an unequal angle: its stored axis converts to a coupled
    // installation, which product geometry does not do.
    private sealed class TiltedGeometry : IGeometricSectionDefinition
    {
        public Area Area => Rectangle.Area;
        public IReadOnlyList<SectionAxisProperties> Axes => [Rectangle.GetAxis(SectionAxisDesignation.Y)];
        public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => Rectangle.GetAxis(axisDesignation);
        public SectionGeometry Geometry => Angle.Geometry;
        public SectionGeometryProperties GeometryProperties => Angle.GeometryProperties;
    }

    [Fact]
    public void MigrationRefusesGeometryThatCannotPreserveTheSelectedAxis()
    {
        var tilted = new TiltedGeometry();
        var document = new EditorDocument([Piece(Manual(), Y), new EditorSegment(Steel, tilted, Y, "Tilted") { Length = M(1) }]);
        Assert.Throws<ProjectFormatException>(() =>
            ProjectFileCodec.MigrateToCurrent(new(document, new EditorPresentationState())));
    }

    // ---- Results of a regular project ------------------------------------------------------------------------------

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void ManualCompatibleProjectsProveVerticalBendingAndOfferNoPlanesWithoutSolvingOrDirtying(bool mixed, bool loaded)
    {
        int calls = 0;
        var initial = mixed ? Mixed() : Global(Piece(Manual(), Y));
        var document = initial.WithLoads(loaded
            ? [EditorPointLoad.Create(Guid.NewGuid(), initial.Length, PointLoadKind.Force, -1000, "F1")] : []);
        var editor = new EditorViewModel(document, () => { }, beam => { calls++; return BeamAnalysis.Analyze(beam, allowInstalledGeometry: true); });
        Assert.False(editor.CanSwitchPlane);
        Assert.False(editor.ShowGlobalAxesNote);
        Assert.Equal(ResultPlane.Xz, editor.ResultPlane);
        bool dirty = editor.Session.IsDirty;
        var rows = editor.Overview.SegmentAssessments;
        Assert.Equal(document.Segments.Count, rows.Count);
        Assert.All(rows, row => Assert.Equal(mixed, row.HasHeading));
        Assert.Equal(mixed && loaded ? 1 : 0, rows.Count(row => row.IsGoverning));
        if (!loaded)
            Assert.All(rows, row => Assert.Equal("∞", row.SafetyFactor));
        foreach (var plane in new[] { ResultPlane.Xy, ResultPlane.Resultant })
        {
            editor.ResultPlane = plane;
            Assert.Equal(ResultPlane.Xz, editor.ResultPlane);
            Assert.Same(rows, editor.Overview.SegmentAssessments);
        }
        Assert.Equal(1, calls);
        Assert.Equal(dirty, editor.Session.IsDirty);
        Assert.Empty(editor.Session.UndoHistory);
        var result = editor.Presentation.Result!;
        Assert.All(result.Solution.Nodes, node => Assert.Equal(0d, node.DisplacementY!.Value.Meters));
        Assert.True(result.Engineering.IsDisplacementYZeroProven);
        Assert.True(result.Engineering.IsShearYZeroProven);
        Assert.True(result.Engineering.IsMomentZZeroProven);
        Assert.Equal(!loaded, result.Engineering.IsShearZZeroProven);
        Assert.Equal(!loaded, result.Engineering.IsMomentYZeroProven);
    }
}
