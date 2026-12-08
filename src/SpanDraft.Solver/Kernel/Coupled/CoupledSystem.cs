using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The eight state components of a station in the order of docs/COUPLED_SOLVER_DESIGN.md, section 4: component 2 q + j
/// holds the quantity q (w, psi, m, v) of the direction j (0: y, 1: z), where m_y = Mz, m_z = My, v_y = Vy and v_z = Vz.
/// </summary>
internal enum CoupledComponent { Wy, Wz, PsiY, PsiZ, Mz, My, Vy, Vz }

internal readonly record struct FreeCoupledComponent(int StationIndex, CoupledComponent Component);

/// <summary>
/// One equation of the reduced system: the continuity (w, psi) or jump (m, v) equation of a quantity and a direction at a
/// station.
/// </summary>
internal readonly record struct CoupledEquation(int StationIndex, int Direction, BendingComponent Quantity);

/// <summary>
/// The reduced coupled system A x = b with the rounding counts K of A and the propagated RHS bound BB. The unknowns are the
/// right-side states; <see cref="ReducedColumns"/> maps every full component 8 i + c to its reduced column or -1 when it is
/// prescribed. <see cref="Equations"/> names every row.
/// </summary>
internal sealed record CoupledSystem(int Dimension, ImmutableArray<double> A, ImmutableArray<long> K,
    ImmutableArray<double> B, ImmutableArray<double> BB, ImmutableArray<MechanicalStation> Stations,
    ImmutableArray<FreeCoupledComponent> FreeComponents, ImmutableArray<int> ReducedColumns,
    ImmutableArray<CoupledEquation> Equations, CoupledPreparation Preparation, ImmutableArray<EventStation> EventStations)
{
    internal const int Components = 8;

    internal static int Component(int quantity, int direction) => 2 * quantity + direction;

    /// <summary>
    /// True when the full component is prescribed: a rigid displacement or slope of its direction, the right My of a release
    /// (it carries no moment) and the fictitious exterior forces and moments right of the last station.
    /// </summary>
    internal static bool IsPrescribed(ImmutableArray<MechanicalStation> stations, int i, CoupledComponent component)
    {
        MechanicalStation station = stations[i];
        return component switch
        {
            CoupledComponent.Wy => station.RigidWy,
            CoupledComponent.Wz => station.RigidWz,
            CoupledComponent.PsiY => station.RigidPsiY,
            CoupledComponent.PsiZ => station.RigidPsiZ,
            CoupledComponent.My => station.Release || i == stations.Length - 1,
            _ => i == stations.Length - 1
        };
    }
}

/// <summary>
/// Assembles the reduced coupled system (docs/COUPLED_SOLVER_DESIGN.md, section 7; DEV-96 plan, sections 4.3 and 5.5). Per
/// station i the rows follow q = w, psi, m, v and within q the directions y, z:
/// <list type="bullet">
/// <item>w_j continuity (i &gt; 0): w_j - w_j' - t psi_j' - sum_k (C2_jk m_k' + C3_jk v_k') = H_jz P4;</item>
/// <item>psi_j continuity (i &gt; 0, not psi_z at a release): psi_j - psi_j' - sum_k (C1_jk m_k' + C2_jk v_k') = H_jz P3;</item>
/// <item>m_j jump unless psi_j is rigid: m_j - m_j' - t v_j' [- kpsi psi_z] = (P2 - C) for z, 0 for y;</item>
/// <item>v_j jump unless w_j is rigid: v_j - v_j' [+ kw w_z] = (P1 + P) for z, 0 for y,</item>
/// </list>
/// where a primed state is the right state of station i - 1 and P_p are the normalized z load integrals of interval i - 1.
/// Every matrix entry is written once; the dimension is 8 N - 4 - r - h.
/// </summary>
internal static class CoupledSystemBuilder
{
    internal static CoupledSystem Build(StationModel model, CoupledPreparation preparation)
    {
        ImmutableArray<MechanicalStation> stations = model.MechanicalStations;
        int count = stations.Length;
        var free = ImmutableArray.CreateBuilder<FreeCoupledComponent>();
        int[] columns = Enumerable.Repeat(-1, checked(count * CoupledSystem.Components)).ToArray();
        for (int i = 0; i < count; i++)
            for (int c = 0; c < CoupledSystem.Components; c++)
            {
                if (CoupledSystem.IsPrescribed(stations, i, (CoupledComponent)c))
                    continue;
                columns[CoupledSystem.Components * i + c] = free.Count;
                free.Add(new(i, (CoupledComponent)c));
            }

        int n = free.Count;
        int rigid = stations.Sum(s => (s.RigidWy ? 1 : 0) + (s.RigidWz ? 1 : 0) + (s.RigidPsiY ? 1 : 0) + (s.RigidPsiZ ? 1 : 0));
        int releases = stations.Count(s => s.Release);
        if (n != checked(8 * count - 4 - rigid - releases))
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "The coupled unknowns miscount.");

        var a = new double[checked(n * n)];
        var k = new long[a.Length];
        var written = new bool[a.Length];
        var b = new double[n];
        var bb = new double[n];
        var equations = ImmutableArray.CreateBuilder<CoupledEquation>(n);
        PreparedBendingLoads loads = preparation.Loads;
        InstalledScaling scaling = preparation.Scaling;
        int row = 0;
        for (int i = 0; i < count; i++)
        {
            MechanicalStation station = stations[i];
            IntervalCoefficients? co = i == 0 ? null : preparation.Intervals[i - 1];
            var integrals = new Bounded[5];
            if (i > 0)
                for (int p = 1; p <= 4; p++)
                    integrals[p] = loads.Segments[i - 1].Integral(station.Position, p);
            for (int q = 0; q < 4; q++)
                for (int j = 0; j < 2; j++)
                {
                    bool present = q switch
                    {
                        0 => i > 0,
                        1 => i > 0 && !(j == 1 && station.Release),
                        2 => !(j == 0 ? station.RigidPsiY : station.RigidPsiZ),
                        _ => !(j == 0 ? station.RigidWy : station.RigidWz)
                    };
                    if (present)
                        Equation(q, j);
                }

            void Equation(int q, int j)
            {
                if (row >= n)
                    throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "Too many coupled equations.");
                int own = CoupledSystem.Components * i;
                Put(own + CoupledSystem.Component(q, j), new(1));
                // The z spring laws enter the jumps: Vz+ - Vz- + kw wz+ = P and My+ - My- - kpsi psiZ+ = -C.
                if (q == 3 && j == 1 && station.ElasticWz)
                    Put(own + (int)CoupledComponent.Wz, BendingPreparation.ScaleTranslationalStiffness(
                        station.Springs.Translational, scaling.EL, scaling.EK));
                if (q == 2 && j == 1 && station.ElasticPsiZ)
                    Put(own + (int)CoupledComponent.PsiZ, -BendingPreparation.ScaleRotationalStiffness(
                        station.Springs.Rotational, scaling.EL, scaling.EK));
                Bounded propagated = default;
                if (co is not null)
                {
                    int previous = CoupledSystem.Components * (i - 1);
                    Put(previous + CoupledSystem.Component(q, j), new(-1));
                    switch (q)
                    {
                        case 0:
                            Put(previous + CoupledSystem.Component(1, j), -co.T);
                            for (int m = 0; m < 2; m++)
                            {
                                Put(previous + CoupledSystem.Component(2, m), -co.C2[j, m]);
                                Put(previous + CoupledSystem.Component(3, m), -co.C3[j, m]);
                            }
                            propagated = preparation.BoundedCompliance(i - 1, j, 1) * integrals[4];
                            break;
                        case 1:
                            for (int m = 0; m < 2; m++)
                            {
                                Put(previous + CoupledSystem.Component(2, m), -co.C1[j, m]);
                                Put(previous + CoupledSystem.Component(3, m), -co.C2[j, m]);
                            }
                            propagated = preparation.BoundedCompliance(i - 1, j, 1) * integrals[3];
                            break;
                        case 2:
                            Put(previous + CoupledSystem.Component(3, j), -co.T);
                            // No y loads: the lateral equilibrium rows have an exact zero RHS.
                            propagated = j == 1 ? integrals[2] : default;
                            break;
                        default:
                            propagated = j == 1 ? integrals[1] : default;
                            break;
                    }
                }
                Bounded stationLoad = (q, j) switch
                {
                    (2, 1) => -loads.Stations[i].Moment,
                    (3, 1) => loads.Stations[i].Force,
                    _ => default
                };
                // As in the scalar system, each magnitude is reset to its stored value before the RHS addition.
                Bounded rhs = new Bounded(propagated.Value, propagated.Error) +
                    new Bounded(stationLoad.Value, stationLoad.Error);
                if (!Binary64.IsFinite(rhs.Error))
                    throw new NumericalRangeException("The coupled RHS bound is not finite.");
                b[row] = rhs.Value;
                bb[row] = rhs.Error;
                equations.Add(new(i, j, (BendingComponent)q));
                row++;
            }

            void Put(int fullColumn, RoundCounted value)
            {
                int column = columns[fullColumn];
                if (column < 0)
                    return;
                int index = row * n + column;
                if (written[index])
                    throw new KernelFailureException(KernelFailureCause.InternalInconsistency,
                        "A coupled matrix entry is written twice.");
                written[index] = true;
                a[index] = value.Value;
                k[index] = value.Count;
            }
        }
        if (row != n)
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "Coupled equations and unknowns differ.");

        return new(n, a.ToImmutableArray(), k.ToImmutableArray(), b.ToImmutableArray(), bb.ToImmutableArray(), stations,
            free.ToImmutable(), columns.ToImmutableArray(), equations.MoveToImmutable(), preparation, model.EventStations);
    }
}

/// <summary>
/// The setup of the coupled solver from a snapshot up to the reduced system, in the order of the DEV-96 plan, section 6.4:
/// station model, stability (axial, lateral, vertical), shared range check, coefficients, assembly. Stability takes
/// precedence over every range failure, also for an unloaded beam.
/// </summary>
internal static class CoupledSetup
{
    internal static CoupledSystem Build(InstalledMechanicalInput input)
    {
        StationModel stations = input.Stations();
        InstalledStability.Require(stations);
        return Build(input, stations, InstalledRange.Check(input, stations));
    }

    /// <summary>The system of an already checked beam, with the net loads of its scaling.</summary>
    internal static CoupledSystem Build(InstalledMechanicalInput input, StationModel stations, InstalledScaling scaling)
    {
        CoupledPreparation preparation = CoupledPreparation.Create(input, stations, scaling);
        return CoupledSystemBuilder.Build(stations, preparation);
    }
}
