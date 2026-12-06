using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The candidate polynomials of one open event piece (DEV-96 plan, section 5.13), in tau = (x - x0) / h on (0, 1):
/// the derivative of each extremum component, with ascending coefficients from the right-side values at x0.
/// <list type="bullet">
/// <item>w_a: psi_a = [psi0_a, h sum_k H_ak m0_k, h^2/2 sum_k H_ak v0_k, h^3/6 H_az q0, h^3/24 H_az dq];</item>
/// <item>My: Vz = [v0_z, h q0, h/2 dq]; Mz: Vy = [v0_y]; Vz: q = [q0, dq]; Vy: none (constant).</item>
/// </list>
/// q0 and dq are formed exactly as in the scalar <see cref="BendingPiece.Create"/>: dq is the sum of slope times piece
/// length of the active ramps, not a difference of rounded end intensities, and enters only when its bits are nonzero.
/// Candidate data only: every published value comes from the certified <see cref="CoupledFields.EvaluateAt"/>.
/// </summary>
internal sealed record CoupledPiece(double Start, double End, int Interval, ImmutableArray<double> PsiY,
    ImmutableArray<double> PsiZ, ImmutableArray<double> ShearY, ImmutableArray<double> ShearZ, double Intensity,
    double IntensityChange, CoupledPieceQuality Quality)
{
    /// <summary>The components with extrema: the lateral and vertical displacement, bending moment and shear force.</summary>
    internal static readonly ImmutableArray<CoupledComponent> ExtremumComponents =
        [CoupledComponent.Wy, CoupledComponent.Wz, CoupledComponent.Mz, CoupledComponent.My, CoupledComponent.Vy,
            CoupledComponent.Vz];

    internal (double Position, FieldSide Side) CandidatePosition(double t) => BendingPiece.CandidatePosition(Start, End, t);

    /// <summary>The roots in [0, 1] of the derivative of a component; none for a constant component.</summary>
    internal IReadOnlyList<double> Candidates(CoupledComponent component) => component switch
    {
        CoupledComponent.Wy => PolynomialRoots.InUnitInterval([.. PsiY]),
        CoupledComponent.Wz => PolynomialRoots.InUnitInterval([.. PsiZ]),
        CoupledComponent.Mz => PolynomialRoots.InUnitInterval([.. ShearY]),
        CoupledComponent.My => PolynomialRoots.InUnitInterval([.. ShearZ]),
        CoupledComponent.Vy => [],
        CoupledComponent.Vz => PolynomialRoots.InUnitInterval(Intensity, IntensityChange),
        _ => throw new ArgumentOutOfRangeException(nameof(component))
    };

    internal static CoupledPiece Create(CoupledFields fields, CoupledPieceQuality quality)
    {
        double a = quality.Start, b = quality.End;
        int interval = quality.Interval;
        if (fields.IsUnloaded)
            return new(a, b, interval, [0], [0], [0], [0], 0, 0, quality);
        NormalizedCoupledField start = fields.EvaluateNormalized(a, FieldSide.Right);
        double h = RoundCounted.BoundedDistance(b, a, fields.EL).Value;
        Bounded intensity = default;
        double change = 0;
        foreach (ScaledLineLoad line in fields.Loads.Segments[interval].Lines)
        {
            if (!(ExactOrder.LessOrEqual(line.Start, a) && ExactOrder.GreaterOrEqual(line.End, b)))
                continue;
            if (!line.HasRamp)
            {
                intensity += new Bounded(line.StartValue);
                continue;
            }
            intensity += new Bounded(line.IntensityAt(a, fields.EL).Value);
            double width = RoundCounted.BoundedDistance(line.End, line.Start, fields.EL).Value;
            change += line.Rise.Value * (h / width);
        }
        double q = intensity.Value;
        double H(int j, int k) => fields.Preparation.Compliance(interval, j, k).Value;
        double M(int j) => start.Values[4 + j];
        double V(int j) => start.Values[6 + j];
        ImmutableArray<double> Psi(int direction)
        {
            double curvature = H(direction, 0) * M(0) + H(direction, 1) * M(1);
            double gradient = H(direction, 0) * V(0) + H(direction, 1) * V(1);
            ImmutableArray<double> psi = [start.Values[2 + direction], curvature * h, ((gradient * h) * h) / 2,
                (((H(direction, 1) * q) * h) * h) * h / 6];
            return Binary64.IsZero(change) ? psi : psi.Add((((H(direction, 1) * change) * h) * h) * h / 24);
        }
        ImmutableArray<double> shearZ = [V(1), q * h];
        if (!Binary64.IsZero(change))
            shearZ = shearZ.Add(change * h / 2);
        var piece = new CoupledPiece(a, b, interval, Psi(0), Psi(1), [V(0)], shearZ, q, change, quality);
        foreach (double value in piece.PsiY.Concat(piece.PsiZ).Concat(piece.ShearY).Concat(piece.ShearZ))
            KernelFailureException.RequireFinite(value);
        KernelFailureException.RequireFinite(change);
        return piece;
    }
}

/// <summary>The extremum candidates of one piece per extremum component, in the order they are offered.</summary>
internal sealed record CoupledPieceCandidates(CoupledPiece Piece,
    ImmutableDictionary<CoupledComponent, ImmutableArray<BendingExtremum>> Candidates);

/// <summary>
/// The extrema of the lateral (wy, Vy, Mz) and the vertical (wz, Vz, My) components, each in the scalar range shape
/// (W, V, M) with the scalar order and tie rule.
/// </summary>
internal sealed record CoupledExtrema(BendingExtrema Lateral, BendingExtrema Vertical)
{
    internal static CoupledPieceCandidates Candidates(CoupledFields fields, CoupledPiece piece)
    {
        var candidates = CoupledPiece.ExtremumComponents.ToDictionary(c => c, _ => ImmutableArray.CreateBuilder<BendingExtremum>());
        AddEndpoint(piece.Start, FieldSide.Right);
        AddEndpoint(piece.End, FieldSide.Left);
        if (!fields.IsUnloaded)
            foreach (CoupledComponent component in CoupledPiece.ExtremumComponents)
                foreach (double t in piece.Candidates(component))
                {
                    if (!(t > 0 && t < 1)) continue;
                    var (x, side) = piece.CandidatePosition(t);
                    CoupledOutputField field = fields.EvaluateAt(x, side);
                    candidates[component].Add(new(x, side, field[component]));
                }
        return new(piece, candidates.ToImmutableDictionary(p => p.Key, p => p.Value.ToImmutable()));

        void AddEndpoint(double x, FieldSide side)
        {
            CoupledOutputField field = fields.EvaluateAt(x, side);
            foreach (CoupledComponent component in CoupledPiece.ExtremumComponents)
                candidates[component].Add(new(x, side, field[component]));
        }
    }

    internal static CoupledExtrema Find(IEnumerable<CoupledPieceCandidates> pieces)
    {
        var list = pieces.ToList();
        return new(Find(list, CoupledComponent.Wy, CoupledComponent.Vy, CoupledComponent.Mz),
            Find(list, CoupledComponent.Wz, CoupledComponent.Vz, CoupledComponent.My));
    }

    private static BendingExtrema Find(IEnumerable<CoupledPieceCandidates> pieces, CoupledComponent w, CoupledComponent v,
        CoupledComponent m) =>
        BendingExtrema.Find(pieces.Select(p => (p.Candidates[w], p.Candidates[v], p.Candidates[m])));
}

/// <summary>An event station with both one-sided fields (absent outside the beam) and its jump kinds.</summary>
internal sealed record CoupledStation(double Position, CoupledOutputField? Left, CoupledOutputField? Right, BendingJump Jumps);

/// <summary>
/// The result of one coupled solve: fields, event stations, SI reactions, pieces, global and per-section extrema, the
/// output certification and the verified state. <see cref="SectionExtrema"/> holds the extrema of every section, found on
/// the pieces inside that section only.
/// </summary>
internal sealed record CoupledResult(CoupledFields Fields, ImmutableArray<CoupledStation> Stations,
    ImmutableArray<CoupledReaction> Reactions, ImmutableArray<CoupledPiece> Pieces, CoupledExtrema Extrema,
    ImmutableArray<CoupledExtrema> SectionExtrema, CoupledQuality Quality, VerifiedCoupledState State,
    ImmutableArray<NormalizedCoupledReaction> NormalizedReactions)
{
    internal CoupledOutputField EvaluateAt(double x, FieldSide side) => Fields.EvaluateAt(x, side);
}

/// <summary>
/// The complete coupled path without dispatch (DEV-96 plan, section 6.4): stations, stability, shared range check,
/// coefficient setup and system (<see cref="CoupledSetup"/>), the verified state, fields, reactions, the output gate,
/// pieces and extrema. Failures keep their causes; there is no partial result and no fallback.
/// </summary>
internal static class CoupledKernel
{
    internal static CoupledResult Solve(InstalledMechanicalInput input)
    {
        CoupledSystem system = CoupledSetup.Build(input);
        VerifiedCoupledState state = CoupledStateSolver.Solve(system, out BendingSolveContext? context);
        CoupledFields fields = CoupledFields.From(state);
        ImmutableArray<NormalizedCoupledReaction> normalized = CoupledReactions.Calculate(state, context);
        CoupledQuality quality = CoupledOutputQuality.Evaluate(state, fields, normalized);
        ImmutableArray<CoupledPiece> pieces = [.. quality.Pieces.Select(p => CoupledPiece.Create(fields, p))];
        ImmutableArray<CoupledPieceCandidates> candidates = [.. pieces.Select(p => CoupledExtrema.Candidates(fields, p))];
        CoupledExtrema extrema = CoupledExtrema.Find(candidates);
        // Section boundaries are mechanical stations, so every piece lies inside exactly one section.
        ImmutableArray<CoupledExtrema> sectionExtrema = [.. input.Sections.Select(section => CoupledExtrema.Find(
            candidates.Where(c => ExactOrder.GreaterOrEqual(c.Piece.Start, section.Start) &&
                ExactOrder.LessOrEqual(c.Piece.End, section.End))))];
        ImmutableArray<CoupledStation> stations = [.. system.EventStations.Select(e =>
        {
            BendingJump jumps = BendingJump.None;
            if (!e.PointForces.IsEmpty) jumps |= BendingJump.PointForce;
            if (!e.PointMoments.IsEmpty) jumps |= BendingJump.PointMoment;
            if (e.MechanicalStation?.ConstrainsW == true) jumps |= BendingJump.ReactionY;
            if (e.MechanicalStation?.ConstrainsTheta == true) jumps |= BendingJump.ReactionMoment;
            if (e.MechanicalStation?.Release == true) jumps |= BendingJump.Release;
            return new CoupledStation(e.Position,
                ExactOrder.Equal(e.Position, 0) ? null : fields.EvaluateAt(e.Position, FieldSide.Left),
                ExactOrder.Equal(e.Position, input.Length) ? null : fields.EvaluateAt(e.Position, FieldSide.Right), jumps);
        })];
        ImmutableArray<CoupledReaction> reactions = [.. normalized.Select(r => new CoupledReaction(r.Position, r.Kind,
            r.Kind == CoupledReactionKind.Axial ? default
                : BendingFields.ToSi(r.Value, r.Bound, fields.Exponent(r.Component), state.IsUnloaded)))];
        return new(fields, stations, reactions, pieces, extrema, sectionExtrema, quality, state, normalized);
    }
}
