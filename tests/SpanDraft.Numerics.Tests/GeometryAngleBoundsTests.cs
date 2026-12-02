using System.Globalization;
using System.Numerics;
using SpanDraft.Core.Sections.Geometry;
using Xunit;
using static SpanDraft.Tests.GeometryArithmeticTests;
using Rational = SpanDraft.Tests.SolverExactNumber;

namespace SpanDraft.Tests;

public sealed class GeometryAngleBoundsTests
{
    [Theory]
    [InlineData(128)]
    [InlineData(256)]
    public void TranscendentalBoundsContainIndependentReferenceBrackets(int p)
    {
        using var reader = new StreamReader(typeof(GeometryAngleBoundsTests).Assembly
            .GetManifestResourceStream("SpanDraft.Numerics.Tests.SectionGeometryPrimitiveReference.txt")!);
        var count = 0;
        while (reader.ReadLine() is { } line)
        {
            count++;
            var fields = line.Split(' ');
            if (fields[0] == "pi")
                Check(GeometryAngles.Pi(p), fields[1]);
            else if (fields[0] == "atan")
                Check(GeometryAngles.Atan(GeometryBounds.Exact(Parse(fields[1]), p)), fields[2]);
            else
                CheckCap(fields);
        }

        Assert.Equal(20, count);
        Assert.Equal(0, GeometryAngles.Atan(GeometryBounds.Exact(0, p)).Sign);

        void CheckCap(string[] fields)
        {
            var special = fields[1] is "quarter" or "half";
            var half = special ? GeometryAngles.Pi(p).ScaleB(fields[1] == "quarter" ? -2 : -1)
                : GeometryBounds.Exact(Parse(fields[1]), p);
            foreach (var exponent in new[] { -300, 0, 300 })
            {
                var radius = GeometryBounds.Exact(1, p).ScaleB(exponent);
                var (a, q, uu, vv) = GeometryAngles.CircularSegment(radius, half);
                Check(a.ScaleB(-2 * exponent), fields[2]);
                Check(q.ScaleB(-3 * exponent), fields[3]);
                Check(uu.ScaleB(-4 * exponent), fields[4]);
                Check(vv.ScaleB(-4 * exponent), fields[5]);
                if (!special)
                    continue;
                (a, q, uu, vv) = GeometryAngles.QuarterOrHalfDisk(radius, fields[1] == "half");
                Check(a.ScaleB(-2 * exponent), fields[2]);
                Check(q.ScaleB(-3 * exponent), fields[3]);
                Check(uu.ScaleB(-4 * exponent), fields[4]);
                Check(vv.ScaleB(-4 * exponent), fields[5]);
            }
        }
    }

    [Theory]
    [InlineData(128)]
    [InlineData(256)]
    public void AtanAtTheSeriesBoundaryContainsAnExactIntegralRemainderBracket(int p)
    {
        // Integrate the finite geometric identity for 1/(1+t²) on [0, 1/2].
        // The remainder has the sign of the first omitted integral and smaller magnitude.
        var upper = Rational.Integer(0);
        const int last = 144;
        for (var k = 0; k <= last; k++)
            upper += IntegralTerm(k);
        var lower = upper + IntegralTerm(last + 1);
        var result = GeometryAngles.Atan(GeometryBounds.Exact(0.5, p));
        Contains(result, lower);
        Contains(result, upper);

        static Rational IntegralTerm(int k) => new(k % 2 == 0 ? 1 : -1,
            new BigInteger(2 * k + 1) << (2 * k + 1));
    }

    private static double Parse(string number) => double.Parse(number, CultureInfo.InvariantCulture);

    private static void Check(GeometryBounds bounds, string decimalLower)
    {
        var fields = decimalLower.Split('e');
        var mantissa = BigInteger.Parse(fields[0], CultureInfo.InvariantCulture);
        var exponent = int.Parse(fields[1], CultureInfo.InvariantCulture);
        var denominator = BigInteger.Pow(10, -exponent);
        var lower = new Rational(mantissa, denominator);
        var upper = new Rational(mantissa + 1, denominator);
        Contains(bounds, lower);
        Contains(bounds, upper);
        Assert.True((Exact(bounds.Upper) - Exact(bounds.Lower))
            .CompareTo(lower.Abs() * Rational.PowerOfTwo(16 - bounds.Precision)) <= 0, decimalLower);
    }
}
