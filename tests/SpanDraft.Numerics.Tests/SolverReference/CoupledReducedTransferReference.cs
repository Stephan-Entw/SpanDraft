using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests.SolverReference;

/// <summary>
/// The exact reduced transfer system of an installed beam (https://github.com/Stephan-Entw/SpanDraft/blob/72ed168ef068ae86d4948e257802a4ba8e93dc8f/docs/COUPLED_SOLVER_VERIFICATION.md#11-complete-the-reference-oracle, reference R2),
/// assembled in SI units from exact rationals of the model, independently of the production station model, compliance,
/// load integrals and rounding. A component is c = 2 q + j for the quantity q (0 w, 1 psi, 2 m, 3 v) and the direction j
/// (0 y, 1 z); an equation is (station, direction, quantity). The unknowns are the right-side states; prescribed are rigid
/// displacements and slopes, the right My of a release and the exterior m and v right of the last station.
/// The exact solve is checked against the Hermite oracle, so this second reference rests on independent mechanics.
/// </summary>
internal sealed class CoupledReducedTransferReference
{
    private readonly List<(int Station, int Direction, int Quantity)> equations = [];
    private readonly Dictionary<(int, int, int), Dictionary<(int Station, int Component), SolverExactNumber>> rows = [];
    private readonly Dictionary<(int, int, int), SolverExactNumber> rhs = [];

    private CoupledReducedTransferReference(CoupledReferenceModel model)
    {
        Stations = model.StationPositions();
        int count = Stations.Length;
        RigidWy = new bool[count];
        RigidWz = new bool[count];
        RigidPsiY = new bool[count];
        RigidPsiZ = new bool[count];
        Release = new bool[count];
        TranslationalSpring = Enumerable.Repeat(Zero, count).ToArray();
        RotationalSpring = Enumerable.Repeat(Zero, count).ToArray();
        for (int i = 0; i < count; i++)
        {
            SolverExactNumber x = Stations[i];
            foreach (var (position, kind) in model.Supports.Where(s => Same(s.Position, x)))
            {
                RigidWy[i] = RigidWz[i] = true;
                RigidPsiY[i] = RigidPsiZ[i] |= kind == CoupledSupport.Fixed;
            }
            foreach (ReferenceSpring spring in model.Springs.Where(s => Same(s.Position, x)))
            {
                RigidWy[i] |= spring.RigidTranslation || !IsZero(spring.Translational);
                RigidWz[i] |= spring.RigidTranslation;
                RigidPsiY[i] |= !IsZero(spring.Rotational);
                TranslationalSpring[i] = spring.Translational;
                RotationalSpring[i] = spring.Rotational;
            }
            Release[i] = model.Releases.Any(r => Same(r, x));
        }
        Unknowns = [.. Enumerable.Range(0, count).SelectMany(i => Enumerable.Range(0, 8).Select(c => (i, c)))
            .Where(u => !IsPrescribed(u.i, u.c))];

        for (int i = 0; i < count; i++)
        {
            SolverExactNumber t = Zero;
            Symmetric2 h = default;
            var p = new SolverExactNumber[5];
            if (i > 0)
            {
                t = Reduced(Stations[i] - Stations[i - 1]);
                h = model.SectionOf(Stations[i - 1], Stations[i]).Compliance;
                for (int order = 1; order <= 4; order++)
                    p[order] = LoadIntegral(model, Stations[i - 1], Stations[i], order);
            }
            SolverExactNumber force = Sum(model.Forces.Where(f => Same(f.Position, Stations[i])).Select(f => f.Pz));
            SolverExactNumber moment = Sum(model.Moments.Where(m => Same(m.Position, Stations[i])).Select(m => m.Cy));
            for (int q = 0; q < 4; q++)
                for (int j = 0; j < 2; j++)
                {
                    bool present = q switch
                    {
                        0 => i > 0,
                        1 => i > 0 && !(j == 1 && Release[i]),
                        2 => !(j == 0 ? RigidPsiY[i] : RigidPsiZ[i]),
                        _ => !(j == 0 ? RigidWy[i] : RigidWz[i])
                    };
                    if (!present)
                        continue;
                    var key = (i, j, q);
                    equations.Add(key);
                    var row = new Dictionary<(int, int), SolverExactNumber>();
                    rows[key] = row;
                    Add(row, i, 2 * q + j, One);
                    SolverExactNumber value = Zero;
                    if (i > 0)
                    {
                        Add(row, i - 1, 2 * q + j, R(-1));
                        for (int k = 0; k < 2; k++)
                        {
                            SolverExactNumber hjk = H(h, j, k);
                            switch (q)
                            {
                                case 0:
                                    Add(row, i - 1, 4 + k, Zero - t * t / R(2) * hjk);
                                    Add(row, i - 1, 6 + k, Zero - t * t * t / R(6) * hjk);
                                    break;
                                case 1:
                                    Add(row, i - 1, 4 + k, Zero - t * hjk);
                                    Add(row, i - 1, 6 + k, Zero - t * t / R(2) * hjk);
                                    break;
                            }
                        }
                        switch (q)
                        {
                            case 0:
                                Add(row, i - 1, 2 + j, Zero - t);
                                value = H(h, j, 1) * p[4];
                                break;
                            case 1:
                                value = H(h, j, 1) * p[3];
                                break;
                            case 2:
                                Add(row, i - 1, 6 + j, Zero - t);
                                value = j == 1 ? p[2] : Zero;
                                break;
                            default:
                                value = j == 1 ? p[1] : Zero;
                                break;
                        }
                    }
                    if (j == 1 && q == 2)
                    {
                        Add(row, i, 3, Zero - RotationalSpring[i]);
                        value = value - moment;
                    }
                    if (j == 1 && q == 3)
                    {
                        Add(row, i, 1, TranslationalSpring[i]);
                        value = value + force;
                    }
                    rhs[key] = Reduced(value);
                }
        }
    }

    internal SolverExactNumber[] Stations { get; }
    internal bool[] RigidWy { get; }
    internal bool[] RigidWz { get; }
    internal bool[] RigidPsiY { get; }
    internal bool[] RigidPsiZ { get; }
    internal bool[] Release { get; }
    internal SolverExactNumber[] TranslationalSpring { get; }
    internal SolverExactNumber[] RotationalSpring { get; }
    internal IReadOnlyList<(int Station, int Component)> Unknowns { get; }
    internal IReadOnlyList<(int Station, int Direction, int Quantity)> Equations => equations;

    internal static CoupledReducedTransferReference Create(CoupledReferenceModel model) => new(model);

    internal bool IsPrescribed(int station, int component) => component switch
    {
        0 => RigidWy[station],
        1 => RigidWz[station],
        2 => RigidPsiY[station],
        3 => RigidPsiZ[station],
        5 => Release[station] || station == Stations.Length - 1,
        _ => station == Stations.Length - 1
    };

    /// <summary>The exact SI coefficient of an unknown in an equation (zero when absent or prescribed).</summary>
    internal SolverExactNumber Coefficient((int Station, int Direction, int Quantity) equation, (int Station, int Component) unknown) =>
        IsPrescribed(unknown.Station, unknown.Component) ? Zero
            : rows[equation].GetValueOrDefault(unknown, Zero);

    internal SolverExactNumber Rhs((int Station, int Direction, int Quantity) equation) => rhs[equation];

    /// <summary>
    /// The coefficient and RHS in normalized units: an unknown of quantity q is x 2^-e_q and an equation of quantity q is
    /// divided by 2^e_q, for the state exponents e = [e_w, e_psi, e_m, e_v].
    /// </summary>
    internal SolverExactNumber NormalizedCoefficient((int Station, int Direction, int Quantity) equation,
        (int Station, int Component) unknown, IReadOnlyList<int> stateExponents) =>
        Reduced(Coefficient(equation, unknown) *
            SolverExactNumber.PowerOfTwo(stateExponents[unknown.Component / 2] - stateExponents[equation.Quantity]));

    internal SolverExactNumber NormalizedRhs((int Station, int Direction, int Quantity) equation, IReadOnlyList<int> stateExponents) =>
        Reduced(Rhs(equation) * SolverExactNumber.PowerOfTwo(-stateExponents[equation.Quantity]));

    /// <summary>The exact right-side states in SI units, indexed [station, component]; prescribed components are zero.</summary>
    internal SolverExactNumber[,] Solve()
    {
        Assert.Equal(Unknowns.Count, Equations.Count);
        int n = Unknowns.Count;
        var a = new SolverExactNumber[n, n];
        var b = new SolverExactNumber[n];
        for (int r = 0; r < n; r++)
        {
            b[r] = Rhs(Equations[r]);
            for (int c = 0; c < n; c++)
                a[r, c] = Coefficient(Equations[r], Unknowns[c]);
        }
        SolverExactNumber[] x = SolverExactLinearAlgebra.Solve(a, b);
        var states = new SolverExactNumber[Stations.Length, 8];
        for (int i = 0; i < Stations.Length; i++)
            for (int c = 0; c < 8; c++)
                states[i, c] = Zero;
        for (int u = 0; u < n; u++)
            states[Unknowns[u].Station, Unknowns[u].Component] = x[u];
        return states;
    }

    private static SolverExactNumber H(Symmetric2 h, int j, int k) => (j, k) switch
    {
        (0, 0) => h.A11,
        (1, 1) => h.A22,
        _ => h.A12
    };

    private static void Add(Dictionary<(int, int), SolverExactNumber> row, int station, int component, SolverExactNumber value) =>
        row[(station, component)] = Reduced(row.GetValueOrDefault((station, component), Zero) + value);

    private static SolverExactNumber Sum(IEnumerable<SolverExactNumber> values) =>
        values.Aggregate(Zero, (sum, value) => Reduced(sum + value));

    /// <summary>
    /// The p-th load integral P_p at x = end of the loads of the open interval (start, end): a force F at a contributes
    /// F (x - a)^(p-1) / (p-1)!, a moment C contributes -C (x - a)^(p-2) / (p-2)! for p &gt;= 2, and a line load the
    /// integral of q(s) (x - s)^(p-1) / (p-1)! over its part inside the interval.
    /// </summary>
    internal static SolverExactNumber LoadIntegral(CoupledReferenceModel model, SolverExactNumber start,
        SolverExactNumber end, int p)
    {
        SolverExactNumber x = end, total = Zero;
        foreach (var (a, f) in model.Forces)
            if (a.CompareTo(start) > 0 && a.CompareTo(end) < 0)
                total = total + f * Power(x - a, p - 1) / Factorial(p - 1);
        if (p >= 2)
            foreach (var (a, c) in model.Moments)
                if (a.CompareTo(start) > 0 && a.CompareTo(end) < 0)
                    total = total - c * Power(x - a, p - 2) / Factorial(p - 2);
        foreach (ReferenceLineLoad load in model.LineLoads)
        {
            SolverExactNumber u0 = Max(load.Start, start), u1 = Min(load.End, end);
            if (u1.CompareTo(u0) <= 0)
                continue;
            // With u = x - s: q(x - u) = alpha + beta u, integrated against u^(p-1) / (p-1)! over [x - u1, x - u0].
            SolverExactNumber slope = (load.EndIntensity - load.StartIntensity) / (load.End - load.Start);
            SolverExactNumber alpha = load.IntensityAt(x), beta = Zero - slope;
            SolverExactNumber low = x - u1, high = x - u0;
            total = total + alpha * (Power(high, p) - Power(low, p)) / Factorial(p) +
                beta * (Power(high, p + 1) - Power(low, p + 1)) / (R(p + 1) * Factorial(p - 1));
        }
        return Reduced(total);
    }

    private static SolverExactNumber Power(SolverExactNumber value, int exponent)
    {
        SolverExactNumber result = One;
        for (int i = 0; i < exponent; i++)
            result = Reduced(result * value);
        return result;
    }

    private static SolverExactNumber Factorial(int n) => R(Enumerable.Range(1, Math.Max(n, 0)).Aggregate(1L, (a, b) => a * b));
    private static SolverExactNumber Max(SolverExactNumber a, SolverExactNumber b) => a.CompareTo(b) >= 0 ? a : b;
    private static SolverExactNumber Min(SolverExactNumber a, SolverExactNumber b) => a.CompareTo(b) <= 0 ? a : b;
}
