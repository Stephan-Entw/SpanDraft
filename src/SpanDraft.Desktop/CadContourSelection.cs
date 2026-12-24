using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>The geometry selection tools of the CAD import workspace. Exactly one is active.</summary>
public enum CadSelectionMode { Element, Contour, OuterBoundary }

/// <summary>
/// Resolves a click with the contour tool from the source connectivity of the drawing space only.
/// No proximity search and no geometric change take part in the selection.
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
