using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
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

/// <summary>
/// Where a note is shown: on demand in the tooltip of the model-panel row and of the entity's label in the drawing,
/// never as a row or text of its own. Also the name column of the model panel, which follows the measured names.
/// </summary>
[Collection("Avalonia")]
public sealed class DesktopEntityNoteDisplayTests
{
    private static Length M(double value) => Length.FromMeters(value);
    private static readonly Guid NotedId = Guid.NewGuid(), PlainId = Guid.NewGuid();
    private const string NoteText = "Check bearing plate.\n\nSecond paragraph.";

    private static EditorDocument Document(params (string Name, string? Note)[] supports)
    {
        var material = new Material("Steel", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6), MaterialStrengthType.Re);
        var list = supports.Select((s, i) => new EditorSupport(i == 0 ? NotedId : i == 1 ? PlainId : Guid.NewGuid(),
            M(3.0 * i / Math.Max(1, supports.Length - 1)), i == 0 ? SupportType.Fixed : SupportType.Pinned, s.Name) { Note = s.Note }).ToArray();
        return new EditorDocument(M(3), material, new RectangleSectionGeometry(M(.1), M(.2)), SectionAxisDesignation.Y, list);
    }

    private static Window Show(EditorViewModel editor, out EditorView view, double width = 1250, double height = 900)
    {
        view = new EditorView { DataContext = editor };
        var window = new Window { Content = view, Width = width, Height = height };
        window.Show();
        Layout(window);
        return window;
    }

    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Size(window.Width, window.Height));
        window.Arrange(new Rect(0, 0, window.Width, window.Height));
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static ItemsControl SupportTable(EditorView view) => view.GetVisualDescendants().OfType<ModelPanelView>().Single()
        .FindControl<ItemsControl>("SupportTable")!;

    private static Button Row(EditorView view, Guid id) => view.GetVisualDescendants().OfType<ModelPanelView>().Single()
        .FindControl<ItemsControl>("SupportTable")!.GetVisualDescendants().OfType<Button>()
        .Single(b => b.DataContext is ProjectOverviewItem item && item.Id == id);

    [Fact]
    public void AModelRowShowsTheNoteInItsTooltipAndAccessibleHelpOnly()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(("A", NoteText), ("B", null)), () => { });
        var window = Show(editor, out var view);
        var noted = Row(view, NotedId);
        // The full identifier, then the note with its paragraphs.
        Assert.Equal("A\n" + NoteText, ToolTip.GetTip(noted));
        Assert.Equal(NoteText, AutomationProperties.GetHelpText(noted));
        Assert.Null(ToolTip.GetTip(Row(view, PlainId)));
        Assert.Null(AutomationProperties.GetHelpText(Row(view, PlainId)));
        // No permanent text: the note is never a row, a detail line or part of the description.
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("bearing plate") == true);
        Assert.DoesNotContain("bearing", Assert.Single(editor.Overview.Supports, s => s.Id == NotedId).Description);
        Assert.All(editor.Overview.SelfWeights, w => Assert.Null(w.Note));
        window.Close();
    }

    [Fact]
    public void AModelRowTooltipFollowsACommittedNoteChange()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(("A", null), ("B", null)), () => { });
        var window = Show(editor, out var view);
        Assert.Null(ToolTip.GetTip(Row(view, NotedId)));
        Assert.True(editor.EditSupport(NotedId));
        editor.SupportDraft!.NoteText = "later";
        Assert.True(editor.ConfirmSupport());
        Layout(window);
        Assert.Equal("A\nlater", ToolTip.GetTip(Row(view, NotedId)));
        window.Close();
    }

    private static Point LabelPoint(BeamEditorSurface surface, Window window, Guid id)
    {
        var scene = surface.FindControl<BeamCanvas>("TechnicalCanvas")!.Scene!;
        var label = scene.Annotations.First(a => a.EntityIds.Contains(id) && !a.IsPreview);
        return surface.FindControl<Control>("BeamPane")!.TranslatePoint(label.Bounds.Center, window)!.Value;
    }

    private static void Move(BeamEditorSurface surface, Window window, Point point) =>
        surface.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, surface, new Pointer(1, PointerType.Mouse, true), window,
            point, 0, new PointerPointProperties(), KeyModifiers.None));

    [Fact]
    public void ACanvasLabelShowsTheNoteOfItsEntityUntilThePointerLeavesOrPresses()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(("A", NoteText), ("B", null)), () => { });
        var window = Show(editor, out var view);
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        var pane = surface.FindControl<Control>("BeamPane")!;
        Move(surface, window, LabelPoint(surface, window, NotedId));
        Assert.Equal(NotedId, surface.NoteToolTipEntityId);
        Assert.Equal("A\n" + NoteText, ToolTip.GetTip(pane));
        var tip = ToolTip.GetTip(pane);
        // Moving within the same label keeps the same tooltip content.
        Move(surface, window, LabelPoint(surface, window, NotedId) + new Point(.5, 0));
        Assert.Same(tip, ToolTip.GetTip(pane));
        // A label without a note shows nothing.
        Move(surface, window, LabelPoint(surface, window, PlainId));
        Assert.Null(surface.NoteToolTipEntityId);
        Assert.Null(ToolTip.GetTip(pane));
        Move(surface, window, LabelPoint(surface, window, NotedId));
        surface.RaiseEvent(new PointerEventArgs(InputElement.PointerExitedEvent, surface, new Pointer(1, PointerType.Mouse, true), window,
            default, 0, new PointerPointProperties(), KeyModifiers.None));
        Assert.Null(surface.NoteToolTipEntityId);
        // A press starts a gesture or opens the flyout: the tooltip goes.
        Move(surface, window, LabelPoint(surface, window, NotedId));
        Assert.NotNull(surface.NoteToolTipEntityId);
        surface.RaiseEvent(new PointerPressedEventArgs(surface, new Pointer(1, PointerType.Mouse, true), window, LabelPoint(surface, window, NotedId), 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        Assert.Null(surface.NoteToolTipEntityId);
        Assert.Null(ToolTip.GetTip(pane));
        window.Close();
    }

    [Fact]
    public void ACanvasTooltipEndsWhenTheNoteIsRemovedOrTheEditorLeavesNeutral()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(("A", NoteText), ("B", null)), () => { });
        var window = Show(editor, out var view);
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        Move(surface, window, LabelPoint(surface, window, NotedId));
        Assert.Equal(NotedId, surface.NoteToolTipEntityId);
        // Opening a flyout leaves the neutral editor.
        Assert.True(editor.EditSupport(NotedId));
        Assert.Null(surface.NoteToolTipEntityId);
        editor.SupportDraft!.NoteText = "";
        Assert.True(editor.ConfirmSupport());
        Layout(window);
        Move(surface, window, LabelPoint(surface, window, NotedId));
        Assert.Null(surface.NoteToolTipEntityId);
        // The result probe has its own hover; it never shows notes.
        Assert.True(editor.Undo());
        Layout(window);
        editor.ToggleResultProbeTool();
        Move(surface, window, LabelPoint(surface, window, NotedId));
        Assert.Null(surface.NoteToolTipEntityId);
        window.Close();
    }

    public static TheoryData<string[], double> NameCases => new()
    {
        { ["III", "F12", "WWW"], 1000 },
        { ["III", "F12", "WWW"], 1250 },
        { ["III", "F12", "WWW"], 2400 },
        { ["A/B", "WWW", "M"], 1000 },
    };

    [Theory, MemberData(nameof(NameCases))]
    public void TheNameColumnShowsEveryValidNameInFull(string[] names, double width)
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(names.Select(n => (n, (string?)null)).ToArray()), () => { });
        var window = Show(editor, out var view, width);
        var cells = SupportTable(view).GetVisualDescendants().OfType<OverviewEntityName>()
            .Where(c => names.Contains(c.Text) && c.IsEffectivelyVisible).ToArray();
        Assert.Equal(names.Length, cells.Length);
        double cellWidth = cells[0].Bounds.Width;
        Assert.All(cells, c =>
        {
            // Measured, not a probe: the widest valid name fits whole, and the column is a whole pixel wide.
            Assert.DoesNotContain(c.TextLayout.TextLines, l => l.HasCollapsed);
            Assert.True(c.TextLayout.Width <= c.Bounds.Width + .5, $"'{c.Text}' is clipped");
            Assert.Equal(cellWidth, c.Bounds.Width, .5);
            Assert.Equal(Math.Round(c.Bounds.Width), c.Bounds.Width, .01);
            Assert.Null(c.NameToolTip);
        });
        double widest = cells.Max(c => c.TextLayout.Width);
        Assert.True(cellWidth - widest < 1.0, "the column follows its widest name");
        window.Close();
    }

    [Theory]
    [InlineData(1000)] [InlineData(1250)] [InlineData(2400)]
    public void ALongLegacyNameIsShortenedWithTheFullNameInItsTooltip(double width)
    {
        using var environment = new DesktopControlEnvironment();
        string legacy = "Legacy support with a very long committed name";
        var editor = new EditorViewModel(Document((legacy, null), ("B", null)), () => { });
        var window = Show(editor, out var view, width);
        var cell = SupportTable(view).GetVisualDescendants().OfType<OverviewEntityName>().Single(c => c.Text == legacy);
        var row = cell.FindAncestorOfType<OverviewTableRow>()!;
        Assert.True(cell.Bounds.Width >= 0);
        // The other columns keep their room: nothing ends beyond the row.
        Assert.All(row.Children.Where(c => c.IsVisible), c => Assert.True(c.Bounds.Right <= row.Bounds.Width + .5));
        if (cell.TextLayout.TextLines.Any(l => l.HasCollapsed)) Assert.Equal(legacy, cell.NameToolTip);
        else Assert.True(cell.TextLayout.Width <= cell.Bounds.Width + .5);
        Assert.Equal(cell.NameToolTip, ToolTip.GetTip(Row(view, NotedId)));
        window.Close();
    }
}
