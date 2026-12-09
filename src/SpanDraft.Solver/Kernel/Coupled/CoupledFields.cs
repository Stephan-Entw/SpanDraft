using System.Collections.Immutable;
using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>The eight normalized components of one field query in the order of <see cref="CoupledComponent"/>.</summary>
internal sealed record NormalizedCoupledField(ImmutableArray<double> Values, ImmutableArray<double> Bounds)
{
    internal static readonly NormalizedCoupledField Zero = new([.. new double[CoupledSystem.Components]],
        [.. new double[CoupledSystem.Components]]);
}

/// <summary>A field query in SI units: the eight components [wy, wz, psiY, psiZ, Mz, My, Vy, Vz] with their bounds.</summary>
internal sealed record CoupledOutputField(double Position, FieldSide Side, ImmutableArray<VerifiedOutput> Components)
{
    internal VerifiedOutput this[CoupledComponent component] => Components[(int)component];
}

/// <summary>
/// The uniform bound of an open event piece (DEV-96 plan, section 5.8, L2): the Magnitude and Error of every component of
/// the interior expression at the piece end x1 (left side), after every recorded intermediate passed the finiteness check.
/// </summary>
internal sealed record CoupledPieceMajorant(ImmutableArray<double> Magnitudes, ImmutableArray<double> Errors, int Nodes);

/// <summary>
/// Direct field evaluation of the verified coupled state (docs/COUPLED_SOLVER_DESIGN.md, sections 4 and 8; DEV-96 plan,
/// section 5.7). An interior query of interval j at x evaluates one fixed Bounded expression from the right state of
/// station j with the distance s = x - x_j, the bounded compliance Hb of the interval and the z load integrals P_p(x):
/// <code>
/// V_a   = X_v,a + [a = z] P1
/// M_a   = (X_m,a + s X_v,a) + [a = z] P2
/// Psi_a = ((X_psi,a + (C1_ay X_m,y + C2_ay X_v,y)) + (C1_az X_m,z + C2_az X_v,z)) + Hb_az P3
/// W_a   = (((X_w,a + s X_psi,a) + (C2_ay X_m,y + C3_ay X_v,y)) + (C2_az X_m,z + C3_az X_v,z)) + Hb_az P4
/// </code>
/// with C1 = s Hb, C2 = ((s s) / 2) Hb and C3 = (((s s) s) / 6) Hb. Every subexpression is always evaluated; only the
/// exact-zero shortcuts of <see cref="Bounded"/> skip arithmetic. At a mechanical station both sides share the verified
/// kinematic state bitwise (value and state bound), except psiZ left of a release; the left My of a release is reported
/// as the exact zero after its enclosure is checked.
/// </summary>
internal sealed record CoupledFields(ImmutableArray<MechanicalStation> Stations, ImmutableArray<double> EventPositions,
    CoupledPreparation Preparation, ImmutableArray<double> State, ImmutableArray<double> StateBound, bool IsZeroField)
{
    private const int Components = CoupledSystem.Components;

    /// <summary>Both shear components are proved zero everywhere and published as exact zeros without a bound.</summary>
    internal bool IsZeroShear { get; init; }
    internal bool IsZeroMoment { get; init; }
    private bool IsProvedZero(int c) => IsZeroMoment && c >= (int)CoupledComponent.Mz ||
        IsZeroShear && c >= (int)CoupledComponent.Vy;

    /// <summary>As <see cref="BendingFields.From"/>, with the shear components Vy and Vz.</summary>
    internal static CoupledFields From(VerifiedCoupledState state)
    {
        NetLoads net = state.System.Preparation.Scaling.Loads;
        ImmutableArray<double> Project(ImmutableArray<double> full) => net.IsZeroMoment || net.IsZeroShear
            ? [.. full.Select((value, i) => (net.IsZeroMoment && i % Components >= (int)CoupledComponent.Mz ||
                net.IsZeroShear && i % Components >= (int)CoupledComponent.Vy) ? 0d : value)] : full;
        return new(state.System.Stations, state.System.EventStations.Select(s => s.Position).ToImmutableArray(),
            state.System.Preparation, Project(state.FullState), Project(state.FullStateBound),
            state.IsUnloaded || net.IsZeroBending)
        { IsZeroShear = net.IsZeroShear, IsZeroMoment = net.IsZeroMoment };
    }

    internal int EL => Preparation.EL;
    internal ImmutableArray<int> Exponents => Preparation.Scaling.StateExponents;
    internal PreparedBendingLoads Loads => Preparation.Loads;
    internal double Length => Stations[^1].Position;

    /// <summary>The exponent of a component: that of its quantity w, psi, m or v.</summary>
    internal int Exponent(int component) => Exponents[component / 2];

    internal bool IsEventPosition(double x) => EventPositions.BinarySearch(x, ExactPositionComparer.Instance) >= 0;

    /// <summary>The interval j with x_j &lt;= x &lt; x_(j+1), or the last interval at the beam end; exact order.</summary>
    internal int SegmentOf(double x)
    {
        int low = 0, high = Stations.Length - 1;
        while (high - low > 1)
        {
            int middle = low + (high - low) / 2;
            if (ExactOrder.LessOrEqual(Stations[middle].Position, x)) low = middle;
            else high = middle;
        }
        return low;
    }

    /// <summary>The interior expression of the interval at x for the given load inclusion side.</summary>
    internal Bounded[] EvaluateInterior(int interval, double x, FieldSide side)
    {
        KernelFailureException.Require(interval >= 0 && interval < Stations.Length - 1);
        int origin = Components * interval;
        Bounded X(int component) => new(State[origin + component], StateBound[origin + component]);
        Bounded s = RoundCounted.BoundedDistance(x, Stations[interval].Position, EL);
        Bounded ss = s * s;
        Bounded half = ss / new Bounded(2);
        Bounded sixth = (ss * s) / new Bounded(6);
        var hb = new Bounded[2, 2];
        var c1 = new Bounded[2, 2];
        var c2 = new Bounded[2, 2];
        var c3 = new Bounded[2, 2];
        for (int a = 0; a < 2; a++)
            for (int k = 0; k < 2; k++)
            {
                hb[a, k] = Preparation.BoundedCompliance(interval, a, k);
                c1[a, k] = s * hb[a, k];
                c2[a, k] = half * hb[a, k];
                c3[a, k] = sixth * hb[a, k];
            }
        SegmentBendingLoads loads = Loads.Segments[interval];
        var p = new Bounded[5];
        for (int order = 1; order <= 4; order++)
            p[order] = loads.Integral(x, order, side);

        var field = new Bounded[Components];
        for (int a = 0; a < 2; a++)
        {
            Bounded v = X(6 + a);
            Bounded m = X(4 + a) + s * X(6 + a);
            if (a == 1)
            {
                v += p[1];
                m += p[2];
            }
            Bounded psi = ((X(2 + a) + (c1[a, 0] * X(4) + c2[a, 0] * X(6))) + (c1[a, 1] * X(5) + c2[a, 1] * X(7))) +
                hb[a, 1] * p[3];
            Bounded w = (((X(a) + s * X(2 + a)) + (c2[a, 0] * X(4) + c3[a, 0] * X(6))) + (c2[a, 1] * X(5) + c3[a, 1] * X(7))) +
                hb[a, 1] * p[4];
            field[a] = w;
            field[2 + a] = psi;
            field[4 + a] = m;
            field[6 + a] = v;
        }
        return field;
    }

    internal NormalizedCoupledField EvaluateNormalized(double x, FieldSide side)
    {
        Validate(x, side);
        if (IsZeroField)
            return NormalizedCoupledField.Zero;
        if (ExactOrder.Equal(x, 0)) side = FieldSide.Right;
        if (ExactOrder.Equal(x, Length)) side = FieldSide.Left;
        int j = SegmentOf(x);
        int station = ExactOrder.Equal(x, Length) ? Stations.Length - 1 :
            ExactOrder.Equal(x, Stations[j].Position) ? j : -1;
        bool release = station >= 0 && Stations[station].Release;
        if (ExactOrder.Equal(x, Stations[j].Position))
        {
            if (side == FieldSide.Right)
                return new(State.Slice(Components * j, Components), StateBound.Slice(Components * j, Components));
            j--;
            side = FieldSide.Left;
        }
        Bounded[] field = EvaluateInterior(j, x, side);
        var values = ImmutableArray.CreateBuilder<double>(Components);
        var bounds = ImmutableArray.CreateBuilder<double>(Components);
        for (int c = 0; c < Components; c++)
        {
            KernelFailureException.RequireFinite(field[c].Value);
            KernelFailureException.RequireFinite(field[c].Error);
            if (release && c == (int)CoupledComponent.My)
            {
                // The prescribed zero is exact: the computed value can only differ by its own error bound.
                if (!(Math.Abs(field[c].Value) <= field[c].Error))
                    throw new KernelFailureException(KernelFailureCause.InternalInconsistency,
                        "The moment My left of a release is not enclosed by its bound around zero.");
                values.Add(0);
                bounds.Add(IsZeroMoment ? 0d : field[c].Error);
                continue;
            }
            if (IsProvedZero(c))
            {
                values.Add(0); bounds.Add(0); continue;
            }
            // Both sides share the verified station kinematics bitwise, value and bound, including exact restrained
            // zeros; psiZ jumps at a release and keeps the left piece's value there. The exact kinematics are continuous,
            // so the state bound encloses them on both sides. Unlike the scalar path, no propagated bound is retained for
            // the pieces: the coupled path certifies every open piece with its own uniform majorant (L2).
            bool stationKinematics = c < 4 && station >= 0 && !(release && c == (int)CoupledComponent.PsiZ);
            values.Add(stationKinematics ? State[Components * station + c] : field[c].Value);
            bounds.Add(stationKinematics ? StateBound[Components * station + c] : field[c].Error);
        }
        return new(values.MoveToImmutable(), bounds.MoveToImmutable());
    }

    internal CoupledOutputField EvaluateAt(double x, FieldSide side)
    {
        NormalizedCoupledField field = EvaluateNormalized(x, side);
        FieldSide physical = ExactOrder.Equal(x, 0) ? FieldSide.Right : ExactOrder.Equal(x, Length) ? FieldSide.Left : side;
        return new(x, physical, Enumerable.Range(0, Components).Select(c =>
            BendingFields.ToSi(field.Values[c], field.Bounds[c], Exponent(c),
                IsZeroField || IsProvedZero(c))).ToImmutableArray());
    }

    /// <summary>
    /// The uniform majorant of the open piece of the interval that ends at x1 (L2): the interior expression at x1 with the
    /// left inclusion side, the same expression every interior query of the piece evaluates. Every recorded intermediate,
    /// including operands discarded by an exact-zero shortcut, must have a finite Magnitude and Error; otherwise a query
    /// inside the piece could meet a nonfinite value the endpoint evaluation hid.
    /// </summary>
    internal CoupledPieceMajorant Majorant(int interval, double x1)
    {
        Bounded[] field;
        int nodes;
        using (var trace = new BoundedTrace())
        {
            field = EvaluateInterior(interval, x1, FieldSide.Left);
            RequireFinite(trace.Nodes);
            nodes = trace.Nodes.Count;
        }
        return new([.. field.Select(f => f.Magnitude)], [.. field.Select(f => f.Error)], nodes);
    }

    internal static void RequireFinite(IEnumerable<Bounded> nodes)
    {
        foreach (Bounded node in nodes)
            if (!IsFinite(node.Magnitude) || !IsFinite(node.Error))
                throw new NumericalRangeException("An intermediate bound of the piece majorant is outside its range.");
    }

    private void Validate(double x, FieldSide side)
    {
        if (!IsFinite(x) || ExactOrder.Less(x, 0) || ExactOrder.Greater(x, Length))
            throw new ArgumentOutOfRangeException(nameof(x));
        if (!Enum.IsDefined(side))
            throw new ArgumentOutOfRangeException(nameof(side));
        if (side == FieldSide.Interior && IsEventPosition(x))
            throw new ArgumentException("Interior requires a position inside an open event piece.", nameof(side));
    }
}
