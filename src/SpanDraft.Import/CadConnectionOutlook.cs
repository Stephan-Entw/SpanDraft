using System.Collections.Immutable;
using SpanDraft.Import.Placement;
using SpanDraft.Import.Topology;

namespace SpanDraft.Import;

/// <summary>Two free ends that a repair can join, and whether the preparation does so without a decision of the user.</summary>
/// <param name="MayReplaceElement">See <see cref="CadConnectionProposal.MayReplaceElement"/>.</param>
public readonly record struct CadExpectedConnection(ImportEndpointId First, ImportEndpointId Second, bool Unattended, bool MayReplaceElement);

/// <summary>
/// How the preparation would treat the free ends of the examined elements. <see cref="Open"/> names the ends that no repair can
/// join, with the reason.
/// </summary>
public sealed record CadExpectedConnections(ImmutableArray<CadExpectedConnection> Connections,
    ImmutableDictionary<ImportEndpointId, CadOpenEndReason> Open)
{
    public static CadExpectedConnections None { get; } = new([], ImmutableDictionary<ImportEndpointId, CadOpenEndReason>.Empty);
}

/// <summary>
/// Judges the connections of one drawing space before a preparation, by the same search and the same limits. It looks at
/// single connections only: neither the common plane nor the contours are examined, so it never stands for a verified result.
/// The answer for the whole drawing can differ from the one for a selection, because elements outside it count as neighbors.
/// </summary>
public sealed class CadConnectionOutlook
{
    private readonly KeyValuePair<ImportEndpointId, BoundedVector>[] ends;
    private readonly Dictionary<ImportEntityId, PlacedCurve> curves;

    public CadConnectionOutlook(CadImportSession session, CadSourceTopologyResult topology)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(topology);
        curves = session.Placement.Curves.Where(curve => curve.Entity.Space == topology.Space).ToDictionary(curve => curve.Id);
        ends = [.. topology.Nodes.SelectMany(node => node.Endpoints.Select(end => KeyValuePair.Create(end, PointOf(end, node.Point))))];

        BoundedVector PointOf(ImportEndpointId end, PlacedPoint point) => curves.GetValueOrDefault(end.Segment) switch
        {
            PlacedLine line => end.Endpoint == ImportEndpoint.Start ? line.StartBounds : line.EndBounds,
            PlacedConic { Shape: { Start: { } start, End: { } last } } => end.Endpoint == ImportEndpoint.Start ? start : last,
            _ => new(point.X, point.Y, point.Z),
        };
    }

    /// <param name="selected">The elements to prepare, or null for the whole drawing space.</param>
    /// <param name="toleranceMeters">The lesser of the connection and the contour tolerance.</param>
    public CadExpectedConnections Examine(IReadOnlySet<ImportEntityId>? selected, double metersPerDrawingUnit, double toleranceMeters)
    {
        var endpoints = ends.Where(end => selected is null || selected.Contains(new(end.Key.Segment.Entity, end.Key.Segment.Path))).ToDictionary();
        var degrees = endpoints.Values.CountBy(end => end.Point).ToDictionary();
        bool valid = metersPerDrawingUnit > 0 && double.IsFinite(metersPerDrawingUnit) && toleranceMeters > 0 && double.IsFinite(toleranceMeters);
        var found = !valid ? new([], []) : ConnectionSearch.Find(endpoints, degrees, curves.GetValueOrDefault, metersPerDrawingUnit, toleranceMeters, static () => { }, static _ => { });
        var joined = found.Pairs.SelectMany(pair => new[] { pair.First, pair.Second }).ToHashSet();
        return new([.. found.Pairs.Select(pair => new CadExpectedConnection(pair.First, pair.Second,
                CadPreparationTolerances.IsUnattended(pair.BoundMeters, pair.MayReplaceElement), pair.MayReplaceElement))],
            endpoints.Where(end => degrees[end.Value.Point] == 1 && !joined.Contains(end.Key))
                .ToImmutableDictionary(end => end.Key, end => found.Conflicts.GetValueOrDefault(end.Key, CadOpenEndReason.NoPartner)));
    }
}
