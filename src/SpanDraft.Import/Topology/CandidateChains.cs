using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun
{
    private (ImmutableArray<CadSourceNode>, ImmutableArray<CadCandidateChain>) BuildChains()
    {
        var (nodes, components) = EndpointGraph.Build(Edges(), preview: false, Check, Charge);
        if (decisions.OuterBoundarySource is { } outer && !components.Any(c =>
            c.Kind is CadSourceComponentKind.OpenChain or CadSourceComponentKind.Branched))
            (nodes, components) = ScopeClosedComponents(outer, nodes, components);
        foreach (var component in components)
        {
            if (component.Kind == CadSourceComponentKind.Branched)
                Report(new(CadCandidateIssue.BranchedTopology, component.Seed));
            else if (component.Kind == CadSourceComponentKind.OpenChain)
                Report(new(CadCandidateIssue.OpenChain, component.Seed, First: component.OpenStart));
        }
        return (nodes, [.. components.Select(c => new CadCandidateChain(c.Kind, c.Steps))]);

        IEnumerable<EndpointGraph.EdgeInput> Edges()
        {
            foreach (var curve in selected)
                yield return curve.Source.IsClosed ? new(curve.Id, null, null, null) :
                    new(curve.Id, null, endpoints[new(curve.Id, ImportEndpoint.Start)].Point,
                        endpoints[new(curve.Id, ImportEndpoint.End)].Point);
            foreach (var gap in gaps)
                yield return new(null, gap.Id, gap.Start, gap.End);
        }
    }

    private (ImmutableArray<CadSourceNode>, ImmutableArray<EndpointGraph.Component>) ScopeClosedComponents(
        ImportEntityId outer, ImmutableArray<CadSourceNode> nodes, ImmutableArray<EndpointGraph.Component> components)
    {
        int outerIndex = -1;
        Charge(128L * components.Length);
        var boxes = new Box[components.Length];
        var world = new Planarity.ProvedFrame(default,
            new ObjectBasis(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)));
        for (int i = 0; i < components.Length; i++)
        {
            Box? box = null;
            foreach (var step in components[i].Steps)
            {
                Check();
                if (step.Curve is not { } id)
                    continue; // a bridge lies between existing endpoint coordinates
                if (id == outer)
                    outerIndex = i;
                var bounds = Bounds(curves[id], world, repaired: true);
                box = box is { } previous ? previous.Union(bounds) : bounds;
            }
            boxes[i] = box!.Value;
        }

        if (outerIndex < 0 || !boxes[outerIndex].IsFinite)
            return (nodes, components);
        var scope = boxes[outerIndex];
        var excluded = new HashSet<ImportEntityId>();
        var kept = ImmutableArray.CreateBuilder<EndpointGraph.Component>();
        for (int i = 0; i < components.Length; i++)
        {
            Check();
            var other = boxes[i];
            var component = components[i];
            if (!other.IsFinite || !scope.FootprintSeparate(other) || component.Steps.Any(s =>
                s.Gap is not null || s.Curve is { } id && movedCurves.Contains(id)))
            {
                kept.Add(component);
                continue;
            }
            foreach (var step in component.Steps)
            {
                Check();
                Charge(96);
                var id = step.Curve!.Value;
                excluded.Add(id);
                endpoints.Remove(new(id, ImportEndpoint.Start));
                endpoints.Remove(new(id, ImportEndpoint.End));
            }
        }
        if (excluded.Count == 0)
            return (nodes, components);

        var remainingEntities = new HashSet<ImportEntityId>();
        selected.RemoveAll(view => excluded.Contains(view.Id));
        foreach (var view in selected)
        {
            Check();
            if (remainingEntities.Add(view.Source.Entity.Id))
                Charge(96);
        }
        for (int i = 0; i < elements.Count; i++)
        {
            Check();
            var item = elements[i];
            if (item.Selection == CadCandidateSelection.Selected && !remainingEntities.Contains(item.Id))
                elements[i] = item with { Selection = CadCandidateSelection.Excluded };
        }
        return ([.. nodes.Where(n => !excluded.Contains(n.Endpoints[0].Segment))], kept.ToImmutable());
    }
}
