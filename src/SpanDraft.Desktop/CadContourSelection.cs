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
    /// The connected components of the examined elements once the <paramref name="joined"/> ends are closed. Every other gap
    /// still ends a chain, so an ambiguous place never pulls foreign elements into the selection.
    /// </summary>
    /// <param name="selected">The examined elements, or null for the whole drawing space.</param>
    internal static IReadOnlyList<CadSourceComponent> Join(CadSourceTopologyResult topology,
        IReadOnlyDictionary<ImportEndpointId, ImportEndpointId> joined, IReadOnlySet<ImportEntityId>? selected = null)
    {
        var known = topology.Components.SelectMany(component => component.Members.Select(member => (Id: member, component.Kind)))
            .Where(member => selected is null || selected.Contains(EntityOf(member.Id))).ToArray();
        var index = new Dictionary<ImportEntityId, int>();
        for (int i = 0; i < known.Length; i++) index[known[i].Id] = i;
        var group = Enumerable.Range(0, known.Length).ToArray();
        var (open, branched) = (new bool[known.Length], new bool[known.Length]);
        foreach (var node in topology.Nodes)
        {
            var ends = node.Endpoints.Where(end => index.ContainsKey(end.Segment)).ToArray();
            if (ends.Length == 0) continue;
            int first = index[ends[0].Segment];
            foreach (var end in ends) group[Root(index[end.Segment])] = Root(first);
            if (ends.Length > 2) branched[first] = true;
            else if (ends.Length == 1)
            {
                if (joined.TryGetValue(ends[0], out var partner) && index.TryGetValue(partner.Segment, out int other)) group[Root(other)] = Root(first);
                else open[first] = true;
            }
        }
        return [.. Enumerable.Range(0, known.Length).GroupBy(Root).Select(members => new CadSourceComponent(
            members.Any(i => branched[i]) ? CadSourceComponentKind.Branched : members.Any(i => open[i]) ? CadSourceComponentKind.OpenChain
                : known[members.Key].Kind == CadSourceComponentKind.IntrinsicallyClosed ? CadSourceComponentKind.IntrinsicallyClosed
                : CadSourceComponentKind.ClosedCycle, [.. members.Select(i => known[i].Id)]))];

        int Root(int i)
        {
            while (group[i] != i)
                i = group[i] = group[group[i]];
            return i;
        }
    }

    internal static ImportEntityId EntityOf(ImportEntityId curve) => new(curve.Entity, curve.Path);

    internal static bool IsClosed(CadSourceComponent component) =>
        component.Kind is CadSourceComponentKind.ClosedCycle or CadSourceComponentKind.IntrinsicallyClosed;
}
