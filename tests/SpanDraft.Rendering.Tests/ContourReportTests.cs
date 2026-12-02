using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Reporting;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting;
using SpanDraft.Reporting.Notation;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class ContourReportTests : ProjectReportTestSupport
{
    [Fact]
    public async Task MechanicallyEquivalentMirrorUpdatesProjectHistoryAndPdfWithoutSolvingAgain()
    {
        var contour = SteppedContour();
        var state = new ProjectState(Cantilever(contour, SectionAxisDesignation.Y), new());
        int analyses = 0;
        var (main, _) = Open(state, analyzed: () => analyses++);
        var editor = main.Editor!;
        var session = editor.Session;
        var originalRevision = session.CurrentRevision;
        var initial = Assert.IsType<ContourSectionDefinition>(editor.Document.Section);
        var originalPicture = CaptureSketch(editor);
        var originalAnalysis = editor.Presentation.Result;
        int initialAnalyses = analyses;

        main.EditProject();
        main.Setup.ShowSections();
        var vm = main.Setup.Definition!;
        var originalPreview = vm.Preview!;
        Assert.True(vm.MirrorContourAboutZ());
        var mirrored = Assert.IsType<ContourSectionDefinition>(vm.Section);
        Assert.Equal(initial.Area, mirrored.Area);
        Assert.Equal(initial.GetAxis(SectionAxisDesignation.Y), mirrored.GetAxis(SectionAxisDesignation.Y));
        Assert.False(ProjectState.SectionContentEquals(initial, mirrored));
        Assert.False(originalPreview.Contours[0].Select(s => s.Start).SequenceEqual(vm.Preview!.Contours[0].Select(s => s.Start)));
        Assert.True(await main.Setup.ConfirmAsync());
        Assert.True(await main.Setup.ConfirmAsync());
        Assert.Same(editor, main.Editor);
        Assert.Same(mirrored, editor.Document.Section);
        Assert.NotEqual(originalRevision.RevisionId, session.CurrentRevision.RevisionId);
        Assert.True(session.IsDirty);
        Assert.Single(session.UndoHistory);
        Assert.Same(originalAnalysis, editor.Presentation.Result);
        var mirroredPicture = CaptureSketch(editor);
        Assert.False(originalPicture.SequenceEqual(mirroredPicture));

        Assert.True(main.Undo());
        Assert.Same(initial, editor.Document.Section);
        Assert.Same(originalRevision, session.CurrentRevision);
        Assert.False(session.IsDirty);
        Assert.Equal(originalPicture, CaptureSketch(editor));
        Assert.True(main.Redo());
        Assert.Same(mirrored, editor.Document.Section);
        Assert.Equal(mirroredPicture, CaptureSketch(editor));
        Assert.Equal(initialAnalyses, analyses);

        Assert.NotEqual(mirrored.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea,
            mirrored.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea);
        editor.ApplySetup(mirrored, SectionAxisDesignation.Z, editor.Document.Material);
        Assert.Equal(initialAnalyses + 1, analyses);
    }

    [Fact]
    public void TheBeamAndPdfUseContourStiffnessAndBothDirectedSectionModuli()
    {
        var contour = SteppedContour();
        var editor = new EditorViewModel(Cantilever(contour, SectionAxisDesignation.Z), () => { });
        var result = editor.Presentation.Result!;
        var axis = contour.GetAxis(SectionAxisDesignation.Z);
        double i = axis.SecondMomentOfArea.MetersToTheFourth;
        double e = editor.Document.Material.YoungsModulus.Pascals;
        double positive = axis.PositiveSectionModulus.CubicMeters, negative = axis.NegativeSectionModulus.CubicMeters;
        Assert.NotEqual(positive, negative);
        Near(2000, result.Solution.Nodes[0].ReactionY!.Value.Newtons);
        Near(2000d / (3 * e * i), Math.Abs(result.Engineering.CriticalTransverseDisplacement.Value.Meters));
        Near(2000 / Math.Min(positive, negative), result.Engineering.MaximumBendingStress.Pascals);
        using var report = ProjectReport.Capture(editor, Now);
        var properties = Assert.Single(report.Data.Segments).SectionProperties;
        Assert.Contains(properties, text => text.Runs.Any(r => r.Position == TechnicalPosition.Superscript && r.Text == "+"));
        Assert.Contains(properties, text => text.Runs.Any(r => r.Position == TechnicalPosition.Superscript && r.Text == "−"));
        Assert.NotEmpty(CaptureSketch(editor));

        static void Near(double expected, double actual) => Assert.InRange(Math.Abs(actual - expected) / expected, 0, 1e-12);
    }

    [Fact]
    public void DrawingUsesTheResolvedJoinAndLocatesAFullCircleBeforeConvertingToDouble()
    {
        double radius = 1 - 32 * Math.ScaleB(1, -52);
        var lower = P(0, -1);
        var upper = P(0, 1);
        var section = new ContourSectionDefinition(new SectionGeometry(new SectionContour(
            [new SectionArc(P(0, 0), lower, upper, ArcDirection.Counterclockwise, M(radius)), new SectionLine(upper, lower)])));
        var preview = SectionPreviewGeometryResolver.FromSection(section);
        var arc = preview.Contours[0][0];
        var line = preview.Contours[0][1];
        Assert.Equal(0, arc.Start.Y);
        Assert.Equal(1, arc.End.Y);
        Assert.Equal(arc.End, line.Start);
        Assert.Equal(arc.Start, line.End);
        Assert.NotEmpty(arc.Curves);
        Assert.Equal(arc.End, arc.Curves[^1].End);
        // Joining the chord to its stored endpoint in the same frame would leave the outline.
        Assert.True((lower.Z.Meters + radius) / (2 * radius) < arc.Start.Y);

        double far = Math.ScaleB(1, 52);
        var center = P(far, 0);
        var outer = P(far, .25);
        var inner = P(far, .125);
        var farSection = new ContourSectionDefinition(new SectionGeometry(
            new SectionContour([new SectionArc(center, outer, outer, ArcDirection.Counterclockwise)]),
            [new SectionContour([new SectionArc(center, inner, inner, ArcDirection.Clockwise)])]));
        var drawing = SectionPreviewGeometryResolver.FromSection(farSection);
        Assert.Equal(1, drawing.Width);
        Assert.Equal(1, drawing.Height);
        Assert.Equal(new Avalonia.Point(.5, .5), drawing.Centroid);
        Assert.Equal(2, drawing.Contours.Count);
        Assert.Equal(16, drawing.Contours[0][0].Curves.Count);
        Assert.Contains(drawing.Contours[0][0].Curves, part => part.End.X == 1);
        Assert.Contains(drawing.Contours[1][0].Curves, part => part.End.X == .75);
    }

    private static uint[] CaptureSketch(EditorViewModel editor)
    {
        using var report = ProjectReport.Capture(editor, Now);
        var (page, _, bounds) = Assert.Single(report.SketchAreas());
        using var image = report.RenderPage(page, 72);
        using var pdf = new MemoryStream();
        report.WritePdf(pdf);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdf.ToArray(), 0, 5));
        return Enumerable.Range((int)bounds.Top, (int)bounds.Height).SelectMany(y =>
            Enumerable.Range((int)bounds.Left, (int)bounds.Width).Select(x => (uint)image.GetPixel(x, y))).ToArray();
    }

    private static EditorDocument Cantilever(ContourSectionDefinition section, SectionAxisDesignation axis) =>
        new([new EditorSegment(ProjectTemplates.Material, section, axis) { Length = M(1) }],
            [new(SupportId, M(0), SupportType.Fixed, "A")],
            [new EditorPointForce(LoadId, M(1), Force.FromNewtons(-2000), "F1")]);

    private static ContourSectionDefinition SteppedContour()
    {
        SectionPoint[] points = [P(0, -.03125), P(.125, -.03125), P(.125, -.0625), P(.25, -.0625), P(.25, .0625),
            P(.125, .0625), P(.125, .03125), P(0, .03125)];
        var loop = new SectionContour(points.Select((point, index) => new SectionLine(point, points[(index + 1) % points.Length])));
        var holeCenter = P(.1875, 0);
        var holeStart = P(.203125, 0);
        var hole = new SectionContour([new SectionArc(holeCenter, holeStart, holeStart, ArcDirection.Clockwise)]);
        return new(new SectionGeometry(loop, [hole]));
    }

    private static SectionPoint P(double y, double z) => SectionPoint.FromMeters(y, z);
}
