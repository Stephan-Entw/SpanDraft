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
using Avalonia.Media;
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

    /// <summary>The identifier and note an entity tooltip shows, or null without a tooltip.</summary>
    private static (string Identifier, string? Note)? Tip(Control control) =>
        ToolTip.GetTip(control) is EntityToolTipContent content ? (content.Identifier, content.Note) : null;

    [Fact]
    public void AModelRowShowsTheNoteInItsTooltipAndAccessibleHelpOnly()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(("A", NoteText), ("B", null)), () => { });
        var window = Show(editor, out var view);
        var noted = Row(view, NotedId);
        // The full identifier, then the note with its paragraphs.
        Assert.Equal(("A", NoteText), Tip(noted));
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
        Assert.Equal(("A", "later"), Tip(Row(view, NotedId)));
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
        Assert.Equal(("A", NoteText), Tip(pane));
        Assert.True(ToolTip.GetIsOpen(pane));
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
        Assert.Equal(cell.NameToolTip is null ? null : (legacy, null), Tip(Row(view, NotedId)));
        window.Close();
    }

    // ---- Bounded tooltip content ------------------------------------------------------------------------------

    /// <summary>Opens the content as a real tooltip of a control and returns it laid out.</summary>
    private static EntityToolTipContent OpenTip(string identifier, string? note, out Window window)
    {
        var content = new EntityToolTipContent(identifier, note);
        var anchor = new Border { Width = 40, Height = 20 };
        window = new Window { Content = anchor, Width = 800, Height = 600 };
        window.Show();
        ToolTip.SetTip(anchor, content);
        ToolTip.SetIsOpen(anchor, true);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True(content.IsAttachedToVisualTree());
        Assert.True(content.Bounds.Width > 0);
        return content;
    }

    [Fact]
    public void AShortTooltipTakesOnlyTheWidthItNeeds()
    {
        using var environment = new DesktopControlEnvironment();
        var content = OpenTip("A", "Short.", out var window);
        Assert.True(content.Bounds.Width < EntityToolTipContent.MaxContentWidth - 100, $"{content.Bounds.Width}");
        Assert.Single(content.NoteBlock!.TextLayout.TextLines);
        // The identifier comes first, the note directly below it.
        Assert.True(content.NoteBlock.Bounds.Top >= content.IdentifierBlock.Bounds.Bottom);
        window.Close();
    }

    [Fact]
    public void ALongMultilineNoteWrapsInsideTheBoundedWidthAndKeepsItsParagraphs()
    {
        using var environment = new DesktopControlEnvironment();
        string note = "First paragraph " + string.Join(" ", Enumerable.Repeat("bearing", 20)) + "\n\nSecond paragraph.";
        var content = OpenTip("F12", note, out var window);
        var lines = content.NoteBlock!.TextLayout.TextLines;
        Assert.True(content.Bounds.Width <= EntityToolTipContent.MaxContentWidth + .5, $"{content.Bounds.Width}");
        Assert.True(lines.Count >= 4, "wrapped first paragraph, the empty line and the second paragraph");
        Assert.All(lines, l => Assert.True(l.Width <= EntityToolTipContent.MaxContentWidth + .5));
        // The paragraph break is kept as an empty line before the second paragraph.
        Assert.Contains(lines, l => l.Length <= 2 && l.Width < 1);
        Assert.Equal(note, content.Note);
        window.Close();
    }

    [Fact]
    public void ALongUnbrokenWordDoesNotOverflowTheTooltip()
    {
        using var environment = new DesktopControlEnvironment();
        var content = OpenTip("WWW", new string('W', 200), out var window);
        Assert.True(content.Bounds.Width <= EntityToolTipContent.MaxContentWidth + .5);
        Assert.True(content.NoteBlock!.TextLayout.TextLines.Count > 1);
        Assert.All(content.NoteBlock.TextLayout.TextLines, l => Assert.True(l.Width <= content.NoteBlock.Bounds.Width + .5));
        window.Close();
    }

    [Fact]
    public void AVeryLongNoteShowsTwelveLinesEndingInAnEllipsis()
    {
        using var environment = new DesktopControlEnvironment();
        string note = string.Join("\n", Enumerable.Range(1, 40).Select(i => "Line " + i));
        var content = OpenTip("A", note, out var window);
        var block = content.NoteBlock!;
        Assert.Equal(EntityToolTipContent.MaxNoteLines, block.TextLayout.TextLines.Count);
        Assert.EndsWith("\u2026", block.ShownText);
        Assert.StartsWith("Line 1\nLine 2", block.ShownText);
        double lineHeight = block.TextLayout.TextLines[0].Height;
        Assert.True(block.Bounds.Height <= EntityToolTipContent.MaxNoteLines * lineHeight + 1);
        // Only the preview is limited: the stored note and the content's note are complete.
        Assert.Equal(note, content.Note);
        Assert.Equal(note, block.Text);
        window.Close();
    }

    [Fact]
    public void AModelRowTooltipIsReusedWhileItsIdentifierAndNoteStay()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(("A", NoteText), ("B", null)), () => { });
        var window = Show(editor, out var view);
        var tip = ToolTip.GetTip(Row(view, NotedId));
        Assert.IsType<EntityToolTipContent>(tip);
        foreach (var row in view.GetVisualDescendants().OfType<OverviewTableRow>()) row.InvalidateMeasure();
        Layout(window);
        Assert.Same(tip, ToolTip.GetTip(Row(view, NotedId)));
        window.Close();
    }

    [Fact]
    public void AModelRowTooltipFollowsRenameRemovalAndUndo()
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(Document(("A", NoteText), ("B", null)), () => { });
        var window = Show(editor, out var view);
        Assert.True(editor.EditSupport(NotedId));
        editor.SupportDraft!.NameText = "Z";
        Assert.True(editor.ConfirmSupport());
        Layout(window);
        Assert.Equal(("Z", NoteText), Tip(Row(view, NotedId)));
        Assert.True(editor.EditSupport(NotedId));
        editor.SupportDraft!.NoteText = "";
        Assert.True(editor.ConfirmSupport());
        Layout(window);
        Assert.Null(Tip(Row(view, NotedId)));
        Assert.True(editor.Undo());
        Layout(window);
        Assert.Equal(("Z", NoteText), Tip(Row(view, NotedId)));
        Assert.True(editor.Undo());
        Layout(window);
        Assert.Equal(("A", NoteText), Tip(Row(view, NotedId)));
        window.Close();
    }

    [Fact]
    public void AClippedIdentifierWithoutANoteShowsItsFullNameOnly()
    {
        using var environment = new DesktopControlEnvironment();
        string legacy = "Legacy support with a very long committed name for a narrow panel";
        var editor = new EditorViewModel(Document((legacy, null), ("B", null)), () => { });
        var window = Show(editor, out var view, 1100);
        var cell = SupportTable(view).GetVisualDescendants().OfType<OverviewEntityName>().Single(c => c.Text == legacy);
        Assert.Contains(cell.TextLayout.TextLines, l => l.HasCollapsed);
        Assert.Equal((legacy, (string?)null), Tip(Row(view, NotedId)));
        Assert.Null(Tip(Row(view, PlainId)));
        window.Close();
    }

    // ---- Canvas tooltip lifecycle ------------------------------------------------------------------------------

    private static (EditorViewModel Editor, EditorView View, Window Window, BeamEditorSurface Surface, Control Pane) Canvas(
        EditorDocument? document = null)
    {
        var editor = new EditorViewModel(document ?? Document(("A", NoteText), ("B", null)), () => { });
        var window = Show(editor, out var view);
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        return (editor, view, window, surface, surface.FindControl<Control>("BeamPane")!);
    }

    /// <summary>
    /// Raises the window's Deactivated event. The test platform does not report activation changes, so the event's
    /// own delegate is invoked, exactly as the window does when its platform reports the deactivation.
    /// </summary>
    private static void Deactivate(Window window)
    {
        var field = typeof(WindowBase).GetField(nameof(WindowBase.Deactivated),
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        ((EventHandler?)field.GetValue(window))!.Invoke(window, EventArgs.Empty);
    }

    private static void AssertClosed(BeamEditorSurface surface, Control pane)
    {
        Assert.Null(surface.NoteToolTipEntityId);
        Assert.Null(surface.NoteToolTipContent);
        Assert.False(ToolTip.GetIsOpen(pane));
        Assert.Null(ToolTip.GetTip(pane));
    }

    private static void AssertShown(BeamEditorSurface surface, Control pane, Guid id)
    {
        Assert.Equal(id, surface.NoteToolTipEntityId);
        Assert.True(ToolTip.GetIsOpen(pane));
        Assert.Same(surface.NoteToolTipContent, ToolTip.GetTip(pane));
    }

    [Fact]
    public void DeactivatingTheWindowClosesTheCanvasTooltipEvenWhenDraftsArePreserved()
    {
        using var environment = new DesktopControlEnvironment();
        var (editor, _, window, surface, pane) = Canvas();
        Move(surface, window, LabelPoint(surface, window, NotedId));
        AssertShown(surface, pane, NotedId);
        editor.IsMainMenuOpen = true;
        Assert.True(editor.PreserveDrafts);
        Deactivate(window);
        Dispatcher.UIThread.RunJobs();
        AssertClosed(surface, pane);
        editor.IsMainMenuOpen = false;
        // A later valid hover opens it again.
        Move(surface, window, LabelPoint(surface, window, NotedId));
        AssertShown(surface, pane, NotedId);
        window.Close();
    }

    [Fact]
    public void AFrozenEditorClosesTheCanvasTooltip()
    {
        using var environment = new DesktopControlEnvironment();
        var (editor, _, window, surface, pane) = Canvas();
        Move(surface, window, LabelPoint(surface, window, NotedId));
        AssertShown(surface, pane, NotedId);
        editor.Session.SetFrozen(true);
        Dispatcher.UIThread.RunJobs();
        AssertClosed(surface, pane);
        Move(surface, window, LabelPoint(surface, window, NotedId));
        AssertClosed(surface, pane);
        editor.Session.SetFrozen(false);
        Move(surface, window, LabelPoint(surface, window, NotedId));
        AssertShown(surface, pane, NotedId);
        window.Close();
    }

    [Fact]
    public void ResizingTheDrawingClosesTheCanvasTooltip()
    {
        using var environment = new DesktopControlEnvironment();
        var (editor, _, window, surface, pane) = Canvas();
        Move(surface, window, LabelPoint(surface, window, NotedId));
        AssertShown(surface, pane, NotedId);
        var before = pane.Bounds;
        // Closing the model panel widens the drawing.
        editor.IsModelPanelOpen = false;
        Layout(window);
        Assert.True(pane.Bounds != before, $"{before} -> {pane.Bounds}");
        AssertClosed(surface, pane);
        window.Close();
    }

    [Fact]
    public void ALabelMovingAwayFromAStationaryPointerClosesTheCanvasTooltip()
    {
        using var environment = new DesktopControlEnvironment();
        var (editor, _, window, surface, pane) = Canvas(Document(("A", NoteText), ("B", null), ("C", null)));
        // Move the noted support, then return it by Undo while the pointer rests on its label.
        Assert.True(editor.BeginSupportDrag(NotedId));
        editor.UpdateSupportDrag(M(.9));
        Assert.True(editor.EndSupportDrag());
        Assert.True(editor.ConfirmSupport());
        Layout(window);
        Move(surface, window, LabelPoint(surface, window, NotedId));
        AssertShown(surface, pane, NotedId);
        Assert.True(editor.Undo());
        Layout(window);
        Assert.Equal(NoteText, editor.Document.Supports.Single(x => x.Id == NotedId).Note);
        AssertClosed(surface, pane);
        window.Close();
    }

    [Fact]
    public void AnAmbiguousLabelShowsNoIndividualNote()
    {
        using var environment = new DesktopControlEnvironment();
        var material = new Material("Steel", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6), MaterialStrengthType.Re);
        var other = Guid.NewGuid();
        var document = new EditorDocument(M(3), material, new RectangleSectionGeometry(M(.1), M(.2)), SectionAxisDesignation.Y,
            [new EditorSupport(NotedId, M(0), SupportType.Fixed, "A") { Note = NoteText },
                new EditorSupport(other, M(3), SupportType.Spring, "S", new SpringData(TranslationalStiffness.FromNewtonsPerMeter(2e6), null)) { Note = "other" },
                new EditorSupport(PlainId, M(3), SupportType.Spring, "R", new SpringData(null, RotationalStiffness.FromNewtonMetersPerRadian(3e6))) { Note = "third" }]);
        var (_, _, window, surface, pane) = Canvas(document);
        var scene = surface.FindControl<BeamCanvas>("TechnicalCanvas")!.Scene!;
        var shared = scene.Annotations.First(a => a.EntityIds.Count > 1 || scene.HitTestLabelEntities(a.Bounds.Center.X, a.Bounds.Center.Y).Count > 1);
        Move(surface, window, surface.FindControl<Control>("BeamPane")!.TranslatePoint(shared.Bounds.Center, window)!.Value);
        AssertClosed(surface, pane);
        window.Close();
    }

    [Fact]
    public void HoverRefreshesKeepTheCanvasTooltipAndAnIndependentCloseAllowsReopening()
    {
        using var environment = new DesktopControlEnvironment();
        var (editor, _, window, surface, pane) = Canvas();
        var point = LabelPoint(surface, window, NotedId);
        Move(surface, window, point);
        var content = surface.NoteToolTipContent;
        Assert.NotNull(content);
        // Hover highlighting rebuilds the scene; the tooltip and its content stay.
        editor.HoverSupport(NotedId);
        Layout(window);
        Move(surface, window, point + new Point(.5, 0));
        Layout(window);
        AssertShown(surface, pane, NotedId);
        Assert.Same(content, surface.NoteToolTipContent);
        // Avalonia closing the tooltip on its own resets the state, so the next hover opens it again.
        ToolTip.SetIsOpen(pane, false);
        AssertClosed(surface, pane);
        Move(surface, window, point);
        AssertShown(surface, pane, NotedId);
        window.Close();
    }

    // ---- Column allocation -------------------------------------------------------------------------------------

    [Fact]
    public void AWrappingValueWrapsBeforeTheNameIsShortened()
    {
        // 200 DIP, two gaps of 12, a 30 DIP name, a value 120 DIP natural and 60 DIP when wrapped, an 80 DIP position.
        var layout = OverviewTableScope.Allocate("NVV", 1, 200, [30, 120, 80], [30, 60, 80], 120);
        Assert.Equal(30, layout.Widths[0]);
        Assert.True(layout.Widths[1] >= 60, $"{layout.Widths[1]}");
        Assert.True(layout.Widths[2] >= 80, $"{layout.Widths[2]}");
        Assert.True(layout.Lefts[2] + layout.Widths[2] <= 200);
        Assert.False(layout.IsOverflow);
        Assert.True(layout.WrapLimit >= 60);
    }

    public static TheoryData<string, int> RoleCases => new()
    {
        { "NTV", 1 }, { "NTV", -1 }, { "NVV", 1 }, { "NVV", -1 }, { "NVVV", -1 }, { "NVVV", 2 },
    };

    [Theory, MemberData(nameof(RoleCases))]
    public void EveryWidthKeepsTheColumnsNonnegativeAndInsideTheRow(string roles, int wrap)
    {
        int n = roles.Length;
        var natural = Enumerable.Range(0, n).Select(c => c == 0 ? 30.0 : 60 + 25 * c).ToArray();
        var minimum = natural.Select((w, c) => c == wrap ? Math.Ceiling(w / 3) : w).ToArray();
        double needed = natural.Sum() + OverviewTableScope.Gap * (n - 1);
        for (double width = 0; width <= 2 * needed; width += 0.5)
        {
            var layout = OverviewTableScope.Allocate(roles, wrap, width, natural, minimum, natural[Math.Max(wrap, 0)]);
            for (int c = 0; c < n; c++)
            {
                Assert.True(layout.Widths[c] >= 0 && layout.Lefts[c] >= 0, $"{roles} at {width}: column {c}");
                Assert.Equal(Math.Floor(layout.Widths[c]), layout.Widths[c]);
                Assert.True(layout.Lefts[c] + layout.Widths[c] <= Math.Floor(width) + 1e-9, $"{roles} at {width}: column {c} ends outside");
                if (c > 0) Assert.True(layout.Lefts[c] >= layout.Lefts[c - 1] + layout.Widths[c - 1], $"{roles} at {width}: overlap");
            }
            double required = Enumerable.Range(1, n - 1).Sum(c => minimum[c]) + OverviewTableScope.Gap * (n - 1);
            // Whenever the minimums fit, every value keeps its minimum and the name its full width as far as it fits.
            if (Math.Floor(width) >= required)
            {
                Assert.False(layout.IsOverflow);
                for (int c = 1; c < n; c++) Assert.True(layout.Widths[c] >= minimum[c], $"{roles} at {width}: column {c}");
                Assert.Equal(Math.Min(natural[0], Math.Floor(width) - required), layout.Widths[0]);
            }
            else Assert.True(layout.IsOverflow);
        }
    }

    [Fact]
    public void ARowNarrowerThanItsGapsClosesThemWithoutNegativeColumns()
    {
        var layout = OverviewTableScope.Allocate("NVVV", -1, 10, [30, 80, 80, 80], [30, 80, 80, 80], 0);
        Assert.True(layout.IsOverflow);
        Assert.All(layout.Widths, w => Assert.True(w >= 0));
        Assert.True(layout.Lefts[^1] + layout.Widths[^1] <= 10);
        var empty = OverviewTableScope.Allocate("NVV", 1, 0, [30, 120, 80], [30, 60, 80], 120);
        Assert.All(empty.Widths, w => Assert.Equal(0, w));
        Assert.All(empty.Lefts, l => Assert.Equal(0, l));
    }

    private static ItemsControl Named(EditorView view, string name) => view.GetVisualDescendants().OfType<ModelPanelView>().Single()
        .FindControl<ItemsControl>(name)!;

    private static EditorDocument WideValues()
    {
        var material = new Material("Steel", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6), MaterialStrengthType.Re,
            MassDensity.FromKilogramsPerCubicMeter(7850), null);
        int count = 12;
        double length = 123.45;
        var segments = Enumerable.Range(0, count).Select(i => new EditorSegment(material,
            new RectangleSectionGeometry(M(.3), M(.6 + .01 * i)), SectionAxisDesignation.Y));
        return new EditorDocument(M(length), Enumerable.Range(1, count - 1).Select(i => M(length * i / count)), segments,
            [new EditorSupport(Guid.NewGuid(), M(0), SupportType.Fixed, "WWW"),
                new EditorSupport(Guid.NewGuid(), M(61.725), SupportType.Pinned, "III"),
                new EditorSupport(Guid.NewGuid(), M(61.725), SupportType.Spring, "F12",
                    new SpringData(null, RotationalStiffness.FromNewtonMetersPerRadian(123456789))),
                new EditorSupport(Guid.NewGuid(), M(length), SupportType.Roller, "M")],
            [new EditorPointForce(Guid.NewGuid(), M(30.0125), Force.FromNewtons(-1234567.8), "F1"),
                new EditorPointMoment(Guid.NewGuid(), M(111.175), Moment.FromNewtonMeters(987654.3), "M1")],
            new(nextForceNumber: 2, nextDistributedLoadNumber: 2),
            [new EditorDistributedLoad(Guid.NewGuid(), M(1.2345), M(111.11), ForcePerLength.FromNewtonsPerMeter(-12345678.9),
                ForcePerLength.FromNewtonsPerMeter(-98765432.1), "q1")],
            new(Guid.NewGuid(), true));
    }

    /// <summary>Every overview table row in the view: cells inside the row, in column order, without overlap.</summary>
    private static void AssertTables(EditorView view)
    {
        var rows = view.GetVisualDescendants().OfType<OverviewTableRow>().Where(r => r.IsEffectivelyVisible && r.Bounds.Width > 0).ToArray();
        Assert.NotEmpty(rows);
        foreach (var row in rows)
        {
            // Complete content is required wherever the measured minimum widths fit; only an overflowing table shortens.
            bool expectComplete = !OverviewTableRow.GetScope(row)!.IsOverflow;
            var cells = row.Children.Where(c => c.IsVisible && OverviewTableRow.GetRow(c) == 0)
                .OrderBy(c => OverviewTableRow.GetColumn(c)).ToArray();
            foreach (var cell in row.Children.Where(c => c.IsVisible))
            {
                Assert.True(cell.Bounds.Left >= -.01 && cell.Bounds.Width >= 0, $"cell at {cell.Bounds}");
                Assert.True(cell.Bounds.Right <= row.Bounds.Width + .5, $"cell ends outside its row: {cell.Bounds} in {row.Bounds.Width}");
            }
            for (int i = 1; i < cells.Length; i++)
                if (OverviewTableRow.GetColumn(cells[i]) != OverviewTableRow.GetColumn(cells[i - 1]))
                    Assert.True(cells[i].Bounds.Left >= cells[i - 1].Bounds.Right - .01, "cells overlap");
            foreach (var text in cells.OfType<TextBlock>())
            {
                bool shortened = text.TextLayout.TextLines.Any(l => l.HasCollapsed);
                if (text is OverviewEntityName name)
                {
                    // A valid identifier stays whole whenever the measured minimum widths permit it.
                    if (expectComplete && (name.Text ?? "").Length <= 3) Assert.False(shortened, $"'{name.Text}' is shortened");
                    continue;
                }
                if (shortened)
                {
                    // Unavoidable clipping is explicit and names the complete value.
                    Assert.False(expectComplete, $"'{text.Text}' is shortened");
                    Assert.Equal(TextTrimming.CharacterEllipsis, text.TextTrimming);
                    Assert.NotNull(ToolTip.GetTip(text));
                }
                else if (expectComplete)
                {
                    Assert.True(text.TextLayout.Width <= text.Bounds.Width + .5, $"'{text.Text}' is clipped");
                    Assert.Null(ToolTip.GetTip(text));
                }
            }
        }
    }

    [Theory]
    [InlineData(1100)] [InlineData(1250)] [InlineData(2400)]
    public void WideValuesAndValidNamesStayCompleteAtSupportedWidths(double width)
    {
        using var environment = new DesktopControlEnvironment();
        var editor = new EditorViewModel(WideValues(), () => { });
        var window = Show(editor, out var view, width);
        // The test data reaches the paths it is meant for: a wrapped range, spring details and a combined name.
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("supportDetail") && t.IsEffectivelyVisible);
        Assert.Contains(view.GetVisualDescendants().OfType<OverviewEntityName>(), n => n.Text == "g12");
        AssertTables(view);
        var scopes = view.GetVisualDescendants().OfType<OverviewTableRow>().Where(r => r.IsEffectivelyVisible)
            .Select(r => OverviewTableRow.GetScope(r)!).Distinct().ToArray();
        // The wrapping intensity range really wraps at the narrower widths.
        var ranges = Named(view, "DistributedLoadTable").GetVisualDescendants().OfType<TechnicalTextBlock>()
            .Where(t => OverviewTableRow.GetColumn(t) == 1).ToArray();
        Assert.NotEmpty(ranges);
        if (width < 2000) Assert.Contains(ranges, t => t.TextLayout.TextLines.Count > 1);
        // A wide window restores every table to complete content.
        if (width >= 2000) Assert.All(scopes, scope => Assert.False(scope.IsOverflow, string.Join(",", scope.Widths)));
        window.Close();
    }

    [Fact]
    public void AnImpossiblyNarrowTableShortensExplicitlyAndRestoresWhenWidened()
    {
        using var environment = new DesktopControlEnvironment();
        var scope = new OverviewTableScope { Roles = "NVV", WrapColumn = 1 };
        var name = new OverviewEntityName { Text = "WWW" };
        var value = new TechnicalTextBlock { Text = SpanDraft.Desktop.Presentation.TechnicalLineBreaks.Protect("−123 456 789 kN … −987 654 321 kN"), TextWrapping = TextWrapping.Wrap };
        var position = new TechnicalTextBlock { Text = SpanDraft.Desktop.Presentation.TechnicalLineBreaks.Protect("1 111.1 m"), TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap };
        OverviewTableRow.SetColumn(value, 1); OverviewTableRow.SetColumn(position, 2);
        var row = new OverviewTableRow { Children = { name, value, position } };
        OverviewTableRow.SetScope(row, scope);
        var host = new Border { Child = row, Width = 60, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var window = new Window { Content = host, Width = 600, Height = 200 };
        window.Show();
        void Settle() { for (int i = 0; i < 3; i++) { row.InvalidateMeasure(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); } }
        Settle();
        Assert.True(scope.IsOverflow);
        foreach (var cell in new Control[] { name, value, position })
        {
            Assert.True(cell.Bounds.Width >= 0 && cell.Bounds.Right <= row.Bounds.Width + .5);
        }
        Assert.Equal(TextTrimming.CharacterEllipsis, position.TextTrimming);
        Assert.Equal("1 111.1 m", ToolTip.GetTip(position));
        Assert.Contains(value.TextLayout.TextLines, l => l.HasCollapsed);
        Assert.NotNull(ToolTip.GetTip(value));
        // Wide enough again: the cells return to their own style and show their complete values.
        host.Width = 560;
        Settle();
        Assert.False(scope.IsOverflow);
        Assert.Equal(TextTrimming.None, position.TextTrimming);
        Assert.Equal(TextWrapping.Wrap, value.TextWrapping);
        Assert.Null(ToolTip.GetTip(position));
        Assert.Null(ToolTip.GetTip(value));
        Assert.DoesNotContain(name.TextLayout.TextLines, l => l.HasCollapsed);
        Assert.True(value.TextLayout.Width <= value.Bounds.Width + .5);
        // A transition back and forth settles to the same columns.
        var widths = scope.Widths.ToArray();
        host.Width = 60; Settle(); host.Width = 560; Settle();
        Assert.Equal(widths, scope.Widths);
        window.Close();
    }

    [Fact]
    public void ShortenedValueTooltipTracksChangesAndRestoresOriginalValues()
    {
        using var environment = new DesktopControlEnvironment();
        var scope = new OverviewTableScope { Roles = "NVV" };
        var name = new OverviewEntityName { Text = "N" };
        var value = new TechnicalTextBlock { Text = SpanDraft.Desktop.Presentation.TechnicalLineBreaks.Protect("123 456.7 kN"),
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.WordEllipsis };
        ToolTip.SetTip(value, "Original tooltip");
        var position = new TextBlock { Text = "987654321 m" };
        OverviewTableRow.SetColumn(value, 1); OverviewTableRow.SetColumn(position, 2);
        var row = new OverviewTableRow { Children = { name, value, position } };
        OverviewTableRow.SetScope(row, scope);
        var host = new Border { Child = row, Width = 60, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var window = new Window { Content = host, Width = 600, Height = 200 };
        window.Show();
        void Settle() { for (int i = 0; i < 3; i++) { window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); } }
        Settle();
        Assert.True(scope.IsOverflow);
        Assert.Equal(TextWrapping.NoWrap, value.TextWrapping);
        Assert.Equal(TextTrimming.CharacterEllipsis, value.TextTrimming);
        Assert.Equal("123 456.7 kN", ToolTip.GetTip(value));

        value.Text = SpanDraft.Desktop.Presentation.TechnicalLineBreaks.Protect("765 432.1 kN");
        row.InvalidateMeasure();
        Settle();
        Assert.True(scope.IsOverflow);
        Assert.Equal(TextWrapping.NoWrap, value.TextWrapping);
        Assert.Equal(TextTrimming.CharacterEllipsis, value.TextTrimming);
        Assert.Equal("765 432.1 kN", ToolTip.GetTip(value));

        host.Width = 560;
        Settle();
        Assert.False(scope.IsOverflow);
        Assert.Equal(TextWrapping.Wrap, value.TextWrapping);
        Assert.Equal(TextTrimming.WordEllipsis, value.TextTrimming);
        Assert.Equal("Original tooltip", ToolTip.GetTip(value));

        host.Width = 60;
        Settle();
        Assert.True(scope.IsOverflow);
        Assert.Equal(TextTrimming.CharacterEllipsis, value.TextTrimming);
        Assert.Equal("765 432.1 kN", ToolTip.GetTip(value));
        window.Close();
    }

    [Fact]
    public void NameHeadingIsShortenedWhenValuesFitAndRestoredWhenWidened()
    {
        using var environment = new DesktopControlEnvironment();
        var scope = new OverviewTableScope { Roles = "NVV" };
        var heading = new TextBlock { Text = "Complete heading", TextWrapping = TextWrapping.Wrap };
        var name = new OverviewEntityName { Text = "N" };
        var first = new TextBlock { Text = "12345678" };
        var second = new TextBlock { Text = "87654321" };
        const double nameWidth = 20;
        OverviewTableRow.SetColumn(first, 1); OverviewTableRow.SetColumn(second, 2);
        var header = new OverviewTableRow { IsHeader = true, Children = { heading } };
        var row = new OverviewTableRow { Children = { name, first, second } };
        OverviewTableRow.SetScope(header, scope); OverviewTableRow.SetScope(row, scope);
        var host = new StackPanel { Width = 560,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Children = { header, row } };
        var window = new Window { Content = host, Width = 600, Height = 200 };
        window.Show();
        void Settle() { for (int i = 0; i < 3; i++) { header.InvalidateMeasure(); row.InvalidateMeasure(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); } }
        Settle();
        heading.Measure(Size.Infinity); first.Measure(Size.Infinity); second.Measure(Size.Infinity);
        double naturalHeading = Math.Ceiling(heading.DesiredSize.Width);
        double firstWidth = Math.Ceiling(first.DesiredSize.Width);
        double secondWidth = Math.Ceiling(second.DesiredSize.Width);
        Assert.True(naturalHeading > nameWidth);
        host.Width = firstWidth + secondWidth + 2 * OverviewTableScope.Gap + nameWidth;
        Settle();
        Assert.False(scope.IsOverflow);
        Assert.Equal(nameWidth, scope.Widths[0]);
        Assert.True(scope.Widths[0] < naturalHeading);
        Assert.Equal(firstWidth, scope.Widths[1]);
        Assert.Equal(secondWidth, scope.Widths[2]);
        Assert.Equal(TextTrimming.CharacterEllipsis, heading.TextTrimming);
        Assert.Equal(TextWrapping.NoWrap, heading.TextWrapping);
        Assert.Contains(heading.TextLayout.TextLines, line => line.HasCollapsed);
        Assert.True(heading.TextLayout.Width <= scope.Widths[0] + .5);
        Assert.Equal("Complete heading", ToolTip.GetTip(heading));
        Assert.True(heading.Bounds.Right <= first.Bounds.Left);
        Assert.True(name.Bounds.Right <= first.Bounds.Left);
        Assert.True(first.Bounds.Right <= second.Bounds.Left);
        Assert.Equal(TextTrimming.None, first.TextTrimming);
        Assert.Equal(TextTrimming.None, second.TextTrimming);

        host.Width = 560;
        Settle();
        Assert.False(scope.IsOverflow);
        Assert.Equal(TextWrapping.Wrap, heading.TextWrapping);
        Assert.Equal(TextTrimming.None, heading.TextTrimming);
        Assert.Null(ToolTip.GetTip(heading));
        Assert.DoesNotContain(heading.TextLayout.TextLines, line => line.HasCollapsed);
        window.Close();
    }
}
