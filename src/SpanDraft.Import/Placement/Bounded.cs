namespace SpanDraft.Import.Placement;

// A binary64 value with an upper bound on the error that placement introduced while computing it.
// Raw values enter as exact. Only rounding that actually occurs here adds to the bound.
internal readonly record struct Bounded(double Value, double Error)
{
    // Below this magnitude the FMA residual of a product is not necessarily representable.
    private const double ExactResidualLimit = 1e-290;
    internal const double UnitRoundoff = 1.1102230246251565e-16;

    public static implicit operator Bounded(double exact) => new(exact, 0);

    internal bool IsFinite => double.IsFinite(Value) && double.IsFinite(Error);

    // Whether the true value cannot be told from zero.
    internal bool MayBeZero => Math.Abs(Value) <= Error;

    public static Bounded operator -(Bounded a) => new(-a.Value, a.Error);

    public static Bounded operator +(Bounded a, Bounded b)
    {
        // TwoSum recovers the exact rounding error of the addition.
        double sum = a.Value + b.Value;
        double part = sum - a.Value;
        double lost = (a.Value - (sum - part)) + (b.Value - part);
        return new(sum, Add(Add(a.Error, b.Error), Math.Abs(lost)));
    }

    public static Bounded operator -(Bounded a, Bounded b) => a + -b;

    public static Bounded operator *(Bounded a, Bounded b)
    {
        double product = a.Value * b.Value;
        double lost = Math.Abs(Math.FusedMultiplyAdd(a.Value, b.Value, -product));
        if (Math.Abs(product) < ExactResidualLimit && a.Value != 0 && b.Value != 0)
            lost = Add(lost, double.Epsilon);
        double inherited = Add(Add(Multiply(Math.Abs(a.Value), b.Error), Multiply(Math.Abs(b.Value), a.Error)),
            Multiply(a.Error, b.Error));
        return new(product, Add(inherited, lost));
    }

    public static Bounded operator /(Bounded a, Bounded b)
    {
        double quotient = a.Value / b.Value;
        double residual = Math.Abs(Math.FusedMultiplyAdd(-quotient, b.Value, a.Value));
        if (Math.Abs(a.Value) < ExactResidualLimit && a.Value != 0)
            residual = Add(residual, double.Epsilon);
        double numerator = Add(Add(residual, a.Error), Multiply(Math.Abs(quotient), b.Error));
        double denominator = b.Error == 0 ? Math.Abs(b.Value) : Math.BitDecrement(Math.Abs(b.Value) - b.Error);
        if (numerator == 0)
            return new(quotient, 0);
        return new(quotient, denominator > 0 ? Math.BitIncrement(numerator / denominator) : double.PositiveInfinity);
    }

    internal static Bounded Sqrt(Bounded a)
    {
        double root = Math.Sqrt(a.Value);
        if (root == 0)
            return new(root, a.Error == 0 ? 0 : Math.BitIncrement(Math.Sqrt(a.Error)));
        // sqrt(a') - root = (a' - root^2) / (sqrt(a') + root)
        double residual = Add(Math.Abs(Math.FusedMultiplyAdd(-root, root, a.Value)), a.Error);
        if (a.Value < ExactResidualLimit)
            residual = Add(residual, double.Epsilon);
        return new(root, residual == 0 ? 0 : Math.BitIncrement(residual / root));
    }

    // Multiplication by a power of two, exact apart from subnormal results.
    internal Bounded ScaleB(int exponent)
    {
        double value = Math.ScaleB(Value, exponent);
        double error = Math.ScaleB(Error, exponent);
        if (Math.ScaleB(value, -exponent) != Value)
            error = Add(error, double.Epsilon);
        if (Math.ScaleB(error, -exponent) < Error)
            error = Add(error, double.Epsilon);
        return new(value, error);
    }

    internal Bounded Widen(double additional) => new(Value, Add(Error, additional));

    // Upward rounded sum and product of non-negative bounds.
    internal static double Add(double a, double b) => a == 0 ? b : b == 0 ? a : Math.BitIncrement(a + b);

    internal static double Multiply(double a, double b) => a == 0 || b == 0 ? 0 : Math.BitIncrement(a * b);
}
