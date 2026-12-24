using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Engineering;
using SpanDraft.Import;
using SpanDraft.Solver;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/CAD_IMPORT.md#handing-the-section-to-the-core: the section properties follow from the imported geometry alone.
/// Neither the import deviation nor the way the geometry came about has a mechanical effect.
/// </summary>
public sealed class CadSectionMeasurementTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly RawVector Up = new(0, 0, 1);

    [Fact]
    public void ASlightlyTurnedRectangleStaysCoupledWhateverItsImportDeviation()
    {
        // 60 x 40 mm, drawn at 0.2 degrees: below any drafting accuracy, but a real product moment.
        var doc = new CadPlacementDocument();
        var corners = Corners(60, 40, 0.2 * Math.PI / 180);
        for (int i = 0; i < 4; i++)
            doc.Add(doc.Model, Line(corners[i].X, corners[i].Y, corners[(i + 1) % 4].X, corners[(i + 1) % 4].Y));

        var coarse = Import(doc, 0.01e-3);
        var fine = Import(doc, 0.000000075e-3);
        Assert.NotEqual(coarse.Summary.ContourToleranceMeters, fine.Summary.ContourToleranceMeters);
        Assert.Equal(coarse.Points.ToArray(), fine.Points.ToArray());
        // A bound far above the product moment's own cause must not matter either.
        var vague = coarse with { Summary = coarse.Summary with { TotalBoundMeters = 1e-3, ConversionBoundMeters = 1e-3 } };

        double turned = 0.2 * Math.PI / 180;
        double product = (Math.Pow(.06, 3) * .04 - .06 * Math.Pow(.04, 3)) / 12 * Math.Sin(2 * turned) / 2;
        foreach (var snapshot in new[] { coarse, fine, vague })
        {
            var section = CadSectionMeasurement.ValidateAndMeasure(snapshot);
            Assert.Equal([SectionAxisDesignation.U, SectionAxisDesignation.V], section.Axes.Select(axis => axis.AxisDesignation));
            Assert.Equal(product, section.GeometryProperties.Iyz.MetersToTheFourth, product * 1e-9);
            var (vertical, lateral) = CantileverEnd(section);
            Assert.True(Math.Abs(lateral) > 1e-3 * Math.Abs(vertical), "The coupled deflection component is missing.");
            Assert.Equal(CantileverEnd(CadSectionMeasurement.ValidateAndMeasure(coarse)), (vertical, lateral));
        }
    }

    [Theory]
    [InlineData(2e-7)]
    [InlineData(-4e-7)]
    [InlineData(5)]
    public void ARectangleDrawnAndInstalledBackToUprightIsTheUprightRectangle(double degrees)
    {
        // The same position as an upright drawing at 0 degrees. A neglected residue of the drawing must not return as a
        // coupling when the installation turns it back.
        static ContourSectionDefinition Rectangle(double angle)
        {
            var doc = new CadPlacementDocument();
            var corners = Corners(60, 40, angle);
            for (int i = 0; i < 4; i++)
                doc.Add(doc.Model, Line(corners[i].X, corners[i].Y, corners[(i + 1) % 4].X, corners[(i + 1) % 4].Y));
            return CadSectionMeasurement.ValidateAndMeasure(Import(doc, 1e-5));
        }
        double angle = degrees * Math.PI / 180;
        var turned = Rectangle(angle);
        var back = SectionInstallation.FromRadians(-angle);
        Assert.True(InstalledSectionTensor.For(turned, back).IsDecoupled);
        Assert.Equal(Math.Abs(degrees) < 1, InstalledSectionTensor.For(turned, SectionInstallation.Zero).IsDecoupled);
        var manual = new ManualSectionDefinition(Area.FromSquareMeters(.003), new ManualSectionAxis(SectionAxisDesignation.Y,
            SecondMomentOfArea.FromMetersToTheFourth(4e-7), SectionModulus.FromCubicMeters(1e-5)));
        Assert.True(BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, [new(manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y)),
            new(turned, new SegmentBending.InstalledGeometry(back))]).IsValid);
        var (vertical, lateral) = CantileverEnd(turned, back);
        Assert.Equal(0, lateral);
        double upright = CantileverEnd(Rectangle(0)).Vertical;
        Assert.Equal(upright, vertical, -upright * 1e-13);
    }

    [Fact]
    public void AnImportedSectionEqualsTheSameSectionFromAnyOtherSource()
    {
        // A 60 x 40 mm plate with an eccentric hole: imported, given directly and, without the hole, parametric.
        var doc = new CadPlacementDocument();
        var corners = Corners(60, 40, 0);
        for (int i = 0; i < 4; i++)
            doc.Add(doc.Model, Line(corners[i].X, corners[i].Y, corners[(i + 1) % 4].X, corners[(i + 1) % 4].Y));
        var plain = CadSectionMeasurement.ValidateAndMeasure(Import(doc, 1e-5));
        var parametric = new RectangleSectionGeometry(Length.FromMillimeters(60), Length.FromMillimeters(40));
        SameProperties(parametric.GeometryProperties, plain.GeometryProperties);
        Assert.Equal(CantileverEnd(parametric).Vertical, CantileverEnd(plain).Vertical, 1e-15);
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], plain.Axes.Select(axis => axis.AxisDesignation));
        UncoupledUpToRoundoff(plain);

        doc.Add(doc.Model, new RawCircle(new(20, 15, 0), 5, Up, 0));
        var imported = CadSectionMeasurement.ValidateAndMeasure(Import(doc, 1e-5));
        var direct = new ContourSectionDefinition(new SectionGeometry(Rectangle(.06, .04), [Circle(.005, .02, .015, fullTurn: true)]));
        SameProperties(direct.GeometryProperties, imported.GeometryProperties);
    }

    [Fact]
    public void ArcsAreRepresentedByTheirStartPointWithinTheCertifiedConversionBound()
    {
        // A half disc whose stored radius is not the distance of its computed ends in binary64.
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawArc(new(10.1, 20.3, 0), 7.7, new(0.1, RawAngleUnit.Radians), new(2.9, RawAngleUnit.Radians), Up, 0));
        var placed = CadImportSession.Create(doc.Build(), Token).Placement;
        var arc = Assert.IsType<PlacedConic>(Assert.Single(placed.Curves));
        var (start, end) = (arc.Start!.Value, arc.End!.Value);
        doc.Add(doc.Model, Line(end.X, end.Y, start.X, start.Y));
        var snapshot = Import(doc, 1e-5);

        var source = Assert.Single(snapshot.Outer.Segments, segment => segment.Arc is not null).Arc!.Value;
        var section = CadSectionMeasurement.ValidateAndMeasure(snapshot);
        var represented = Assert.IsType<SectionArc>(Assert.Single(section.Geometry.OuterContour.Segments, segment => segment is SectionArc));
        Assert.InRange(Math.Abs(represented.Radius.Meters - source.Radius), 0, snapshot.Summary.ConversionBoundMeters);
        double sweep = 2.8, area = 7.7 * 7.7 * (sweep - Math.Sin(sweep)) / 2;
        Assert.Equal(area, section.Area.SquareMillimeters, area * 1e-12);

        // Negative control: a radius outside the bound is not replaced silently.
        var foreign = snapshot with
        {
            Outer = new([.. snapshot.Outer.Segments.Select(segment => segment.Arc is { } value
                ? segment with { Arc = value with { Radius = value.Radius * (1 + 1e-6) } } : segment)]),
        };
        Assert.Throws<InvalidOperationException>(() => CadSectionMeasurement.ValidateAndMeasure(foreign));
    }

    private static PlacedPoint[] Corners(double width, double height, double angle)
    {
        var (sine, cosine) = Math.SinCos(angle);
        return [.. new[] { (0d, 0d), (width, 0d), (width, height), (0d, height) }
            .Select(p => new PlacedPoint(p.Item1 * cosine - p.Item2 * sine, p.Item1 * sine + p.Item2 * cosine, 0))];
    }

    private static CadSectionSnapshot Import(CadPlacementDocument doc, double tolerance)
    {
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(tolerance), Token);
        var result = CadSectionImport.Derive(session, new(doc.Model) { Scale = new(doc.Model, .001) }, Token);
        Assert.True(result.Status == CadSectionImportStatus.Verified, string.Join(", ", result.Findings));
        return result.Snapshot!;
    }

    private static (double Vertical, double Lateral) CantileverEnd(IGeometricSectionDefinition section,
        SectionInstallation installation = default)
    {
        var steel = new Material("Steel", Pressure.FromPascals(210e9), Pressure.FromMegapascals(235), MaterialStrengthType.Re);
        var length = Length.FromMeters(1.5);
        var solution = new EulerBernoulliBeamSolver().Solve(new BeamModel(length,
            [new(Length.FromMeters(0), length, steel, section, new SegmentBending.InstalledGeometry(installation))],
            [new Support(Length.FromMeters(0), SupportType.Fixed)], [new PointForce(length, Core.Units.Force.FromNewtons(-1000))]));
        var tip = solution.Nodes[^1];
        return (tip.DisplacementZ!.Value.Meters, tip.DisplacementY?.Meters ?? 0);
    }
}
