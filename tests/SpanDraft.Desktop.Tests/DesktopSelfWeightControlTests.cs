using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Analysis;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class DesktopSelfWeightControlTests
{

    // The model and results panels are separate views; this finds a named control in whichever one hosts it.
    private static T? Named<T>(Visual root, string name) where T : class =>
        root.GetSelfAndVisualDescendants().OfType<UserControl>().Where(c => c is ModelPanelView or ResultsPanelView)
            .Select(c => c.FindControl<Control>(name)).OfType<T>().FirstOrDefault();


    private static void Layout(Window window, int width = 1250, int height = 800)
    {
        window.ApplyTemplate(); window.Measure(new(width, height)); window.Arrange(new Rect(0, 0, width, height));
        var content = (Control)window.Content!;
        foreach (var child in content.GetVisualDescendants().OfType<Control>())
        { child.InvalidateMeasure(); child.InvalidateArrange(); }
        content.InvalidateMeasure(); content.Measure(new(width, height));
        content.InvalidateArrange(); content.Arrange(new Rect(0, 0, width, height));
        Dispatcher.UIThread.RunJobs();
    }
    [Fact]
    public void SharedSceneHitTestsReadOnlyWeightAndUsesNormalAnnotationGestures()
    {
        var document = SelfWeightTestProjects.Document(true);
        int calls = 0;
        var editor = new EditorViewModel(document, () => { }, b => { calls++; return BeamAnalysis.Analyze(b); });
        var frame = new BeamLayoutState().Update(document, 1100, 400)!;
        var scene = BeamRenderState.Create(document, frame, DesktopLayoutFixture.Measure);
        var visual = Assert.Single(scene.DistributedLoads);
        var id = document.SelfWeight!.Id;
        Assert.Equal(id, visual.Id); Assert.Equal("g", visual.Name); Assert.False(visual.CanDragEndpoints);
        Assert.True(visual.IsSelfWeight);
        Assert.Equal(28, visual.BottomY - visual.TopY, 6);
        Assert.Equal(frame.Layout.Transform.PhysicalToScreen(0), visual.StartX);
        Assert.Equal(frame.Layout.Transform.PhysicalToScreen(3), visual.EndX);
        Assert.Equal(new[] { id }, scene.HitTestEntities(visual.CenterX, visual.TopY));
        foreach (double x in new[] { visual.StartX, visual.EndX })
        {
            Assert.Null(DistributedLoadSymbol.HitEndpoint(visual, x, visual.BottomY));
            Assert.Contains(id, scene.HitTestEntities(x, visual.BottomY));
        }
        Assert.False(editor.BeginDistributedLoadDrag(id, DistributedLoadEndpoint.Start));
        Assert.False(editor.BeginDistributedLoadDrag(id, DistributedLoadEndpoint.End));
        Assert.False(editor.EditDistributedLoad(id));
        var label = Assert.Single(scene.Annotations, a => a.Id == id);
        var click = new LabelDragGesture(label, label.Bounds.Center, null);
        Assert.True(click.OpenOnClick(editor)); Assert.True(editor.IsSelfWeightFlyoutVisible);
        editor.CancelEditorInteraction();
        var drag = new LabelDragGesture(label, label.Bounds.Center, null);
        drag.Apply(editor, label.Bounds.Center + new Vector(25, -15));
        Assert.Equal(new AnnotationOffset(25, -15), editor.RenderPresentation.AnnotationOffsets[id]);
        Assert.Empty(editor.EditorPresentation.AnnotationOffsets);
        drag.Complete(editor); Assert.False(drag.OpenOnClick(editor));
        var moved = BeamRenderState.Create(document, frame, DesktopLayoutFixture.Measure, presentation: editor.EditorPresentation);
        Assert.Equal(label.AutoBounds.Translate(new Vector(25, -15)), moved.Annotations.Single(a => a.Id == id).Bounds);
        Assert.Equal(1, calls);
        editor.ToggleSelfWeightVisibility();
        var hidden = BeamRenderState.Create(document, frame, DesktopLayoutFixture.Measure, presentation: editor.EditorPresentation);
        Assert.Empty(hidden.DistributedLoads); Assert.DoesNotContain(hidden.Annotations, a => a.Id == id);
        Assert.DoesNotContain(id, hidden.HitTestEntities(visual.CenterX, visual.TopY));
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("de-DE", false)] [InlineData("en-US", true)]
    public void TableOpensSameNonEditableFlyoutWhenGraphicIsHidden(string culture, bool keyboard)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var editor = new EditorViewModel(SelfWeightTestProjects.Document(true), () => { });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view };
        Layout(window);
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        var canvas = surface.FindControl<BeamCanvas>("TechnicalCanvas")!;
        Assert.Same(Application.Current!.FindResource("SelfWeightStroke"), canvas.SelfWeightBrush);
        Assert.Equal(Color.Parse("#666666"), Assert.IsAssignableFrom<ISolidColorBrush>(canvas.SelfWeightBrush).Color);
        Assert.NotEqual(Assert.IsAssignableFrom<ISolidColorBrush>(canvas.BeamBrush).Color,
            Assert.IsAssignableFrom<ISolidColorBrush>(canvas.SelfWeightBrush).Color);
        var weight = Assert.Single(canvas.Scene!.DistributedLoads);
        var point = surface.FindControl<Control>("BeamPane")!.TranslatePoint(new(weight.CenterX, weight.TopY), window)!.Value;
        var pointer = new Pointer(1, PointerType.Mouse, true);
        surface.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, surface, pointer, window, point, 0,
            new PointerPointProperties(), KeyModifiers.None));
        Assert.Equal(editor.Document.SelfWeight!.Id, editor.HoveredDistributedLoadId);
        surface.RaiseEvent(new PointerPressedEventArgs(surface, pointer, window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsSelfWeightFlyoutVisible);
        var popup = surface.FindControl<Popup>("SelfWeightPopup")!;
        Assert.True(popup.IsOpen);
        var flyout = surface.FindControl<SelfWeightFlyout>("SelfWeightEditor")!;
        flyout.ApplyTemplate(); flyout.Measure(new(320, 300)); flyout.Arrange(new Rect(0, 0, 320, 300));
        Assert.Empty(flyout.GetVisualDescendants().OfType<TextBox>());
        Assert.Equal(3, flyout.GetVisualDescendants().OfType<Button>().Count());
        // The rows share their label column, which only a flyout attached to a layout root resolves: geometry is read from a hosted copy.
        var shown = new SelfWeightFlyout { DataContext = editor, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var shownWindow = new Window { Content = shown, Width = 500, Height = 400 };
        shownWindow.Show(); Layout(shownWindow, 500, 400);
        var title = shown.FindControl<TextBlock>("WeightTitle")!;
        var value = shown.FindControl<TextBlock>("WeightValue")!;
        var areaTitle = shown.FindControl<TextBlock>("AreaTitle")!;
        var areaValue = shown.FindControl<TextBlock>("AreaValue")!;
        var densityTitle = shown.FindControl<TextBlock>("DensityTitle")!;
        var densityValue = shown.FindControl<TextBlock>("DensityValue")!;
        var delete = shown.FindControl<Button>("DeleteAction")!;
        var close = shown.FindControl<Button>("CloseAction")!;
        var visibility = shown.FindControl<Button>("VisibilityAction")!;
        var icons = flyout.FindControl<Button>("VisibilityAction")!.GetVisualDescendants().OfType<PathIcon>().ToArray();
        Assert.Equal(2, icons.Length); Assert.True(icons[0].IsVisible); Assert.False(icons[1].IsVisible);
        var titlePoint = title.TranslatePoint(new Point(), shown)!.Value;
        var valuePoint = value.TranslatePoint(new Point(), shown)!.Value;
        var areaTitlePoint = areaTitle.TranslatePoint(new Point(), shown)!.Value;
        var areaValuePoint = areaValue.TranslatePoint(new Point(), shown)!.Value;
        var densityTitlePoint = densityTitle.TranslatePoint(new Point(), shown)!.Value;
        var densityValuePoint = densityValue.TranslatePoint(new Point(), shown)!.Value;
        var deletePoint = delete.TranslatePoint(new Point(), shown)!.Value;
        var closePoint = close.TranslatePoint(new Point(), shown)!.Value;
        var visibilityPoint = visibility.TranslatePoint(new Point(), shown)!.Value;
        Assert.Equal(titlePoint.Y, valuePoint.Y, 1);
        Assert.True(titlePoint.X + title.Bounds.Width <= valuePoint.X);
        Assert.Equal(titlePoint.X, areaTitlePoint.X, 1); Assert.Equal(titlePoint.X, densityTitlePoint.X, 1);
        Assert.Equal(valuePoint.X, areaValuePoint.X, 1); Assert.Equal(valuePoint.X, densityValuePoint.X, 1);
        Assert.True(titlePoint.Y < areaTitlePoint.Y && areaTitlePoint.Y < densityTitlePoint.Y);
        Assert.Equal(title.FontWeight, areaTitle.FontWeight); Assert.Equal(title.FontWeight, densityTitle.FontWeight);
        Assert.Equal(Strings.SectionDefinitionArea, areaTitle.Text); Assert.Equal(Strings.MaterialDensity, densityTitle.Text);
        Assert.Equal(editor.SelfWeightLabel, TechnicalTextPresenter.GetContent(value)!.PlainText);
        Assert.Equal(editor.SelfWeightArea.PlainText, TechnicalTextPresenter.GetContent(areaValue)!.PlainText);
        Assert.Equal(editor.SelfWeightDensity.PlainText, TechnicalTextPresenter.GetContent(densityValue)!.PlainText);
        Assert.True(deletePoint.Y - densityValuePoint.Y - densityValue.Bounds.Height
            > areaTitlePoint.Y - titlePoint.Y - title.Bounds.Height);
        Assert.All(new[] { title, value, areaTitle, areaValue, densityTitle, densityValue },
            text => Assert.True(text.TextLayout.TextLines[0].Width <= text.Bounds.Width));
        Assert.True(deletePoint.X + delete.Bounds.Width <= closePoint.X);
        Assert.True(closePoint.X + close.Bounds.Width <= visibilityPoint.X);
        Assert.True(visibilityPoint.X + visibility.Bounds.Width <= shown.Bounds.Width);
        Assert.True(value.DesiredSize.Width - value.Margin.Left - value.Margin.Right <= value.Bounds.Width);
        shownWindow.Close();
        var revision = editor.Session.CurrentRevision;
        var analysis = editor.Presentation;
        flyout.FindControl<Button>("VisibilityAction")!.Command!.Execute(null); Dispatcher.UIThread.RunJobs();
        Assert.True(popup.IsOpen); Assert.False(editor.IsSelfWeightVisible);
        Assert.False(icons[0].IsVisible); Assert.True(icons[1].IsVisible);
        Assert.Empty(canvas.Scene!.DistributedLoads); Assert.Single(editor.Overview.DistributedLoads);
        Assert.Same(analysis, editor.Presentation);
        var hiddenRevision = editor.Session.CurrentRevision;
        flyout.FindControl<Button>("CloseAction")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(editor.IsSelfWeightFlyoutVisible); Assert.Same(hiddenRevision, editor.Session.CurrentRevision);
        Assert.Same(analysis, editor.Presentation); Layout(window);
        var overview = view;
        var button = Named<ItemsControl>(overview, "SelfWeightTable")!.GetVisualDescendants().OfType<Button>()
            .Single(b => b.DataContext is ProjectOverviewItem { Name: "g" });
        if (keyboard) button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        else button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsSelfWeightFlyoutVisible); Assert.True(popup.IsOpen);
        Assert.True(double.IsFinite(Canvas.GetLeft(surface.FindControl<Border>("SelfWeightAnchor")!)));
        Assert.Equal(Strings.ShowSelfWeight, flyout.FindControl<TextBlock>("VisibilityText")!.Text);
        flyout.FindControl<Button>("VisibilityAction")!.Command!.Execute(null); Dispatcher.UIThread.RunJobs();
        Assert.True(popup.IsOpen); Assert.Single(canvas.Scene!.DistributedLoads);
        Assert.Same(analysis, editor.Presentation);
        flyout.FindControl<Button>("DeleteAction")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(popup.IsOpen); Assert.False(editor.IsSelfWeightEnabled);
        Assert.False(view.FindControl<ToggleButton>("SelfWeightButton")!.IsChecked);
        Assert.Empty(editor.Overview.DistributedLoads);
        Assert.NotSame(revision, editor.Session.CurrentRevision);
        window.Close();
    }

    [Fact]
    public void SharedSymbolSelectionCanOpenSelfWeightAndEscapeDismissesIt()
    {
        using var environment = new DesktopControlEnvironment();
        var document = SelfWeightTestProjects.Document(true).WithDistributedLoads([
            new(Guid.NewGuid(), M(0), M(3), SpanDraft.Core.Units.ForcePerLength.FromNewtonsPerMeter(-500), "q1")]);
        var editor = new EditorViewModel(document, () => { });
        var view = new EditorView { DataContext = editor }; var window = new Window { Content = view };
        Layout(window);
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        var scene = surface.FindControl<BeamCanvas>("TechnicalCanvas")!.Scene!;
        var visual = scene.DistributedLoads[0];
        Assert.Equal(2, scene.HitTestEntities(visual.CenterX, visual.TopY).Count);
        var point = surface.FindControl<Control>("BeamPane")!.TranslatePoint(new(visual.CenterX, visual.TopY), window)!.Value;
        surface.RaiseEvent(new PointerPressedEventArgs(surface, new Pointer(1, PointerType.Mouse, true), window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        Assert.True(surface.FindControl<Popup>("SelectionPopup")!.IsOpen);
        var button = surface.FindControl<StackPanel>("SelectionEntries")!.Children.OfType<Button>()
            .Single(b => b.Content is string text && text.StartsWith("g = ", StringComparison.Ordinal));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsSelfWeightFlyoutVisible); Assert.Null(editor.DistributedLoadDraft);
        var flyout = surface.FindControl<SelfWeightFlyout>("SelfWeightEditor")!;
        flyout.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Assert.False(editor.IsSelfWeightFlyoutVisible);
        Assert.True(editor.IsSelfWeightEnabled); Assert.Empty(editor.Session.UndoHistory);
        window.Close();
    }

    [Fact]
    public void ToolbarRejectsMissingDensityAndShowsTheExistingFeedbackOverlay()
    {
        using var environment = new DesktopControlEnvironment(); using var culture = new UiCultureScope("de-DE");
        var editor = new EditorViewModel(SelfWeightTestProjects.Document() with { Material = SelfWeightTestProjects.Steel(null) }, () => { });
        var view = new EditorView { DataContext = editor }; var window = new Window { Content = view };
        Layout(window);
        var button = view.FindControl<ToggleButton>("SelfWeightButton")!;
        typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(button.IsChecked); Assert.False(editor.IsSelfWeightEnabled);
        var feedback = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>()).FindControl<TextBlock>("FeedbackOverlay")!;
        Assert.True(feedback.IsVisible); Assert.Equal(Strings.SelfWeightMissingDensity, feedback.Text);
        Assert.Empty(editor.Session.UndoHistory);
        window.Close();
    }

    [Theory]
    [InlineData("de-DE", false)] [InlineData("en-US", true)]
    public void ToolbarPlacesToggleBeforeSupportSeparatorAndRemainsContained(string culture, bool dark)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var main = new MainWindowViewModel(files: new Files());
        main.NewCommand.Execute(null); CompleteSetup(main); main.Setup.ApplyCommand.Execute(null);
        main.Session!.Commit(new(SelfWeightTestProjects.Document(), new()));
        var window = new MainWindow { DataContext = main };
        Layout(window, 1100, 650);
        var view = Assert.Single(window.GetVisualDescendants().OfType<EditorView>());
        var rail = view.FindControl<Border>("ToolRail")!;
        var tools = Assert.IsAssignableFrom<StackPanel>(Assert.IsType<ScrollViewer>(rail.Child).Content);
        var buttons = tools.Children.OfType<ToggleButton>().ToArray();
        var weight = view.FindControl<ToggleButton>("SelfWeightButton")!;
        Assert.Same(main.Editor!.ToggleSelfWeightCommand, weight.Command);
        Assert.Equal(3, Array.IndexOf(buttons, weight));
        Assert.Same(main.Editor.DistributedLoadToolCommand, buttons[2].Command);
        Assert.IsType<Avalonia.Controls.Shapes.Rectangle>(tools.Children[tools.Children.IndexOf(weight) + 1]);
        var image = Assert.Single(weight.GetVisualDescendants().OfType<Image>());
        Assert.Same(Application.Current.FindResource("ToolbarIcon.SelfWeight"), image.Source);
        foreach (int width in new[] { 1100, 1250, 1600 })
        {
            // The tool rail is a column of icons: the self-weight tool stays inside it at every window width.
            Layout(window, width, 800);
            var weightBounds = new Rect(weight.TranslatePoint(default, rail)!.Value, weight.Bounds.Size);
            Assert.True(new Rect(rail.Bounds.Size).Contains(weightBounds));
        }
        main.Editor.ToggleSelfWeight(); Dispatcher.UIThread.RunJobs(); Assert.True(weight.IsChecked);
        main.Editor.Undo(); Dispatcher.UIThread.RunJobs(); Assert.False(weight.IsChecked);
        main.Editor.Redo(); Dispatcher.UIThread.RunJobs(); Assert.True(weight.IsChecked);
        window.Close();
    }

    private static EditorDocument Segmented(int count, bool userLoad = false)
    {
        var segments = Enumerable.Range(0, count).Select(i => new EditorSegment(SelfWeightTestProjects.Steel(7850 + 1000 * i),
            new SpanDraft.Core.Sections.Parametric.RectangleSectionGeometry(M(.1), M(.1 + .05 * i)),
            SpanDraft.Core.Sections.SectionAxisDesignation.Y));
        return new EditorDocument(M(count * 2), Enumerable.Range(1, count - 1).Select(i => M(2 * i)), segments,
            [new(Guid.NewGuid(), M(0), SpanDraft.Core.Supports.SupportType.Fixed, "A")],
            distributedLoads: userLoad ? [new(Guid.NewGuid(), M(2), M(4),
                SpanDraft.Core.Units.ForcePerLength.FromNewtonsPerMeter(-500), "q1")] : null,
            selfWeight: new(Guid.NewGuid(), true));
    }

    private static void Press(BeamEditorSurface surface, Window window, Point beamPoint)
    {
        var point = surface.FindControl<Control>("BeamPane")!.TranslatePoint(beamPoint, window)!.Value;
        surface.RaiseEvent(new PointerPressedEventArgs(surface, new Pointer(1, PointerType.Mouse, true), window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void ALaterSegmentKeepsTheCommonFlyoutOpenAndAnOutsideClickClosesIt()
    {
        using var environment = new DesktopControlEnvironment();
        var document = Segmented(3);
        var editor = new EditorViewModel(document, () => { });
        var view = new EditorView { DataContext = editor }; var window = new Window { Content = view };
        Layout(window);
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        var scene = surface.FindControl<BeamCanvas>("TechnicalCanvas")!.Scene!;
        var visuals = scene.DistributedLoads.Where(l => l.IsSelfWeight).ToArray();
        Assert.Equal(["g1", "g2", "g3"], visuals.Select(v => v.Name));
        Assert.All(visuals, v => Assert.Equal(document.SelfWeight!.Id, v.Id));
        foreach (var visual in visuals)
        {
            // Each segment's symbol opens the one flyout, and a later segment does not close it again.
            Press(surface, window, new(visual.CenterX, visual.TopY));
            Assert.True(editor.IsSelfWeightFlyoutVisible);
            foreach (var other in visuals)
            {
                Press(surface, window, new(other.CenterX, other.TopY));
                Assert.True(editor.IsSelfWeightFlyoutVisible);
            }
            Press(surface, window, new(visual.CenterX, 2));
            Assert.False(editor.IsSelfWeightFlyoutVisible);
        }
        foreach (var label in scene.Annotations.Where(a => a.Id == document.SelfWeight!.Id))
        {
            Assert.True(new LabelDragGesture(label, label.Bounds.Center, null).OpenOnClick(editor));
            Assert.True(editor.IsSelfWeightFlyoutVisible); editor.CancelEditorInteraction();
        }
        Assert.Empty(editor.Session.UndoHistory); Assert.True(editor.IsSelfWeightEnabled);
        window.Close();
    }

    [Fact]
    public void OverlapsOfloadsAndSegmentsOfferOneGlobalSelfWeightCandidate()
    {
        using var environment = new DesktopControlEnvironment();
        var document = Segmented(3, userLoad: true);
        var editor = new EditorViewModel(document, () => { });
        var view = new EditorView { DataContext = editor }; var window = new Window { Content = view };
        Layout(window);
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        var scene = surface.FindControl<BeamCanvas>("TechnicalCanvas")!.Scene!;
        var user = scene.DistributedLoads.Single(l => !l.IsSelfWeight);
        Press(surface, window, new(user.CenterX, user.TopY));
        Assert.True(surface.FindControl<Popup>("SelectionPopup")!.IsOpen);
        var entries = surface.FindControl<StackPanel>("SelectionEntries")!.Children.OfType<Button>().ToArray();
        var weight = Assert.Single(entries, b => Equals(b.Content, Strings.SelfWeight));
        Assert.Equal(2, entries.Length);
        weight.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsSelfWeightFlyoutVisible);
        // Visibility and deletion stay global.
        editor.ToggleSelfWeightVisibility();
        var hidden = BeamRenderState.Create(editor.Document, new BeamLayoutState().Update(editor.Document, 1100, 400)!,
            DesktopLayoutFixture.Measure, presentation: editor.EditorPresentation);
        Assert.DoesNotContain(hidden.DistributedLoads, l => l.IsSelfWeight);
        editor.DisableSelfWeight();
        Assert.False(editor.IsSelfWeightEnabled); Assert.Empty(editor.Document.SelfWeightLoads);
        window.Close();
    }

    [Theory]
    [InlineData(3)] [InlineData(9)]
    public void TheSegmentedFlyoutIsBoundedScrollableAndKeepsItsFooter(int count)
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Segmented(count), () => { });
        editor.ApplyResultPresentation(new SpanDraft.Desktop.Presentation.ResultPresentationOptions(
            SpanDraft.Desktop.Presentation.UnitProfile.UnitedStates, 5, SpanDraft.Desktop.Presentation.EngineeringNotation.Off));
        var flyout = new SelfWeightFlyout { DataContext = editor };
        var window = new Window { Content = flyout, Width = 800, Height = 600 };
        window.Show(); Layout(window, 800, 600);
        var border = flyout.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("supportFlyout"));
        Assert.True(border.Bounds.Width <= 380.5, border.Bounds.Width.ToString());
        var scroller = flyout.FindControl<ScrollViewer>("SegmentScroller")!;
        Assert.True(scroller.IsVisible); Assert.True(scroller.Bounds.Height <= 200.5);
        Assert.False(flyout.FindControl<Control>("SingleSegmentRows")!.IsVisible);
        Assert.Equal(count, flyout.FindControl<ItemsControl>("SegmentDetails")!.ItemCount);
        if (count > 3) Assert.True(scroller.Extent.Height > scroller.Viewport.Height);
        var footer = flyout.FindControl<StackPanel>("Footer")!;
        Assert.True(footer.IsVisible); Assert.Equal(3, footer.Children.OfType<Button>().Count());
        Assert.True(footer.Bounds.Bottom <= border.Bounds.Height + 0.5);
        Assert.True(flyout.FindControl<Control>("GlobalActionsNote")!.IsVisible);
        foreach (var text in flyout.FindControl<ItemsControl>("SegmentDetails")!.GetVisualDescendants().OfType<TextBlock>())
            Assert.True(text.Bounds.Right <= border.Bounds.Width + 0.5);
        window.Close();
    }
}
