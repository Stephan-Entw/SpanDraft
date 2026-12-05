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
    /// Relative resolution assumed for CAD source coordinates, as a fraction of the section extent. CAD kernels and
    /// text exports carry rounding residue far above binary64 roundoff, but far below any drafted dimension.
    /// </summary>
    public const double SourceCoordinateResolution = 9.313225746154785E-10; // 2^-30

    public static ContourSectionDefinition ValidateAndMeasure(CadSectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var geometry = new SectionGeometry(Ring(snapshot.Outer), snapshot.Holes.Select(Ring));
        return new ContourSectionDefinition(geometry, Length.FromMeters(snapshot.Summary.ContourToleranceMeters),
            Length.FromMeters(Deviation(snapshot)));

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

    /// <summary>The certified total contour bound plus the source coordinate resolution, in metres.</summary>
    public static double Deviation(CadSectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        foreach (var segment in snapshot.Outer.Segments.Concat(snapshot.Holes.SelectMany(hole => hole.Segments)))
        {
            Include(snapshot.Points[segment.Start.Value], 0);
            if (segment.Arc is { } arc)
                Include(arc.Center, arc.Radius);
        }
        var extent = Math.Max(maxX - minX, maxY - minY);
        return snapshot.Summary.TotalBoundMeters + SourceCoordinateResolution * extent;

        void Include(CadMeterPoint point, double radius)
        {
            minX = Math.Min(minX, point.X - radius); maxX = Math.Max(maxX, point.X + radius);
            minY = Math.Min(minY, point.Y - radius); maxY = Math.Max(maxY, point.Y + radius);
        }
    }
}
