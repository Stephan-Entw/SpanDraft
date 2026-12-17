using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Avalonia.Media;
using Avalonia.VisualTree;
using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class ResultDiagramControlTests : DesktopResultDiagramControlTestSupport
{

    // The model and results panels are separate views; this finds a named control in whichever one hosts it.
    private static T? Named<T>(Visual root, string name) where T : class =>
        root.GetSelfAndVisualDescendants().OfType<UserControl>().Where(c => c is ModelPanelView or ResultsPanelView)
            .Select(c => c.FindControl<Control>(name)).OfType<T>().FirstOrDefault();

    [Fact]
    public void InstalledSelectorKeepsTheSameSolveAndShowsThreeResultantDiagrams()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var length = Length.FromMeters(2);
        var section = new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16));
        var segment = new EditorSegment(ProjectTemplates.Material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.6))) { Length = length };
        var document = new EditorDocument([segment], [new(Guid.NewGuid(), default, SupportType.Fixed, "A")],
            [EditorPointLoad.Create(Guid.NewGuid(), length, PointLoadKind.Force, -1000, "F1")]);
        int solves = 0;
        var editor = new EditorViewModel(document, () => { }, beam =>
        {
            solves++;
            return BeamAnalysis.Analyze(beam, allowInstalledGeometry: true);
        });
        var revision = editor.Session.CurrentRevision;
        bool dirty = editor.Session.IsDirty;
        var analysis = editor.Presentation;
        Assert.True(analysis.IsInstalled, analysis.StatusText);
        var originalDocument = editor.Document;
        var originalReactions = editor.Overview.Reactions.ToArray();
        var engineering = analysis.Result!.Engineering;
        Assert.Equal(QuantityFormatter.FormatResult(engineering.TransverseDisplacementMagnitude.Meters, QuantityKind.TransverseDisplacement), analysis.Displacement);
        Assert.Equal(QuantityFormatter.FormatResult(engineering.BendingMomentMagnitude.NewtonMeters, QuantityKind.Moment), analysis.Moment);
        Assert.Equal(QuantityFormatter.FormatResult(engineering.MaximumBendingStress.Pascals, QuantityKind.Stress), editor.Overview.SegmentAssessments.Single().Stress);
        Assert.Equal(QuantityFormatter.FormatCertifiedSafetyFactor(engineering.SafetyFactor, analysis.Options), editor.Overview.SegmentAssessments.Single().SafetyFactor);
        var reaction = Assert.Single(originalReactions);
        var node = analysis.Result.Solution.Nodes.Single(n => n.Position == default);
        Assert.Equal(QuantityFormatter.FormatResultNumber(node.ReactionForceY!.Value.Newtons, QuantityKind.TransverseForce), reaction.Ry);
        Assert.Equal(QuantityFormatter.FormatResultNumber(node.ReactionForceZ!.Value.Newtons, QuantityKind.TransverseForce), reaction.Rz);
        Assert.Equal(QuantityFormatter.FormatResultNumber(node.ReactionMomentY!.Value.NewtonMeters, QuantityKind.Moment), reaction.My);
        Assert.Equal(QuantityFormatter.FormatResultNumber(node.ReactionMomentZ!.Value.NewtonMeters, QuantityKind.Moment), reaction.Mz);
        Assert.True(editor.Overview.HasReactionMoments);
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Arrange(window, 1100, 800);
        var selector = view.FindControl<TabStrip>("ResultPlaneSelector")!;
        var diagrams = Diagrams(view);
        Assert.True(selector.IsVisible);
        Assert.True(Named<Grid>(view, "MaximumMomentRow")!.IsVisible);
        var overview = view;
        Assert.NotNull(Named<ItemsControl>(overview, "SegmentAssessmentList"));
        Assert.False(Assert.Single(editor.Overview.SegmentAssessments).HasHeading);
        Assert.True(Named<ModelGroup>(view, "ReactionMomentsGroup")!.IsVisible);
        Assert.Equal(0, selector.SelectedIndex);
        Assert.All(diagrams, diagram => Assert.True(diagram.IsVisible));
        Capture("vertical");
        selector.SelectedIndex = 1;
        Arrange(window, 1100, 800);
        Assert.Equal(ResultPlane.Xy, editor.ResultPlane);
        var solution = analysis.Result!.Solution;
        Assert.Equal(solution.LateralExtrema!.MaximumTransverseDisplacement.Value.Meters,
            diagrams[0].Projection!.Markers.Max(marker => marker.SiValue));
        Assert.StartsWith("Ry", editor.Overview.ReactionYHeader);
        Assert.Equal(0, solution.LateralExtrema!.MinimumShearForce.Value.Newtons);
        Assert.Equal(0, solution.LateralExtrema.MaximumShearForce.Value.Newtons);
        Assert.False(diagrams[1].IsCompactZero);
        Assert.NotEmpty(diagrams[1].Projection!.Markers);
        Capture("lateral");

        selector.SelectedIndex = 2;
        Arrange(window, 1100, 800);
        Assert.True(diagrams[1].IsVisible);
        Assert.True(diagrams[2].IsVisible);
        Assert.False(diagrams[1].IsCompactZero);
        Assert.False(diagrams[2].IsCompactZero);
        var plot = diagrams[0].Projection!;
        Assert.Single(plot.Markers);
        var maxima = engineering.Resultants!;
        var expected = new[] { (maxima.Displacement.Value.Meters, maxima.Displacement.Position, maxima.Displacement.Side),
            (maxima.ShearForce.Value.Newtons, maxima.ShearForce.Position, maxima.ShearForce.Side),
            (maxima.BendingMoment.Value.NewtonMeters, maxima.BendingMoment.Position, maxima.BendingMoment.Side) };
        for (int i = 0; i < diagrams.Length; i++)
        {
            var diagram = diagrams[i];
            var projected = diagram.Projection!;
            var marker = Assert.Single(projected.Markers);
            Assert.Equal(expected[i].Item1, marker.SiValue);
            Assert.Equal(expected[i].Item2, marker.Position);
            Assert.Equal(expected[i].Item3, marker.Side);
            Assert.Empty(diagram.Regions);
            Assert.Contains("|", diagram.Title);
            Assert.Contains(projected.Sections.SelectMany(section => section), point =>
                point.Position == marker.Position && (marker.Side is null || point.Side == marker.Side)
                && Math.Abs(point.SiValue - marker.SiValue) <= Math.Max(1e-12, marker.SiValue * 1e-10));
            foreach (var point in projected.Sections.SelectMany(section => section))
            {
                var field = solution.EvaluateAt(point.Position, point.Side);
                double expectedValue = i switch
                {
                    0 => double.Hypot(field.DisplacementY!.Value.Meters, field.TransverseDisplacement.Meters),
                    1 => double.Hypot(field.ShearForceY!.Value.Newtons, field.ShearForce.Newtons),
                    _ => double.Hypot(field.BendingMomentZ!.Value.NewtonMeters, field.BendingMoment.NewtonMeters)
                };
                Assert.Equal(expectedValue, point.SiValue);
            }
            Assert.All(projected.Sections.SelectMany(section => section), point => Assert.True(point.SiValue >= 0));
        }
        var tip = solution.EvaluateAt(length, SpanDraft.Solver.EvaluationSide.Left);
        Assert.Equal(double.Hypot(tip.DisplacementY!.Value.Meters, tip.DisplacementZ!.Value.Meters),
            plot.Sections[^1][^1].SiValue);
        Assert.Same(revision, editor.Session.CurrentRevision);
        Assert.Same(analysis, editor.Overview.Analysis);
        Assert.Equal(dirty, editor.Session.IsDirty);
        Assert.Same(originalDocument, editor.Document);
        Assert.Equal(originalReactions, editor.Overview.Reactions);
        Assert.Empty(editor.Session.UndoHistory);
        Assert.Equal(1, solves);
        Capture("resultant");

        void Capture(string name)
        {
            var labels = diagrams.SelectMany(diagram => diagram.MarkerLabels).ToArray();
            Assert.NotEmpty(labels);
            Assert.All(labels, label => { Assert.Contains("=", label.Text); Assert.DoesNotContain("≈", label.Text); });
            if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is not { Length: > 0 } directory) return;
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(1100, 800), new Vector(96, 96));
            bitmap.Render(view);
            bitmap.Save(Path.Combine(directory, $"installed-{name}-de.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
    }

    [Theory]
    [InlineData(ResultPlane.Xy)]
    [InlineData(ResultPlane.Resultant)]
    public void PlaneSelectorTracksSuccessfulGlobalAnalysisAcrossModelChangesAndHistory(ResultPlane selected)
    {
        using var environment = new DesktopControlEnvironment();
        var length = Length.FromMeters(2);
        var section = new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16));
        var fixedSupport = new EditorSupport(Guid.NewGuid(), default, SupportType.Fixed, "A");
        var load = EditorPointLoad.Create(Guid.NewGuid(), length, PointLoadKind.Force, -1000, "F");
        EditorDocument Document(double angle, bool loaded) => new(
            [new EditorSegment(ProjectTemplates.Material, section,
                new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(angle))) { Length = length }],
            [fixedSupport], loaded ? [load] : []);
        var coupled = Document(.6, true);
        var unloaded = Document(.6, false);
        var editor = new EditorViewModel(coupled, () => { });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Arrange(window, 1100, 800);
        Assert.True(editor.CanSwitchPlane);
        Assert.True(view.FindControl<TabStrip>("ResultPlaneSelector")!.IsVisible);
        editor.ResultPlane = selected;
        Assert.Equal(selected, editor.ResultPlane);
        editor.Session.Commit(editor.Session.CurrentRevision.State with { Document = unloaded });
        Arrange(window, 1100, 800);
        // An unloaded beam proves every lateral field zero: no selector, no axes note, and the plane falls back to Xz.
        Assert.False(editor.CanSwitchPlane);
        Assert.False(editor.ShowGlobalAxesNote);
        Assert.Equal(ResultPlane.Xz, editor.ResultPlane);
        Assert.False(view.FindControl<TabStrip>("ResultPlaneSelector")!.IsVisible);
        Assert.False(view.FindControl<TextBlock>("GlobalAxesNote")!.IsVisible);
        Assert.All(Diagrams(view), diagram => { Assert.True(diagram.IsVisible); Assert.Equal(ResultPlane.Xz, diagram.Plane); });
        if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(1100, 800), new Vector(96, 96));
            bitmap.Render(view);
            bitmap.Save(Path.Combine(directory, "unloaded-plane.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        Assert.True(editor.Undo());
        Assert.True(editor.CanSwitchPlane);
        Assert.True(editor.ShowGlobalAxesNote);
        editor.ResultPlane = selected;
        Assert.Equal(selected, editor.ResultPlane);
        Assert.True(editor.Redo());
        Assert.False(editor.CanSwitchPlane);
        Assert.Equal(ResultPlane.Xz, editor.ResultPlane);
        Assert.True(editor.Undo());
        Assert.True(editor.CanSwitchPlane);
        var invalid = new EditorDocument(coupled.Segments, [], coupled.Loads);
        editor.Session.Commit(editor.Session.CurrentRevision.State with { Document = invalid });
        Arrange(window, 1100, 800);
        Assert.False(editor.Presentation.IsSuccess);
        Assert.False(editor.CanSwitchPlane);
        Assert.False(view.FindControl<StackPanel>("ResultDiagrams")!.IsVisible);
        Assert.All(Diagrams(view), diagram => Assert.Null(diagram.Projection));
    }

    [Theory]
    [InlineData(0, -1000, false)]
    [InlineData(.6, -1e-12, true)]
    public void PlaneSelectorDoesNotUseDisplayedPrecision(double angle, double force, bool expected)
    {
        using var environment = new DesktopControlEnvironment();
        var length = Length.FromMeters(2);
        var section = new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16));
        var segment = new EditorSegment(ProjectTemplates.Material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(angle))) { Length = length };
        var editor = new EditorViewModel(new EditorDocument([segment],
            [new(Guid.NewGuid(), default, SupportType.Fixed, "A")],
            [EditorPointLoad.Create(Guid.NewGuid(), length, PointLoadKind.Force, force, "F")]), () => { });
        Assert.True(editor.Presentation.IsSuccess, editor.Presentation.StatusText);
        Assert.Equal(expected, editor.CanSwitchPlane);
        editor.ApplyResultPresentation(new(UnitProfile.UnitedStates, 2));
        Assert.Equal(expected, editor.CanSwitchPlane);
        editor.ApplyResultPresentation(new(UnitProfile.Default, 5));
        Assert.Equal(expected, editor.CanSwitchPlane);
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Arrange(window, 1100, 800);
        Assert.False(Diagrams(view)[1].IsCompactZero);
        Assert.False(Diagrams(view)[2].IsCompactZero);
        Assert.Equal(expected, view.FindControl<TabStrip>("ResultPlaneSelector")!.IsVisible);
        Assert.Equal(expected, view.FindControl<TextBlock>("GlobalAxesNote")!.IsVisible);
        // A proven vertical bending offers no lateral plane, yet the lateral fields remain proven zero.
        editor.ResultPlane = ResultPlane.Xy;
        Assert.Equal(expected ? ResultPlane.Xy : ResultPlane.Xz, editor.ResultPlane);
        Arrange(window, 1100, 800);
        foreach (var diagram in new[] { Diagrams(view)[1], Diagrams(view)[2] })
        {
            diagram.Plane = ResultPlane.Xy;
            Assert.Equal(angle == 0, diagram.IsCompactZero);
        }
    }

    [Theory]
    [InlineData(0d, 0d, false)]
    [InlineData(Math.PI / 2, Math.PI / 2, false)]
    [InlineData(0d, Math.PI / 2, false)]
    [InlineData(.6, .6, true)]
    [InlineData(0d, .6, true)]
    public void PlaneSelectorFollowsTheProvenLateralDisplacementOfEverySegment(double first, double second, bool expected)
    {
        using var environment = new DesktopControlEnvironment();
        var section = new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16));
        EditorSegment Segment(double angle) => new(ProjectTemplates.Material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(angle))) { Length = Length.FromMeters(1) };
        var editor = new EditorViewModel(new EditorDocument([Segment(first), Segment(second)],
            [new(Guid.NewGuid(), default, SupportType.Fixed, "A")],
            [EditorPointLoad.Create(Guid.NewGuid(), Length.FromMeters(2), PointLoadKind.Force, -1000, "F")]), () => { });
        Assert.True(editor.Presentation.IsSuccess, editor.Presentation.StatusText);
        Assert.Equal(expected, editor.CanSwitchPlane);
        Assert.Equal(expected, editor.ShowGlobalAxesNote);
        Assert.Equal(!expected, editor.Presentation.Result!.Engineering.IsDisplacementYZeroProven);
    }

    [Fact]
    // The lateral internal forces of a statically determinate cantilever vanish physically, but are only proven zero
    // exactly when the solve yields exact zeros; the lateral displacement is the decisive, never-heuristic criterion.
    public void ARotatedCantileverKeepsThePlaneSelectorBecauseTheLateralDisplacementIsNotProvenZero()
    {
        using var environment = new DesktopControlEnvironment();
        var length = Length.FromMeters(2);
        var segment = new EditorSegment(ProjectTemplates.Material,
            new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16)),
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.6))) { Length = length };
        var editor = new EditorViewModel(new EditorDocument([segment],
            [new(Guid.NewGuid(), default, SupportType.Fixed, "A")],
            [EditorPointLoad.Create(Guid.NewGuid(), length, PointLoadKind.Force, -1000, "F")]), () => { });
        var engineering = editor.Presentation.Result!.Engineering;
        Assert.True(editor.Presentation.IsSuccess, editor.Presentation.StatusText);
        Assert.False(engineering.IsDisplacementYZeroProven, "wy");
        Assert.True(editor.CanSwitchPlane);
    }

    [Fact]
    public void NominalZeroInAPlanarResultKeepsTheRegularDiagram()
    {
        using var environment = new DesktopControlEnvironment();
        var document = new EditorDocument(Length.FromMeters(2), ProjectTemplates.Material, ProjectTemplates.Section,
            [new(Guid.NewGuid(), default, SupportType.Fixed, "A")]);
        var editor = new EditorViewModel(document, () => { });
        Assert.True(editor.Presentation.IsSuccess);
        Assert.False(editor.CanSwitchPlane);
        foreach (var kind in new[] { ResultDiagramKind.ShearForce, ResultDiagramKind.BendingMoment })
            Assert.False(new ResultDiagram { Presentation = editor.Presentation, Kind = kind }.IsCompactZero);
    }

    [Theory]
    [InlineData("de-DE", false, 1100)]
    [InlineData("de-DE", true, 1300)]
    [InlineData("en-US", false, 1300)]
    [InlineData("en-US", true, 1100)]
    public void CompactResultsRemainContainedAcrossLanguagesThemesAndWidths(string locale, bool dark, int width)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(locale);
        var previousTheme = Application.Current!.RequestedThemeVariant;
        try
        {
            Application.Current.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            var length = Length.FromMeters(2);
            var section = new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16));
            var segment = new EditorSegment(ProjectTemplates.Material, section,
                new SegmentBending.InstalledGeometry(SectionInstallation.Zero)) { Length = length };
            var editor = new EditorViewModel(new EditorDocument([segment],
                [new(Guid.NewGuid(), default, SupportType.Fixed, "A")], []), () => { });
            var view = new EditorView { DataContext = editor };
            var window = new Window { Content = view, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            Arrange(window, width, 800);
            foreach (var diagram in Diagrams(view).Skip(1))
            {
                Assert.True(diagram.IsCompactZero);
                using var heading = SchematicText.Format(diagram.TitleText, AppTypography.Typeface, AppTypography.Size("BodySize"), Brushes.Black, diagram.Bounds.Width - 16, TextAlignment.Center);
                using var message = SchematicText.Format(diagram.ZeroMessage, AppTypography.Typeface, AppTypography.Size("SecondarySize"), Brushes.Black, diagram.Bounds.Width - 16, TextAlignment.Center);
                Assert.True(heading.Height + message.Height + 20 <= diagram.Bounds.Height);
            }
            if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(width, 800), new Vector(96, 96));
                bitmap.Render(view);
                bitmap.Save(Path.Combine(directory, $"compact-{locale}-{(dark ? "dark" : "light")}-{width}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }
        }
        finally { Application.Current.RequestedThemeVariant = previousTheme; }
    }

    [Theory]
    [InlineData("de-DE", "Keine vertikale Querkraft", "Kein seitliches Biegemoment")]
    [InlineData("en-US", "No vertical shear force", "No lateral bending moment")]
    public void ZeroSectionsUseLocalizedCompactPresentationInAllPlanes(string cultureName, string shearText, string momentText)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(cultureName);
        var length = Length.FromMeters(2);
        var section = new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16));
        var segment = new EditorSegment(ProjectTemplates.Material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.6))) { Length = length };
        var editor = new EditorViewModel(new EditorDocument([segment],
            [new(Guid.NewGuid(), default, SupportType.Fixed, "A")], []), () => { });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Arrange(window, 1100, 800);
        var diagrams = Diagrams(view);
        Assert.False(diagrams[0].IsCompactZero);
        foreach (var plane in new[] { ResultPlane.Xz, ResultPlane.Xy, ResultPlane.Resultant })
        {
            diagrams[1].Plane = plane;
            diagrams[2].Plane = plane;
            Assert.True(diagrams[1].IsCompactZero);
            Assert.True(diagrams[2].IsCompactZero);
            Assert.True(diagrams[1].Height < diagrams[0].Height);
            Assert.True(diagrams[2].Height < diagrams[0].Height);
        }
        diagrams[1].Plane = ResultPlane.Xz;
        diagrams[2].Plane = ResultPlane.Xy;
        Assert.StartsWith(shearText, diagrams[1].ZeroMessage);
        Assert.StartsWith(momentText, diagrams[2].ZeroMessage);
    }

    [Theory]
    [InlineData("de-DE", "Durchbiegung |w(x)|", "Querkraft |V(x)|", "Biegemoment |M(x)|")]
    [InlineData("en-US", "Deflection |w(x)|", "Shear force |V(x)|", "Bending moment |M(x)|")]
    public void ResultantTitlesUseLocalizedMagnitudeNotation(string cultureName, string displacement, string shear, string moment)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(cultureName);
        var expected = new[] { displacement, shear, moment };
        var kinds = new[] { ResultDiagramKind.TransverseDisplacement, ResultDiagramKind.ShearForce, ResultDiagramKind.BendingMoment };
        for (int i = 0; i < kinds.Length; i++)
        {
            var diagram = new ResultDiagram { Kind = kinds[i], Plane = ResultPlane.Resultant };
            Assert.StartsWith(expected[i], diagram.Title);
        }
    }

    [Fact]
    public void ResultantShearJumpAndProbeUseMatchingOneSidedValues()
    {
        using var environment = new DesktopControlEnvironment();
        var length = Length.FromMeters(2);
        var middle = Length.FromMeters(1);
        var section = new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16));
        var segment = new EditorSegment(ProjectTemplates.Material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.6))) { Length = length };
        var document = new EditorDocument([segment], [new(Guid.NewGuid(), default, SupportType.Fixed, "A")],
            [EditorPointLoad.Create(Guid.NewGuid(), middle, PointLoadKind.Force, -1000, "F")]);
        var editor = new EditorViewModel(document, () => { });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        editor.ResultPlane = ResultPlane.Resultant;
        Arrange(window, 1100, 800);
        var shear = Diagrams(view)[1].Projection!;
        var jump = Assert.Single(shear.Jumps);
        Assert.Equal(middle, jump.Left.Position);
        Assert.Equal(SpanDraft.Solver.EvaluationSide.Left, jump.Left.Side);
        Assert.Equal(SpanDraft.Solver.EvaluationSide.Right, jump.Right.Side);
        editor.ToggleResultProbeTool();
        editor.ToggleResultProbeFixed(middle, true);
        Assert.Contains(editor.ResultProbeRows, row => row.Label == "|V|−" && row.Value == QuantityFormatter.FormatResult(jump.Left.SiValue, QuantityKind.TransverseForce, editor.ResultPresentation));
        Assert.Contains(editor.ResultProbeRows, row => row.Label == "|V|+" && row.Value == QuantityFormatter.FormatResult(jump.Right.SiValue, QuantityKind.TransverseForce, editor.ResultPresentation));
    }

    [Fact]
    public void InstalledStressSummaryFollowsTheSafetyGoverningSegment()
    {
        using var environment = new DesktopControlEnvironment();
        var section = new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16));
        var strong = new Material("Strong", Pressure.FromPascals(210e9), Pressure.FromPascals(900e6), MaterialStrengthType.Re);
        var weak = new Material("Weak", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6), MaterialStrengthType.Re);
        var bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.6));
        var segments = new[] { new EditorSegment(strong, section, bending) { Length = Length.FromMeters(1) },
            new EditorSegment(weak, section, bending) { Length = Length.FromMeters(1) } };
        var document = new EditorDocument(segments, [new(Guid.NewGuid(), default, SupportType.Fixed, "A")],
            [EditorPointLoad.Create(Guid.NewGuid(), Length.FromMeters(2), PointLoadKind.Force, -1000, "F")]);
        var editor = new EditorViewModel(document, () => { }, beam => BeamAnalysis.Analyze(beam, allowInstalledGeometry: true));
        var engineering = editor.Presentation.Result!.Engineering;
        Assert.Equal(1, engineering.GoverningSegmentIndex);
        Assert.True(engineering.SegmentAssessments[0].MaximumBendingStress.Pascals > engineering.SegmentAssessments[1].MaximumBendingStress.Pascals);
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Arrange(window, 1100, 800);
        var list = Named<ItemsControl>(view, "SegmentAssessmentList")!;
        var group = Named<ModelGroup>(view, "AdditionalSegmentsGroup")!;
        Assert.True(group.IsCollapsed);
        Assert.False(group.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Single(p => p.Name == "PART_Content").IsVisible);
        Assert.Equal(editor.Overview.SegmentAssessments[0], Assert.Single(list.Items));
        Assert.Same(editor.Overview.SegmentAssessments[1], editor.Overview.PrimaryAssessment);
        group.IsCollapsed = false;
        editor.ApplyResultPresentation(new ResultPresentationOptions(UnitProfile.UnitedStates, 5, EngineeringNotation.Automatic));
        Arrange(window, 1100, 800);
        Assert.False(group.IsCollapsed);
        Assert.Same(editor.Overview.SegmentAssessments[0], Assert.Single(list.Items));
        editor.ApplyResultPresentation(ResultPresentationOptions.Default);
        Arrange(window, 1100, 800);
        for (int i = 0; i < 2; i++)
        {
            var assessment = engineering.SegmentAssessments[i];
            var row = editor.Overview.SegmentAssessments[i];
            Assert.True(row.HasHeading);
            Assert.Equal(i == 1, row.IsGoverning);
            Assert.Equal(QuantityFormatter.FormatResult(assessment.MaximumBendingStress.Pascals, QuantityKind.Stress), row.Stress);
            Assert.Equal(QuantityFormatter.FormatCertifiedSafetyFactor(assessment.SafetyFactor, editor.ResultPresentation), row.SafetyFactor);
        }
    }

    [Theory]
    [InlineData(SupportType.Fixed, true)]
    [InlineData(SupportType.Pinned, false)]
    public void InstalledZeroReactionsDistinguishFreeDirectionsAndMomentAvailability(SupportType first, bool moments)
    {
        using var environment = new DesktopControlEnvironment();
        var length = Length.FromMeters(2);
        var section = new RectangleSectionGeometry(Length.FromMeters(.08), Length.FromMeters(.16));
        var segment = new EditorSegment(ProjectTemplates.Material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.Zero)) { Length = length };
        var supports = first == SupportType.Fixed
            ? new[] { new EditorSupport(Guid.NewGuid(), default, first, "A") }
            : new[] { new EditorSupport(Guid.NewGuid(), default, first, "A"), new EditorSupport(Guid.NewGuid(), length, SupportType.Roller, "B") };
        var editor = new EditorViewModel(new EditorDocument([segment], supports, []), () => { },
            beam => BeamAnalysis.Analyze(beam, allowInstalledGeometry: true));
        Assert.True(editor.Presentation.IsSuccess, editor.Presentation.StatusText);
        Assert.Equal(moments, editor.Overview.HasReactionMoments);
        var row = editor.Overview.Reactions[0];
        Assert.Equal("0", row.Ry);
        Assert.Equal("0", row.Rz);
        Assert.Equal(moments ? "0" : "—", row.My);
        Assert.Equal(moments ? "0" : "—", row.Mz);
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Arrange(window, 1100, 800);
        Assert.Equal(moments, Named<ModelGroup>(view, "ReactionMomentsGroup")!.IsVisible);
        Assert.False(editor.CanSwitchPlane);
        Assert.False(view.FindControl<TabStrip>("ResultPlaneSelector")!.IsVisible);
        foreach (var diagram in Diagrams(view))
        {
            diagram.Plane = ResultPlane.Resultant;
            var projection = diagram.Projection!;
            Assert.Equal(0, Assert.Single(projection.Markers).SiValue);
            Assert.All(projection.Sections.SelectMany(section => section), point => Assert.Equal(0, point.SiValue));
            Assert.Equal(diagram.Bounds.Height - 12, projection.Scale.ZeroY);
        }
        if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } directory)
        {
            var overview = new ResultsPanelView { DataContext = editor, Width = 340 };
            var preview = new Window { Content = overview, Width = 340, Height = 800 };
            preview.Show();
            for (int pass = 0; pass < 3; pass++) { preview.Measure(new Size(340, 800)); preview.Arrange(new Rect(0, 0, 340, 800)); preview.UpdateLayout(); }
            var scroll = Named<ScrollViewer>(overview, "ResultsScroll")!;
            scroll.Offset = new Vector(0, scroll.Extent.Height);
            preview.UpdateLayout();
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(340, 800), new Vector(96, 96));
            bitmap.Render(overview);
            bitmap.Save(Path.Combine(directory, moments ? "overview-with-moments.png" : "overview-without-moments.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            preview.Close();
        }
    }

    [Theory]
    [InlineData("de-DE", 0)]
    [InlineData("en-US", -600)]
    public void ResultsOwnOneStatusAndRestoreDiagramLayoutAfterFailure(string culture, double annotationOffset)
    {
        using var environment = new DesktopControlEnvironment();
        using var cultures = new UiCultureScope(culture);
        var document = Document();
        var editor = new EditorViewModel(document.WithSupports([]), () => { });
        editor.SetAnnotationOffset(document.Loads[0].Id, new(0, annotationOffset));
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        var status = view.FindControl<Grid>("ResultStatus")!;
        var statusText = view.FindControl<TextBlock>("AnalysisStatus")!;
        var statusTitle = view.FindControl<TextBlock>("AnalysisStatusTitle")!;
        var stack = view.FindControl<StackPanel>("ResultDiagrams")!;
        var upper = view.FindControl<ScrollViewer>("EditorScroll")!;
        var lower = view.FindControl<ScrollViewer>("DiagramScroll")!;
        var surface = view.FindControl<BeamEditorSurface>("BeamSurface")!;
        Arrange(window, 1250, 618);
        var overview = view;
        AssertFailure();
        Assert.True(editor.Session.Commit(new(document, editor.EditorPresentation)));
        Arrange(window, 1250, 618);
        AssertSuccess();
        double diagramExtent = lower.Extent.Height;
        double diagramWidth = Diagrams(view)[0].Bounds.Width;
        var diagramPositions = Diagrams(view).Select(d => d.Bounds).ToArray();
        var projections = Diagrams(view).Select(d => d.Projection).ToArray();
        lower.Offset = new(0, 60);
        Assert.True(lower.Offset.Y > 0);

        Assert.True(editor.Session.Commit(new(document.WithSupports([]), editor.EditorPresentation)));
        Arrange(window, 1250, 618);
        AssertFailure();
        Assert.True(lower.Extent.Height < diagramExtent);
        Assert.Equal(0, lower.Offset.Y);
        Assert.Equal(annotationOffset != 0, upper.ScrollBarMaximum.Y > 0);
        Assert.Equal(annotationOffset != 0 ? ScrollBarVisibility.Visible : ScrollBarVisibility.Hidden,
            lower.VerticalScrollBarVisibility);

        Assert.True(editor.Undo());
        Arrange(window, 1250, 618);
        AssertSuccess();
        Assert.Equal(diagramExtent, lower.Extent.Height);
        Assert.Equal(diagramWidth, Diagrams(view)[0].Bounds.Width);
        Assert.Equal(diagramPositions, Diagrams(view).Select(d => d.Bounds));
        for (int i = 0; i < projections.Length; i++)
            Assert.NotSame(projections[i], Diagrams(view)[i].Projection);

        // The inert test window is never shown; check visibility through the workspace ancestors.
        bool VisibleInWorkspace(Control control) => control.IsVisible && control.GetVisualAncestors()
            .OfType<Control>().TakeWhile(c => c is not Window).All(c => c.IsVisible);

        void AssertFailure()
        {
            Assert.False(editor.Presentation.IsSuccess);
            Assert.True(VisibleInWorkspace(status));
            Assert.Equal(editor.Presentation.StatusTitle, statusTitle.Text);
            Assert.Equal(editor.Presentation.StatusText, statusText.Text);
            Assert.Empty(status.GetVisualDescendants().OfType<PathIcon>());
            double center = status.TranslatePoint(default, lower)!.Value.X + status.Bounds.Width / 2;
            Assert.InRange(Math.Abs(center - lower.Viewport.Width / 2), 0, .5);
            Assert.True(status.Bounds.Top > 0);
            Assert.True(statusTitle.Bounds.Bottom < statusText.Bounds.Top);
            foreach (var text in new[] { statusTitle, statusText })
            {
                Assert.Equal(Avalonia.Media.TextAlignment.Center, text.TextAlignment);
                Assert.All(text.TextLayout.TextLines, line => Assert.False(line.HasCollapsed));
                Assert.True(text.Bounds.Height >= text.TextLayout.Height);
                Assert.True(new Rect(status.Bounds.Size).Contains(new Rect(text.Bounds.Position, text.Bounds.Size)));
            }
            Assert.Same(statusText, Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(),
                t => VisibleInWorkspace(t) && t.Text == editor.Presentation.StatusText));
            Assert.False(stack.IsVisible);
            Assert.Equal(default, stack.DesiredSize);
            Assert.All(Diagrams(view), d =>
            {
                Assert.False(VisibleInWorkspace(d));
                Assert.Null(d.Projection);
                Assert.Empty(d.MarkerLabels);
            });
            Assert.Null(Named<TextBlock>(overview, "AnalysisStatus"));
            Assert.Null(editor.Overview.PrimaryAssessment);
            Assert.Empty(editor.Overview.AdditionalAssessments);
            Assert.Empty(editor.Presentation.DisplacementNumber);
            Assert.False(Named<StackPanel>(overview, "IndicatorsSection")!.IsVisible);
            Assert.False(VisibleInWorkspace(Named<StackPanel>(overview, "IndicatorsPanel")!));
            Assert.Equal(upper.Viewport.Width, lower.Viewport.Width);
            Assert.True(lower.Extent.Width <= lower.Viewport.Width);
        }

        void AssertSuccess()
        {
            Assert.True(editor.Presentation.IsSuccess);
            Assert.False(status.IsVisible);
            Assert.Equal(default, status.DesiredSize);
            Assert.True(stack.IsVisible);
            Assert.Equal(3, Diagrams(view).Length);
            Assert.All(Diagrams(view), d =>
            {
                Assert.True(VisibleInWorkspace(d));
                Assert.Equal(180, d.Bounds.Height);
                Assert.Same(editor.Presentation, d.Presentation);
                Assert.Same(surface.StationLayout, d.Projection!.StationLayout);
                Assert.Equal(surface.Bounds.Width, d.Bounds.Width);
                Assert.Equal(surface.TranslatePoint(default, view)!.Value.X, d.TranslatePoint(default, view)!.Value.X);
            });
            Assert.Equal(0, Diagrams(view)[0].Bounds.Top);
            Assert.True(Named<StackPanel>(overview, "IndicatorsSection")!.IsVisible);
            Assert.True(VisibleInWorkspace(Named<StackPanel>(overview, "IndicatorsPanel")!));
            Assert.Equal(upper.Viewport.Width, lower.Viewport.Width);
            Assert.Equal(ScrollBarVisibility.Disabled, lower.HorizontalScrollBarVisibility);
            Assert.True(lower.Extent.Width <= lower.Viewport.Width);
        }
    }

    [Fact]
    public void LongStatusHintWrapsWithoutClippingInTheCompactResultsArea()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var view = new EditorView { DataContext = new EditorViewModel(Document().WithSupports([]), () => { }) };
        var window = new Window { Content = view };
        Arrange(window, 1100, 618);
        var state = new AnalysisPresentationState(AnalysisPresentationKind.IllConditionedSystem, null);
        var status = view.FindControl<Grid>("ResultStatus")!;
        var title = view.FindControl<TextBlock>("AnalysisStatusTitle")!;
        var hint = view.FindControl<TextBlock>("AnalysisStatus")!;
        // Exercise the longest explanation without requiring a numerical failure fixture in a layout test.
        title.Text = state.StatusTitle;
        hint.Text = state.StatusText;
        Arrange(window, 1100, 618);

        Assert.True(hint.TextLayout.TextLines.Count > 1);
        Assert.All(hint.TextLayout.TextLines, line => Assert.False(line.HasCollapsed));
        Assert.True(hint.Bounds.Height >= hint.TextLayout.Height);
        Assert.True(new Rect(status.Bounds.Size).Contains(new Rect(hint.Bounds.Position, hint.Bounds.Size)));
        Assert.True(title.Bounds.Bottom < hint.Bounds.Top);
        var scroll = view.FindControl<ScrollViewer>("DiagramScroll")!;
        Assert.True(scroll.Extent.Height <= scroll.Viewport.Height);
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width);
    }

    [Fact]
    public void HeightChangesReclaimGuttersAndRestoreIndependentScrollOffsets()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(), () => { });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        var upper = view.FindControl<ScrollViewer>("EditorScroll")!;
        var lower = view.FindControl<ScrollViewer>("DiagramScroll")!;
        var surface = view.FindControl<BeamEditorSurface>("BeamSurface")!;
        Arrange(window, 1250, 1300);
        double fullWidth = upper.Viewport.Width;
        Assert.Equal(upper.Bounds.Width, fullWidth);
        Assert.Equal(fullWidth, lower.Viewport.Width);

        for (int cycle = 0; cycle < 2; cycle++)
        {
            Arrange(window, 1250, 618);
            double narrowWidth = upper.Viewport.Width;
            Assert.True(narrowWidth < fullWidth);
            Assert.Equal(narrowWidth, lower.Viewport.Width);
            lower.Offset = new(0, 60);
            var diagramOffset = lower.Offset;
            editor.SetAnnotationOffset(editor.Document.Loads[0].Id, new(0, -600));
            Arrange(window, 1250, 618);
            upper.Offset = new(0, upper.ScrollBarMaximum.Y);
            Assert.True(upper.Offset.Y > 0);
            Assert.Equal(diagramOffset, lower.Offset);

            editor.SetAnnotationOffset(editor.Document.Loads[0].Id, null);
            Arrange(window, 1250, 618);
            Assert.Equal(0, upper.Offset.Y);
            Assert.Equal(diagramOffset, lower.Offset);
            Assert.Equal(narrowWidth, upper.Viewport.Width);
            Arrange(window, 1250, 1300);
            Assert.Equal(fullWidth, upper.Viewport.Width);
            Assert.Equal(fullWidth, lower.Viewport.Width);
            Assert.Equal(0, lower.Offset.Y);
            Assert.All(Diagrams(view), d => Assert.Same(surface.StationLayout, d.Projection!.StationLayout));
        }
    }

    [Fact]
    public void ADividerSeparatesBeamAndResultsAndTheLastDiagramHasAsMuchRoomBelowAsBetweenDiagrams()
    {
        using var environment = new DesktopControlEnvironment();
        var view = new EditorView { DataContext = new EditorViewModel(Document(), () => { }) };
        var window = new Window { Content = view };
        Arrange(window, 1250, 1600);
        var upper = view.FindControl<ScrollViewer>("EditorScroll")!;
        var lower = view.FindControl<ScrollViewer>("DiagramScroll")!;
        var divider = view.FindControl<Border>("ResultsDivider")!;
        var diagrams = Diagrams(view).ToList();

        // The hairline lies between the two viewports, spans their width and does not overlap either.
        Assert.Equal(upper.Bounds.Bottom, divider.Bounds.Top, 0.5);
        Assert.Equal(divider.Bounds.Bottom, lower.Bounds.Top, 0.5);
        Assert.Equal(upper.Bounds.Width, divider.Bounds.Width, 0.5);

        double between = diagrams[1].TranslatePoint(default, view)!.Value.Y - diagrams[0].TranslatePoint(default, view)!.Value.Y - diagrams[0].Bounds.Height;
        var stack = view.FindControl<StackPanel>("ResultDiagrams")!;
        double below = stack.Margin.Bottom;
        Assert.True(between > 0);
        Assert.Equal(between, below, 0.5);
    }

    [Theory]
    [InlineData(1100, 618)]
    [InlineData(1250, 768)]
    [InlineData(1599, 1300)]
    [InlineData(1600, 1300)]
    [InlineData(1601, 1300)]
    [InlineData(2400, 1300)]
    [InlineData(2400, 618)]
    public void TechnicalContentFillsAvailableWidthUpToItsSharedCenteredLimit(double width, double height)
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(), () => { });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Arrange(window, width, height);
        var upper = view.FindControl<ScrollViewer>("EditorScroll")!;
        var lower = view.FindControl<ScrollViewer>("DiagramScroll")!;
        var surface = view.FindControl<BeamEditorSurface>("BeamSurface")!;
        var overview = Assert.Single(view.GetVisualDescendants().OfType<ResultsPanelView>());
        Assert.Equal(EditorViewModel.OpenResultsPanelWidth(width), overview.Bounds.Width, 1.0); // whole-pixel layout
        // The model panel and the tool rail sit left of the content; the results panel is the right column.
        double contentLeft = upper.TranslatePoint(default, view)!.Value.X;
        Assert.Equal(width - overview.Bounds.Width - contentLeft, upper.Bounds.Width, 0.5);
        Assert.Equal(upper.TranslatePoint(new(upper.Bounds.Width, 0), view)!.Value.X, overview.TranslatePoint(default, view)!.Value.X, 0.5);
        Assert.Equal(upper.Viewport.Width, lower.Viewport.Width);
        Assert.Equal(Math.Min(1280, upper.Viewport.Width), surface.Bounds.Width);
        double surfaceLeft = surface.TranslatePoint(default, view)!.Value.X;
        double centeredLeft = upper.TranslatePoint(default, view)!.Value.X + (upper.Viewport.Width - surface.Bounds.Width) / 2;
        Assert.InRange(Math.Abs(surfaceLeft - centeredLeft), 0, .5);
        foreach (var diagram in Diagrams(view))
        {
            Assert.Equal(surface.Bounds.Width, diagram.Bounds.Width);
            Assert.Equal(surfaceLeft, diagram.TranslatePoint(default, view)!.Value.X);
            Assert.Same(surface.StationLayout, diagram.Projection!.StationLayout);
            Assert.Equal(180, diagram.Bounds.Height);
        }
        foreach (var scroll in new[] { upper, lower })
        {
            Assert.Equal(ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
            Assert.Equal(0, scroll.Offset.X);
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width);
        }
    }

    [Theory]
    [InlineData(1250, 1300, 0, false, false)]
    [InlineData(1250, 618, 0, false, true)]
    [InlineData(1250, 2000, -1400, true, false)]
    [InlineData(1250, 618, -600, true, true)]
    [InlineData(2400, 1300, 0, false, false)]
    [InlineData(2400, 618, 0, false, true)]
    [InlineData(2400, 2000, -1400, true, false)]
    [InlineData(2400, 618, -600, true, true)]
    public void GuttersExistOnlyForActualOverflowAndOnlyScrollableBarsAcceptInput(
        double width, double height, double annotationOffset, bool editorOverflows, bool diagramsOverflow)
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(), () => { });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        editor.SetAnnotationOffset(editor.Document.Loads[0].Id, new(0, annotationOffset));
        Arrange(window, width, height);
        var upper = view.FindControl<ScrollViewer>("EditorScroll")!;
        var lower = view.FindControl<ScrollViewer>("DiagramScroll")!;
        bool needsGutter = editorOverflows || diagramsOverflow;
        Assert.Equal(upper.Viewport.Width, lower.Viewport.Width);
        foreach (var (scroll, overflows) in new[] { (upper, editorOverflows), (lower, diagramsOverflow) })
        {
            var bar = VerticalBar(scroll);
            Assert.Equal(overflows, scroll.Extent.Height > scroll.Viewport.Height);
            Assert.Equal(needsGutter ? ScrollBarVisibility.Visible : ScrollBarVisibility.Hidden, scroll.VerticalScrollBarVisibility);
            Assert.Equal(needsGutter, bar.IsVisible);
            Assert.Equal(overflows ? 1 : 0, bar.Opacity);
            Assert.Equal(overflows, bar.IsHitTestVisible);
            Assert.Equal(needsGutter ? bar.Bounds.Width : 0, scroll.Bounds.Width - scroll.Viewport.Width);
            scroll.Offset = new(0, scroll.ScrollBarMaximum.Y);
            Assert.Equal(overflows, scroll.Offset.Y > 0);
        }
        var surface = view.FindControl<BeamEditorSurface>("BeamSurface")!;
        Assert.True(upper.Bounds.Height <= Math.Ceiling(view.FindControl<Grid>("EditorContent")!.Bounds.Height * .6));
        Assert.All(Diagrams(view), d =>
        {
            Assert.Equal(surface.Bounds.Width, d.Bounds.Width);
            Assert.Equal(surface.TranslatePoint(default, view)!.Value.X, d.TranslatePoint(default, view)!.Value.X);
            Assert.Same(surface.StationLayout, d.Projection!.StationLayout);
        });
    }

    [Fact]
    public void CloselySpacedEditorStationsAndResizingKeepAxisAndAllDiagramsAligned()
    {
        using var environment = new DesktopControlEnvironment();
        int calls = 0;
        var document = Document().WithLoads([
            new EditorPointForce(Guid.NewGuid(), Length.FromMeters(.01), Force.FromNewtons(-1000), "F1"),
            new EditorPointMoment(Guid.NewGuid(), Length.FromMeters(.011), Moment.FromNewtonMeters(100), "M1")]);
        var editor = new EditorViewModel(document, () => { }, b => { calls++; return BeamAnalysis.Analyze(b); });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        foreach (double width in new[] { 1100d, 1600d })
        {
            Arrange(window, width);
            var surface = view.FindControl<BeamEditorSurface>("BeamSurface")!;
            var scene = surface.FindControl<BeamCanvas>("TechnicalCanvas")!.Scene!;
            Assert.True(surface.StationLayout!.IsDistorted);
            Assert.Same(scene.Frame.Layout, surface.FindControl<CoordinateAxisPane>("CoordinateAxis")!.StationLayout);
            foreach (var diagram in Diagrams(view))
            {
                Assert.Same(scene.Frame.Layout, diagram.Projection!.StationLayout);
                foreach (var station in scene.Frame.Layout.Stations)
                    Assert.Contains(diagram.Projection.Sections.SelectMany(s => s),
                        p => p.Position.Meters == station.PhysicalX && p.Screen.X == station.ScreenX);
            }
            Snapshot(view, $"distorted-{(int)width}");
        }
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(618, -600)]
    [InlineData(618, 600)]
    [InlineData(260, -600)]
    public void HighAnnotationsAndSmallViewportsKeepIndependentReachableScrollRegions(double height, double offset)
    {
        using var environment = new DesktopControlEnvironment();
        int calls = 0;
        var editor = new EditorViewModel(Document(), () => { }, b => { calls++; return BeamAnalysis.Analyze(b); });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view }; Arrange(window);
        editor.SetAnnotationOffset(editor.Document.Loads[0].Id, new(0, offset)); Arrange(window, 1100, height);
        var upper = view.FindControl<ScrollViewer>("EditorScroll")!;
        var lower = view.FindControl<ScrollViewer>("DiagramScroll")!;
        var sidebar = Named<ScrollViewer>(view, "ResultsScroll")!;
        var surface = view.FindControl<BeamEditorSurface>("BeamSurface")!;
        var scene = surface.FindControl<BeamCanvas>("TechnicalCanvas")!.Scene!;
        Assert.True(upper.Extent.Height > upper.Viewport.Height);
        Assert.Equal(1, VerticalBar(upper).Opacity);
        Assert.True(VerticalBar(upper).IsHitTestVisible);
        Assert.InRange(upper.Bounds.Height, 1, Math.Ceiling(view.FindControl<Grid>("EditorContent")!.Bounds.Height * .6));
        Assert.True(lower.Bounds.Height > 0);
        Assert.Equal(upper.Viewport.Width, lower.Viewport.Width);
        Assert.All(scene.Annotations, a => { Assert.True(a.Bounds.Top >= 0); Assert.True(a.Bounds.Bottom <= scene.Frame.Viewport.Height); });
        Assert.Equal(ScrollBarVisibility.Disabled, upper.HorizontalScrollBarVisibility);
        Assert.Equal(ScrollBarVisibility.Disabled, lower.HorizontalScrollBarVisibility);
        var sidebarOffset = sidebar.Offset;
        lower.Offset = new(0, 60); Arrange(window, 1100, height);
        Assert.Equal(0, upper.Offset.Y); Assert.Equal(sidebarOffset, sidebar.Offset);
        var diagramOffset = lower.Offset;
        upper.Offset = new(0, upper.Extent.Height); Arrange(window, 1100, height);
        Assert.True(upper.Offset.Y > 0);
        Assert.Equal(diagramOffset, lower.Offset); Assert.Equal(sidebarOffset, sidebar.Offset);
        Assert.All(Diagrams(view), d => Assert.Same(scene.Frame.Layout, d.Projection!.StationLayout));
        Assert.Equal(1, calls);
        Snapshot(view, $"overflow-{(int)height}-{(int)offset}");
    }

    [Fact]
    public void EditorScrollbarAppearsAndDisappearsWithoutChangingStationCoordinatesOrOtherOffsets()
    {
        using var environment = new DesktopControlEnvironment();
        int calls = 0;
        var editor = new EditorViewModel(Document(), () => { }, b => { calls++; return BeamAnalysis.Analyze(b); });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Arrange(window, 1100, 618);
        var upper = view.FindControl<ScrollViewer>("EditorScroll")!;
        var lower = view.FindControl<ScrollViewer>("DiagramScroll")!;
        var surface = view.FindControl<BeamEditorSurface>("BeamSurface")!;
        var stations = surface.StationLayout!.Stations.Select(s => s.ScreenX).ToArray();
        double viewportWidth = upper.Viewport.Width;
        lower.Offset = new(0, 60);
        var diagramOffset = lower.Offset;
        var bar = VerticalBar(upper);
        Assert.Equal(0, bar.Maximum);
        Assert.Equal(0, bar.Opacity);
        Assert.False(bar.IsHitTestVisible);

        editor.SetAnnotationOffset(editor.Document.Loads[0].Id, new(0, -600));
        Arrange(window, 1100, 618);
        Assert.True(bar.Maximum > 0);
        Assert.Equal(1, bar.Opacity);
        Assert.True(bar.IsHitTestVisible);
        Assert.Equal(viewportWidth, upper.Viewport.Width);
        Assert.Equal(viewportWidth, lower.Viewport.Width);
        Assert.Equal(stations, surface.StationLayout!.Stations.Select(s => s.ScreenX));
        Assert.Equal(diagramOffset, lower.Offset);
        upper.Offset = new(0, upper.Extent.Height);
        Arrange(window, 1100, 618);
        Assert.True(upper.Offset.Y > 0);

        editor.SetAnnotationOffset(editor.Document.Loads[0].Id, null);
        Arrange(window, 1100, 618);
        Assert.Equal(0, bar.Maximum);
        Assert.Equal(0, bar.Opacity);
        Assert.False(bar.IsHitTestVisible);
        Assert.Equal(0, upper.Offset.Y);
        Assert.Equal(diagramOffset, lower.Offset);
        Assert.Equal(viewportWidth, upper.Viewport.Width);
        Assert.Equal(stations, surface.StationLayout!.Stations.Select(s => s.ScreenX));
        Assert.All(Diagrams(view), d => Assert.Same(surface.StationLayout, d.Projection!.StationLayout));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task OpenNewAndRecoveryReplaceTheDiagramSourceWithoutRetainingOldResults()
    {
        using var environment = new DesktopControlEnvironment();
        var app = new ProjectTestSupport.App();
        var view = new EditorView { DataContext = app.Main.Editor };
        var window = new Window { Content = view }; Arrange(window);
        Assert.All(Diagrams(view), d => Assert.Null(d.Projection));
        app.Dialogs.Leave = LeaveDecision.Discard;
        app.Dialogs.OpenPath = ProjectTestSupport.TestPath("diagrams.spandraft");
        app.Files.Data[app.Dialogs.OpenPath] = ProjectFileCodec.Serialize(new(Document(), new()));
        Assert.True(await app.Main.OpenAsync());
        view.DataContext = app.Main.Editor; Arrange(window);
        Assert.Equal(2, app.Analyses);
        Assert.All(Diagrams(view), d => Assert.Same(app.Main.Editor!.Presentation, d.Presentation));
        Assert.All(Diagrams(view), d => Assert.NotNull(d.Projection));
        Assert.True(await app.Main.NewAsync());
        view.DataContext = app.Main.Editor; Arrange(window);
        Assert.All(Diagrams(view), d => Assert.NotNull(d.Projection));
        ProjectTestSupport.CompleteSetup(app.Main); Assert.True(await app.Main.Setup.ConfirmAsync());
        view.DataContext = app.Main.Editor; Arrange(window);
        Assert.Equal(3, app.Analyses);
        Assert.All(Diagrams(view), d => Assert.Null(d.Projection));

        var restored = new ProjectTestSupport.App(create: false);
        restored.Restore(new(new(Document(), new()), ProjectTestSupport.TestPath("recovered.spandraft"), ProjectTestSupport.Now));
        view.DataContext = restored.Main.Editor; Arrange(window);
        Assert.Equal(1, restored.Analyses);
        Assert.All(Diagrams(view), d => { Assert.NotNull(d.Projection); Assert.Same(restored.Main.Editor!.Presentation, d.Presentation); });
    }

    [Fact]
    public void DiagramsMarkEverySegmentBoundaryAtItsStationPosition()
    {
        using var environment = new DesktopControlEnvironment();
        var document = Document();
        var first = document.Segments[0];
        document = new EditorDocument(document.Length, [Length.FromMeters(document.Length.Meters / 2)],
            [first, first], document.Supports, document.Loads, document.NamingState,
            document.DistributedLoads, document.SelfWeight);
        var editor = new EditorViewModel(document, () => { });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Arrange(window, 1250, 1300);

        var diagrams = Diagrams(view);
        Assert.NotEmpty(diagrams);
        var surface = view.FindControl<BeamEditorSurface>("BeamSurface")!;
        double expected = surface.StationLayout!.Transform.PhysicalToScreen(document.Length.Meters / 2);
        Assert.All(diagrams, d => Assert.Equal([expected], d.SegmentBoundaryXs));
    }
}
