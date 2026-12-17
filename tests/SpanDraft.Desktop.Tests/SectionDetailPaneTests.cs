using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// The shared detail pane: the name is the header with a pencil, the actions depend on the context, the background does not change
/// with the mode and the drawing sits on a framed canvas. Structural invariants only, no absolute sizes.
/// </summary>
[Collection("Avalonia")]
public sealed class SectionDetailPaneTests : SectionDefinitionRedesignTestSupport
{
    private sealed record Page(MainWindowViewModel Main, SectionLibraryViewModel Library, SectionLibraryView View, Window Window)
    {
        public T Part<T>(string name) where T : Control => Assert.Single(View.GetVisualDescendants().OfType<T>(), c => c.Name == name);
        public bool Shown(string name) => View.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name).IsEffectivelyVisible;
        public void Layout() => ArrangeSection(Window, 1300, 800);
        public Rect At(Control control) => new(control.TranslatePoint(default, View)!.Value, control.Bounds.Size);
        public Button Button(string automationName) => Assert.Single(View.GetVisualDescendants().OfType<Button>(),
            b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == automationName);
        public bool HasButton(string automationName) => View.GetVisualDescendants().OfType<Button>()
            .Any(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == automationName);
        public Border Pane => Assert.Single(View.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("detailPane"));
        public void Close() { Library.Editor?.CancelErrorReveal(); Window.Close(); }
    }

    private static Page Show(MainWindowViewModel main, SectionLibraryViewModel library)
    {
        var view = new SectionLibraryView { DataContext = library };
        var window = new Window { Content = view };
        window.Show();
        var page = new Page(main, library, view, window);
        page.Layout();
        return page;
    }

    private static async Task<MainWindowViewModel> Workspace(params (string Name, ISectionDefinition Geometry, bool Automatic)[] entries)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        foreach (var (name, geometry, automatic) in entries)
            Assert.Null(await main.SaveSectionAsync(new(name, geometry, isAutomaticName: automatic)));
        return main;
    }

    private static async Task<Page> Library(bool automatic, string name = "Customer profile")
    {
        var main = await Workspace((name, new RectangleSectionGeometry(M(.1), M(.06)), automatic));
        main.OpenLibrary(true);
        var library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        foreach (var header in library.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) library.ToggleBlock(header.BlockKey);
        library.SelectedRow = library.Rows.First(r => r.Choice is { IsProject: false });
        return Show(main, library);
    }

    private static void Press(Control target, Key key) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    [Fact]
    public async Task TheLibraryShowsStarAndTheManagementActionsButNeitherPencilNorSaveBar()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: false);

        Assert.True(page.Shown("DetailStar"));
        Assert.False(page.Shown("EditNameButton"));
        Assert.False(page.Shown("NameBox"));
        Assert.True(page.Shown("DetailTitle"));
        Assert.Equal(page.Library.DetailTitle, page.Part<TextBlock>("DetailTitle").Text);
        Assert.True(page.Part<Button>("DeleteAction").IsEffectivelyVisible);
        Assert.True(page.Part<Button>("DuplicateAction").IsEffectivelyVisible);
        Assert.True(page.Part<Button>("EditAction").IsEffectivelyVisible);
        Assert.False(page.HasButton(Strings.Save));
        Assert.False(page.HasButton(Strings.Cancel));
        // Delete stays on the left of the quiet group, never rightmost.
        Assert.True(page.At(page.Part<Button>("DeleteAction")).X < page.At(page.Part<Button>("DuplicateAction")).X);
        Assert.True(page.At(page.Part<Button>("DuplicateAction")).X < page.At(page.Part<Button>("EditAction")).X);
        page.Close();
    }

    [Fact]
    public async Task TheLibraryEditorShowsPencilStarAndTheSaveBarButNotTheManagementActions()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: false);

        page.Library.EditCommand.Execute(null);
        page.Layout();

        Assert.True(page.Shown("EditNameButton"));
        Assert.True(page.Shown("DetailStar"));
        Assert.False(page.Part<Button>("DeleteAction").IsEffectivelyVisible);
        Assert.False(page.Part<Button>("EditAction").IsEffectivelyVisible);
        Assert.True(page.HasButton(Strings.Save));
        Assert.True(page.HasButton(Strings.Cancel));
        // Cancel stands left of save.
        Assert.True(page.At(page.Button(Strings.Cancel)).X < page.At(page.Button(Strings.Save)).X);
        page.Close();
    }

    [Fact]
    public async Task TheProjectEditorOffersPencilAndASaveToLibraryActionWithoutAStar()
    {
        using var environment = new DesktopControlEnvironment();
        var main = await Workspace();
        main.NewCommand.Execute(null);
        main.Setup.ShowSections();
        var editor = main.Setup.Definition!;
        var page = Show(main, editor.Host!);
        editor.SelectForm(SectionEditorType.Circle);
        Fill(editor);
        page.Layout();

        var save = page.Part<Button>("SaveLibraryButton");
        Assert.True(save.IsEffectivelyVisible);
        Assert.IsType<string>(save.Content);
        Assert.Empty(save.GetVisualDescendants().OfType<PathIcon>());
        Assert.True(page.Shown("EditNameButton"));
        Assert.False(page.Shown("DetailStar"));
        // Cancel and use belong to the window header, not to the pane.
        var detail = page.View.GetVisualDescendants().OfType<SectionDetailView>().Single();
        Assert.DoesNotContain(detail.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == Strings.Cancel);
        Assert.DoesNotContain(detail.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == Strings.Save);
        page.Close();
    }

    [Fact]
    public async Task ThePencilOpensTheNameFieldWithFocusAndEnterConfirmsEscapeCancelsOnlyTheNameEdit()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: true);
        page.Library.EditCommand.Execute(null);
        page.Layout();
        var editor = page.Library.Editor!;
        var automatic = editor.DisplayName;

        page.Part<Button>("EditNameButton").Command!.Execute(null);
        page.Layout();
        var box = page.Part<TextBox>("NameBox");
        Assert.True(box.IsEffectivelyVisible);
        Assert.False(page.Shown("DetailTitle"));
        Assert.True(box.IsFocused);

        box.Text = "Temporary";
        Press(box, Key.Escape);
        page.Layout();
        Assert.False(editor.IsEditingName);
        Assert.NotNull(page.Library.Editor);
        Assert.True(page.Library.IsLibraryDraft);
        Assert.Equal(automatic, editor.DisplayName);
        Assert.True(page.Shown("DetailTitle"));

        page.Part<Button>("EditNameButton").Command!.Execute(null);
        page.Layout();
        box = page.Part<TextBox>("NameBox");
        box.Text = "Chosen";
        Press(box, Key.Enter);
        page.Layout();
        Assert.False(editor.IsEditingName);
        Assert.Equal("Chosen", editor.DisplayName);
        Assert.Equal("Chosen", page.Part<TextBlock>("DetailTitle").Text);
        page.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TypingAFullNameKeepsEveryCharacterAndNeverReselectsTheText(bool automatic)
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic);
        page.Library.EditCommand.Execute(null);
        page.Layout();
        page.Part<Button>("EditNameButton").Command!.Execute(null);
        page.Layout();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var box = page.Part<TextBox>("NameBox");
        // The pencil selects the old name once, so the first character replaces it ...
        Assert.True(box.SelectionEnd > box.SelectionStart);

        foreach (var typed in new[] { "N", "e", "w", " ", "n", "a", "m", "e" })
        {
            box.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = typed });
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            // ... and no later character may find the text selected again.
            Assert.Equal(box.SelectionStart, box.SelectionEnd);
        }
        Assert.Equal("New name", box.Text);
        Assert.Equal("New name", page.Library.Editor!.PendingName);
        page.Close();
    }

    [Fact]
    public async Task LeavingTheNameFieldKeepsTheCommitSemanticsAndResetReturnsToTheAutomaticName()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: true);
        page.Library.EditCommand.Execute(null);
        page.Layout();
        var editor = page.Library.Editor!;
        Assert.False(page.Shown("ResetNameButton"));

        page.Part<Button>("EditNameButton").Command!.Execute(null);
        page.Layout();
        var box = page.Part<TextBox>("NameBox");
        box.Text = "Left by focus";
        var field = page.View.GetVisualDescendants().OfType<TextBox>().First(c => c.IsEffectivelyVisible && c.DataContext is SectionDefinitionInput);
        Assert.True(field.Focus());
        page.Layout();
        Assert.False(editor.IsEditingName);
        Assert.Equal("Left by focus", editor.DisplayName);

        // The reset belongs to the name edit: a chosen name alone does not show it ...
        Assert.True(editor.HasCustomName);
        Assert.False(page.Shown("ResetNameButton"));
        // ... but it is offered whenever the name is edited and returns to the generated one.
        page.Part<Button>("EditNameButton").Command!.Execute(null);
        page.Layout();
        Assert.True(page.Shown("ResetNameButton"));
        // It never takes focus: pressing it must not end a running name edit through the focus loss before the click arrives.
        Assert.False(page.Part<Button>("ResetNameButton").Focusable);
        page.Part<Button>("ResetNameButton").Command!.Execute(null);
        page.Layout();
        // Reset regenerates the name from the current definition; the stored name is not restored.
        Assert.False(editor.HasCustomName);
        Assert.Equal(editor.TechnicalName, editor.DisplayName);
        Assert.False(page.Shown("ResetNameButton"));
        page.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhileTheNameIsEditedResetAndApplyTakeTheSlotsOfPencilAndStar(bool automatic)
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic);
        page.Library.EditCommand.Execute(null);
        page.Layout();
        var pencil = page.At(page.Part<Button>("EditNameButton"));
        var star = page.At(page.Part<Button>("DetailStar"));
        Assert.False(page.Shown("ResetNameButton"));
        Assert.False(page.Shown("ApplyNameButton"));

        page.Part<Button>("EditNameButton").Command!.Execute(null);
        page.Layout();

        // Reset is always there during the edit (also for an automatic name), apply replaces the favorite.
        Assert.True(page.Shown("ResetNameButton"));
        Assert.True(page.Shown("ApplyNameButton"));
        Assert.False(page.Shown("EditNameButton"));
        Assert.False(page.Shown("DetailStar"));
        Assert.Equal(pencil, page.At(page.Part<Button>("ResetNameButton")));
        Assert.Equal(star, page.At(page.Part<Button>("ApplyNameButton")));
        // Pressing either must not end the edit by taking the focus away from the field.
        Assert.False(page.Part<Button>("ResetNameButton").Focusable);
        Assert.False(page.Part<Button>("ApplyNameButton").Focusable);
        page.Close();
    }

    [Fact]
    public async Task TheApplyButtonActsLikeEnterAndKeepsAnInvalidNameOpenWithItsMessage()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: true);
        page.Library.EditCommand.Execute(null);
        page.Layout();
        var editor = page.Library.Editor!;
        page.Part<Button>("EditNameButton").Command!.Execute(null);
        page.Layout();

        // An empty name must neither crash the library lookup nor close the edit - with Enter as with the button.
        page.Part<TextBox>("NameBox").Text = "  ";
        Press(page.Part<TextBox>("NameBox"), Key.Enter);
        Assert.True(editor.IsEditingName);
        Assert.True(editor.HasNameError);
        page.Part<Button>("ApplyNameButton").Command!.Execute(null);
        page.Layout();
        Assert.True(editor.IsEditingName);
        Assert.True(editor.HasNameError);
        Assert.True(page.Shown("ApplyNameButton"));

        page.Part<TextBox>("NameBox").Text = "Chosen by button";
        page.Part<Button>("ApplyNameButton").Command!.Execute(null);
        page.Layout();
        Assert.False(editor.IsEditingName);
        Assert.Equal("Chosen by button", editor.DisplayName);
        Assert.True(editor.HasCustomName);
        Assert.Equal("Chosen by button", page.Part<TextBlock>("DetailTitle").Text);
        // Back to the normal header: pencil and favorite, no apply.
        Assert.True(page.Shown("EditNameButton"));
        Assert.True(page.Shown("DetailStar"));
        Assert.False(page.Shown("ApplyNameButton"));
        page.Close();
    }

    [Fact]
    public async Task TheProjectEditorShowsApplyAtTheFavoriteSlotAlthoughItHasNoFavorite()
    {
        using var environment = new DesktopControlEnvironment();
        var main = await Workspace();
        main.NewCommand.Execute(null);
        main.Setup.ShowSections();
        var editor = main.Setup.Definition!;
        var page = Show(main, editor.Host!);
        editor.SelectForm(SectionEditorType.Circle);
        Fill(editor);
        page.Layout();
        Assert.False(page.Shown("ApplyNameButton"));

        page.Part<Button>("EditNameButton").Command!.Execute(null);
        page.Layout();

        Assert.True(page.Shown("ApplyNameButton"));
        Assert.True(page.Shown("ResetNameButton"));
        Assert.False(page.Shown("DetailStar"));
        page.Close();
    }

    [Fact]
    public async Task ALongNameKeepsStarAndMenuInsideThePaneAndTheActionsInPlace()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: false, new string('W', 160));

        var pane = page.At(page.Pane);
        var title = page.Part<TextBlock>("DetailTitle");
        var star = page.Part<Button>("DetailStar");
        Assert.True(page.At(star).Right <= pane.Right + 0.5, $"star {page.At(star)} pane {pane}");
        Assert.True(page.At(title).Right <= page.At(star).Left + 0.5);
        var delete = page.At(page.Part<Button>("DeleteAction"));
        var edit = page.At(page.Part<Button>("EditAction"));
        Assert.True(edit.Right <= pane.Right + 0.5 && delete.Left >= pane.Left);

        page.Library.EditCommand.Execute(null);
        page.Layout();
        page.Part<Button>("EditNameButton").Command!.Execute(null);
        page.Layout();
        var box = page.At(page.Part<TextBox>("NameBox"));
        var pencil = page.At(page.Part<Button>("EditNameButton").IsEffectivelyVisible ? page.Part<Button>("EditNameButton") : star);
        Assert.True(box.Right <= page.At(page.Part<Button>("DetailStar")).Left + 0.5);
        Assert.True(page.At(page.Part<Button>("DetailStar")).Right <= pane.Right + 0.5);
        Assert.True(pencil.Right <= pane.Right + 0.5);
        page.Close();
    }

    [Fact]
    public async Task TheTechnicalDesignationAppearsOnlyBelowAnIndividualName()
    {
        using var environment = new DesktopControlEnvironment();
        var individual = await Library(automatic: false);
        var technical = individual.Part<TextBlock>("TechnicalName");
        Assert.True(technical.IsEffectivelyVisible);
        Assert.Equal(individual.Library.DetailTechnicalName, technical.Text);
        Assert.NotEqual(individual.Library.DetailTitle, technical.Text);
        Assert.True(individual.At(technical).Top >= individual.At(individual.Part<TextBlock>("DetailTitle")).Bottom - 0.5);
        individual.Close();

        var automatic = await Library(automatic: true);
        Assert.False(automatic.Shown("TechnicalName"));
        automatic.Library.EditCommand.Execute(null);
        automatic.Layout();
        Assert.False(automatic.Shown("TechnicalName"));
        automatic.Part<Button>("EditNameButton").Command!.Execute(null);
        automatic.Layout();
        automatic.Part<TextBox>("NameBox").Text = "Own name";
        automatic.Library.Editor!.CommitName();
        automatic.Layout();
        Assert.True(automatic.Shown("TechnicalName"));
        Assert.Equal(automatic.Library.Editor.TechnicalName, automatic.Part<TextBlock>("TechnicalName").Text);
        automatic.Close();
    }

    [Fact]
    public async Task ThePaneKeepsItsBackgroundInEveryModeAndTheDrawingSitsOnTheFramedCanvas()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: false);
        var subtle = (IBrush)page.View.FindResource("SurfaceSubtle")!;
        IBrush? Background() => page.Pane.Background;

        Assert.Equal(subtle.ToString(), Background()?.ToString());
        page.Library.EditCommand.Execute(null);
        page.Layout();
        Assert.Equal(subtle.ToString(), Background()?.ToString());

        var canvas = page.Part<Border>("DrawingCanvas");
        var drawing = page.Part<SectionPreviewControl>("Drawing");
        Assert.Equal(((IBrush)page.View.FindResource("CanvasBackground")!).ToString(), canvas.Background?.ToString());
        Assert.Equal(((IBrush)page.View.FindResource("Border")!).ToString(), canvas.BorderBrush?.ToString());
        Assert.Equal((Thickness)page.View.FindResource("BorderWidth")!, canvas.BorderThickness);
        Assert.Equal((CornerRadius)page.View.FindResource("RadiusXS")!, canvas.CornerRadius);
        Assert.Null(canvas.BoxShadow is { Count: > 0 } ? canvas : null);
        // The drawing lies inside the frame, which has no height of its own.
        Assert.True(double.IsNaN(canvas.Height));
        Assert.True(page.At(drawing).Left >= page.At(canvas).Left && page.At(drawing).Right <= page.At(canvas).Right + 0.5);
        Assert.True(page.At(drawing).Top >= page.At(canvas).Top && page.At(drawing).Bottom <= page.At(canvas).Bottom + 0.5);
        page.Close();
    }

    [Theory]
    [InlineData(1300, 1000)]
    [InlineData(1700, 1100)]
    public async Task CompactShapesStayBelowTheDrawingHeightLimitHoweverWideAndTallThePaneIs(int width, int height)
    {
        using var environment = new DesktopControlEnvironment();
        var main = await Workspace(("Circle", new CircleSectionGeometry(M(.05)), false), ("Tube", new RectangularHollowSectionGeometry(M(.06), M(.1), M(.008), M(.01)), false));
        main.OpenLibrary(true);
        var library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        foreach (var header in library.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) library.ToggleBlock(header.BlockKey);
        var page = Show(main, library);
        var drawing = page.Part<SectionPreviewControl>("Drawing");
        foreach (var name in new[] { "Circle", "Tube" })
        {
            library.SelectedRow = library.Rows.First(r => r.Choice is { IsProject: false } c && c.Entry.Name == name);
            ArrangeSection(page.Window, width, height);
            ArrangeSection(page.Window, width, height);
            Assert.True(drawing.IsEffectivelyVisible);
            // Room is not the limit here: the drawing would be taller than 220 if only width and space counted.
            Assert.True(drawing.HeightAtFullWidth(drawing.Bounds.Width) > 220, $"{name}: natural {drawing.HeightAtFullWidth(drawing.Bounds.Width)}");
            Assert.Equal(220, drawing.Bounds.Height);
        }
        page.Close();
    }

    [Fact]
    public async Task TheGroupRowOfTheDetailNamesOnlyAnOwnGroup()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: false);
        // Stored by shape: the automatic group says nothing, so the row is not shown.
        Assert.Null(page.Library.StorageName);
        Assert.False(page.Library.ShowDetailStorage);
        Assert.Empty(page.View.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text == Strings.GroupFieldLabel));
        page.Close();
    }

    [Fact]
    public async Task TheMaskHasTheFormSelectorAsItsHeadingAndNoNameFieldOrOldHeadings()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: false);
        page.Library.EditCommand.Execute(null);
        page.Layout();

        var mask = page.View.GetVisualDescendants().OfType<SectionLibraryMask>().Single();
        var selector = mask.GetVisualDescendants().OfType<ComboBox>().Single(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == Strings.SectionFormLabel);
        Assert.NotEmpty(selector.GetVisualDescendants().OfType<PathIcon>());
        Assert.Empty(mask.GetVisualDescendants().OfType<TextBox>().Where(t => AutomationProperties.GetName(t) == Strings.SectionNameLabel));
        var firstInput = mask.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.DataContext is SectionDefinitionInput);
        Assert.True(page.At(selector).Bottom <= page.At(firstInput).Top, "dimensions follow the selector directly");
        var texts = mask.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.DoesNotContain("Abmessungen", texts);
        Assert.DoesNotContain("Dimensions", texts);
        Assert.DoesNotContain("Ablage", texts);
        Assert.Contains(Strings.GroupFieldLabel, texts);
        page.Close();
    }

    [Fact]
    public async Task ACustomSectionIsACompactSingleColumnWithTheSharedHeaderAndActions()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: false);
        page.Library.EditCommand.Execute(null);
        page.Library.Editor!.SelectForm(SectionEditorType.Manual);
        page.Layout();

        Assert.True(page.Library.IsEditingManual);
        Assert.False(page.Shown("Drawing") && page.Part<SectionPreviewControl>("Drawing").IsEffectivelyVisible);
        Assert.False(page.Shown("DrawingCanvas"));
        Assert.False(page.Library.ShowMask && page.View.GetVisualDescendants().OfType<SectionLibraryMask>().Any(m => m.IsEffectivelyVisible));
        Assert.Equal(Strings.SectionDefinitionCustomName, page.Library.Editor.TechnicalName);
        Assert.True(page.Shown("EditNameButton"));
        Assert.True(page.Shown("DetailStar"));
        Assert.True(page.HasButton(Strings.Save));
        Assert.True(page.HasButton(Strings.Cancel));
        var manual = page.View.GetVisualDescendants().OfType<SectionLibraryManualPanel>().Single();
        Assert.True(manual.IsEffectivelyVisible);
        var pane = page.At(page.Pane);
        Assert.True(page.At(manual).Width <= pane.Width + 0.5);
        page.Close();
    }
}
