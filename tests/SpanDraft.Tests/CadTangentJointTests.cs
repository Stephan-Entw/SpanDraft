using System.Collections.Immutable;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// Rounded corners and slots: every line is tangent to an arc at both ends. The conversion to metres rounds the joints, so
/// the second intersection of line and circle falls into the joint and cannot be told apart from it.
/// </summary>
public sealed class CadTangentJointTests
{
    private static readonly double QuarterBulge = Math.Tan(Math.PI / 8);

    // Decimal dimensions as they are drafted; before the correction, most of the upright rows were refused.
    public static TheoryData<double, double, double, double, double, double> Outlines() => new()
    {
        { 0, 0, 60, 40, 5, 0 }, { 12.5, 7.3, 80, 60, 4, 0 }, { 101.27, 33.91, 47.6, 25.2, 3.3, 0 },
        { 150.1, 88.8, 100, 50, 6.35, 0 }, { 0.1, 0.2, 30, 20, 2.5, 0 }, { 12.5, 7.3, 80, 60, 4, 0.3 },
    };

    [Theory]
    [MemberData(nameof(Outlines))]
    public void RoundedRectangleIsImportedWithItsArea(double x, double y, double width, double height, double radius, double turn)
    {
        var section = Import(turn, [
            (x + radius, y, 0), (x + width - radius, y, QuarterBulge), (x + width, y + radius, 0),
            (x + width, y + height - radius, QuarterBulge), (x + width - radius, y + height, 0),
            (x + radius, y + height, QuarterBulge), (x, y + height - radius, 0), (x, y + radius, QuarterBulge)]);
        double area = width * height - (4 - Math.PI) * radius * radius;
        Assert.Equal(area, section.Section!.Area.SquareMillimeters, Allowance(section, 2 * (width + height), area));
    }

    [Theory]
    [MemberData(nameof(Outlines))]
    public void SlotIsImportedWithItsArea(double x, double y, double width, double height, double radius, double turn)
    {
        Assert.True(height > 2 * radius);
        var section = Import(turn, [(x + radius, y, 0), (x + width - radius, y, 1),
            (x + width - radius, y + 2 * radius, 0), (x + radius, y + 2 * radius, 1)]);
        double area = (width - 2 * radius) * 2 * radius + Math.PI * radius * radius;
        Assert.Equal(area, section.Section!.Area.SquareMillimeters, Allowance(section, 2 * width, area));
    }

    [Fact]
    public void AnArcThatRunsBackAcrossItsLineIsStillRefused()
    {
        // The arc turns by 270 degrees and crosses the line it starts from well away from the joint.
        var measured = Measure(0, [(0, 0, 0), (40, 0, Math.Tan(Math.PI * 1.5 / 4)), (30, 10, 0), (0, 10, 0)]);
        Assert.Equal(CadSectionImportStatus.Verified, measured.Status);
        measured = Measure(0, [(0, 0, 0), (40, 0, -Math.Tan(Math.PI * 1.5 / 4)), (30, 10, 0), (0, 10, 0)]);
        Assert.NotEqual(CadSectionImportStatus.Verified, measured.Status);
        Assert.Null(measured.Section);
    }

    // The certified contour error along the boundary, plus rounding.
    private static double Allowance(CadMeasuredSection section, double boundary, double area) =>
        section.Geometry.Snapshot!.Summary.TotalBoundMeters * 1000 * boundary + area * 1e-13;

    private static CadMeasuredSection Import(double turn, (double X, double Y, double Bulge)[] vertices)
    {
        var measured = Measure(turn, vertices);
        Assert.True(measured.Status == CadSectionImportStatus.Verified,
            measured.CoreRefusal ?? string.Join(", ", measured.Geometry.Findings.Select(finding => finding.Issue)));
        return measured;
    }

    private static CadMeasuredSection Measure(double turn, (double X, double Y, double Bulge)[] vertices)
    {
        var token = TestContext.Current.CancellationToken;
        var (sine, cosine) = Math.SinCos(turn);
        var doc = new CadPlacementDocument();
        doc.Add(doc.Model, new RawPolyline(RawPolylineKind.Lightweight, RawFrame.Object, 1, RawField<double>.Stored(0),
            RawField<RawVector>.Stored(new(0, 0, 1)), default, default, default, default, default,
            [.. vertices.Select(v => new RawVertex(new(v.X * cosine - v.Y * sine, v.X * sine + v.Y * cosine, 0), null, 0,
                default, RawField<double>.Stored(v.Bulge), default, default, default))], [], null));
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(1e-5), token);
        return CadSectionMeasurement.ImportAutomatic(session, new CadImportDecisions
        {
            Revision = session.Revision, SelectedElements = session.Placement.Entities.Select(entity => entity.Id).ToImmutableHashSet(),
        }, new CadDrawingScale(CadDrawingUnit.Millimeter, 1, 1), new CadPreparationTolerances(1e-7, 1e-7), cancellationToken: token);
    }
}
