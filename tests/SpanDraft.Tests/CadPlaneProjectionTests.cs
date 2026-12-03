using SpanDraft.Import;
using Xunit;
using Source = SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed class CadPlaneProjectionTests
{
    private static readonly RawVector Up = new(0, 0, 1);

    [Fact]
    public void AnOffsetPlaneKeepsTheWorldAxes()
    {
        var result = Project(Source.Line(1, 2, 4, 2, 5, 5), Source.Line(4, 2, 4, 6, 5, 5));

        Assert.Equal(CadPlaneStatus.Projected, result.Status);
        Assert.Equal(new CadPlaneFrame(new(1, 2, 5), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)), result.Frame);
        var lines = result.Curves.Cast<PlanarLine>().ToArray();
        Assert.Equal((new PlaneCoordinate(0, 0), new PlaneCoordinate(3, 0)), (lines[0].Start, lines[0].End));
        Assert.Equal((new PlaneCoordinate(3, 0), new PlaneCoordinate(3, 4)), (lines[1].Start, lines[1].End));
        Assert.Null(result.Evidence);
    }

    [Theory]
    [InlineData(RawBlockKind.ModelSpace)]
    [InlineData(RawBlockKind.PaperSpace)]
    public void CoincidentCurvesInDifferentDrawingSpacesCannotBeProjectedTogether(RawBlockKind firstKind)
    {
        var source = new Source();
        var firstSpace = firstKind == RawBlockKind.ModelSpace ? source.Model : source.Block(firstKind);
        var secondSpace = source.Block(RawBlockKind.PaperSpace);
        foreach (var space in new[] { firstSpace, secondSpace })
        {
            source.Add(space, Source.Line(0, 0, 2, 0));
            source.Add(space, Source.Line(2, 0, 2, 3));
        }
        var placement = CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken);
        Assert.Equal(CadPlacementStatus.Complete, placement.Status);
        var secondCurves = placement.Curves.Where(curve => curve.Entity.Space == secondSpace).ToArray();

        var sameSpace = CadPlaneProjection.Project(secondCurves);
        var mixed = CadPlaneProjection.Project(placement.Curves);

        Assert.Equal(CadPlaneStatus.Projected, sameSpace.Status);
        Assert.Equal(secondCurves, sameSpace.Curves.Select(curve => curve.Source));
        Assert.Equal(CadPlaneStatus.DifferentDrawingSpaces, mixed.Status);
        Assert.Null(mixed.Frame);
        Assert.Empty(mixed.Curves);
        Assert.Equal(new CadPlaneEvidence(secondCurves[0].Id, 0, 0), mixed.Evidence);
    }

    [Fact]
    public void AVerticalPlaneGetsACanonicalRightHandedFrame()
    {
        var result = Project(new RawLine(new(0, 3, 0), new(2, 3, 0), Up, 0),
            new RawLine(new(0, 3, 0), new(0, 3, 1), Up, 0));

        var frame = Assert.IsType<CadPlaneFrame>(result.Frame);
        Assert.Equal(new PlacedVector(0, 1, 0), frame.Normal);
        Assert.Equal(new PlacedVector(-1, 0, 0), frame.XAxis);
        Assert.Equal(new PlacedVector(0, 0, 1), frame.YAxis);
    }

    [Fact]
    public void AnExactlyTiltedSetProjectsWithoutDroppingACoordinate()
    {
        var result = Project(new RawLine(new(0, 0, 0), new(1, 0, 1), Up, 0),
            new RawLine(new(1, 0, 1), new(0, 1, 1), Up, 0), new RawLine(new(0, 1, 1), new(0, 0, 0), Up, 0));

        Assert.Equal(CadPlaneStatus.Projected, result.Status);
        // All three sides have the length of the square root of two.
        Assert.All(result.Curves.Cast<PlanarLine>(), line => Assert.Equal(Math.Sqrt(2), Length(line), 14));
    }

    [Fact]
    public void DifferentPlanesAreRefusedWithTheOffendingCurve()
    {
        var result = Project(Source.Line(0, 0, 4, 0), Source.Line(4, 0, 4, 4), Source.Line(1, 1, 2, 2, 1, 1));

        Assert.Equal(CadPlaneStatus.NotCoplanar, result.Status);
        Assert.Null(result.Frame);
        Assert.Empty(result.Curves);
        var evidence = Assert.IsType<CadPlaneEvidence>(result.Evidence);
        Assert.Equal(0, evidence.Allowance);
        Assert.True(evidence.Deviation > 0.5);
    }

    [Fact]
    public void ASingleUnitInTheLastPlaceIsNotSnapped()
    {
        var result = Project(Source.Line(0, 0, 1, 0, 1, 1), Source.Line(1, 0, 1, 1, 1, 1),
            Source.Line(1, 1, 0, 1, 1, Math.BitIncrement(1.0)));

        Assert.Equal(CadPlaneStatus.NotCoplanar, result.Status);
        Assert.InRange(Assert.IsType<CadPlaneEvidence>(result.Evidence).Deviation, 1e-16, 5e-16);
    }

    [Fact]
    public void RoundedTiltedDecimalsAreNotTreatedAsOnePlane()
    {
        // z = 0.1 x + 0.3 y holds for the written decimals but not for their binary64 values.
        var result = Project(new RawLine(new(0, 0, 0), new(1, 0, 0.1), Up, 0),
            new RawLine(new(0, 1, 0.3), new(1, 1, 0.4), Up, 0));

        Assert.Equal(CadPlaneStatus.NotCoplanar, result.Status);
        Assert.InRange(Assert.IsType<CadPlaneEvidence>(result.Evidence).Deviation, double.Epsilon, 1e-15);
    }

    [Fact]
    public void LinesWithoutAreaDoNotDetermineAPlane()
    {
        Assert.Equal(CadPlaneStatus.PlaneUndetermined, Project(Source.Line(0, 0, 1, 1)).Status);
        Assert.Equal(CadPlaneStatus.PlaneUndetermined, Project(Source.Line(0, 0, 1, 1), Source.Line(2, 2, 3, 3)).Status);
        Assert.Equal(CadPlaneStatus.Empty, CadPlaneProjection.Project([]).Status);
        Assert.Equal(CadPlaneStatus.Projected, Project(new RawCircle(new(1, 1, 1), 2, new(1, 1, 1), 0)).Status);
    }

    [Fact]
    public void ADegenerateSelectionIsRefused()
    {
        var source = new Source();
        source.Add(source.Model, Source.Line(0, 0, 1, 0));
        var point = source.Add(source.Model, Source.Line(2, 2, 2, 2));
        var placement = CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken);

        var result = CadPlaneProjection.Project([.. placement.Curves, .. placement.DegenerateCurves]);

        Assert.Equal(CadPlaneStatus.DegenerateInput, result.Status);
        Assert.Equal(point, Assert.IsType<CadPlaneEvidence>(result.Evidence).Curve.Entity);
    }

    [Fact]
    public void ATiltedNestedPlacementOfOnePlaneIsProven()
    {
        var source = Nested(new(0.2, 0.3, 0.9), new(2, -0.5, 1.5));
        var placement = CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken);
        Assert.All(placement.Curves, curve => Assert.Equal(source.Model, curve.Entity.Space));

        var result = CadPlaneProjection.Project(placement.Curves);

        Assert.Equal(CadPlaneStatus.Projected, result.Status);
        Assert.Equal(placement.Curves, result.Curves.Select(c => c.Source));
        var frame = Assert.IsType<CadPlaneFrame>(result.Frame);
        foreach (var planar in result.Curves.OfType<PlanarConic>())
        {
            var conic = (PlacedConic)planar.Source;
            for (int i = 0; i < 6; i++)
            {
                var space = conic.PointAt(i);
                double x = planar.Center.X + planar.U.X * Math.Cos(i) + planar.V.X * Math.Sin(i);
                double y = planar.Center.Y + planar.U.Y * Math.Cos(i) + planar.V.Y * Math.Sin(i);
                // The frame reconstructs the drawing-space point: no component was discarded.
                Assert.Equal(space.X, frame.Origin.X + frame.XAxis.X * x + frame.YAxis.X * y, 11);
                Assert.Equal(space.Y, frame.Origin.Y + frame.XAxis.Y * x + frame.YAxis.Y * y, 11);
                Assert.Equal(space.Z, frame.Origin.Z + frame.XAxis.Z * x + frame.YAxis.Z * y, 11);
            }
        }
    }

    [Fact]
    public void TheFrameDoesNotDependOnTheCurveOrder()
    {
        var placement = CadPlacement.Place(Nested(new(0.7, -0.1, 0.4), new(1.5, 1, 1)).Build(),
            TestContext.Current.CancellationToken);
        var curves = placement.Curves.ToArray();

        var forward = CadPlaneProjection.Project(curves);
        var backward = CadPlaneProjection.Project(curves.Reverse().ToArray());
        var rotated = CadPlaneProjection.Project(curves[2..].Concat(curves[..2]).ToArray());

        Assert.Equal(CadPlaneStatus.Projected, forward.Status);
        Assert.Equal(forward.Frame, backward.Frame);
        Assert.Equal(forward.Frame, rotated.Frame);
        Assert.Equal(forward.Curves.Select(Describe).Order(), backward.Curves.Select(Describe).Order());

        static string Describe(PlanarCurve curve) => curve switch
        {
            PlanarLine line => FormattableString.Invariant($"{curve.Source.Id.Entity.Value} {line.Start} {line.End}"),
            PlanarConic conic => FormattableString.Invariant($"{curve.Source.Id.Entity.Value} {conic.Center} {conic.U} {conic.V}"),
            _ => "",
        };
    }

    [Fact]
    public void TheExactPlaneNormalDeterminesTheFrameBeforeConversion()
    {
        var curves = LinesNearTheAxisThreshold();

        var forward = CadPlaneProjection.Project(curves);
        var backward = CadPlaneProjection.Project(curves.Reverse().ToArray());

        Assert.Equal(CadPlaneStatus.Projected, forward.Status);
        Assert.Equal(CadPlaneStatus.Projected, backward.Status);
        var frame = Assert.IsType<CadPlaneFrame>(forward.Frame);
        Assert.True(frame.XAxis.X > 0.99);
        Assert.Equal(0, frame.XAxis.Y);
        Assert.Equal(frame, backward.Frame);
    }

    [Fact]
    public void AnEstablishedPlaneWithAnUncertainAxisChoiceHasInsufficientPrecision()
    {
        var curves = LinesNearTheAxisThreshold();
        var line = Assert.IsType<PlacedLine>(curves[0]);
        var end = line.EndBounds;
        // One ULP in the endpoint crosses the axis threshold while the two lines still span a plane.
        double error = Math.BitIncrement(Math.Abs(end.Z.Value)) - Math.Abs(end.Z.Value);
        var uncertain = new PlacedLine(line.Entity, line.Id, false, line.StartBounds,
            end with { Z = end.Z.Widen(error) });

        var result = CadPlaneProjection.Project([uncertain, curves[1]]);

        Assert.Equal(CadPlaneStatus.InsufficientPrecision, result.Status);
        Assert.Null(result.Frame);
        Assert.Empty(result.Curves);
    }

    [Fact]
    public void AFlatBulgeInATiltedPlaneStaysProvable()
    {
        var polyline = new RawPolyline(RawPolylineKind.Lightweight, RawFrame.Object, 1, RawField<double>.Stored(3.5),
            RawField<RawVector>.Stored(new(0.3, 0.4, 0.5)), default, default, default, default, default,
            [Vertex(0.1, 0.2, 1e-12), Vertex(10.3, 0.7, 0), Vertex(4.9, 7.1, 0)], [], null);

        var result = Project(polyline);

        Assert.Equal(CadPlaneStatus.Projected, result.Status);

        static RawVertex Vertex(double x, double y, double bulge) => new(new(x, y, 0), null, 0, default,
            RawField<double>.Stored(bulge), default, default, default);
    }

    [Fact]
    public void OrientationIsReportedInThePlaneFrame()
    {
        var source = new Source();
        var block = source.Block();
        source.Add(block, new RawArc(default, 1, new(0), new(1), Up, 0));
        source.Add(source.Model, Source.Insert(block));
        source.Add(source.Model, Source.Insert(block, scale: new(-1, 1, 1)));
        var placement = CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken);

        var result = CadPlaneProjection.Project(placement.Curves);

        Assert.Equal(new[] { true, false }, result.Curves.Cast<PlanarConic>().Select(c => c.IsCounterClockwise));
    }

    [Fact]
    public void HugeCoordinatesDoNotOverflowTheProof()
    {
        var result = Project(Source.Line(0, 0, 1e200, 0), Source.Line(1e200, 0, 0, 1e200));

        Assert.Equal(CadPlaneStatus.Projected, result.Status);
    }

    [Fact]
    public void RoundoffThatSwampsTheShapeWithholdsTheClaim()
    {
        var source = new Source();
        var block = source.Block();
        source.Add(block, new RawCircle(default, 1, Up, 0));
        source.Add(source.Model, Source.Insert(block, at: new(1e15, 1e15, 0), rotation: 0.7));
        var placement = CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken);

        var result = CadPlaneProjection.Project(placement.Curves);

        Assert.Equal(CadPlaneStatus.InsufficientPrecision, result.Status);
        Assert.Empty(result.Curves);
    }

    private static Source Nested(RawVector normal, RawVector scale)
    {
        var source = new Source();
        var leaf = source.Block(basePoint: new(0.3, 0.1, 0));
        source.Add(leaf, Source.Line(0.1, 0.2, 3.7, 0.9));
        source.Add(leaf, new RawCircle(new(1.1, 1.3, 0), 0.7, Up, 0));
        source.Add(leaf, new RawArc(new(2.2, 0.4, 0), 1.9, new(0.2), new(2.9), Up, 0));
        source.Add(leaf, Source.Line(3.7, 0.9, 0.1, 4.3));
        var middle = source.Block();
        source.Add(middle, Source.Insert(leaf, at: new(5.1, -2.3, 0), rotation: 1.1, scale: scale));
        source.Add(source.Model, Source.Insert(middle, at: new(7, 11, 13), rotation: 0.4, normal: normal));
        return source;
    }

    private static CadPlaneProjectionResult Project(params RawGeometry[] geometry) =>
        CadPlaneProjection.Project(Place(geometry));

    private static IReadOnlyList<PlacedCurve> LinesNearTheAxisThreshold() =>
        // The exact cross product scales (1/64, 0, 0.9998779222360098) by 1.5.
        // Rounding its Z component down would put the normal on the far side of the threshold.
        Place(new RawLine(default, new(0.9998779222360098, 0, -1.0 / 64), Up, 0),
            new RawLine(default, new(0, 1.5, 0), Up, 0));

    private static IReadOnlyList<PlacedCurve> Place(params RawGeometry[] geometry)
    {
        var source = new Source();
        foreach (var item in geometry)
            source.Add(source.Model, item);
        var placement = CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken);
        Assert.Equal(CadPlacementStatus.Complete, placement.Status);
        return placement.Curves;
    }

    private static double Length(PlanarLine line) =>
        Math.Sqrt(Math.Pow(line.End.X - line.Start.X, 2) + Math.Pow(line.End.Y - line.Start.Y, 2));
}
