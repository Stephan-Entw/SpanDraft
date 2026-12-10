using System.Collections.Immutable;
using System.Numerics;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The candidate polynomials of one open event piece (DEV-96 plan, section 5.13), in tau = (x - x0) / h on (0, 1):
/// the derivative of each extremum component, with ascending coefficients from the right-side values at x0.
/// <list type="bullet">
/// <item>w_a: psi_a = [psi0_a, h sum_k H_ak m0_k, h^2/2 sum_k H_ak v0_k, h^3/6 H_az q0, h^3/24 H_az dq];</item>
/// <item>My: Vz = [v0_z, h q0, h/2 dq]; Mz: Vy = [v0_y]; Vz: q = [q0, dq]; Vy: none (constant).</item>
/// </list>
/// Every coefficient is the exact value of its expression in the candidate data, rounded once (B4-F1): the exact piece
/// length h, the stored compliance values H, the stored right-side values psi0, m0, v0 at x0 and the exact load data q0
/// and dq of <see cref="ExactIntensity"/>, accumulated from the authoritative line load primitives, never from clipped or
/// interpolated intensities. dq is the slope times the piece length (R4), and its coefficients enter only when it is not
/// exactly zero. The search is not certified: it proposes positions; every published value comes from the certified
/// <see cref="CoupledFields.EvaluateAt"/> (docs/NUMERICS.md#output-scales-and-continuous-verification).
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
        if (fields.IsZeroField)
            return new(a, b, interval, [0], [0], [0], [0], 0, 0, quality);
        NormalizedCoupledField start = fields.EvaluateNormalized(a, FieldSide.Right);
        CoupledPreparation preparation = fields.Preparation;
        // The exact normalized piece length (B - A) 2^(-1074 - l) of the stored end positions.
        CandidateFraction h = CandidateFraction.Units(Binary64.ExactUnits(b) - Binary64.ExactUnits(a),
            Binary64.UnitExponent - fields.EL);
        NetLinePiece intensity = fields.Loads.Segments[interval].Net!.Intensity(a, b);
        CandidateFraction q = intensity.Start, change = intensity.Change;
        CandidateFraction hh = h * h, hhh = hh * h;
        CandidateFraction H(int j, int k) => CandidateFraction.From(preparation.Compliance(interval, j, k).Value);
        CandidateFraction Value(CoupledComponent component) => CandidateFraction.From(start.Values[(int)component]);
        double Rounded(CandidateFraction value)
        {
            double rounded = value.Round();
            KernelFailureException.RequireFinite(rounded);
            return rounded;
        }
        ImmutableArray<double> Psi(int direction)
        {
            CandidateFraction curvature = H(direction, 0) * Value(CoupledComponent.Mz) + H(direction, 1) * Value(CoupledComponent.My);
            CandidateFraction gradient = H(direction, 0) * Value(CoupledComponent.Vy) + H(direction, 1) * Value(CoupledComponent.Vz);
            ImmutableArray<double> psi = [start.Values[(int)CoupledComponent.PsiY + direction], Rounded(h * curvature),
                Rounded(hh * gradient / 2), Rounded(hhh * H(direction, 1) * q / 6)];
            return change.IsZero ? psi : psi.Add(Rounded(hhh * H(direction, 1) * change / 24));
        }
        ImmutableArray<double> shearZ = [start.Values[(int)CoupledComponent.Vz], Rounded(h * q)];
        if (!change.IsZero)
            shearZ = shearZ.Add(Rounded(h * change / 2));
        return new CoupledPiece(a, b, interval, Psi(0), Psi(1), [start.Values[(int)CoupledComponent.Vy]], shearZ,
            Rounded(q), Rounded(change), quality);
    }

    /// <summary>
    /// The exact normalized z intensity q(x) = q0 + dq tau on the open piece (a, b) (B4-F1): the sum over the line load
    /// primitives that cover the piece (Start &lt;= a and End &gt;= b in exact order; every load end is an event, so a load
    /// covers a piece or misses it) of
    /// <code>
    /// q0 += (F (E - A) + G (A - S)) / (E - S),   dq += (G - F) (B - A) / (E - S)
    /// </code>
    /// in units of the stored values (S, E, A, B positions; F, G the SI end intensities), times 2^(e_q - 1074) for the line
    /// load exponent e_q. Clipping and interpolation do not enter, since the primitive's own line is evaluated.
    /// </summary>
    internal static (CandidateFraction Intensity, CandidateFraction Change) ExactIntensity(
        IEnumerable<TransverseLineLoad> lines, double a, double b, int lineLoadExponent)
    {
        BigInteger pieceStart = Binary64.ExactUnits(a), pieceLength = Binary64.ExactUnits(b) - pieceStart;
        CandidateFraction intensity = CandidateFraction.Zero, change = CandidateFraction.Zero;
        long exponent = Binary64.UnitExponent + (long)lineLoadExponent;
        foreach (TransverseLineLoad line in lines)
        {
            if (!(ExactOrder.LessOrEqual(line.Start, a) && ExactOrder.GreaterOrEqual(line.End, b)))
            {
                // A load end inside the piece would contradict the event construction.
                KernelFailureException.Require(ExactOrder.LessOrEqual(line.End, a) || ExactOrder.GreaterOrEqual(line.Start, b));
                continue;
            }
            BigInteger s = Binary64.ExactUnits(line.Start), e = Binary64.ExactUnits(line.End);
            BigInteger f = Binary64.ExactUnits(line.StartNewtonsPerMeter), g = Binary64.ExactUnits(line.EndNewtonsPerMeter);
            BigInteger width = e - s;
            intensity += CandidateFraction.Quotient(f * (e - pieceStart) + g * (pieceStart - s), width, exponent);
            change += CandidateFraction.Quotient((g - f) * pieceLength, width, exponent);
        }
        return (intensity, change);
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
        if (!fields.IsZeroField)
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
    internal static CoupledResult Solve(InstalledMechanicalInput input) => Solve(input, CoupledSetup.Build(input));

    /// <summary>The solve of a beam already checked by the dispatch, on its single net load snapshot.</summary>
    internal static CoupledResult Solve(InstalledMechanicalInput input, StationModel model, InstalledScaling scaling) =>
        Solve(input, CoupledSetup.Build(input, model, scaling));

    private static CoupledResult Solve(InstalledMechanicalInput input, CoupledSystem system)
    {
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
                : BendingFields.ToSi(r.Value, r.Bound, fields.Exponent(r.Component),
                    state.IsUnloaded || Binary64.IsZero(r.Value) && Binary64.IsZero(r.Bound))))];
        return new(fields, stations, reactions, pieces, extrema, sectionExtrema, quality, state, normalized);
    }
}
