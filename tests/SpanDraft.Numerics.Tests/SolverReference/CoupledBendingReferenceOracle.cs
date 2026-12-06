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
    private readonly SolverExactNumber[] loads;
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
        loads = Enumerable.Repeat(ExactRational.Zero, DofCount).ToArray();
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
    internal int DofCount => nodes.Length * DofsPerNode;
    internal SolverExactNumber Position(int node) => nodes[node];
    internal int NodeAt(SolverExactNumber x) => Array.FindIndex(nodes, n => ExactRational.Same(n, x)) is var i and >= 0
        ? i : throw new ArgumentException($"No node at x = {ExactRational.Format(x)}.", nameof(x));

    internal static int Index(int node, CoupledDof dof) => node * DofsPerNode + (int)dof;

    internal void Restrain(int node, CoupledDof dof) => restrained.Add(Index(node, dof));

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
        AddLoad(Index(node, CoupledDof.PsiY), moment.Y);
        AddLoad(Index(node, CoupledDof.PsiZ), moment.Z);
    }

    /// <summary>Uniform load q = [qy, qz] on one element as consistent Hermite nodal loads.</summary>
    internal void AddUniformLoad(int element, CoupledVector intensity)
    {
        SolverExactNumber h = Length(element);
        hasDistributedLoad = true;
        for (int component = 0; component < 2; component++)
        {
            SolverExactNumber q = component == 0 ? intensity.Y : intensity.Z;
            SolverExactNumber force = q * h / ExactRational.R(2), moment = q * h * h / ExactRational.R(12);
            int[] dofs = ComponentDofs(element, component);
            AddLoad(dofs[0], force);
            AddLoad(dofs[1], moment);
            AddLoad(dofs[2], force);
            AddLoad(dofs[3], ExactRational.Zero - moment);
        }
    }

    private void AddLoad(int dof, SolverExactNumber value) => loads[dof] = ExactRational.Reduced(loads[dof] + value);

    private SolverExactNumber Length(int element) => ExactRational.Reduced(nodes[element + 1] - nodes[element]);

    // Local Hermite order [w1, θ1, w2, θ2] of component 0 (y) or 1 (z).
    private static int[] ComponentDofs(int element, int component) =>
    [
        element * DofsPerNode + 2 * component, element * DofsPerNode + 2 * component + 1,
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
            rhs[i] = loads[active[i]];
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
}
