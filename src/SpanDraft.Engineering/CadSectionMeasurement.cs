using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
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
        return Measure(CadSectionImport.Derive(session, decisions, cancellationToken), null, cancellationToken);
    }

    public static CadMeasuredSection ImportAutomatic(CadImportSession session, CadImportDecisions decisions,
        CadDrawingScale scale, CadPreparationTolerances tolerances, CadPreparationApproval? approval = null,
        IProgress<CadImportPhase>? progress = null, CancellationToken cancellationToken = default) =>
        Measure(CadSectionImport.DeriveAutomatic(session, decisions, scale, tolerances, approval, progress, cancellationToken),
            progress, cancellationToken);

    public static CadMeasuredSection ImportAutomatic(CadImportSession session, CadImportDecisions decisions,
        CadPreparationTolerances tolerances, CadPreparationApproval? approval = null,
        IProgress<CadImportPhase>? progress = null, CancellationToken cancellationToken = default) =>
        Measure(CadSectionImport.DeriveAutomatic(session, decisions, tolerances, approval, progress, cancellationToken),
            progress, cancellationToken);

    private static CadMeasuredSection Measure(CadSectionImportResult geometry, IProgress<CadImportPhase>? progress,
        CancellationToken cancellationToken)
    {
        if (geometry.Snapshot is not { } snapshot)
            return new(geometry, null, null);
        try
        {
            progress?.Report(CadImportPhase.Core);
            cancellationToken.ThrowIfCancellationRequested();
            var section = ValidateAndMeasure(snapshot);
            cancellationToken.ThrowIfCancellationRequested();
            return new(geometry, section, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(CadSectionImport.DeriveCancelled(), null, null);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return new(geometry, null, exception.Message);
        }
    }

    /// <summary>
    /// Hands the snapshot geometry to the Core and nothing else. Tolerances and error bounds of the import stay in
    /// <see cref="CadSectionSnapshot.Summary"/>: they describe how far the geometry may be from the drawing, not what the
    /// geometry is, so equal snapshots have equal section properties whatever their import deviation.
    /// </summary>
    /// <remarks>
    /// The Core takes the radius of an arc from its start point. The importer keeps the converted source radius and proves
    /// that every stored endpoint misses it by less than the conversion bound, so both circles lie inside the certified
    /// contour error. The check below keeps this relation explicit.
    /// </remarks>
    /// <exception cref="ArgumentException">The Core does not accept the geometry.</exception>
    /// <exception cref="InvalidOperationException">An arc leaves the certified contour error.</exception>
    public static ContourSectionDefinition ValidateAndMeasure(CadSectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new(new SectionGeometry(Ring(snapshot.Outer), snapshot.Holes.Select(Ring)));

        SectionContour Ring(CadMeterRing ring) => new(ring.Segments.Select(ToSegment));

        SectionSegment ToSegment(CadMeterSegment segment)
        {
            var start = ToPoint(snapshot.Points[segment.Start.Value]);
            var end = ToPoint(snapshot.Points[segment.End.Value]);
            if (segment.Arc is not { } source)
                return new SectionLine(start, end);
            var arc = new SectionArc(ToPoint(source.Center), start, end,
                source.Counterclockwise ? ArcDirection.Counterclockwise : ArcDirection.Clockwise);
            if (Math.Abs(arc.Radius.Meters - source.Radius) > snapshot.Summary.ConversionBoundMeters)
                throw new InvalidOperationException("The represented arc radius leaves the certified conversion bound.");
            return arc;
        }

        static SectionPoint ToPoint(CadMeterPoint point) => SectionPoint.FromMeters(point.X, point.Y);
    }
}
