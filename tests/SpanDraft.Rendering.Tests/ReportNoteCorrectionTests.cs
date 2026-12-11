using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SkiaSharp;
using SpanDraft.Desktop.Reporting;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Reporting;
using Xunit;

namespace SpanDraft.Tests;

#pragma warning disable xUnit1031
[Collection("Avalonia")]
public sealed class ReportNoteCorrectionTests : ProjectReportTestSupport
{
    [Fact]
    public void MissingAndUnsuitableFontsProduceMarkersWithoutChangingStoredNotes()
    {
        var (main, _) = Open(ReportTestProjects.Create());
        using var baseline = ProjectReport.Capture(main.Editor!, Now);
        string note = "Plain [U+E000]\ttext\n\nCombining e\u0301; missing \uE000 \U0010FFFF; control \u0001";
        var table = new ReportTable("Inputs", ["Name"], [new[] { "A" }], RowNotes: [note]);
        foreach (bool unsuitable in new[] { false, true })
        {
            SKTypeface? Resolve(int _) => unsuitable ? SKTypeface.FromStream(
                typeof(ReportDocument).Assembly.GetManifestResourceStream("SpanDraft.Reporting.Fonts.IBMPlexSans-Regular.ttf")!) : null;
            using var report = new ReportDocument(baseline.Data with { Tables = [table] }, new(80, 60, (_, _, _, _) => { }), Resolve);
            Assert.Equal(note, report.Data.Tables[0].RowNotes![0]);
            Assert.True(report.HasNoteCharacterSubstitutions);
            var lines = report.Pages.SelectMany(p => p.Tables).First().Layout.NoteLines[0];
            string display = string.Join("\n", lines);
            Assert.Contains("[U+E000]", display); Assert.Contains("[U+10FFFF]", display); Assert.Contains("[U+0001]", display);
            Assert.Contains("Plain [U+E000]    text\n\n", display);
            Assert.Contains("e\u0301", display);
            using var page = report.RenderPage(0, 96);
            Assert.Contains(report.TextRuns, run => run.Text.Contains("[U+10FFFF]", StringComparison.Ordinal));
            using var pdf = new MemoryStream(); report.WritePdf(pdf); Assert.True(pdf.Length > 0);
        }
        Assert.Throws<InvalidOperationException>(() => new ReportTextLayout("\U0010FFFF", 8.5f));
    }

    [Fact]
    public void LiteralMarkerAndInvisibleFormattingDoNotCauseSubstitution()
    {
        using var fonts = new ReportNoteFonts(_ => null);
        string text = "[U+E000] e\u0301 x\u200Dy\uFE0F";
        string prepared = fonts.Prepare(text, out bool replaced);
        Assert.False(replaced); Assert.Equal(text, prepared);
        using var layout = new ReportTextLayout(prepared, 7.5f, allowFallback: true, noteFonts: fonts);
        Assert.True(layout.Width > 0);
        Assert.Equal(text, string.Concat(layout.Runs.Select(run => run.Text)));
    }

    [Fact]
    public void ValidSystemFallbackDoesNotRaiseSubstitutionNotice()
    {
        using var candidate = SKFontManager.Default.MatchCharacter(0x754C);
        Assert.NotNull(candidate);
        using var font = new SKFont(candidate, 7.5f);
        Assert.True(font.ContainsGlyphs("界"));
        using var fonts = new ReportNoteFonts(_ => SKFontManager.Default.MatchCharacter(0x754C));
        string prepared = fonts.Prepare("Unicode 界", out bool replaced);
        Assert.Equal("Unicode 界", prepared); Assert.False(replaced);
        using var layout = new ReportTextLayout(prepared, 7.5f, allowFallback: true, noteFonts: fonts);
        Assert.Contains(layout.Runs, run => run.Text.Contains('界') && run.Font.Typeface.FamilyName != "IBM Plex Sans");
    }

    [Theory]
    [InlineData("WW \u0301XWW", "WW \u0301X", "WW \u0301X", "WW")]
    [InlineData("WW \u0301X", "WW", "WW", " \u0301X")]
    [InlineData("WW    \u0301X", "WW ", "WW", " \u0301X")]
    [InlineData("WW XX", "WW X", "WW", "XX")]
    public void NoteWrappingConsumesOnlyStandaloneSpaces(string input, string fittingPrefix,
        string firstLine, string secondLine)
    {
        var (main, _) = Open(ReportTestProjects.Create());
        using var report = ProjectReport.Capture(main.Editor!, Now);
        float width = Width(fittingPrefix);
        string[] lines = report.WrapObjectNote(input, width);
        Assert.Equal(new[] { firstLine, secondLine }, lines);
        Assert.All(lines, line => Assert.True(Width(line) <= width));

        static float Width(string text)
        {
            using var layout = new ReportTextLayout(text, 7.5f, allowFallback: true);
            return layout.Width;
        }
    }

    [Fact]
    public void LongSingleParagraphUsesBoundedMeasurementWork()
    {
        var (main, _) = Open(ReportTestProjects.Create());
        using var report = ProjectReport.Capture(main.Editor!, Now);
        foreach (string unit in new[] { "W", "A practical engineering note. ", "界e\u0301" })
        {
            (long Work, string[] Lines, string Input) Measure(int length)
            {
                string input = string.Concat(Enumerable.Repeat(unit, length));
                long work = 0;
                string[] lines = report.WrapObjectNote(input, ReportDocument.RightWidth, count => work += count);
                return (work, lines, input);
            }
            var small = Measure(2000); var large = Measure(4000);
            System.Console.Error.WriteLine($"NOTE-WORK {unit}: {small.Work} -> {large.Work}");
            Assert.True(large.Work < small.Work * 2.7, $"{unit}: {small.Work} -> {large.Work}");
            Assert.Equal(large.Input.Replace(" ", ""), string.Concat(large.Lines).Replace(" ", ""));
            Assert.All(large.Lines, line =>
            {
                Assert.False(line.StartsWith("\u0301", StringComparison.Ordinal));
                using var layout = new ReportTextLayout(line, 7.5f, allowFallback: true);
                Assert.True(layout.Width <= ReportDocument.RightWidth + .01f);
            });
        }
    }

    [Fact]
    public void SwitchingFromTheLastPageClampsIndexAndKeepsManualZoom()
    {
        var state = ReportTestProjects.Create();
        string note = string.Join(" ", Enumerable.Repeat("Detailed engineering loading condition.", 900));
        state = state with { Document = state.Document.WithLoads(state.Document.Loads.Select(l => l with { Note = note })) };
        int analyses = 0; var (main, _) = Open(state, analyzed: () => analyses++);
        var revision = main.Session!.CurrentRevision;
        Assert.True(main.ReportAsync().GetAwaiter().GetResult());
        var preview = main.ReportPreview!;
        int enabledCount = preview.Report.Pages.Count;
        preview.ShowPage(enabledCount - 1);
        Assert.True(preview.TrySetZoom("125"));
        var oldPicture = preview.Picture;
        preview.IncludeObjectNotes = false;
        int disabledCount = preview.Report.Pages.Count;
        Assert.True(enabledCount > disabledCount);
        Assert.Equal(disabledCount - 1, preview.PageIndex);
        Assert.Equal($"{disabledCount} / {disabledCount}", preview.PageLabel);
        Assert.False(preview.NextCommand.CanExecute(null));
        Assert.Equal(disabledCount > 1, preview.PreviousCommand.CanExecute(null));
        Assert.NotSame(oldPicture, preview.Picture);
        Assert.Equal(1.25, preview.Zoom); Assert.False(preview.IsPageFit); Assert.False(preview.IsPageWidthFit);
        using var expected = new SKBitmap((int)ReportDocument.PageWidth + 1, (int)ReportDocument.PageHeight + 1);
        using var actual = new SKBitmap(expected.Width, expected.Height);
        using (var canvas = new SKCanvas(expected)) { canvas.Clear(SKColors.White); preview.Report.DrawPage(canvas, preview.PageIndex); }
        using (var canvas = new SKCanvas(actual)) { canvas.Clear(SKColors.White); preview.Picture!.Draw(canvas); }
        Assert.Equal(expected.Bytes, actual.Bytes);
        int index = preview.PageIndex;
        preview.IncludeObjectNotes = true;
        Assert.Equal(index, preview.PageIndex); Assert.Equal(1.25, preview.Zoom);
        Assert.Equal(index + 1 < enabledCount, preview.NextCommand.CanExecute(null));
        Assert.Same(revision, main.Session.CurrentRevision); Assert.False(main.Session.IsDirty); Assert.Equal(1, analyses);
        main.CloseReport();
    }

    [Fact]
    public void SwitchingNotesPreservesPendingRecoveryWithoutSchedulingAnotherSnapshot()
    {
        var app = new ProjectTestSupport.App(create: false);
        var state = ReportTestProjects.Create();
        state = state with { Document = state.Document.WithLoads(state.Document.Loads.Select(l => l with { Note = "Recovery note" })) };
        ActivateLegacyReportFixture(app.Main, state, Path.GetFullPath("recovery-report.spandraft"));
        app.Main.Editor!.SetAnnotationOffset(state.Document.Loads[0].Id, new(20, 10));
        var revision = app.Main.Session!.CurrentRevision;
        var pending = Assert.Single(app.Delay.Waiters);
        Assert.False(pending.Task.IsCompleted);
        Assert.True(app.Main.ReportAsync().GetAwaiter().GetResult());
        var preview = app.Main.ReportPreview!;
        preview.IncludeObjectNotes = false;
        preview.IncludeObjectNotes = true;
        Assert.Same(revision, app.Main.Session.CurrentRevision);
        Assert.Same(pending, Assert.Single(app.Delay.Waiters));
        Assert.False(pending.Task.IsCompleted);
        Assert.True(app.Main.Session.IsDirty);
        app.Main.CloseReport();
        app.Delay.ReleaseAll();
        app.Recovery.DrainAsync().GetAwaiter().GetResult();
        Assert.True(app.HasRecovery);
        app.Main.Dispose();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void PreviewShowsNonBlockingNoticeOnlyForActiveSubstitutedVariant(string language)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var state = ReportTestProjects.Create();
        string note = "Engineering note 界 and unavailable \U0010FFFF.\n\nNext paragraph.\n" +
            string.Join(" ", Enumerable.Repeat("A longer technical note continues through the report.", 100));
        state = state with { Document = state.Document.WithLoads(state.Document.Loads.Select(l => l with { Note = note })) };
        var (main, files) = Open(state);
        var (window, view) = ShowReportWorkspace(main, files, 1100, 650);
        try
        {
            var preview = main.ReportPreview!; var notice = view.FindControl<TextBlock>("NoteSubstitutionNotice")!;
            Assert.True(preview.IncludeObjectNotes, "Notes should be selected initially.");
            Assert.True(preview.HasNoteCharacterSubstitutions, "The missing scalar should cause substitution.");
            Assert.True(notice.IsVisible); Assert.Equal(Strings.ReportNoteCharacterSubstitution, notice.Text);
            Assert.True(preview.CanOutput); Assert.False(preview.HasError);
            Assert.Contains(preview.Report.Data.Tables.SelectMany(t => t.RowNotes ?? []), n => n == note);
            string directory = Path.Combine(RepositoryRoot(), "output", "pdf", "production", "note-correction"); Directory.CreateDirectory(directory);
            using (var pdf = File.Create(Path.Combine(directory, $"notes-{language}.pdf"))) preview.Report.WritePdf(pdf);
            for (int i = 0; i < preview.Report.Pages.Count; i++)
                using (var png = File.Create(Path.Combine(directory, $"notes-{language}-{i + 1}.png"))) preview.Report.WritePng(png, i);
            using (var image = new RenderTargetBitmap(new(1100, 650), new(96, 96)))
            { image.Render(window); image.Save(Path.Combine(directory, $"notice-{language}.png"), PngBitmapEncoderOptions.Default); }
            preview.IncludeObjectNotes = false; Dispatcher.UIThread.RunJobs();
            Assert.False(preview.HasNoteCharacterSubstitutions); Assert.False(notice.IsVisible); Assert.True(preview.CanOutput);
            Assert.DoesNotContain(preview.Report.Pages.SelectMany(p => p.Tables).SelectMany(f => f.Layout.NoteLines).SelectMany(x => x),
                line => line.Contains("[U+10FFFF]", StringComparison.Ordinal));
            preview.IncludeObjectNotes = true; Dispatcher.UIThread.RunJobs(); Assert.True(notice.IsVisible);
        }
        finally { window.Close(); }
    }
}
