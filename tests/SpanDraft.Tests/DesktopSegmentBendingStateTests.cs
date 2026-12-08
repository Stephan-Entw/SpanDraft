using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-96 Etappe 1: the editor carries one bending definition per segment through every segment-preserving operation,
/// history and comparison, and a document never mixes planar and installed segments.
/// </summary>
public sealed class DesktopSegmentBendingStateTests
{
    private static Length M(double value) => Length.FromMeters(value);
    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);
    private static readonly Material Steel = new("Steel", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6),
        MaterialStrengthType.Re, MassDensity.FromKilogramsPerCubicMeter(7850));
    private static readonly Material Alloy = new("Alloy", Pressure.FromPascals(70e9), Pressure.FromPascals(160e6),
        MaterialStrengthType.Re, MassDensity.FromKilogramsPerCubicMeter(2700));
    private static AngleSectionGeometry Angle(double width = 0.1, double height = 0.06) => new(M(width), M(height), M(0.008), M(0.01));
    private static SegmentBending.InstalledGeometry Installed(double radians) => new(SectionInstallation.FromRadians(radians));

    // Arbitrary Binary64 angles without a short decimal form.
    private const double First = 0.37291468021583913, Second = -2.4806947591246325;

    private static EditorDocument InstalledDocument() => new(
        [new EditorSegment(Steel, Angle(), Installed(First)) { Length = M(1) },
            new EditorSegment(Alloy, new RectangleSectionGeometry(M(0.04), M(0.08)), Installed(Second), "Bar") { Length = M(2) }],
        [new EditorSupport(Guid.NewGuid(), M(0), SupportType.Fixed, "A")]);

    private static double[] Angles(EditorDocument document) => document.Segments
        .Select(s => ((SegmentBending.InstalledGeometry)s.Bending).Installation.Radians).ToArray();

    private static ProjectState State(EditorDocument document) => new(document, new());

    [Fact]
    public void InstalledSegmentsRequireAGeometricSectionAndHaveNoPlanarAxis()
    {
        var manual = new ManualSectionDefinition(Area.FromSquareMeters(0.01), new ManualSectionAxis(SectionAxisDesignation.Y,
            SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        Assert.Equal("bending", Assert.Throws<ArgumentException>(() => new EditorSegment(Steel, manual, Installed(0))).ParamName);
        var segment = new EditorSegment(Steel, Angle(), Installed(First));
        Assert.Throws<InvalidOperationException>(() => segment.BendingAxis);
        Assert.Throws<ArgumentException>(() => segment.WithSection(manual, segment.Bending, null));
        Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.Y),
            new EditorSegment(Steel, manual, SectionAxisDesignation.Y).Bending);
    }

    [Fact]
    public void MaterialSectionAndBendingChangesKeepOrReplaceTheInstallationExactly()
    {
        var segment = new EditorSegment(Steel, Angle(), Installed(First), "L") { Id = Guid.NewGuid(), Length = M(1) };
        var material = segment.WithMaterial(Alloy);
        Assert.Equal(segment.Bending, material.Bending);
        var section = segment.WithSection(Angle(0.12), segment.Bending, null);
        Assert.Equal(segment.Bending, section.Bending);
        Assert.Equal((segment.Id, segment.Length), (section.Id, section.Length));
        var turned = segment.WithBending(Installed(Second));
        Assert.Equal(Bits(Second), Bits(((SegmentBending.InstalledGeometry)turned.Bending).Installation.Radians));
        Assert.Equal("L", turned.SectionDisplayName);
    }

    [Fact]
    public void ChainOperationsPreserveEveryInstallationBitForBit()
    {
        var document = InstalledDocument();
        var ids = document.Segments.Select(s => s.Id).ToArray();
        double[] expected = [First, Second];

        var resized = document.ResizeSegment(ids[0], M(1.25)).Document!;
        Assert.Equal(expected.Select(Bits), Angles(resized).Select(Bits));
        var duplicated = document.DuplicateSegment(ids[1]).Document!;
        Assert.Equal(new[] { First, Second, Second }.Select(Bits), Angles(duplicated).Select(Bits));
        var inserted = document.InsertSegment(0, new EditorSegment(Steel, Angle(), Installed(Math.PI)) { Length = M(0.5) }).Document!;
        Assert.Equal(new[] { Math.PI, First, Second }.Select(Bits), Angles(inserted).Select(Bits));
        var removed = document.RemoveSegment(ids[0]).Document!;
        Assert.Equal(new[] { Second }.Select(Bits), Angles(removed).Select(Bits));
        var material = document.WithSegmentChain(document.Segments.Select(s => s.WithMaterial(Alloy))).Document!;
        Assert.Equal(expected.Select(Bits), Angles(material).Select(Bits));
        Assert.Equal(BendingMode.InstalledGeometry, removed.BendingMode);
    }

    [Fact]
    public void ADocumentNeverMixesPlanarAndInstalledSegments()
    {
        var document = InstalledDocument();
        var planar = new EditorSegment(Steel, Angle(), SectionAxisDesignation.U) { Length = M(1) };
        Assert.Throws<ArgumentException>(() => document.InsertSegment(1, planar));
        Assert.Throws<ArgumentException>(() => document.AddSegment(planar));
        Assert.Throws<ArgumentException>(() => new EditorDocument([document.Segments[0], planar with { Id = Guid.NewGuid() }]));
        // Global bending knows no axis description of a geometric section, so there is no way back to planar bending.
        var switched = document.Segments.Select(s =>
            s.WithBending(new SegmentBending.PlanarAxis(s.Section.Axes[0].AxisDesignation))).ToArray();
        Assert.Throws<ArgumentException>(() => document.WithSegmentChain(switched));
        Assert.Throws<ArgumentException>(() => document.WithSegmentChain(switched, BeamMechanics.LegacyPlanar));
        Assert.Equal(BendingMode.PlanarAxis, new EditorDocument(switched).BendingMode);
    }

    [Fact]
    public void UndoAndRedoRestoreTheInstallationExactly()
    {
        var before = State(InstalledDocument());
        var session = ProjectSession.Create(before);
        var segments = before.Document.Segments.ToArray();
        segments[0] = segments[0].WithBending(Installed(Math.BitIncrement(First)));
        var after = before with { Document = before.Document.WithSegmentChain(segments).Document! };
        Assert.True(session.Commit(after));
        Assert.True(session.Undo());
        Assert.Equal(new[] { First, Second }.Select(Bits), Angles(session.CurrentRevision.State.Document).Select(Bits));
        Assert.True(session.Redo());
        Assert.Equal(new[] { Math.BitIncrement(First), Second }.Select(Bits), Angles(session.CurrentRevision.State.Document).Select(Bits));
    }

    [Fact]
    public void AnInstallationOrModeChangeIsMechanicalEvenWithIdenticalSectionProperties()
    {
        var before = State(InstalledDocument());
        EditorDocument With(Func<EditorSegment, EditorSegment> change) => before.Document.WithSegmentChain(
            before.Document.Segments.Select((s, i) => i == 0 ? change(s) : s)).Document!;

        var turned = before with { Document = With(s => s.WithBending(Installed(Math.BitIncrement(First)))) };
        Assert.False(before.ContentEquals(turned));
        Assert.Equal(EditorChangeKind.Mechanical, EditorChangeClassifier.Classify(before, turned));

        // Installed at zero and planar Y give the same scalar bending stiffness for a Y/Z section, yet differ in mode.
        var rectangle = new EditorDocument([new EditorSegment(Steel, new RectangleSectionGeometry(M(0.04), M(0.08)),
            Installed(0)) { Length = M(1) }]);
        var planar = new EditorDocument([rectangle.Segments[0].WithBending(
            new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))]);
        Assert.False(State(rectangle).ContentEquals(State(planar)));
        Assert.Equal(EditorChangeKind.Mechanical, EditorChangeClassifier.Classify(State(rectangle), State(planar)));
    }

    // A geometric section whose axis properties are those of one section and whose geometry is another's: the planar
    // view (area and selected I and W) is identical, the installed geometry is not.
    private sealed class SameAxesOtherGeometry(IGeometricSectionDefinition axes, IGeometricSectionDefinition geometry)
        : IGeometricSectionDefinition
    {
        public Area Area => axes.Area;
        public IReadOnlyList<SectionAxisProperties> Axes => axes.Axes;
        public SectionAxisProperties GetAxis(SectionAxisDesignation axisDesignation) => axes.GetAxis(axisDesignation);
        public SpanDraft.Core.Sections.Geometry.SectionGeometry Geometry => geometry.Geometry;
        public SpanDraft.Core.Sections.Geometry.SectionGeometryProperties GeometryProperties => geometry.GeometryProperties;
    }

    [Fact]
    public void InstalledEquivalenceUsesTheWholeSectionNotTheSelectedAxisProperties()
    {
        var angle = Angle();
        ISectionDefinition other = new SameAxesOtherGeometry(angle, Angle(0.06, 0.1));
        BeamSegment Segment(ISectionDefinition section, SegmentBending bending) => new(M(0), M(1), Steel, section, bending);
        var planarU = new SegmentBending.PlanarAxis(SectionAxisDesignation.U);
        Assert.True(BeamModelMechanicalComparer.SegmentsEquivalent(Segment(angle, planarU), Segment(other, planarU)));
        Assert.False(BeamModelMechanicalComparer.SegmentsEquivalent(Segment(angle, Installed(0)), Segment(other, Installed(0))));
        // An independently built section with equal content stays equivalent.
        Assert.True(BeamModelMechanicalComparer.SegmentsEquivalent(Segment(angle, Installed(0)), Segment(Angle(), Installed(0))));
        Assert.False(BeamModelMechanicalComparer.SegmentsEquivalent(Segment(angle, Installed(0)), Segment(Angle(), Installed(0.1))));
    }

    [Fact]
    public void TheOverviewShowsNoSubstituteAxisForInstalledGeometry()
    {
        var document = InstalledDocument();
        var overview = ProjectOverviewState.From(document,
            AnalysisPresentationState.FromOutcome(BeamAnalysis.Analyze(document.ToBeamModel())));
        Assert.All(overview.Segments, segment => Assert.Equal("—", segment.Axis));
    }

    [Fact]
    public void TheExistingSetupStillBuildsPlanarSegments()
    {
        var document = new EditorDocument([new EditorSegment(Steel, Angle(), SectionAxisDesignation.V) { Length = M(1) },
            new EditorSegment(Alloy, new RectangleSectionGeometry(M(0.04), M(0.08)), SectionAxisDesignation.Z) { Length = M(2) }],
            [new EditorSupport(Guid.NewGuid(), M(0), SupportType.Fixed, "A")]);
        var first = document.Segments[0];
        var setup = new ProjectSetupViewModel(ProjectSetupMode.Edit, first.Section, first.Bending, first.Material,
            _ => Task.FromResult(true), () => { }, originalDocument: document);
        Assert.Equal([new SegmentBending.PlanarAxis(SectionAxisDesignation.V), new SegmentBending.PlanarAxis(SectionAxisDesignation.Z)],
            setup.BuildSegments().Select(s => s.Bending));
        var editor = new EditorViewModel(document, () => { });
        setup.UpgradeBendingCommand.Execute(null);
        var converted = setup.BuildSegments();
        Assert.Equal(document.Segments.Select(s => s.Id), converted.Select(s => s.Id));
        Assert.Equal(document.Segments.Select(s => new SegmentBending.InstalledGeometry(
            SectionInstallation.FromPlanarAxis((IGeometricSectionDefinition)s.Section, s.BendingAxis))),
            converted.Select(s => Assert.IsType<SegmentBending.InstalledGeometry>(s.Bending)));
        Assert.True(editor.ApplySetup(converted, null, setup.Mechanics));
        Assert.Single(editor.Session.UndoHistory);
        Assert.True(editor.Undo());
        Assert.Same(document, editor.Document);
        Assert.True(editor.Redo());
        Assert.Equal(BendingMode.InstalledGeometry, editor.Document.BendingMode);
    }
}
