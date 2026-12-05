using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Units;
using SpanDraft.Import;

namespace SpanDraft.Engineering;

public sealed record CadMeasuredSection(
    CadSectionImportResult Geometry, ContourSectionDefinition? Section, string? CoreRefusal)
{
    public CadSectionImportStatus Status => CoreRefusal is null ? Geometry.Status : CadSectionImportStatus.Blocked;
}

public static class CadSectionMeasurement
{
    public static CadMeasuredSection Import(CadImportSession session, CadImportDecisions decisions,
        CancellationToken cancellationToken = default)
    {
        var geometry = CadSectionImport.Derive(session, decisions, cancellationToken);
        if (geometry.Snapshot is not { } snapshot)
            return new(geometry, null, null);
        try
        {
            return new(geometry, ValidateAndMeasure(snapshot), null);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return new(geometry, null, exception.Message);
        }
    }

    public static ContourSectionDefinition ValidateAndMeasure(CadSectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var geometry = new SectionGeometry(Ring(snapshot.Outer), snapshot.Holes.Select(Ring));
        return new ContourSectionDefinition(geometry, Length.FromMeters(snapshot.Summary.ContourToleranceMeters));

        SectionContour Ring(CadMeterRing ring) => new(ring.Segments.Select(ToSegment));

        SectionSegment ToSegment(CadMeterSegment segment)
        {
            var start = ToPoint(snapshot.Points[segment.Start.Value]);
            var end = ToPoint(snapshot.Points[segment.End.Value]);
            return segment.Arc is { } arc
                ? new SectionArc(ToPoint(arc.Center), start, end,
                    arc.Counterclockwise ? ArcDirection.Counterclockwise : ArcDirection.Clockwise, Length.FromMeters(arc.Radius))
                : new SectionLine(start, end);
        }

        static SectionPoint ToPoint(CadMeterPoint point) => SectionPoint.FromMeters(point.X, point.Y);
    }
}
