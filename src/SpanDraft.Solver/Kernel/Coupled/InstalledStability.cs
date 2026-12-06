using System.Numerics;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// Exact stability of an installed beam (docs/COUPLED_SOLVER_DESIGN.md, section 5), decided from the restraints and
/// releases alone in the order axial, lateral, vertical. Axial: at least one axial restraint, springs included. Lateral:
/// the affine field wy = a + b x is global across every release; only radial displacement restraints (not the z-only
/// rigid translation of a spring support) and rigid rotations bind it, so its exact rank must be 2. Vertical: the scalar
/// exact rank test of <see cref="MechanicalStability"/> with h + 1 parts for h releases, where z springs count whatever
/// their stiffness. Coupling and stiffness never enter: positive principal stiffnesses make the strain energy zero exactly
/// for both affine fields.
/// </summary>
internal readonly record struct InstalledStability(bool AxiallyRestrained, int LateralRank, MechanicalStability Vertical)
{
    internal const int LateralModes = 2;

    internal bool IsStable => AxiallyRestrained && LateralRank == LateralModes && Vertical.IsStable;

    /// <summary>The combined rank of both directions, for the mechanism report of an unstable model.</summary>
    internal MechanicalStability Combined => new(LateralRank + Vertical.BendingRank, AxiallyRestrained,
        LateralModes + Vertical.BendingModes);

    internal static InstalledStability Check(StationModel stations)
    {
        bool axial = stations.MechanicalStations.Any(station => station.Directions.HasFlag(RestrainedDirections.U));
        var rows = new List<BigInteger[]>();
        foreach (MechanicalStation station in stations.MechanicalStations)
        {
            if (station.RigidWy)
                rows.Add(MechanicalStability.Row(LateralModes, (0, Binary64.ExactUnits(1)),
                    (1, Binary64.ExactUnits(station.Position))));
            if (station.RigidPsiY)
                rows.Add(MechanicalStability.Row(LateralModes, (1, BigInteger.One)));
        }
        int lateral = MechanicalStability.ExactRank(rows, LateralModes);
        return new(axial, lateral, MechanicalStability.Check(stations));
    }

    internal static InstalledStability Require(StationModel stations)
    {
        InstalledStability stability = Check(stations);
        if (!stability.IsStable)
            throw new MechanicalMechanismException(stability.Combined);
        return stability;
    }
}
