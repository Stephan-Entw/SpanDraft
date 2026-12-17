using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using SpanDraft.Analysis;
using SpanDraft.Core.Supports;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Layout;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class DesktopNavigationTests
{
    [Theory]
    [InlineData("de-DE", 1100, 650)]
    [InlineData("en-US", 1250, 800)]
    [InlineData("de-DE", 1600, 900)]
    public void OverviewNameButtonsCenterShortCaptionsInAllThreeTables(string culture, double width, double height)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var state = ProjectTestSupport.State();
        Assert.True(model.Editor!.Session.Commit(new(state.Document with { Length = Length.FromMeters(1) }, state.Presentation)));
        Layout(window, width, height);
        var overview = window;
        AssertTables(overview);
    }

    [Theory]
    [InlineData("de-DE", false)]
    [InlineData("en-US", false)]
    [InlineData("de-DE", true)]
    [InlineData("en-US", true)]
    public void OverviewNamesOpenExistingEditorsByIdWithoutCommittingAndPreserveRepeatedClickBuffers(string culture, bool keyboard)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        int analyses = 0;
        var model = new MainWindowViewModel(beam => { analyses++; return BeamAnalysis.Analyze(beam); }); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var state = ProjectTestSupport.State();
        Assert.True(model.Editor!.Session.Commit(new(state.Document with { Length = Length.FromMeters(1) }, state.Presentation)));
        var editor = model.Editor;
        editor.Session.MarkSaved(editor.Session.CurrentRevision, ProjectTestSupport.TestPath("overview-test.spandraft"));
        Layout(window);
        var overview = window;
        var surface = Assert.Single(window.GetVisualDescendants().OfType<BeamEditorSurface>());
        var revision = editor.Session.CurrentRevision;
        var projection = editor.Overview;
        int historyCount = editor.Session.UndoHistory.Count;
        int initialAnalyses = analyses;
        // Results are calculated, never edited: their table has no buttons.
        Assert.NotEmpty(TableRows(overview, "ReactionTable").Where(r => !r.IsHeader));
        Assert.Empty(Named<ItemsControl>(overview, "ReactionTable")!.GetVisualDescendants().OfType<Button>());
        foreach (string tableName in new[] { "SupportTable", "ForceTable", "MomentTable", "DistributedLoadTable" })
        {
            var buttons = Named<ItemsControl>(overview, tableName)!.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.NotEmpty(buttons);
            foreach (var button in buttons)
            {
                Guid id = ((ProjectOverviewItem)button.DataContext!).Id;
                ActivateName(button, window, keyboard);
                object draft;
                if (editor.Document.Supports.Any(s => s.Id == id))
                {
                    draft = editor.SupportDraft!;
                    Assert.Equal(id, editor.SupportDraft!.OriginalId);
                    Assert.True(surface.FindControl<Popup>("SupportPopup")!.IsOpen);
                    editor.SupportDraft.PositionText = "-";
                    Assert.False(editor.ConfirmSupport());
                }
                else if (editor.Document.Loads.Any(l => l.Id == id))
                {
                    draft = editor.LoadDraft!;
                    Assert.Equal(id, editor.LoadDraft!.OriginalId);
                    Assert.True(surface.FindControl<Popup>("LoadPopup")!.IsOpen);
                    editor.LoadDraft.ValueText = "-";
                    Assert.False(editor.ConfirmLoad());
                }
                else
                {
                    draft = editor.DistributedLoadDraft!;
                    Assert.Equal(id, editor.DistributedLoadDraft!.OriginalId);
                    Assert.True(surface.FindControl<Popup>("DistributedLoadPopup")!.IsOpen);
                    editor.DistributedLoadDraft.StartIntensityText = "-";
                    Assert.False(editor.ConfirmDistributedLoad());
                }
                ActivateName(button, window, keyboard);
                Assert.Same(draft, (object?)editor.SupportDraft ?? (object?)editor.LoadDraft ?? editor.DistributedLoadDraft);
                Assert.Equal("-", editor.SupportDraft?.PositionText ?? editor.LoadDraft?.ValueText ?? editor.DistributedLoadDraft?.StartIntensityText);
                Assert.Same(revision, editor.Session.CurrentRevision);
                Assert.Same(projection, editor.Overview);
                Assert.Equal(historyCount, editor.Session.UndoHistory.Count);
                Assert.Equal(initialAnalyses, analyses);
                Assert.False(editor.Session.IsDirty);
            }
        }
        editor.CancelEditorInteraction();
    }

    [Fact]
    public void OverviewNameActivationCancelsPlacementButRespectsBusyAndPreservedDrafts()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var state = ProjectTestSupport.State();
        Assert.True(model.Editor!.Session.Commit(new(state.Document with { Length = Length.FromMeters(1) }, state.Presentation)));
        Layout(window);
        var editor = model.Editor;
        var overview = window;
        var button = Named<ItemsControl>(overview, "SupportTable")!.GetVisualDescendants().OfType<Button>().First();
        var revision = editor.Session.CurrentRevision;
        editor.ToggleDistributedLoadTool();
        editor.HoverDistributedLoadPlacement(Length.FromMillimeters(250));
        Assert.True(editor.PlaceDistributedLoadEndpoint());
        ActivateName(button, window, false);
        Assert.Equal(ProjectTestSupport.SupportId, editor.SupportDraft!.OriginalId);
        Assert.Equal(DistributedLoadInteraction.Neutral, editor.DistributedLoadState);
        var draft = editor.SupportDraft;
        draft.PositionText = "-";
        var other = Named<ItemsControl>(overview, "ForceTable")!.GetVisualDescendants().OfType<Button>().First();
        editor.IsMainMenuOpen = true;
        other.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Same(draft, editor.SupportDraft);
        editor.IsMainMenuOpen = false;
        editor.Session.SetBusy(true);
        Assert.False(other.IsEnabled);
        other.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Same(draft, editor.SupportDraft);
        editor.Session.SetBusy(false);
        Assert.True(other.IsEnabled);
        ActivateName(other, window, true);
        Assert.Null(editor.SupportDraft);
        Assert.NotNull(editor.LoadDraft);
        Assert.Same(revision, editor.Session.CurrentRevision);
        editor.CancelEditorInteraction();
    }

    [Fact]
    public void ResultRowsAreDisplayOnlyAndOpenNoEditor()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var state = ProjectTestSupport.State();
        // Two supports of different type at the same station are valid outside the interactive placement path.
        var supports = state.Document.Supports;
        Assert.True(model.Editor!.Session.Commit(new(
            (state.Document with { Length = Length.FromMeters(1) }).WithSupports(
                [supports[0], supports[1], supports[2] with { Position = supports[1].Position }]), state.Presentation)));
        Layout(window);
        var editor = model.Editor;
        var overview = window;
        var rows = TableRows(overview, "ReactionTable").Where(r => !r.IsHeader).ToArray();
        Assert.Equal(editor.Document.Supports.Count - 1, rows.Length);
        var revision = editor.Session.CurrentRevision;
        Assert.Contains(rows, r => ((ProjectOverviewReaction)r.DataContext!).Name == "B + C");

        foreach (var row in rows)
        {
            // Display only: a row box without a button, no focus, the arrow cursor, and a tooltip only for a shortened name.
            var box = ResultRow(row);
            Assert.Null(box.Cursor);
            var caption = row.Children.OfType<OverviewEntityName>().Single();
            Assert.False(Assert.Single(caption.TextLayout.TextLines).HasCollapsed);
            Assert.Null(ToolTip.GetTip(box));
            // Neither a press nor Enter on a result row opens an editor.
            var point = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
            var pointer = new Pointer(1, PointerType.Mouse, true);
            caption.RaiseEvent(new PointerPressedEventArgs(caption, pointer, window, point, 0,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
            caption.RaiseEvent(new PointerReleasedEventArgs(caption, pointer, window, point, 1,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            pointer.Capture(null);
            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Assert.Null(editor.SupportDraft);
            Assert.False(editor.IsSupportFlyoutVisible);
        }
        Assert.Same(revision, editor.Session.CurrentRevision);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void OverviewEntryUsesExistingRenameCommitAndHistoryAnalysisSemantics(string culture)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        int analyses = 0;
        var model = new MainWindowViewModel(beam => { analyses++; return BeamAnalysis.Analyze(beam); }); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var state = ProjectTestSupport.State();
        Assert.True(model.Editor!.Session.Commit(new(state.Document with { Length = Length.FromMeters(1) }, state.Presentation)));
        Layout(window);
        var editor = model.Editor;
        var overview = window;
        var support = Named<ItemsControl>(overview, "SupportTable")!.GetVisualDescendants().OfType<Button>().First();
        int initialAnalyses = analyses;
        ActivateName(support, window, true);
        editor.SupportDraft!.NameText = "Rsp";
        Assert.True(editor.ConfirmSupport());
        Assert.Equal(initialAnalyses, analyses);
        Assert.Equal("Rsp", editor.Overview.Reactions.Single(r => r.Id == ProjectTestSupport.SupportId).Name);
        Assert.True(editor.Undo());
        Assert.Equal("A", editor.Overview.Supports.Single(s => s.Id == ProjectTestSupport.SupportId).Name);
        Assert.True(editor.Redo());
        Assert.Equal(initialAnalyses, analyses);
        Layout(window);
        // The results show the new name; they open no editor.
        var reaction = TableRows(overview, "ReactionTable").Where(r => !r.IsHeader)
            .Single(r => ((ProjectOverviewReaction)r.DataContext!).Id == ProjectTestSupport.SupportId);
        Assert.Equal("Rsp", reaction.Children.OfType<OverviewEntityName>().Single().Text);
        ResultRow(reaction);
        var force = Named<ItemsControl>(overview, "ForceTable")!.GetVisualDescendants().OfType<Button>()
            .Single(b => editor.Document.Loads.Any(l => l.Id == ((ProjectOverviewItem)b.DataContext!).Id && l.Kind == PointLoadKind.Force));
        ActivateName(force, window, true);
        Guid forceId = editor.LoadDraft!.OriginalId!.Value;
        double originalValue = editor.Document.Loads.Single(l => l.Id == forceId).Value;
        editor.LoadDraft.ValueText = "-2000";
        Assert.True(editor.ConfirmLoad());
        Assert.Equal(initialAnalyses + 1, analyses);
        Assert.Equal(-2000, editor.Document.Loads.Single(l => l.Id == forceId).Value);
        Assert.True(editor.Undo());
        Assert.Equal(initialAnalyses + 2, analyses);
        Assert.Equal(originalValue, editor.Document.Loads.Single(l => l.Id == forceId).Value);
        Assert.True(editor.Redo());
        Assert.Equal(initialAnalyses + 3, analyses);
        Assert.Equal(-2000, editor.Document.Loads.Single(l => l.Id == forceId).Value);
        editor.CancelEditorInteraction();
    }

    private static void ActivateName(Button button, Window window, bool keyboard)
    {
        if (keyboard)
        {
            button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            return;
        }
        // The press lands on the row's last cell, away from the name: the whole row is the button.
        var row = Assert.IsType<OverviewTableRow>(button.Content);
        var source = row.Children.OfType<TextBlock>().Where(t => OverviewTableRow.GetRow(t) == 0).MaxBy(OverviewTableRow.GetColumn)!;
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        var pointer = new Pointer(1, PointerType.Mouse, true);
        var editor = (EditorViewModel)button.GetVisualAncestors().OfType<EditorView>().Single().DataContext!;
        var previousDraft = (object?)editor.SupportDraft ?? (object?)editor.LoadDraft ?? editor.DistributedLoadDraft;
        source.RaiseEvent(new PointerPressedEventArgs(source, pointer, window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        // The window's outside-press handler must let the name action retain its buffers.
        Assert.Same(previousDraft, (object?)editor.SupportDraft ?? (object?)editor.LoadDraft ?? editor.DistributedLoadDraft);
        source.RaiseEvent(new PointerReleasedEventArgs(source, pointer, window, point, 1,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
        pointer.Capture(null);
        // The hidden native root has no mouse hit testing, so dispatch the resulting
        // Click explicitly after testing the real routed pointer events.
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    [Fact]
    public void SetupAllowsClearedDataContextDuringDetachment()
    {
        using var environment = new DesktopControlEnvironment();
        var view = new ProjectSetupView();
        view.DataContext = null;
        Assert.Empty(view.Cards());
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void CreateReplacesSetupWithCompleteEditorThroughWindowContentBinding(string culture)
    {
        using var environment = new DesktopControlEnvironment();
        var previousCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            int analyses = 0;
            var model = new MainWindowViewModel(beam => { analyses++; return BeamAnalysis.Analyze(beam); }); model.NewCommand.Execute(null);
            // Build the real window/XAML, but never show it or run startup recovery.
            var window = new MainWindow { DataContext = model };
            Layout(window);
            Assert.Single(window.GetVisualDescendants().OfType<ProjectSetupView>());
            var host = window.FindControl<ContentControl>("WorkspacePage")!;
            var overlay = window.FindControl<ContentControl>("SetupHost")!;
            Assert.Same(model.Setup, overlay.Content);
            Assert.Same(model.StartPage, host.Content);
            Assert.False(host.IsEffectivelyEnabled);

            ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
            Layout(window);

            var editor = Assert.IsType<EditorViewModel>(model.CurrentViewModel);
            Assert.Same(editor, model.Editor);
            Assert.Same(editor.Session, model.Session);
            Assert.Same(editor, host.Content);
            Assert.True(host.IsEffectivelyEnabled);
            Assert.Null(overlay.Content);
            Assert.Empty(window.GetVisualDescendants().OfType<ProjectSetupView>());
            var view = Assert.Single(window.GetVisualDescendants().OfType<EditorView>());
            Assert.Same(editor, view.DataContext);
            Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0);
            Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
            var overview = view;
            Assert.Same(editor, overview.DataContext);
            var canvas = Assert.Single(view.GetVisualDescendants().OfType<BeamCanvas>());
            Assert.NotNull(canvas.Scene);
            Assert.True(canvas.Bounds.Width > 0 && canvas.Bounds.Height > 0);
            Assert.Equal(11, view.GetVisualDescendants().OfType<ToggleButton>().Count(b => b.Command is not null));
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == editor.Presentation.StatusText);
            AssertSingleSegmentActions(view);
            var properties = window.FindControl<MenuItem>("ProjectPropertiesMenuItem")!;
            Assert.Same(editor.ChangeProjectCommand, properties.Command);
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => !b.IsEnabled);
            Assert.True(editor.Session.IsDirty);
            Assert.Empty(editor.Session.UndoHistory);
            Assert.Equal(Strings.Untitled + "* — " + Strings.ApplicationTitle, window.Title);
            Assert.Equal(1, analyses);

            // Editing the project uses the same setup; cancelling must restore the editor too.
            var revision = editor.Session.CurrentRevision;
            if (culture == "de-DE")
            {
                editor.ForceToolCommand.Execute(null);
                Assert.True(editor.IsForceTool);
            }
            else
            {
                editor.DimensionLength.Begin(); editor.DimensionLength.Text = "9000";
                Assert.True(editor.DimensionLength.IsEditing);
            }
            properties.Command!.Execute(null);
            Assert.False(editor.IsForceTool);
            Assert.Null(editor.LoadDraft);
            Assert.False(editor.DimensionLength.IsEditing);
            Assert.Same(revision, editor.Session.CurrentRevision);
            Layout(window);
            Assert.Single(window.GetVisualDescendants().OfType<ProjectSetupView>());
            Assert.Same(view, Assert.Single(window.GetVisualDescendants().OfType<EditorView>()));
            Assert.False(view.IsEffectivelyEnabled);
            Assert.Same(model.Setup, overlay.Content);
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(),
                b => Equals(b.Content, culture == "de-DE" ? "Übernehmen" : "Apply"));
            Assert.Equal(culture == "de-DE" ? "Rückgängig" : "Undo", window.FindControl<MenuItem>("UndoMenuItem")!.Header);
            model.Setup.CancelCommand.Execute(null);
            Layout(window);
            Assert.Same(editor, host.Content);
            Assert.True(host.IsEffectivelyEnabled);
            Assert.Null(overlay.Content);
            Assert.Same(revision, editor.Session.CurrentRevision);
            Assert.Single(window.GetVisualDescendants().OfType<BeamCanvas>());
            Assert.Equal(1, analyses);
        }
        finally { CultureInfo.CurrentUICulture = previousCulture; }
    }

    [Theory]
    [InlineData("de-DE", 1100, 650)]
    [InlineData("en-US", 1250, 800)]
    [InlineData("de-DE", 1600, 900)]
    [InlineData("de-DE", 2400, 900)]
    public void WorkspaceKeepsToolbarIndependentAndOverviewScrollableAtSupportedSizes(string culture, double width, double height)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var state = ProjectTestSupport.State();
        var loads = Enumerable.Range(1, 35).Select(i => (EditorPointLoad)new EditorPointForce(Guid.NewGuid(),
            Length.FromMillimeters(500), Force.FromNewtons(-i), "Long committed load name " + i));
        var material = MaterialTestEntries.Entry(new string('W', 120));
        var document = state.Document.WithLoads(loads) with { Length = Length.FromMeters(1), Material = material };
        Assert.True(model.Editor!.Session.Commit(new(document, state.Presentation)));
        Assert.True(model.Editor.Presentation.IsSuccess, model.Editor.Presentation.StatusText);
        Layout(window, width, height);
        var view = Assert.Single(window.GetVisualDescendants().OfType<EditorView>());
        var overview = view;
        var rail = view.FindControl<Border>("ToolRail")!;
        var statusBar = view.FindControl<Border>("StatusBar")!;
        var workspace = view.FindControl<Grid>("EditorWorkspace")!;
        var editorScroll = view.FindControl<ScrollViewer>("EditorScroll")!;
        var modelPanel = Assert.Single(view.GetVisualDescendants().OfType<ModelPanelView>());
        var resultsHost = view.FindControl<Grid>("ResultsPanelHost")!;
        var modelScroll = modelPanel.FindControl<ScrollViewer>("ModelScroll")!;
        var canvas = Assert.Single(view.GetVisualDescendants().OfType<BeamCanvas>());
        Assert.Equal(view.Bounds.Width, statusBar.Bounds.Width);
        Assert.Equal(workspace.Bounds.Bottom, statusBar.Bounds.Top);
        Assert.True(editorScroll.Bounds.Width > resultsHost.Bounds.Width);
        // Spec §2 column widths; the results panel collapses to its strip only when the drawing would fall below its minimum.
        bool narrow = width - EditorViewModel.RailColumnWidth - EditorViewModel.OpenModelPanelWidth(width)
            - EditorViewModel.OpenResultsPanelWidth(width) < EditorViewModel.MinimumDrawingWidth;
        Assert.Equal(narrow ? EditorViewModel.CollapsedPanelWidth
            : EditorViewModel.OpenResultsPanelWidth(width), resultsHost.Bounds.Width, 1.0);
        Assert.Equal(editorScroll.TranslatePoint(new(editorScroll.Bounds.Width, 0), view)!.Value.X, resultsHost.TranslatePoint(default, view)!.Value.X, 0.5);
        Assert.True(canvas.Bounds.Width > 0 && canvas.Bounds.Height > 0);
        Assert.Equal(11, rail.GetVisualDescendants().OfType<ToggleButton>().Count(b => b.Command is not null));
        Assert.True(modelScroll.Extent.Height > modelScroll.Viewport.Height);
        Assert.Equal(ScrollBarVisibility.Disabled, modelScroll.HorizontalScrollBarVisibility);
        var editorOffset = editorScroll.Offset;
        modelScroll.Offset = new Vector(0, 100);
        Assert.True(modelScroll.Offset.Y > 0);
        Assert.Equal(editorOffset, editorScroll.Offset);
        Assert.Contains(overview.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Long committed load name 35");
        Assert.True(Named<ModelGroup>(overview, "ReactionsGroup")!.IsVisible || Named<ModelGroup>(overview, "ReactionForcesGroup")!.IsVisible);
        Assert.True(Named<StackPanel>(overview, "IndicatorsPanel")!.IsVisible);
        Assert.Null(Named<TextBlock>(overview, "AnalysisStatus"));
        Assert.False(view.FindControl<Grid>("ResultStatus")!.IsVisible);
        AssertTables(overview);
        // The group's title is in its header; the group's content is the project block.
        var projectText = Named<ModelGroup>(overview, "BeamGroup")!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);
        Assert.Contains(culture == "de-DE" ? "Balkenmodell" : "Beam model", projectText);
        // The one segment is a block of its own: its heading and one description that wraps like text and is never shortened.
        var title = overview.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "SegmentBlockTitle");
        var materialDescription = overview.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "SegmentBlockDescription");
        Assert.Equal(Strings.SegmentSelected.Replace("{0}", "1"), title.Text);
        Assert.Equal(material.Name + " (1.4567) · UNS Example · AISI Shop", model.Editor.Overview.Material);
        // The description wraps between words, never between a number and its unit.
        Assert.Equal(TechnicalLineBreaks.JoinUnits(model.Editor.Overview.Segments[0].Section + " · " + model.Editor.Overview.Material), materialDescription.Text);
        Assert.Equal(TextWrapping.Wrap, materialDescription.TextWrapping);
        Assert.Equal(TextTrimming.None, materialDescription.TextTrimming);
        Assert.True(materialDescription.TextLayout.TextLines.Count > 1);
        Assert.All(materialDescription.TextLayout.TextLines, line => Assert.False(line.HasCollapsed));
        Assert.True(materialDescription.Bounds.Height >= materialDescription.TextLayout.Height);
        Assert.True(modelScroll.Extent.Width <= modelScroll.Viewport.Width);
        var materialBounds = new Rect(materialDescription.TranslatePoint(default, modelPanel)!.Value, materialDescription.Bounds.Size);
        Assert.True(new Rect(modelPanel.Bounds.Size).Contains(materialBounds));
        var projectBlock = Named<Grid>(overview, "ProjectBlock")!;
        var rowButtons = projectBlock.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.True(Assert.Single(rowButtons, b => b.Name != "RowMenu").Focusable);
        Assert.True(Assert.Single(rowButtons, b => b.Name == "RowMenu").Focusable);
        Assert.Empty(projectBlock.ColumnDefinitions);
        // The block uses the full width of the side bar: there is no position column.
        Assert.True(materialDescription.TranslatePoint(new Point(materialDescription.Bounds.Width, 0), projectBlock)!.Value.X >= projectBlock.Bounds.Width - 1);
        Assert.DoesNotContain(overview.GetVisualDescendants().OfType<TextBlock>(),
            t => t.Text == Strings.Section || t.Text == Strings.Material);
        // Dense annotations increase the model's existing minimum height and overflow vertically.
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        var axis = surface.FindControl<CoordinateAxisPane>("CoordinateAxis")!;
        Assert.True(editorScroll.Extent.Height > editorScroll.Viewport.Height);
        Assert.True(canvas.Bounds.Height >= canvas.Scene!.MinimumPaneHeight);
        Assert.Equal(canvas.Bounds.Bottom, axis.Bounds.Top);

        Assert.True(model.Editor.Session.Commit(new(model.Editor.Document.WithSupports([]), model.Editor.EditorPresentation)));
        Layout(window, width, height);
        Assert.All(new[] { "ReactionsGroup", "ReactionForcesGroup", "ReactionMomentsGroup" }, name => Assert.False(Named<ModelGroup>(overview, name)!.IsVisible));
        Assert.False(Named<StackPanel>(overview, "IndicatorsPanel")!.IsVisible);
        Assert.False(Named<StackPanel>(overview, "IndicatorsSection")!.IsVisible);
        Assert.Null(Named<TextBlock>(overview, "AnalysisStatus"));
        var status = view.FindControl<TextBlock>("AnalysisStatus")!;
        Assert.True(view.FindControl<Grid>("ResultStatus")!.IsVisible);
        Assert.True(status.IsVisible);
        Assert.Equal(model.Editor.Presentation.StatusText, status.Text);
        Assert.Contains(overview.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Long committed load name 35");
    }

    [Theory]
    [InlineData("de-DE", 1100, 650)]
    [InlineData("en-US", 1250, 800)]
    [InlineData("de-DE", 1600, 900)]
    public void ModelAndAxisStayAtTopWithDiagramsBelowAndOnlyWidthDrivenGeometryChanges(
        string culture, double width, double height)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var document = new EditorDocument(Length.FromMillimeters(1000), ProjectTemplates.Material, ProjectTemplates.Section,
            [new(Guid.NewGuid(), Length.FromMillimeters(0), SupportType.Fixed, "A")],
            [new EditorPointForce(Guid.NewGuid(), Length.FromMillimeters(500), Force.FromNewtons(-13300), "F1")]);
        Assert.True(model.Editor!.Session.Commit(new(document, new())));
        Layout(window, width, height);
        var view = Assert.Single(window.GetVisualDescendants().OfType<EditorView>());
        var surface = Assert.Single(view.GetVisualDescendants().OfType<BeamEditorSurface>());
        var pane = surface.FindControl<Grid>("BeamPane")!;
        var canvas = surface.FindControl<BeamCanvas>("TechnicalCanvas")!;
        var axis = surface.FindControl<CoordinateAxisPane>("CoordinateAxis")!;
        var diagrams = view.FindControl<ScrollViewer>("DiagramScroll")!;
        var scroll = view.FindControl<ScrollViewer>("EditorScroll")!;
        Assert.Equal(0, surface.Bounds.Top);
        Assert.Equal(pane.Bounds.Bottom, axis.Bounds.Top);
        var divider = view.FindControl<Border>("ResultsDivider")!;
        Assert.Equal(scroll.Bounds.Bottom, divider.Bounds.Top);
        Assert.Equal(divider.Bounds.Bottom, diagrams.Bounds.Top);
        Assert.True(pane.Bounds.Height >= SchematicMetrics.MinimumBeamPaneHeight);
        Assert.Equal(canvas.Scene!.MinimumPaneHeight, pane.Bounds.Height);
        Assert.True(canvas.Scene!.Frame.Viewport.BeamY > 0);
        Assert.Equal(canvas.Scene.RequiredBelowBeamSpace, pane.Bounds.Height - canvas.Scene.Frame.Viewport.BeamY);
        Assert.True(canvas.Scene.RequiredBelowBeamSpace >= SchematicMetrics.BelowBeamSpace);
        Assert.Equal(8, CoordinateAxisLayout.AxisY);
        double supportToAxisGap = axis.Bounds.Top + CoordinateAxisLayout.AxisY -
            canvas.Scene.Annotations.Where(a => a.IsSupport).Max(a => a.Bounds.Bottom);
        Assert.InRange(supportToAxisGap, 8, 12);
        Assert.All(canvas.Scene.Annotations, label =>
        {
            Assert.True(label.Bounds.Top >= 0);
            Assert.True(label.Bounds.Bottom <= pane.Bounds.Height);
        });
        Assert.True(axis.Bounds.Bottom <= scroll.Viewport.Height);
        Assert.True(diagrams.Bounds.Height > 200);
        Assert.Equal(3, view.GetVisualDescendants().OfType<ResultDiagram>().Count());
        Assert.Equal(ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
        var frame = canvas.Scene.Frame;
        Assert.Equal(culture == "de-DE" ? "F1 = −13\u202f300 N" : "F1 = −13\u202f300 N",
            canvas.Scene.Annotations.Single(a => !a.IsSupport).Text);
        double axisTop = axis.Bounds.Top;
        double diagramHeight = diagrams.Bounds.Height;
        double viewportWidth = scroll.Viewport.Width;
        Layout(window, width, height + 200);
        if (scroll.Viewport.Width == viewportWidth)
        {
            Assert.Same(frame.Layout, canvas.Scene.Frame.Layout);
            Assert.Equal(frame.Viewport, canvas.Scene.Frame.Viewport);
        }
        else
        {
            // Removing the last scrollbar gutter returns its width to both viewports.
            Assert.True(scroll.Viewport.Width > viewportWidth);
            Assert.Equal(scroll.Bounds.Width, scroll.Viewport.Width);
            Assert.Equal(scroll.Viewport.Width, diagrams.Viewport.Width);
            Assert.Equal(scroll.Viewport.Width, surface.Bounds.Width);
            Assert.All(view.GetVisualDescendants().OfType<ResultDiagram>(), diagram =>
                Assert.Same(surface.StationLayout, diagram.Projection!.StationLayout));
            frame = canvas.Scene.Frame;
        }
        Assert.Equal(axisTop, axis.Bounds.Top);
        Assert.Equal(diagramHeight + 200, diagrams.Bounds.Height);

        // The existing length editor reserves only axis space, without moving the model.
        model.Editor.DimensionLength.Begin();
        Layout(window, width, height + 200);
        Assert.Same(frame.Layout, axis.StationLayout);
        Assert.Equal(frame.Viewport, canvas.Scene.Frame.Viewport);
        Assert.Equal(axisTop, axis.Bounds.Top);
        model.Editor.DimensionLength.Text = "invalid";
        Assert.False(model.Editor.DimensionLength.Confirm());
        Layout(window, width, height + 200);
        Assert.Equal(frame.Viewport, canvas.Scene.Frame.Viewport);
        Assert.Equal(axisTop, axis.Bounds.Top);
    }

    [Fact]
    public void ManualAnnotationOverflowRemainsVisibleAndResetRestoresTheFixedLowerSpace()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var load = new EditorPointForce(Guid.NewGuid(), Length.FromMillimeters(500), Force.FromNewtons(-1000), "F1");
        var document = new EditorDocument(Length.FromMillimeters(1000), ProjectTemplates.Material, ProjectTemplates.Section,
            [new(Guid.NewGuid(), Length.FromMillimeters(0), SupportType.Fixed, "A")], [load]);
        Assert.True(model.Editor!.Session.Commit(new(document, new())));
        Layout(window);
        var canvas = Assert.Single(window.GetVisualDescendants().OfType<BeamCanvas>());
        var initial = canvas.Scene!.Frame;
        var overview = model.Editor.Overview;
        foreach (double dy in new[] { -600d, 600d })
        {
            model.Editor.SetAnnotationOffset(load.Id, new(0, dy));
            Layout(window);
            Assert.Same(initial.Layout, canvas.Scene!.Frame.Layout);
            Assert.Same(overview, model.Editor.Overview);
            Assert.Equal(dy, model.Editor.EditorPresentation.AnnotationOffsets[load.Id].Dy);
            Assert.All(canvas.Scene.Annotations, label =>
            {
                Assert.True(label.Bounds.Top >= 0);
                Assert.True(label.Bounds.Bottom <= canvas.Scene.Frame.Viewport.Height);
            });
            if (dy < 0)
                Assert.Equal(initial.Viewport.BelowBeamSpace, canvas.Scene.Frame.Viewport.BelowBeamSpace, 10);
            else
                Assert.True(canvas.Scene.Frame.Viewport.BelowBeamSpace > initial.Viewport.BelowBeamSpace);
        }
        model.Editor.SetAnnotationOffset(load.Id, new(0, 0));
        Layout(window);
        Assert.Same(initial.Layout, canvas.Scene!.Frame.Layout);
        Assert.Equal(initial.Viewport, canvas.Scene.Frame.Viewport);
    }

    [Fact]
    public void VerticalOverflowAndScrollingPreserveHorizontalGeometryAndSidebarOffset()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        Assert.True(model.Editor!.Session.Commit(ProjectTestSupport.State()));
        Assert.True(model.Editor.Presentation.IsSuccess, model.Editor.Presentation.StatusText);
        Layout(window);
        var view = Assert.Single(window.GetVisualDescendants().OfType<EditorView>());
        var editorScroll = view.FindControl<ScrollViewer>("EditorScroll")!;
        var scroll = view.FindControl<ScrollViewer>("DiagramScroll")!;
        var canvas = Assert.Single(view.GetVisualDescendants().OfType<BeamCanvas>());
        var axis = Assert.Single(view.GetVisualDescendants().OfType<CoordinateAxisPane>());
        var overview = view;
        var sidebarScroll = Named<ScrollViewer>(overview, "ResultsScroll")!;
        var frame = canvas.Scene!.Frame;
        double axisTop = axis.Bounds.Top;
        Assert.True(editorScroll.Extent.Height <= editorScroll.Viewport.Height);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        Assert.Equal(frame.Viewport, canvas.Scene.Frame.Viewport);
        Assert.Same(frame.Layout, canvas.Scene.Frame.Layout);
        Assert.Same(frame.Layout, axis.StationLayout);
        Assert.Equal(axisTop, axis.Bounds.Top);
        var sidebarOffset = sidebarScroll.Offset;
        var editorOffset = editorScroll.Offset;
        double requestedOffset = Math.Min(100, scroll.Extent.Height - scroll.Viewport.Height);
        scroll.Offset = new Vector(0, requestedOffset);
        Layout(window);
        Assert.Equal(requestedOffset, scroll.Offset.Y);
        Assert.Equal(editorOffset, editorScroll.Offset);
        Assert.Equal(sidebarOffset, sidebarScroll.Offset);
        Assert.Equal(frame.Viewport, canvas.Scene.Frame.Viewport);
        Assert.Same(frame.Layout, canvas.Scene.Frame.Layout);
        Assert.Equal(axisTop, axis.Bounds.Top);
    }

    [Theory]
    [InlineData("de-DE", 0)] [InlineData("en-US", 0)]
    [InlineData("de-DE", 1)] [InlineData("en-US", 1)]
    [InlineData("de-DE", 2)] [InlineData("en-US", 2)]
    [InlineData("de-DE", 3)] [InlineData("en-US", 3)]
    [InlineData("de-DE", 4)] [InlineData("en-US", 4)]
    public void EmptyLoadSectionsHideTheirEntireLayout(string culture, int group)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var state = ProjectTestSupport.State();
        var doc = state.Document;
        doc = doc.WithLoads(group == 4 ? doc.Loads : doc.Loads.Where(l =>
            group == 1 && l.Kind == PointLoadKind.Force || group == 2 && l.Kind == PointLoadKind.Moment));
        doc = doc.WithDistributedLoads(group is 3 or 4 ? doc.DistributedLoads : []);
        Assert.True(model.Editor!.Session.Commit(new(doc, state.Presentation)));
        Layout(window);
        var overview = window;
        var sections = new[] { ("ForceSection", group is 1 or 4), ("MomentSection", group is 2 or 4),
            ("DistributedLoadGroup", group is 3 or 4) };
        var visible = new List<Control>();
        foreach (var (name, expected) in sections)
        {
            var section = Named<Control>(overview, name)!;
            Assert.Equal(expected, section.IsVisible);
            if (expected) visible.Add(section);
            else Assert.Equal(0, section.Bounds.Height);
        }
        foreach (var pair in visible.Zip(visible.Skip(1)))
            Assert.True(pair.First.Bounds.Bottom <= pair.Second.Bounds.Top);
    }

    [Fact]
    public void EmptyEntityTablesHideTheirHeadersAndLeaveAnalysisStatusToResults()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        Layout(window);
        var overview = window;
        foreach (string tableName in new[] { "SupportTable", "ForceTable", "MomentTable", "DistributedLoadTable" })
        {
            var table = Named<ItemsControl>(overview, tableName)!;
            Assert.Equal(0, table.ItemCount);
            Assert.True(IsHiddenByItsSection(table), tableName + " is shown without entities");
        }
        Assert.All(new[] { "ReactionsGroup", "ReactionForcesGroup", "ReactionMomentsGroup" }, name => Assert.False(Named<ModelGroup>(overview, name)!.IsVisible));
        Assert.False(Named<StackPanel>(overview, "IndicatorsSection")!.IsVisible);
        Assert.Null(Named<TextBlock>(overview, "AnalysisStatus"));
        var view = Assert.Single(window.GetVisualDescendants().OfType<EditorView>());
        var status = view.FindControl<TextBlock>("AnalysisStatus")!;
        Assert.True(view.FindControl<Grid>("ResultStatus")!.IsVisible);
        Assert.True(status.IsVisible);
        Assert.Equal(model.Editor!.Presentation.StatusText, status.Text);
        AssertSingleSegmentActions(window);
    }

    [Theory]
    [InlineData("de-DE", 1300, 800)] [InlineData("en-US", 1300, 800)]
    [InlineData("de-DE", 1100, 650)] [InlineData("en-US", 1100, 650)]
    public void SpringDetailsListBelowTheMainTextInOneLine(string culture, double width, double height)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var editor = model.Editor!;
        Assert.True(editor.Session.Commit(new(SpringDocument(editor, shortNames: true), editor.Session.CurrentRevision.State.Presentation)));
        Layout(window, width, height);
        var overview = window;
        Assert.Equal(EditorViewModel.OpenModelPanelWidth(width), Assert.Single(window.GetVisualDescendants().OfType<ModelPanelView>()).Bounds.Width, 1.0);
        // The type of a spring may wrap by words in a narrow panel; everything else stays on one line.
        AssertTables(overview, wrapping: true);
        // The support table has its heading row and one row per support.
        var rows = TableRows(overview, "SupportTable").Where(r => !r.IsHeader).ToArray();
        Assert.Equal(6, rows.Length);
        foreach (var row in rows)
        {
            var item = Assert.IsType<ProjectOverviewItem>(row.DataContext);
            var type = row.Children.OfType<TextBlock>().Single(t => OverviewTableRow.GetColumn(t) == 1);
            var position = row.Children.OfType<TextBlock>().Single(t => OverviewTableRow.GetColumn(t) == 2);
            Assert.Equal(Plain(position.Text), Plain(item.Located));
            // A one-line position is centred on the main text, which may take two lines.
            Assert.Equal(type.Bounds.Top + type.Bounds.Height / 2, position.Bounds.Top + position.Bounds.Height / 2, 0.5);
            var details = row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("supportDetail")).ToArray();
            Assert.Equal(item.Details.Select(Plain), details.Select(d => Plain(d.Text)));
            var typeLeft = type.TranslatePoint(default, row)!.Value.X;
            // The main text is centred in its row, so its bounds are its own text box.
            double textBottom = type.Bounds.Bottom;
            var tops = details.Select(d => d.TranslatePoint(default, row)!.Value.Y).ToArray();
            for (int i = 0; i < details.Length; i++)
            {
                var detail = details[i];
                // The first detail line starts where the main text ends; the others follow it at one line pitch.
                var origin = detail.TranslatePoint(default, row)!.Value;
                Assert.Equal(typeLeft, origin.X, 0.5);
                if (i == 0) Assert.True(Math.Abs(textBottom - origin.Y) <= 0.5, $"{Plain(item.Name)}: first detail line at {origin.Y}, main text ends at {textBottom}");
                Assert.Single(detail.TextLayout.TextLines);
                Assert.True(origin.X + detail.TextLayout.Width <= row.Bounds.Width + 0.5,
                    $"'{Plain(detail.Text)}' is {origin.X + detail.TextLayout.Width:0.#} px wide from its start but the row is {row.Bounds.Width:0.#} px");
                // Numbers and units are joined: an ordinary space only follows "=" or "…".
                var shown = detail.Text ?? "";
                Assert.All(Enumerable.Range(0, shown.Length).Where(i => shown[i] == ' '),
                    j => Assert.True(j > 0 && shown[j - 1] is '=' or '…', $"'{Plain(shown)}' may break at {j}"));
            }
            // The detail lines follow one after another at the pitch of one line each.
            for (int i = 1; i < details.Length; i++) Assert.Equal(details[i - 1].Bounds.Height, tops[i] - tops[i - 1], 0.5);
        }
        // A shared caption longer than three characters is shortened with an ellipsis: its full name is in the tooltip.
        Assert.True(editor.Session.Commit(new(SpringDocument(editor), editor.Session.CurrentRevision.State.Presentation)));
        Layout(window, width, height);
        var shared = Assert.Single(TableRows(overview, "ReactionTable"),
            row => !row.IsHeader && row.DataContext is ProjectOverviewReaction { Id: null });
        var caption = shared.Children.OfType<OverviewEntityName>().Single();
        Assert.Equal("Wegfeder rechts + E", caption.Text);
        Assert.True(Assert.Single(caption.TextLayout.TextLines).HasCollapsed);
        Assert.Equal("Wegfeder rechts + E", ToolTip.GetTip(ResultRow(shared)));
    }

    [Fact]
    public void OverviewNameTooltipsFollowTheArrangedTextAndKeepFullAutomationNames()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        var window = new MainWindow { DataContext = model };
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var editor = model.Editor!;
        Assert.True(editor.Session.Commit(new(SpringDocument(editor), editor.Session.CurrentRevision.State.Presentation)));
        Layout(window);
        var overview = window;
        var buttons = Named<ItemsControl>(overview, "SupportTable")!.GetVisualDescendants().OfType<Button>().ToArray();

        AssertName("A", trimmed: false);
        AssertName("Kranbahnstütze links außen", trimmed: true);
        window.Close();

        // The row is the button: its tooltip names a shortened name in full, and a screen reader hears the whole row.
        void AssertName(string name, bool trimmed)
        {
            var button = Assert.Single(buttons, b => ((ProjectOverviewItem)b.DataContext!).Name == name);
            var item = (ProjectOverviewItem)button.DataContext!;
            var caption = button.GetVisualDescendants().OfType<OverviewEntityName>().Single();
            Assert.Equal(trimmed, Assert.Single(caption.TextLayout.TextLines).HasCollapsed);
            Assert.Equal(trimmed ? name : null, (ToolTip.GetTip(button) as EntityToolTipContent)?.Identifier);
            if (trimmed) Assert.Null(((EntityToolTipContent)ToolTip.GetTip(button)!).Note);
            Assert.Equal(name + ", " + item.Type + ", " + item.Position + " mm", AutomationProperties.GetName(button));
        }
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void OverviewTablesSettleOnOneLayoutAndWrapALongValueOnlyAfterItsEllipsis(string culture)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        var model = new MainWindowViewModel(); model.NewCommand.Execute(null);
        ProjectTestSupport.CompleteSetup(model); model.Setup.ApplyCommand.Execute(null);
        var editor = model.Editor!;
        Assert.True(editor.Session.Commit(new(SpringDocument(editor, longLinearLoad: true), editor.Session.CurrentRevision.State.Presentation)));
        // An unrealistically long linear load forces the wrapping path in the fixed panel width.
        var view = new StackPanel { Width = 320, Children = { new ModelPanelView { DataContext = editor }, new ResultsPanelView { DataContext = editor } } };
        var window = new Window { Content = view, Width = 320, Height = 600 };
        window.Show();
        for (int pass = 0; pass < 3; pass++) { window.Measure(new Size(320, 600)); window.Arrange(new Rect(0, 0, 320, 600)); window.UpdateLayout(); }
        var linear = TableRows(view, "DistributedLoadTable").Where(r => !r.IsHeader).Single(r => ((ProjectOverviewItem)r.DataContext!).Name == "q1");
        var value = linear.Children.OfType<TextBlock>().Single(t => OverviewTableRow.GetColumn(t) == 1);
        Assert.Equal(2, value.TextLayout.TextLines.Count);
        Assert.Equal(value.Text!.IndexOf("… ", StringComparison.Ordinal) + 2, value.TextLayout.TextLines[1].FirstTextSourceIndex);
        AssertTables(view, wrapping: true);
        // A layout that a row's own report changes again would never settle: after a full relayout every row is valid
        // and every cell stays where it was.
        var rows = view.GetVisualDescendants().OfType<OverviewTableRow>().Where(r => r.IsEffectivelyVisible).ToArray();
        Assert.True(rows.Length > 10);
        var before = rows.SelectMany(r => r.Children).Select(c => c.Bounds).ToArray();
        foreach (var row in rows) row.InvalidateMeasure();
        window.UpdateLayout();
        Assert.All(rows, row => Assert.True(row.IsMeasureValid && row.IsArrangeValid));
        Assert.Equal(before, rows.SelectMany(r => r.Children).Select(c => c.Bounds).ToArray());
        window.Close();
    }

    // Automatic names are at most three characters long; shortNames uses such names for the two springs and the roller.
    private static EditorDocument SpringDocument(EditorViewModel editor, bool longLinearLoad = false, bool shortNames = false)
    {
        var current = editor.Session.CurrentRevision.State; var segment = current.Document.Segments[0];
        Length Mm(double mm) => Length.FromMeters(mm / 1000);
        var rotation = SpanDraft.Core.Units.RotationalStiffness.FromNewtonMetersPerRadian(2.35e7);
        var translation = SpanDraft.Core.Units.TranslationalStiffness.FromNewtonsPerMeter(2.5e6);
        return new EditorDocument(Mm(12000), segment.Material, segment.Section, SpanDraft.Core.Sections.SectionAxisDesignation.Y,
            [new(Guid.NewGuid(), Mm(0), SupportType.Fixed, "A"),
                new(Guid.NewGuid(), Mm(6000), SupportType.Pinned, "B"),
                new(Guid.NewGuid(), Mm(9000), SupportType.Spring, "C", new(null, rotation, true)),
                new(Guid.NewGuid(), Mm(12000), SupportType.Spring, shortNames ? "D" : "Wegfeder rechts", new(translation)),
                new(Guid.NewGuid(), Mm(12000), SupportType.Spring, "E", new(null, rotation)),
                new(Guid.NewGuid(), Mm(3000), SupportType.Roller, shortNames ? "R" : "Kranbahnstütze links außen")],
            [new EditorPointForce(Guid.NewGuid(), Mm(2000), Force.FromNewtons(-4500), "F1")], current.Document.NamingState,
            [new(Guid.NewGuid(), Mm(10000), Mm(11500), ForcePerLength.FromNewtonsPerMeter(longLinearLoad ? -1234500 : -2000),
                ForcePerLength.FromNewtonsPerMeter(longLinearLoad ? -2345600 : -6000), "q1")]);
    }

    private static string? Plain(string? text) => text?.Replace(TechnicalLineBreaks.NoBreakSpace, ' ').Replace(TechnicalLineBreaks.WordJoiner.ToString(), "");

    // An empty list is hidden by its group or section. A hidden group is not attached to the visual tree, so the
    // logical tree decides.
    private static bool IsHiddenByItsSection(Control list) =>
        list.GetLogicalAncestors().TakeWhile(a => a is not UserControl).OfType<Control>().Any(c => !c.IsVisible);

    // The model panel's only button is its collapse control; entities are not buttons in an empty model.
    private static void AssertSingleSegmentActions(Visual root)
    {
        var buttons = ModelPanelButtons(root);
        Assert.Single(buttons, b => b.Name != "RowMenu");
        var menu = Assert.IsType<MenuFlyout>(Assert.Single(buttons, b => b.Name == "RowMenu").Flyout);
        Assert.False(Assert.IsType<MenuItem>(menu.Items[4]).Command!.CanExecute(null));
    }

    private static Button[] ModelPanelButtons(Visual root) =>
        root.GetVisualDescendants().OfType<ModelPanelView>().Single().GetVisualDescendants().OfType<Button>()
            .Where(b => b.Name is not ("ModelPanelCollapseButton" or "PART_Header" or "PART_Action")).ToArray();

    // The model and results panels are separate views; this finds a named control in whichever one hosts it.
    private static T? Named<T>(Visual root, string name) where T : class =>
        root.GetSelfAndVisualDescendants().OfType<UserControl>().Where(c => c is ModelPanelView or ResultsPanelView)
            .Select(c => c.FindControl<Control>(name)).OfType<T>().FirstOrDefault();

    // A results table has a heading row beside its list; the model panel's lists have none (concept §3).
    private static OverviewTableRow[] TableRows(Control overview, string table)
    {
        var items = Named<ItemsControl>(overview, table)!;
        var headers = ((StackPanel)items.Parent!).Children.OfType<OverviewTableRow>().Where(r => r.IsHeader).ToArray();
        return headers.Concat(items.GetVisualDescendants().OfType<OverviewTableRow>()).ToArray();
    }

    // An entity row of the model panel is the content of one button: a click anywhere in the row opens the entity.
    private static Button RowButton(OverviewTableRow row)
    {
        var button = Assert.IsType<Button>(row.Parent);
        Assert.Same(row, button.Content);
        Assert.Contains("overviewEntityAction", button.Classes);
        return button;
    }

    // A results row is display only: no button anywhere in it, only a row box with a light hover.
    private static Border ResultRow(OverviewTableRow row)
    {
        var box = Assert.IsType<Border>(row.Parent);
        Assert.Contains("resultRow", box.Classes);
        Assert.Empty(box.GetSelfAndVisualAncestors().TakeWhile(a => a is not ItemsControl).OfType<Button>());
        Assert.Empty(row.GetVisualDescendants().OfType<Button>());
        Assert.False(box.Focusable);
        return box;
    }

    private static readonly string[] ResultTables = ["ReactionTable", "ReactionForceTable", "ReactionMomentTable", "MomentReleaseResultTable"];

    /// <summary>
    /// The model panel's lists have no heading rows; the results tables keep theirs.
    /// Every table lays out its columns by their roles: the name column is as wide as its heading or its names, but no
    /// wider than a three-character name; a text column starts right after the name and takes the free width; values are
    /// right-aligned, and in a table without a text column they share the free width equally. Neighbouring columns are
    /// one gap apart, and the outer columns sit flush with the table edges.
    /// </summary>
    private static void AssertTables(Control overview, bool wrapping = false)
    {
        var tables = new[] { ("SupportTable", "NTV"), ("MomentReleaseTable", "NTV"), ("ForceTable", "NVV"), ("MomentTable", "NVV"),
            ("DistributedLoadTable", "NVV"), ("SelfWeightTable", "NVV"), ("ReactionTable", "NVVV"), ("ReactionForceTable", "NVVV"),
            ("ReactionMomentTable", "NVV"), ("MomentReleaseResultTable", "NVVV") };
        var scopes = new List<OverviewTableScope>();
        foreach (var (name, roles) in tables)
        {
            var items = Named<ItemsControl>(overview, name)!;
            if (items.ItemCount == 0) { Assert.True(IsHiddenByItsSection(items), $"{name} is shown without entities"); continue; }
            // The installed-geometry tables share their rows with the planar one; only one of them is shown.
            if (name is "ReactionTable" or "ReactionForceTable" or "ReactionMomentTable" && IsHiddenByItsSection(items)) continue;
            Assert.False(IsHiddenByItsSection(items), $"{name} is hidden");
            var all = TableRows(overview, name);
            bool isResult = ResultTables.Contains(name);
            var header = all.SingleOrDefault(r => r.IsHeader); var rows = all.Where(r => !r.IsHeader).ToArray();
            Assert.Equal(isResult, header is not null);
            Assert.Equal(items.ItemCount, rows.Length);
            var scope = OverviewTableRow.GetScope(rows[0])!;
            Assert.All(all, r => Assert.Same(scope, OverviewTableRow.GetScope(r)));
            scopes.Add(scope);
            Assert.Equal(roles, scope.Roles);
            int columns = roles.Length;
            double tableWidth = rows[0].Bounds.Width;
            Assert.All(all, r => Assert.Equal(tableWidth, r.Bounds.Width, 0.5));
            var lefts = new double[columns]; var widths = new double[columns]; var widest = new double[columns];
            var headings = header?.Children.OfType<TextBlock>().ToArray() ?? [];
            if (isResult) Assert.Equal(columns, headings.Length);
            for (int c = 0; c < columns; c++)
            {
                var cells = rows.SelectMany(r => r.Children.Where(x => x.IsVisible && OverviewTableRow.GetRow(x) == 0 && OverviewTableRow.GetColumn(x) == c)).ToArray();
                Assert.NotEmpty(cells);
                lefts[c] = cells[0].Bounds.X; widths[c] = cells[0].Bounds.Width;
                foreach (var heading in headings.Where(h => OverviewTableRow.GetColumn(h) == c))
                {
                    // The heading names the column on one line and is part of it.
                    Assert.Single(heading.TextLayout.TextLines);
                    Assert.Equal(lefts[c], heading.Bounds.X, 0.5);
                    Assert.Equal(widths[c], heading.Bounds.Width, 0.5);
                    Assert.True(heading.TextLayout.Width <= widths[c] + 0.5, $"{name}: heading '{heading.Text}' is clipped");
                    widest[c] = heading.TextLayout.Width;
                }
                foreach (var cell in cells)
                {
                    // One column box for the whole table.
                    Assert.Equal(lefts[c], cell.Bounds.X, 0.5);
                    Assert.Equal(widths[c], cell.Bounds.Width, 0.5);
                    foreach (var text in Texts(cell))
                    {
                        // Only the name column shortens, and only a name longer than three characters.
                        bool shortened = text.TextLayout.TextLines.Any(l => l.HasCollapsed);
                        Assert.True(!shortened || roles[c] == 'N', $"{name}: '{Plain(text.Text)}' is shortened");
                        if (shortened) Assert.True((text.Text ?? "").Length > 3, $"{name}: '{text.Text}' is shortened");
                        if (!shortened) widest[c] = Math.Max(widest[c], text.TextLayout.Width);
                        bool mayWrap = wrapping && c == scope.WrapColumn;
                        if (!mayWrap) Assert.True(text.TextLayout.TextLines.Count == 1, $"{name}: '{Plain(text.Text)}' wraps");
                        Assert.True(text.TextLayout.Width <= cell.Bounds.Width + 0.5, $"{name}: '{Plain(text.Text)}' is clipped");
                        // Numbers and units are joined: an ordinary space only follows "=" or "…".
                        var shown = text.Text ?? "";
                        if (roles[c] == 'V' || text.Classes.Contains("supportDetail"))
                            Assert.All(Enumerable.Range(0, shown.Length).Where(i => shown[i] == ' '),
                                i => Assert.True(i > 0 && shown[i - 1] is '=' or '…', $"{name}: '{Plain(shown)}' may break at {i}"));
                        // Values end at the column's right edge; names and text start at its left edge.
                        Assert.Equal(roles[c] == 'V' ? TextAlignment.Right : TextAlignment.Left,
                            text.TextAlignment == TextAlignment.Right ? TextAlignment.Right : TextAlignment.Left);
                    }
                }
                foreach (var h in headings.Where(h => OverviewTableRow.GetColumn(h) == c))
                    Assert.Equal(roles[c] == 'V' ? TextAlignment.Right : TextAlignment.Left,
                        h.TextAlignment == TextAlignment.Right ? TextAlignment.Right : TextAlignment.Left);
            }
            Assert.Equal(0, lefts[0], 0.5);
            Assert.Equal(tableWidth, lefts[^1] + widths[^1], 0.5);
            // Neighbouring columns are one gap apart; the free width goes into the columns, never into the gaps.
            for (int c = 0; c + 1 < columns; c++) Assert.Equal(OverviewTableScope.Gap, lefts[c + 1] - lefts[c] - widths[c], 0.5);
            // The name column follows its heading and its names, up to three characters.
            Assert.All(headings.Where(h => OverviewTableRow.GetColumn(h) == 0), h => Assert.True(widths[0] >= h.TextLayout.Width - 0.5, $"{name}: name column"));
            bool shortenedNames = rows.Any(r => r.Children.OfType<OverviewEntityName>().Single().TextLayout.TextLines.Any(l => l.HasCollapsed));
            // Columns have whole-pixel widths, so a column may exceed its widest line by less than one pixel.
            if (!shortenedNames) Assert.True(widths[0] < widest[0] + 1.0, $"{name}: name column {widths[0]} is wider than its widest line {widest[0]}");
            int textColumn = roles.IndexOf('T');
            var values = Enumerable.Range(0, columns).Where(c => roles[c] == 'V').ToArray();
            if (textColumn >= 0)
            {
                // The values are as wide as their widest line; the text column takes the rest.
                foreach (int c in values) Assert.Equal(widest[c], widths[c], 1.0);
                if (!(wrapping && textColumn == scope.WrapColumn)) Assert.True(widths[textColumn] >= widest[textColumn] - 0.5);
            }
            else if (!(wrapping && values.Contains(scope.WrapColumn) && rows.Any(r => Texts(r.Children.Single(x => OverviewTableRow.GetRow(x) == 0
                         && OverviewTableRow.GetColumn(x) == scope.WrapColumn)).Any(t => t.TextLayout.TextLines.Count > 1))))
            {
                // Equal shares: every value column that is wider than its widest line has the same width.
                var shares = values.Where(c => widths[c] > widest[c] + 1.0).Select(c => widths[c]).ToArray();
                Assert.All(shares, w => Assert.Equal(shares[0], w, 1.0));
                Assert.All(values, c => Assert.True(widths[c] >= widest[c] - 0.5, $"{name}: column {c} is narrower than its line"));
                if (shares.Length > 0) Assert.All(values, c => Assert.True(widths[c] >= shares[0] - 1.0, $"{name}: column {c} is narrower than the share"));
            }
            foreach (var row in rows)
            {
                if (isResult) ResultRow(row); else RowButton(row);
                var caption = row.Children.OfType<OverviewEntityName>().Single();
                Assert.Equal(0, OverviewTableRow.GetColumn(caption));
            }
            // Concept §3: the model panel's position sits on the right in gray, with its unit.
            if (!isResult)
                foreach (var row in rows)
                {
                    var position = (TextBlock)row.Children.Single(c => OverviewTableRow.GetRow(c) == 0 && OverviewTableRow.GetColumn(c) == columns - 1);
                    Assert.Equal(Plain(((ProjectOverviewItem)row.DataContext!).Located), Plain(position.Text));
                    Assert.Equal(TechnicalLineBreaks.Protect(((ProjectOverviewItem)row.DataContext!).Located), position.Text);
                    Assert.Same(Application.Current!.FindResource("TextSecondary"), position.Foreground);
                }
            if (name is "ForceTable" or "MomentTable" or "DistributedLoadTable" or "SelfWeightTable")
            {
                foreach (var row in rows)
                {
                    var load = Assert.IsType<ProjectOverviewItem>(row.DataContext);
                    Assert.Equal(new[] { load.Name, Plain(load.Value), Plain(load.Located) },
                        row.Children.Where(c => OverviewTableRow.GetRow(c) == 0).Select(c => Plain(((TextBlock)c).Text)));
                }
            }
        }
        Assert.Equal(scopes.Count, scopes.Distinct().Count());
        // Section titles start where their tables start.
        foreach (var title in overview.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("sectionTitle") && t.IsVisible))
        {
            Assert.NotEqual(TextAlignment.Center, title.TextAlignment);
            Assert.Single(title.TextLayout.TextLines);
        }

        static IEnumerable<TextBlock> Texts(Control cell) => cell switch
        {
            TextBlock text => [text],
            _ => cell.GetVisualDescendants().OfType<TextBlock>()
        };
    }

    private static void Layout(Window window, double width = 1250, double height = 800)
    {
        window.ApplyTemplate();
        window.Measure(new Size(width, height));
        window.Arrange(new Rect(0, 0, width, height));
        // The inert window is never shown; perform its content layout directly.
        var content = (Control)window.Content!;
        // Its hidden root does not schedule layout for replacement item containers.
        foreach (var child in content.GetVisualDescendants().OfType<Control>())
        {
            child.InvalidateMeasure();
            child.InvalidateArrange();
        }
        content.InvalidateMeasure();
        content.Measure(new Size(width, height));
        content.InvalidateArrange();
        content.Arrange(new Rect(0, 0, width, height));
        // Shared column sizes settle when the layout manager reports the finished pass.
        window.UpdateLayout();
        if (window.GetVisualDescendants().OfType<EditorView>().SingleOrDefault() is { } editor)
        {
            // The inert platform reports a fixed native client size; set the tested editor size explicitly.
            editor.Width = width;
            editor.Height = height - 32;
            // A viewport change updates content MinHeight during arrange; settle its follow-up measure too.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var child in editor.GetVisualDescendants().OfType<Control>())
                {
                    child.InvalidateMeasure();
                    child.InvalidateArrange();
                }
                editor.InvalidateMeasure();
                editor.Measure(new Size(width, height - 32));
                editor.InvalidateArrange();
                editor.Arrange(new Rect(0, 0, width, height - 32));
                window.UpdateLayout();
            }
        }
    }

}
