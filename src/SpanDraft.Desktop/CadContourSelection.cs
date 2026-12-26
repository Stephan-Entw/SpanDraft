using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>
/// The tools of the CAD import workspace: three select geometry, two draw what a contour lacks, and two turn the drawing until a
/// picked edge is level or upright. Exactly one is active.
/// </summary>
public enum CadImportTool { Element, Contour, Line, Arc, Level, Upright, MeasurePoints, MeasureLine, MeasureRadius }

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

    internal static ImportEntityId EntityOf(ImportEntityId curve) => new(curve.Entity, curve.Path);

    internal static bool IsClosed(CadSourceComponent component) =>
        component.Kind is CadSourceComponentKind.ClosedCycle or CadSourceComponentKind.IntrinsicallyClosed;
}
