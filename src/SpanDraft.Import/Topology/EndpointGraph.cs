using System.Collections.Immutable;

namespace SpanDraft.Import.Topology;

internal sealed partial class SourceTopologyRun
{
    // Node cost covers the XYZ hash key, node entry, visited workspace and immutable copy.
    // Incidence cost includes both endpoint output and edge indexing with spare capacity.
    private const int NodeCost = 256;
    private const int IncidenceCost = 128;
    private const int ComponentCost = 128;
    private const int EdgeCost = 96;

    private (ImmutableArray<CadSourceNode>, ImmutableArray<CadSourceComponent>) Graph(RawBlockId space)
    {
        var byPoint = new Dictionary<PlacedPoint, int>();
        var nodes = new List<(PlacedPoint Point, List<(ImportEndpointId Id, int Edge)> Ends)>();
        var edges = new List<(ImportEntityId Id, int Start, int End)>();
        foreach (var curve in curves)
        {
            Checkpoint();
            if (!curve.UsableForTopology)
                continue;
            Charge(EdgeCost);
            int start = -1, end = -1;
            if (!curve.IsClosed)
            {
                start = Node(curve.Start!.Value, new(curve.Id, ImportEndpoint.Start));
                end = Node(curve.End!.Value, new(curve.Id, ImportEndpoint.End));
            }
            edges.Add((curve.Id, start, end));
        }

        var components = ImmutableArray.CreateBuilder<CadSourceComponent>();
        var visitedEdges = new bool[edges.Count];
        var visitedNodes = new bool[nodes.Count];
        var pending = new Queue<int>();
        for (int seed = 0; seed < edges.Count; seed++)
        {
            Checkpoint();
            if (visitedEdges[seed])
                continue;
            var edge = edges[seed];
            Charge(ComponentCost);
            if (edge.Start < 0)
            {
                components.Add(new(CadSourceComponentKind.IntrinsicallyClosed, [edge.Id]));
                continue;
            }

            var members = ImmutableArray.CreateBuilder<ImportEntityId>();
            int degreeOne = 0;
            bool branch = false;
            Visit(edge.Start);
            while (pending.TryDequeue(out int nodeIndex))
            {
                Checkpoint();
                var ends = nodes[nodeIndex].Ends;
                degreeOne += ends.Count == 1 ? 1 : 0;
                branch |= ends.Count > 2;
                foreach (var (_, index) in ends)
                {
                    Checkpoint();
                    if (visitedEdges[index])
                        continue;
                    visitedEdges[index] = true;
                    var connected = edges[index];
                    members.Add(connected.Id);
                    Visit(connected.Start);
                    Visit(connected.End);
                }
            }

            var kind = branch ? CadSourceComponentKind.Branched :
                degreeOne == 2 ? CadSourceComponentKind.OpenChain : CadSourceComponentKind.ClosedCycle;
            components.Add(new(kind, members.ToImmutable()));
            if (branch || degreeOne == 2)
                Report(new(branch ? CadSourceIssue.BranchedTopology : CadSourceIssue.OpenChain, space, edge.Id));
        }

        var output = ImmutableArray.CreateBuilder<CadSourceNode>(nodes.Count);
        foreach (var node in nodes)
        {
            Checkpoint();
            var endpoints = ImmutableArray.CreateBuilder<ImportEndpointId>(node.Ends.Count);
            foreach (var (id, _) in node.Ends)
            {
                Checkpoint();
                endpoints.Add(id);
            }
            output.Add(new(node.Point, endpoints.MoveToImmutable()));
        }
        return (output.MoveToImmutable(), components.ToImmutable());

        int Node(PlacedPoint point, ImportEndpointId endpoint)
        {
            Charge(IncidenceCost);
            if (!byPoint.TryGetValue(point, out int index))
            {
                Charge(NodeCost);
                index = nodes.Count;
                nodes.Add((point, []));
                byPoint.Add(point, index);
            }
            nodes[index].Ends.Add((endpoint, edges.Count));
            return index;
        }

        void Visit(int index)
        {
            if (visitedNodes[index])
                return;
            visitedNodes[index] = true;
            pending.Enqueue(index);
        }
    }
}
