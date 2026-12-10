using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;
using SpanDraft.Analysis;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Reporting;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using SpanDraft.Reporting;
using Xunit;

namespace SpanDraft.Tests;

public abstract class ProjectReportTestSupport : IDisposable
{
    private protected readonly CultureInfo originalCulture = CultureInfo.CurrentCulture, originalUi = CultureInfo.CurrentUICulture;
    private protected readonly DesktopControlEnvironment? environment;
    private protected ProjectReportTestSupport(bool controls = true)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
        if (controls)
        {
            environment = new();
            Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        }
    }
    public void Dispose() { environment?.Dispose(); CultureInfo.CurrentCulture = originalCulture; CultureInfo.CurrentUICulture = originalUi; }
    private protected static readonly DateTimeOffset Now = new(2026, 10, 23, 12, 34, 56, TimeSpan.FromHours(2));

    private protected static (MainWindowViewModel Main, Files Files) Open(ProjectState state,
        ResultPresentationOptions? presentation = null, Action? analyzed = null)
    {
        var files = new Files();
        string path = Path.GetFullPath("report-input.spandraft"); files.Data[path] = ProjectFileCodec.Serialize(state);
        var main = new MainWindowViewModel(files: files, projectIdentities: ProjectTestSupport.Identities,
            analyze: beam => { analyzed?.Invoke(); return BeamAnalysis.Analyze(beam, allowInstalledGeometry: true); }, services: TestServices.Create(settings: UserSettings.Default with
            { Profile = presentation?.Profile ?? UnitProfile.Default, SignificantDigits = presentation?.SignificantDigits ?? 3,
              Notation = presentation?.Notation ?? EngineeringNotation.Automatic }));
        ActivateLegacyReportFixture(main, state, path);
        return (main, files);
    }

    internal static void ActivateLegacyReportFixture(MainWindowViewModel main, ProjectState state, string path)
    {
        // Preserve the legacy rendering reference independently of the current project's report gate.
        var session = ProjectSession.FromTemplate(state);
        Assert.True(main.ActivatePathlessSession(session));
        session.MarkSaved(session.CurrentRevision, path);
    }

    private protected static void AssertCompleteTablesAndFinalSummary(ReportDocument report)
    {
        var ordered = report.Pages.SelectMany(p => p.Tables).SelectMany(f => f.Rows.Select(r => (f.Table, r.Row))).ToArray();
        Assert.Equal(ordered.OrderBy(r => r.Table).ThenBy(r => r.Row), ordered);
        Assert.Equal(report.Data.Tables.SelectMany((t, table) => Enumerable.Range(0, t.Rows.Count).Select(row => (table, row))),
            ordered.Distinct());
        AssertBlockFlow(report);
        for (int table = 0; table < report.Data.Tables.Count; table++)
        {
            var slices = report.Pages.SelectMany(p => p.Tables).Where(f => f.Table == table).SelectMany(f => f.Rows).ToArray();
            for (int row = 0; row < report.Data.Tables[table].Rows.Count; row++)
            {
                var parts = slices.Where(s => s.Row == row).ToArray();
                Assert.NotEmpty(parts);
                Assert.Equal(Enumerable.Range(0, parts[0].Cells.Max(c => c.Length)),
                    parts.SelectMany(p => Enumerable.Range(p.FirstLine, p.LineCount)));
            }
        }
        foreach (var page in report.Pages)
        foreach (var fragment in page.Tables)
        {
            Assert.NotEmpty(fragment.Rows);
            Assert.True(fragment.Bounds.Bottom <= (page.Blocks.Count > 0 ? page.Blocks[0].Top - 16 : ReportDocument.FooterTop - 14));
        }
    }

    private protected static void Click(Button button) => typeof(Button).GetMethod("OnClick",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, null);

    private protected static void Press(InputElement input, Key key)
    {
        var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key };
        input.RaiseEvent(args); Assert.True(args.Handled);
    }

    private protected static PointerWheelEventArgs Wheel(MainWindow window, ReportPreviewView view, Point position, KeyModifiers modifiers,
        double delta, bool layout = true)
    {
        var scroll = view.FindControl<ScrollViewer>("PageScroll")!;
        var page = view.FindControl<ReportPageControl>("PageView")!;
        var root = scroll.TranslatePoint(position, window)!.Value;
        var e = new PointerWheelEventArgs(page, new Pointer(1, PointerType.Mouse, true), window, root, 0, default, modifiers, new(0, delta));
        page.RaiseEvent(e);
        if (modifiers.HasFlag(KeyModifiers.Control)) Assert.True(e.Handled);
        if (layout) Dispatcher.UIThread.RunJobs();
        return e;
    }

    private protected static (MainWindow Window, ReportPreviewView View) ShowReportWorkspace(MainWindowViewModel main, Files files, int width = 1250, int height = 800)
    {
        var window = (TestHosts.Initialized(new DesktopApplicationHost(new DesktopStartupContext(files, new LocalSettingsStore(files, "settings"), UserSettings.Default)))).Workspaces.CreateInitial().Window;
        window.Width = width; window.Height = height;
        window.Show(); Dispatcher.UIThread.RunJobs();
        typeof(MainWindow).GetField("_model", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(window, main);
        window.DataContext = main;
        Assert.True(main.ReportAsync().GetAwaiter().GetResult());
        window.Measure(new(width, height)); window.Arrange(new Rect(0, 0, width, height)); Dispatcher.UIThread.RunJobs();
        return (window, Assert.Single(window.GetVisualDescendants().OfType<ReportPreviewView>()));
    }

    private protected sealed class PendingReportDraw(ICustomDrawOperation operation) : Control
    {
        public override void Render(DrawingContext context) => context.Custom(operation);
    }

    /// <summary>
    /// The page flow below the tables: the key figures once, then every segment once and in order, then the notes.
    /// Every block lies completely inside the body of its page and no two blocks of a page overlap.
    /// </summary>
    private protected static void AssertBlockFlow(ReportDocument report)
    {
        var blocks = report.Pages.SelectMany((page, index) => page.Blocks.Select(block => (Page: index, Block: block))).ToArray();
        Assert.Equal(ReportBlockKind.Summary, blocks[0].Block.Kind);
        Assert.Equal(ReportBlockKind.Notes, blocks[^1].Block.Kind);
        Assert.Equal(report.Pages.Count - 1, blocks[^1].Page);
        Assert.Equal(Enumerable.Range(0, report.Data.Segments.Count),
            blocks.Where(b => b.Block.Kind == ReportBlockKind.Segment).Select(b => b.Block.Index));
        Assert.Single(blocks, b => b.Block.Kind == ReportBlockKind.Summary);
        Assert.Single(blocks, b => b.Block.Kind == ReportBlockKind.Notes);
        Assert.Equal(blocks.OrderBy(b => b.Page).ThenBy(b => b.Block.Top), blocks);
        foreach (var page in report.Pages)
        {
            foreach (var block in page.Blocks)
                Assert.True(block.Top + block.Height <= ReportDocument.FooterTop - 14 + .01f);
            // Embedded notes stand beside the sketch inside the last segment block; every other block follows the one before.
            Assert.All(page.Blocks.Zip(page.Blocks.Skip(1)).Where(pair => !pair.Second.Embedded),
                pair => Assert.True(pair.First.Top + pair.First.Height < pair.Second.Top));
            foreach (var embedded in page.Blocks.Where(b => b.Embedded))
            {
                var host = page.Blocks.Last(b => b.Kind == ReportBlockKind.Segment);
                Assert.True(embedded.Top >= host.Top && embedded.Top + embedded.Height <= host.Top + host.Height + .01f);
                Assert.Equal(ReportBlockKind.Notes, embedded.Kind);
                Assert.Equal(report.Pages.Count - 1, report.Pages.ToList().IndexOf(page));
            }
            foreach (var fragment in page.Tables.Where(_ => page.Blocks.Count > 0))
                Assert.True(fragment.Bounds.Bottom < page.Blocks[0].Top);
        }
    }

    private protected static (int Page, ReportBlock Block) SegmentBlock(ReportDocument report, int segment) =>
        report.Pages.SelectMany((page, index) => page.Blocks.Select(block => (index, block)))
            .Single(b => b.block.Kind == ReportBlockKind.Segment && b.block.Index == segment);

    /// <summary>The text lines of the section name of a segment's block, drawn in its middle column.</summary>
    private protected static (string Text, SKRect Bounds)[] SectionDesignationRuns(ReportDocument report, int segment = 0)
    {
        var block = SegmentBlock(report, segment).Block;
        var (_, column, _) = report.DetailColumns(block);
        var caption = Assert.Single(report.TextRuns, r => r.Text == report.Data.Labels.Section
            && r.Bounds.Left == column.Left && r.Bounds.Top >= block.Top && r.Bounds.Bottom <= block.Top + block.Height).Bounds;
        var firstProperty = report.Data.Segments[segment].SectionProperties[0].PlainText;
        var properties = report.TextRuns.First(r => r.Bounds.Left == column.Left && r.Bounds.Top > caption.Bottom
            && r.Bounds.Top >= block.Top && firstProperty.StartsWith(r.Text.Split(' ')[0], StringComparison.Ordinal)
            && r.Bounds.Top > caption.Bottom + 12).Bounds;
        var lines = report.TextRuns.Where(r => r.Bounds.Left >= column.Left && r.Bounds.Right <= column.Right + .01f
            && r.Bounds.Top > caption.Bottom - .01f && r.Bounds.Bottom < properties.Top + .01f
            && r.Bounds.Top < properties.Top && r.Text != report.Data.Labels.Section).ToArray();
        Assert.NotEmpty(lines);
        return lines;
    }

    /// <summary>The text lines of the material name of a segment's block, drawn in its right column.</summary>
    private protected static (string Text, SKRect Bounds)[] MaterialDesignationRuns(ReportDocument report, int segment = 0)
    {
        var block = SegmentBlock(report, segment).Block;
        var (_, _, column) = report.DetailColumns(block);
        var caption = Assert.Single(report.TextRuns, r => r.Text == report.Data.Labels.Material
            && r.Bounds.Left == column.Left && r.Bounds.Top >= block.Top && r.Bounds.Bottom <= block.Top + block.Height).Bounds;
        var properties = Assert.Single(report.TextRuns, r => r.Bounds.Left == column.Left
            && r.Bounds.Top >= block.Top && r.Bounds.Top < block.Top + block.Height
            && r.Text.Contains(report.Data.Segments[segment].MaterialProperties[0].PlainText)).Bounds;
        var lines = report.TextRuns.Where(r => r.Bounds.Left >= column.Left && r.Bounds.Top > caption.Bottom - .01f
            && r.Bounds.Bottom < properties.Top && r.Bounds.Top >= block.Top).ToArray();
        Assert.NotEmpty(lines);
        Assert.All(lines, r => Assert.True(r.Bounds.Right <= column.Right + .01f, r.Text));
        return lines;
    }

    /// <summary>Every segment block keeps sketch, section values and material values in their own columns inside the block.</summary>
    private protected static void AssertInformationBlocksSeparated(ReportDocument report, int page)
    {
        AssertTableHeadersAndBounds(report, page);
        foreach (var block in report.Pages[page].Blocks.Where(b => b.Kind == ReportBlockKind.Segment))
        {
            var segment = report.Data.Segments[block.Index];
            var (sketch, section, material) = report.DetailColumns(block);
            var runs = report.TextRuns.Where(r => r.Bounds.Top >= block.Top - .01f && r.Bounds.Bottom <= block.Top + block.Height + .01f).ToArray();
            Assert.Contains(runs, r => r.Text == segment.Title && r.Bounds.Left == ReportDocument.Margin);
            Assert.True(sketch.Right < section.Left && section.Right < material.Left);
            Assert.True(material.Right <= ReportDocument.PageWidth - ReportDocument.Margin + .01f);
            // Section text stays in its column, material text in its column; neither enters the sketch.
            string sectionText = string.Join(" ", runs.Where(r => r.Bounds.Left >= section.Left - .01f && r.Bounds.Right <= section.Right + .01f).Select(r => r.Text));
            string materialText = string.Join(" ", runs.Where(r => r.Bounds.Left >= material.Left - .01f && r.Bounds.Right <= material.Right + .01f).Select(r => r.Text));
            Assert.All(segment.SectionProperties, p => Assert.Contains(p.PlainText, sectionText));
            Assert.All(segment.MaterialProperties, p => Assert.Contains(p.PlainText, materialText));
            Assert.DoesNotContain(runs, r => r.Bounds.Left < section.Left - .01f && r.Text != segment.Title
                && r.Bounds.Top > block.Top + 14);
            Assert.True(string.Concat(SectionDesignationRuns(report, block.Index).Select(r => r.Text.Replace(" ", "")))
                == segment.Section.Replace(" ", "").Replace("\n", ""));
            Assert.Equal(segment.Material.Replace(" ", ""),
                string.Concat(MaterialDesignationRuns(report, block.Index).Select(r => r.Text.Replace(" ", ""))));
        }
    }

    private protected static void AssertTableHeadersAndBounds(ReportDocument report, int page)
    {
        var fragments = report.Pages[page].Tables;
        foreach (var fragment in fragments)
        {
            Assert.NotEmpty(fragment.Rows);
            Assert.True(fragment.HeadingHeight > 0 && fragment.Bounds.Height > fragment.HeadingHeight);
            Assert.True(fragment.Bounds.Top >= report.Pages[page].BodyTop);
            Assert.True(fragment.Bounds.Bottom < (report.Pages[page].Blocks.Count > 0 ? report.Pages[page].Blocks[0].Top : ReportDocument.FooterTop));
            Assert.True(fragment.Bounds.Left >= ReportDocument.Margin);
            Assert.True(fragment.Bounds.Right <= ReportDocument.PageWidth - ReportDocument.Margin + .01f);
            var headings = report.TextRuns.Where(r => r.Bounds.Left >= fragment.Bounds.Left - .01f
                && r.Bounds.Right <= fragment.Bounds.Right + .01f && r.Bounds.Top >= fragment.Bounds.Top
                && r.Bounds.Bottom <= fragment.Bounds.Top + fragment.HeadingHeight).ToArray();
            string text = string.Concat(headings.Select(r => r.Text)).Replace(" ", "");
            foreach (string header in report.Data.Tables[fragment.Table].Headers.Select(h => h.PlainText))
                Assert.Contains(header.Replace(" ", ""), text);
            if (fragment.Rows[0].Row > 0 || fragment.Rows[0].FirstLine > 0)
                Assert.Contains(report.Data.Labels.Continuation.Replace(" ", ""), text);
        }
        Assert.All(fragments.Zip(fragments.Skip(1)), pair => Assert.False(pair.First.Bounds.IntersectsWith(pair.Second.Bounds)));
    }

    private protected static SKBitmap RenderBeam(ReportVisuals visuals)
    {
        const float scale = 96f / 72;
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(ReportDocument.LeftWidth * scale),
            (int)Math.Ceiling(visuals.Graphics.BeamHeight * scale)));
        surface.Canvas.Clear(SKColors.White); surface.Canvas.Scale(scale);
        visuals.Graphics.Draw(surface.Canvas, ReportGraphic.Beam, 0, SKRect.Create(ReportDocument.LeftWidth, visuals.Graphics.BeamHeight));
        var bitmap = new SKBitmap(surface.Canvas.DeviceClipBounds.Width, surface.Canvas.DeviceClipBounds.Height);
        Assert.True(surface.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0));
        return bitmap;
    }

    private protected static int CountPixels(SKBitmap bitmap, Rect area, Func<int, int, bool> include)
    {
        int count = 0;
        for (int y = Math.Max(0, (int)area.Top); y < Math.Min(bitmap.Height, (int)Math.Ceiling(area.Bottom)); y++)
            for (int x = Math.Max(0, (int)area.Left); x < Math.Min(bitmap.Width, (int)Math.Ceiling(area.Right)); x++)
                if (include(x, y)) count++;
        return count;
    }

    private protected static void AssertTextContained(ReportDocument report)
    {
        Assert.All(report.TextRuns, run =>
        {
            Assert.True(run.Bounds.Left >= ReportDocument.Margin - .1f, run.Text);
            Assert.True(run.Bounds.Right <= ReportDocument.PageWidth - ReportDocument.Margin + .1f, run.Text);
            Assert.True(run.Bounds.Top >= ReportDocument.Margin - .1f, run.Text);
            Assert.True(run.Bounds.Bottom < ReportDocument.PageHeight - ReportDocument.Margin + 1, run.Text);
        });
        Assert.All(report.TextRuns.Where(r => r.Bounds.Top < ReportDocument.FooterTop), run =>
            Assert.True(run.Bounds.Bottom < ReportDocument.FooterTop, run.Text));
    }
    private protected static string RepositoryRoot([System.Runtime.CompilerServices.CallerFilePath] string source = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "../.."));
    private protected sealed class Files : IProjectFileStore
    {
        internal readonly Dictionary<string, byte[]> Data = []; internal readonly List<string> Writes = [];
        internal bool FailWrites;
        public Task<byte[]?> ReadAsync(string path) => Task.FromResult(Data.GetValueOrDefault(path));
        public Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
        { if (FailWrites) throw new IOException("Injected write failure"); Writes.Add(path); Data[path] = bytes; return Task.CompletedTask; }
        public Task DeleteAsync(string path) { Data.Remove(path); return Task.CompletedTask; }
    }
}
