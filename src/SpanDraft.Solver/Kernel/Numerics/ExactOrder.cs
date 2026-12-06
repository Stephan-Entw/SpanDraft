using static SpanDraft.Solver.Kernel.Binary64;

namespace SpanDraft.Solver.Kernel;

/// <summary>
/// Order and identity of stored Binary64 values from their bits, independent of the DAZ/FTZ state of the calling
/// thread. Compare agrees with <see cref="double.CompareTo(double)"/> for every value in gradual mode: both zeros are
/// equal, NaN precedes everything and equals every NaN. A native comparison reads a subnormal as zero under DAZ, which
/// would merge distinct stored positions.
/// </summary>
internal static class ExactOrder
{
    /// <summary>An order-preserving key: the sign-magnitude bits as a two's complement integer, zeros at 0.</summary>
    internal static long Key(double value)
    {
        if (IsNaN(value))
            return long.MinValue;
        long magnitude = (long)MagnitudeBits(value);
        return IsNegative(value) ? -magnitude : magnitude;
    }

    internal static int Compare(double left, double right) => Key(left).CompareTo(Key(right));

    // The relational helpers are the native relations of gradual mode for every operand: false when one is NaN.
    internal static bool Equal(double left, double right) => Ordered(left, right) && Key(left) == Key(right);
    internal static bool Less(double left, double right) => Ordered(left, right) && Key(left) < Key(right);
    internal static bool LessOrEqual(double left, double right) => Ordered(left, right) && Key(left) <= Key(right);
    internal static bool Greater(double left, double right) => Ordered(left, right) && Key(left) > Key(right);
    internal static bool GreaterOrEqual(double left, double right) => Ordered(left, right) && Key(left) >= Key(right);

    /// <summary>
    /// <see cref="Math.Max(double, double)"/> decided from the bits: a NaN operand is returned (the first one if both are),
    /// +0 is larger than -0.
    /// </summary>
    internal static double Max(double left, double right)
    {
        if (IsNaN(left))
            return left;
        if (IsNaN(right))
            return right;
        int order = Compare(left, right);
        if (order != 0)
            return order > 0 ? left : right;
        return IsNegative(right) ? left : right;
    }

    /// <summary><see cref="Math.Min(double, double)"/> decided from the bits: -0 is smaller than +0.</summary>
    internal static double Min(double left, double right)
    {
        if (IsNaN(left))
            return left;
        if (IsNaN(right))
            return right;
        int order = Compare(left, right);
        if (order != 0)
            return order < 0 ? left : right;
        return IsNegative(left) ? left : right;
    }

    private static bool Ordered(double left, double right) => !IsNaN(left) && !IsNaN(right);
}

/// <summary>Collection comparer for stored positions with the semantics of <see cref="ExactOrder"/>.</summary>
internal sealed class ExactPositionComparer : IComparer<double>, IEqualityComparer<double>
{
    internal static readonly ExactPositionComparer Instance = new();

    private ExactPositionComparer()
    {
    }

    public int Compare(double x, double y) => ExactOrder.Compare(x, y);
    public bool Equals(double x, double y) => ExactOrder.Key(x) == ExactOrder.Key(y);
    public int GetHashCode(double obj) => ExactOrder.Key(obj).GetHashCode();
}
