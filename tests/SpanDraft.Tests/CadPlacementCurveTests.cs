using System.Collections.Immutable;
using SpanDraft.Import;
using SpanDraft.Import.Placement;
using Xunit;
using Source = SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed class CadPlacementCurveTests
{
    private const double QuarterTurn = Math.PI / 2;
    private static readonly RawVector Up = new(0, 0, 1);

    [Fact]
    public void AFullCircleIsClosedWithoutASeamOrSegment()
    {
        var circle = Conic(Single(new RawCircle(new(1, 2, 3), 4, Up, 0)));

        Assert.Equal(new PlacedPoint(1, 2, 3), circle.Center);
        Assert.Equal(new PlacedVector(4, 0, 0), circle.U);
        Assert.Equal(new PlacedVector(0, 4, 0), circle.V);
        Assert.True(circle.IsClosed);
        Assert.Null(circle.Start);
        Assert.Null(circle.End);
        Assert.Null(circle.Id.SourceSegment);
        Assert.Equal(4.0, circle.CircleRadius);
        Assert.Equal((0, Math.Tau), (circle.StartParameter, circle.Sweep));
    }

    [Fact]
    public void ArcAndCircleCentresAreObjectCoordinates()
    {
        var circle = Conic(Single(new RawCircle(new(1, 2, 3), 4, new(0, 0, -1), 0)));

        Assert.Equal(new PlacedPoint(-1, 2, -3), circle.Center);
        Assert.Equal(new PlacedVector(-4, 0, 0), circle.U);
        Assert.Equal(new PlacedVector(0, 4, 0), circle.V);
    }

    [Fact]
    public void AnArcNearTheAxisThresholdUsesTheExactSourceNormal()
    {
        const double nx = 1.0 / 64;
        const double nz = 0.9998779222360098;
        var arc = Conic(Single(new RawArc(new(2, 0, 0), 1, new(0), new(QuarterTurn), new(nx, 0, nz), 0)));
        double length = Math.Sqrt(nx * nx + nz * nz);

        AssertPoint(2 * nz / length, 0, -2 * nx / length, arc.Center);
        AssertPoint(3 * nz / length, 0, -3 * nx / length, arc.Start!.Value);
    }

    [Fact]
    public void AnArcKeepsItsSourceStartAngleAndCounterClockwiseSweep()
    {
        var arc = Conic(Single(new RawArc(new(1, 1, 0), 2, new(QuarterTurn), new(0), Up, 0)));

        Assert.False(arc.IsClosed);
        Assert.Equal(QuarterTurn, arc.StartParameter);
        Assert.Equal(3 * QuarterTurn, arc.Sweep, tolerance: 1e-15);
        AssertPoint(1, 3, 0, arc.Start!.Value);
        AssertPoint(3, 1, 0, arc.End!.Value);
        AssertPoint(1 - Math.Sqrt(2), 1 + Math.Sqrt(2), 0, arc.PointAt(QuarterTurn * 1.5));
    }

    [Theory]
    [InlineData(QuarterTurn, 0, -2, -2, 0)]
    [InlineData(3 * QuarterTurn, 0, 2, 2, 0)]
    public void AReflectedAndTurnedArcReversesOrientationWithoutReorderingTheSource(
        double rotation, double startX, double startY, double endX, double endY)
    {
        var source = new Source();
        var block = source.Block();
        source.Add(block, new RawArc(default, 2, new(0), new(QuarterTurn), Up, 0));
        source.Add(source.Model, Source.Insert(block, rotation: rotation, scale: new(-1, 1, 1)));

        var arc = Conic(Place(source));

        AssertPoint(startX, startY, 0, arc.Start!.Value);
        AssertPoint(endX, endY, 0, arc.End!.Value);
        Assert.True(arc.Sweep > 0);
        Assert.True(arc.U.X * arc.V.Y - arc.U.Y * arc.V.X < 0);
        double half = Math.Sqrt(2);
        AssertPoint(Math.Sign(startY) * half, Math.Sign(startY) * half, 0, arc.PointAt(QuarterTurn / 2));
        Assert.Equal(2, Assert.NotNull(arc.CircleRadius), tolerance: 1e-14);
    }

    [Theory]
    [InlineData(1, 1, 1, 0, 1)]
    [InlineData(3, 3, 3, 0.7, 3)]
    [InlineData(-2, -2, 2, 2.1, 2)]
    [InlineData(-5, 5, 5, -0.3, 5)]
    [InlineData(2, 2, 7, 1.9, 2)]
    public void SimilaritiesKeepACircle(double x, double y, double z, double rotation, double radius)
    {
        var circle = Conic(Transformed(new RawCircle(new(0.3, 0.7, 0), 1, Up, 0), new(x, y, z), rotation));

        Assert.Equal(radius, Assert.NotNull(circle.CircleRadius), tolerance: 1e-13);
    }

    [Theory]
    [InlineData(1.0000000000000002, 1, 0)]
    [InlineData(1.000000001, 1, 0.7)]
    [InlineData(1, 0.999999999999, 2.1)]
    [InlineData(2, 1, 0.5)]
    public void AnisotropyMakesAGeneralConic(double x, double y, double rotation)
    {
        var conic = Conic(Transformed(new RawCircle(default, 1, Up, 0), new(x, y, 1), rotation));

        Assert.Null(conic.CircleRadius);
        Assert.True(conic.IsClosed);
    }

    [Fact]
    public void ShearFromNestedPlacementsMakesAGeneralConic()
    {
        var source = new Source();
        var leaf = source.Block();
        source.Add(leaf, new RawCircle(default, 1, Up, 0));
        var middle = source.Block();
        source.Add(middle, Source.Insert(leaf, rotation: Math.PI / 6));
        source.Add(source.Model, Source.Insert(middle, scale: new(2, 1, 1)));

        var conic = Conic(Place(source));

        Assert.Null(conic.CircleRadius);
        Assert.NotEqual(0, conic.U.X * conic.V.X + conic.U.Y * conic.V.Y, tolerance: 0.1);
        // Every point still satisfies the ellipse of the outer stretch.
        for (int i = 0; i < 8; i++)
        {
            var point = conic.PointAt(i);
            Assert.Equal(1, point.X * point.X / 4 + point.Y * point.Y, 12);
        }
    }

    [Theory]
    [InlineData(1, 0, 0, 1)]
    [InlineData(-1, 0, 0, -1)]
    public void TheEllipseMinorAxisFollowsNormalCrossMajor(double nz, double vx, double vz, double vy)
    {
        var ellipse = Conic(Single(new RawEllipse(new(5, 6, 7), new(2, 0, 0), 0.5, 0, Math.Tau, new(0, 0, nz), default)));

        Assert.Equal(new PlacedPoint(5, 6, 7), ellipse.Center);
        Assert.Equal(new PlacedVector(2, 0, 0), ellipse.U);
        Assert.Equal(new PlacedVector(vx, vy, vz), ellipse.V);
        Assert.True(ellipse.IsClosed);
        Assert.Equal(ellipse.Start, ellipse.End);
        Assert.Null(ellipse.CircleRadius);
    }

    [Fact]
    public void AnEllipseCanBecomeACircle()
    {
        var circle = Conic(Transformed(new RawEllipse(default, new(2, 0, 0), 0.5, 0, 1, Up, default), new(0.5, 1, 1), 0));

        Assert.Equal(1.0, circle.CircleRadius);
        Assert.False(circle.IsClosed);
        AssertPoint(Math.Cos(1), Math.Sin(1), 0, circle.End!.Value);
    }

    [Fact]
    public void BulgesAreAnalyticSignedArcsWithStableSegments()
    {
        var result = Single(Polyline(1, (0, 0, 1), (2, 0, -1), (4, 0, 0), (4, 2, 0)));

        Assert.Equal(CadPlacementStatus.Complete, result.Status);
        Assert.Equal(new int?[] { 0, 1, 2, 3 }, result.Curves.Select(c => c.Id.SourceSegment));
        var first = Assert.IsType<PlacedConic>(result.Curves[0]);
        var second = Assert.IsType<PlacedConic>(result.Curves[1]);
        Assert.Equal(Math.PI, first.Sweep, tolerance: 1e-15);
        Assert.Equal(-Math.PI, second.Sweep, tolerance: 1e-15);
        AssertPoint(1, -1, 0, first.PointAt(first.Sweep / 2));
        AssertPoint(3, 1, 0, second.PointAt(second.Sweep / 2));
        Assert.Equal(1.0, first.CircleRadius);
        // Endpoints are the transformed source vertices, not evaluations of the arc.
        Assert.Equal(new PlacedPoint(0, 0, 0), first.Start);
        Assert.Equal(first.End, second.Start);
        var third = Assert.IsType<PlacedLine>(result.Curves[2]);
        var closing = Assert.IsType<PlacedLine>(result.Curves[3]);
        Assert.Equal(second.End, third.Start);
        Assert.Equal(new PlacedPoint(0, 0, 0), closing.End);
    }

    [Fact]
    public void AQuarterBulgeHasItsCentreOnTheLeftOfTheChord()
    {
        var arc = Conic(Single(Polyline(0, (1, 0, Math.Tan(Math.PI / 8)), (0, 1, 0))));

        AssertPoint(0, 0, 0, arc.Center);
        Assert.Equal(QuarterTurn, arc.Sweep, tolerance: 1e-15);
        AssertPoint(Math.Sqrt(0.5), Math.Sqrt(0.5), 0, arc.PointAt(arc.Sweep / 2));
        Assert.Equal(1, Assert.NotNull(arc.CircleRadius), tolerance: 1e-15);
    }

    [Fact]
    public void ABulgeUsesItsElevationNormalAndPlacement()
    {
        var polyline = Polyline(0, (0, 0, 1), (2, 0, 0)) with { Elevation = RawField<double>.Stored(5) };

        var arc = Conic(Transformed(polyline, new(-1, 1, 1), 0));

        Assert.Equal(new PlacedPoint(0, 0, 5), arc.Start);
        Assert.Equal(new PlacedPoint(-2, 0, 5), arc.End);
        Assert.True(arc.Sweep > 0);
        AssertPoint(-1, -1, 5, arc.PointAt(arc.Sweep / 2));
        Assert.True(arc.U.X * arc.V.Y - arc.U.Y * arc.V.X < 0);
    }

    [Fact]
    public void SpatialPolylineSegmentsAreOwnerFrameLines()
    {
        var polyline = Polyline(1, (0, 0, 0), (1, 0, 0), (1, 1, 0)) with
        {
            Kind = RawPolylineKind.ThreeDimensional, Frame = RawFrame.Owner, Elevation = default, Normal = default,
        };

        var result = Single(polyline);

        Assert.Equal(3, result.Curves.Length);
        Assert.All(result.Curves, c => Assert.IsType<PlacedLine>(c));
    }

    [Fact]
    public void FittedAndSpatiallyBulgedPolylinesYieldNoCurves()
    {
        var plain = Polyline(0, (0, 0, 0), (1, 0, 0), (1, 1, 0));
        var fitted = plain with { Kind = RawPolylineKind.TwoDimensional, Flags = 4 };
        var curveVertex = plain with
        {
            Kind = RawPolylineKind.TwoDimensional,
            Vertices = plain.Vertices.SetItem(1, plain.Vertices[1] with { Flags = 1 }),
        };
        var spatial = Polyline(0, (0, 0, 1), (1, 0, 0)) with { Kind = RawPolylineKind.ThreeDimensional };

        foreach (var polyline in new[] { fitted, curveVertex, spatial })
        {
            var result = Single(polyline);
            Assert.Empty(result.Curves);
            Assert.Equal(CadPlacementIssue.UnsupportedPolylineVariant, Assert.Single(result.Diagnostics).Issue);
        }
    }

    [Fact]
    public void DegenerateGeometryIsPreservedButNeverVerified()
    {
        var line = Single(Source.Line(1, 1, 1, 1));
        var polyline = Single(Polyline(0, (0, 0, 0), (1, 0, 0), (1, 0, 0), (2, 0, 0)));
        var chordless = Single(Polyline(0, (0, 0, 1), (0, 0, 0), (1, 0, 0)));

        Assert.Empty(line.Curves);
        Assert.True(Assert.Single(line.DegenerateCurves).IsDegenerate);
        Assert.Equal(CadPlacementIssue.DegenerateCurve, Assert.Single(line.Diagnostics).Issue);
        Assert.Equal(PlacedEntityState.Unavailable, line.Entities[0].State);
        Assert.Equal(new int?[] { 0, 2 }, polyline.Curves.Select(c => c.Id.SourceSegment));
        Assert.Equal(1, Assert.Single(polyline.DegenerateCurves).Id.SourceSegment);
        Assert.Equal(PlacedEntityState.Partial, polyline.Entities[0].State);
        Assert.Equal(1, Assert.Single(chordless.Curves).Id.SourceSegment);
        Assert.Empty(chordless.DegenerateCurves);
        Assert.Equal(CadPlacementIssue.DegenerateCurve, Assert.Single(chordless.Diagnostics).Issue);
    }

    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(0.5, 0.500000000000001)]
    [InlineData(0.1, 6.383185307179586)]
    [InlineData(0, 1e-15)]
    public void ASweepThatCannotBeToldFromEmptyOrFullIsRefused(double start, double end)
    {
        var result = Single(new RawArc(default, 1, new(start), new(end), Up, 0));

        Assert.Empty(result.Curves);
        Assert.Empty(result.DegenerateCurves);
        Assert.Equal(CadPlacementIssue.DegenerateCurve, Assert.Single(result.Diagnostics).Issue);
    }

    [Theory]
    [InlineData(0, 6.283185307179586)]
    [InlineData(0.5, 6.783185307179586)]
    public void AnExactMultipleOfThePeriodIsAFullTurn(double start, double end)
    {
        var arc = Conic(Single(new RawArc(default, 1, new(start), new(end), Up, 0)));

        Assert.True(arc.IsClosed);
        Assert.Equal(Math.Tau, arc.Sweep);
        Assert.Equal(arc.Start, arc.End);
    }

    [Fact]
    public void AReadFullArcAndAFullEllipseAreClosed()
    {
        var document = Assert.IsType<RawCadDocument>(CadImportTestDrawing.Read(CadImportTestDrawing.Legacy(
            "0\nARC\n8\n0\n10\n0\n20\n0\n30\n0\n40\n2\n50\n0\n51\n360\n")).Document);

        var arc = Conic(CadPlacement.Place(document, TestContext.Current.CancellationToken));

        Assert.True(arc.IsClosed);
        Assert.Equal(2.0, arc.CircleRadius);
    }

    [Fact]
    public void UnusableCurveDataIsRefusedWithASpecificIssue()
    {
        var cases = new (RawGeometry Geometry, CadPlacementIssue Issue)[]
        {
            (new RawCircle(default, 0, Up, 0), CadPlacementIssue.InvalidCurve),
            (new RawCircle(default, -1, Up, 0), CadPlacementIssue.InvalidCurve),
            (new RawCircle(default, 1, default, 0), CadPlacementIssue.DegenerateNormal),
            (new RawArc(default, 1, new(0, RawAngleUnit.Unknown), new(1), Up, 0), CadPlacementIssue.UnsupportedAngle),
            (new RawArc(default, 1, new(0), new(2e6), Up, 0), CadPlacementIssue.UnsupportedAngle),
            (new RawEllipse(default, new(1, 0, 0), 0, 0, 1, Up, default), CadPlacementIssue.InvalidCurve),
            (new RawEllipse(default, new(1, 0, 0), 1.5, 0, 1, Up, default), CadPlacementIssue.InvalidCurve),
            (new RawEllipse(default, default, 0.5, 0, 1, Up, default), CadPlacementIssue.InvalidCurve),
            (new RawEllipse(default, new(0, 0, 2), 0.5, 0, 1, Up, default), CadPlacementIssue.InvalidCurve),
            (Source.Line(double.NaN, 0, 1, 0), CadPlacementIssue.InvalidCurve),
            (Source.Line(-1.7e308, 0, 1.7e308, 0), CadPlacementIssue.NonFiniteResult),
            (Polyline(0, (0, 0, 1e-320), (1, 0, 0)), CadPlacementIssue.NonFiniteResult),
            (Polyline(0, (0, 0, 0)), CadPlacementIssue.InvalidCurve),
        };

        foreach (var (geometry, issue) in cases)
        {
            var result = Single(geometry);
            Assert.Empty(result.Curves);
            Assert.Equal(issue, Assert.Single(result.Diagnostics).Issue);
        }
    }

    [Fact]
    public void SplinesStayPlacedSourceGeometryForALaterStage()
    {
        var spline = new RawSpline(1, default, default, default, default, [new(0, 0, 0), new(1, 0, 0)], [],
            [0, 0, 1, 1], default, default, default, default, default, default);

        var result = Single(spline);

        Assert.Equal(CadPlacementStatus.Complete, result.Status);
        Assert.Empty(result.Curves);
        var entity = Assert.Single(result.Entities);
        Assert.Equal(PlacedEntityState.Deferred, entity.State);
        Assert.Same(spline, entity.Source.Geometry);
    }

    [Fact]
    public void ExactPredicatesDoNotRound()
    {
        Dyadic sum = (Dyadic)0.1 + 0.2;

        Assert.True((sum - 0.3).Sign > 0);
        Assert.Equal(0, ((Dyadic)0.1 * 0.1 - (Dyadic)0.1 * 0.1).Sign);
        Assert.Equal(-0.75, ((Dyadic)(-0.75)).ToDouble());
        Assert.Equal(1.5, ((Dyadic)1e300 * 1.5e-300).ToDouble(), 15);
        Assert.Equal(double.Epsilon, ((Dyadic)double.Epsilon).ToDouble());
    }

    private static RawPolyline Polyline(int flags, params (double X, double Y, double Bulge)[] vertices) =>
        new(RawPolylineKind.Lightweight, RawFrame.Object, flags, RawField<double>.Stored(0), RawField<RawVector>.Stored(Up),
            default, default, default, default, default,
            [.. vertices.Select(v => new RawVertex(new(v.X, v.Y, 0), null, 0, default, RawField<double>.Stored(v.Bulge),
                default, default, default))], ImmutableArray<RawFace>.Empty, null);

    private static CadPlacementResult Single(RawGeometry geometry)
    {
        var source = new Source();
        source.Add(source.Model, geometry);
        return Place(source);
    }

    private static CadPlacementResult Transformed(RawGeometry geometry, RawVector scale, double rotation)
    {
        var source = new Source();
        var block = source.Block();
        source.Add(block, geometry);
        source.Add(source.Model, Source.Insert(block, rotation: rotation, scale: scale));
        return Place(source);
    }

    private static CadPlacementResult Place(Source source) =>
        CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken);

    private static PlacedConic Conic(CadPlacementResult result)
    {
        Assert.Equal(CadPlacementStatus.Complete, result.Status);
        return Assert.IsType<PlacedConic>(Assert.Single(result.Curves));
    }

    private static void AssertPoint(double x, double y, double z, PlacedPoint actual)
    {
        Assert.Equal(x, actual.X, tolerance: 1e-14);
        Assert.Equal(y, actual.Y, tolerance: 1e-14);
        Assert.Equal(z, actual.Z, tolerance: 1e-14);
    }
}
