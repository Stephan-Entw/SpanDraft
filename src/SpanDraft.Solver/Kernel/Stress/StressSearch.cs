using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// One event piece [Start, End] of a segment: the ascending power coefficient boxes (degree at most 3) of the local
/// stress gradient g in t = (x - Start) / (End - Start), and the support of the segment's section. For a manual section
/// the two components are its two side stresses (<see cref="ManualSupport"/>).
/// </summary>
internal sealed record StressPiece(double Start, double End, ImmutableArray<ExactVector> Gradient, IStressSupport Support);

/// <summary>The witness, its fibre, the exact bounds of the maximum and the number of splits.</summary>
internal sealed record StressCertificate(double Position, FieldSide Side, int Piece, StressWitness Witness,
    CandidateFraction Lower, CandidateFraction Upper, int Splits)
{
    internal StressFiber Fiber => Witness.ContourFiber;
}

/// <summary>
/// The global branch and bound search of max sign * g(x) . p over the pieces and the support of their sections
/// (docs/NUMERICS.md#stress-search-and-acceptance). The Bernstein control boxes of the gradient bound a leaf by the support
/// of their corners; representable positions with one fixed fibre give the lower bound. It closes U - L &lt;= T exactly or
/// refuses.
/// </summary>
internal static class StressSearch
{
    private static readonly CandidateFraction Half = CandidateFraction.Units(1, -1);

    private sealed record Leaf(int Piece, CandidateFraction From, CandidateFraction To, ExactVector[] Control,
        CandidateFraction Upper, int Depth, long Order);

    private sealed class LeafOrder : IComparer<Leaf>
    {
        public int Compare(Leaf? left, Leaf? right)
        {
            int upper = CandidateFraction.Compare(right!.Upper, left!.Upper);
            if (upper != 0)
                return upper;
            return left.Piece != right.Piece ? left.Piece.CompareTo(right.Piece) : left.Order.CompareTo(right.Order);
        }
    }

    // A continuation owns the original leaves, offered positions and cumulative budgets.
    internal sealed record SearchState(Func<StressCertificate> Current, Func<bool> CanSplit, Action SplitOnce)
    {
        internal StressCertificate Advance(CandidateFraction tolerance)
        {
            KernelFailureException.Require(tolerance.Sign >= 0);
            while (true)
            {
                var c = Current();
                if (CandidateFraction.Compare(c.Upper - c.Lower, tolerance) <= 0) return c;
                SplitOnce();
            }
        }
    }

    internal static StressCertificate Find(IReadOnlyList<StressPiece> pieces, int sign, CandidateFraction tolerance,
        int maximumSplits, int maximumDepth = ResultantSearch.MaximumDepth) =>
        Start(pieces, sign, maximumSplits, maximumDepth).Advance(tolerance);

    internal static SearchState Start(IReadOnlyList<StressPiece> pieces, int sign, int maximumSplits,
        int maximumDepth = ResultantSearch.MaximumDepth)
    {
        KernelFailureException.Require(pieces.Count > 0 && sign is 1 or -1);
        ImmutableArray<ImmutableArray<ExactVector>> gradients = [.. pieces.Select(p => sign > 0 ? p.Gradient
            : [.. p.Gradient.Select(c => c.Scale(CandidateFraction.Units(-1, 0)))])];
        var offered = new HashSet<(int Piece, long Position)>();
        StressCertificate? best = null;
        var leaves = new SortedSet<Leaf>(new LeafOrder());
        long order = 0;
        CandidateFraction terminalUpper = CandidateFraction.Zero;

        for (int i = 0; i < pieces.Count; i++)
        {
            Offer(i, CandidateFraction.Zero);
            Offer(i, CandidateFraction.Units(1, 0));
            Offer(i, Half);
        }
        terminalUpper = best!.Lower;
        for (int i = 0; i < pieces.Count; i++)
            Add(i, CandidateFraction.Zero, CandidateFraction.Units(1, 0), Bernstein(gradients[i]), 0,
                ExactVector.IsConstant(gradients[i]));

        int splits = 0;
        return new(Current, CanSplit, SplitOnce);

        StressCertificate Current() => best! with { Upper = Upper(), Splits = splits };
        bool CanSplit() => leaves.Count > 0 && splits < maximumSplits && leaves.Min!.Depth < maximumDepth;
        void SplitOnce()
        {
            if (leaves.Count == 0)
                throw new KernelFailureException(KernelFailureCause.Gate, "No remaining stress search leaves.");
            Leaf leaf = leaves.Min!;
            if (splits >= maximumSplits || leaf.Depth >= maximumDepth)
                throw new KernelFailureException(KernelFailureCause.Gate,
                    $"The {(sign > 0 ? "tensile maximum" : "compressive minimum")} of the bending stress cannot be certified: " +
                    $"{(splits >= maximumSplits ? "split budget" : "depth limit")} reached after {splits} split(s) in the piece " +
                    $"[{pieces[leaf.Piece].Start:R}, {pieces[leaf.Piece].End:R}] at depth {leaf.Depth}, bounds " +
                    $"[{best!.Lower.Round():R}, {Upper().Round():R}] Pa.");
            leaves.Remove(leaf);
            CandidateFraction middle = (leaf.From + leaf.To) * Half;
            Offer(leaf.Piece, middle);
            var (left, right) = ResultantSearch.Split(leaf.Control);
            Add(leaf.Piece, leaf.From, middle, left, leaf.Depth + 1);
            Add(leaf.Piece, middle, leaf.To, right, leaf.Depth + 1);
            splits++;
        }

        // Every unresolved leaf stays in the global upper bound; discarded ones do not exceed the lower bound.
        CandidateFraction Upper()
        {
            CandidateFraction upper = EngineeringAccuracy.Max(best!.Lower, terminalUpper);
            return leaves.Count > 0 ? EngineeringAccuracy.Max(upper, leaves.Min!.Upper) : upper;
        }

        void Add(int piece, CandidateFraction from, CandidateFraction to, ExactVector[] control, int depth, bool terminal = false)
        {
            CandidateFraction upper = pieces[piece].Support.Upper(control[0]);
            for (int k = 1; k < control.Length; k++)
            {
                CandidateFraction next = pieces[piece].Support.Upper(control[k]);
                if (CandidateFraction.Compare(next, upper) > 0)
                    upper = next;
            }
            if (terminal) terminalUpper = EngineeringAccuracy.Max(terminalUpper, upper);
            else if (CandidateFraction.Compare(upper, best!.Lower) > 0)
                leaves.Add(new(piece, from, to, control, upper, depth, order++));
        }

        // A witness is a stored position: t is rounded to x once and the gradient is evaluated at that x.
        void Offer(int index, CandidateFraction t)
        {
            StressPiece piece = pieces[index];
            CandidateFraction a = CandidateFraction.From(piece.Start);
            CandidateFraction h = CandidateFraction.From(piece.End) - a;
            double x = (a + h * t).Round();
            KernelFailureException.Require(ExactOrder.GreaterOrEqual(x, piece.Start) && ExactOrder.LessOrEqual(x, piece.End));
            if (Binary64.IsZero(x))
                x = 0;
            if (!offered.Add((index, ExactOrder.Key(x))))
                return;
            var (lower, fibre) = piece.Support.LowerWitness(
                ExactVector.Polynomial(gradients[index], (CandidateFraction.From(x) - a) / h));
            FieldSide side = ExactOrder.Equal(x, piece.Start) ? FieldSide.Right
                : ExactOrder.Equal(x, piece.End) ? FieldSide.Left : FieldSide.Interior;
            if (best is not null)
            {
                int comparison = CandidateFraction.Compare(lower, best.Lower);
                if (comparison < 0 || comparison == 0 && !Precedes(x, side, index, best))
                    return;
            }
            best = new(x, side, index, fibre, lower, lower, 0);
        }
    }

    /// <summary>The tie rule of equal lower bounds: earlier x, then Left before Right, then the piece order.</summary>
    private static bool Precedes(double x, FieldSide side, int piece, StressCertificate other)
    {
        int position = ExactOrder.Compare(x, other.Position);
        if (position != 0)
            return position < 0;
        if (side != other.Side)
            return side == FieldSide.Left;
        return piece < other.Piece;
    }

    /// <summary>The cubic Bernstein control boxes; all weights are nonnegative.</summary>
    internal static ExactVector[] Bernstein(ImmutableArray<ExactVector> coefficients)
    {
        KernelFailureException.Require(coefficients.Length is > 0 and <= 4);
        ExactVector C(int i) => i < coefficients.Length ? coefficients[i] : ExactVector.Zero;
        CandidateFraction third = CandidateFraction.Quotient(1, 3, 0), twoThirds = CandidateFraction.Quotient(2, 3, 0);
        return
        [
            C(0),
            C(0) + C(1).Scale(third),
            C(0) + C(1).Scale(twoThirds) + C(2).Scale(third),
            C(0) + C(1) + C(2) + C(3)
        ];
    }
}
