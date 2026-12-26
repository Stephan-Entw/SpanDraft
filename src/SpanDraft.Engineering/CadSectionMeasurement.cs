using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Import;

namespace SpanDraft.Engineering;

public sealed record CadMeasuredSection(
    CadSectionImportResult Geometry, ContourSectionDefinition? Section, string? CoreRefusal)
{
    /// <summary>
    /// The simplified contour the section consists of, or null if it is that of the import. <see cref="Geometry"/> always
    /// describes the import itself, whose elements know their source.
    /// </summary>
    public CadContourSimplification? Simplification { get; init; }

    public CadSectionImportStatus Status => CoreRefusal is null ? Geometry.Status : CadSectionImportStatus.Blocked;
}

public static class CadSectionMeasurement
{
    /// <summary>The largest relative change of a section property that a simplified contour may cause.</summary>
    public const double SimplificationPropertyLimit = 1e-4;

    public static CadMeasuredSection Import(CadImportSession session, CadImportDecisions decisions,
        CancellationToken cancellationToken = default)
    {
        return Measure(CadSectionImport.Derive(session, decisions, cancellationToken), null, false, cancellationToken);
    }

    public static CadMeasuredSection ImportAutomatic(CadImportSession session, CadImportDecisions decisions,
        CadDrawingScale scale, CadPreparationTolerances tolerances, CadPreparationApproval? approval = null,
        IProgress<CadImportPhase>? progress = null, CancellationToken cancellationToken = default) =>
        Measure(CadSectionImport.DeriveAutomatic(session, decisions, scale, tolerances, approval, progress, cancellationToken),
            progress, true, cancellationToken);

    public static CadMeasuredSection ImportAutomatic(CadImportSession session, CadImportDecisions decisions,
        CadPreparationTolerances tolerances, CadPreparationApproval? approval = null,
        IProgress<CadImportPhase>? progress = null, CancellationToken cancellationToken = default) =>
        Measure(CadSectionImport.DeriveAutomatic(session, decisions, tolerances, approval, progress, cancellationToken),
            progress, true, cancellationToken);

    private static CadMeasuredSection Measure(CadSectionImportResult geometry, IProgress<CadImportPhase>? progress,
        bool simplify, CancellationToken cancellationToken)
    {
        if (geometry.Snapshot is not { } snapshot)
            return new(geometry, null, null);
        try
        {
            progress?.Report(CadImportPhase.Core);
            cancellationToken.ThrowIfCancellationRequested();
            var section = ValidateAndMeasure(snapshot);
            cancellationToken.ThrowIfCancellationRequested();
            if (simplify && Simplify(snapshot, section, cancellationToken) is var (simple, simplification))
                return new(geometry, simple, null) { Simplification = simplification };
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
    /// The section with fewer elements, or null if the imported one has to stay: the Core refuses the simplified contour or
    /// it bends differently.
    /// </summary>
    private static (ContourSectionDefinition, CadContourSimplification)? Simplify(CadSectionSnapshot snapshot,
        ContourSectionDefinition section, CancellationToken cancellationToken)
    {
        if (CadContourSimplification.Create(snapshot, cancellationToken) is not { } simplification)
            return null;
        try
        {
            var simple = ValidateAndMeasure(simplification.Snapshot);
            cancellationToken.ThrowIfCancellationRequested();
            return IsEquivalent(section, simple) ? (simple, simplification) : null;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether two contours of one section have the same axes, the same properties within
    /// <see cref="SimplificationPropertyLimit"/> and the same kind of bending in every position a user is likely to choose:
    /// all multiples of 15 degrees and the one that brings the principal axes upright. Area and distance alone do not show
    /// that a contour has lost its symmetry, which couples the bending directions.
    /// </summary>
    internal static bool IsEquivalent(ContourSectionDefinition section, ContourSectionDefinition other)
    {
        var a = section.GeometryProperties;
        var b = other.GeometryProperties;
        double inertia = a.I2.MetersToTheFourth;
        if (!Near(a.Area.SquareMeters, b.Area.SquareMeters, a.Area.SquareMeters) ||
            !Near(a.Iy.MetersToTheFourth, b.Iy.MetersToTheFourth, inertia) ||
            !Near(a.Iz.MetersToTheFourth, b.Iz.MetersToTheFourth, inertia) ||
            !Near(a.Iyz.MetersToTheFourth, b.Iyz.MetersToTheFourth, inertia))
            return false;
        // The moduli of the axes in use contain the distances of the outer fibers.
        foreach (var (axis, simple) in section.Axes.Zip(other.Axes))
        {
            if (axis.AxisDesignation != simple.AxisDesignation ||
                !Near(axis.PositiveSectionModulus.CubicMeters, simple.PositiveSectionModulus.CubicMeters, axis.PositiveSectionModulus.CubicMeters) ||
                !Near(axis.NegativeSectionModulus.CubicMeters, simple.NegativeSectionModulus.CubicMeters, axis.NegativeSectionModulus.CubicMeters))
                return false;
        }
        double upright = Math.Round(-a.PrincipalAxisAngleRadians * 180 / Math.PI, 4);
        return Enumerable.Range(0, 12).Select(step => 15.0 * step).Append(upright).All(degrees =>
        {
            var installation = SectionInstallation.FromRadians(degrees * Math.PI / 180);
            InstalledSectionTensor one = InstalledSectionTensor.For(section, installation), two = InstalledSectionTensor.For(other, installation);
            return one.IsDecoupled == two.IsDecoupled && one.I1 == one.I2 == (two.I1 == two.I2);
        });

        static bool Near(double value, double simple, double reference) => Math.Abs(simple - value) <= SimplificationPropertyLimit * reference;
    }

    /// <summary>
    /// Hands the snapshot geometry to the Core and nothing else. Tolerances and error bounds of the import stay in
    /// <see cref="CadSectionSnapshot.Summary"/>: they describe how far the geometry may be from the drawing, not what the
    /// geometry is, so equal snapshots have equal section properties whatever their import deviation.
    /// </summary>
    /// <remarks>
    /// The Core takes the radius of an arc from its start point. The importer keeps the converted source radius and proves
    /// that every stored endpoint misses it by less than the conversion bound, so both circles lie inside the certified
    /// contour error. The arcs of a simplified contour do the same within its own bound. The check below keeps this
    /// relation explicit.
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
            if (Math.Abs(arc.Radius.Meters - source.Radius) > snapshot.Summary.ConversionBoundMeters + snapshot.Summary.SimplificationBoundMeters)
                throw new InvalidOperationException("The represented arc radius leaves the certified conversion bound.");
            return arc;
        }

        static SectionPoint ToPoint(CadMeterPoint point) => SectionPoint.FromMeters(point.X, point.Y);
    }
}
