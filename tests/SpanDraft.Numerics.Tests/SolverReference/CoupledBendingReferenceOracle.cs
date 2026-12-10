namespace SpanDraft.Tests.SolverReference;

/// <summary>Nodal degrees of freedom of the coupled oracle, in their local order.</summary>
internal enum CoupledDof { Wy = 0, PsiY = 1, Wz = 2, PsiZ = 3 }

/// <summary>Rigid supports. Axial U is decoupled from bending and not modeled by the oracle.</summary>
internal enum CoupledSupport { Fixed, Pinned, Roller }

/// <summary>Element with constant E and section tensor J between two consecutive nodes.</summary>
internal sealed record CoupledElement(SolverExactNumber YoungsModulus, Symmetric2 J);

/// <summary>
/// Test-only exact global y/z Euler–Bernoulli finite-element oracle (docs/COUPLED_BENDING.md#reference-oracle).
/// Each component uses cubic Hermite interpolation. The strain energy 1/2 ∫ κᵀ (E J) κ dx with κ = [wy'', wz'']
/// gives K = ∫ Bᵀ (E J) B dx, so every element block (a, b) is E·J_ab times the scalar Hermite stiffness.
/// It deliberately uses no Core or Solver type, no product algorithm and no Math.NET.
/// </summary>
internal sealed class CoupledBendingReferenceOracle
{
    internal const int DofsPerNode = 4;

    private readonly SolverExactNumber[] nodes;
    private readonly CoupledElement[] elements;
    private readonly HashSet<int> restrained = [];
    private readonly Dictionary<int, SolverExactNumber> springs = [];
    private readonly Dictionary<int, SolverExactNumber> loads = [];
    // A release frees psi_z only: the right side of node i gets its own degree of freedom after the 4 N nodal ones.
    private readonly SortedDictionary<int, int> releasedPsiZ = [];
    // Distributed load per element as q(s) = q0 + q1 s in local coordinates, for the exact interior field.
    private readonly Dictionary<int, (CoupledVector Start, CoupledVector Slope)> elementLoads = [];
    private bool hasDistributedLoad;

    internal CoupledBendingReferenceOracle(IReadOnlyList<SolverExactNumber> nodePositions,
        IReadOnlyList<CoupledElement> elementProperties)
    {
        if (nodePositions.Count < 2 || elementProperties.Count != nodePositions.Count - 1)
            throw new ArgumentException("The mesh needs n ≥ 2 nodes and n − 1 elements.");
        for (int i = 1; i < nodePositions.Count; i++)
            if (nodePositions[i].CompareTo(nodePositions[i - 1]) <= 0)
                throw new ArgumentException("Node positions must increase strictly.", nameof(nodePositions));
        foreach (CoupledElement element in elementProperties)
            if (element.YoungsModulus.CompareTo(ExactRational.Zero) <= 0 ||
                element.J.A11.CompareTo(ExactRational.Zero) <= 0 ||
                element.J.Determinant.CompareTo(ExactRational.Zero) <= 0)
                throw new ArgumentException("E must be positive and J positive definite.", nameof(elementProperties));
        nodes = nodePositions.Select(ExactRational.Reduced).ToArray();
        elements = [.. elementProperties];
    }

    /// <summary>Uniform mesh of one segment per entry in <paramref name="segments"/>, each split equally.</summary>
    internal static CoupledBendingReferenceOracle Cantilever(IReadOnlyList<CantileverSegment> segments,
        int elementsPerSegment = 1)
    {
        var positions = new List<SolverExactNumber> { ExactRational.Zero };
        var properties = new List<CoupledElement>();
        SolverExactNumber start = ExactRational.Zero;
        foreach (CantileverSegment segment in segments)
        {
            for (int i = 1; i <= elementsPerSegment; i++)
            {
                positions.Add(ExactRational.Reduced(start + (segment.End - start) * ExactRational.R(i, elementsPerSegment)));
                properties.Add(new CoupledElement(segment.YoungsModulus, segment.J));
            }
            start = segment.End;
        }
        var oracle = new CoupledBendingReferenceOracle(positions, properties);
        oracle.AddSupport(0, CoupledSupport.Fixed);
        return oracle;
    }

    internal int NodeCount => nodes.Length;
    internal int DofCount => nodes.Length * DofsPerNode + releasedPsiZ.Count;
    internal int ElementCount => elements.Length;
    internal CoupledElement Element(int element) => elements[element];
    internal SolverExactNumber Position(int node) => nodes[node];
    internal int NodeAt(SolverExactNumber x) => Array.FindIndex(nodes, n => ExactRational.Same(n, x)) is var i and >= 0
        ? i : throw new ArgumentException($"No node at x = {ExactRational.Format(x)}.", nameof(x));

    internal static int Index(int node, CoupledDof dof) => node * DofsPerNode + (int)dof;

    internal void Restrain(int node, CoupledDof dof)
    {
        if (dof == CoupledDof.PsiZ && releasedPsiZ.ContainsKey(node))
            throw new InvalidOperationException("A release cannot carry a rotational restraint.");
        restrained.Add(Index(node, dof));
    }

    /// <summary>
    /// Moment release about y at an interior node: psi_z gets separate left and right degrees of freedom, so My is zero on
    /// both sides; both displacements and psi_y stay shared. Declare releases before supports, springs and loads.
    /// </summary>
    internal void AddRelease(int node)
    {
        if (node <= 0 || node >= nodes.Length - 1)
            throw new ArgumentOutOfRangeException(nameof(node), "A release must lie strictly inside the beam.");
        if (restrained.Contains(Index(node, CoupledDof.PsiZ)) || springs.ContainsKey(Index(node, CoupledDof.PsiZ)) ||
            loads.ContainsKey(Index(node, CoupledDof.PsiZ)) || hasDistributedLoad)
            throw new InvalidOperationException("Declare a release before loads and without a psi_z restraint or spring.");
        if (!releasedPsiZ.ContainsKey(node))
            releasedPsiZ[node] = nodes.Length * DofsPerNode + releasedPsiZ.Count;
    }

    internal bool IsReleased(int node) => releasedPsiZ.ContainsKey(node);

    /// <summary>The right-side psi_z degree of freedom of a released node.</summary>
    internal int RightPsiZ(int node) => releasedPsiZ[node];

    internal bool IsRestrained(int dof) => restrained.Contains(dof);

    internal void AddSupport(int node, CoupledSupport support)
    {
        Restrain(node, CoupledDof.Wy);
        Restrain(node, CoupledDof.Wz);
        if (support == CoupledSupport.Fixed)
        {
            Restrain(node, CoupledDof.PsiY);
            Restrain(node, CoupledDof.PsiZ);
        }
    }

    /// <summary>Translational spring acting in z only.</summary>
    internal void AddZSpring(int node, SolverExactNumber stiffness) => AddSpring(Index(node, CoupledDof.Wz), stiffness);

    /// <summary>Rotational spring acting on psi_z / My only.</summary>
    internal void AddRotationalZSpring(int node, SolverExactNumber stiffness) =>
        AddSpring(Index(node, CoupledDof.PsiZ), stiffness);

    private void AddSpring(int dof, SolverExactNumber stiffness)
    {
        if (dof < nodes.Length * DofsPerNode && dof % DofsPerNode == (int)CoupledDof.PsiZ &&
            releasedPsiZ.ContainsKey(dof / DofsPerNode))
            throw new InvalidOperationException("A release cannot carry a rotational spring.");
        if (stiffness.CompareTo(ExactRational.Zero) <= 0)
            throw new ArgumentOutOfRangeException(nameof(stiffness));
        springs[dof] = ExactRational.Reduced(springs.GetValueOrDefault(dof, ExactRational.Zero) + stiffness);
    }

    /// <summary>Nodal force p = [Py, Pz], work-conjugate to [wy, wz].</summary>
    internal void AddForce(int node, CoupledVector force)
    {
        AddLoad(Index(node, CoupledDof.Wy), force.Y);
        AddLoad(Index(node, CoupledDof.Wz), force.Z);
    }

    /// <summary>Nodal moment c = [Cz, Cy], work-conjugate to [psi_y, psi_z].</summary>
    internal void AddMoment(int node, CoupledVector moment)
    {
        if (releasedPsiZ.ContainsKey(node) && !ExactRational.IsZero(moment.Z))
            throw new InvalidOperationException("No moment acts on the undefined side of a release.");
        AddLoad(Index(node, CoupledDof.PsiY), moment.Y);
        AddLoad(Index(node, CoupledDof.PsiZ), moment.Z);
    }

    /// <summary>Uniform load q = [qy, qz] on one element as consistent Hermite nodal loads.</summary>
    internal void AddUniformLoad(int element, CoupledVector intensity) => AddLinearLoad(element, intensity, intensity);

    /// <summary>
    /// Linear load from qa at the left to qb at the right node of one element. The consistent Hermite nodal loads are the
    /// exact integrals of the shape functions times q: F1 = h(7qa + 3qb)/20, M1 = h^2(3qa + 2qb)/60,
    /// F2 = h(3qa + 7qb)/20, M2 = -h^2(2qa + 3qb)/60. Loads on one element superpose.
    /// </summary>
    internal void AddLinearLoad(int element, CoupledVector start, CoupledVector end)
    {
        SolverExactNumber h = Length(element);
        hasDistributedLoad = true;
        CoupledVector slope = (ExactRational.One / h) * (end - start);
        elementLoads[element] = elementLoads.TryGetValue(element, out var existing)
            ? (existing.Start + start, existing.Slope + slope) : (start, slope);
        for (int component = 0; component < 2; component++)
        {
            SolverExactNumber qa = component == 0 ? start.Y : start.Z, qb = component == 0 ? end.Y : end.Z;
            int[] dofs = ComponentDofs(element, component);
            AddLoad(dofs[0], h * (ExactRational.R(7) * qa + ExactRational.R(3) * qb) / ExactRational.R(20));
            AddLoad(dofs[1], h * h * (ExactRational.R(3) * qa + ExactRational.R(2) * qb) / ExactRational.R(60));
            AddLoad(dofs[2], h * (ExactRational.R(3) * qa + ExactRational.R(7) * qb) / ExactRational.R(20));
            AddLoad(dofs[3], ExactRational.Zero - h * h * (ExactRational.R(2) * qa + ExactRational.R(3) * qb) / ExactRational.R(60));
        }
    }

    private void AddLoad(int dof, SolverExactNumber value) =>
        loads[dof] = ExactRational.Reduced(loads.GetValueOrDefault(dof, ExactRational.Zero) + value);

    internal SolverExactNumber Load(int dof) => loads.GetValueOrDefault(dof, ExactRational.Zero);

    internal SolverExactNumber Length(int element) => ExactRational.Reduced(nodes[element + 1] - nodes[element]);

    // Local Hermite order [w1, θ1, w2, θ2] of component 0 (y) or 1 (z). The element right of a release uses the
    // right-side psi_z of its left node.
    internal int[] ComponentDofs(int element, int component) =>
    [
        element * DofsPerNode + 2 * component,
        component == 1 && releasedPsiZ.TryGetValue(element, out int right) ? right : element * DofsPerNode + 2 * component + 1,
        (element + 1) * DofsPerNode + 2 * component, (element + 1) * DofsPerNode + 2 * component + 1
    ];

    /// <summary>∫ N_i'' N_j'' dx of the cubic Hermite functions on an element of length h.</summary>
    internal static SolverExactNumber[,] HermiteBendingMatrix(SolverExactNumber h)
    {
        SolverExactNumber h2 = h * h, h3 = h2 * h;
        long[,] pattern = { { 12, 6, -12, 6 }, { 6, 4, -6, 2 }, { -12, -6, 12, -6 }, { 6, 2, -6, 4 } };
        var matrix = new SolverExactNumber[4, 4];
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
            {
                // Powers of h: translational/translational 1/h³, mixed 1/h², rotational/rotational 1/h.
                int rotations = (i % 2) + (j % 2);
                SolverExactNumber scale = rotations switch { 0 => ExactRational.One / h3, 1 => ExactRational.One / h2, _ => ExactRational.One / h };
                matrix[i, j] = ExactRational.Reduced(ExactRational.R(pattern[i, j]) * scale);
            }
        return matrix;
    }

    internal SolverExactNumber[,] GlobalStiffness()
    {
        int n = DofCount;
        var k = new SolverExactNumber[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                k[i, j] = ExactRational.Zero;
        for (int e = 0; e < elements.Length; e++)
        {
            SolverExactNumber[,] hermite = HermiteBendingMatrix(Length(e));
            Symmetric2 j = elements[e].J;
            SolverExactNumber[,] stiffness =
            {
                { j.A11, j.A12 },
                { j.A12, j.A22 }
            };
            for (int a = 0; a < 2; a++)
                for (int b = 0; b < 2; b++)
                {
                    SolverExactNumber factor = elements[e].YoungsModulus * stiffness[a, b];
                    int[] rows = ComponentDofs(e, a), columns = ComponentDofs(e, b);
                    for (int r = 0; r < 4; r++)
                        for (int c = 0; c < 4; c++)
                            k[rows[r], columns[c]] = ExactRational.Reduced(k[rows[r], columns[c]] + factor * hermite[r, c]);
                }
        }
        foreach (var (dof, value) in springs)
            k[dof, dof] = ExactRational.Reduced(k[dof, dof] + value);
        return k;
    }

    internal IReadOnlyList<int> FreeDofs => Enumerable.Range(0, DofCount).Where(d => !restrained.Contains(d)).ToArray();

    /// <summary>Stiffness restricted to the free degrees of freedom, in <see cref="FreeDofs"/> order.</summary>
    internal SolverExactNumber[,] ReducedStiffness()
    {
        SolverExactNumber[,] k = GlobalStiffness();
        IReadOnlyList<int> free = FreeDofs;
        var reduced = new SolverExactNumber[free.Count, free.Count];
        for (int i = 0; i < free.Count; i++)
            for (int j = 0; j < free.Count; j++)
                reduced[i, j] = k[free[i], free[j]];
        return reduced;
    }

    /// <summary>Exact solve. A singular reduced stiffness (a mechanism) raises <see cref="InvalidOperationException"/>.</summary>
    internal CoupledOracleSolution Solve() => Solve(FreeDofs);

    /// <summary>Solves only the listed free degrees of freedom and holds all others at zero.</summary>
    internal CoupledOracleSolution Solve(IReadOnlyList<int> active)
    {
        if (active.Any(restrained.Contains))
            throw new ArgumentException("Active degrees of freedom must be free.", nameof(active));
        SolverExactNumber[,] k = GlobalStiffness();
        var matrix = new SolverExactNumber[active.Count, active.Count];
        var rhs = new SolverExactNumber[active.Count];
        for (int i = 0; i < active.Count; i++)
        {
            rhs[i] = Load(active[i]);
            for (int j = 0; j < active.Count; j++)
                matrix[i, j] = k[active[i], active[j]];
        }
        SolverExactNumber[] solved = active.Count == 0 ? [] : SolverExactLinearAlgebra.Solve(matrix, rhs);
        var displacements = Enumerable.Repeat(ExactRational.Zero, DofCount).ToArray();
        for (int i = 0; i < active.Count; i++)
            displacements[active[i]] = solved[i];
        return new CoupledOracleSolution(this, displacements);
    }

    /// <summary>
    /// m = E J κ at the left (s = 0) or right (s = h) end of an element. Without a load bubble this equals the
    /// physical moment field only when no distributed load is present, so the query is refused otherwise.
    /// </summary>
    internal CoupledVector ElementEndMoment(SolverExactNumber[] displacements, int element, bool rightEnd)
    {
        if (hasDistributedLoad)
            throw new InvalidOperationException("E J κ is not the moment field under a distributed load without a load bubble.");
        SolverExactNumber h = Length(element);
        SolverExactNumber six = ExactRational.R(6), h2 = h * h;
        // Second derivatives of N1..N4 at s = 0 and s = h.
        SolverExactNumber[] b = rightEnd
            ? [six / h2, ExactRational.R(2) / h, ExactRational.Zero - six / h2, ExactRational.R(4) / h]
            : [ExactRational.Zero - six / h2, ExactRational.R(-4) / h, six / h2, ExactRational.R(-2) / h];
        var curvature = new SolverExactNumber[2];
        for (int component = 0; component < 2; component++)
        {
            int[] dofs = ComponentDofs(element, component);
            curvature[component] = SolverExactLinearAlgebra.Dot(dofs.Select((d, i) => (b[i], displacements[d])));
        }
        CoupledElement properties = elements[element];
        return properties.YoungsModulus * (properties.J * CoupledVector.Of(curvature[0], curvature[1]));
    }

    /// <summary>
    /// The exact interior field (w, psi, m, v) at local coordinate s of an element (docs/COUPLED_BENDING.md#reference-oracle):
    /// the cubic Hermite interpolant of the exact nodal solution plus the load bubble. For q(s) = q0 + q1 s the particular
    /// solution wp = H (q0 s^4/24 + q1 s^5/120) minus its own Hermite interpolant has zero end values and slopes, so the sum
    /// solves E J w'''' = q on the element. Then psi = w', m = E J w'' and v = m'.
    /// </summary>
    internal CoupledField FieldAt(SolverExactNumber[] displacements, int element, SolverExactNumber s)
    {
        SolverExactNumber h = Length(element);
        if (s.CompareTo(ExactRational.Zero) < 0 || s.CompareTo(h) > 0)
            throw new ArgumentOutOfRangeException(nameof(s));
        CoupledElement properties = elements[element];
        Symmetric2 compliance = properties.J.Inverse().Scale(ExactRational.One / properties.YoungsModulus);
        var (q0, q1) = elementLoads.GetValueOrDefault(element, (CoupledVector.Zero, CoupledVector.Zero));
        // Particular solution per component: H (q0 s^4/24 + q1 s^5/120).
        CoupledVector a4 = compliance * ((ExactRational.One / ExactRational.R(24)) * q0);
        CoupledVector a5 = compliance * ((ExactRational.One / ExactRational.R(120)) * q1);
        var w = new ExactPolynomial[2];
        for (int component = 0; component < 2; component++)
        {
            int[] dofs = ComponentDofs(element, component);
            ExactPolynomial nodal = ExactPolynomial.Hermite(h, displacements[dofs[0]], displacements[dofs[1]],
                displacements[dofs[2]], displacements[dofs[3]]);
            SolverExactNumber c4 = component == 0 ? a4.Y : a4.Z, c5 = component == 0 ? a5.Y : a5.Z;
            ExactPolynomial particular = new([ExactRational.Zero, ExactRational.Zero, ExactRational.Zero, ExactRational.Zero, c4, c5]);
            ExactPolynomial slope = particular.Derivative();
            ExactPolynomial bubble = particular - ExactPolynomial.Hermite(h, particular.At(ExactRational.Zero),
                slope.At(ExactRational.Zero), particular.At(h), slope.At(h));
            w[component] = nodal + bubble;
        }
        ExactPolynomial[] psi = [w[0].Derivative(), w[1].Derivative()];
        ExactPolynomial[] curvature = [psi[0].Derivative(), psi[1].Derivative()];
        ExactPolynomial[] curvatureSlope = [curvature[0].Derivative(), curvature[1].Derivative()];
        Symmetric2 stiffness = properties.J.Scale(properties.YoungsModulus);
        return new(CoupledVector.Of(w[0].At(s), w[1].At(s)), CoupledVector.Of(psi[0].At(s), psi[1].At(s)),
            stiffness * CoupledVector.Of(curvature[0].At(s), curvature[1].At(s)),
            stiffness * CoupledVector.Of(curvatureSlope[0].At(s), curvatureSlope[1].At(s)));
    }

    /// <summary>
    /// The generalized force K u - f at every degree of freedom: at a rigid support it is the exact support reaction
    /// (force conjugate to w, moment conjugate to psi), elsewhere zero for an exact solution. Springs are part of K, so a
    /// spring degree of freedom balances to zero; its reaction is -k u.
    /// </summary>
    internal SolverExactNumber[] Residual(SolverExactNumber[] displacements)
    {
        SolverExactNumber[,] k = GlobalStiffness();
        var residual = new SolverExactNumber[DofCount];
        for (int i = 0; i < DofCount; i++)
        {
            SolverExactNumber sum = ExactRational.Zero - Load(i);
            for (int j = 0; j < DofCount; j++)
                if (!ExactRational.IsZero(k[i, j]))
                    sum = sum + k[i, j] * displacements[j];
            residual[i] = ExactRational.Reduced(sum);
        }
        return residual;
    }

    internal SolverExactNumber SpringStiffness(int dof) => springs.GetValueOrDefault(dof, ExactRational.Zero);
}

internal sealed class CoupledOracleSolution(CoupledBendingReferenceOracle oracle, SolverExactNumber[] displacements)
{
    internal SolverExactNumber this[int node, CoupledDof dof] => displacements[CoupledBendingReferenceOracle.Index(node, dof)];
    internal CoupledVector W(int node) => CoupledVector.Of(this[node, CoupledDof.Wy], this[node, CoupledDof.Wz]);
    internal CoupledVector Psi(int node) => CoupledVector.Of(this[node, CoupledDof.PsiY], this[node, CoupledDof.PsiZ]);
    internal CoupledVector W(SolverExactNumber x) => W(oracle.NodeAt(x));
    internal CoupledVector Psi(SolverExactNumber x) => Psi(oracle.NodeAt(x));
    internal CoupledVector ElementEndMoment(int element, bool rightEnd) =>
        oracle.ElementEndMoment(displacements, element, rightEnd);

    internal SolverExactNumber[] Displacements => displacements;
    internal SolverExactNumber RightPsiZ(int node) => displacements[oracle.RightPsiZ(node)];

    /// <summary>Exact field at local coordinate s of an element.</summary>
    internal CoupledField FieldAt(int element, SolverExactNumber s) => oracle.FieldAt(displacements, element, s);

    /// <summary>
    /// Exact field at a global position: the right limit (element starting at or containing x) or, with
    /// <paramref name="leftLimit"/>, the left limit (element ending at or containing x). The beam ends use their element.
    /// </summary>
    internal CoupledField FieldAt(SolverExactNumber x, bool leftLimit = false)
    {
        int count = oracle.ElementCount;
        for (int e = 0; e < count; e++)
        {
            SolverExactNumber start = oracle.Position(e), end = oracle.Position(e + 1);
            bool inside = leftLimit
                ? x.CompareTo(start) > 0 && x.CompareTo(end) <= 0 || e == 0 && ExactRational.Same(x, start)
                : x.CompareTo(start) >= 0 && x.CompareTo(end) < 0 || e == count - 1 && ExactRational.Same(x, end);
            if (inside)
                return oracle.FieldAt(displacements, e, ExactRational.Reduced(x - start));
        }
        throw new ArgumentOutOfRangeException(nameof(x));
    }

    /// <summary>Generalized support reaction at a degree of freedom: K u - f for a rigid one, -k u for a spring.</summary>
    internal SolverExactNumber Reaction(int dof) =>
        oracle.IsRestrained(dof) ? oracle.Residual(displacements)[dof]
            : ExactRational.Reduced(ExactRational.Zero - oracle.SpringStiffness(dof) * displacements[dof]);
}

/// <summary>Exact y/z field values w, psi, m = [Mz, My] and v = [Vy, Vz] at one point.</summary>
internal sealed record CoupledField(CoupledVector W, CoupledVector Psi, CoupledVector M, CoupledVector V);

/// <summary>A test-only polynomial with exact rational coefficients, lowest power first.</summary>
internal sealed class ExactPolynomial(IReadOnlyList<SolverExactNumber> coefficients)
{
    internal IReadOnlyList<SolverExactNumber> Coefficients { get; } = coefficients.Select(ExactRational.Reduced).ToArray();

    internal SolverExactNumber At(SolverExactNumber x)
    {
        SolverExactNumber sum = ExactRational.Zero;
        for (int i = Coefficients.Count - 1; i >= 0; i--)
            sum = ExactRational.Reduced(sum * x + Coefficients[i]);
        return sum;
    }

    internal ExactPolynomial Derivative() =>
        new(Coefficients.Count <= 1 ? [ExactRational.Zero]
            : Coefficients.Skip(1).Select((c, i) => c * ExactRational.R(i + 1)).ToArray());

    internal ExactPolynomial Integral() =>
        new(new[] { ExactRational.Zero }.Concat(Coefficients.Select((c, i) => c / ExactRational.R(i + 1))).ToArray());

    public static ExactPolynomial operator +(ExactPolynomial a, ExactPolynomial b) => Combine(a, b, ExactRational.One);
    public static ExactPolynomial operator -(ExactPolynomial a, ExactPolynomial b) => Combine(a, b, ExactRational.R(-1));

    private static ExactPolynomial Combine(ExactPolynomial a, ExactPolynomial b, SolverExactNumber sign)
    {
        int n = Math.Max(a.Coefficients.Count, b.Coefficients.Count);
        return new(Enumerable.Range(0, n).Select(i =>
            (i < a.Coefficients.Count ? a.Coefficients[i] : ExactRational.Zero) +
            sign * (i < b.Coefficients.Count ? b.Coefficients[i] : ExactRational.Zero)).ToArray());
    }

    /// <summary>The cubic with values w0, w1 and slopes t0, t1 at 0 and h.</summary>
    internal static ExactPolynomial Hermite(SolverExactNumber h, SolverExactNumber w0, SolverExactNumber t0,
        SolverExactNumber w1, SolverExactNumber t1)
    {
        SolverExactNumber a2 = (ExactRational.R(3) * (w1 - w0) - h * (ExactRational.R(2) * t0 + t1)) / (h * h);
        SolverExactNumber a3 = (ExactRational.R(2) * (w0 - w1) + h * (t0 + t1)) / (h * h * h);
        return new([w0, t0, a2, a3]);
    }
}
