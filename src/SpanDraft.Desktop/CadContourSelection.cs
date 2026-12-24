using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>The tools of the CAD import workspace: three select geometry, two draw what a contour lacks. Exactly one is active.</summary>
public enum CadImportTool { Element, Contour, OuterBoundary, Line, Arc }

/// <summary>
/// Resolves a click with the contour tool from the source connectivity of the drawing space. Gaps that the preparation
/// closes by itself do not end a contour. The selection never changes geometry, and the preparation decides on its own.
/// </summary>
internal static class CadContourSelection
{
    /// <summary>
    /// The entities of the one unbranched component that contains <paramref name="curve"/>: a closed
    /// contour or an open chain. A branched, missing or ambiguous component falls back to the clicked element.
    /// </summary>
    internal static IReadOnlyList<ImportEntityId> Resolve(IReadOnlyList<CadSourceComponent> components,
        ImportEntityId curve, ImportEntityId entity)
    {
        var owners = components.Where(component => component.Members.Contains(curve)).Take(2).ToArray();
        if (owners is not [{ Kind: CadSourceComponentKind.ClosedCycle or CadSourceComponentKind.IntrinsicallyClosed
            or CadSourceComponentKind.OpenChain } owner])
            return [entity];
        var entities = owner.Members.Select(EntityOf).Distinct().ToArray();
        return entities.Contains(entity) ? entities : [entity];
    }

    /// <summary>
    /// The components with their chains joined across gaps of up to <paramref name="tolerance"/> drawing units, by the rule of
    /// the preparation: both ends are free, each is the only point near the other, and both elements can be repaired. Every
    /// other gap still ends a chain, so an ambiguous place never pulls foreign elements into the selection.
    /// </summary>
    internal static IReadOnlyList<CadSourceComponent> Bridge(CadSourceTopologyResult topology, double tolerance,
        Func<ImportEntityId, bool> repairable)
    {
        if (!(tolerance > 0))
            return topology.Components;
        var nodes = topology.Nodes.OrderBy(node => node.Point.X).ToArray();
        var partner = Enumerable.Repeat(-1, nodes.Length).ToArray();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].Endpoints.Length != 1) continue;
            int near = 0;
            foreach (int step in (ReadOnlySpan<int>)[-1, 1])
                for (int j = i + step; near < 2 && j >= 0 && j < nodes.Length && Math.Abs(nodes[j].Point.X - nodes[i].Point.X) <= tolerance; j += step)
                    if (Distance(nodes[i].Point, nodes[j].Point) <= tolerance)
                        (near, partner[i]) = (near + 1, j);
            if (near != 1) partner[i] = -1;
        }

        var component = new Dictionary<ImportEntityId, int>();
        for (int i = 0; i < topology.Components.Length; i++)
            foreach (var member in topology.Components[i].Members)
                component[member] = i;
        var group = Enumerable.Range(0, topology.Components.Length).ToArray();
        var joints = new int[group.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            int j = partner[i];
            if (j <= i || partner[j] != i) continue;
            var (first, second) = (nodes[i].Endpoints[0].Segment, nodes[j].Endpoints[0].Segment);
            if (first == second || !repairable(first) || !repairable(second) ||
                !component.TryGetValue(first, out int a) || !component.TryGetValue(second, out int b) ||
                topology.Components[a].Kind != CadSourceComponentKind.OpenChain || topology.Components[b].Kind != CadSourceComponentKind.OpenChain)
                continue;
            joints[a]++;
            group[Root(b)] = Root(a);
        }

        // A group of n open chains has 2n ends, so it is closed exactly if n gaps join them.
        return [.. Enumerable.Range(0, group.Length).GroupBy(Root).Select(chains =>
        {
            int gaps = chains.Sum(i => joints[i]);
            return gaps == 0 ? topology.Components[chains.Key] : new CadSourceComponent(
                gaps == chains.Count() ? CadSourceComponentKind.ClosedCycle : CadSourceComponentKind.OpenChain,
                [.. chains.SelectMany(i => topology.Components[i].Members)]);
        })];

        int Root(int i)
        {
            while (group[i] != i)
                i = group[i] = group[group[i]];
            return i;
        }

        static double Distance(PlacedPoint a, PlacedPoint b) =>
            Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
    }

    internal static ImportEntityId EntityOf(ImportEntityId curve) => new(curve.Entity, curve.Path);

    /// <summary>Closed contours whose every source element is selected.</summary>
    internal static int CompleteContours(IReadOnlyList<CadSourceComponent> components, IReadOnlySet<ImportEntityId> selected) =>
        components.Count(component => component.Kind is CadSourceComponentKind.ClosedCycle or CadSourceComponentKind.IntrinsicallyClosed
            && component.Members.All(member => selected.Contains(EntityOf(member))));

    /// <summary>
    /// Source nodes where exactly one endpoint of the selected elements ends: open ends of the selection
    /// that follow from the existing connectivity analysis without an import run.
    /// </summary>
    internal static PlacedPoint[] OpenEnds(IReadOnlyList<CadSourceNode> nodes, IReadOnlySet<ImportEntityId> selected) =>
        selected.Count == 0 ? [] : nodes
            .Where(node => node.Endpoints.Count(endpoint => selected.Contains(EntityOf(endpoint.Segment))) == 1)
            .Select(node => node.Point).ToArray();
}
