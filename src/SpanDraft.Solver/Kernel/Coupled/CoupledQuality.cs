using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;
using static SpanDraft.Solver.Kernel.Directed;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The certification of one open event piece: its interval, the uniform L2 majorant (Magnitude and Error of every
/// component at the piece end) and the directed physical upper bounds of section 5.9, all normalized.
/// </summary>
internal sealed record CoupledPieceQuality(double Start, double End, int Interval, ImmutableArray<double> Magnitudes,
    ImmutableArray<double> Bounds, ImmutableArray<double> PhysicalUpper);

internal enum CoupledGatePhase { Side, Reaction, Piece }

/// <summary>One gate decision: the normalized bound, the lower reference scale and the SI check of a component.</summary>
internal readonly record struct CoupledGateCheck(CoupledGatePhase Phase, double Position, FieldSide? Side, int Component,
    double Bound, double Denominator, OutputGateCheck Check);

/// <summary>
/// The output certification of a coupled solve. Scales are indexed by component c = 2 q + j. The ratios are the largest
/// certified quotients B / D per phase and component; <see cref="Worst"/> is the largest of all.
/// </summary>
internal sealed record CoupledQuality(bool IsUnloaded, bool GatePassed, ImmutableArray<double> ScalesLow,
    ImmutableArray<double> ScalesHigh, ImmutableArray<double> ScalesLowSI, ImmutableArray<double> ScalesHighSI,
    ImmutableArray<CoupledPieceQuality> Pieces, ImmutableArray<ImmutableArray<double>> Ratios, CoupledGateCheck? Worst,
    CoupledGateCheck? FirstFailure, double? Mu, int StationChecks, int ReactionChecks, int PieceChecks, int TraceNodes);

/// <summary>
/// The continuous output gate of the coupled solver (docs/COUPLED_SOLVER_DESIGN.md, section 8; DEV-96 plan, sections
/// 5.8-5.11). Per direction the lower reference scales follow the scalar formula with the stiffest section (no Kmin, no
/// local M/V improvement, decision D3); the upper scales only check the SI range. Every event side and every reaction is
/// checked on its own; every open piece is checked with the uniform majorant of its interior expression at the piece end
/// (L2, with all intermediates finite) against the same lower scale, and its value majorant max(physical, Magnitude) must
/// stay in the SI range. A failed decision is IllConditionedSystem (<see cref="KernelFailureCause.Gate"/>), a range failure
/// NumericalFailure; there is no partial result.
/// </summary>
internal static class CoupledOutputQuality
{
    private const int Components = CoupledSystem.Components;

    /// <summary>The certification; throws <see cref="KernelFailureCause.Gate"/> when a decision fails.</summary>
    internal static CoupledQuality Evaluate(VerifiedCoupledState state, CoupledFields fields,
        ImmutableArray<NormalizedCoupledReaction> reactions)
    {
        CoupledQuality quality = Assess(state, fields, reactions);
        if (!quality.GatePassed)
            throw new KernelFailureException(KernelFailureCause.Gate,
                $"The directed SI output gate failed at {quality.FirstFailure}.");
        return quality;
    }

    /// <summary>Every gate decision without throwing on a failed one (range failures still throw).</summary>
    internal static CoupledQuality Assess(VerifiedCoupledState state, CoupledFields fields,
        ImmutableArray<NormalizedCoupledReaction> reactions)
    {
        ImmutableArray<double> events = fields.EventPositions;
        ImmutableArray<double> zero = [.. new double[Components]];
        ImmutableArray<ImmutableArray<double>> noRatios = [zero, zero, zero];
        if (state.IsUnloaded)
            return new(true, true, zero, zero, zero, zero, events.Zip(events.Skip(1), (a, b) =>
                    new CoupledPieceQuality(a, b, fields.SegmentOf(a), zero, zero, zero)).ToImmutableArray(),
                noRatios, null, null, null, 0, 0, 0, 0);

        var sides = events.SelectMany(x => BendingOutputQuality.PhysicalSides(x, fields.Length)
            .Select(side => (Position: x, Side: side, Field: fields.EvaluateNormalized(x, side)))).ToArray();
        var (low, high) = Scales(fields, state.System.Preparation, sides.Select(s => s.Field));
        var lowSI = new double[Components];
        var highSI = new double[Components];
        for (int c = 0; c < Components; c++)
            (lowSI[c], highSI[c]) = BendingOutputQuality.ScaleRange(low[c], high[c], fields.Exponent(c));

        bool passed = true;
        var ratios = new double[3, Components];
        CoupledGateCheck? worst = null, failure = null;
        int stationChecks = 0, reactionChecks = 0, pieceChecks = 0, traceNodes = 0;
        void Test(CoupledGatePhase phase, double position, FieldSide? side, int c, double bound, double denominator)
        {
            OutputGateCheck check = BendingOutputQuality.Check(bound, denominator, fields.Exponent(c));
            var decision = new CoupledGateCheck(phase, position, side, c, bound, denominator, check);
            passed &= check.Passed;
            if (!check.Passed)
                failure ??= decision;
            switch (phase)
            {
                case CoupledGatePhase.Side: stationChecks++; break;
                case CoupledGatePhase.Reaction: reactionChecks++; break;
                default: pieceChecks++; break;
            }
            ratios[(int)phase, c] = Math.Max(ratios[(int)phase, c], check.Ratio);
            if (worst is null || check.Ratio > worst.Value.Check.Ratio)
                worst = decision;
        }

        foreach (var s in sides)
            for (int c = 0; c < Components; c++)
                Test(CoupledGatePhase.Side, s.Position, s.Side, c, s.Field.Bounds[c], low[c]);
        foreach (NormalizedCoupledReaction reaction in reactions)
        {
            if (reaction.Kind == CoupledReactionKind.Axial) continue;
            int c = reaction.Component;
            BendingOutputQuality.CheckMagnitude(Abs(reaction.Value), fields.Exponent(c));
            Test(CoupledGatePhase.Reaction, reaction.Position, null, c, reaction.Bound,
                Math.Max(low[c], Subtract(Abs(reaction.Value), reaction.Bound, false)));
        }
        var pieces = ImmutableArray.CreateBuilder<CoupledPieceQuality>(events.Length - 1);
        for (int i = 1; i < events.Length; i++)
        {
            double x0 = events[i - 1], x1 = events[i];
            int interval = fields.SegmentOf(x0);
            CoupledPieceMajorant majorant = fields.Majorant(interval, x1);
            traceNodes += majorant.Nodes;
            double[] physical = PhysicalUpper(fields, interval, x0, x1, fields.EvaluateNormalized(x0, FieldSide.Right));
            for (int c = 0; c < Components; c++)
            {
                Test(CoupledGatePhase.Piece, x0, null, c, majorant.Errors[c], low[c]);
                BendingOutputQuality.CheckMagnitude(Math.Max(physical[c], majorant.Magnitudes[c]), fields.Exponent(c));
            }
            pieces.Add(new(x0, x1, interval, majorant.Magnitudes, majorant.Errors, [.. physical]));
        }
        ImmutableArray<ImmutableArray<double>> ratioRows = [.. Enumerable.Range(0, 3).Select(phase =>
            Enumerable.Range(0, Components).Select(c => ratios[phase, c]).ToImmutableArray())];
        return new(false, passed, [.. low], [.. high], [.. lowSI], [.. highSI], pieces.MoveToImmutable(), ratioRows, worst,
            failure, state.SelectedMu, stationChecks, reactionChecks, pieceChecks, traceNodes);
    }

    /// <summary>
    /// The lower and upper reference scales of every component (section 5.10): per direction j the largest certified
    /// lower and upper magnitudes A over all event sides, then the scalar formulas with the normalized length and the
    /// largest principal stiffness, bounded from above (lower scales) or below (upper scales).
    /// </summary>
    internal static (double[] Low, double[] High) Scales(CoupledFields fields, CoupledPreparation preparation,
        IEnumerable<NormalizedCoupledField> sides)
    {
        double[] lowA = new double[Components], highA = new double[Components];
        foreach (NormalizedCoupledField side in sides)
            for (int c = 0; c < Components; c++)
            {
                KernelFailureException.RequireFinite(side.Values[c]);
                KernelFailureException.RequireFinite(side.Bounds[c]);
                lowA[c] = Math.Max(lowA[c], Subtract(Abs(side.Values[c]), side.Bounds[c], false));
                highA[c] = Math.Max(highA[c], Add(Abs(side.Values[c]), side.Bounds[c], true));
            }
        double ln = ScaleByPowerOfTwo(fields.Length, -fields.EL);
        double ld = Outward(ln, false), lu = Outward(ln, true);
        double kUpper = 0, kLower = 0;
        foreach (var (k1, k2) in preparation.Stiffnesses)
            foreach (double k in new[] { k1, k2 })
            {
                double error = RoundCounted.ComputedBound(1, k);
                kUpper = Math.Max(kUpper, Add(k, error, true));
                kLower = Math.Max(kLower, Subtract(k, error, false));
            }
        ExcitationBounds excitation = preparation.Scaling.Excitation;
        var low = new double[Components];
        var high = new double[Components];
        for (int j = 0; j < 2; j++)
        {
            double[] lower = CoupledScales.Lower(lowA[j], lowA[2 + j], lowA[4 + j], excitation.Lower, ld, lu, kUpper);
            double[] upper = CoupledScales.Upper(highA[j], highA[2 + j], highA[4 + j], excitation.Upper, ln, kLower);
            for (int q = 0; q < 4; q++)
            {
                low[CoupledSystem.Component(q, j)] = lower[q];
                high[CoupledSystem.Component(q, j)] = upper[q];
            }
        }
        return (low, high);
    }

    /// <summary>
    /// The directed physical upper bounds of section 5.9 on the open piece (x0, x1), from the certified right-side values
    /// at x0 (|value| + bound) and the piece length h: V_j = V0_j + h Q_j with Q_y = 0, M_j = M0_j + h V_j,
    /// C_j = sum_k Hbar_jk M_k with both moment directions, Psi_j = Psi0_j + h C_j and W_j = W0_j + h Psi_j.
    /// </summary>
    internal static double[] PhysicalUpper(CoupledFields fields, int interval, double x0, double x1,
        NormalizedCoupledField start)
    {
        double h = DirectedScale(Outward(GradualArithmetic.Subtract(x1, x0), true), -fields.EL, true);
        double qz = BendingOutputQuality.QSum(fields.Loads.Segments[interval], x0, x1, fields.EL);
        double Start(int c) => Add(Abs(start.Values[c]), start.Bounds[c], true);
        var v = new double[2];
        var m = new double[2];
        var psi = new double[2];
        var w = new double[2];
        for (int j = 0; j < 2; j++)
        {
            v[j] = Add(Start(6 + j), j == 1 ? Multiply(h, qz, true) : 0, true);
            m[j] = Add(Start(4 + j), Multiply(h, v[j], true), true);
        }
        for (int j = 0; j < 2; j++)
        {
            double curvature = 0;
            for (int k = 0; k < 2; k++)
            {
                RoundCounted compliance = fields.Preparation.Compliance(interval, j, k);
                double hbar = Add(Abs(compliance.Value), compliance.Bound(), true);
                curvature = Add(curvature, Multiply(hbar, m[k], true), true);
            }
            psi[j] = Add(Start(2 + j), Multiply(h, curvature, true), true);
            w[j] = Add(Start(j), Multiply(h, psi[j], true), true);
        }
        double[] result = [w[0], w[1], psi[0], psi[1], m[0], m[1], v[0], v[1]];
        foreach (double value in result)
            KernelFailureException.RequireFinite(value);
        return result;
    }
}
