using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class DesktopModelPanelControlTests
{
    private static Length M(double value) => Length.FromMeters(value);
    private static Material Steel(string name) => new(name, Pressure.FromPascals(210e9), Pressure.FromPascals(235e6),
        MaterialStrengthType.Re);

    private static void Arrange(Window window, double width, double height)
    {
        window.Measure(new Size(width, height));
        window.Arrange(new Rect(0, 0, width, height));
        window.UpdateLayout();
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<ModelPanelView>().Select(panel => panel.FindControl<T>(name))
            .OfType<T>().Single();

    // A fixed and a pinned support, one span: the model panel lists both in its support table.
    private static EditorViewModel Editor(Action onChangeProject)
    {
        var document = new EditorDocument(M(3), Steel("Steel"), new RectangleSectionGeometry(M(.1), M(.2)),
            SectionAxisDesignation.Y,
            [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A"), new(Guid.NewGuid(), M(3), SupportType.Pinned, "B")]);
        return new EditorViewModel(document, onChangeProject);
    }

    private static Window Show(EditorViewModel editor, out EditorView view)
    {
        view = new EditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 1250, Height = 900 };
        window.Show();
        Arrange(window, 1250, 900);
        return window;
    }

    // The entity rows of the support table: each one is a button around the whole row.
    private static Button[] SupportRows(EditorView view) =>
        Named<ItemsControl>(view, "SupportTable").GetVisualDescendants().OfType<Button>()
            .Where(b => b.DataContext is ProjectOverviewItem).ToArray();

    [Fact]
    public void RemovingAForceClosesTheGapWithoutKeepingTheDeletedButtonActive()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = Editor(() => { });
        foreach (var position in new[] { 1d, 2d })
        {
            editor.ToggleLoadTool(PointLoadKind.Force);
            editor.HoverLoadPlacement(M(position));
            Assert.True(editor.PlaceLoad());
            Assert.True(editor.ConfirmLoad());
        }
        var window = Show(editor, out var view);
        var model = view.GetVisualDescendants().OfType<ModelPanelView>().Single();
        model.ObserveEditor();
        var table = Named<ItemsControl>(view, "ForceTable");
        var removed = editor.Overview.Forces[0].Id;
        Assert.True(editor.EditLoad(removed));
        var layer = OverlayLayer.GetOverlayLayer(model)!;
        var origin = table.ContainerFromIndex(0)!.TranslatePoint(default, layer)!.Value;
        editor.DeleteLoad();
        Arrange(window, 1250, 900);

        Assert.Single(table.Items);
        var copy = Assert.Single(layer.Children.OfType<Image>());
        Assert.False(copy.IsHitTestVisible);
        Assert.Equal(origin, copy.TranslatePoint(default, layer)!.Value);
        Assert.NotEqual(removed, Assert.IsType<ProjectOverviewItem>(table.Items[0]).Id);
        Assert.True(Assert.IsType<Avalonia.Media.TranslateTransform>(table.ContainerFromIndex(0)!.RenderTransform).Y > 0);
    }

    [Fact]
    public void ACommittedForceAnimatesOnlyItsNewRowAndChangedValues()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = Editor(() => { });
        var window = Show(editor, out var view);
        var model = view.GetVisualDescendants().OfType<ModelPanelView>().Single();
        var results = view.GetVisualDescendants().OfType<ResultsPanelView>().Single();
        model.ObserveEditor();
        results.RefreshHighlights();
        var number = results.FindControl<TechnicalTextBlock>("DisplacementNumber")!;
        var previous = number.Text;
        Assert.Null(number.Background);

        editor.ToggleLoadTool(PointLoadKind.Force);
        editor.HoverLoadPlacement(M(1.5));
        Assert.True(editor.PlaceLoad());
        Assert.True(editor.ConfirmLoad());
        Arrange(window, 1250, 900);
        results.RefreshHighlights();

        Assert.NotEqual(previous, number.Text);
        var tint = Assert.IsType<Avalonia.Media.SolidColorBrush>(number.Background);
        var force = Named<ItemsControl>(view, "ForceTable").ContainerFromIndex(0)!;
        Assert.Equal(0d, force.Opacity);
        Assert.Equal(1d, Named<ItemsControl>(view, "SupportTable").ContainerFromIndex(0)!.Opacity);

        Assert.True(editor.EditLoad(editor.Overview.Forces.Single().Id));
        editor.LoadDraft!.NoteText = "Inspection";
        Assert.True(editor.ConfirmLoad());
        Arrange(window, 1250, 900);
        results.RefreshHighlights();
        Assert.Same(tint, number.Background);
        Assert.Equal(1d, Named<ItemsControl>(view, "ForceTable").ContainerFromIndex(0)!.Opacity);
    }

    [Fact]
    public void OpeningMotionPreservesThePopupAnchorAndAllowsImmediateCancellation()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = Editor(() => { });
        var window = Show(editor, out var view);
        SupportRows(view).First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Arrange(window, 1250, 900);
        var surface = view.GetVisualDescendants().OfType<BeamEditorSurface>().Single();
        var popup = surface.FindControl<Popup>("SupportPopup")!;
        var anchor = popup.PlacementTarget;
        var layer = OverlayLayer.GetOverlayLayer(surface)!;
        var origin = popup.Child!.TranslatePoint(default, layer)!.Value;
        EditorMotion.FadeCopy(popup.Child!, EditorMotion.Exit);
        Arrange(window, 1250, 900);
        var copy = Assert.Single(layer.Children.OfType<Image>());
        Assert.False(copy.IsHitTestVisible);
        Assert.Equal(origin, copy.TranslatePoint(default, layer)!.Value);
        EditorMotion.Open(popup);
        Assert.True(popup.IsOpen);
        Assert.Equal(0d, popup.Child!.Opacity);
        Assert.Same(anchor, popup.PlacementTarget);
        editor.CancelSupportInteraction();
        Assert.False(popup.IsOpen);
    }

    [Fact]
    public void RowClickOpensTheSupportFlyoutAtTheSupportInTheDrawing()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = Editor(() => { });
        var window = Show(editor, out var view);
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        var popup = surface.FindControl<Popup>("SupportPopup")!;
        var anchor = surface.FindControl<Border>("SupportAnchor")!;
        var row = SupportRows(view).First();
        var item = Assert.IsType<ProjectOverviewItem>(row.DataContext);
        // The button is the whole row: name, type and position are its content.
        var table = Assert.IsType<OverviewTableRow>(row.Content);
        Assert.Equal(3, table.Children.Count(c => OverviewTableRow.GetRow(c) == 0));

        row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        // The same flyout a canvas click opens, at the same place: below the support in the drawing, not at the row.
        Assert.Equal(item.Id, editor.SupportDraft?.OriginalId);
        Assert.True(popup.IsOpen);
        Assert.Same(anchor, popup.PlacementTarget);
        Assert.Equal(PlacementMode.Bottom, popup.Placement);
        double supportX = surface.StationLayout!.Transform.PhysicalToScreen(editor.Document.Supports.Single(s => s.Id == item.Id).Position.Meters);
        Assert.Equal(supportX, anchor.TranslatePoint(default, surface)!.Value.X, 1.0);
        AssertInsideTheDrawing(surface, popup);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AFlyoutAtTheEdgeOfTheDrawingMovesInsideAndCoversNoPanel(int support)
    {
        using var environment = new DesktopControlEnvironment();
        var editor = Editor(() => { });
        var window = Show(editor, out var view);
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        var popup = surface.FindControl<Popup>("SupportPopup")!;
        // Support A sits at the left end of the beam, B at the right end: a centred flyout would reach over a panel.
        SupportRows(view)[support].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.True(popup.IsOpen);
        Assert.NotEqual(0, popup.HorizontalOffset);
        AssertInsideTheDrawing(surface, popup);
        var flyout = (Control)popup.Child!;
        foreach (var panel in new Control[] { view.GetVisualDescendants().OfType<ModelPanelView>().Single(), view.GetVisualDescendants().OfType<ResultsPanelView>().Single() })
        {
            var left = panel.TranslatePoint(default, window)!.Value.X;
            var flyoutLeft = flyout.TranslatePoint(default, window)!.Value.X;
            Assert.True(flyoutLeft + flyout.Bounds.Width <= left + 0.5 || flyoutLeft >= left + panel.Bounds.Width - 0.5,
                $"The flyout ({flyoutLeft:0}…{flyoutLeft + flyout.Bounds.Width:0}) covers {panel.GetType().Name} ({left:0}…{left + panel.Bounds.Width:0}).");
        }
    }

    [Theory]
    [InlineData(500, 200, 1000, 0)]
    [InlineData(40, 200, 1000, 68)]
    [InlineData(990, 200, 1000, -98)]
    [InlineData(300, 990, 1000, 203)]
    public void AFlyoutOffsetKeepsItInsideTheDrawing(double anchorX, double width, double drawing, double expected) =>
        Assert.Equal(expected, BeamEditorSurface.FlyoutOffset(anchorX, width, drawing), 6);

    // An open popup is positioned by the layout pass and the dispatcher jobs that follow it.
    private static void Settle(Window window)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            Arrange(window, 1250, 900);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
    }

    // The flyout stays between the drawing's left and right edges, with the edge margin on both sides.
    private static void AssertInsideTheDrawing(BeamEditorSurface surface, Popup popup)
    {
        var flyout = (Control)popup.Child!;
        Assert.True(flyout.Bounds.Width > 0);
        double left = flyout.TranslatePoint(default, surface)!.Value.X;
        Assert.True(left >= BeamEditorSurface.FlyoutEdgeMargin - 0.5, $"The flyout starts at {left:0.#}, left of the drawing.");
        Assert.True(left + flyout.Bounds.Width <= surface.Bounds.Width - BeamEditorSurface.FlyoutEdgeMargin + 0.5,
            $"The flyout ends at {left + flyout.Bounds.Width:0.#}, right of the drawing ({surface.Bounds.Width:0.#}).");
    }

    [Fact]
    public void TheRowOfTheOpenEditorIsSelectedUntilItCloses()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = Editor(() => { });
        var window = Show(editor, out var view);
        var rows = SupportRows(view);
        Assert.Equal(2, rows.Length);
        Assert.All(rows, r => Assert.DoesNotContain("selected", r.Classes));

        rows[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        // Only the row whose entity is being edited is selected.
        Assert.Equal(((ProjectOverviewItem)rows[1].DataContext!).Id, editor.EditedEntityId);
        Assert.DoesNotContain("selected", rows[0].Classes);
        Assert.Contains("selected", rows[1].Classes);

        editor.CancelEditorInteraction();

        Assert.Null(editor.EditedEntityId);
        Assert.All(rows, r => Assert.DoesNotContain("selected", r.Classes));
    }

    [Fact]
    public void AGroupHeaderShowsItsTitleOnlyAndCollapsingHidesItsContent()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = Editor(() => { });
        var window = Show(editor, out var view);
        var group = Named<ModelGroup>(view, "SupportsGroup");
        var header = group.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Header");
        var content = group.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.Name == "PART_Content");
        var table = Named<ItemsControl>(view, "SupportTable");
        // The header carries the title and nothing else: no count and no preview, open or collapsed.
        Assert.Equal([group.Title], header.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.False(group.IsCollapsed);
        Assert.True(table.IsEffectivelyVisible);

        header.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.True(group.IsCollapsed);
        Assert.False(content.IsVisible);
        Assert.False(table.IsEffectivelyVisible);
        Assert.Equal([group.Title], header.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

        header.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.False(group.IsCollapsed);
        Assert.True(content.IsVisible);
        Assert.True(table.IsEffectivelyVisible);
    }

    [Fact]
    public void TheBeamEditLinkStartsTheProjectChange()
    {
        using var environment = new DesktopControlEnvironment();
        int changes = 0;
        var editor = Editor(() => changes++);
        var window = Show(editor, out var view);
        var group = Named<ModelGroup>(view, "BeamGroup");
        var action = group.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Action");
        Assert.True(action.IsEffectivelyVisible);

        // The link is bound to the editor's project command; a button press runs the command it is bound to.
        Assert.Same(editor.ChangeProjectCommand, action.Command);
        action.Command!.Execute(null);

        Assert.Equal(1, changes);
    }
}
