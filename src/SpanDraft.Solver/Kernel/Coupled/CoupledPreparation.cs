using System.Collections.Immutable;
using System.Numerics;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The setup of the coupled solver after stability and the shared range check: the exact compliance of every section,
/// its normalized compliance K* H_jk and the transfer coefficients t, C1, C2, C3 of every mechanical interval, each
/// rounded once from its exact value under the coefficient range rule (docs/COUPLED_SOLVER_DESIGN.md, section 6), and the
/// normalized z loads. An interval takes the section of its left station. An unloaded beam is set up completely, so a
/// range failure of an unloaded beam is reported like that of a loaded one. <see cref="Stiffnesses"/> holds the normalized
/// principal stiffnesses K1 / K* and K2 / K* of every section, each rounded once. <see cref="LineLoads"/> keeps the
/// authoritative line load primitives (sorted, unclipped, SI) for the exact extremum candidate data (B4-F1).
/// </summary>
internal sealed record CoupledPreparation(InstalledScaling Scaling, ImmutableArray<SectionCompliance> Sections,
    ImmutableArray<RoundCounted[,]> Compliances, ImmutableArray<int> IntervalSections,
    ImmutableArray<IntervalCoefficients> Intervals, PreparedBendingLoads Loads,
    ImmutableArray<(double K1, double K2)> Stiffnesses, ImmutableArray<TransverseLineLoad> LineLoads)
{
    internal int EL => Scaling.EL;
    internal int EK => Scaling.EK;
    internal bool IsUnloaded => Scaling.IsUnloaded;

    /// <summary>The normalized compliance K* H_jk of the section of the given interval.</summary>
    internal RoundCounted Compliance(int interval, int j, int k) => Compliances[IntervalSections[interval]][j, k];

    /// <summary>
    /// The least normalized principal stiffness min(K1, K2) / K* of the sections of all intervals: the stiffness of the
    /// coupled contraction weights in place of the least EI of the scalar solver (DEV-96 plan, section 3).
    /// </summary>
    internal double LeastStiffness => IntervalSections.Distinct()
        .Select(s => Math.Min(Stiffnesses[s].K1, Stiffnesses[s].K2)).Min();

    /// <summary>
    /// The compliance as a bounded factor of the RHS: its value with the bound of one rounding, or an exact zero for a
    /// structural zero.
    /// </summary>
    internal Bounded BoundedCompliance(int interval, int j, int k)
    {
        RoundCounted h = Compliance(interval, j, k);
        return IsZero(h.Value) ? default : new Bounded(h.Value, h.Bound());
    }

    internal static CoupledPreparation Create(InstalledMechanicalInput input, StationModel stations, InstalledScaling scaling)
    {
        ImmutableArray<SectionCompliance> sections = input.Sections.Select(CoupledCompliance.Exact).ToImmutableArray();
        ImmutableArray<RoundCounted[,]> compliances = sections.Select(section =>
        {
            var h = new RoundCounted[2, 2];
            for (int j = 0; j < 2; j++)
                for (int k = 0; k < 2; k++)
                    h[j, k] = CoupledCompliance.Compliance(section, j, k, scaling.EK);
            return h;
        }).ToImmutableArray();
        ImmutableArray<MechanicalStation> mechanical = stations.MechanicalStations;
        var intervals = ImmutableArray.CreateBuilder<IntervalCoefficients>(mechanical.Length - 1);
        for (int i = 1; i < mechanical.Length; i++)
        {
            BigInteger length = ExactUnits(mechanical[i].Position) - ExactUnits(mechanical[i - 1].Position);
            intervals.Add(CoupledCompliance.Interval(sections[stations.IntervalSections[i - 1]], length, scaling.EL,
                scaling.EK));
        }
        PreparedBendingLoads loads = PreparedBendingLoads.Create(input.Primitives, stations, scaling.EL,
            scaling.ForceExponent, scaling.MomentExponent, scaling.LineLoadExponent);
        ImmutableArray<(double, double)> stiffnesses = input.Sections.Select(section =>
            (InstalledRange.Normalized(section.E, section.I1, scaling.EK),
                InstalledRange.Normalized(section.E, section.I2, scaling.EK))).ToImmutableArray();
        return new(scaling, sections, compliances, stations.IntervalSections, intervals.MoveToImmutable(), loads,
            stiffnesses, input.Primitives.LineLoads);
    }
}
