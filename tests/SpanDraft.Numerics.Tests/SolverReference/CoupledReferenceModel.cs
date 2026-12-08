namespace SpanDraft.Tests.SolverReference;

/// <summary>
/// One installed section in its principal representation as exact rationals: E, the principal moments I1 &gt;= I2 and the
/// unnormalized direction (Dy, Dz) of principal axis 1. The tensor follows from the projectors,
/// J = (I1 d⊥ d⊥ᵀ + I2 d dᵀ) / n with d⊥ = (-Dz, Dy) and n = Dy² + Dz², independently of any production formula.
/// </summary>
internal sealed record ReferenceSection(SolverExactNumber Start, SolverExactNumber End, SolverExactNumber E,
    SolverExactNumber I1, SolverExactNumber I2, SolverExactNumber Dy, SolverExactNumber Dz)
{
    internal Symmetric2 J
    {
        get
        {
            SolverExactNumber n = Dy * Dy + Dz * Dz;
            return Symmetric2.Of((I1 * Dz * Dz + I2 * Dy * Dy) / n, (I2 - I1) * Dy * Dz / n, (I1 * Dy * Dy + I2 * Dz * Dz) / n);
        }
    }

    /// <summary>The compliance H = (E J)^-1.</summary>
    internal Symmetric2 Compliance => J.Inverse().Scale(ExactRational.One / E);

    internal bool Contains(SolverExactNumber start, SolverExactNumber end) =>
        Start.CompareTo(start) <= 0 && end.CompareTo(End) <= 0;
}

/// <summary>A spring support: z translation (Translational), psi_z rotation (Rotational) and an optional rigid z translation.</summary>
internal sealed record ReferenceSpring(SolverExactNumber Position, SolverExactNumber Translational,
    SolverExactNumber Rotational, bool RigidTranslation);

/// <summary>A z line load varying linearly from StartIntensity at Start to EndIntensity at End.</summary>
internal sealed record ReferenceLineLoad(SolverExactNumber Start, SolverExactNumber End, SolverExactNumber StartIntensity,
    SolverExactNumber EndIntensity)
{
    internal SolverExactNumber IntensityAt(SolverExactNumber x) => ExactRational.Reduced(StartIntensity +
        (EndIntensity - StartIntensity) * (x - Start) / (End - Start));
}

/// <summary>
/// An installed beam as exact rationals (docs/COUPLED_SOLVER_VERIFICATION.md, section 1, level 2): radial rigid supports,
/// z springs, psi_z releases, z point forces Pz, point moments Cy (conjugate to psi_z) and z line loads. It builds the
/// Hermite oracle on a mesh through every station and event; the exact reduced transfer reference reads it as well.
/// </summary>
internal sealed record CoupledReferenceModel(SolverExactNumber Length, IReadOnlyList<ReferenceSection> Sections,
    IReadOnlyList<(SolverExactNumber Position, CoupledSupport Kind)> Supports, IReadOnlyList<ReferenceSpring> Springs,
    IReadOnlyList<SolverExactNumber> Releases, IReadOnlyList<(SolverExactNumber Position, SolverExactNumber Pz)> Forces,
    IReadOnlyList<(SolverExactNumber Position, SolverExactNumber Cy)> Moments, IReadOnlyList<ReferenceLineLoad> LineLoads)
{
    /// <summary>The mechanical stations: beam ends, section boundaries, supports, springs and releases.</summary>
    internal SolverExactNumber[] StationPositions() => Distinct(new[] { ExactRational.Zero, Length }
        .Concat(Sections.Skip(1).Select(s => s.Start)).Concat(Supports.Select(s => s.Position))
        .Concat(Springs.Select(s => s.Position)).Concat(Releases));

    /// <summary>The mesh nodes: every station and every load event, each interval split into equal parts.</summary>
    internal SolverExactNumber[] Nodes(int subdivisions = 1)
    {
        SolverExactNumber[] events = Distinct(StationPositions().Concat(Forces.Select(f => f.Position))
            .Concat(Moments.Select(m => m.Position)).Concat(LineLoads.SelectMany(q => new[] { q.Start, q.End })));
        var nodes = new List<SolverExactNumber> { events[0] };
        for (int i = 1; i < events.Length; i++)
            for (int part = 1; part <= subdivisions; part++)
                nodes.Add(ExactRational.Reduced(events[i - 1] +
                    (events[i] - events[i - 1]) * ExactRational.R(part, subdivisions)));
        return [.. nodes];
    }

    internal ReferenceSection SectionOf(SolverExactNumber start, SolverExactNumber end) =>
        Sections.Single(section => section.Contains(start, end));

    /// <summary>The Hermite oracle of the model. Releases are declared first, as the oracle requires.</summary>
    internal CoupledBendingReferenceOracle Oracle(int subdivisions = 1)
    {
        SolverExactNumber[] nodes = Nodes(subdivisions);
        var oracle = new CoupledBendingReferenceOracle(nodes, Enumerable.Range(0, nodes.Length - 1)
            .Select(e => SectionOf(nodes[e], nodes[e + 1])).Select(s => new CoupledElement(s.E, s.J)).ToArray());
        foreach (SolverExactNumber release in Releases)
            oracle.AddRelease(oracle.NodeAt(release));
        foreach (var (position, kind) in Supports)
            oracle.AddSupport(oracle.NodeAt(position), kind);
        foreach (ReferenceSpring spring in Springs)
        {
            int node = oracle.NodeAt(spring.Position);
            if (spring.RigidTranslation)
            {
                oracle.Restrain(node, CoupledDof.Wy);
                oracle.Restrain(node, CoupledDof.Wz);
            }
            if (!ExactRational.IsZero(spring.Translational))
            {
                oracle.Restrain(node, CoupledDof.Wy);
                oracle.AddZSpring(node, spring.Translational);
            }
            if (!ExactRational.IsZero(spring.Rotational))
            {
                oracle.Restrain(node, CoupledDof.PsiY);
                oracle.AddRotationalZSpring(node, spring.Rotational);
            }
        }
        foreach (var (position, pz) in Forces)
            oracle.AddForce(oracle.NodeAt(position), CoupledVector.Of(ExactRational.Zero, pz));
        foreach (var (position, cy) in Moments)
            oracle.AddMoment(oracle.NodeAt(position), CoupledVector.Of(ExactRational.Zero, cy));
        foreach (ReferenceLineLoad load in LineLoads)
            for (int e = 0; e < nodes.Length - 1; e++)
                if (load.Start.CompareTo(nodes[e]) <= 0 && nodes[e + 1].CompareTo(load.End) <= 0)
                    oracle.AddLinearLoad(e, CoupledVector.Of(ExactRational.Zero, load.IntensityAt(nodes[e])),
                        CoupledVector.Of(ExactRational.Zero, load.IntensityAt(nodes[e + 1])));
        return oracle;
    }

    internal static SolverExactNumber[] Distinct(IEnumerable<SolverExactNumber> values)
    {
        var sorted = new List<SolverExactNumber>();
        foreach (SolverExactNumber value in values.Select(ExactRational.Reduced).OrderBy(v => v))
            if (sorted.Count == 0 || !ExactRational.Same(sorted[^1], value))
                sorted.Add(value);
        return [.. sorted];
    }
}
