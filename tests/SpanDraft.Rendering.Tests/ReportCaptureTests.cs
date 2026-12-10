using System.Globalization;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Reporting;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting;
using Xunit;

// Control rendering must stay on the owning Avalonia dispatcher thread.
#pragma warning disable xUnit1031
namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class ReportCaptureTests : ProjectReportTestSupport
{

    [Fact]
    public void GlobalSummaryUsesTheResultantWitnessWhenItDiffersFromTheVerticalExtremum()
    {
        using var culture = new UiCultureScope("en-US");
        var seed = ReportTestProjects.Create();
        var section = new RectangleSectionGeometry(Length.FromMillimeters(25), Length.FromMillimeters(100));
        EditorSegment Segment(double length, double angle) => new(seed.Document.Material, section,
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(angle))) { Length = Length.FromMeters(length) };
        var document = new EditorDocument([Segment(.7, .7), Segment(1.3, -.35)], seed.Document.Supports, seed.Document.Loads);
        var options = new ResultPresentationOptions(UnitProfile.StructuralEngineering, significantDigits: 5);
        var (main, _) = Open(seed with { Document = document }, options);
        var editor = main.Editor!;
        using var report = ProjectReport.Capture(editor, Now);
        var engineering = editor.Presentation.Result!.Engineering;
        var resultant = engineering.Resultants!.Displacement;
        Assert.True(Math.Abs(resultant.Position.Meters - engineering.CriticalTransverseDisplacement.Position.Meters) > .001,
            $"Resultant x={resultant.Position.Meters}; vertical x={engineering.CriticalTransverseDisplacement.Position.Meters}");
        Assert.Contains(QuantityFormatter.FormatResultNumber(resultant.Position.Meters, QuantityKind.BeamLength, options),
            report.Data.Indicators[0].Position);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GlobalReportExplainsASafetyOnlyBound(bool saturated)
    {
        var seed = ReportTestProjects.GlobalCantilever(0);
        var material = new SpanDraft.Core.Materials.Material("Safety bound fixture", seed.Document.Material.YoungsModulus,
            Pressure.FromPascals(saturated ? double.MaxValue : Math.ScaleB(1, -1022)), SpanDraft.Core.Materials.MaterialStrengthType.Re);
        var document = seed.Document with { Material = material };
        if (saturated)
        {
            // Only the second segment saturates. The first keeps the global safety factor representable.
            var source = seed.Document.Segments[0];
            var half = Length.FromMeters(1);
            document = new(
                [
                    source with { Length = half },
                    new EditorSegment(material, source.Section, source.Bending) { Length = half }
                ],
                seed.Document.Supports,
                [new EditorPointForce(Guid.NewGuid(), seed.Document.Length, Force.FromNewtons(-1e-8), "F1")]);
        }
        var (main, _) = Open(seed with { Document = document });
        using var report = ProjectReport.Capture(main.Editor!, Now);
        double factor = main.Editor!.Presentation.Result!.Engineering.SegmentAssessments[^1].SafetyFactor;
        if (saturated) Assert.Equal(double.MaxValue, factor);
        else Assert.True(double.IsSubnormal(factor));
        var row = report.Data.SegmentAssessments!.Rows[^1];
        if (!saturated) Assert.Equal("30 MPa", row[1]);
        Assert.DoesNotContain("≤", row[1]);
        Assert.StartsWith("≥ ", row[2]);
        var notes = Assert.Single(report.Data.Labels.Assumptions);
        Assert.Contains(Strings.ReportSafetyBound, notes);
        Assert.DoesNotContain(Strings.ReportStressBound, notes);
    }

    [Theory]
    [InlineData("de-DE", 0)]
    [InlineData("en-US", 0.6)]
    public void GlobalCantileverReportsResultantMaximaAndSignedReactionComponents(string locale, double angle)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(locale);
        var (main, _) = Open(ReportTestProjects.GlobalCantilever(angle));
        using var report = ProjectReport.Capture(main.Editor!, Now);
        const double iStrong = .04 * .1 * .1 * .1 / 12;
        const double iWeak = .1 * .04 * .04 * .04 / 12;
        // The global tip force projects onto the two principal directions of a rotated rectangular cantilever.
        double deflection = 1000 * 8 / (3 * 210e9)
            * Math.Sqrt(Math.Pow(Math.Cos(angle) / iStrong, 2) + Math.Pow(Math.Sin(angle) / iWeak, 2));
        string displayedDeflection = (angle == 0 ? 3.81 : 13.8).ToString(CultureInfo.CurrentCulture) + " mm";
        Assert.Equal(displayedDeflection, report.Data.Indicators[0].Value);
        Assert.InRange(main.Editor!.Presentation.Result!.Engineering.Resultants!.Displacement.Value.Meters, deflection - 1e-8, deflection + 1e-8);
        Assert.Equal(2, report.Data.Indicators.Count);
        Assert.Equal("2\u202f000 N·m", report.Data.Indicators[1].Value);
        var force = Assert.Single(report.Data.Tables.Single(t => t.Title == Strings.ReactionForces).Rows);
        Assert.Equal(new[] { "A", "0", "0", "1\u202f000" }, force);
        var moment = Assert.Single(report.Data.Tables.Single(t => t.Title == Strings.ReactionMoments).Rows);
        Assert.Equal(new[] { "A", "2\u202f000", "0" }, moment);
        Assert.Single(report.Data.SegmentAssessments!.Rows);
    }

    [Theory]
    [InlineData("de-DE", "en-US")] [InlineData("en-US", "de-DE")]
    public void MaterialNotesAreNotPartOfTheReport(string ui, string numbers)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(ui); CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(numbers);
        var clean = ReportTestProjects.Create();
        clean = clean with { Document = clean.Document with { Material = MaterialNoteTestSupport.WithNote(clean.Document.Material, null) } };
        var note = new SpanDraft.Core.Materials.MaterialNote("Reference value for a test specimen.\nSecond line.",
            [new("de", "Referenzwert für einen Probekörper.\nZweite Zeile.")]);
        var noted = clean with { Document = clean.Document with { Material = MaterialNoteTestSupport.WithNote(clean.Document.Material, note) } };
        var (main, _) = Open(noted);
        using var report = ProjectReport.Capture(main.Editor!, Now);
        var (cleanMain, _) = Open(clean);
        using var cleanReport = ProjectReport.Capture(cleanMain.Editor!, Now);

        // Note text is never rendered, while material name and properties stay intact.
        Assert.Equal(cleanReport.Data.Segments[0].Material, report.Data.Segments[0].Material);
        Assert.Equal(cleanReport.Data.Segments[0].MaterialProperties.Select(p => p.PlainText), report.Data.Segments[0].MaterialProperties.Select(p => p.PlainText));
        var visible = MaterialNoteDisplay.Resolve(note, CultureInfo.CurrentUICulture)!.Split('\n');
        for (int page = 0; page < report.Pages.Count; page++)
        {
            using var bitmap = report.RenderPage(page);
            Assert.DoesNotContain(report.TextRuns, r => r.Text.Contains(Strings.MaterialNote + ":", StringComparison.Ordinal)
                || visible.Any(line => r.Text.Contains(line, StringComparison.Ordinal)));
            if (page == 0)
                Assert.All(report.Data.Segments[0].MaterialProperties, p => Assert.Contains(report.TextRuns, r => r.Text.Contains(p.PlainText, StringComparison.Ordinal)));
            AssertTextContained(report);
        }

        // Without the note no space is reserved: the composition equals the note-free project.
        Assert.Equal(cleanReport.Pages.Count, report.Pages.Count);
        Assert.Equal(cleanReport.Pages.Select(p => p.SummaryTop), report.Pages.Select(p => p.SummaryTop));
        Assert.Equal(cleanReport.Pages.SelectMany(p => p.Tables.Select(t => t.Bounds)),
            report.Pages.SelectMany(p => p.Tables.Select(t => t.Bounds)));
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void MaterialMetadataUpdatesUseTheCurrentSnapshotWithoutReanalysis(string culture)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var initial = ReportTestProjects.Create();
        var originalMaterial = LibraryTestSupport.WithMetadata(initial.Document.Material, initial.Document.Material.Category, "1.0038", []);
        initial = initial with { Document = initial.Document with { Material = originalMaterial } };
        int analyses = 0;
        var (main, files) = Open(initial, analyzed: () => analyses++);
        var editor = main.Editor!;
        var analysis = editor.Presentation;
        using var original = ProjectReport.Capture(editor, Now);
        Assert.Equal("S235JR (1.0038)", original.Data.Segments[0].Material);
        var updated = new SpanDraft.Core.Materials.Material("Project steel", originalMaterial.YoungsModulus,
            originalMaterial.YieldStrength, originalMaterial.StrengthType!.Value, originalMaterial.Density,
            originalMaterial.PoissonRatio, originalMaterial.Category, "9.8765", ["Standard B", "Standard A"]);
        editor.ApplySetup(editor.Document.Section, editor.Document.BendingAxis, updated);
        AssertCurrent("Project steel (9.8765) · Standard B · Standard A");
        Assert.True(editor.Undo()); AssertCurrent("S235JR (1.0038)");
        Assert.True(editor.Redo()); AssertCurrent("Project steel (9.8765) · Standard B · Standard A");
        Assert.Equal("S235JR (1.0038)", original.Data.Segments[0].Material);
        Assert.Equal(1, analyses); Assert.Empty(files.Writes);

        void AssertCurrent(string expected)
        {
            using var report = ProjectReport.Capture(editor, Now);
            Assert.Equal(expected, report.Data.Segments[0].Material);
            Assert.Equal(expected, editor.Overview.Material);
            Assert.Same(analysis, editor.Presentation);
            Assert.Equal(original.Data.Indicators.Select(i => (i.Label.PlainText, i.Value, i.Position)),
                report.Data.Indicators.Select(i => (i.Label.PlainText, i.Value, i.Position)));
            using var bitmap = report.RenderPage(SegmentBlock(report, 0).Page, 96);
            Assert.Equal(expected.Replace(" ", ""), string.Concat(MaterialDesignationRuns(report).Select(r => r.Text.Replace(" ", ""))));
            AssertTextContained(report);
        }
    }

    [Theory]
    [InlineData("de-DE", false)] [InlineData("en-US", false)]
    [InlineData("de-DE", true)] [InlineData("en-US", true)]
    public void ReportAndUiSharePrecisionNotationAndSemanticMaterialUnits(string culture, bool engineering)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var state = ReportTestProjects.Create();
        var original = state.Document.Loads[0];
        state = state with { Document = state.Document.WithLoads([
            new EditorPointForce(original.Id, Length.FromMeters(.8123456789), Force.FromNewtons(-12345.6789), original.Name)]) };
        var options = new ResultPresentationOptions(UnitProfile.UnitedStates, 5,
            engineering ? EngineeringNotation.Automatic : EngineeringNotation.Off);
        var (main, _) = Open(state, options);
        var editor = main.Editor!;
        var bytes = ProjectFileCodec.Serialize(editor.Session.CurrentRevision.State);
        using var report = ProjectReport.Capture(editor, Now);
        var material = state.Document.Material;
        // Material values and load positions are given: the same precision and notation apply, marked when rounded.
        Assert.Contains(report.Data.Segments[0].MaterialProperties, p => p.PlainText.EndsWith(
            QuantityFormatter.FormatInput(material.YoungsModulus.Pascals, options.Profile[QuantityKind.YoungsModulus], options), StringComparison.Ordinal));
        Assert.Contains(report.Data.Segments[0].MaterialProperties, p => p.PlainText.EndsWith(
            QuantityFormatter.FormatInput(material.YieldStrength.Pascals, options.Profile[QuantityKind.MaterialStrength], options), StringComparison.Ordinal));
        Assert.DoesNotContain(report.Data.Segments[0].MaterialProperties, p => p.PlainText.Contains("= ≈", StringComparison.Ordinal));
        var forces = report.Data.Tables.Single(t => t.Title == Strings.Forces);
        Assert.Equal(editor.Overview.Forces[0].Value, forces.Rows[0][1]);
        Assert.Equal(editor.Overview.Forces[0].Position, forces.Rows[0][2]);
        Assert.Equal(QuantityFormatter.FormatInputNumber(.8123456789,
            options.Profile[QuantityKind.BeamLength], options), forces.Rows[0][2]);
        Assert.Equal(editor.Overview.Reactions.Select(r => r.Ry), report.Data.Tables.Single(t => t.Title == Strings.Reactions).Rows.Select(r => r[2]));
        Assert.Equal(editor.Presentation.Displacement, report.Data.Indicators[0].Value);
        Assert.Equal(editor.Presentation.Moment, report.Data.Indicators[1].Value);
        for (int i = 0; i < report.Pages.Count; i++) { using var bitmap = report.RenderPage(i); AssertTextContained(report); }
        using var pdf = new MemoryStream(); report.WritePdf(pdf); Assert.True(pdf.Length > 0);
        Assert.Equal(bytes, ProjectFileCodec.Serialize(editor.Session.CurrentRevision.State));
    }

    private const string TheoryDe = "Berechnung nach Euler-Bernoulli, linear-elastisch und für kleine Verformungen. Werkstoff und Querschnitt sind über die Balkenlänge konstant; Schubverformungen werden vernachlässigt. ";
    private const string TheoryEn = "Calculation based on Euler-Bernoulli theory, assuming linear-elastic behavior and small deformations. Material and cross-section are constant along the beam length; shear deformations are neglected. ";

    [Theory]
    [InlineData("de-DE", 3, TheoryDe + "Zahlenwerte werden mit Rundung 3 dargestellt.")]
    [InlineData("en-US", 3, TheoryEn + "Numerical values are displayed with rounding level 3.")]
    [InlineData("de-DE", 5, TheoryDe + "Zahlenwerte werden mit Rundung 5 dargestellt.")]
    [InlineData("de-DE", 1, TheoryDe + "Zahlenwerte werden mit Rundung 1 dargestellt.")]
    [InlineData("en-US", 1, TheoryEn + "Numerical values are displayed with rounding level 1.")]
    public void ReportStatesTheRoundingInTheCalculationModelParagraph(string culture, int digits, string expected)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var (main, _) = Open(ReportTestProjects.Create(), new(UnitProfile.Default, digits));
        using var report = ProjectReport.Capture(main.Editor!, Now);
        // One paragraph: the rounding sentence is appended to the theory text, not a second note.
        Assert.Equal(new[] { expected }, report.Data.Labels.Assumptions);
        var notesBlock = report.Pages.SelectMany((p, i) => p.Blocks.Select(b => (Page: i, Block: b))).Single(b => b.Block.Kind == ReportBlockKind.Notes);
        using (var notesBitmap = report.RenderPage(notesBlock.Page, 96))
        {
            var page = report.TextRuns.Where(r => r.Bounds.Top < ReportDocument.FooterTop).ToArray();
            float notes = page.Single(r => r.Text == Strings.ReportNotes).Bounds.Bottom;
            var paragraph = page.Where(r => r.Bounds.Top > notes).OrderBy(r => r.Bounds.Top).ToArray();
            Assert.Equal(expected, string.Join(" ", paragraph.Select(r => r.Text)));
        }
        // Nothing but the governing results is drawn inside the key-figure block.
        var summaryBlock = report.Pages.SelectMany((p, i) => p.Blocks.Select(b => (Page: i, Block: b))).Single(b => b.Block.Kind == ReportBlockKind.Summary);
        using var bitmap = report.RenderPage(summaryBlock.Page, 96);
        var summaryPageRuns = report.TextRuns.Where(r => r.Bounds.Top < ReportDocument.FooterTop).ToArray();
        float summary = summaryPageRuns.Single(r => r.Text == Strings.ReportSummary).Bounds.Bottom;
        Assert.All(summaryPageRuns.Where(r => r.Bounds.Top > summary && r.Bounds.Bottom < summaryBlock.Block.Top + summaryBlock.Block.Height),
            r => Assert.Contains(report.Data.Indicators, i => i.Value == r.Text || i.Label.PlainText.Contains(r.Text, StringComparison.Ordinal)
                || i.Position == r.Text));
        Assert.DoesNotContain(report.TextRuns, r => r.Text.Contains("≈ kennzeichnet", StringComparison.Ordinal) || r.Text.Contains("≈ marks", StringComparison.Ordinal));
        AssertTextContained(report);
    }

    [Fact]
    public void ReportKeepsAllWholeUnitDigitsOfAGivenLoadPosition()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
        var state = ReportTestProjects.Create();
        var original = state.Document.Loads[0];
        state = state with { Document = state.Document.WithLoads([
            new EditorPointForce(original.Id, Length.FromMillimeters(1234), Force.FromNewtons(-1000), original.Name)]) };
        var (main, _) = Open(state);
        using var report = ProjectReport.Capture(main.Editor!, Now);
        var force = report.Data.Tables.Single(t => t.Title == Strings.Forces).Rows[0];
        Assert.Equal("1\u202f234", force[2]);
        Assert.Equal("−1\u202f000 N", force[1]);
        for (int i = 0; i < report.Pages.Count; i++) { using var bitmap = report.RenderPage(i); AssertTextContained(report); }
    }

    [Theory]
    [InlineData("de-DE", 123456789012345d, "123\u202f456\u202f789\u202f012\u202f345")]
    [InlineData("en-US", 123456789012345d, "123\u202f456\u202f789\u202f012\u202f345")]
    [InlineData("en-US", -123456789012345d, "−123\u202f456\u202f789\u202f012\u202f345")]
    public void PdfWrappingPreservesWholeGroupedNumbersInsideNarrowTableCells(string culture, double value, string expected)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var (main, _) = Open(ReportTestProjects.Create());
        using var captured = ProjectReport.Capture(main.Editor!, Now);
        string number = QuantityFormatter.FormatResultNumber(value, QuantityKind.PoissonRatio,
            significantDigits: 5, notation: EngineeringNotation.Off);
        var table = new ReportTable("Grouped numbers", ["Name", "Value"],
            [new[] { "Group", number }], CellWrap: [ReportCellWrap.Text, ReportCellWrap.Quantity]);
        using var report = new ReportDocument(captured.Data with { Tables = [table] }, new(80, 60, (_, _, _, _) => { }));
        using var bitmap = report.RenderPage(0);
        var run = Assert.Single(report.TextRuns, r => r.Text == expected);
        var fragment = Assert.Single(report.Pages[0].Tables);
        Assert.True(run.Bounds.Left >= fragment.Bounds.Left + fragment.Layout.Columns[1].Left - .01f);
        Assert.True(run.Bounds.Right <= fragment.Bounds.Right + .1f);
        using var pdf = new MemoryStream(); report.WritePdf(pdf); Assert.True(pdf.Length > 0);
    }

    [Theory]
    [InlineData("de-DE", "de-DE", 0, false)]
    [InlineData("en-US", "en-US", 1, false)]
    [InlineData("en-US", "de-DE", 2, true)]
    [InlineData("de-DE", "en-US", 3, true)]
    public void CapturesExistingResultsUnitsCultureAndConfirmedStateWithoutAnalysisOrMutation(string ui, string culture, int units, bool detailed)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(ui); CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        var profile = units switch
        {
            0 => UnitProfile.MechanicalEngineering, 1 => UnitProfile.StructuralEngineering,
            2 => UnitProfile.UnitedStates, _ => UnitProfile.MechanicalEngineering.WithUnit(QuantityKind.BeamLength, UnitCatalog.Meter)
        };
        int analyses = 0;
        var (main, files) = Open(ReportTestProjects.Create(), new(profile, detailed ? 5 : 3), () => analyses++);
        var session = main.Session!; var revision = session.CurrentRevision; var original = files.Data[session.FilePath!].ToArray();
        var editor = main.Editor!;
        editor.PreviewAnnotationOffset(editor.Document.Loads[0].Id, new(99, 88));
        using var report = ProjectReport.Capture(editor, Now);
        Assert.Equal(1, analyses);
        Assert.Equal(editor.Presentation.Displacement, report.Data.Indicators[0].Value);
        Assert.Equal(editor.Presentation.Moment, report.Data.Indicators[1].Value);
        Assert.Equal(editor.Presentation.Stress, report.Data.Indicators[2].Value);
        Assert.Equal(editor.Presentation.SafetyFactor, report.Data.Indicators[3].Value);
        Assert.Equal(Now, report.Data.CreatedAt);
        Assert.Equal(Now.ToLocalTime().ToString("d", CultureInfo.CurrentCulture), report.Data.Date);
        Assert.Contains(profile[QuantityKind.BeamLength].Symbol, report.Data.Tables.Single(t => t.Title == Strings.Supports).Headers[2].PlainText);
        Assert.Contains(profile[QuantityKind.TransverseForce].Symbol, report.Data.Tables.Single(t => t.Title == Strings.Reactions).Headers[2].PlainText);
        using var before = new MemoryStream(); report.WritePng(before, 0);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture == "de-DE" ? "en-US" : "de-DE");
        Assert.True(main.SetResultPresentation(UnitProfile.UnitedStates, 5));
        using var after = new MemoryStream(); report.WritePng(after, 0);
        Assert.Equal(before.ToArray(), after.ToArray());
        using var backgroundPdf = new MemoryStream();
        Task.Run(() => report.WritePdf(backgroundPdf), TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        Assert.True(backgroundPdf.Length > 0);
        Assert.Same(revision, session.CurrentRevision); Assert.False(session.IsDirty); Assert.False(session.CanUndo);
        Assert.False(session.CanRedo); Assert.Empty(files.Writes); Assert.Equal(original, files.Data[session.FilePath!]); Assert.Equal(1, analyses);
    }

    [Fact]
    public void StandardProjectRetainsBalancedReactionsAndEngineeringReferenceValues()
    {
        var (main, _) = Open(ReportTestProjects.Create());
        using var report = ProjectReport.Capture(main.Editor!, Now);
        var result = main.Editor!.Presentation.Result!;
        SolverTestSupport.ForceClose(1000, result.Solution.Nodes[0].ReactionY);
        SolverTestSupport.ForceClose(800, result.Solution.Nodes[^1].ReactionY);
        SolverTestSupport.Close(710, result.Engineering.BendingMomentMagnitude.NewtonMeters, 1e-7);
        Assert.Equal(new[] { "0,785 mm", "710 N·m", "22,8 MPa", "10,3" }, report.Data.Indicators.Select(i => i.Value));
    }

    [Theory]
    [InlineData("de-DE", 0)] [InlineData("en-US", 0)]
    [InlineData("de-DE", 1)] [InlineData("en-US", 1)]
    [InlineData("de-DE", 2)] [InlineData("en-US", 2)]
    [InlineData("de-DE", 3)] [InlineData("en-US", 3)]
    [InlineData("de-DE", 4)] [InlineData("en-US", 4)]
    public void CaptureOmitsEmptyLoadGroupsAndPreservesGroupOrder(string culture, int group)
    {
        using var scope = new UiCultureScope(culture);
        var state = ReportTestProjects.Create(true);
        var document = state.Document;
        document = document.WithLoads(group == 4 ? document.Loads : document.Loads.Where(l =>
            group == 1 && l.Kind == PointLoadKind.Force || group == 2 && l.Kind == PointLoadKind.Moment).Take(1));
        document = document.WithDistributedLoads(group is 3 or 4 ? document.DistributedLoads.Take(1) : []);
        state = state with { Document = document, Presentation = state.Presentation.RetainEntities(document) };
        var (main, _) = Open(state);
        using var report = ProjectReport.Capture(main.Editor!, Now);
        var expected = new List<string> { Strings.SetupSegments, Strings.Supports };
        if (group is 1 or 4) expected.Add(Strings.Forces);
        if (group is 2 or 4) expected.Add(Strings.Moments);
        if (group is 3 or 4) expected.Add(Strings.DistributedLoads);
        expected.Add(Strings.Reactions);
        Assert.Equal(expected, report.Data.Tables.Select(t => t.Title));
        Assert.All(report.Data.Tables, t => Assert.NotEmpty(t.Rows));
        Assert.Equal(culture == "de-DE" ? "Kr\u00e4fte" : "Forces", Strings.Forces);
        Assert.Equal(culture == "de-DE" ? "Momente" : "Moments", Strings.Moments);
        Assert.Equal(culture == "de-DE" ? "Streckenlasten" : "Distributed loads", Strings.DistributedLoads);
    }

    [Theory]
    [InlineData(null, "T-Profil 100 × 80 × 8 × 10 mm")]
    [InlineData("Mein T-Profil", "Mein T-Profil")]
    public void CapturedSectionNameMatchesOverviewWithoutAxisSuffix(string? displayName, string expected)
    {
        var state = ReportTestProjects.Create(); var mm = Length.FromMillimeters;
        state = state with { Document = state.Document.WithSection(
            new TSectionGeometry(mm(100), mm(80), mm(8), mm(10), mm(0)), SectionAxisDesignation.Y, displayName) };
        var (main, _) = Open(state);
        var editor = main.Editor!;
        Assert.Equal(displayName, editor.Document.SectionDisplayName);

        using var report = ProjectReport.Capture(editor, Now);

        Assert.Equal(expected, report.Data.Segments[0].Section);
        Assert.Equal(editor.Overview.Section, report.Data.Segments[0].Section);
        Assert.Equal(displayName, editor.Document.SectionDisplayName);
    }

    [Fact]
    public void AllSectionFormsAndAxesUseAuthoritativeProperties()
    {
        var fixture = ReportTestProjects.Create(); var mm = Length.FromMillimeters;
        ISectionDefinition[] sections = [new RectangleSectionGeometry(mm(60), mm(100)),
            new RectangularHollowSectionGeometry(mm(60), mm(100), mm(4), mm(6)), new CircleSectionGeometry(mm(50)),
            new CircularHollowSectionGeometry(mm(60), mm(4)), new ISectionGeometry(mm(100), mm(60), mm(4), mm(6), mm(3)),
            new USectionGeometry(mm(100), mm(60), mm(4), mm(6), mm(3)), new TSectionGeometry(mm(100), mm(60), mm(4), mm(6), mm(3)),
            new AngleSectionGeometry(mm(60), mm(100), mm(6), mm(3)),
            new ManualSectionDefinition(Area.FromSquareMeters(.001), new(SectionAxisDesignation.U, SecondMomentOfArea.FromMetersToTheFourth(1e-6), SectionModulus.FromCubicMeters(2e-5)))];
        foreach (var section in sections)
        foreach (var axis in section.Axes)
        {
            var state = fixture with { Document = fixture.Document.WithSection(section, axis.AxisDesignation) };
            var (main, _) = Open(state); using var report = ProjectReport.Capture(main.Editor!, Now);
            Assert.Equal(main.Editor!.Overview.Section, report.Data.Segments[0].Section);
            Assert.DoesNotMatch(@" · [yzuv]-[yzuv]$", report.Data.Segments[0].Section);
            Assert.Contains(report.Data.Segments[0].SectionProperties, p => p.PlainText.StartsWith("I" + axis.AxisDesignation.ToString().ToLowerInvariant() + " = "));
            bool sameDisplay = SectionDisplay.Property(section, axis.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus,
                main.Editor!.ResultPresentation) ==
                SectionDisplay.Property(section, axis.NegativeSectionModulus.CubicMeters, QuantityKind.SectionModulus,
                main.Editor.ResultPresentation);
            Assert.Equal(sameDisplay ? 2 : 3, report.Data.Segments[0].SectionProperties.Count);
            using var bitmap = report.RenderPage(0, 96); AssertTextContained(report);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATranslationalAndARotationalSpringAtOneStationReportOneCommonReactionRow(bool global)
    {
        // The two springs are supports of their own and are listed as such; the solver reports one reaction for the
        // station, so the report shows it once under both names, never once per support.
        var state = ReportTestProjects.Create();
        var supports = state.Document.Supports;
        var middle = Length.FromMeters(1);
        state = state with { Document = state.Document.WithSupports([
            supports[0],
            new(Guid.NewGuid(), middle, SupportType.Spring, "C", new(TranslationalStiffness.FromNewtonsPerMeter(5e5), null)),
            new(Guid.NewGuid(), middle, SupportType.Spring, "D", new(null, RotationalStiffness.FromNewtonMetersPerRadian(2e4))),
            supports[1]]) };
        if (global) state = ProjectFileCodec.MigrateToCurrent(state);
        var editor = EditorViewModel.ForSession(ProjectSession.Create(state), () => { });
        using var report = ProjectReport.Capture(editor, Now);
        var solution = editor.Presentation.Result!.Solution;
        var node = solution.Nodes.Single(n => n.Position == middle);
        Assert.Equal(4, report.Data.Tables.Single(t => t.Title == Strings.Supports).Rows.Count);
        var reactions = report.Data.Tables.Single(t => t.Title == (global ? Strings.ReactionForces : Strings.Reactions)).Rows;
        Assert.Equal(new[] { supports[0].Name, "C + D", supports[1].Name }, reactions.Select(r => r[0]));
        string Number(double value, QuantityKind kind) => QuantityFormatter.FormatResultNumber(value, kind, editor.ResultPresentation);
        var axial = Number(node.ReactionX!.Value.Newtons, QuantityKind.AxialForce);
        if (global)
        {
            Assert.Equal(new[] { axial, Number(node.ReactionForceY!.Value.Newtons, QuantityKind.TransverseForce),
                Number(node.ReactionForceZ!.Value.Newtons, QuantityKind.TransverseForce) }, reactions[1].Skip(1));
            var moments = report.Data.Tables.Single(t => t.Title == Strings.ReactionMoments).Rows;
            Assert.Equal(new[] { "C + D", Number(node.ReactionMomentY!.Value.NewtonMeters, QuantityKind.Moment),
                Number(node.ReactionMomentZ!.Value.NewtonMeters, QuantityKind.Moment) }, moments[1]);
            Assert.Contains(Strings.ReportGlobalSpringTheory, Assert.Single(report.Data.Labels.Assumptions));
        }
        else
        {
            Assert.Equal(new[] { axial, Number(node.ReactionY!.Value.Newtons, QuantityKind.TransverseForce),
                Number(node.ReactionMoment!.Value.NewtonMeters, QuantityKind.Moment) }, reactions[1].Skip(1));
            // Summing the reported rows reproduces the applied load; nothing is counted twice.
            double applied = state.Document.Loads.Sum(l => l.Value) + state.Document.DistributedLoads.Sum(q =>
                q.StartIntensity.NewtonsPerMeter * (q.EndPosition.Meters - q.StartPosition.Meters));
            Assert.Equal(-applied, solution.Nodes.Sum(n => n.ReactionY?.Newtons ?? 0), 6);
            Assert.Equal(editor.Overview.Reactions.Select(r => r.Ry), reactions.Select(r => r[2]));
            using var bitmap = report.RenderPage(0, 96); AssertTextContained(report);
            using var pdf = new MemoryStream(); report.WritePdf(pdf); Assert.True(pdf.Length > 0);
        }
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void LegacyAndUnloadedProjectsNeedNoMetadataOrInventedResults(string culture)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var state = ReportTestProjects.Create(); state = state with { Info = null, Document = state.Document.WithLoads([]).WithDistributedLoads([]) };
        state = state with { Presentation = state.Presentation.RetainEntities(state.Document) };
        var (main, _) = Open(state); using var report = ProjectReport.Capture(main.Editor!, Now);
        Assert.Empty(report.Data.Metadata); Assert.Empty(report.Data.Author);
        Assert.Contains("∞", report.Data.Indicators[3].Value);
        Assert.Equal(new[] { Strings.SetupSegments, Strings.Supports, Strings.Reactions }, report.Data.Tables.Select(t => t.Title));
        using var bitmap = report.RenderPage(0, 96); AssertTextContained(report);
        Assert.DoesNotContain(report.TextRuns, r => r.Text == report.Data.Labels.Author);
        string[] labels = [report.Data.Labels.Project, report.Data.Labels.Reference];
        var columns = labels.Select(label => Assert.Single(report.TextRuns, r => r.Text == label).Bounds).ToArray();
        Assert.All(columns, bounds => Assert.Equal(columns[0].Top, bounds.Top));
        Assert.All(columns, bounds => Assert.True(bounds.Bottom < report.Pages[0].BodyTop - 12));
        Assert.All(columns, column => Assert.Single(report.TextRuns, r => r.Text == "-"
            && r.Bounds.Left == column.Left && r.Bounds.Top > column.Bottom
            && r.Bounds.Bottom < report.Pages[0].BodyTop - 12));
    }

    [Theory]
    [InlineData(80)] [InlineData(150)]
    public void RealProjectWithManyLoadsCanProduceMoreThanTwoPages(int count)
    {
        var state = ReportTestProjects.Create(true);
        var loads = Enumerable.Range(0, count).Select(i => new EditorPointForce(Guid.NewGuid(),
            Length.FromMeters(.05 + i * 6.9 / (count - 1)), Force.FromNewtons(-100), "F" + (i + 1)));
        state = state with { Document = state.Document.WithLoads(loads), Presentation = new() };
        var (main, _) = Open(state); using var report = ProjectReport.Capture(main.Editor!, Now);
        Assert.True(report.Pages.Count > 2);
        int forceTable = report.Data.Tables.ToList().FindIndex(t => t.Title == Strings.Forces);
        Assert.Equal(count, report.Data.Tables[forceTable].Rows.Count);
        Assert.Equal(count, report.Pages.SelectMany(p => p.Tables).Where(t => t.Table == forceTable).Sum(t => t.Rows.Count));
        string directory = Path.Combine(RepositoryRoot(), "output", "pdf", "production"); Directory.CreateDirectory(directory);
        using (var pdf = File.Create(Path.Combine(directory, $"viele-lasten-{count}.pdf"))) report.WritePdf(pdf);
        for (int i = 0; i < report.Pages.Count; i++)
        {
            using var png = File.Create(Path.Combine(directory, $"viele-lasten-{count}-{i + 1}.png")); report.WritePng(png, i);
            AssertTextContained(report);
        }
    }
}
