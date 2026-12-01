namespace SpanDraft.Desktop.State;

/// <summary>
/// Positions that are sums of entered lengths: segment boundaries, the beam length of a segment chain and a distance
/// from a segment start. Entered values are decimal numbers, so their sum is the decimal sum: 100 + 100 + 100 mm is
/// 300 mm, not the binary 0.30000000000000004 m beside it, which the display would mark as rounded (≈ 300).
/// </summary>
internal static class LengthSums
{
    /// <summary>The sum of two lengths in metres, as the decimal sum of the values the user entered.</summary>
    public static double Add(double a, double b)
    {
        double sum = a + b;
        if (!IsEntered(a) || !IsEntered(b) || !double.IsFinite(sum)) return sum;
        double exact = (double)((decimal)a + (decimal)b);
        // Only rounding noise is corrected, never more.
        return Math.Abs(exact - sum) <= 4 * Math.Max(Math.BitIncrement(Math.Abs(sum)) - Math.Abs(sum), double.Epsilon)
            ? exact : sum;
    }

    // A value that a decimal of at most 15 significant digits represents exactly, as every typed value does. A double
    // converts to a decimal rounded to 15 digits, so this is the case when that decimal converts back to the same double.
    // Derived values such as the difference of two boundaries usually have more digits and keep the binary sum.
    private static bool IsEntered(double value) =>
        value == 0 || Math.Abs(value) is >= 1e-12 and <= 1e12 && (double)(decimal)value == value;

    /// <summary>The running sum of several lengths, added in order.</summary>
    public static double Sum(IEnumerable<double> lengths) => lengths.Aggregate(0d, Add);
}
