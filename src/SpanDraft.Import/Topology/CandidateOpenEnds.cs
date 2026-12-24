using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun
{
    /// <summary>
    /// Why the remaining ends of the automatic preparation are open. The nearest other open end only describes the gap; it
    /// takes no part in any repair.
    /// </summary>
    private ImmutableArray<CadOpenEnd> FindOpenEnds(ImmutableArray<CadSourceNode> nodes)
    {
        var open = nodes.Where(node => node.Endpoints.Length == 1).Select(node => (Id: node.Endpoints[0], node.Point))
            .OrderBy(end => end.Point.X).ThenBy(end => end.Id, Comparer<ImportEndpointId>.Create(CompareEndpoints)).ToArray();
        if (open.Length == 0)
            return [];
        Charge(256L * open.Length);
        double? scale = decisions.Scale is { } confirmed && Positive(confirmed.MetersPerDrawingUnit) ? confirmed.MetersPerDrawingUnit : null;
        var approval = decisions.AutomaticPreparation!.Approval;
        var repairs = new Dictionary<ImportEndpointId, CadOpenEndReason>();
        var proposals = connectionProposals?.Items ?? [];
        for (int i = 0; i < proposals.Length; i++)
        {
            Check();
            Charge(192);
            var reason = approval is null && !proposals[i].Unattended ? CadOpenEndReason.DecisionRequired :
                approval is not null && !approval.Connections.Contains(i) ? CadOpenEndReason.Excluded
                    : CadOpenEndReason.ElementWouldCollapse; // the set as a whole was refused
            repairs.Add(proposals[i].First, reason);
            repairs.Add(proposals[i].Second, reason);
        }

        var result = ImmutableArray.CreateBuilder<CadOpenEnd>(open.Length);
        for (int i = 0; i < open.Length; i++)
        {
            double nearest = double.PositiveInfinity;
            int partner = -1;
            Search(-1);
            Search(1);
            var (id, point) = open[i];
            var reason = repairs.TryGetValue(id, out var repair) ? repair :
                connectionProposals?.Conflicts.TryGetValue(id, out var conflict) == true ? conflict : CadOpenEndReason.NoPartner;
            result.Add(new(id, point, reason, partner < 0 ? null : open[partner].Id, partner < 0 ? null : nearest * scale));

            void Search(int direction)
            {
                for (int j = i + direction; j >= 0 && j < open.Length; j += direction)
                {
                    Check();
                    Charge(16); // Bound the work even when many ends share an X coordinate.
                    if (Math.Abs(open[j].Point.X - open[i].Point.X) >= nearest)
                        break;
                    double distance = Math.Sqrt(Square(open[j].Point.X - open[i].Point.X) +
                        Square(open[j].Point.Y - open[i].Point.Y) + Square(open[j].Point.Z - open[i].Point.Z));
                    if (distance < nearest)
                        (nearest, partner) = (distance, j);
                }
            }
        }
        return [.. result.OrderBy(end => end.Endpoint, Comparer<ImportEndpointId>.Create(CompareEndpoints))];

        static double Square(double value) => value * value;
    }
}
