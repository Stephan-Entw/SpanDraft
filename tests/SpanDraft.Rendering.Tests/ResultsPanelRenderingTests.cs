using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class ResultsPanelRenderingTests
{
    [Theory]
    [InlineData("de-DE", 282)]
    [InlineData("en-US", 340)]
    public void IndicatorsAndGroupsFollowCurrentResults(string language, int width)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        static Length M(double value) => Length.FromMeters(value);
        EditorSegment Segment(bool weak) => new(new Material("Steel", Pressure.FromPascals(210e9),
            Pressure.FromPascals(weak ? 50e6 : 355e6), MaterialStrengthType.Re),
            new RectangleSectionGeometry(M(.1), M(.2)),
            new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.6))) { Length = M(1) };
        EditorSegment[] Chain(int weak) => Enumerable.Range(0, 5).Select(i => Segment(i == weak)).ToArray();
        var document = new EditorDocument(Chain(2), [new(Guid.NewGuid(), default, SupportType.Fixed, "A")],
            [new EditorPointForce(Guid.NewGuid(), M(5), Force.FromNewtons(-1000), "F")]);
        EditorViewModel Create(EditorDocument model) => new(model, () => { },
            beam => BeamAnalysis.Analyze(beam, allowInstalledGeometry: true));
        var editor = Create(document);
        var view = new ResultsPanelView { DataContext = editor, Width = width };
        var window = new Window { Content = view, Width = width, Height = 680 };
        window.Show();
        var group = view.FindControl<ModelGroup>("AdditionalSegmentsGroup")!;
        var indicators = view.FindControl<StackPanel>("IndicatorsSection")!;
        var scroll = view.FindControl<ScrollViewer>("ResultsScroll")!;
        var header = view.FindControl<Grid>("ResultsPanelHeader")!;
        var footer = view.FindControl<Button>("ReportButton")!;
        var governing = view.FindControl<Grid>("GoverningSegmentRow")!;
        var number = view.FindControl<TechnicalTextBlock>("DisplacementNumber")!;
        var unit = view.FindControl<TextBlock>("DisplacementUnit")!;

        void Render()
        {
            window.UpdateLayout();
            using var image = new RenderTargetBitmap(new PixelSize(width, (int)view.Bounds.Height));
            image.Render(view);
            var analysis = ((EditorViewModel)view.DataContext!).Presentation;
            if (!analysis.IsSuccess) return;
            Assert.Equal(analysis.Displacement, number.Text + " " + unit.Text);
            Assert.Single(number.TextLayout.TextLines);
            Assert.True(number.TranslatePoint(default, view)!.Value.X >= 0);
            Assert.True(unit.TranslatePoint(new Point(unit.Bounds.Width, 0), view)!.Value.X <= width);
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width);
        }

        Render();
        var title = Assert.Single(indicators.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == Strings.Indicators);
        Assert.False(title.Focusable);
        Assert.Empty(title.GetVisualAncestors().OfType<Button>());
        Assert.True(group.IsCollapsed);
        Assert.Equal(Strings.AdditionalSegments, group.Title);
        var reactions = view.FindControl<ModelGroup>("ReactionForcesGroup")!;
        Assert.False(reactions.IsCollapsed);
        Assert.True(indicators.Bounds.Bottom <= group.Bounds.Top && group.Bounds.Bottom <= reactions.Bounds.Top);
        Assert.Equal(Strings.ReactionForces, Assert.Single(reactions.GetVisualDescendants().OfType<Button>(),
            b => b.Name == "PART_Header").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        var moments = view.FindControl<ModelGroup>("ReactionMomentsGroup")!;
        Assert.False(moments.IsCollapsed);
        Assert.Equal(Strings.ReactionMoments, Assert.Single(moments.GetVisualDescendants().OfType<Button>(),
            b => b.Name == "PART_Header").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Equal(reactions.Bounds.Left, moments.Bounds.Left);
        Assert.Equal(reactions.Bounds.Width, moments.Bounds.Width);
        Assert.Equal(group.Bounds.Left, reactions.Bounds.Left);
        Assert.True(reactions.Bounds.Bottom <= moments.Bounds.Top);

        group.IsCollapsed = false;
        Render();
        var top = header.TranslatePoint(default, view);
        var bottom = footer.TranslatePoint(default, view);
        scroll.ScrollToEnd();
        Render();
        Assert.True(scroll.Offset.Y > 0);
        Assert.Equal(top, header.TranslatePoint(default, view));
        Assert.Equal(bottom, footer.TranslatePoint(default, view));
        scroll.ScrollToHome();

        void CheckPrimary(int index)
        {
            Render();
            Assert.False(group.IsCollapsed);
            var primary = editor.Overview.SegmentAssessments[index];
            Assert.Equal(primary.Heading, ((TextBlock)governing.Children[1]).Text);
            Assert.Equal(new[] { editor.Presentation.Moment, primary.Stress, primary.SafetyFactor },
                indicators.GetVisualDescendants().OfType<TechnicalTextBlock>().Where(t => t != number).Select(t => t.Text));
            Assert.Equal(editor.Overview.AdditionalAssessments.Select(a => a.Heading),
                group.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("subheading")).Select(t => t.Text));
        }

        Assert.True(editor.ApplySetup(Chain(3), null));
        editor.ApplyResultPresentation(new ResultPresentationOptions(UnitProfile.UnitedStates, 5));
        CheckPrimary(3);
        Assert.True(editor.Undo());
        CheckPrimary(2);
        Assert.True(editor.Redo());
        CheckPrimary(3);

        view.DataContext = Create(document.WithLoads([]));
        Render();
        Assert.False(governing.IsVisible);
        Assert.Equal(Strings.SetupSegments, group.Title);
        Assert.Equal(5, view.FindControl<ItemsControl>("SegmentAssessmentList")!.ItemCount);
        Assert.Contains(indicators.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "∞");

        view.DataContext = Create(document.WithSupports([]));
        Render();
        Assert.False(indicators.IsVisible || group.IsVisible || reactions.IsVisible);
        view.DataContext = Create(new EditorDocument([Segment(false)], document.Supports,
            [new EditorPointForce(Guid.NewGuid(), M(1), Force.FromNewtons(-.000123456), "F")]));
        Render();
        Assert.True(indicators.IsVisible);
        Assert.False(group.IsVisible || governing.IsVisible);
        Assert.True(SpanDraft.Reporting.Notation.TechnicalText.HasExponents(number.Text!));

        // The unloaded tail has only a certified stress limit.
        var bounded = Create(document.WithLoads([new EditorPointForce(Guid.NewGuid(), M(3), Force.FromNewtons(-1000), "F")]));
        view.DataContext = bounded;
        Render();
        Assert.True(group.IsVisible && !group.IsCollapsed);
        var cells = group.GetVisualDescendants().OfType<TechnicalTextBlock>().ToArray();
        var bound = bounded.Overview.AdditionalAssessments.First(a => a.HasStressBound);
        Assert.Contains(cells, t => t.Text == bound.Stress && Equals(ToolTip.GetTip(t), Strings.OverviewStressBound));
        Assert.Contains(cells, t => t.Text == bound.SafetyFactor && Equals(ToolTip.GetTip(t), bound.SafetyToolTip));
        window.Close();
    }
}
