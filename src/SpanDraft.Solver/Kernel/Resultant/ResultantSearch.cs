using System.Collections.Immutable;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// The certificate of a search: the witness, the exact squared lower bound of the norm there, the exact squared upper
/// bound of the norm over every piece and the number of splits.
/// </summary>
internal sealed record ResultantCertificate(double Position, FieldSide Side, int Piece, CandidateFraction LowerSquared,
    CandidateFraction UpperSquared, int Splits);

/// <summary>
/// The global branch and bound search of the maximum norm (docs/NUMERICS.md#continuous-resultant-certificates): the Bernstein
/// control boxes of a piece bound its curve by their convex hull, exact de Casteljau halving tightens the bound, and the
/// lower bound comes from representable positions. Every decision is exact. It either closes the gap
/// sqrt(U2) - sqrt(L2) &lt;= T or refuses; there is no approximate result.
/// </summary>
internal static class ResultantSearch
{
    internal const int MaximumDepth = 128;
    private const int Degree = 5;
    private static readonly CandidateFraction Half = CandidateFraction.Units(1, -1);
    private static readonly int[][] Binomial =
        [[1], [1, 1], [1, 2, 1], [1, 3, 3, 1], [1, 4, 6, 4, 1], [1, 5, 10, 10, 5, 1]];

    private sealed record Leaf(int Piece, CandidateFraction From, CandidateFraction To, ExactVector[] Control,
        CandidateFraction Upper, int Depth, long Order);

    /// <summary>Largest upper bound first; then the piece order and the insertion order.</summary>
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

    internal static int SplitBudget(int pieces) => checked(4096 + 64 * pieces);

    /// <summary>sqrt(upper) - sqrt(lower) &lt;= tolerance for 0 &lt;= lower &lt;= upper and tolerance &gt;= 0, decided exactly.</summary>
    internal static bool GapClosed(CandidateFraction upper, CandidateFraction lower, CandidateFraction tolerance)
    {
        CandidateFraction square = tolerance * tolerance;
        CandidateFraction d = upper - lower - square;
        // The sign decides first: squaring a negative difference would lose it.
        return d.Sign <= 0 || CandidateFraction.Compare(d * d, CandidateFraction.Units(4, 0) * square * lower) <= 0;
    }

    internal static ResultantCertificate Find(IReadOnlyList<ResultantPiece> pieces, CandidateFraction tolerance,
        int maximumSplits, int maximumDepth = MaximumDepth,
        ResultantQuantity quantity = ResultantQuantity.Displacement,
        Func<ResultantCertificate, bool>? accept = null, Func<ResultantCertificate, bool>? alternativeAccept = null)
    {
        KernelFailureException.Require(pieces.Count > 0 && tolerance.Sign >= 0);
        foreach (ResultantPiece piece in pieces)
            KernelFailureException.Require(!piece.Coefficients(quantity).IsDefaultOrEmpty);
        var offered = new HashSet<(int Piece, long Position)>();
        ResultantCertificate? best = null;
        var leaves = new SortedSet<Leaf>(new LeafOrder());
        long order = 0;
        CandidateFraction terminalUpper = CandidateFraction.Zero;

        for (int i = 0; i < pieces.Count; i++)
        {
            Offer(i, CandidateFraction.Zero);
            Offer(i, CandidateFraction.Units(1, 0));
            Offer(i, Half);
        }
        for (int i = 0; i < pieces.Count; i++)
            Add(i, CandidateFraction.Zero, CandidateFraction.Units(1, 0), Bernstein(pieces[i].Coefficients(quantity)), 0,
                ExactVector.IsConstant(pieces[i].Coefficients(quantity)));

        int splits = 0;
        while (true)
        {
            var current = best! with { UpperSquared = Upper(), Splits = splits };
            if (GapClosed(current.UpperSquared, current.LowerSquared, tolerance) && (accept is null || accept(current)) ||
                alternativeAccept?.Invoke(current) == true)
                return current;
            if (leaves.Count == 0)
                throw new KernelFailureException(KernelFailureCause.Gate, "The resultant value cannot meet the engineering accuracy contract.");
            Leaf leaf = leaves.Min!;
            if (splits >= maximumSplits || leaf.Depth >= maximumDepth)
                throw new KernelFailureException(KernelFailureCause.Gate,
                    $"The resultant {quantity} maximum cannot be certified: " +
                    $"{(splits >= maximumSplits ? "split budget" : "depth limit")} reached after {splits} split(s) in the piece " +
                    $"[{pieces[leaf.Piece].Start:R}, {pieces[leaf.Piece].End:R}] at depth {leaf.Depth}.");
            leaves.Remove(leaf);
            CandidateFraction middle = (leaf.From + leaf.To) * Half;
            Offer(leaf.Piece, middle);
            var (left, right) = Split(leaf.Control);
            Add(leaf.Piece, leaf.From, middle, left, leaf.Depth + 1);
            Add(leaf.Piece, middle, leaf.To, right, leaf.Depth + 1);
            splits++;
        }

        // Every unresolved leaf stays in the global upper bound; discarded ones do not exceed the lower bound.
        CandidateFraction Upper()
        {
            CandidateFraction upper = EngineeringAccuracy.Max(best!.LowerSquared, terminalUpper);
            return leaves.Count > 0 ? EngineeringAccuracy.Max(upper, leaves.Min!.Upper) : upper;
        }

        void Add(int piece, CandidateFraction from, CandidateFraction to, ExactVector[] control, int depth, bool terminal = false)
        {
            CandidateFraction upper = control[0].UpperNormSquared();
            for (int k = 1; k < control.Length; k++)
            {
                CandidateFraction next = control[k].UpperNormSquared();
                if (CandidateFraction.Compare(next, upper) > 0)
                    upper = next;
            }
            if (terminal) terminalUpper = EngineeringAccuracy.Max(terminalUpper, upper);
            else if (CandidateFraction.Compare(upper, best!.LowerSquared) > 0)
                leaves.Add(new(piece, from, to, control, upper, depth, order++));
        }

        // A witness is a stored position: t is rounded to x once and the polynomial is evaluated at that x.
        void Offer(int index, CandidateFraction t)
        {
            ResultantPiece piece = pieces[index];
            CandidateFraction a = CandidateFraction.From(piece.Start);
            CandidateFraction h = CandidateFraction.From(piece.End) - a;
            double x = (a + h * t).Round();
            KernelFailureException.Require(ExactOrder.GreaterOrEqual(x, piece.Start) && ExactOrder.LessOrEqual(x, piece.End));
            if (Binary64.IsZero(x))
                x = 0;
            if (!offered.Add((index, ExactOrder.Key(x))))
                return;
            CandidateFraction lower = ExactVector
                .Polynomial(piece.Coefficients(quantity), (CandidateFraction.From(x) - a) / h).LowerNormSquared();
            FieldSide side = ExactOrder.Equal(x, piece.Start) ? FieldSide.Right
                : ExactOrder.Equal(x, piece.End) ? FieldSide.Left : FieldSide.Interior;
            if (best is not null)
            {
                int comparison = CandidateFraction.Compare(lower, best.LowerSquared);
                if (comparison < 0 || comparison == 0 && !Precedes(x, side, index, best))
                    return;
            }
            best = new(x, side, index, lower, lower, 0);
        }
    }

    /// <summary>The tie rule of equal lower bounds: earlier x, then Left before Right, then the piece order.</summary>
    private static bool Precedes(double x, FieldSide side, int piece, ResultantCertificate other)
    {
        int position = ExactOrder.Compare(x, other.Position);
        if (position != 0)
            return position < 0;
        if (side != other.Side)
            return side == FieldSide.Left;
        return piece < other.Piece;
    }

    /// <summary>b_k = sum_{j &lt;= k} C(k, j) / C(5, j) c_j; all weights are nonnegative.</summary>
    internal static ExactVector[] Bernstein(ImmutableArray<ExactVector> coefficients)
    {
        KernelFailureException.Require(coefficients.Length is > 0 and <= Degree + 1);
        var control = new ExactVector[Degree + 1];
        for (int k = 0; k <= Degree; k++)
        {
            ExactVector sum = ExactVector.Zero;
            for (int j = 0; j <= k && j < coefficients.Length; j++)
                sum += coefficients[j].Scale(CandidateFraction.Quotient(Binomial[k][j], Binomial[Degree][j], 0));
            control[k] = sum;
        }
        return control;
    }

    /// <summary>Exact de Casteljau halving of the control boxes.</summary>
    internal static (ExactVector[] Left, ExactVector[] Right) Split(ExactVector[] control)
    {
        int count = control.Length;
        var left = new ExactVector[count];
        var right = new ExactVector[count];
        var row = (ExactVector[])control.Clone();
        for (int level = 0; level < count; level++)
        {
            left[level] = row[0];
            right[count - 1 - level] = row[count - 1 - level];
            for (int i = 0; i < count - 1 - level; i++)
                row[i] = (row[i] + row[i + 1]).Scale(Half);
        }
        return (left, right);
    }
}
