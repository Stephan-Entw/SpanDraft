using SpanDraft.Solver.Kernel;
using Xunit;
using Polynomial = SpanDraft.Tests.SolverExactRootOracle.Polynomial;
using Rational = SpanDraft.Tests.SolverExactRootOracle.Rational;

namespace SpanDraft.Tests;

/// <summary>
/// Independent reference of the maximum resultant displacement: both components as exact polynomials, squared and added,
/// with the stationary points isolated by Sturm sequences. It shares no step with the Bernstein search under test.
/// </summary>
internal static class SolverResultantReference
{
    internal static Rational R(long numerator, long denominator = 1) => new(numerator, denominator);

    internal static Rational R(CandidateFraction value) => new(
        value.Numerator << (int)Math.Max(value.Exponent, 0), value.Denominator << (int)Math.Max(-value.Exponent, 0));

    internal static Rational R(double value) => Rational.From(SolverExactNumber.From(value));

    internal static CandidateFraction F(Rational value) =>
        CandidateFraction.Quotient(value.Numerator, value.Denominator, 0);

    internal static bool AtMost(Rational left, Rational right) => left.CompareTo(right) <= 0;

    internal static Rational Max(Rational left, Rational right) => AtMost(left, right) ? right : left;

    /// <summary>sqrt(upper) - sqrt(lower) &lt;= tolerance, written independently of the production predicate.</summary>
    internal static bool RootsWithin(Rational upper, Rational lower, Rational tolerance)
    {
        Rational d = upper - lower - tolerance * tolerance;
        return d.Sign <= 0 || AtMost(d * d, R(4) * tolerance * tolerance * lower);
    }

    internal static Polynomial SquaredNorm(Rational[] y, Rational[] z)
    {
        var sum = new Rational[2 * Math.Max(y.Length, z.Length)];
        Array.Fill(sum, Rational.Zero);
        foreach (Rational[] component in new[] { y, z })
            for (int i = 0; i < component.Length; i++)
                for (int j = 0; j < component.Length; j++)
                    sum[i + j] += component[i] * component[j];
        return new Polynomial(sum).Trim();
    }

    /// <summary>A bracket of the maximum of y(t)^2 + z(t)^2 over [0, 1]; its lower end is attained.</summary>
    internal static (Rational Low, Rational High) MaximumSquared(Rational[] y, Rational[] z) => Maximum(SquaredNorm(y, z));

    /// <summary>
    /// A bracket of the maximum of p over [0, 1]; its lower end is attained. The stationary points are isolated to
    /// 2^-<paramref name="bits"/>.
    /// </summary>
    internal static (Rational Low, Rational High) Maximum(Polynomial p, int bits = 48)
    {
        Rational low = Max(p.Evaluate(Rational.Zero), p.Evaluate(Rational.One)), high = low;
        foreach (var (from, to) in SolverExactRootOracle.InteriorRoots(p.Derivative(), bits))
        {
            // The midpoint is the root itself when the isolation hit it exactly.
            low = Max(low, Max(p.Evaluate((from + to) / R(2)), Max(p.Evaluate(from), p.Evaluate(to))));
            // A bracket holds one stationary point; if that is the midpoint, its value is exact.
            Rational middle = (from + to) / R(2);
            if (p.Derivative().Evaluate(middle).IsZero)
            {
                high = Max(high, p.Evaluate(middle));
                continue;
            }
            // Interval Horner over the isolating interval, nonnegative arguments.
            Rational least = Rational.Zero, most = Rational.Zero;
            for (int i = p.Coefficients.Length - 1; i >= 0; i--)
            {
                Rational a = least * from, b = least * to, c = most * from, d = most * to;
                least = Min(Min(a, b), Min(c, d)) + p.Coefficients[i];
                most = Max(Max(a, b), Max(c, d)) + p.Coefficients[i];
            }
            high = Max(high, most);
        }
        return (low, Max(low, high));

        static Rational Min(Rational left, Rational right) => AtMost(left, right) ? left : right;
    }

    /// <summary>
    /// One element of the Hermite oracle: the exact power coefficients in u = s / h of a field component of degree at most
    /// five, interpolated at six exact rational points.
    /// </summary>
    internal static Rational[] ElementPolynomial(CoupledOracleSolutionView view, int element,
        Func<SolverReference.CoupledField, SolverExactNumber> component)
    {
        const int points = 6;
        var us = new Rational[points];
        var values = new Rational[points];
        SolverExactNumber h = view.Oracle.Length(element);
        for (int k = 0; k < points; k++)
        {
            us[k] = R(k, points - 1);
            values[k] = Rational.From(component(view.Solution.FieldAt(element,
                SolverReference.ExactRational.Reduced(h * SolverReference.ExactRational.R(k, points - 1)))));
        }
        return Polynomial.Interpolate(us, values).Coefficients;
    }
}

/// <summary>The Hermite oracle of a stored-bit model with its exact solution.</summary>
internal sealed record CoupledOracleSolutionView(SolverReference.CoupledBendingReferenceOracle Oracle,
    SolverReference.CoupledOracleSolution Solution)
{
    internal static CoupledOracleSolutionView Of(InstalledTestCase test)
    {
        SolverReference.CoupledBendingReferenceOracle oracle = test.Reference().Oracle();
        return new(oracle, oracle.Solve());
    }
}
