using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

internal enum ZeroProofResult { Disproved, Proved, BudgetExceeded }

// The proof uses the unrounded stored physical reference model, not the numerical solution.
// PRECONDITION: the matching global model has passed exact stability and input validation.
// Existence of a restricted solution then proves that the unique unrestricted solution is restricted.
internal static class ZeroFieldProof
{
    private static readonly CandidateFraction Zero = CandidateFraction.Zero;
    private static readonly CandidateFraction One = CandidateFraction.Units(1, 0);
    private static ZeroProofResult Result(ExactAffineState a) => a.Consistent ? ZeroProofResult.Proved : ZeroProofResult.Disproved;

    // Necessary for either global zero moment or global zero shear.
    private static bool Eligible(StationModel model, IReadOnlyDictionary<double, CandidateFraction> forces, bool hasLine)
    {
        if (hasLine) return false;
        var supports = model.MechanicalStations.Where(s => s.ConstrainsW).Select(s => s.Position)
            .ToHashSet(ExactPositionComparer.Instance);
        return forces.All(f => f.Value.IsZero || supports.Contains(f.Key));
    }

    // M = 0 implies zero curvature in both directions. The lateral affine field is exactly zero
    // by the already-established lateral rank. The vertical field is affine between releases.
    // Therefore no section stiffness or lateral substitute is needed.
    internal static ZeroProofResult Moment(StationModel model,
        IReadOnlyDictionary<double, CandidateFraction> forces, IReadOnlyDictionary<double, CandidateFraction> moments,
        bool hasLine, int maxOperations = ZeroProofBudget.DefaultOperations)
    {
        if (!Eligible(model, forces, hasLine)) return ZeroProofResult.Disproved;
        var rotational = model.MechanicalStations.Where(s => s.ConstrainsTheta).Select(s => s.Position)
            .ToHashSet(ExactPositionComparer.Instance);
        if (moments.Any(c => !c.Value.IsZero && !rotational.Contains(c.Key))) return ZeroProofResult.Disproved;
        try
        {
            var b = new ZeroProofBudget(maxOperations);
            var a = new ExactAffineState(2, 2, b); // [wz, psiZ]
            var stations = model.MechanicalStations;
            for (int i = 0; i < stations.Length; i++)
            {
                var s = stations[i];
                Translation(a, b, 0, s, forces.GetValueOrDefault(s.Position, Zero));
                if (s.RigidTheta) a.Fix(1, Zero);
                else if (s.ElasticTheta) a.Fix(1, b.Div(b.Check(moments.GetValueOrDefault(s.Position, Zero)), b.Q(s.Springs.Rotational)));
                else if (s.Release) a.Free(1);
                if (!a.Consistent || i == stations.Length - 1) return Result(a);
                a.AddScaled(0, 1, b.Sub(b.Q(stations[i + 1].Position), b.Q(s.Position)));
            }
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "Missing moment proof end station.");
        }
        catch (ZeroProofBudget.Exhausted) { return ZeroProofResult.BudgetExceeded; }
    }

    // V = 0. Start with zero exterior moments and free kinematics. At each event impose
    // translation, moment jumps, spring/rotation conditions and releases, then propagate exactly.
    // A manual-compatible beam has only its known vertical problem (3 variables).
    internal static ZeroProofResult Shear(StationModel model, RegularInput input,
        IReadOnlyDictionary<double, CandidateFraction> forces, IReadOnlyDictionary<double, CandidateFraction> moments,
        bool hasLine, int maxOperations = ZeroProofBudget.DefaultOperations)
    {
        if (!Eligible(model, forces, hasLine)) return ZeroProofResult.Disproved;
        try
        {
            var b = new ZeroProofBudget(maxOperations);
            int d = input is ManualCompatibleInput ? 1 : 2;
            int z = d - 1, pz = d + z, my = 2 * d + z;
            var a = new ExactAffineState(3 * d, 2 * d, b);
            var events = model.EventStations;
            var spans = input.Spans;
            int section = 0, cached = -1;
            CandidateFraction[,]? H = null;
            for (int i = 0; i < events.Length; i++)
            {
                var e = events[i];
                var s = e.MechanicalStation ?? new MechanicalStation(e.Position, RestrainedDirections.None);
                if (d == 2 && s.RigidWy) a.Fix(0, Zero);
                Translation(a, b, z, s, forces.GetValueOrDefault(e.Position, Zero));
                if (d == 2 && s.RigidPsiY) { a.Fix(2, Zero); a.Free(4); }
                CandidateFraction C = b.Check(moments.GetValueOrDefault(e.Position, Zero));
                if (s.RigidTheta) { a.Fix(pz, Zero); a.Free(my); }
                else if (s.ElasticTheta)
                {
                    // My+ - My- - k_phi psiZ = -C (the existing assembly convention).
                    a.AddScaled(my, pz, b.Q(s.Springs.Rotational));
                    a.Shift(my, -C);
                }
                else if (s.Release)
                {
                    KernelFailureException.Require(C.IsZero);
                    a.Fix(my, Zero); a.Free(pz); // My stays zero on both sides; Mz/psiY stay continuous.
                }
                else a.Shift(my, -C);
                if (!a.Consistent) return Result(a);
                if (i == events.Length - 1)
                {
                    for (int j = 0; j < d; j++) a.Fix(2 * d + j, Zero);
                    return Result(a);
                }
                while (section + 1 < spans.Length && ExactOrder.GreaterOrEqual(e.Position, spans[section].End)) section++;
                KernelFailureException.Require(ExactOrder.LessOrEqual(events[i + 1].Position, spans[section].End));
                if (section != cached) { H = Compliance(input, section, b); cached = section; }
                CandidateFraction h = b.Sub(b.Q(events[i + 1].Position), b.Q(e.Position));
                CandidateFraction halfH2 = b.Div(b.Mul(h, h), CandidateFraction.Units(2, 0));
                // w updates before psi updates: both refer to the incoming slope/moment.
                for (int row = 0; row < d; row++)
                {
                    a.AddScaled(row, d + row, h);
                    for (int col = 0; col < d; col++)
                        a.AddScaled(row, 2 * d + col, b.Mul(halfH2, H![row, col]));
                }
                for (int row = 0; row < d; row++)
                    for (int col = 0; col < d; col++)
                        a.AddScaled(d + row, 2 * d + col, b.Mul(h, H![row, col]));
            }
            throw new KernelFailureException(KernelFailureCause.InternalInconsistency, "Missing shear proof end station.");
        }
        catch (ZeroProofBudget.Exhausted) { return ZeroProofResult.BudgetExceeded; }
    }

    private static void Translation(ExactAffineState a, ZeroProofBudget b, int z, MechanicalStation s, CandidateFraction F)
    {
        if (s.RigidW) a.Fix(z, Zero);
        else if (s.ElasticW) a.Fix(z, b.Div(b.Check(F), b.Q(s.Springs.Translational)));
        else KernelFailureException.Require(F.IsZero);
    }

    private static CandidateFraction[,] Compliance(RegularInput input, int i, ZeroProofBudget b)
    {
        if (input is ManualCompatibleInput manual)
        {
            var s = manual.Sections[i];
            return new CandidateFraction[,] { { b.Div(One, b.Mul(b.Q(s.E), b.Q(s.VerticalSecondMoment))) } };
        }
        var c = CoupledCompliance.Exact(((InstalledMechanicalInput)input).Sections[i]);
        CandidateFraction H(int j, int k) => b.Check(CandidateFraction.Quotient(c.N(j, k), c.D, -2L * UnitExponent));
        return new CandidateFraction[,] { { H(0, 0), H(0, 1) }, { H(1, 0), H(1, 1) } };
    }
}
