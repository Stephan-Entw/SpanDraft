using SpanDraft.Desktop.Reporting;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting;
using Avalonia;
using Avalonia.Controls;
using System.Globalization;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.State;
using Xunit;

namespace SpanDraft.Tests;

#pragma warning disable xUnit1031
[Collection("Avalonia")]
public sealed class ReportObjectNotesTests : ProjectReportTestSupport
{
    [Fact]
    public void MultiSegmentNotesStayWithInputsAndSelfWeightRemainsUnnoted()
    {
        static Length M(double value) => Length.FromMeters(value);
        var steel = new Material("Steel", Pressure.FromPascals(210e9), Pressure.FromMegapascals(235), MaterialStrengthType.Re,
            MassDensity.FromKilogramsPerCubicMeter(7850));
        var section = new RectangleSectionGeometry(M(.1), M(.2));
        var document = new EditorDocument(M(3), [M(1), M(2)],
            Enumerable.Range(0, 3).Select(_ => new EditorSegment(steel, section, SectionAxisDesignation.Y)),
            [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A") { Note = "Fest eingespanntes Auflager." },
             new(Guid.NewGuid(), M(1.5), SupportType.Spring, "C", new(TranslationalStiffness.FromNewtonsPerMeter(5e5), null)) { Note = "Feder mit nachgiebiger Aufnahme." },
             new(Guid.NewGuid(), M(3), SupportType.Roller, "B")],
            [new EditorPointForce(Guid.NewGuid(), M(1), Force.FromNewtons(-2000), "F1") { Note = "Nutzlast von Block A einschließlich Aufnahmevorrichtung." },
             new EditorPointMoment(Guid.NewGuid(), M(1), Moment.FromNewtonMeters(200), "M1") { Note = "Momentennotiz." }],
            distributedLoads: [new(Guid.NewGuid(), M(0), M(1), ForcePerLength.FromNewtonsPerMeter(-200), "q1") { Note = "Erste Streckenlast." },
                new(Guid.NewGuid(), M(1), M(3), ForcePerLength.FromNewtonsPerMeter(-300), "q2") { Note = "Zweite Streckenlast." }],
            selfWeight: new(Guid.NewGuid(), true),
            momentReleases: [new(Guid.NewGuid(), M(2), "H1") { Note = "Gelenknotiz." }]);
        var (main, _) = Open(new ProjectState(document, new()));
        var source = ProjectReport.CaptureSource(main.Editor!, Now);
        using var enabled = source.CreateReport(true);
        using var disabled = source.CreateReport(false);
        Assert.Equal(new[] { "Fest eingespanntes Auflager.", "Feder mit nachgiebiger Aufnahme.", null },
            enabled.Data.Tables.Single(t => t.Title == Strings.Supports).RowNotes);
        Assert.Equal("Momentennotiz.", Assert.Single(enabled.Data.Tables.Single(t => t.Title == Strings.Moments).RowNotes!));
        Assert.Equal("Gelenknotiz.", Assert.Single(enabled.Data.Tables.Single(t => t.Title == Strings.MomentReleases).RowNotes!));
        var distributed = enabled.Data.Tables.Single(t => t.Title == Strings.DistributedLoads);
        Assert.Equal(3, distributed.Rows.Count(row => EditorSelfWeight.IsSelfWeightName(row[0])));
        foreach (var (row, index) in distributed.Rows.Select((row, i) => (row, i)))
            Assert.Equal(row[0] switch { "q1" => "Erste Streckenlast.", "q2" => "Zweite Streckenlast.", _ => null }, distributed.RowNotes![index]);
        string directory = Path.Combine(RepositoryRoot(), "output", "pdf", "production", "object-notes");
        Directory.CreateDirectory(directory);
        foreach (var (report, name) in new[] { (enabled, "enabled"), (disabled, "disabled") })
        {
            using (var pdf = File.Create(Path.Combine(directory, name + ".pdf"))) report.WritePdf(pdf);
            for (int i = 0; i < report.Pages.Count; i++)
                using (var png = File.Create(Path.Combine(directory, $"{name}-{i + 1}.png"))) report.WritePng(png, i);
        }
        var longDocument = document.WithLoads(document.Loads.Select(l => l is EditorPointForce
            ? l with { Note = string.Join("\n", Enumerable.Range(1, 100).Select(i => $"Fortsetzung {i:D3}: technische Erläuterung zur Last.")) } : l));
        var (longMain, _) = Open(new ProjectState(longDocument, new()));
        using var longReport = ProjectReport.Capture(longMain.Editor!, Now);
        using (var pdf = File.Create(Path.Combine(directory, "continuation.pdf"))) longReport.WritePdf(pdf);
        for (int i = 0; i < longReport.Pages.Count; i++)
            using (var png = File.Create(Path.Combine(directory, $"continuation-{i + 1}.png"))) longReport.WritePng(png, i);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void NotesOptionFitsMinimumToolbarWidth(string language)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var state = ReportTestProjects.Create();
        state = state with { Document = state.Document.WithLoads(state.Document.Loads.Select(l => l with { Note = "note" })) };
        var (main, files) = Open(state);
        var (window, view) = ShowReportWorkspace(main, files, 1100, 650);
        try
        {
            var bar = view.FindControl<Border>("ReportToolbar")!;
            var controls = new[] { "SavePdfButton", "PrintButton", "IncludeObjectNotes", "PreviousButton", "PageValue", "NextButton",
                "ZoomOutButton", "ZoomValue", "ZoomInButton", "PageFitButton", "PageWidthButton", "CloseButton" }
                .Select(name => view.FindControl<Control>(name)!).ToArray();
            var bounds = controls.Select(c => new Rect(c.TranslatePoint(default, bar)!.Value, c.Bounds.Size)).ToArray();
            Assert.All(bounds, rect => Assert.True(new Rect(bar.Bounds.Size).Contains(rect), rect.ToString()));
            for (int i = 1; i < bounds.Length; i++) Assert.True(bounds[i - 1].Right <= bounds[i].Left, controls[i].Name);
            string directory = Path.Combine(RepositoryRoot(), "output", "pdf", "production", "object-notes");
            Directory.CreateDirectory(directory);
            using var image = new Avalonia.Media.Imaging.RenderTargetBitmap(new((int)bar.Bounds.Width, (int)bar.Bounds.Height), new(96, 96));
            image.Render(bar);
            image.Save(Path.Combine(directory, $"toolbar-{language}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void PreviewSwitchesFrozenVariantAndExportUsesActiveReport()
    {
        var state = ReportTestProjects.Create();
        state = state with { Document = state.Document.WithLoads(state.Document.Loads.Select(l => l with { Note = "unique preview note" })) };
        int analyses = 0;
        var (main, files) = Open(state, analyzed: () => analyses++);
        var revision = main.Session!.CurrentRevision;
        Assert.True(main.ReportAsync().GetAwaiter().GetResult());
        var preview = main.ReportPreview!;
        Assert.True(preview.HasObjectNotes); Assert.True(preview.IncludeObjectNotes);
        var oldReport = preview.Report; var oldPicture = preview.Picture;
        preview.ZoomInCommand.Execute(null); double zoom = preview.Zoom;
        preview.IncludeObjectNotes = false;
        Assert.False(preview.IncludeObjectNotes); Assert.NotSame(oldReport, preview.Report); Assert.NotSame(oldPicture, preview.Picture);
        Assert.Equal(zoom, preview.Zoom); Assert.False(preview.IsPageFit);
        Assert.All(preview.Report.Data.Tables, table => Assert.Null(table.RowNotes));
        using var expected = new MemoryStream(); preview.Report.WritePdf(expected);
        string path = Path.GetFullPath("notes-disabled.pdf");
        preview.SavePdfAsync(path).GetAwaiter().GetResult();
        Assert.Equal(expected.ToArray(), files.Data[path]);
        var pending = new TaskCompletionSource();
        var output = preview.OutputAsync(() => pending.Task);
        Assert.False(preview.CanChangeObjectNotes);
        preview.IncludeObjectNotes = true; Assert.False(preview.IncludeObjectNotes);
        pending.SetResult(); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); output.GetAwaiter().GetResult();
        preview.IncludeObjectNotes = true;
        Assert.True(preview.IncludeObjectNotes);
        Assert.Contains(preview.Report.Data.Tables, t => t.RowNotes?.Contains("unique preview note") == true);
        Assert.Same(revision, main.Session.CurrentRevision); Assert.False(main.Session.IsDirty); Assert.False(main.CanUndo); Assert.Equal(1, analyses);
        main.CloseReport();
        preview.IncludeObjectNotes = false; Assert.True(preview.IncludeObjectNotes);
    }

    [Fact]
    public void FailedVariantConstructionPreservesUsablePreview()
    {
        var (main, files) = Open(ReportTestProjects.Create());
        var report = ProjectReport.Capture(main.Editor!, Now);
        using var preview = new ReportPreviewViewModel(report, _ => throw new InvalidOperationException("candidate failed"), true,
            null, files, () => { });
        var picture = preview.Picture;
        preview.IncludeObjectNotes = false;
        Assert.True(preview.IncludeObjectNotes); Assert.Same(report, preview.Report); Assert.Same(picture, preview.Picture);
        Assert.Contains("candidate failed", preview.Error); Assert.True(preview.CanOutput);
    }

    [Fact]
    public void FailedCandidateRecordingPreservesUsablePreview()
    {
        var (main, files) = Open(ReportTestProjects.Create());
        var report = ProjectReport.Capture(main.Editor!, Now);
        using var preview = new ReportPreviewViewModel(report,
            _ => new ReportDocument(report.Data, new(80, 60, (_, _, _, _) => throw new InvalidOperationException("recording failed"))),
            true, null, files, () => { });
        var picture = preview.Picture;
        preview.IncludeObjectNotes = false;
        Assert.True(preview.IncludeObjectNotes); Assert.Same(report, preview.Report); Assert.Same(picture, preview.Picture);
        Assert.Contains("recording failed", preview.Error); Assert.True(preview.CanOutput);
    }

    [Fact]
    public void CaptureAssociatesNotesWithTheirRowsAndFreezesBothVariants()
    {
        var state = ReportTestProjects.Create(true);
        var document = state.Document;
        document = document.WithSupports(document.Supports.Select((s, i) => s with { Note = i == 0 ? "support note" : null }));
        document = document.WithLoads(document.Loads.Select((l, i) => l with
        {
            Name = $"Renamed{i + 1}", Note = $"load note {i}",
            Position = i == 1 ? document.Loads[0].Position : l.Position
        }).Reverse());
        document = document.WithDistributedLoads(document.DistributedLoads.Select((l, i) => l with { Note = $"distributed note {i}" }));
        var (main, _) = Open(state with { Document = document });
        var source = ProjectReport.CaptureSource(main.Editor!, Now);
        Assert.True(source.HasObjectNotes);
        using var enabled = source.CreateReport(true);
        using var disabled = source.CreateReport(false);
        var support = enabled.Data.Tables.Single(t => t.Title == Strings.Supports);
        Assert.Equal("support note", support.RowNotes![0]);
        Assert.Null(support.RowNotes[1]);
        var forces = enabled.Data.Tables.Single(t => t.Title == Strings.Forces);
        Assert.Equal(document.Loads.Where(l => l.Kind == PointLoadKind.Force).Select(l => l.Name), forces.Rows.Select(row => row[0]));
        Assert.Equal(document.Loads.Where(l => l.Kind == SpanDraft.Desktop.State.PointLoadKind.Force).Select(l => l.Note), forces.RowNotes);
        var moment = enabled.Data.Tables.Single(t => t.Title == Strings.Moments);
        Assert.Equal(document.Loads.Single(l => l.Kind == SpanDraft.Desktop.State.PointLoadKind.Moment).Note, Assert.Single(moment.RowNotes!));
        var distributed = enabled.Data.Tables.Single(t => t.Title == Strings.DistributedLoads);
        Assert.Equal(document.DistributedLoads.Select(l => l.Note), distributed.RowNotes);
        Assert.All(enabled.Data.Tables.Where(t => t.Title != Strings.Supports && t.Title != Strings.Forces && t.Title != Strings.Moments && t.Title != Strings.DistributedLoads), t => Assert.Null(t.RowNotes));
        Assert.All(disabled.Data.Tables, t => Assert.Null(t.RowNotes));
        Assert.Equal(enabled.Data.CreatedAt, disabled.Data.CreatedAt);
        for (int i = 0; i < enabled.Data.Tables.Count; i++)
            Assert.Equal(enabled.Data.Tables[i].Rows.SelectMany(r => r), disabled.Data.Tables[i].Rows.SelectMany(r => r));
    }

    [Fact]
    public void NotesDoNotChangeColumnGeometryAndLongNotesContinueWithoutLoss()
    {
        var (main, _) = Open(ReportTestProjects.Create());
        using var original = ProjectReport.Capture(main.Editor!, Now);
        var rows = new[] { (IReadOnlyList<string>)new[] { "A", "spring\nsecond line", "42" }, new[] { "B", "fixed", "84" } };
        var note = string.Join("\n", Enumerable.Range(0, 130).Select(i => $"note-line-{i:D3} " + new string('W', 48)));
        var table = new ReportTable("Notes test", ["Name", "Type", "x"], rows, LeftAlignedColumn: 1, RowNotes: [note, null]);
        var data = original.Data with { Tables = [table] };
        using var report = new ReportDocument(data, new(80, 60, (_, _, _, _) => { }));
        using var plain = new ReportDocument(data with { Tables = [table with { RowNotes = null }] }, new(80, 60, (_, _, _, _) => { }));
        var fragments = report.Pages.SelectMany(p => p.Tables).ToArray();
        var layout = fragments[0].Layout;
        var plainLayout = plain.Pages.SelectMany(p => p.Tables).First().Layout;
        Assert.Equal(plainLayout.Columns.Select(c => (c.Left, c.Width, c.ValueSize)),
            layout.Columns.Select(c => (c.Left, c.Width, c.ValueSize)));
        Assert.Equal(2, layout.OrdinaryLineCounts[0]);
        Assert.True(layout.NoteLines[0].Length > 130);
        var slices = fragments.SelectMany(f => f.Rows).Where(r => r.Row == 0).ToArray();
        Assert.Equal(Enumerable.Range(0, layout.RowLineCounts[0]), slices.SelectMany(s => Enumerable.Range(s.FirstLine, s.LineCount)));
        Assert.True(slices.Length > 2);
        Assert.True(slices[0].LineCount >= 3);
        Assert.Equal(note.Replace("\n", "").Replace(" ", ""), string.Concat(layout.NoteLines[0]).Replace(" ", ""));
        foreach (var line in layout.NoteLines[0])
        {
            using var measurement = new ReportTextLayout(line, 7.5f, allowFallback: true);
            Assert.True(measurement.Width <= ReportDocument.RightWidth + .01f);
        }
        foreach (var (page, index) in report.Pages.Select((p, i) => (p, i)))
        {
            using var image = report.RenderPage(index);
            foreach (var fragment in page.Tables)
            {
                Assert.True(fragment.Bounds.Bottom <= ReportDocument.FooterTop - 14 + .01f);
                var expected = fragment.Rows.Where(s => s.Row == 0)
                    .SelectMany(s => Enumerable.Range(s.FirstLine, s.LineCount))
                    .Where(i => i >= layout.OrdinaryLineCounts[0])
                    .Select(i => layout.NoteLines[0][i - layout.OrdinaryLineCounts[0]]);
                foreach (var group in expected.GroupBy(text => text))
                {
                    var runs = report.TextRuns.Where(r => r.Text == group.Key
                        && Math.Abs(r.Bounds.Left - fragment.Bounds.Left) < .01f
                        && r.Bounds.Top >= fragment.Bounds.Top && r.Bounds.Bottom <= fragment.Bounds.Bottom + 3).ToArray();
                    Assert.Equal(group.Count(), runs.Length);
                    Assert.All(runs, run => Assert.True(run.Bounds.Right <= fragment.Bounds.Right + .1f));
                }
            }
        }
    }

    [Fact]
    public void RowNotesMustMatchAndAreCopied()
    {
        var (main, _) = Open(ReportTestProjects.Create());
        using var original = ProjectReport.Capture(main.Editor!, Now);
        var table = original.Data.Tables.First();
        var notes = Enumerable.Repeat<string?>("before", table.Rows.Count).ToArray();
        using var report = new ReportDocument(original.Data with { Tables = [table with { RowNotes = notes }] }, new(80, 60, (_, _, _, _) => { }));
        notes[0] = "after";
        Assert.Equal("before", report.Data.Tables[0].RowNotes![0]);
        Assert.Throws<ArgumentException>(() => new ReportDocument(original.Data with { Tables = [table with { RowNotes = [] }] }, new(80, 60, (_, _, _, _) => { })));
    }

    [Fact]
    public void NotesPreserveBlankParagraphsAndWrapUnicodeAtGraphemeBoundaries()
    {
        var (main, _) = Open(ReportTestProjects.Create());
        using var original = ProjectReport.Capture(main.Editor!, Now);
        string unicode = string.Concat(Enumerable.Repeat("界e\u0301", 100));
        var table = new ReportTable("Unicode", ["Name"], [new[] { "A" }], RowNotes: ["First paragraph\n\n" + unicode]);
        using var report = new ReportDocument(original.Data with { Tables = [table] }, new(80, 60, (_, _, _, _) => { }));
        var lines = report.Pages.SelectMany(p => p.Tables).First().Layout.NoteLines[0];
        Assert.Equal("First paragraph", lines[0]); Assert.Equal("", lines[1]);
        Assert.Equal(unicode, string.Concat(lines.Skip(2)));
        Assert.All(lines.Skip(2), line =>
        {
            Assert.False(line.StartsWith("\u0301", StringComparison.Ordinal));
            using var measurement = new ReportTextLayout(line, 7.5f, allowFallback: true);
            Assert.True(measurement.Width <= ReportDocument.RightWidth + .01f);
        });
        using var bitmap = report.RenderPage(0, 96);
        Assert.All(lines.Skip(2), line => Assert.Contains(report.TextRuns, run => run.Text == line));
        using var pdf = new MemoryStream(); report.WritePdf(pdf);
        Assert.True(pdf.Length > 0);
    }

    [Fact]
    public void DisabledNotesMatchTheEquivalentNoteFreeReport()
    {
        var plainState = ReportTestProjects.Create(true);
        var notedState = plainState with { Document = plainState.Document.WithLoads(
            plainState.Document.Loads.Select(l => l with { Note = "a note that is disabled" })) };
        var (plainMain, _) = Open(plainState);
        var (notedMain, _) = Open(notedState);
        using var plain = ProjectReport.Capture(plainMain.Editor!, Now);
        using var disabled = ProjectReport.CaptureSource(notedMain.Editor!, Now).CreateReport(false);
        Assert.Equal(plain.Pages.Count, disabled.Pages.Count);
        for (int i = 0; i < plain.Pages.Count; i++)
        {
            static object[] Fragments(ReportPage page) => page.Tables.Select(f => (object)(f.Table, f.Bounds, f.HeadingHeight,
                string.Join(";", f.Rows.Select(r => $"{r.Row}:{r.FirstLine}:{r.LineCount}")))).ToArray();
            Assert.Equal(Fragments(plain.Pages[i]), Fragments(disabled.Pages[i]));
            using var a = plain.RenderPage(i, 96);
            using var b = disabled.RenderPage(i, 96);
            Assert.Equal(plain.TextRuns, disabled.TextRuns);
        }
    }
}
