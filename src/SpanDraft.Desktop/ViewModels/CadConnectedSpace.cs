using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>A drawing space with the connections of its elements as they were drawn.</summary>
internal sealed class CadConnectedSpace
{
    private readonly CadConnectionOutlook outlook;
    // The connected curves and, for each node, the curves that end there. Prepared once, because every click asks for them.
    private readonly (ImportEntityId Id, ImportEntityId Entity, CadSourceComponentKind Kind)[] members;
    private readonly Dictionary<ImportEntityId, int> index = [];
    private readonly int[][] membersAt;

    internal CadConnectedSpace(CadImportSession session, CadSourceTopologyResult topology, CadProfileAreas? areas = null)
    {
        (Topology, Areas) = (topology, areas);
        outlook = new(session, topology);
        members = [.. topology.Components.SelectMany(component => component.Members.Select(id => (id, CadContourSelection.EntityOf(id), component.Kind)))];
        for (int i = 0; i < members.Length; i++) index[members[i].Id] = i;
        membersAt = [.. topology.Nodes.Select(node => node.Endpoints.Select(end => index.GetValueOrDefault(end.Segment, -1)).ToArray())];
    }

    internal CadSourceTopologyResult Topology { get; }
    /// <summary>What a click on an area selects, or null in a drawing without areas.</summary>
    internal CadProfileAreas? Areas { get; }

    /// <summary>
    /// What the next preparation will do with the gaps between the given elements, or in the whole space without them.
    /// <paramref name="decided"/> tells what the user has already decided about two ends.
    /// </summary>
    internal CadJudgedConnections Judge(IReadOnlySet<ImportEntityId>? elements, double metersPerDrawingUnit, double toleranceMeters,
        Func<ImportEndpointId, ImportEndpointId, bool?> decided)
    {
        var expected = outlook.Examine(elements, metersPerDrawingUnit, toleranceMeters);
        var joined = new Dictionary<ImportEndpointId, ImportEndpointId>();
        var open = expected.Open.ToDictionary();
        foreach (var gap in expected.Connections)
        {
            var decision = decided(gap.First, gap.Second);
            if (decision ?? gap.Unattended)
                (joined[gap.First], joined[gap.Second]) = (gap.Second, gap.First);
            else
                open[gap.First] = open[gap.Second] = decision == false ? CadOpenEndReason.Excluded : CadOpenEndReason.DecisionRequired;
        }
        return new(joined, open, expected.Connections.Where(gap => gap.MayReplaceElement).SelectMany(gap => new[] { gap.First, gap.Second }).ToHashSet(),
            Join(joined, elements));
    }

    // The connected components of the examined elements once the joined ends are closed. Every other gap still ends a chain, so
    // an ambiguous place never pulls foreign elements into the selection.
    private CadSourceComponent[] Join(Dictionary<ImportEndpointId, ImportEndpointId> joined, IReadOnlySet<ImportEntityId>? elements)
    {
        var examined = Array.ConvertAll(members, member => elements is null || elements.Contains(member.Entity));
        var group = Enumerable.Range(0, members.Length).ToArray();
        var (open, branched) = (new bool[members.Length], new bool[members.Length]);
        for (int n = 0; n < membersAt.Length; n++)
        {
            int count = 0, first = -1, at = -1;
            for (int i = 0; i < membersAt[n].Length; i++)
            {
                int member = membersAt[n][i];
                if (member < 0 || !examined[member]) continue;
                if (count++ == 0) (first, at) = (member, i);
                else group[Root(member)] = Root(first);
            }
            if (count > 2) branched[first] = true;
            else if (count == 1)
            {
                if (joined.Count > 0 && joined.TryGetValue(Topology.Nodes[n].Endpoints[at], out var partner) && index.TryGetValue(partner.Segment, out int other))
                    group[Root(other)] = Root(first);
                else open[first] = true;
            }
        }
        return [.. Enumerable.Range(0, members.Length).Where(i => examined[i]).GroupBy(Root).Select(chain => new CadSourceComponent(
            chain.Any(i => branched[i]) ? CadSourceComponentKind.Branched : chain.Any(i => open[i]) ? CadSourceComponentKind.OpenChain
                : members[chain.Key].Kind == CadSourceComponentKind.IntrinsicallyClosed ? CadSourceComponentKind.IntrinsicallyClosed
                : CadSourceComponentKind.ClosedCycle, [.. chain.Select(i => members[i].Id)]))];

        int Root(int i)
        {
            while (group[i] != i)
                i = group[i] = group[group[i]];
            return i;
        }
    }
}

/// <param name="Joined">The ends the next preparation joins without another question, each with its partner.</param>
/// <param name="Open">All other free ends, with the reason why they stay open.</param>
/// <param name="Beside">Ends whose elements run closely beside each other, so that an element can be missing between them.</param>
/// <param name="Components">The connected elements once the joined ends are closed.</param>
internal sealed record CadJudgedConnections(IReadOnlyDictionary<ImportEndpointId, ImportEndpointId> Joined,
    IReadOnlyDictionary<ImportEndpointId, CadOpenEndReason> Open, IReadOnlySet<ImportEndpointId> Beside, IReadOnlyList<CadSourceComponent> Components)
{
    internal static CadJudgedConnections None { get; } = new(new Dictionary<ImportEndpointId, ImportEndpointId>(),
        new Dictionary<ImportEndpointId, CadOpenEndReason>(), new HashSet<ImportEndpointId>(), []);
}
