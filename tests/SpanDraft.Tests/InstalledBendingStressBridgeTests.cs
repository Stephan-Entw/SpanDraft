using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;
using static SpanDraft.Tests.ExactTensorOracle;

namespace SpanDraft.Tests;

/// <summary>
/// The represented geometry kept for the bending stress, the installation enclosure against the test trigonometry and
/// the internal facade bridge; the numerical stress contract is verified in SpanDraft.Numerics.Tests.
/// </summary>
public sealed class InstalledBendingStressBridgeTests
{
    private static Length M(double meters) => Length.FromMeters(meters);

    private static SectionPoint P(double y, double z) => SectionPoint.FromMeters(y, z);

    [Fact]
    public void CentroidFrameKeepsTheOffsetThatTheAbsoluteCentroidRoundsAway()
    {
        double origin = Math.ScaleB(1, 53);
        SectionPoint[] corners = [P(origin, 0), P(origin + 2, 0), P(origin + 2, 2), P(origin, 2)];
        var geometry = new SectionGeometry(new(corners.Select((p, i) => (SectionSegment)new SectionLine(p,
            corners[(i + 1) % 4]))));
        SectionGeometryProperties properties = geometry.CalculateProperties();
        SectionCentroidFrame frame = properties.CentroidFrame;

        Assert.Equal(origin, properties.Centroid.Y.Meters);
        Q y = Exact(frame.Origin.Y.Meters) + (Exact(frame.YHigh) + Exact(frame.YLow)) * Pow2(frame.Exponent);
        // The computed centroid carries the offset 1 up to the rounding of the existing integration.
        Assert.True((y - Exact(origin) - new Q(1, 1)).Abs().CompareTo(Pow2(-90)) <= 0);
        // The published centroid is the frame rounded once to absolute coordinates.
        Assert.Equal(1d, properties.Centroid.Z.Meters);
    }

    [Fact]
    public void ArcKeepsItsRadiusAnchorThroughReversals()
    {
        var arc = new SectionArc(P(0, 0), P(1, 0), P(0, 1 + Math.ScaleB(1, -50)), ArcDirection.Counterclockwise);
        Assert.Equal(arc.Start, arc.RadiusAnchor);
        Assert.Equal(arc.Start, arc.Reversed().RadiusAnchor);
        Assert.Equal(arc.Start, arc.Reversed().Reversed().RadiusAnchor);
        Assert.Equal(arc.End, arc.Reversed().Start);
    }

    public static TheoryData<double> Angles => new(0, Math.PI / 2, -Math.PI / 2, Math.PI, 0.37, -0.875, 1.0 / 3, 3, -3,
        Math.BitIncrement(Math.PI / 2), Math.BitDecrement(Math.PI), Math.ScaleB(1, -64), -Math.ScaleB(1, -65), 1e-300,
        double.Epsilon, -double.Epsilon);

    [Theory]
    [MemberData(nameof(Angles))]
    public void InstallationEnclosureContainsTheExactCosineAndSine(double angle)
    {
        var (cos, sin) = InstallationRotationEnclosure.Enclose(angle);
        var (quarters, offset) = Symbolic(angle);
        var (trueCos, trueSin, _) = Trig(quarters, offset);
        // The test series is truncated far below the enclosure width for the larger angles; for the smallest ones both
        // endpoints of the product enclosure are themselves on the exact side of its error terms.
        Q slack = Pow2(-1900);
        foreach (var (box, value) in new[] { (cos, trueCos), (sin, trueSin) })
        {
            Q low = new(box.Low.Numerator << (int)Math.Max(box.Low.Exponent, 0),
                box.Low.Denominator << (int)Math.Max(-box.Low.Exponent, 0));
            Q high = new(box.High.Numerator << (int)Math.Max(box.High.Exponent, 0),
                box.High.Denominator << (int)Math.Max(-box.High.Exponent, 0));
            Assert.True((low - slack).CompareTo(value) <= 0 && value.CompareTo(high + slack) <= 0);
            Assert.True((high - low).CompareTo(value.Abs() * Pow2(-100) + slack) <= 0);
        }
        if (offset.IsZero)
            Assert.True(cos.Low == cos.High && sin.Low == sin.High);
    }

    private static BeamModel Beam(bool installed)
    {
        var steel = new Material("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235),
            MaterialStrengthType.Re);
        var section = new RectangleSectionGeometry(M(0.04), M(0.08));
        var segment = installed
            ? new BeamSegment(M(0), M(1.5), steel, section,
                new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(0.6)))
            : new BeamSegment(M(0), M(1.5), steel, section, SectionAxisDesignation.Y);
        return new(M(1.5), [segment], [new Support(default, SupportType.Fixed)],
            [new PointForce(M(1.5), Force.FromNewtons(-1000))]);
    }

    [Fact]
    public void PlanarSolutionHasNoCombinedStress() =>
        Assert.Null(new EulerBernoulliBeamSolver().Solve(Beam(installed: false)).FindInstalledBendingStress());

    [Fact]
    public void InstalledSolutionReportsBothSignedExtremesOnRequest()
    {
        BeamSolution solution = new EulerBernoulliBeamSolver().Solve(Beam(installed: true));
        SegmentBendingStress segment = Assert.Single(Assert.NotNull(solution.FindInstalledBendingStress()));
        BendingStressExtremum tension = segment.MaximumTensileStress, compression = segment.MinimumCompressiveStress;
        Assert.Equal((0d, FieldSide.Right), (tension.Position, tension.Side));
        // M = P L split into the principal directions of the rectangle, each over its own section modulus.
        double moment = 1000 * 1.5, b = 0.04, h = 0.08;
        double expected = moment * (Math.Cos(0.6) * 6 / (b * h * h) + Math.Sin(0.6) * 6 / (h * b * b));
        Assert.Equal(expected, tension.Value, expected * 1e-12);
        Assert.Equal(-expected, compression.Value, expected * 1e-12);
        Assert.InRange(tension.Value, tension.LowerBound - tension.AbsoluteErrorBound,
            tension.UpperBound + tension.AbsoluteErrorBound);
    }
}
