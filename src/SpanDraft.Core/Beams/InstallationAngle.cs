using System.Globalization;
using System.Numerics;

namespace SpanDraft.Core.Beams;

/// <summary>
/// An exact angle k * pi/2 + offset with integer k and an exact dyadic offset. The Binary64 values 0, +-Math.PI/2 and
/// Math.PI denote the exact cardinal angles 0, +-pi/2 and pi; every other finite value denotes itself. Sums of such
/// angles are exact, so a symbolic cardinal part never mixes with the rounded value of Math.PI/2.
/// </summary>
internal readonly struct InstallationAngle
{
    // round(pi/2 * 2^256): pi/2 with an absolute error below 2^-257.
    internal static readonly Dyadic HalfPi = Dyadic.Create(BigInteger.Parse(
        "01921fb54442d18469898cc51701b839a252049c1114cf98e804177d4c76273645", NumberStyles.HexNumber), -256);

    // Below this residual, sin r = r and cos r = 1 are the correctly rounded values: r - sin r <= r^3/6 < r 2^-54 and
    // 1 - cos r <= r^2/2 < 2^-54, each below half an ulp beneath r and beneath 1.
    private static readonly double SmallResidual = Math.ScaleB(1, -27);

    private InstallationAngle(int quarterTurns, Dyadic offset)
    {
        QuarterTurns = quarterTurns;
        Offset = offset;
    }

    public int QuarterTurns { get; }
    public Dyadic Offset { get; }

    public static InstallationAngle Cardinal(int quarterTurns) => new(quarterTurns, Dyadic.Zero);

    internal static InstallationAngle FromParts(int quarterTurns, double offset) =>
        new(quarterTurns, Dyadic.FromDouble(offset));

    /// <summary>The exact meaning of a finite Binary64 angle in radians.</summary>
    public static InstallationAngle FromRadians(double radians)
    {
        DomainGuard.Finite(radians, nameof(radians));
        if (radians == 0) return Cardinal(0);
        if (radians == Math.PI / 2) return Cardinal(1);
        if (radians == -Math.PI / 2) return Cardinal(-1);
        if (radians == Math.PI) return Cardinal(2);
        return new(0, Dyadic.FromDouble(radians));
    }

    public static InstallationAngle operator +(InstallationAngle left, InstallationAngle right) =>
        new(left.QuarterTurns + right.QuarterTurns, left.Offset + right.Offset);

    public static InstallationAngle operator -(InstallationAngle value) => new(-value.QuarterTurns, -value.Offset);

    /// <summary>
    /// The nearest quarter turn q in 0..3 (mod 4) and the residual r = angle - q pi/2 with |r| &lt;= pi/4. The residual is
    /// exact when the offset lies within pi/4 of zero, since no pi is needed then; otherwise its only error is the
    /// approximation of pi/2, below 2^-255 in absolute terms. When pi is needed, a sum of two Binary64 angles that is not
    /// exactly cardinal lies at least 2^-114 away from that quarter turn, so the residual keeps its sign and never becomes
    /// zero.
    /// </summary>
    public (int Quadrant, Dyadic Residual) Reduce()
    {
        if (Offset.IsZero)
            return (Mod4(QuarterTurns), Dyadic.Zero);
        // A first estimate, then exact correction until |r| <= pi/4; ties take the even multiple.
        int j = (int)Math.Round(Offset.ToDouble() / (Math.PI / 2));
        while (true)
        {
            Dyadic residual = j == 0 ? Offset : Offset - j * HalfPi;
            int comparison = (2 * residual.Abs()).CompareTo(HalfPi);
            if (comparison < 0 || (comparison == 0 && j % 2 == 0))
                return (Mod4(QuarterTurns + j), residual);
            j += residual.Sign;
        }
    }

    /// <summary>
    /// The direction (cos, sin) of this angle: exactly a unit cardinal vector when the angle is exactly cardinal,
    /// otherwise the quarter-turn permutation of cos and sin of the correctly rounded residual. Small residuals use
    /// sin r = r and cos r = 1, which are exact roundings down to subnormal residuals and need no library sine.
    /// </summary>
    public (double Cos, double Sin) Direction()
    {
        var (quadrant, exact) = Reduce();
        double residual = exact.ToDouble();
        double cos, sin;
        if (residual == 0)
            (cos, sin) = (1, 0);
        else if (Math.Abs(residual) <= SmallResidual)
            (cos, sin) = (1, residual);
        else
            (sin, cos) = Math.SinCos(residual);
        return Rotate(cos, sin, quadrant);
    }

    /// <summary>The unit vector of a quarter turn q, exactly.</summary>
    public static (double Cos, double Sin) CardinalDirection(int quadrant) => Rotate(1, 0, Mod4(quadrant));

    /// <summary>
    /// The canonical installation in (-pi, pi] whose exact meaning lies nearest to this angle, with cardinal values
    /// taken at their exact cardinal meaning. An exactly cardinal angle gives its cardinal constant. An exact tie can only
    /// occur between a cardinal and a non-cardinal value, since a cardinal meaning is irrational; it resolves to the
    /// cardinal value.
    /// </summary>
    public double NearestCanonicalRadians()
    {
        var (quadrant, residual) = Reduce();
        if (residual.IsZero)
            return quadrant switch { 0 => 0, 1 => Math.PI / 2, 2 => Math.PI, _ => -Math.PI / 2 };
        InstallationAngle target = this;
        double estimate = (QuarterTurns * HalfPi + Offset).ToDouble();
        double best = estimate;
        Dyadic bestDistance = Distance(estimate);
        foreach (double candidate in (ReadOnlySpan<double>)[Math.BitDecrement(estimate), Math.BitIncrement(estimate)])
        {
            if (!(candidate > -Math.PI && candidate <= Math.PI))
                continue;
            Dyadic distance = Distance(candidate);
            int comparison = distance.CompareTo(bestDistance);
            if (comparison < 0 || (comparison == 0 && FromRadians(candidate).Offset.IsZero))
                (best, bestDistance) = (candidate, distance);
        }
        // Remove negative zero from the canonical value.
        return best == 0 ? 0 : best;

        Dyadic Distance(double candidate)
        {
            var difference = FromRadians(candidate) + -target;
            return (difference.QuarterTurns * HalfPi + difference.Offset).Abs();
        }
    }

    private static (double Cos, double Sin) Rotate(double cos, double sin, int quadrant)
    {
        // Each quarter turn maps (c, s) to (-s, c) exactly.
        for (int i = 0; i < quadrant; i++)
            (cos, sin) = (-sin, cos);
        // Negative zero carries no direction; keep one representation of the cardinal vectors.
        return (cos == 0 ? 0 : cos, sin == 0 ? 0 : sin);
    }

    private static int Mod4(int value) => ((value % 4) + 4) % 4;
}
