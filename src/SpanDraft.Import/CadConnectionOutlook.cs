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
    // Prepared once, because every change of the selection asks again: the nodes in the order of their X coordinates.
    private readonly CadSourceNode[] nodes;
    private readonly int[][] elementsAt;
    private readonly ImportEntityId[] elements;
    private readonly Dictionary<ImportEntityId, PlacedCurve> curves;
    private readonly Dictionary<ImportEndpointId, int> nodeOf = [];
    private readonly PlacedPoint? origin;

    public CadConnectionOutlook(CadImportSession session, CadSourceTopologyResult topology)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(topology);
        origin = session.Placement.LocalOrigin?.Position;
        curves = session.Placement.Curves.Where(curve => curve.Entity.Space == topology.Space).ToDictionary(curve => curve.Id);
        nodes = [.. topology.Nodes.OrderBy(node => node.Point.X)];
        for (int i = 0; i < nodes.Length; i++)
            foreach (var end in nodes[i].Endpoints) nodeOf.Add(end, i);
        var index = new Dictionary<ImportEntityId, int>();
        elementsAt = [.. nodes.Select(node => node.Endpoints.Select(end =>
        {
            var element = new ImportEntityId(end.Segment.Entity, end.Segment.Path);
            if (!index.TryGetValue(element, out int i)) index.Add(element, i = index.Count);
            return i;
        }).ToArray())];
        elements = [.. index.OrderBy(pair => pair.Value).Select(pair => pair.Key)];
    }

    /// <param name="selected">The elements to prepare, or null for the whole drawing space.</param>
    /// <param name="toleranceMeters">The lesser of the connection and the contour tolerance.</param>
    public CadExpectedConnections Examine(IReadOnlySet<ImportEntityId>? selected, double metersPerDrawingUnit, double toleranceMeters)
    {
        var examined = Array.ConvertAll(elements, element => selected is null || selected.Contains(element));
        var degrees = Array.ConvertAll(elementsAt, at => at.Count(i => examined[i]));
        bool valid = metersPerDrawingUnit > 0 && double.IsFinite(metersPerDrawingUnit) && toleranceMeters > 0 && double.IsFinite(toleranceMeters);
        var (pairs, conflicts) = valid ? Search() : new([], []);
        var joined = pairs.SelectMany(pair => new[] { pair.First, pair.Second }).ToHashSet();
        var open = ImmutableDictionary.CreateBuilder<ImportEndpointId, CadOpenEndReason>();
        for (int i = 0; i < nodes.Length; i++)
            if (degrees[i] == 1 && Ends(i).Single() is var end && !joined.Contains(end))
                open.Add(end, conflicts.GetValueOrDefault(end, CadOpenEndReason.NoPartner));
        return new([.. pairs.Select(pair => new CadExpectedConnection(pair.First, pair.Second,
            CadPreparationTolerances.IsUnattended(pair.BoundMeters, pair.MayReplaceElement), pair.MayReplaceElement))], open.ToImmutable());

        IReadOnlyList<ImportEndpointId> EndsAt(int node) => degrees[node] == nodes[node].Endpoints.Length ? nodes[node].Endpoints : [.. Ends(node)];

        IEnumerable<ImportEndpointId> Ends(int node) => nodes[node].Endpoints.Where((_, i) => examined[elementsAt[node][i]]);

        // Most free ends have nothing near them. Only the others need the exact search, together with what lies there.
        ConnectionSearch.Result Search()
        {
            double tolerance = toleranceMeters / metersPerDrawingUnit;
            var near = new bool[nodes.Length];
            for (int i = 0; i < nodes.Length; i++)
            {
                if (degrees[i] != 1) continue;
                var at = nodes[i].Point;
                // Wide enough for every rounding of the exact search, which decides.
                double largest = Math.Max(Math.Max(Math.Abs(at.X), Math.Abs(at.Y)), Math.Abs(at.Z));
                double reach = tolerance * (1 + 1e-6) + 64 * (Math.BitIncrement(largest) - largest);
                foreach (int step in (ReadOnlySpan<int>)[-1, 1])
                    for (int j = i + step; j >= 0 && j < nodes.Length && Math.Abs(nodes[j].Point.X - at.X) <= reach; j += step)
                        if (degrees[j] > 0 && Math.Abs(nodes[j].Point.Y - at.Y) <= reach && Math.Abs(nodes[j].Point.Z - at.Z) <= reach)
                            near[i] = near[j] = true;
            }
            var close = Enumerable.Range(0, nodes.Length).Where(i => near[i]).ToArray();
            return ConnectionSearch.Find(close.SelectMany(Ends).ToDictionary(end => end, PointOf), end => EndsAt(nodeOf[end]),
                PointOf, curves.GetValueOrDefault, origin, metersPerDrawingUnit, toleranceMeters, static () => { }, static _ => { });
        }
    }

    private BoundedVector PointOf(ImportEndpointId end) => curves.GetValueOrDefault(end.Segment) switch
    {
        PlacedLine line => end.Endpoint == ImportEndpoint.Start ? line.StartBounds : line.EndBounds,
        PlacedConic { Shape: { Start: { } start, End: { } last } } => end.Endpoint == ImportEndpoint.Start ? start : last,
        _ => Exact(nodes[nodeOf[end]].Point),
    };

    private static BoundedVector Exact(PlacedPoint point) => new(point.X, point.Y, point.Z);
}
