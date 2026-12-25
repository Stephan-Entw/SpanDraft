using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>A drawing space with the connections of its elements as they were drawn.</summary>
internal sealed class CadConnectedSpace(CadImportSession session, CadSourceTopologyResult topology)
{
    private readonly CadConnectionOutlook outlook = new(session, topology);

    internal CadSourceTopologyResult Topology => topology;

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
            CadContourSelection.Join(topology, joined, elements));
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
