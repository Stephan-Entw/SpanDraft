using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using static SpanDraft.Solver.Kernel.RestrainedDirections;

namespace SpanDraft.Tests;

/// <summary>
/// An installed test beam from stored Binary64 values. It forms the production snapshot and, from the same bits, the exact
/// rational model of the independent references (Hermite oracle, exact reduced transfer reference R2).
/// </summary>
internal sealed class InstalledTestCase(double length, params InstalledSection[] sections)
{
    private readonly List<(double Position, CoupledSupport Kind)> supports = [];
    private readonly List<ElasticRestraint> springs = [];
    private readonly List<double> releases = [];
    private readonly List<TransversePointForce> forces = [];
    private readonly List<AppliedPointMoment> moments = [];
    private readonly List<TransverseLineLoad> lineLoads = [];

    internal double Length { get; } = length;
    internal IReadOnlyList<InstalledSection> Sections { get; } = sections;

    /// <summary>One section over the whole beam.</summary>
    internal static InstalledTestCase Uniform(double length, double e, double i1, double i2, double dy, double dz) =>
        new(length, new InstalledSection(0, length, e, i1, i2, dy, dz));

    internal InstalledTestCase Fixed(double x) => Support(x, CoupledSupport.Fixed);
    internal InstalledTestCase Pinned(double x) => Support(x, CoupledSupport.Pinned);
    internal InstalledTestCase Roller(double x) => Support(x, CoupledSupport.Roller);

    internal InstalledTestCase Support(double x, CoupledSupport kind)
    {
        supports.Add((x, kind));
        return this;
    }

    internal InstalledTestCase Spring(double x, double translational, double rotational = 0, bool rigidTranslation = false)
    {
        springs.Add(new(x, translational, rotational, rigidTranslation));
        return this;
    }

    internal InstalledTestCase Release(double x)
    {
        releases.Add(x);
        return this;
    }

    internal InstalledTestCase Force(double x, double pz)
    {
        forces.Add(new(x, pz));
        return this;
    }

    internal InstalledTestCase Moment(double x, double cy)
    {
        moments.Add(new(x, cy));
        return this;
    }

    internal InstalledTestCase Line(double start, double end, double startIntensity, double endIntensity)
    {
        lineLoads.Add(new(start, end, startIntensity, endIntensity));
        return this;
    }

    internal InstalledTestCase Line(double start, double end, double intensity) => Line(start, end, intensity, intensity);

    internal static RestrainedDirections Directions(CoupledSupport kind) => kind switch
    {
        CoupledSupport.Fixed => U | W | Theta,
        CoupledSupport.Pinned => U | W,
        _ => W
    };

    internal MechanicalPrimitives Primitives() => new(supports.Select(s => new RigidRestraint(s.Position, Directions(s.Kind))),
        forces, moments, lineLoads, springs, releases.Select(x => new InternalMomentRelease(x)));

    internal InstalledMechanicalInput Snapshot() => new(Length, Sections, Primitives());

    /// <summary>The test case of an adapted snapshot, from the same stored bits (for the public API tests).</summary>
    internal static InstalledTestCase From(InstalledMechanicalInput snapshot)
    {
        var test = new InstalledTestCase(snapshot.Length, [.. snapshot.Sections]);
        MechanicalPrimitives p = snapshot.Primitives;
        foreach (RigidRestraint restraint in p.Restraints)
            test.Support(restraint.Position, restraint.Directions switch
            {
                U | W | Theta => CoupledSupport.Fixed,
                U | W => CoupledSupport.Pinned,
                W => CoupledSupport.Roller,
                _ => throw new ArgumentOutOfRangeException(nameof(snapshot), restraint.Directions, "Unknown restraint.")
            });
        foreach (ElasticRestraint spring in p.ElasticRestraints)
            test.Spring(spring.Position, spring.TranslationalStiffness, spring.RotationalStiffness, spring.RigidTranslation);
        foreach (InternalMomentRelease release in p.MomentReleases)
            test.Release(release.Position);
        foreach (TransversePointForce force in p.PointForces)
            test.Force(force.Position, force.Newtons);
        foreach (AppliedPointMoment moment in p.PointMoments)
            test.Moment(moment.Position, moment.NewtonMeters);
        foreach (TransverseLineLoad load in p.LineLoads)
            test.Line(load.Start, load.End, load.StartNewtonsPerMeter, load.EndNewtonsPerMeter);
        return test;
    }

    internal CoupledReferenceModel Reference()
    {
        static SolverExactNumber X(double value) => SolverExactNumber.From(value);
        return new(X(Length),
            Sections.Select(s => new ReferenceSection(X(s.Start), X(s.End), X(s.E), X(s.I1), X(s.I2), X(s.DirectionY),
                X(s.DirectionZ))).ToArray(),
            supports.Select(s => (X(s.Position), s.Kind)).ToArray(),
            springs.Select(s => new ReferenceSpring(X(s.Position), X(s.TranslationalStiffness), X(s.RotationalStiffness),
                s.RigidTranslation)).ToArray(),
            releases.Select(X).ToArray(),
            forces.Select(f => (X(f.Position), X(f.Newtons))).ToArray(),
            moments.Select(m => (X(m.Position), X(m.NewtonMeters))).ToArray(),
            lineLoads.Select(q => new ReferenceLineLoad(X(q.Start), X(q.End), X(q.StartNewtonsPerMeter),
                X(q.EndNewtonsPerMeter))).ToArray());
    }

    public override string ToString() => $"L={Length}, {Sections.Count} section(s), {supports.Count} support(s), " +
        $"{springs.Count} spring(s), {releases.Count} release(s), {forces.Count + moments.Count + lineLoads.Count} load(s)";
}
