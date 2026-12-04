using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class DesktopShellLayoutTests
{
    private static void Layout(Window window, int width, int height)
    {
        window.ApplyTemplate(); window.Measure(new(width, height)); window.Arrange(new Rect(0, 0, width, height));
        var content = (Control)window.Content!;
        foreach (var child in content.GetVisualDescendants().OfType<Control>())
        { child.InvalidateMeasure(); child.InvalidateArrange(); }
        content.InvalidateMeasure(); content.Measure(new(width, height));
        content.InvalidateArrange(); content.Arrange(new Rect(0, 0, width, height));
        Dispatcher.UIThread.RunJobs();
    }

    private static (MainWindow Window, MainWindowViewModel Main, EditorView View) Open(int width, int height)
    {
        var main = new MainWindowViewModel(files: new Files());
        main.NewCommand.Execute(null); CompleteSetup(main); main.Setup.ApplyCommand.Execute(null);
        var window = new MainWindow { DataContext = main };
        Layout(window, width, height);
        return (window, main, Assert.Single(window.GetVisualDescendants().OfType<EditorView>()));
    }

    [Theory]
    [InlineData("ModelPanelHost")]
    [InlineData("ResultsPanelHost")]
    public void PanelSlideResizesTheBeamOnlyOnceInEachDirection(string name)
    {
        using var environment = new DesktopControlEnvironment();
        var (window, _, view) = Open(1250, 800);
        var host = view.FindControl<PanelHost>(name)!;
        var beam = view.FindControl<BeamEditorSurface>("BeamSurface")!;
        var viewport = view.FindControl<Grid>("EditorContent")!;
        var openWidth = host.TargetWidth;
        var initial = beam.Bounds.Width;
        var changes = 0;
        beam.SizeChanged += (_, e) =>
        {
            if (e.PreviousSize.Width != e.NewSize.Width) changes++;
        };

        foreach (var closing in new[] { true, false })
        {
            host.SetCurrentValue(PanelHost.TargetWidthProperty, closing ? EditorViewModel.CollapsedPanelWidth : openWidth);
            foreach (var step in new[] { .1, .3, .65, .9, 1 })
            {
                host.SetValue(PanelHost.ProgressProperty, closing ? 1 - step : step);
                Layout(window, 1250, 800);
                Assert.Equal(closing ? 1 : 2, changes);
                if (closing && step < 1)
                {
                    var panel = host.Children[0];
                    Assert.True(panel.IsVisible);
                    Assert.Equal(1d, panel.Opacity);
                    var scroll = panel.FindControl<ScrollViewer>(name == "ModelPanelHost" ? "ModelScroll" : "ResultsScroll")!;
                    Assert.Equal(1d, scroll.Opacity);
                }
                var edge = beam.TranslatePoint(new Point(beam.Bounds.Width, 0), viewport)!.Value.X;
                Assert.Equal(viewport.Bounds.Width, edge, 1.0);
            }
            if (closing) Assert.True(beam.Bounds.Width > initial);
            else Assert.Equal(initial, beam.Bounds.Width);
        }
    }

    [Fact]
    public void PanelFramesKeepFullWidthRowsAndAlignBothInnerEdgesWithTheWorkspace()
    {
        using var environment = new DesktopControlEnvironment();
        var (window, _, view) = Open(1250, 800);
        view.Classes.Add("motion");
        var left = view.FindControl<PanelHost>("ModelPanelHost")!;
        var right = view.FindControl<PanelHost>("ResultsPanelHost")!;
        var drawing = view.FindControl<Grid>("EditorContent")!;
        var originalWidth = drawing.Bounds.Width;
        foreach (var host in new[] { left, right })
            host.SetValue(PanelHost.ProgressProperty, .5);
        Layout(window, 1250, 800);

        Assert.True(drawing.Bounds.Width > originalWidth);
        foreach (var host in new[] { left, right })
        {
            var panel = host.Children[0];
            Assert.True(host.ClipToBounds);
            Assert.True(host.Bounds.Width > EditorViewModel.CollapsedPanelWidth);
            Assert.True(host.Bounds.Width < panel.Bounds.Width);
            Assert.Equal(host.TargetWidth, panel.Bounds.Width);
            Assert.InRange(panel.Opacity, .01, .99);
            Assert.NotNull(host.GetVisualDescendants().OfType<Button>().First(b => b.Name?.EndsWith("PanelCollapseButton") == true).Transitions);
        }
        Assert.Equal(left.Bounds.Width, left.Children[0].Bounds.Right);
        Assert.Equal(0, right.Children[0].Bounds.Left);
    }

    [Fact]
    public void GroupReversalKeepsChevronAndListHeightInSync()
    {
        using var environment = new DesktopControlEnvironment();
        var (window, _, view) = Open(1250, 800);
        var group = view.GetVisualDescendants().OfType<ModelGroup>().First(g => g.Name == "BeamGroup");
        var body = group.GetVisualDescendants().OfType<GroupContentPresenter>().First();
        var icon = group.GetVisualDescendants().OfType<PathIcon>().First(i => i.Name == "PART_Chevron");
        var height = body.Bounds.Height;
        Assert.True(height > 0);
        foreach (var progress in new[] { .75, .25, .5, 1 })
        {
            group.SetValue(ModelGroup.ProgressProperty, progress);
            Layout(window, 1250, 800);
            Assert.Equal(height * progress, body.Bounds.Height, 1.0);
            Assert.Equal(90 * progress, Assert.IsType<RotateTransform>(icon.RenderTransform).Angle);
        }
    }

    [Fact]
    public void ToolRailStacksIconOnlyToolsVerticallyWithTooltips()
    {
        using var environment = new DesktopControlEnvironment();
        var (_, _, view) = Open(1250, 800);
        var rail = view.FindControl<Border>("ToolRail")!;
        var tools = rail.GetVisualDescendants().OfType<ToggleButton>().ToArray();
        Assert.Equal(11, tools.Length);
        // One column: every tool shares the same horizontal centre and lies below the previous one.
        double centre = tools[0].TranslatePoint(new Point(tools[0].Bounds.Width / 2, 0), rail)!.Value.X;
        double previousBottom = double.NegativeInfinity;
        foreach (var tool in tools)
        {
            var top = tool.TranslatePoint(default, rail)!.Value;
            Assert.Equal(centre, top.X + tool.Bounds.Width / 2, 1);
            Assert.True(top.Y >= previousBottom - 0.5);
            previousBottom = top.Y + tool.Bounds.Height;
            string? name = Avalonia.Automation.AutomationProperties.GetName(tool);
            Assert.False(string.IsNullOrEmpty(name));
            if (ContextHelp.GetTopic(tool) is null)
                Assert.Equal(name, ToolTip.GetTip(tool));
            else
            {
                var tip = Assert.IsType<StackPanel>(ToolTip.GetTip(tool));
                var lines = tip.Children.OfType<TextBlock>().Select(text => text.Text).ToArray();
                Assert.Equal(3, lines.Length);
                Assert.Equal(name, lines[0]);
                Assert.False(string.IsNullOrWhiteSpace(lines[1]));
                Assert.Equal(Strings.HelpPressF1, lines[2]);
            }
            Assert.Empty(tool.GetVisualDescendants().OfType<TextBlock>());
        }
    }

    [Fact]
    public void CollapsedPanelsLeaveEdgeStripsAndTheContentKeepsItsWidth()
    {
        using var environment = new DesktopControlEnvironment();
        var (window, main, view) = Open(1250, 800);
        var workspace = view.FindControl<Grid>("EditorWorkspace")!;
        var content = view.FindControl<Grid>("EditorContent")!;
        var modelStrip = view.FindControl<Button>("ModelPanelStrip")!;
        var resultsStrip = view.FindControl<Button>("ResultsPanelStrip")!;
        var modelHost = view.FindControl<Grid>("ModelPanelHost")!;
        var resultsHost = view.FindControl<Grid>("ResultsPanelHost")!;
        Assert.False(modelStrip.IsVisible); Assert.False(resultsStrip.IsVisible);

        // Whatever the panels' widths, the content takes the rest: window minus both panel columns and the rail column.
        void AssertContentFillsTheRest()
        {
            Layout(window, 1250, 800);
            Assert.Equal(1250 - modelHost.Bounds.Width - resultsHost.Bounds.Width - EditorViewModel.RailColumnWidth, content.Bounds.Width, 1);
        }

        AssertContentFillsTheRest();
        main.Editor!.ToggleModelPanelCommand.Execute(null);
        Layout(window, 1250, 800);
        Assert.True(modelStrip.IsVisible); Assert.Equal(EditorViewModel.CollapsedPanelWidth, modelHost.Bounds.Width, 1);
        AssertContentFillsTheRest();
        Assert.True(workspace.Bounds.Contains(modelStrip.TranslatePoint(new Point(1, 1), workspace)!.Value));

        main.Editor.ToggleResultsPanelCommand.Execute(null);
        Layout(window, 1250, 800);
        Assert.True(resultsStrip.IsVisible); Assert.Equal(EditorViewModel.CollapsedPanelWidth, resultsHost.Bounds.Width, 1);
        AssertContentFillsTheRest();

        // Expanding restores the open panels and their widths.
        main.Editor.ToggleModelPanelCommand.Execute(null); main.Editor.ToggleResultsPanelCommand.Execute(null);
        Layout(window, 1250, 800);
        Assert.False(modelStrip.IsVisible); Assert.False(resultsStrip.IsVisible);
        AssertContentFillsTheRest();
    }

    // Spec §2: both panels stay open at the window's minimum width and at wider sizes, and the drawing keeps at least 500 px.
    [Theory]
    [InlineData(1100)]
    [InlineData(1280)]
    [InlineData(1440)]
    [InlineData(1700)]
    public void BothPanelsStayOpenAtTheSpecWidthsAndTheDrawingKeepsItsMinimum(int width)
    {
        using var environment = new DesktopControlEnvironment();
        var (window, main, view) = Open(width, 800);
        var content = view.FindControl<Grid>("EditorContent")!;
        var modelHost = view.FindControl<Grid>("ModelPanelHost")!;
        var resultsHost = view.FindControl<Grid>("ResultsPanelHost")!;
        var modelStrip = view.FindControl<Button>("ModelPanelStrip")!;
        var resultsStrip = view.FindControl<Button>("ResultsPanelStrip")!;
        Layout(window, width, 800);

        Assert.True(main.Editor!.IsResultsPanelVisible);
        Assert.False(modelStrip.IsVisible); Assert.False(resultsStrip.IsVisible);
        Assert.Equal(EditorViewModel.OpenModelPanelWidth(width), modelHost.Bounds.Width, 1.0); // whole-pixel layout
        Assert.Equal(EditorViewModel.OpenResultsPanelWidth(width), resultsHost.Bounds.Width, 1.0); // whole-pixel layout
        Assert.True(content.Bounds.Width >= EditorViewModel.MinimumDrawingWidth - 0.5, $"drawing {content.Bounds.Width} at {width}");
    }

    // Below the both-open width the results panel collapses by itself. This is not persisted.
    [Fact]
    public void NarrowWindowCollapsesTheResultsPanelForThisSizeOnly()
    {
        using var environment = new DesktopControlEnvironment();
        var (window, main, view) = Open(1100, 800);
        var editor = main.Editor!;
        var resultsStrip = view.FindControl<Button>("ResultsPanelStrip")!;
        var resultsHost = view.FindControl<Grid>("ResultsPanelHost")!;

        // 1050 px: 1050 − 56 (rail) − 260 (model) − 282 (results) = 452 px drawing, below the 500 px minimum.
        editor.WorkspaceWidth = 1050;
        Assert.True(editor.IsNarrow); Assert.False(editor.IsResultsPanelVisible); Assert.True(editor.IsResultsPanelOpen);
        Assert.Equal(EditorViewModel.CollapsedPanelWidth, editor.ResultsPanelColumnWidth, 0.5);

        // 1100 px: 502 px drawing, both panels open again without changing the user's choice.
        editor.WorkspaceWidth = 1100;
        Assert.False(editor.IsNarrow); Assert.True(editor.IsResultsPanelVisible);
        Layout(window, 1100, 800);
        Assert.False(resultsStrip.IsVisible);
        Assert.Equal(EditorViewModel.OpenResultsPanelWidth(1100), resultsHost.Bounds.Width, 1.0); // whole-pixel layout
    }

    [Fact]
    public void NarrowWindowShortcutSwapsThePanelsInsteadOfOverlappingThem()
    {
        using var environment = new DesktopControlEnvironment();
        var (window, main, _) = Open(1100, 800);
        var editor = main.Editor!;
        editor.WorkspaceWidth = 1050; // narrow: both panels cannot be open
        Assert.False(editor.IsResultsPanelVisible);

        Press(window, main, Key.D2, OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);
        Assert.True(editor.IsResultsPanelVisible);
        Assert.False(editor.IsModelPanelOpen);

        Press(window, main, Key.D1, OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);
        Assert.True(editor.IsModelPanelOpen);
        Assert.False(editor.IsResultsPanelVisible);
    }

    [Fact]
    public void CollapsedStripsAreThirtyPixelsWithVerticalLabelsReadingFromTheDrawingOutward()
    {
        using var environment = new DesktopControlEnvironment();
        var (window, main, view) = Open(1280, 800);
        var modelStrip = view.FindControl<Button>("ModelPanelStrip")!;
        var resultsStrip = view.FindControl<Button>("ResultsPanelStrip")!;
        var modelHost = view.FindControl<Grid>("ModelPanelHost")!;
        var resultsHost = view.FindControl<Grid>("ResultsPanelHost")!;
        main.Editor!.ToggleModelPanelCommand.Execute(null); main.Editor.ToggleResultsPanelCommand.Execute(null);
        Layout(window, 1280, 800);

        Assert.Equal(EditorViewModel.CollapsedPanelWidth, modelHost.Bounds.Width, 1);
        Assert.Equal(EditorViewModel.CollapsedPanelWidth, resultsHost.Bounds.Width, 1);
        // Left strip: bottom to top (-90 degrees); right strip: top to bottom (+90 degrees).
        Assert.Equal(-90, ((RotateTransform)modelStrip.GetVisualDescendants().OfType<LayoutTransformControl>().Single().LayoutTransform!).Angle, 1);
        Assert.Equal(90, ((RotateTransform)resultsStrip.GetVisualDescendants().OfType<LayoutTransformControl>().Single().LayoutTransform!).Angle, 1);
        Assert.Equal(Strings.ModelPanelTitle, modelStrip.GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Equal(Strings.ResultsPanelTitle, resultsStrip.GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.True(modelStrip.Bounds.Width >= modelHost.Bounds.Width - 0.5);
    }

    // Shortcuts reach the window's key handler the same way the other shell tests deliver them.
    private static void Press(MainWindow window, MainWindowViewModel main, Key key, KeyModifiers modifiers)
    {
        typeof(MainWindow).GetField("_model", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, main);
        typeof(MainWindow).GetField("_initializing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, false);
        var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = window };
        typeof(MainWindow).GetMethod("ProjectKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [window, e]);
        Assert.True(e.Handled);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void ViewMenuAndPanelShortcutsToggleThePanelsOfTheWorkspaceOnly()
    {
        using var environment = new DesktopControlEnvironment();
        var (window, main, view) = Open(1250, 800);
        var modelItem = window.FindControl<MenuItem>("ModelPanelMenuItem")!;
        var resultsItem = window.FindControl<MenuItem>("ResultsPanelMenuItem")!;
        Assert.True(modelItem.IsChecked); Assert.True(resultsItem.IsChecked);

        Press(window, main, Key.D1, OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);
        Assert.False(main.Editor!.IsModelPanelOpen);
        Assert.False(modelItem.IsChecked);
        Assert.True(resultsItem.IsChecked);

        Press(window, main, Key.D2, OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);
        Assert.False(main.Editor.IsResultsPanelOpen);
        Assert.False(resultsItem.IsChecked);

        // Panel state is per workspace and not persisted: a new workspace starts with both panels open.
        var (_, freshMain, _) = Open(1250, 800);
        Assert.True(freshMain.Editor!.IsModelPanelOpen); Assert.True(freshMain.Editor.IsResultsPanelOpen);
    }
}
