namespace SpanDraft.Import.Placement;

// Sine, cosine and arc tangent with a proven error bound and identical results on every platform.
// The platform math library documents no accuracy, so positive geometric claims cannot rest on it.
internal static class Trigonometry
{
    internal const double MaximumAngle = 1 << 20;

    // pi/2 as three binary64 terms. The remainder is below QuarterTurnError.
    internal const double QuarterTurnHigh = 1.5707963267948966;
    internal const double QuarterTurnMiddle = 6.123233995736766e-17;
    internal const double QuarterTurnLow = -1.4973849048591698e-33;
    internal const double QuarterTurnError = 1e-49;

    internal static Bounded FullTurn { get; } = new(Math.Tau, 4 * Bounded.Add(Math.Abs(QuarterTurnMiddle),
        Bounded.Add(Math.Abs(QuarterTurnLow), QuarterTurnError)));

    private const int SineTerms = 17;
    private const int CosineTerms = 18;
    private const int ArcTangentTerms = 10;

    internal static (Bounded Sine, Bounded Cosine) SinCos(double angle)
    {
        if (!(Math.Abs(angle) <= MaximumAngle))
            throw new ArgumentOutOfRangeException(nameof(angle), angle, "The angle is outside the supported range.");

        double turns = Math.Round(angle / QuarterTurnHigh);
        double reduced = angle, reductionError = 0;
        if (turns != 0)
        {
            // Each fused step rounds once.
            foreach (double part in (ReadOnlySpan<double>)[QuarterTurnHigh, QuarterTurnMiddle, QuarterTurnLow])
            {
                reduced = Math.FusedMultiplyAdd(-turns, part, reduced);
                reductionError = Bounded.Add(reductionError, Bounded.Multiply(Math.Abs(reduced), Bounded.UnitRoundoff));
            }
            reductionError = Bounded.Add(reductionError, Bounded.Multiply(Math.Abs(turns), QuarterTurnError));
        }

        var (sine, cosine) = Series(reduced);
        // Both derivatives are bounded by one.
        sine = sine.Widen(reductionError);
        cosine = cosine.Widen(reductionError);
        return (((long)turns % 4 + 4) % 4) switch
        {
            0 => (sine, cosine),
            1 => (cosine, -sine),
            2 => (-sine, -cosine),
            _ => (-cosine, sine),
        };
    }

    internal static Bounded ArcTangent(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value must be finite.");
        if (value == 0)
            return value;

        bool inverted = Math.Abs(value) > 1;
        Bounded x = inverted ? (Bounded)1 / value : value;
        // Three half-angle steps leave |x| below 0.1.
        for (int i = 0; i < 3; i++)
            x /= 1 + Bounded.Sqrt(1 + x * x);

        var square = x * x;
        Bounded sum = 0;
        for (int n = ArcTangentTerms - 1; n >= 0; n--)
            sum = sum * square + (Bounded)(n % 2 == 0 ? 1 : -1) / (2 * n + 1);
        var result = (x * sum).Widen(PowerBound(Math.Abs(x.Value) + x.Error, 2 * ArcTangentTerms + 1)).ScaleB(3);
        if (!inverted)
            return result;

        var quarter = new Bounded(QuarterTurnHigh, Math.BitIncrement(QuarterTurnMiddle));
        return (value > 0 ? quarter : -quarter) - result;
    }

    private static (Bounded Sine, Bounded Cosine) Series(double angle)
    {
        if (angle == 0)
            return (angle, 1);

        Bounded x = angle;
        var square = x * x;
        Bounded sine = 0;
        for (int n = SineTerms; n >= 3; n -= 2)
            sine = sine * square + (Bounded)(n % 4 == 1 ? 1 : -1) / Factorial(n);
        Bounded cosine = 0;
        for (int n = CosineTerms; n >= 2; n -= 2)
            cosine = cosine * square + (Bounded)(n % 4 == 0 ? 1 : -1) / Factorial(n);

        return ((x + x * (square * sine)).Widen(Remainder(angle, SineTerms)),
            (1 + square * cosine).Widen(Remainder(angle, CosineTerms)));
    }

    // The first omitted term bounds the remainder of these alternating series.
    private static double Remainder(double angle, int lastTerm) => Math.BitIncrement(
        Math.BitIncrement(PowerBound(Math.Abs(angle), lastTerm + 2) / Factorial(lastTerm)) /
        ((lastTerm + 1) * (lastTerm + 2)));

    // Exact in binary64 up to 18!.
    private static double Factorial(int n)
    {
        double result = 1;
        for (int i = 2; i <= n; i++)
            result *= i;
        return result;
    }

    private static double PowerBound(double magnitude, int power)
    {
        double result = magnitude;
        for (int i = 1; i < power; i++)
            result = Bounded.Multiply(result, magnitude);
        return result;
    }
}
