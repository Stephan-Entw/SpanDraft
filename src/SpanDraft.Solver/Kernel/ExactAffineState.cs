namespace SpanDraft.Solver.Kernel;

// A bounded, exact feasibility computation. No floating-point tolerance and no numeric solve.
// A budget refusal proves nothing. The caller must distinguish it from a contradiction.
internal sealed class ZeroProofBudget
{
    internal const int DefaultOperations = 100_000;
    private const long MaxBits = 8192, MaxExponent = 16384;
    private int remaining;
    internal ZeroProofBudget(int operations) => remaining = operations;
    internal sealed class Exhausted : Exception { }
    internal CandidateFraction Check(CandidateFraction q)
    {
        if (--remaining < 0 || q.Numerator.GetBitLength() > MaxBits || q.Denominator.GetBitLength() > MaxBits ||
            q.Exponent < -MaxExponent || q.Exponent > MaxExponent)
            throw new Exhausted();
        return q;
    }
    internal CandidateFraction Add(CandidateFraction a, CandidateFraction b) => Check(a + b);
    internal CandidateFraction Sub(CandidateFraction a, CandidateFraction b) => Check(a - b);
    internal CandidateFraction Mul(CandidateFraction a, CandidateFraction b) => Check(a * b);
    internal CandidateFraction Div(CandidateFraction a, CandidateFraction b) => Check(a / b);
    internal CandidateFraction Q(double x) => Check(CandidateFraction.From(x));
}

// The affine set p + span(B). Restrict intersects it with a coordinate equality;
// Free projects away the old value of a coordinate and admits an arbitrary new value.
// Row operations are exact; a column basis never has more than Dimension members.
internal sealed class ExactAffineState
{
    private readonly ZeroProofBudget budget;
    private readonly CandidateFraction[] p;
    private List<CandidateFraction[]> basis = [];
    private static readonly CandidateFraction One = CandidateFraction.Units(1, 0);
    internal bool Consistent { get; private set; } = true;
    internal int Dimension => p.Length;
    internal int Rank => basis.Count;

    internal ExactAffineState(int dimension, int initialFree, ZeroProofBudget budget)
    {
        this.budget = budget;
        p = new CandidateFraction[dimension];
        Array.Fill(p, CandidateFraction.Zero);
        for (int i = 0; i < initialFree; i++) basis.Add(Unit(i));
    }

    private CandidateFraction[] Unit(int i)
    {
        var v = new CandidateFraction[Dimension];
        Array.Fill(v, CandidateFraction.Zero);
        v[i] = One;
        return v;
    }

    internal void Fix(int coordinate, CandidateFraction value)
    {
        if (!Consistent) return;
        CandidateFraction rhs = budget.Sub(value, p[coordinate]);
        int pivot = basis.FindIndex(v => !v[coordinate].IsZero);
        if (pivot < 0) { Consistent = rhs.IsZero; return; }
        var column = basis[pivot];
        CandidateFraction divisor = column[coordinate];
        AddMultiple(p, column, budget.Div(rhs, divisor));
        for (int k = 0; k < basis.Count; k++)
            if (k != pivot) AddMultiple(basis[k], column, -budget.Div(basis[k][coordinate], divisor));
        basis.RemoveAt(pivot);
    }

    internal void Shift(int coordinate, CandidateFraction value)
    {
        if (Consistent) p[coordinate] = budget.Add(p[coordinate], value);
    }

    // dst <- dst + factor * src for every point of the affine set; dst != src.
    internal void AddScaled(int dst, int src, CandidateFraction factor)
    {
        if (!Consistent || factor.IsZero) return;
        p[dst] = budget.Add(p[dst], budget.Mul(factor, p[src]));
        foreach (var b in basis) b[dst] = budget.Add(b[dst], budget.Mul(factor, b[src]));
    }

    internal void Free(int coordinate)
    {
        if (!Consistent) return;
        basis.Add(Unit(coordinate));
        var reduced = new List<CandidateFraction[]>();
        var pivots = new List<int>();
        foreach (var column in basis)
        {
            var v = (CandidateFraction[])column.Clone();
            for (int k = 0; k < reduced.Count; k++) AddMultiple(v, reduced[k], -v[pivots[k]]);
            int pivot = Array.FindIndex(v, x => !x.IsZero);
            if (pivot < 0) continue;
            CandidateFraction divisor = v[pivot];
            for (int j = 0; j < v.Length; j++) v[j] = budget.Div(v[j], divisor);
            reduced.Add(v); pivots.Add(pivot);
        }
        basis = reduced;
        KernelFailureException.Require(basis.Count <= Dimension);
    }

    private void AddMultiple(CandidateFraction[] dst, CandidateFraction[] src, CandidateFraction factor)
    {
        if (factor.IsZero) return;
        for (int j = 0; j < Dimension; j++) dst[j] = budget.Add(dst[j], budget.Mul(factor, src[j]));
    }
}
