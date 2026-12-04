using System.Collections.Immutable;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun
{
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

    private (ImmutableArray<CadSourceNode>, ImmutableArray<CadCandidateChain>) BuildChains()
    {
        var joints = new Dictionary<PlacedPoint, Joint>();
        var pointOrder = new List<PlacedPoint>();
        var edges = new List<ChainEdge>();
        foreach (var curve in selected)
        {
            Check();
            Charge(320); // edge, component traversal and ordered publication
            if (curve.Source.IsClosed)
                edges.Add(new(curve.Id, null, null, null));
            else
                edges.Add(new(curve.Id, null, Add(new(curve.Id, ImportEndpoint.Start)),
                    Add(new(curve.Id, ImportEndpoint.End))));
        }
        foreach (var gap in gaps)
        {
            Check();
            Charge(256);
            var start = joints[gap.Start];
            var end = joints[gap.End];
            start.Edges.Add(edges.Count);
            end.Edges.Add(edges.Count);
            edges.Add(new(null, gap.Id, start, end));
        }

        var chains = ImmutableArray.CreateBuilder<CadCandidateChain>();
        var pending = new Queue<Joint>();
        var seen = new bool[edges.Count];
        for (int seed = 0; seed < edges.Count; seed++)
        {
            Check();
            if (seen[seed])
                continue;
            var edge = edges[seed];
            if (edge.Start is null)
            {
                chains.Add(new(CadSourceComponentKind.IntrinsicallyClosed, [edge.Step(false)]));
                continue;
            }

            int count = 0, smallestCurve = seed;
            Joint? openStart = null;
            bool branched = false;
            Visit(edge.Start);
            while (pending.TryDequeue(out var joint))
            {
                Check();
                branched |= joint.Edges.Count > 2;
                if (joint.Edges.Count == 1 && (openStart is null ||
                    CompareEndpoints(joint.Endpoints[0], openStart.Endpoints[0]) < 0))
                    openStart = joint;
                foreach (int i in joint.Edges)
                {
                    Check();
                    if (seen[i])
                        continue;
                    seen[i] = true;
                    count++;
                    if (edges[i].Curve is { } current && SourceOrder.Compare(current, edges[smallestCurve].Curve!.Value) < 0)
                        smallestCurve = i;
                    Visit(edges[i].Start!);
                    Visit(edges[i].End!);
                }
            }

            if (branched)
            {
                Report(new(CadCandidateIssue.BranchedTopology, edge.Curve));
                chains.Add(new(CadSourceComponentKind.Branched, []));
                continue;
            }

            var start = openStart ?? edges[smallestCurve].Start!;
            int currentEdge = openStart is null ? smallestCurve : start.Edges[0];
            var steps = ImmutableArray.CreateBuilder<CadChainStep>(count);
            for (int i = 0; i < count; i++)
            {
                Check();
                var current = edges[currentEdge];
                bool reversed = !ReferenceEquals(current.Start, start);
                steps.Add(current.Step(reversed));
                start = reversed ? current.Start! : current.End!;
                if (start.Edges.Count == 2)
                    currentEdge = start.Edges[0] == currentEdge ? start.Edges[1] : start.Edges[0];
            }
            if (openStart is not null)
                Report(new(CadCandidateIssue.OpenChain, edge.Curve, First: openStart.Endpoints[0]));
            chains.Add(new(openStart is null ? CadSourceComponentKind.ClosedCycle :
                CadSourceComponentKind.OpenChain, steps.MoveToImmutable()));
        }

        var nodes = ImmutableArray.CreateBuilder<CadSourceNode>(pointOrder.Count);
        foreach (var point in pointOrder)
        {
            Check();
            nodes.Add(new(point, [.. joints[point].Endpoints]));
        }
        return (nodes.MoveToImmutable(), chains.ToImmutable());

        Joint Add(ImportEndpointId id)
        {
            Charge(128); // endpoint incidence, node worklist and publication slots
            var point = endpoints[id].Point;
            if (!joints.TryGetValue(point, out var joint))
            {
                Charge(256);
                joints.Add(point, joint = new Joint());
                pointOrder.Add(point);
            }
            joint.Endpoints.Add(id);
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
}
