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
public sealed partial class SectionDetailPaneTests : SectionDefinitionRedesignTestSupport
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

    private static Task<MainWindowViewModel> Workspace(params (string Name, ISectionDefinition Geometry, bool Automatic)[] entries) => Workspace(new Dialogs(), entries);

    private static async Task<MainWindowViewModel> Workspace(Dialogs dialogs, params (string Name, ISectionDefinition Geometry, bool Automatic)[] entries)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs,
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        foreach (var (name, geometry, automatic) in entries)
            Assert.Null(await main.SaveSectionAsync(new(name, geometry, isAutomaticName: automatic)));
        return main;
    }

    private static new async Task<Page> Library(bool automatic, string name = "Customer profile", Dialogs? dialogs = null)
    {
        var main = await Workspace(dialogs ?? new Dialogs(), (name, new RectangleSectionGeometry(M(.1), M(.06)), automatic));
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
        // It is part of the name area and reachable by keyboard; the focus moving to it does not end the edit.
        Assert.True(page.Part<Button>("ResetNameButton").Focusable);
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
        // Both are reachable by keyboard and mouse; the focus changes inside the name area are covered by the input sequence tests.
        Assert.True(page.Part<Button>("ResetNameButton").Focusable);
        Assert.True(page.Part<Button>("ApplyNameButton").Focusable);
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

    /// <summary>The controls that are really shown (not merely present in the tree), by name.</summary>
    private static Control? Visible(Page page, string name) => page.View.GetVisualDescendants().OfType<Control>().SingleOrDefault(c => c.Name == name && c.IsEffectivelyVisible);

    private static Control? VisibleMenu(Page page) => page.View.GetVisualDescendants().OfType<Button>()
        .SingleOrDefault(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == Strings.ManageEntry);

    private static void AssertInside(Page page, Rect pane, Control control, string what) =>
        Assert.True(pane.Contains(page.At(control).TopLeft) && page.At(control).Right <= pane.Right + 0.5 && page.At(control).Bottom <= pane.Bottom + 0.5,
            $"{what} {page.At(control)} lies outside the pane {pane}");

    private static void AssertSideBySide(Page page, params Control[] leftToRight)
    {
        for (int i = 1; i < leftToRight.Length; i++)
            Assert.True(page.At(leftToRight[i - 1]).Right <= page.At(leftToRight[i]).Left + 0.5,
                $"{leftToRight[i - 1].Name ?? leftToRight[i - 1].GetType().Name} {page.At(leftToRight[i - 1])} overlaps {leftToRight[i].Name ?? leftToRight[i].GetType().Name} {page.At(leftToRight[i])}");
    }

    [Theory]
    [InlineData(1300, 800)]
    [InlineData(1100, 650)]
    public async Task ALongNameKeepsTheShownControlsInsideThePaneInEveryModeOfTheHeader(int width, int height)
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Library(automatic: false, new string('W', 160));
        void Arrange() => ArrangeSection(page.Window, width, height);
        Arrange();

        // Display: title and star are shown, the controls of the name edit are not; the actions sit in the pane.
        var title = Visible(page, "DetailTitle"); var star = Visible(page, "DetailStar");
        Assert.NotNull(title); Assert.NotNull(star);
        // The context menu belongs to the selection mode; the management page offers the actions below instead.
        Assert.False(page.Library.ShowDetailMenu); Assert.Null(VisibleMenu(page));
        Assert.Null(Visible(page, "NameBox")); Assert.Null(Visible(page, "ResetNameButton")); Assert.Null(Visible(page, "ApplyNameButton")); Assert.Null(Visible(page, "EditNameButton"));
        var pane = page.At(page.Pane);
        AssertInside(page, pane, title!, "title"); AssertInside(page, pane, star!, "star");
        AssertSideBySide(page, title!, star!);
        var delete = Visible(page, "DeleteAction"); var duplicate = Visible(page, "DuplicateAction"); var edit = Visible(page, "EditAction");
        Assert.NotNull(delete); Assert.NotNull(duplicate); Assert.NotNull(edit);
        AssertInside(page, pane, delete!, "delete"); AssertInside(page, pane, duplicate!, "duplicate"); AssertInside(page, pane, edit!, "edit");
        AssertSideBySide(page, delete!, duplicate!, edit!);
        // The title shows two lines at most and still carries the whole name.
        Assert.Equal(2, ((TextBlock)title!).MaxLines);
        Assert.Equal(new string('W', 160), ToolTip.GetTip(title));

        // Editing, name not edited: title, pencil and star.
        page.Library.EditCommand.Execute(null);
        Arrange();
        Assert.Null(Visible(page, "NameBox")); Assert.Null(Visible(page, "ResetNameButton")); Assert.Null(Visible(page, "ApplyNameButton"));
        title = Visible(page, "DetailTitle"); var pencil = Visible(page, "EditNameButton"); star = Visible(page, "DetailStar");
        Assert.NotNull(title); Assert.NotNull(pencil); Assert.NotNull(star);
        pane = page.At(page.Pane);
        AssertInside(page, pane, title!, "title"); AssertInside(page, pane, pencil!, "pencil"); AssertInside(page, pane, star!, "star");
        AssertSideBySide(page, title!, pencil!, star!);
        var cancel = page.Button(Strings.Cancel); var save = page.Button(Strings.Save);
        AssertInside(page, pane, cancel, "cancel"); AssertInside(page, pane, save, "save"); AssertSideBySide(page, cancel, save);

        // Editing the name: field, reset and apply are shown, title, pencil and star are not; none leaves the pane.
        page.Part<Button>("EditNameButton").Command!.Execute(null);
        Arrange();
        Assert.Null(Visible(page, "DetailTitle")); Assert.Null(Visible(page, "EditNameButton")); Assert.Null(Visible(page, "DetailStar"));
        var box = Visible(page, "NameBox"); var reset = Visible(page, "ResetNameButton"); var apply = Visible(page, "ApplyNameButton");
        Assert.NotNull(box); Assert.NotNull(reset); Assert.NotNull(apply);
        AssertInside(page, pane, box!, "name field"); AssertInside(page, pane, reset!, "reset"); AssertInside(page, pane, apply!, "apply");
        AssertSideBySide(page, box!, reset!, apply!);
        page.Close();
    }

    [Theory]
    [InlineData(1300, 800)]
    [InlineData(1100, 650)]
    public async Task ALongTechnicalDesignationStaysInsideThePaneWithinTwoLinesAndCarriesItsFullTextAsTooltip(int width, int height)
    {
        using var environment = new DesktopControlEnvironment();
        var main = await Workspace(("Eigener Name", new ISectionGeometry(M(.4567891), M(.2345678), M(.0123456), M(.0234567), M(.0098765)), false));
        main.OpenLibrary(true);
        var library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        foreach (var header in library.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) library.ToggleBlock(header.BlockKey);
        library.SelectedRow = library.Rows.First(r => r.Choice is { IsProject: false });
        var page = Show(main, library);
        ArrangeSection(page.Window, width, height);

        var technical = Visible(page, "TechnicalName") as TextBlock;
        Assert.NotNull(technical);
        string full = library.DetailTechnicalName!;
        Assert.Equal(full, technical!.Text);
        Assert.Equal(full, ToolTip.GetTip(technical));
        Assert.Equal(2, technical.MaxLines);
        var pane = page.At(page.Pane);
        AssertInside(page, pane, technical, "technical designation");
        double line = technical.FontSize * 1.6;
        Assert.True(page.At(technical).Height <= 2 * line + 1, $"{page.At(technical).Height} is more than two lines of {line}");
        Assert.True(page.At(technical).Top >= page.At(Visible(page, "DetailTitle")!).Bottom - 0.5, "the designation stays below the title");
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
        Assert.DoesNotContain(page.View.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == Strings.GroupFieldLabel);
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
        Assert.DoesNotContain(mask.GetVisualDescendants().OfType<TextBox>(), t => AutomationProperties.GetName(t) == Strings.SectionNameLabel);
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
