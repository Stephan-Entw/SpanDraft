using System.Collections.Immutable;

namespace SpanDraft.Import.Topology;

internal static class EndpointGraph
{
    internal readonly record struct EdgeInput(ImportEntityId? Curve, CadGapId? Gap, PlacedPoint? Start, PlacedPoint? End);
    internal sealed record Component(CadSourceComponentKind Kind, ImportEntityId? Seed,
        ImportEndpointId? OpenStart, ImmutableArray<ImportEntityId> Members, ImmutableArray<CadChainStep> Steps);

    private static readonly SourceTopologyRun.SourceIdOrder SourceOrder = new();

    private sealed class Joint
    {
        internal readonly List<ImportEndpointId> Endpoints = [];
        internal readonly List<int> Edges = [];
        internal bool Visited;
    }

    private sealed record ChainEdge(ImportEntityId? Curve, CadGapId? Gap, Joint? Start, Joint? End)
    {
        internal CadChainStep Step(bool reversed) => new(Curve, Gap, reversed);
    }

    internal static (ImmutableArray<CadSourceNode> Nodes, ImmutableArray<Component> Components) Build(
        IEnumerable<EdgeInput> input, bool preview, Action check, Action<long> charge)
    {
        var joints = new Dictionary<PlacedPoint, Joint>();
        var pointOrder = new List<PlacedPoint>();
        var edges = new List<ChainEdge>();
        foreach (var edge in input)
        {
            check();
            charge(preview ? 96 : 320); // edge, traversal and publication
            edges.Add(edge.Start is null ? new(edge.Curve, null, null, null) :
                new(edge.Curve, edge.Gap, Add(edge.Start.Value, ImportEndpoint.Start, edge),
                    Add(edge.End!.Value, ImportEndpoint.End, edge)));
        }

        var components = ImmutableArray.CreateBuilder<Component>();
        var pending = new Queue<Joint>();
        var seen = new bool[edges.Count];
        for (int seed = 0; seed < edges.Count; seed++)
        {
            check();
            if (seen[seed])
                continue;
            if (preview)
                charge(128); // component and membership storage
            var edge = edges[seed];
            if (edge.Start is null)
            {
                components.Add(new(CadSourceComponentKind.IntrinsicallyClosed, edge.Curve, null,
                    preview ? [edge.Curve!.Value] : [], preview ? [] : [edge.Step(false)]));
                continue;
            }

            int count = 0, smallestCurve = seed;
            var members = preview ? ImmutableArray.CreateBuilder<ImportEntityId>() : null;
            Joint? openStart = null;
            bool branched = false;
            Visit(edge.Start);
            while (pending.TryDequeue(out var joint))
            {
                check();
                branched |= joint.Edges.Count > 2;
                if (joint.Edges.Count == 1 && (openStart is null ||
                    CompareEndpoints(joint.Endpoints[0], openStart.Endpoints[0]) < 0))
                    openStart = joint;
                foreach (int i in joint.Edges)
                {
                    check();
                    if (seen[i])
                        continue;
                    seen[i] = true;
                    count++;
                    if (members is not null)
                        members.Add(edges[i].Curve!.Value);
                    if (edges[i].Curve is { } current && SourceOrder.Compare(current, edges[smallestCurve].Curve!.Value) < 0)
                        smallestCurve = i;
                    Visit(edges[i].Start!);
                    Visit(edges[i].End!);
                }
            }

            var kind = branched ? CadSourceComponentKind.Branched :
                openStart is null ? CadSourceComponentKind.ClosedCycle : CadSourceComponentKind.OpenChain;
            if (branched || preview)
            {
                components.Add(new(kind, edge.Curve, openStart?.Endpoints[0], members?.ToImmutable() ?? [], []));
                continue;
            }

            var start = openStart ?? edges[smallestCurve].Start!;
            int currentEdge = openStart is null ? smallestCurve : start.Edges[0];
            var steps = ImmutableArray.CreateBuilder<CadChainStep>(count);
            for (int i = 0; i < count; i++)
            {
                check();
                var current = edges[currentEdge];
                bool reversed = !ReferenceEquals(current.Start, start);
                steps.Add(current.Step(reversed));
                start = reversed ? current.Start! : current.End!;
                if (start.Edges.Count == 2)
                    currentEdge = start.Edges[0] == currentEdge ? start.Edges[1] : start.Edges[0];
            }
            components.Add(new(kind, edge.Curve, openStart?.Endpoints[0], [], steps.MoveToImmutable()));
        }

        var nodes = ImmutableArray.CreateBuilder<CadSourceNode>(pointOrder.Count);
        foreach (var point in pointOrder)
        {
            check();
            nodes.Add(new(point, [.. joints[point].Endpoints]));
        }
        return (nodes.MoveToImmutable(), components.ToImmutable());

        Joint Add(PlacedPoint point, ImportEndpoint endpoint, EdgeInput edge)
        {
            charge(128);
            if (!joints.TryGetValue(point, out var joint))
            {
                charge(256);
                joints.Add(point, joint = new Joint());
                pointOrder.Add(point);
            }
            if (edge.Curve is { } id)
                joint.Endpoints.Add(new(id, endpoint));
            joint.Edges.Add(edges.Count);
            return joint;
        }

        void Visit(Joint joint)
        {
            if (joint.Visited)
                return;
            joint.Visited = true;
            pending.Enqueue(joint);
        }
    }

    private static int CompareEndpoints(ImportEndpointId first, ImportEndpointId second)
    {
        int compare = SourceOrder.Compare(first.Segment, second.Segment);
        return compare == 0 ? first.Endpoint.CompareTo(second.Endpoint) : compare;
    }
}
