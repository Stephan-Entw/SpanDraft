using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import;

/// <summary>Proves that caller-selected curves in one drawing space share a plane and expresses them in it.</summary>
public static class CadPlaneProjection
{
    /// <summary>
    /// Returns a projection only where all curves belong to the same drawing space and lie in one plane within
    /// the placement roundoff. No coordinate is dropped, snapped or normalized, and the frame does not depend on
    /// the order of the curves.
    /// </summary>
    public static CadPlaneProjectionResult Project(IReadOnlyList<PlacedCurve> curves)
    {
        ArgumentNullException.ThrowIfNull(curves);
        return Planarity.Project(curves);
    }
}

public enum CadPlaneStatus
{
    Projected,
    Empty,
    /// <summary>The selection contains a degenerate curve.</summary>
    DegenerateInput,
    /// <summary>The curves do not determine a single plane.</summary>
    PlaneUndetermined,
    NotCoplanar,
    /// <summary>The roundoff bounds prevent a proof of the plane or its frame.</summary>
    InsufficientPrecision,
    /// <summary>The selection contains curves from different drawing spaces.</summary>
    DifferentDrawingSpaces,
}

public readonly record struct PlaneCoordinate(double X, double Y);

/// <summary>A right-handed orthonormal frame of a plane in drawing-space coordinates.</summary>
public sealed record CadPlaneFrame(PlacedPoint Origin, PlacedVector XAxis, PlacedVector YAxis, PlacedVector Normal);

/// <summary>
/// The curve that prevented a projection. For a geometric distance check, Deviation and Allowance give the
/// distance from the plane and the allowed roundoff. For non-geometric refusals both values are zero and
/// carry no distance information.
/// </summary>
public sealed record CadPlaneEvidence(ImportEntityId Curve, double Deviation, double Allowance);

public sealed class CadPlaneProjectionResult
{
    internal CadPlaneProjectionResult(CadPlaneStatus status, CadPlaneFrame? frame, ImmutableArray<PlanarCurve> curves,
        CadPlaneEvidence? evidence)
    {
        Status = status;
        Frame = frame;
        Curves = curves;
        Evidence = evidence;
    }

    public CadPlaneStatus Status { get; }
    public CadPlaneFrame? Frame { get; }
    /// <summary>The projected curves in the supplied order; empty unless the status is Projected.</summary>
    public ImmutableArray<PlanarCurve> Curves { get; }
    public CadPlaneEvidence? Evidence { get; }
}

public abstract class PlanarCurve
{
    private protected PlanarCurve(PlacedCurve source) => Source = source;

    public PlacedCurve Source { get; }
}

public sealed class PlanarLine : PlanarCurve
{
    internal PlanarLine(PlacedLine source, BoundedPlanePoint start, BoundedPlanePoint end) : base(source)
    {
        StartBounds = start;
        EndBounds = end;
    }

    public PlaneCoordinate Start => StartBounds.Point;
    public PlaneCoordinate End => EndBounds.Point;

    internal BoundedPlanePoint StartBounds { get; }
    internal BoundedPlanePoint EndBounds { get; }
}

/// <summary>The conic of <see cref="PlacedConic"/> expressed in plane coordinates, with the same parameters.</summary>
public sealed class PlanarConic : PlanarCurve
{
    internal PlanarConic(PlacedConic source, BoundedPlanePoint center, BoundedPlanePoint u, BoundedPlanePoint v,
        BoundedPlanePoint? start, BoundedPlanePoint? end) : base(source)
    {
        Center = center.Point;
        U = u.Point;
        V = v.Point;
        StartBounds = start;
        EndBounds = end;
    }

    public PlaneCoordinate Center { get; }
    public PlaneCoordinate U { get; }
    public PlaneCoordinate V { get; }
    public double StartParameter => ((PlacedConic)Source).StartParameter;
    public double Sweep => ((PlacedConic)Source).Sweep;
    public bool IsClosed => ((PlacedConic)Source).IsClosed;
    public double? CircleRadius => ((PlacedConic)Source).CircleRadius;
    public PlaneCoordinate? Start => StartBounds?.Point;
    public PlaneCoordinate? End => EndBounds?.Point;
    /// <summary>Whether increasing the parameter from the start turns counter-clockwise in the plane frame.</summary>
    public bool IsCounterClockwise => (U.X * V.Y - U.Y * V.X > 0) == (Sweep > 0);

    internal BoundedPlanePoint? StartBounds { get; }
    internal BoundedPlanePoint? EndBounds { get; }
}
