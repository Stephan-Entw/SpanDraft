using System.Collections.Immutable;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun
{
    private Planarity.ProvedFrame? ReconcileXy(ImmutableArray<CadCandidateChain> chains)
    {
        Planarity.ProvedFrame? Refuse(string reason) { experimentalPlaneRefusal = reason; return null; }
        if (decisions.Scale is not { } scale || source.Space != scale.Space || !Positive(scale.MetersPerDrawingUnit))
            return Refuse("Ein gültiger bestätigter Maßstab ist erforderlich.");
        double tolerance = decisions.ExperimentalPlaneToleranceMeters;
        if (!Positive(tolerance)) return Refuse("Eine positive endliche Ebenentoleranz ist erforderlich.");
        if (merges.Count != 0 || gaps.Count != 0 || quarterArcRepairs.Count != 0 || appliedConnections.Count != 0 ||
            !decisions.Merges.IsDefaultOrEmpty || !decisions.GapCloses.IsDefaultOrEmpty || !decisions.QuarterArcRepairs.IsDefaultOrEmpty)
            return Refuse("Ebenenaufbereitung zusammen mit Anschlussreparaturen wird nicht unterstützt.");
        if (chains.IsEmpty || chains.Any(c => c.Kind is not (CadSourceComponentKind.ClosedCycle or CadSourceComponentKind.IntrinsicallyClosed)))
            return Refuse("Alle Konturen müssen geschlossen und unverzweigt sein.");
        var heights = new List<double>();
        double bound = 0;
        BoundedVector? origin = null;
        foreach (var chain in chains)
        {
            Check();
            double? height = null;
            foreach (var step in chain.Steps)
            {
                if (step.Curve is not { } id || !curves.TryGetValue(id, out var view))
                    return Refuse("Die Konturkette enthält eine nicht unterstützte Kante.");
                if (view.Analytic is PlacedLine line)
                {
                    if (!Accept(line.StartBounds) || !Accept(line.EndBounds))
                        return Refuse("Eine Linie ist nicht nachweisbar horizontal oder ihre Koordinaten sind ungenau.");
                }
                else if (view.Analytic is PlacedConic conic && conic.CircleRadius is not null)
                {
                    var shape = conic.Shape;
                    if (!shape.U.IsFinite || !shape.V.IsFinite || shape.U.Z.Value != 0 || shape.U.Z.Error != 0 ||
                        shape.V.Z.Value != 0 || shape.V.Z.Error != 0 || !Accept(shape.Center) ||
                        shape.Start is { } start && !Accept(start) || shape.End is { } end && !Accept(end))
                        return Refuse("Ein Kreisbogen besitzt keinen nachweisbar horizontalen Träger.");
                }
                else return Refuse("Nur Linien, Kreisbögen und Kreise werden unterstützt.");
            }
            if (height is not { } h) return Refuse("Die Konturebene ist unbestimmt.");
            heights.Add(h);
            bool Accept(BoundedVector p)
            {
                if (!p.IsFinite || p.Z.Error != 0) return false;
                origin ??= p;
                height ??= p.Z.Value;
                if (p.Z.Value != height.Value) return false;
                bound = Math.Max(bound, p.Z.Error);
                return true;
            }
        }
        double target = heights.Min(), maximum = heights.Max();
        // Both source and target enclosures contribute to the maximum displacement.
        double distance = Bounded.Add(Bounded.Add((maximum - target), bound), bound);
        if (maximum != target) distance = Math.BitIncrement(distance);
        double physical = Bounded.Multiply(distance, scale.MetersPerDrawingUnit);
        if (!double.IsFinite(physical) || physical > tolerance)
            return Refuse("Die konservative Ebenenverschiebung überschreitet die bestätigte Toleranz.");
        if (decisions.AutomaticPreparation is not null &&
            session.Parameters is { } parameters && physical >= parameters.ContourToleranceMeters)
            return Refuse("Die Ebenenverschiebung lässt keinen Spielraum im Konturbudget.");
        var first = origin!.Value;
        var local = new BoundedVector(first.X, first.Y, target);
        // The evidence names heights in the drawing.
        double zero = session.Placement.LocalOrigin?.Position.Z ?? 0;
        experimentalPlane = new(chains.Length, heights.Distinct().Count(), target + zero, maximum + zero, target + zero, physical, tolerance);
        return new(local, new ObjectBasis(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)));
    }
}
