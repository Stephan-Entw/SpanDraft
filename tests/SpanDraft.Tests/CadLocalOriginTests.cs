using System.Collections.Immutable;
using SpanDraft.Core.Sections;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/CAD_IMPORT.md#sections-far-from-the-drawing-origin: the distance of a section from the drawing origin costs no
/// accuracy beyond the rounding its coordinates already have in the file.
/// </summary>
public sealed class CadLocalOriginTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly RawVector Up = new(0, 0, 1);

    // Offsets in drawing units, here millimetres: 10 m, 1 km and 1000 km. All stored values are multiples of 1/64, which
    // binary64 holds exactly at every offset, so the file itself contains no rounding.
    public static TheoryData<double> Offsets() => [1e4, 1e6, 1e9];

    [Theory]
    [MemberData(nameof(Offsets))]
    public void ExactlyStoredProfileGivesTheSameSectionAtAnyDistance(double offset)
    {
        var (_, near) = Import(doc => Profile(doc, doc.Model, 0, 0));
        var (result, far) = Import(doc => Profile(doc, doc.Model, offset * 1.375, -offset * 0.875));
        Assert.Null(near.Geometry.Candidate!.LocalOrigin);
        Assert.NotNull(result.Candidate!.LocalOrigin);
        AssertSame(near, far);
    }

    [Theory]
    [MemberData(nameof(Offsets))]
    public void TurnedBlockDefinedFarFromItsOriginGivesTheSameSection(double offset)
    {
        // The block content and its base point lie far from the definition origin, as after picking the base in the drawing.
        var (_, near) = Import(doc => Insert(doc, 0, 0));
        var (_, far) = Import(doc => Insert(doc, offset * 1.375, offset * 0.625));
        AssertSame(near, far);

        static void Insert(CadPlacementDocument doc, double x, double y)
        {
            var block = doc.Block(basePoint: new(x, y, 0));
            Profile(doc, block, x, y);
            doc.Add(doc.Model, CadPlacementDocument.Insert(block, new(2 * x, -y, 0), Math.PI / 6));
        }
    }

    [Fact]
    public void UnselectedGeometryAtTheDrawingOriginHasNoInfluence()
    {
        var (alone, expected) = Import(doc => Profile(doc, doc.Model, 1.375e6, 0));
        var (result, actual) = Import(doc =>
        {
            Profile(doc, doc.Model, 1.375e6, 0);
            doc.Add(doc.Model, Line(-10, -10, 10, 10));
        }, entity => entity.Source.Geometry is not RawLine { Start: { X: -10 } });
        Assert.Equal(alone.Candidate!.LocalOrigin, result.Candidate!.LocalOrigin);
        Assert.Equal(expected.Geometry.Snapshot!.Points.ToArray(), actual.Geometry.Snapshot!.Points.ToArray());
    }

    [Fact]
    public void RoundingStoredInTheFileIsKeptAndNothingIsAddedToIt()
    {
        // Coordinates in steps of 0.1 are rounded by the file: at 1e9 to about 1e-7 drawing units.
        const double offset = 1.4e9;
        double[] corners = [0.1, 60.3, 40.7];
        double Stored(double value) => value + offset;
        double Remaining(double value) => value + offset - offset;
        var (_, far) = Import(doc => Rectangle(doc, Stored(corners[0]), Stored(corners[1]), Stored(corners[0]), Stored(corners[2])));
        double width = Remaining(corners[1]) - Remaining(corners[0]), height = Remaining(corners[2]) - Remaining(corners[0]);
        Assert.NotEqual(60.2, width);
        Assert.Equal(width * height, far.Section!.Area.SquareMillimeters, width * height * 1e-14);
        Assert.Equal(60.2 * 40.6, far.Section.Area.SquareMillimeters, 100 * 2.4e-7);
        // No straightening either: the coordinate axes follow from exact right angles, not from a tolerance.
        UncoupledUpToRoundoff(far.Section);
        Assert.Equal([SectionAxisDesignation.Y, SectionAxisDesignation.Z], far.Section.Axes.Select(axis => axis.AxisDesignation));
    }

    [Fact]
    public void ReportedPositionsLeadBackToTheDrawing()
    {
        const double x = 1.375e6;
        var (result, _) = Import(doc =>
        {
            doc.Add(doc.Model, Line(x, 0, x + 40, 0));
            doc.Add(doc.Model, Line(x + 40, 0, x + 40, 30));
        }, verified: false);
        var candidate = result.Candidate!;
        var open = candidate.Nodes.Where(node => node.Endpoints.Length == 1)
            .Select(node => candidate.LocalOrigin!.Value.ToDrawing(node.Point)).OrderBy(point => point.X);
        Assert.Equal([new PlacedPoint(x, 0, 0), new PlacedPoint(x + 40, 30, 0)], open);
    }

    // 60 x 40 with one rounded corner from an ARC, a circular hole and a slot from bulged polyline segments.
    private static void Profile(CadPlacementDocument doc, RawBlockId block, double x, double y)
    {
        doc.Add(block, Line(x, y, x + 60, y));
        doc.Add(block, Line(x + 60, y, x + 60, y + 32));
        doc.Add(block, new RawArc(new(x + 52, y + 32, 0), 8, default, new(Math.PI / 2, RawAngleUnit.Radians), Up, 0));
        doc.Add(block, Line(x + 52, y + 40, x, y + 40));
        doc.Add(block, Line(x, y + 40, x, y));
        doc.Add(block, new RawCircle(new(x + 15.25, y + 12.5, 0), 5.125, Up, 0));
        RawVertex Vertex(double vx, double vy, double bulge) =>
            new(new(x + vx, y + vy, 0), null, 0, default, RawField<double>.Stored(bulge), default, default, default);
        doc.Add(block, new RawPolyline(RawPolylineKind.Lightweight, RawFrame.Object, 1, RawField<double>.Stored(0),
            RawField<RawVector>.Stored(Up), default, default, default, default, default,
            [Vertex(30, 20, 0), Vertex(44, 20, 1), Vertex(44, 26, 0), Vertex(30, 26, 1)], [], null));
    }

    private static void Rectangle(CadPlacementDocument doc, double left, double right, double bottom, double top)
    {
        doc.Add(doc.Model, Line(left, bottom, right, bottom));
        doc.Add(doc.Model, Line(right, bottom, right, top));
        doc.Add(doc.Model, Line(right, top, left, top));
        doc.Add(doc.Model, Line(left, top, left, bottom));
    }

    private static void AssertSame(CadMeasuredSection near, CadMeasuredSection far)
    {
        var (expected, actual) = (near.Geometry.Snapshot!, far.Geometry.Snapshot!);
        Assert.Equal(2, actual.Holes.Length);
        Assert.Equal(expected.Summary.PolygonalContourCount, actual.Summary.PolygonalContourCount);
        Assert.Equal(expected.Outer.Segments.Select(segment => segment.Arc.HasValue), actual.Outer.Segments.Select(segment => segment.Arc.HasValue));
        Assert.Equal(expected.Points.Length, actual.Points.Length);
        // Some ulps of the profile size, 6e-2 m, independent of the distance.
        const double rounding = 1e-16;
        foreach (var (a, b) in expected.Points.Zip(actual.Points))
        {
            Assert.InRange(Math.Abs(a.X - b.X), 0, rounding);
            Assert.InRange(Math.Abs(a.Y - b.Y), 0, rounding);
        }
        Assert.InRange(actual.Summary.TotalBoundMeters, 0, 2 * expected.Summary.TotalBoundMeters + rounding);
        SectionGeometryTestSupport.SameIntrinsic(near.Section!.GeometryProperties, far.Section!.GeometryProperties);
    }

    private static (CadSectionImportResult Result, CadMeasuredSection Measured) Import(Action<CadPlacementDocument> draw,
        Func<PlacedEntity, bool>? select = null, bool verified = true)
    {
        var doc = new CadPlacementDocument();
        draw(doc);
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(1e-5), Token);
        var decisions = new CadImportDecisions
        {
            Revision = session.Revision,
            SelectedElements = session.Placement.Entities
                .Where(entity => entity.Source.Geometry is not RawInsert && (select?.Invoke(entity) ?? true))
                .Select(entity => entity.Id).ToImmutableHashSet(),
        };
        var scale = new CadDrawingScale(CadDrawingUnit.Millimeter, 1, 1);
        var tolerances = new CadPreparationTolerances(1e-7, 1e-7);
        var measured = CadSectionMeasurement.ImportAutomatic(session, decisions, scale, tolerances, cancellationToken: Token);
        if (measured.Geometry.Candidate?.Preparation is { } plan)
            measured = CadSectionMeasurement.ImportAutomatic(session, decisions, scale, tolerances,
                new(plan, [.. Enumerable.Range(0, plan.Connections.Items.Length)]), cancellationToken: Token);
        if (verified)
            Assert.True(measured.Status == CadSectionImportStatus.Verified, measured.CoreRefusal ?? string.Join(", ", measured.Geometry.Findings));
        return (measured.Geometry, measured);
    }
}
