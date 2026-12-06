using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-96 Etappe 1: every segment has exactly one mechanical bending state, planar about a selected axis or the
/// installed geometric section, and a beam never mixes the two.
/// </summary>
public sealed class SegmentBendingTests
{
    private static Length M(double meters) => Length.FromMeters(meters);
    private static readonly Material Steel = new("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235),
        MaterialStrengthType.Re);
    private static SegmentBending.PlanarAxis Planar(SectionAxisDesignation axis) => new(axis);
    private static SegmentBending.InstalledGeometry Installed(double radians) => new(SectionInstallation.FromRadians(radians));

    public static TheoryData<int> ParametricKinds => [0, 1, 2, 3, 4, 5, 6, 7];

    private static IParametricSectionDefinition Parametric(int kind) => kind switch
    {
        0 => new RectangleSectionGeometry(M(0.1), M(0.2)),
        1 => new RectangularHollowSectionGeometry(M(0.1), M(0.05), M(0.004), M(0.008)),
        2 => new CircleSectionGeometry(M(0.05)),
        3 => new CircularHollowSectionGeometry(M(0.06), M(0.004)),
        4 => new ISectionGeometry(M(0.3), M(0.15), M(0.0071), M(0.0107), M(0.015)),
        5 => new USectionGeometry(M(0.2), M(0.075), M(0.0085), M(0.0115), M(0.0115)),
        6 => new TSectionGeometry(M(0.1), M(0.1), M(0.011), M(0.011), M(0.011)),
        _ => new AngleSectionGeometry(M(0.1), M(0.06), M(0.008), M(0.01))
    };

    private static ManualSectionDefinition Manual() => new(Area.FromSquareMeters(0.01),
        new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5),
            SectionModulus.FromCubicMeters(1e-4)));

    private static BeamModel Supported(params BeamSegment[] segments) => new(segments[^1].End, segments,
        [new Support(default, SupportType.Fixed)], [new PointForce(segments[^1].End, Force.FromNewtons(-1000))]);

    [Theory]
    [MemberData(nameof(ParametricKinds))]
    public void EveryParametricSectionIsGeometricAndPlanarAxesResolveTodaysProperties(int kind)
    {
        IParametricSectionDefinition section = Parametric(kind);
        Assert.IsAssignableFrom<IGeometricSectionDefinition>(section);
        foreach (var axis in section.Axes)
        {
            var segment = new BeamSegment(M(0), M(1), Steel, section, Planar(axis.AxisDesignation));
            Assert.Same(section.GetAxis(axis.AxisDesignation), segment.BendingAxisProperties);
            Assert.Equal(axis.AxisDesignation, segment.BendingAxis);
            Assert.Equal(BendingMode.PlanarAxis, segment.Mode);
            var legacy = new BeamSegment(M(0), M(1), Steel, section, axis.AxisDesignation);
            Assert.Equal(Planar(axis.AxisDesignation), legacy.Bending);
            Assert.Same(segment.BendingAxisProperties, legacy.BendingAxisProperties);
        }
    }

    [Fact]
    public void ManualAndLegacySectionsAreNotGeometricButStayValidForPlanarBending()
    {
        ISectionDefinition[] sections = [Manual(), new RectangleSection(M(0.1), M(0.2))];
        foreach (var section in sections)
        {
            Assert.IsNotAssignableFrom<IGeometricSectionDefinition>(section);
            var planar = new BeamSegment(M(0), M(1), Steel, section, Planar(SectionAxisDesignation.Y));
            Assert.Same(section.GetAxis(SectionAxisDesignation.Y), planar.BendingAxisProperties);
            var exception = Assert.Throws<ArgumentException>(() => new BeamSegment(M(0), M(1), Steel, section, Installed(0)));
            Assert.Equal("bending", exception.ParamName);
        }
    }

    [Fact]
    public void PlanarBendingRejectsAnAxisTheSectionDoesNotProvide()
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            new BeamSegment(M(0), M(1), Steel, Parametric(7), Planar(SectionAxisDesignation.Y)));
        Assert.Equal("bending", exception.ParamName);
        Assert.Throws<ArgumentOutOfRangeException>(() => Planar((SectionAxisDesignation)99));
        Assert.Throws<ArgumentNullException>(() => new BeamSegment(M(0), M(1), Steel, Parametric(0), (SegmentBending)null!));
    }

    [Fact]
    public void InstalledSegmentsResolveTheirTensorOnceAndHaveNoPlanarAxis()
    {
        var section = Parametric(7);
        var segment = new BeamSegment(M(0), M(1), Steel, section, Installed(0.3));
        Assert.Equal(BendingMode.InstalledGeometry, segment.Mode);
        Assert.Equal(InstalledSectionTensor.For(section, SectionInstallation.FromRadians(0.3)), segment.InstalledTensor);
        Assert.Throws<InvalidOperationException>(() => segment.BendingAxis);
        Assert.Throws<InvalidOperationException>(() => segment.BendingAxisProperties);

        var planar = new BeamSegment(M(0), M(1), Steel, section, Planar(SectionAxisDesignation.U));
        Assert.Throws<InvalidOperationException>(() => planar.InstalledTensor);
    }

    [Fact]
    public void BendingDefinitionsHaveValueEquality()
    {
        Assert.Equal(Planar(SectionAxisDesignation.Z), Planar(SectionAxisDesignation.Z));
        Assert.NotEqual<SegmentBending>(Planar(SectionAxisDesignation.Y), Installed(0));
        Assert.Equal(Installed(-Math.PI), Installed(Math.PI));
        Assert.NotEqual(Installed(0.3), Installed(Math.BitIncrement(0.3)));
    }

    [Fact]
    public void ABeamDerivesOneModeAndRejectsMixedSegmentChains()
    {
        var section = Parametric(0);
        var planar = Supported(new BeamSegment(M(0), M(1), Steel, section, SectionAxisDesignation.Y),
            new BeamSegment(M(1), M(2), Steel, section, SectionAxisDesignation.Z));
        Assert.Equal(BendingMode.PlanarAxis, planar.BendingMode);
        var installed = Supported(new BeamSegment(M(0), M(1), Steel, section, Installed(0)),
            new BeamSegment(M(1), M(2), Steel, section, Installed(0.5)));
        Assert.Equal(BendingMode.InstalledGeometry, installed.BendingMode);

        foreach (var order in new[] { false, true })
        {
            BeamSegment first = new(M(0), M(1), Steel, section, SectionAxisDesignation.Y);
            BeamSegment second = new(M(1), M(2), Steel, section, Installed(0));
            var exception = Assert.Throws<ArgumentException>(() =>
                order ? Supported(first, second) : Supported(
                    new BeamSegment(M(0), M(1), Steel, section, Installed(0)),
                    new BeamSegment(M(1), M(2), Steel, section, SectionAxisDesignation.Y)));
            Assert.Equal("segments", exception.ParamName);
        }

        var single = Supported(new BeamSegment(M(0), M(1), Steel, section, Installed(0)));
        Assert.Throws<InvalidOperationException>(() => single.BendingAxis);
        Assert.Throws<InvalidOperationException>(() => single.BendingAxisProperties);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(Math.PI / 2)]
    [InlineData(Math.PI)]
    [InlineData(0.3)]
    [InlineData(-2.2)]
    public void AnInstalledBeamIsATypedInvalidModelAndNeverAScalarResult(double radians)
    {
        foreach (int kind in new[] { 0, 7 })
        {
            var section = Parametric(kind);
            var outcome = BeamAnalysis.Analyze(Supported(new BeamSegment(M(0), M(1), Steel, section, Installed(radians))));
            Assert.False(outcome.IsSuccess);
            Assert.Null(outcome.Result);
            Assert.Equal(BeamAnalysisFailureCode.InvalidModel, outcome.Failure!.Code);
            Assert.Empty(outcome.Failure.ValidationErrors);

            // The same section as a planar axis is solvable, so the rejection is the mode, not the model.
            var planar = BeamAnalysis.Analyze(Supported(new BeamSegment(M(0), M(1), Steel, section, section.Axes[0].AxisDesignation)));
            Assert.True(planar.IsSuccess);
        }
    }
}
