using System.Collections.Immutable;
using System.Text;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// Axis selection of contours with a recorded source deviation: coupling that the deviation can explain does not
/// select principal axes, while every resolvable coupling still does.
/// </summary>
public sealed class ContourAxisDeviationTests
{
    // About 3e-11 mm of rounding residue, as in exported CAD coordinates.
    private const double Residue = 3e-11;

    private static SectionContour Polygon(params (double Y, double Z)[] points) =>
        new(points.Select((p, i) => (SectionSegment)new SectionLine(SectionPoint.FromMillimeters(p.Y, p.Z),
            SectionPoint.FromMillimeters(points[(i + 1) % points.Length].Y, points[(i + 1) % points.Length].Z))));

    private static SectionGeometry NoisySquareTube() => new(
        Polygon((0, 0), (80, 0), (80, 80 + Residue), (0, 80)),
        [Polygon((10, 10), (10, 70), (70 + Residue, 70), (70, 10))]);

    // The source resolution the CAD measurement records for a section of the given extent in millimetres.
    private static Length Resolution(double extentMillimeters) =>
        Length.FromMeters(CadSectionMeasurement.SourceCoordinateResolution * extentMillimeters / 1000);

    private static SectionAxisDesignation[] Axes(ContourSectionDefinition section) =>
        section.Axes.Select(axis => axis.AxisDesignation).ToArray();

    [Fact]
    public void RoundingResidueOfASymmetricSectionOffersCoordinateAxesOnlyWithARecordedDeviation()
    {
        var exact = new ContourSectionDefinition(NoisySquareTube());
        // Without a recorded deviation the kernel's roundoff rule still sees the residue as coupling.
        Assert.Equal([SectionAxisDesignation.U, SectionAxisDesignation.V], Axes(exact));
        Assert.NotEqual(0, exact.GeometryProperties.PrincipalAxisAngleRadians);

        var imported = new ContourSectionDefinition(NoisySquareTube(), Length.FromMillimeters(.01), Resolution(80));
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], Axes(imported));
        var properties = imported.GeometryProperties;
        Assert.Equal(properties.Iy, imported.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea);
        Assert.Equal(properties.Iz, imported.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea);
        Assert.Equal(Resolution(80), imported.ImportDeviation);

        // Exact quarter turns and reflections keep the recorded deviation and its axis selection.
        var turned = imported.Rotated(90);
        Assert.Equal(imported.ImportDeviation, turned.ImportDeviation);
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], Axes(turned));
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], Axes(imported.MirroredAboutY()));
    }

    public static TheoryData<string, double> ResolvableCoupling() => new()
    {
        // Name and the deviation in millimetres: the source resolution and the certificate of the 8080 profile.
        { "rectangle turned 0.05°", 7.5e-8 },
        { "channel with 0.001 mm flange difference", 7.5e-8 },
        { "equal angle", 7.5e-8 },
        { "equal angle", 2.4e-3 },
        { "Z section", 2.4e-3 },
        { "channel with 1 mm flange difference", 2.4e-3 },
    };

    [Theory]
    [MemberData(nameof(ResolvableCoupling))]
    public void CouplingBeyondTheRecordedDeviationKeepsPrincipalAxes(string name, double deviationMillimeters)
    {
        var section = Profile(name, Length.FromMillimeters(deviationMillimeters));
        Assert.Equal([SectionAxisDesignation.U, SectionAxisDesignation.V], Axes(section));
        // Negative control: the same geometry without the stored coupling offers coordinate axes.
        Assert.Equal(Axes(Profile(name, null)), Axes(section));
    }

    [Fact]
    public void CouplingWithinTheRecordedDeviationCountsAsZero()
    {
        // A 0.2° turn couples a 60 × 40 mm rectangle by about 0.3 %. A certified deviation of 0.01 mm can explain
        // that, a deviation at the source resolution cannot.
        var coarse = Profile("rectangle turned 0.2°", Length.FromMillimeters(.01));
        var fine = Profile("rectangle turned 0.2°", Length.FromMillimeters(7.5e-8));
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], Axes(coarse));
        Assert.Equal([SectionAxisDesignation.U, SectionAxisDesignation.V], Axes(fine));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ContourSectionDefinition(NoisySquareTube(), null, Length.FromMeters(-1e-9)));
    }

    private static ContourSectionDefinition Profile(string name, Length? deviation)
    {
        var tolerance = Length.FromMillimeters(.01);
        ContourSectionDefinition Make(SectionContour outer) => new(new SectionGeometry(outer, []), tolerance, deviation);
        var rectangle = Polygon((0, 0), (60, 0), (60, 40), (0, 40));
        return name switch
        {
            "rectangle turned 0.05°" => Make(rectangle).Rotated(.05),
            "rectangle turned 0.2°" => Make(rectangle).Rotated(.2),
            "channel with 0.001 mm flange difference" => Make(Channel(40.001)),
            "channel with 1 mm flange difference" => Make(Channel(41)),
            "equal angle" => Make(Polygon((0, 0), (50, 0), (50, 5), (5, 5), (5, 50), (0, 50))),
            "Z section" => Make(Polygon((0, 0), (40, 0), (40, 5), (5, 5), (5, 80), (-35, 80), (-35, 75), (0, 75))),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };

        static SectionContour Channel(double lowerFlange) =>
            Polygon((0, 0), (lowerFlange, 0), (lowerFlange, 5), (5, 5), (5, 75), (40, 75), (40, 80), (0, 80));
    }

    [Fact]
    public void ImportedRoundingResidueYieldsCoordinateAxesAndThePersistedDeviationRoundTrips()
    {
        // Closed polylines of a square tube with exported rounding residue, as a CAD text file stores them.
        const string header = "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|9|$INSUNITS|70|4|0|ENDSEC|0|SECTION|2|ENTITIES|";
        static string Loop(string handle, params (string X, string Y)[] points) =>
            $"0|LWPOLYLINE|5|{handle}|100|AcDbEntity|8|0|100|AcDbPolyline|90|{points.Length}|70|1|" +
            string.Concat(points.Select(p => $"10|{p.X}|20|{p.Y}|"));
        var text = header + Loop("100", ("-7.8000000000286", "0"), ("72.2", "0"), ("72.2", "80.0000000000291"), ("-7.8", "80")) +
            Loop("101", ("2.2", "10"), ("62.2000000000143", "10"), ("62.2", "70"), ("2.2", "70")) + "0|ENDSEC|0|EOF|";
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(text.Replace('|', '\n')));
        var drawing = CadReaders.CreateDefault().Read(stream, CadFormat.Dxf, TestContext.Current.CancellationToken);
        var session = CadImportSession.Create(drawing.Document!, TestContext.Current.CancellationToken)
            .WithParameters(new CadImportParameters(1e-5));
        var decisions = new CadImportDecisions
        {
            SelectedElements = session.Placement.Entities.Select(e => e.Id).ToImmutableHashSet(), Revision = session.Revision,
        };
        var measured = CadSectionMeasurement.ImportAutomatic(session, decisions,
            new CadDrawingScale(CadDrawingUnit.Millimeter, 1, 1), new CadPreparationTolerances(1e-7, 1e-7),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(measured.Section is not null, $"{measured.Status}: {string.Join(", ", measured.Geometry.Findings)} {measured.CoreRefusal}");
        var section = Assert.IsType<ContourSectionDefinition>(measured.Section);
        Assert.Equal(CadSectionMeasurement.Deviation(measured.Geometry.Snapshot!), section.ImportDeviation!.Value.Meters);
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], Axes(section));

        var bytes = SectionLibraryCodec.Serialize(new UserSectionLibrary([new("Tube", section)]));
        Assert.Contains("\"importDeviation\"", Encoding.UTF8.GetString(bytes));
        var restored = Assert.IsType<ContourSectionDefinition>(Assert.Single(SectionLibraryCodec.Deserialize(bytes).All).Section);
        Assert.Equal(section.ImportDeviation, restored.ImportDeviation);
        Assert.Equal(Axes(section), Axes(restored));
    }
}
