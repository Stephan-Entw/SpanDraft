using System.Globalization;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Reporting;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting;
using SpanDraft.Reporting.Notation;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The report's page flow and its detail block per segment, for one segment as for many.</summary>
[Collection("Avalonia")]
public sealed class ReportSectionDetailTests : ProjectReportTestSupport
{
    private static readonly Func<double, Length> Mm = Length.FromMillimeters;

    private static Material Steel(string name, double re) => new(name, Pressure.FromPascals(210e9), Pressure.FromPascals(re),
        MaterialStrengthType.Re);

    /// <summary>Segments cycling through symmetric and unsymmetric sections and two materials; optionally with long names.</summary>
    private static EditorDocument Document(int count, bool longNames = false)
    {
        EditorSegment Segment(int i)
        {
            ISectionDefinition section = (i % 3) switch
            {
                0 => new ISectionGeometry(Mm(100), Mm(100), Mm(12), Mm(10), Mm(5)),
                1 => new TSectionGeometry(Mm(100), Mm(80), Mm(8), Mm(10), Mm(5)),
                _ => new RectangularHollowSectionGeometry(Mm(60), Mm(100), Mm(4), Mm(6))
            };
            string? display = longNames ? string.Join(" ", Enumerable.Repeat("Very long custom library name " + i, 12)) : null;
            return new(Steel(longNames ? string.Join(" ", Enumerable.Repeat("Alloy designation", 14)) + i : i % 2 == 0 ? "S235JR (1.0038)" : "S355J2 (1.0577)",
                i % 2 == 0 ? 235e6 : 355e6), section, SectionAxisDesignation.Y, display);
        }
        return new EditorDocument(M(count), Enumerable.Range(1, count - 1).Select(i => M(i)),
            Enumerable.Range(0, count).Select(Segment).ToArray(),
            [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A"), new(Guid.NewGuid(), M(count), SupportType.Roller, "B")],
            [new EditorPointForce(Guid.NewGuid(), M(.5), Force.FromNewtons(-2000), "F1")]);
    }

    private static ReportDocument Capture(EditorDocument document, out EditorViewModel editor, out ProjectState state)
    {
        state = new ProjectState(document, new([]));
        editor = EditorViewModel.ForSession(ProjectSession.Create(state), () => { });
        return ProjectReport.Capture(editor, Now);
    }

    private static void Export(ReportDocument report, string name)
    {
        string directory = Path.Combine(RepositoryRoot(), "output", "pdf", "production"); Directory.CreateDirectory(directory);
        using (var pdf = File.Create(Path.Combine(directory, name + ".pdf"))) report.WritePdf(pdf);
        for (int i = 0; i < report.Pages.Count; i++)
        { using var png = File.Create(Path.Combine(directory, $"{name}-{i + 1}.png")); report.WritePng(png, i); }
    }

    [Fact]
    public void UnloadedGlobalManualSectionShowsEnteredPropertiesAndNoOrientation()
    {
        var manual = new ManualSectionDefinition(Area.FromSquareMeters(.003), new ManualSectionAxis(SectionAxisDesignation.Y,
            SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        var planar = new EditorDocument([new EditorSegment(Steel("S235", 235e6), manual,
            new SegmentBending.PlanarAxis(SectionAxisDesignation.Y)) { Length = M(1) }],
            [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A")]);
        using var legacy = Capture(planar, out _, out _);
        var global = new EditorDocument(planar.Segments, planar.Supports, mechanics: BeamMechanics.GlobalBending);
        using var report = Capture(global, out _, out _);
        var segment = Assert.Single(report.Data.Segments);
        Assert.False(segment.HasOrientation);
        Assert.Equal(legacy.Data.Segments[0].SectionProperties.Select(x => x.PlainText),
            segment.SectionProperties.Skip(1).Select(x => x.PlainText));
        Assert.StartsWith("A", segment.SectionProperties[0].PlainText);
        var row = Assert.Single(report.Data.SegmentAssessments!.Rows);
        Assert.Equal(new[] { segment.Title, "0 MPa", "∞" }, row);
        for (int page = 0; page < report.Pages.Count; page++)
        {
            using var bitmap = report.RenderPage(page);
            AssertTextContained(report);
        }
    }

    [Fact]
    public void MixedReportKeepsStressWithItsOwnSafetyFactorAndMarksTheSafetyGoverningSegment()
    {
        var manual = new ManualSectionDefinition(Area.FromSquareMeters(.003), new ManualSectionAxis(SectionAxisDesignation.Y,
            SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-5)));
        var rectangle = new RectangleSectionGeometry(Mm(40), Mm(100));
        var document = new EditorDocument(
            [
                new EditorSegment(Steel("S235", 235e6), manual, SectionAxisDesignation.Y) { Length = M(1) },
                new EditorSegment(Steel("Low-strength reference material with a long laboratory designation", 10e6), rectangle,
                    new SegmentBending.InstalledGeometry(SectionInstallation.Zero), "Rectangular reference section with a long library designation") { Length = M(1) }
            ],
            [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A")],
            [new EditorPointForce(Guid.NewGuid(), M(2), Force.FromNewtons(-1000), "F1")],
            mechanics: BeamMechanics.GlobalBending);
        using var report = Capture(document, out var editor, out _);
        var assessment = report.Data.SegmentAssessments!;
        Assert.Equal(0, editor.Presentation.Result!.Engineering.MaximumStressSegmentIndex);
        Assert.Equal(1, editor.Presentation.Result!.Engineering.GoverningSegmentIndex);
        Assert.Equal(new[] { "Abschnitt 1", "200 MPa", "1,17" }, assessment.Rows[0]);
        Assert.Equal(new[] { "Abschnitt 2 (Maßgebend)", "15 MPa", "0,666" }, assessment.Rows[1]);
        Assert.Equal(new[] { false, true }, report.Data.Segments.Select(s => s.HasOrientation));
        Assert.Contains(SpanDraft.Desktop.Resources.Strings.ManualIdealization, Assert.Single(report.Data.Labels.Assumptions));
        Export(report, "dev96-global-mixed-de");
        for (int page = 0; page < report.Pages.Count; page++)
        {
            using var bitmap = report.RenderPage(page);
            AssertTextContained(report);
        }
    }

    [Fact]
    public void WrappedSectionAndMaterialPropertiesKeepValuesAndUnitsTogether()
    {
        var source = SyntheticReportData.Create();
        var segment = source.Segments[0] with
        {
            HasOrientation = true,
            SectionProperties = ["Flächenträgheitsmoment der eingebauten Profilgeometrie I = 1,23 · 10⁶ mm⁴"],
            MaterialProperties = ["Elastizitätsmodul der eingebauten Profilgeometrie E ≈ 210 GPa"]
        };
        using var report = new ReportDocument(source with { Segments = [segment] }, new(80, 60, (_, _, _, _) => { }));
        var (page, _, _) = Assert.Single(report.SketchAreas());
        using var bitmap = report.RenderPage(page);
        Assert.Contains(report.TextRuns, run => run.Text == "1,23 · 10⁶ mm⁴");
        Assert.Contains(report.TextRuns, run => run.Text == "210 GPa");
        AssertTextContained(report);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void GlobalSegmentDetailsUseOnlyTheRequiredColumnsAndPairConsecutiveManualSections(string locale)
    {
        using var culture = new UiCultureScope(locale);
        var manual = new ManualSectionDefinition(Area.FromSquareMeters(.003), new ManualSectionAxis(SectionAxisDesignation.Y,
            SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-5)));
        var material = Steel("S235", 235e6);
        EditorSegment Manual(string name) => new(Steel(name, 235e6), manual, SectionAxisDesignation.Y) { Length = M(1) };
        EditorSegment Geometric(ISectionDefinition section) => new(material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.Zero)) { Length = M(1) };
        var document = new EditorDocument(
            [
                Manual("S235"), Manual("S355 with a long laboratory material designation"),
                Geometric(new ISectionGeometry(Mm(200), Mm(120), Mm(5), Mm(12), Mm(8))),
                Manual("S235"), Geometric(new CircleSectionGeometry(Mm(50)))
            ],
            [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A")], mechanics: BeamMechanics.GlobalBending);
        using var report = Capture(document, out _, out _);
        var blocks = report.Pages.SelectMany(p => p.Blocks.Where(b => b.Kind == ReportBlockKind.Segment)).ToArray();
        Assert.Equal(Enumerable.Range(0, 5), blocks.Select(b => b.Index));
        Assert.Equal(blocks[0].Top, blocks[1].Top);
        Assert.Equal(blocks[0].Height, blocks[1].Height);
        Assert.True(blocks[1].SecondColumn);
        Assert.False(blocks[3].SecondColumn);
        Assert.Contains(report.Pages, p => p.Blocks.Contains(blocks[0]) && p.Blocks.Contains(blocks[1]));
        Assert.True(report.DetailColumns(blocks[0]).Material.Right < report.DetailColumns(blocks[1]).Section.Left);
        Assert.Equal(ReportDocument.Margin, report.DetailColumns(blocks[3]).Section.Left);
        Assert.Equal(new[] { 2, 4 }, report.SketchAreas().Select(area => area.Segment));
        var (definition, section, _) = report.DetailColumns(blocks[2]);
        var orientation = report.OrientationArea(definition);
        Assert.Equal(definition.Top, orientation.Top);
        Assert.True(definition.Right < orientation.Left && orientation.Right < section.Left);
        Assert.True(report.DetailColumns(blocks[4]).Section.Left < section.Left);
        for (int page = 0; page < report.Pages.Count; page++)
        {
            using var bitmap = report.RenderPage(page);
            AssertTextContained(report);
            var indices = report.Pages[page].Blocks.Where(b => b.Kind == ReportBlockKind.Segment).Select(b => b.Index).ToArray();
            Assert.Equal(indices.Count(i => i is 2 or 4), report.TextRuns.Count(r => r.Text == report.Data.Labels.Dimensions));
            Assert.Equal(indices.Count(i => i == 2), report.TextRuns.Count(r => r.Text == report.Data.Labels.Orientation));
        }
        Export(report, "dev96-segment-layouts-" + locale);
    }

    [Fact]
    public void ALongGlobalReportCarriesEveryAssessmentAndDetailAcrossPages()
    {
        const int count = 52;
        var section = new CircleSectionGeometry(Mm(50));
        var material = Steel("S235", 235e6);
        var document = new EditorDocument(Enumerable.Range(0, count).Select(_ => new EditorSegment(material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.Zero)) { Length = M(1) }),
            [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A")]);
        using var report = Capture(document, out _, out _);
        var lower = report.Pages.SelectMany((page, index) => page.Tables
            .Where(f => f.Table == report.Data.Tables.Count).Select(f => (Page: index, Fragment: f))).ToArray();
        Assert.True(lower.Length >= 2);
        Assert.Equal(Enumerable.Range(0, count), lower.SelectMany(pair => pair.Fragment.Rows).Select(r => r.Row));
        Assert.Equal(Enumerable.Range(0, count), report.SketchAreas().Select(sketch => sketch.Segment));
        Assert.All(report.Data.Segments, segment => Assert.False(segment.HasOrientation));
        Assert.All(report.Data.SegmentAssessments!.Rows, row => Assert.Equal(new[] { "0 MPa", "∞" }, row.Skip(1)));
        string directory = Path.Combine(RepositoryRoot(), "output", "pdf", "production");
        Directory.CreateDirectory(directory);
        for (int i = 0; i < lower.Length; i++)
        {
            using var png = File.Create(Path.Combine(directory, $"dev96-global-assessments-de-{i + 1}.png"));
            report.WritePng(png, lower[i].Page);
            AssertTextContained(report);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void RotatedSquareNeedsAnOrientationSketchButConcentricTubeDoesNot(bool square, bool contour)
    {
        IGeometricSectionDefinition section = square ? new RectangleSectionGeometry(Mm(50), Mm(50))
            : new CircularHollowSectionGeometry(Mm(50), Mm(4));
        if (contour) section = new ContourSectionDefinition(section.Geometry);
        var state = ReportTestProjects.GlobalCantilever(0, loaded: false);
        var segment = new EditorSegment(state.Document.Material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.6))) { Length = M(2) };
        using var report = Capture(new([segment], state.Document.Supports), out _, out _);
        var detail = Assert.Single(report.Data.Segments);
        Assert.Equal(square, detail.HasOrientation);
        Assert.Equal(square, Assert.Single(Assert.Single(report.Data.Tables[0].Rows)).Contains("°", StringComparison.Ordinal));
        Assert.Equal(square, detail.SectionProperties.Any(p => p.PlainText.StartsWith("Einbauwinkel", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(6)] [InlineData(12)]
    public void EverySegmentHasItsOwnDetailBlockInOrderOnItsOwnPageWithoutOverlap(int count)
    {
        using var report = Capture(Document(count), out var editor, out _);

        AssertCompleteTablesAndFinalSummary(report);
        AssertBlockFlow(report);
        Assert.Equal(count, report.Data.Segments.Count);
        Assert.Equal(count, report.SketchAreas().Count);
        // The overview and the blocks name the segments alike and describe each with its own section and material.
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(editor.Overview.Segments[i].Title, report.Data.Segments[i].Title);
            Assert.Equal(editor.Overview.Segments[i].Section, report.Data.Segments[i].Section);
            Assert.Equal(editor.Overview.Segments[i].Material, report.Data.Segments[i].Material);
        }
        for (int page = 0; page < report.Pages.Count; page++)
        {
            using var bitmap = report.RenderPage(page, 96);
            AssertTextContained(report);
            AssertInformationBlocksSeparated(report, page);
        }
        // A block is never split: it lies completely on one page, below the key figures and before the notes.
        var order = report.Pages.SelectMany((p, i) => p.Blocks.Select(b => (Page: i, b.Kind))).ToArray();
        Assert.Equal(ReportBlockKind.Summary, order[0].Kind);
        Assert.Equal(ReportBlockKind.Notes, order[^1].Kind);
        if (count >= 6) Assert.True(report.Pages.Count > 1);
        Export(report, "abschnitte-" + count);
    }

    [Fact]
    public void AnUnsymmetricSectionShowsPositiveAndNegativeModuliAndASymmetricOneASingleModulus()
    {
        using var report = Capture(Document(3), out _, out _);
        // Segment 1 is the I section, segment 2 the T section, segment 3 the hollow section.
        Assert.Equal(2, report.Data.Segments[0].SectionProperties.Count);
        Assert.Equal(3, report.Data.Segments[1].SectionProperties.Count);
        Assert.Contains(report.Data.Segments[1].SectionProperties, t => t.Runs.Any(r => r.Position == TechnicalPosition.Superscript && r.Text == "+"));
        Assert.Contains(report.Data.Segments[1].SectionProperties, t => t.Runs.Any(r => r.Position == TechnicalPosition.Superscript && r.Text == "−"));
        Assert.DoesNotContain(report.Data.Segments[0].SectionProperties, t => t.Runs.Any(r => r.Position == TechnicalPosition.Superscript));
        Assert.All(report.Data.Segments, s => Assert.Equal(2, s.MaterialProperties.Count));
        for (int page = 0; page < report.Pages.Count; page++)
        { using var bitmap = report.RenderPage(page, 96); AssertInformationBlocksSeparated(report, page); }
    }

    [Fact]
    public void LongSectionAndMaterialNamesWrapCompletelyInOverviewAndBlocks()
    {
        using var report = Capture(Document(3, longNames: true), out _, out _);

        AssertBlockFlow(report);
        var overview = report.Data.Tables[0];
        Assert.True(overview.StrongFirstLine);
        for (int i = 0; i < 3; i++)
        {
            Assert.EndsWith(report.Data.Segments[i].Material, overview.Rows[i][0]);
            Assert.Contains(report.Data.Segments[i].Section, overview.Rows[i][0]);
        }
        for (int page = 0; page < report.Pages.Count; page++)
        {
            using var bitmap = report.RenderPage(page, 96);
            AssertTextContained(report);
            AssertInformationBlocksSeparated(report, page);
            // The overview is complete: every row's text is found again, wrapped but neither shortened nor with an ellipsis.
            if (!report.Pages[page].HasGraphics) continue;
            Assert.DoesNotContain(report.TextRuns, r => r.Text.Contains('…'));
        }
        Export(report, "abschnitte-lange-namen");
    }

    [Fact]
    public void OverviewTableHasNoHeaderAndNoPositionColumnAndItsHeadingsAreStrong()
    {
        using var report = Capture(Document(2), out var editor, out _);
        var table = report.Data.Tables[0];
        Assert.Equal(SpanDraft.Desktop.Resources.Strings.SetupSegments, table.Title);
        Assert.Empty(table.Headers);
        Assert.All(table.Rows, row => Assert.Single(row));
        Assert.Equal(editor.Overview.Segments.Select(s => s.Title + "\n" + s.Description), table.Rows.Select(r => r[0]));
        using var bitmap = report.RenderPage(0, 96);
        var heading = Assert.Single(report.TextRuns, r => r.Text == editor.Overview.Segments[0].Title && r.Bounds.Left > ReportDocument.Margin + ReportDocument.LeftWidth);
        Assert.True(heading.Bounds.Top > report.Pages[0].BodyTop - 20);
    }

    [Fact]
    public void TheDiagramsStartAtTheirCompactHeightAndShareOnlyTheRoomTheRightColumnNeedsBeyondIt()
    {
        const float minimum = 60;
        var source = SyntheticReportData.Create();
        ReportTable Table(int rows) => new("Forces", ["Name"],
            Enumerable.Range(0, rows).Select(i => (IReadOnlyList<string>)new[] { "F" + i }).ToArray());
        // A short right column: the left column keeps its compact height, every diagram has exactly the minimum.
        using var compact = new ReportDocument(source with { Tables = [Table(2)] }, new(130, minimum, (_, _, _, _) => { }));
        var areas = compact.TechnicalAreas(0);
        Assert.All(areas.Skip(1), a => Assert.Equal(minimum, a.Bounds.Height, 2));
        Assert.Equal(areas[0].Bounds.Top + 130 + 4 + 3 * minimum, compact.Pages[0].UpperBottom, 2);

        // A tall right column: the extra room is shared equally and the left column ends where the right one does.
        using var tall = new ReportDocument(source with { Tables = [Table(25)] }, new(130, minimum, (_, _, _, _) => { }));
        var tallAreas = tall.TechnicalAreas(0);
        var heights = tallAreas.Skip(1).Select(a => a.Bounds.Height).ToArray();
        Assert.All(heights, h => { Assert.Equal(heights[0], h, 2); Assert.True(h > minimum); });
        Assert.Equal(tall.Pages[0].Tables.Max(f => f.Bounds.Bottom), tallAreas[^1].Bounds.Bottom, 2);
        Assert.Equal(tall.Pages[0].UpperBottom, tallAreas[^1].Bounds.Bottom, 2);
    }

    [Fact]
    public void KeyFiguresFollowTheUpperAreaOnPageOneWhenTheyFitAndMoveWithTheFollowingBlocksWhenTheyDoNot()
    {
        var source = SyntheticReportData.Create();
        ReportTable Table(int rows) => new("Forces", ["Name"],
            Enumerable.Range(0, rows).Select(i => (IReadOnlyList<string>)new[] { "F" + i }).ToArray());
        using var fits = new ReportDocument(source with { Tables = [Table(2)] }, new(130, 60, (_, _, _, _) => { }));
        Assert.True(fits.Pages[0].SummaryTop >= fits.Pages[0].UpperBottom + 16 - .01f);
        AssertBlockFlow(fits);

        // The right column fills the page: the key figures start the next page, followed by the details and the notes.
        using var full = new ReportDocument(source with { Tables = [Table(40)] }, new(130, 60, (_, _, _, _) => { }));
        Assert.Null(full.Pages[0].SummaryTop);
        AssertBlockFlow(full);
        int summaryPage = full.Pages.Select((p, i) => (p, i)).Single(p => p.p.SummaryTop.HasValue).i;
        Assert.True(summaryPage >= 1);
        Assert.Equal(ReportBlockKind.Summary, full.Pages[summaryPage].Blocks[0].Kind);
    }

    [Fact]
    public void ManyBlocksStackPageByPageAndAnImpossibleBlockFailsInsteadOfOverlapping()
    {
        var source = SyntheticReportData.Create();
        var segments = Enumerable.Range(0, 40).Select(i => source.Segments[0] with { Title = "Abschnitt " + (i + 1) }).ToArray();
        using var report = new ReportDocument(source with { Segments = segments }, new(130, 60, (_, _, _, _) => { }));
        AssertBlockFlow(report);
        Assert.True(report.Pages.Count > 3);
        // Equal blocks stack with the same count on every full continuation page.
        var counts = report.Pages.Skip(1).Take(report.Pages.Count - 2).Select(p => p.Blocks.Count).ToArray();
        Assert.All(counts.Skip(1), c => Assert.InRange(c, counts[0] - 1, counts[0] + 1));
        var huge = source.Segments[0] with { Section = string.Join(" ", Enumerable.Repeat("unbreakable words in a very long name", 400)) };
        Assert.Throws<InvalidOperationException>(() => new ReportDocument(source with { Segments = [huge] }, new(130, 60, (_, _, _, _) => { })));
    }

    [Fact]
    public void TheBeamDrawingShowsTheSegmentRowOnlyForSeveralSegmentsAndKeepsItsStationsExact()
    {
        var one = Document(1); var three = Document(3);
        using var oneReport = Capture(one, out var oneEditor, out var oneState);
        var oneVisuals = new ReportVisuals(oneState, oneEditor.Presentation, oneReport.Data);
        Assert.False(oneVisuals.SegmentRow.IsVisible);

        using var report = Capture(three, out var editor, out var state);
        var visuals = new ReportVisuals(state, editor.Presentation, report.Data);
        var row = visuals.SegmentRow;
        Assert.True(row.IsVisible);
        Assert.Equal(3, row.Spans.Count);
        // The row follows the stations of the beam drawing, which are also the ticks of the axis.
        var stations = visuals.Beam.Scene!.Frame.Layout.Stations;
        Assert.Equal(stations[0].ScreenX, row.Spans[0].StartX, 3);
        Assert.Equal(stations[^1].ScreenX, row.Spans[^1].EndX, 3);
        for (int i = 0; i < 2; i++)
            Assert.Equal(row.Spans[i].EndX, row.Spans[i + 1].StartX, 3);
        // The same labelling as the editor: heading first, shortened step by step, never wrapped.
        Assert.All(row.Spans.Where(s => s.Text?.Contains(SegmentLabels.Separator) == true), s => Assert.StartsWith("Abschnitt ", s.Text));
        // The row has its own band: the beam drawing is taller than that of one segment by the row's height.
        Assert.True(visuals.Graphics.BeamHeight > oneVisuals.Graphics.BeamHeight);
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void ASimpleOneSegmentReportStaysOnOnePageByPlacingTheNotesBesideTheSketch(string culture)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var (main, _) = Open(ReportTestProjects.Create());
        using var report = ProjectReport.Capture(main.Editor!, Now);

        var page = Assert.Single(report.Pages);
        AssertBlockFlow(report);
        var notes = Assert.Single(page.Blocks, b => b.Kind == ReportBlockKind.Notes);
        var segment = Assert.Single(page.Blocks, b => b.Kind == ReportBlockKind.Segment);
        Assert.True(notes.Embedded);
        using var bitmap = report.RenderPage(0, 96);
        AssertTextContained(report);
        AssertInformationBlocksSeparated(report, 0);

        // The notes stand right of the sketch and below the values, with their own heading, complete and not shortened.
        var (sketch, _, material) = report.DetailColumns(segment);
        var heading = Assert.Single(report.TextRuns, r => r.Text == report.Data.Labels.Notes);
        Assert.True(heading.Bounds.Left > sketch.Right);
        var lines = report.TextRuns.Where(r => r.Bounds.Top > heading.Bounds.Bottom && r.Bounds.Top < ReportDocument.FooterTop).ToArray();
        Assert.Equal(string.Concat(report.Data.Labels.Assumptions).Replace(" ", ""), string.Concat(lines.Select(r => r.Text.Replace(" ", ""))));
        Assert.All(lines, r => { Assert.True(r.Bounds.Left >= heading.Bounds.Left - .01f); Assert.True(r.Bounds.Right <= material.Right + .01f); });
        // Nothing of the section or material values lies at or below the notes heading.
        var values = report.TextRuns.Where(r => r.Bounds.Left >= heading.Bounds.Left - .01f && r.Bounds.Top > segment.Top && r.Bounds.Bottom < heading.Bounds.Top).ToArray();
        Assert.NotEmpty(values);
        Assert.True(values.Max(r => r.Bounds.Bottom) < heading.Bounds.Top);
        Assert.True(lines.Max(r => r.Bounds.Bottom) <= segment.Top + segment.Height);
        Export(report, "einseitig-" + culture);
    }

    [Fact]
    public void ReportsThatNeedSeveralPagesKeepTheNotesAsAFullWidthBlockOfTheirOwn()
    {
        // Two segments: the details alone fill more than a page, so the notes are the last block over the full width.
        using var two = Capture(Document(2), out _, out _);
        Assert.DoesNotContain(two.Pages.SelectMany(p => p.Blocks), b => b.Embedded);
        Assert.True(two.Pages.Count > 1);
        // A long name makes the value columns taller than the sketch: no free room, so the notes keep their own block.
        using var longNames = Capture(Document(1, longNames: true), out _, out _);
        Assert.DoesNotContain(longNames.Pages.SelectMany(p => p.Blocks), b => b.Embedded);
        foreach (var report in new[] { two, longNames })
        {
            AssertBlockFlow(report);
            var notes = report.Pages.SelectMany((p, i) => p.Blocks.Select(b => (Page: i, Block: b))).Single(b => b.Block.Kind == ReportBlockKind.Notes);
            using var bitmap = report.RenderPage(notes.Page, 96);
            var heading = Assert.Single(report.TextRuns, r => r.Text == report.Data.Labels.Notes);
            Assert.Equal(ReportDocument.Margin, heading.Bounds.Left, 3);
        }
    }

    [Fact]
    public void NotesThatDoNotFitBesideTheSketchMoveToThePageAfterTheSegmentInsteadOfOverlapping()
    {
        var source = SyntheticReportData.Create();
        Func<ReportData, float, ReportDocument> build = (data, beam) => new(data, new(beam, 60, (_, _, _, _) => { }));
        using var roomy = build(source with { Tables = [] }, 60);
        var host = Assert.Single(roomy.Pages[0].Blocks, b => b.Kind == ReportBlockKind.Segment);
        // A beam drawing that leaves less room below the segment block than the notes need: only the notes overflow.
        float beam = 60 + ReportDocument.FooterTop - 14 - (host.Top + host.Height) - 20;
        using var fits = build(source with { Tables = [] }, beam);
        // The notes still fit beside the sketch: a one-page report with the notes embedded.
        Assert.Single(fits.Pages);
        Assert.Contains(fits.Pages[0].Blocks, b => b.Embedded);
        string longNote = string.Join(" ", Enumerable.Repeat("An additional calculation assumption that is long.", 12));
        using var tooLong = build(source with { Tables = [], Labels = source.Labels with { Assumptions = [source.Labels.Assumptions[0], longNote] } }, beam);
        AssertBlockFlow(tooLong);
        Assert.DoesNotContain(tooLong.Pages.SelectMany(p => p.Blocks), b => b.Embedded);
        using var bitmap = tooLong.RenderPage(tooLong.Pages.Count - 1, 96);
        AssertTextContained(tooLong);
    }
}
