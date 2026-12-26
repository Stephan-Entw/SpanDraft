using System.Collections.Immutable;
using System.Globalization;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using SpanDraft.Engineering;
using SpanDraft.Import;
using SpanDraft.Solver;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// docs/CAD_IMPORT.md#simplifying-divided-contours: fewer elements within a proved distance, and the same section for
/// everything that is calculated from it. Coordinates are millimetres.
/// </summary>
public sealed class CadContourSimplificationTests
{
    private const double Tolerance = 1e-5;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, int, int> Shapes => new()
    {
        { "tube", 768, 257 }, { "round tube", 1024, 2 }, { "ellipses", 1024, 144 }, { "uneven ellipses", 860, 252 },
        { "rectangular tube", 488, 16 }, { "square tube", 488, 16 }, { "angle", 126, 9 },
        { "dome", 256, 38 }, { "long lines in fillets", 248, 8 },
    };

    private static (double X, double Y)[][] Shape(string name) => name switch
    {
        // The inner circle is too coarse for the limit and stays as it is drawn.
        "tube" => [Ellipse(40, 40, 512), Ellipse(39.5, 39.5, 256)],
        "round tube" => [Ellipse(40, 40, 512), Ellipse(37, 37, 512)],
        "ellipses" => [Ellipse(40, 20, 512), Ellipse(39.5, 19.5, 512)],
        "uneven ellipses" => [Ellipse(40, 20, 500), Ellipse(39.5, 19.5, 360)],
        "rectangular tube" => [Rounded(60, 40, 6, 60), Rounded(54, 34, 3, 60)],
        "square tube" => [Rounded(60, 60, 6, 60), Rounded(54, 54, 3, 60)],
        "angle" => [Angle(80, 60, 6, 5, 2.5, 40)],
        // An odd number of lines: the middle of the curve lies on a line, not at a point.
        "dome" => [[.. Enumerable.Range(0, 256).Select(i => (40 * Math.Cos(Math.PI * i / 255), 20 * Math.Sin(Math.PI * i / 255)))]],
        // Some lines of the fillets are 2.5 times as long as the others and lie farthest inside of the arc.
        "long lines in fillets" => [Rounded(60, 40, 2, 61, i => i % 10 == 5 ? 2.5 : 1)],
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory, MemberData(nameof(Shapes))]
    public void ADividedContourKeepsItsSectionInEveryLayout(string name, int before, int after)
    {
        var rings = Shape(name);
        double turn = 17.3 * Math.PI / 180;
        var layouts = new (string Name, Func<(double X, double Y)[], (double X, double Y)[]> Apply)[]
        {
            ("as drawn", ring => ring),
            ("other start", ring => [.. ring[37..], .. ring[..37]]),
            ("reversed", ring => [.. ring.Reverse()]),
            ("mirrored", ring => [.. ring.Select(p => (-p.X, p.Y))]),
            ("turned", ring => [.. ring.Select(p => (p.X * Math.Cos(turn) - p.Y * Math.Sin(turn), p.X * Math.Sin(turn) + p.Y * Math.Cos(turn)))]),
            ("upright", ring => [.. ring.Select(p => (-p.Y, p.X))]),
            ("six decimals", ring => [.. ring.Select(p => (Math.Round(p.X, 6), Math.Round(p.Y, 6)))]),
        };
        foreach (var layout in layouts)
        {
            var source = Snapshot([.. rings.Select(layout.Apply)]);
            var original = CadSectionMeasurement.ValidateAndMeasure(source);
            var result = CadContourSimplification.Create(source, Token);
            Assert.True(result is not null, layout.Name);
            Assert.True((before, after) == (result.ElementsBefore, result.ElementsAfter),
                $"{layout.Name}: {result.ElementsBefore} -> {result.ElementsAfter}");
            var section = CadSectionMeasurement.ValidateAndMeasure(result.Snapshot);
            Assert.Equal(after, Elements(section).Count());
            Assert.True(CadSectionMeasurement.IsEquivalent(original, section), layout.Name);
            Assert.Equal(original.Area.SquareMeters, section.Area.SquareMeters, original.Area.SquareMeters * 1e-7);
            CheckDeviation(original, section, result.BoundMeters);
        }
    }

    [Fact]
    public void WhatIsNoDividedCurveStays()
    {
        // Lines, the corners of a coarse polygon and a fillet whose lines are farther than the limit from any arc.
        Assert.Null(CadContourSimplification.Create(Snapshot(Ellipse(20, 20, 8)), Token));
        Assert.Null(CadContourSimplification.Create(Snapshot([(0, 0), (60, 0), (60, 40), (0, 40)]), Token));
        Assert.Null(CadContourSimplification.Create(Snapshot(Rounded(60, 40, 6, 24)), Token));
    }

    [Fact]
    public void ArcsAndClosedGapsStay()
    {
        var source = Snapshot(Rounded(60, 40, 6, 60));
        var segments = source.Outer.Segments;
        // The first fillet as an arc, and a closed gap in the middle of the second one.
        var arc = new CadMeterSegment(segments[0].Start, segments[59].End, new(new(.024, .014), .006, true, false), null, null);
        var gap = new CadGapId(new(new(new(1)), ImportEndpoint.End), new(new(new(2)), ImportEndpoint.Start));
        ImmutableArray<CadMeterSegment> mixed = [arc, .. segments[60..].Select((segment, i) => i == 30 ? segment with { Gap = gap } : segment)];
        var result = CadContourSimplification.Create(source with { Outer = new(mixed) }, Token)!;
        Assert.Equal(arc.Arc, result.Snapshot.Outer.Segments.Single(segment => segment.Arc?.Center == arc.Arc!.Value.Center).Arc);
        var kept = Assert.Single(result.Snapshot.Outer.Segments, segment => segment.Gap is not null);
        Assert.Equal((source.Points[mixed[31].Start.Value], source.Points[mixed[31].End.Value]),
            (result.Snapshot.Points[kept.Start.Value], result.Snapshot.Points[kept.End.Value]));
        Assert.Equal(result.Snapshot.Points.Length, result.Snapshot.Outer.Segments.Length);
    }

    [Fact]
    public void ASmallNotchInADividedCircleStays()
    {
        // 0.02 mm deep: far below what is visible, but twenty times the limit.
        var ring = Ellipse(40, 40, 512);
        ring[100] = (ring[100].X * (1 - .02 / 40), ring[100].Y * (1 - .02 / 40));
        var result = CadContourSimplification.Create(Snapshot(ring), Token)!;
        Assert.InRange(result.ElementsAfter, 4, 40);
        Assert.Contains(result.Snapshot.Points, p => p == new CadMeterPoint(ring[100].X * 1e-3, ring[100].Y * 1e-3));
        CheckDeviation(CadSectionMeasurement.ValidateAndMeasure(Snapshot(ring)), CadSectionMeasurement.ValidateAndMeasure(result.Snapshot),
            result.BoundMeters);
    }

    [Fact]
    public void TheDeviationNeverExceedsWhatTheImportHasLeft()
    {
        var rings = Shape("rectangular tube");
        var full = CadContourSimplification.Create(Snapshot(rings), Token)!;
        Assert.InRange(full.BoundMeters, 4e-7, CadContourSimplification.MaximumDeviationMeters);
        Assert.Equal(full.BoundMeters, full.Snapshot.Summary.TotalBoundMeters);
        // 0.0003 mm are left: enough for the smaller fillets only.
        var source = Snapshot(rings);
        source = source with { Summary = source.Summary with { TotalBoundMeters = Tolerance - 3e-7 } };
        var part = CadContourSimplification.Create(source, Token)!;
        Assert.InRange(part.BoundMeters, 1e-8, 3e-7);
        Assert.InRange(part.Snapshot.Summary.TotalBoundMeters, Tolerance - 3e-7 + part.BoundMeters, Tolerance);
        Assert.InRange(part.ElementsAfter, full.ElementsAfter + 1, full.ElementsBefore - 1);
        Assert.Null(CadContourSimplification.Create(source with { Summary = source.Summary with { TotalBoundMeters = Tolerance } }, Token));
    }

    [Fact]
    public void ASectionThatWouldBendDifferentlyIsNotEquivalent()
    {
        ContourSectionDefinition Section(params (double X, double Y)[][] rings) => CadSectionMeasurement.ValidateAndMeasure(Snapshot(rings));
        var ellipses = Section(Shape("ellipses"));
        Assert.True(CadSectionMeasurement.IsEquivalent(ellipses, ellipses));
        // A distance of 0.0005 mm at one point: area and moments hold, but the bending directions are coupled.
        var bent = Ellipse(40, 20, 512);
        bent[60] = (bent[60].X + .0005, bent[60].Y + .0005);
        var coupled = Section(bent, Ellipse(39.5, 19.5, 512));
        Assert.Equal(ellipses.Area.SquareMeters, coupled.Area.SquareMeters, ellipses.Area.SquareMeters * 1e-5);
        Assert.False(CadSectionMeasurement.IsEquivalent(ellipses, coupled));
        // The same in a turned position, where both sections are coupled as drawn.
        (double, double)[] Slanted((double X, double Y)[] ring) => [.. ring.Select(p => (p.X * Math.Cos(.3) - p.Y * Math.Sin(.3), p.X * Math.Sin(.3) + p.Y * Math.Cos(.3)))];
        double thirty = Math.PI / 6;
        (double, double)[] Thirty((double X, double Y)[] ring) => [.. ring.Select(p => (p.X * Math.Cos(thirty) - p.Y * Math.Sin(thirty), p.X * Math.Sin(thirty) + p.Y * Math.Cos(thirty)))];
        Assert.True(CadSectionMeasurement.IsEquivalent(Section(Thirty(Ellipse(40, 20, 512))), Section(Thirty(Ellipse(40, 20, 512)))));
        Assert.False(CadSectionMeasurement.IsEquivalent(Section(Thirty(Ellipse(40, 20, 512))), Section(Thirty(bent))));
        Assert.True(CadSectionMeasurement.IsEquivalent(Section(Slanted(Ellipse(40, 20, 512))), Section(Slanted(Ellipse(40, 20, 512)))));
        // A tube that is no longer the same in every direction, and one whose wall is 0.1 % thicker.
        var tube = Section(Shape("round tube"));
        Assert.False(CadSectionMeasurement.IsEquivalent(tube, Section(Ellipse(40, 40.00001, 512), Ellipse(37, 37, 512))));
        Assert.False(CadSectionMeasurement.IsEquivalent(tube, Section(Ellipse(40.003, 40.003, 512), Ellipse(37, 37, 512))));
    }

    [Theory]
    [InlineData("angle")]
    [InlineData("uneven ellipses")]
    [InlineData("rectangular tube")]
    public void StressesAndDeflectionsStayTheSame(string name)
    {
        var source = Snapshot(Shape(name));
        var original = CadSectionMeasurement.ValidateAndMeasure(source);
        var section = CadSectionMeasurement.ValidateAndMeasure(CadContourSimplification.Create(source, Token)!.Snapshot);
        foreach (double degrees in new[] { 0, 30, 77.5, 90 })
        {
            var (stress, vertical, lateral) = Beam(original, degrees);
            var (simpleStress, simpleVertical, simpleLateral) = Beam(section, degrees);
            double deflection = Math.Sqrt(vertical * vertical + lateral * lateral);
            Assert.True(stress > 1e6 && deflection > 1e-5);
            Assert.Equal(stress, simpleStress, stress * 1e-4);
            Assert.Equal(vertical, simpleVertical, deflection * 1e-4);
            Assert.Equal(lateral, simpleLateral, deflection * 1e-4);
        }
    }

    [Fact]
    public void TheAutomaticImportSimplifiesAndKeepsTheImportedContourForItsDiagnosis()
    {
        var doc = new CadPlacementDocument();
        foreach (var ring in Shape("rectangular tube"))
            for (int i = 0; i < ring.Length; i++)
                doc.Add(doc.Model, CadPlacementDocument.Line(ring[i].X, ring[i].Y, ring[(i + 1) % ring.Length].X, ring[(i + 1) % ring.Length].Y));
        // The import divides the ellipse itself, so its deviation adds to that of the chords.
        doc.Add(doc.Model, new RawEllipse(default, new(12, 0, 0), .5, 0, Math.Tau, new(0, 0, 1), default));
        var measured = Automatic(doc);
        // The third ring lies inside the hole, so this is not one section.
        Assert.Equal(CadSectionImportStatus.DecisionRequired, measured.Status);

        doc = new();
        doc.Add(doc.Model, new RawEllipse(default, new(40, 0, 0), .5, 0, Math.Tau, new(0, 0, 1), default));
        doc.Add(doc.Model, new RawEllipse(default, new(36, 0, 0), 16 / 36.0, 0, Math.Tau, new(0, 0, 1), default));
        measured = Automatic(doc);
        Assert.Equal(CadSectionImportStatus.Verified, measured.Status);
        var imported = measured.Geometry.Snapshot!;
        var simplification = measured.Simplification!;
        Assert.Equal(0, imported.Summary.SimplificationBoundMeters);
        Assert.All(imported.Outer.Segments, segment => Assert.NotNull(segment.Source));
        Assert.Equal(imported.Outer.Segments.Length + imported.Holes.Single().Segments.Length, simplification.ElementsBefore);
        Assert.InRange(simplification.ElementsAfter, 8, simplification.ElementsBefore / 4);
        Assert.Equal(simplification.ElementsAfter, Elements(measured.Section!).Count());
        Assert.InRange(simplification.Snapshot.Summary.TotalBoundMeters, imported.Summary.TotalBoundMeters + simplification.BoundMeters, Tolerance);
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], measured.Section!.Axes.Select(axis => axis.AxisDesignation));
        double area = Math.PI * (40 * 20 - 36 * 16) * 1e-6;
        Assert.Equal(area, measured.Section.Area.SquareMeters, area * 1e-3);

        // What is stored is exactly the section that was shown.
        var stored = ContourGeometryWire.Write(measured.Section).Read();
        Assert.True(ProjectState.SectionContentEquals(measured.Section, stored));
    }

    [Fact]
    public void TheImportKeepsAContourWhoseSimplificationWouldCoupleItsBending()
    {
        // The points lie beside the axes of the ellipse. The polygon is decoupled all the same, being the affine image of a
        // regular one, but it has no axis of symmetry that its division into arcs could keep.
        var ring = Ellipse(40, 20, 512, .3);
        var source = Snapshot(ring);
        Assert.False(CadSectionMeasurement.IsEquivalent(CadSectionMeasurement.ValidateAndMeasure(source),
            CadSectionMeasurement.ValidateAndMeasure(CadContourSimplification.Create(source, Token)!.Snapshot)));
        var doc = new CadPlacementDocument();
        for (int i = 0; i < ring.Length; i++)
            doc.Add(doc.Model, CadPlacementDocument.Line(ring[i].X, ring[i].Y, ring[(i + 1) % ring.Length].X, ring[(i + 1) % ring.Length].Y));
        var measured = Automatic(doc);
        Assert.Equal(CadSectionImportStatus.Verified, measured.Status);
        Assert.Null(measured.Simplification);
        Assert.Equal(512, Elements(measured.Section!).Count());
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], measured.Section!.Axes.Select(axis => axis.AxisDesignation));
    }

    [Theory]
    [InlineData("7.12344")]
    [InlineData("17.432175")]
    [InlineData("33.33333333")]
    public void AShapeDrawnAtAnAngleCanBeTurnedBackWithoutCouplingItsBending(string angle)
    {
        decimal degrees = decimal.Parse(angle, CultureInfo.InvariantCulture);
        // The ellipse of the test above loses its symmetry only in the arcs, the other one keeps it.
        foreach (var (phase, simplified) in new[] { (.3, false), (0, true) })
        {
            var doc = new CadPlacementDocument();
            var ring = Turned(Ellipse(40, 20, 512, phase), (double)degrees);
            for (int i = 0; i < ring.Length; i++)
                doc.Add(doc.Model, CadPlacementDocument.Line(ring[i].X, ring[i].Y, ring[(i + 1) % ring.Length].X, ring[(i + 1) % ring.Length].Y));
            var measured = Automatic(doc);
            Assert.Equal(CadSectionImportStatus.Verified, measured.Status);
            Assert.Equal(simplified, measured.Simplification is not null);
            var upright = CadSectionOrientation.Orient(measured.Section!, CadOrientation.Original.Turn(-degrees));
            Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], upright.Axes.Select(axis => axis.AxisDesignation));
        }
    }

    /// <summary>
    /// The calculated principal axes of these sections move by more than a decoupled position allows. That harms nobody, because
    /// no drawing shows these axes: without an axis of symmetry, or with coordinates too coarse for a decoupled position.
    /// </summary>
    [Fact]
    public void AxesThatNoDrawingShowsDoNotPreventTheSimplification()
    {
        var angle = Shape("angle");
        (double, double)[] channel = [(0, 0), (50, 0), (50, 5), .. Fillet(11, 11, 6, 1.5 * Math.PI, Math.PI, 60),
            .. Fillet(11, 89, 6, Math.PI, Math.PI / 2, 60), (50, 95), (50, 100), (0, 100)];
        foreach (var rings in new[] { angle, [Turned(angle[0], 17.432175)], [[.. channel.Select(p => (Math.Round(p.Item1 + 12.34567, 4), Math.Round(p.Item2 + 76.54321, 4)))]] })
        {
            var source = Snapshot(rings);
            var original = CadSectionMeasurement.ValidateAndMeasure(source);
            var section = CadSectionMeasurement.ValidateAndMeasure(CadContourSimplification.Create(source, Token)!.Snapshot);
            var upright = SectionInstallation.FromRadians(-original.GeometryProperties.PrincipalAxisAngleRadians);
            Assert.True(InstalledSectionTensor.For(original, upright).IsDecoupled);
            Assert.False(InstalledSectionTensor.For(section, upright).IsDecoupled);
            Assert.True(CadSectionMeasurement.IsEquivalent(original, section));
        }
    }

    [Fact]
    public void AnUndividedDrawingIsImportedAsItIs()
    {
        var doc = new CadPlacementDocument();
        foreach (var (x1, y1, x2, y2) in new[] { (0.0, 0.0, 60.0, 0.0), (60, 0, 60, 40), (60, 40, 0, 40), (0, 40, 0, 0) })
            doc.Add(doc.Model, CadPlacementDocument.Line(x1, y1, x2, y2));
        var measured = Automatic(doc);
        Assert.Equal(CadSectionImportStatus.Verified, measured.Status);
        Assert.Null(measured.Simplification);
        Assert.Equal(4, Elements(measured.Section!).Count());
    }

    [Fact]
    public void CancellationStopsTheSimplification()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => CadContourSimplification.Create(Snapshot(Shape("angle")), cancellation.Token));
    }

    private static CadMeasuredSection Automatic(CadPlacementDocument doc)
    {
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(Tolerance), Token);
        return CadSectionMeasurement.ImportAutomatic(session, new CadImportDecisions
        {
            SelectedElements = [.. session.Placement.Entities.Select(entity => entity.Id)], Revision = session.Revision,
        }, new CadDrawingScale(CadDrawingUnit.Millimeter, 1, 1), new(1e-7, 1e-7), cancellationToken: Token);
    }

    private static (double Stress, double Vertical, double Lateral) Beam(ContourSectionDefinition section, double degrees)
    {
        static Length M(double value) => Length.FromMeters(value);
        var steel = new Material("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235), MaterialStrengthType.Re);
        var solution = new EulerBernoulliBeamSolver().Solve(new BeamModel(M(1), [new BeamSegment(M(0), M(1), steel, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(degrees * Math.PI / 180)))],
            [new Support(M(0), SupportType.Fixed)], [new PointForce(M(1), Force.FromNewtons(-500))]));
        var end = solution.Nodes[^1];
        return (BeamEngineeringAnalysis.Analyze(solution).MaximumBendingStress.Pascals, end.DisplacementZ!.Value.Meters, end.DisplacementY?.Meters ?? 0);
    }

    // Shapes and checks that share nothing with the implementation ------------------------------------------------------

    private static (double X, double Y)[] Ellipse(double a, double b, int count, double phase = 0) =>
        [.. Enumerable.Range(0, count).Select(i => (a * Math.Cos(Math.Tau * (i + phase) / count), b * Math.Sin(Math.Tau * (i + phase) / count)))];

    private static (double X, double Y)[] Turned((double X, double Y)[] ring, double degrees)
    {
        var (sine, cosine) = Math.SinCos(degrees * Math.PI / 180);
        return [.. ring.Select(p => (p.X * cosine - p.Y * sine, p.X * sine + p.Y * cosine))];
    }

    private static IEnumerable<(double X, double Y)> Fillet(double x, double y, double radius, double from, double to, int count, Func<int, double>? length = null) =>
        Enumerable.Range(0, count + 1).Select(i => length is null ? (double)i / count
            : Enumerable.Range(0, i).Sum(length) / Enumerable.Range(0, count).Sum(length)).Select(part => from + (to - from) * part).Select(t => (x + radius * Math.Cos(t), y + radius * Math.Sin(t)));

    private static (double X, double Y)[] Rounded(double width, double height, double radius, int count, Func<int, double>? length = null)
    {
        double x = width / 2 - radius, y = height / 2 - radius, q = Math.PI / 2;
        return [.. Fillet(x, y, radius, 0, q, count, length), .. Fillet(-x, y, radius, q, 2 * q, count, length),
            .. Fillet(-x, -y, radius, 2 * q, 3 * q, count, length), .. Fillet(x, -y, radius, 3 * q, 4 * q, count, length)];
    }

    private static (double X, double Y)[] Angle(double height, double width, double wall, double inner, double outer, int count)
    {
        double q = Math.PI / 2;
        return [(0, 0), (width, 0), .. Fillet(width - outer, wall - outer, outer, 0, q, count),
            .. Fillet(wall + inner, wall + inner, inner, 3 * q, 2 * q, count),
            .. Fillet(wall - outer, height - outer, outer, 0, q, count), (0, height)];
    }

    private static CadSectionSnapshot Snapshot(params (double X, double Y)[][] rings)
    {
        var points = ImmutableArray.CreateBuilder<CadMeterPoint>();
        var result = rings.Select(ring =>
        {
            int first = points.Count;
            points.AddRange(ring.Select(p => new CadMeterPoint(p.X * 1e-3, p.Y * 1e-3)));
            return new CadMeterRing([.. Enumerable.Range(0, ring.Length).Select(i =>
                new CadMeterSegment(new(first + i), new(first + (i + 1) % ring.Length), null, null, null))]);
        }).ToArray();
        return new(points.ToImmutable(), result[0], [.. result[1..]], new(Tolerance, 0, 0, 0, 0, 0, 0, 0, 0));
    }

    private static IEnumerable<SectionSegment> Elements(ContourSectionDefinition section) =>
        section.Geometry.Holes.Prepend(section.Geometry.OuterContour).SelectMany(contour => contour.Segments);

    /// <summary>Samples both contours and measures the distance of every sample from the other one.</summary>
    private static void CheckDeviation(ContourSectionDefinition original, ContourSectionDefinition simple, double bound)
    {
        Assert.InRange(bound, 1e-9, CadContourSimplification.MaximumDeviationMeters);
        SectionContour[] a = [original.Geometry.OuterContour, .. original.Geometry.Holes], b = [simple.Geometry.OuterContour, .. simple.Geometry.Holes];
        double largest = 0;
        for (int i = 0; i < a.Length; i++)
        {
            Compare(a[i], b[i], 4);
            Compare(b[i], a[i], Math.Max(4, 4 * a[i].Segments.Count / b[i].Segments.Count));
        }
        Assert.InRange(largest, bound / 100, bound + 1e-15);

        void Compare(SectionContour from, SectionContour to, int samples)
        {
            foreach (var segment in from.Segments)
                for (int k = 0; k <= samples; k++)
                    largest = Math.Max(largest, to.Segments.Min(other => Distance(Sample(segment, (double)k / samples), other)));
        }

        static (double Y, double Z) Sample(SectionSegment segment, double t)
        {
            double y = segment.Start.Y.Meters, z = segment.Start.Z.Meters;
            if (segment is not SectionArc arc)
                return (y + t * (segment.End.Y.Meters - y), z + t * (segment.End.Z.Meters - z));
            double angle = Math.Atan2(z - arc.Center.Z.Meters, y - arc.Center.Y.Meters) + t * arc.SweepRadians;
            return (arc.Center.Y.Meters + arc.Radius.Meters * Math.Cos(angle), arc.Center.Z.Meters + arc.Radius.Meters * Math.Sin(angle));
        }

        static double Distance((double Y, double Z) p, SectionSegment segment)
        {
            double y = segment.Start.Y.Meters, z = segment.Start.Z.Meters, u = segment.End.Y.Meters - y, v = segment.End.Z.Meters - z;
            double ends = Math.Min(Math.Sqrt((p.Y - y) * (p.Y - y) + (p.Z - z) * (p.Z - z)), Math.Sqrt((p.Y - y - u) * (p.Y - y - u) + (p.Z - z - v) * (p.Z - z - v)));
            if (segment is not SectionArc arc)
            {
                double t = ((p.Y - y) * u + (p.Z - z) * v) / (u * u + v * v);
                return t is > 0 and < 1 ? Math.Abs((p.Y - y) * v - (p.Z - z) * u) / Math.Sqrt(u * u + v * v) : ends;
            }
            double cy = p.Y - arc.Center.Y.Meters, cz = p.Z - arc.Center.Z.Meters;
            double turned = (Math.Atan2(cz, cy) - Math.Atan2(z - arc.Center.Z.Meters, y - arc.Center.Y.Meters)) * Math.Sign(arc.SweepRadians);
            turned -= Math.Floor(turned / Math.Tau) * Math.Tau;
            return turned <= Math.Abs(arc.SweepRadians) ? Math.Abs(Math.Sqrt(cy * cy + cz * cz) - arc.Radius.Meters) : ends;
        }
    }
}
