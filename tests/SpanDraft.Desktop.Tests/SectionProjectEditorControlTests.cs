using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The definition of one segment's section, edited in the library page.</summary>
[Collection("Avalonia")]
public sealed class SectionProjectEditorControlTests : SectionDefinitionPrototypeTestSupport
{
    private static ManualSectionDefinition Manual => new(SpanDraft.Core.Units.Area.FromSquareMeters(.003),
        new ManualSectionAxis(SectionAxisDesignation.Y, SpanDraft.Core.Units.SecondMomentOfArea.FromMetersToTheFourth(1e-5),
            SpanDraft.Core.Units.SectionModulus.FromCubicMeters(1e-4)));
    private static RectangleSectionGeometry Rectangle => new(M(.04), M(.08));

    private sealed record Page(MainWindowViewModel Main, SectionDefinitionViewModel Editor, SectionLibraryView View, Window Window, Files Files)
    {
        public T Part<T>(string name) where T : Control => Assert.Single(View.GetVisualDescendants().OfType<T>(), c => c.Name == name);
        public TextBox Box(string key) => Assert.Single(View.GetVisualDescendants().OfType<TextBox>(),
            b => b.IsEffectivelyVisible && b.DataContext is SectionDefinitionInput input && input.Key == key);
        public void Layout() => ArrangeSection(Window, 1300, 800);
    }

    private static async Task<Page> Open(Action<MainWindowViewModel>? prepare = null)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        main.NewCommand.Execute(null);
        prepare?.Invoke(main);
        main.Setup.ShowSections();
        var editor = main.Setup.Definition!;
        var view = new SectionLibraryView { DataContext = editor.Host };
        var window = new Window { Content = view };
        window.Show();
        var page = new Page(main, editor, view, window, files);
        page.Layout();
        return page;
    }

    private static void Enter(Control target) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSegmentCardOpensTheLibraryPageAndOnlyAcceptanceChangesTheDraft(bool accept)
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var main = new MainWindowViewModel(services: TestServices.Create(sectionStore: new(files, "sections")));
        main.NewCommand.Execute(null);
        await main.Services.InitializeAsync();
        var setup = main.Setup;
        var view = new ProjectSetupView { DataContext = setup };
        var owner = new Window { Content = view };
        owner.Show();
        ArrangeSection(owner, 1300, 800);

        setup.ChangeSectionCommand.Execute(null);
        ArrangeSection(owner, 1300, 800);

        var page = Assert.Single(view.GetVisualDescendants().OfType<SectionLibraryView>());
        var vm = setup.Definition!;
        Assert.Same(vm.Host, page.DataContext);
        Assert.Empty(owner.OwnedWindows);
        var confirm = Assert.Single(page.GetVisualDescendants().OfType<Button>(), b => b.Name == "ConfirmButton");
        Assert.Equal(vm.ConfirmLabel, confirm.Content);
        Assert.False(confirm.IsEffectivelyEnabled);
        if (accept)
        {
            vm.SelectForm(SectionEditorType.Rectangle);
            Fill(vm);
            ArrangeSection(owner, 1300, 800);
            Assert.True(confirm.IsEffectivelyEnabled);
            confirm.Command!.Execute(null);
        }
        else vm.CancelCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(ProjectSetupPage.Overview, setup.Page);
        if (accept) Assert.IsType<RectangleSectionGeometry>(setup.SelectedSection);
        else Assert.Null(setup.SelectedSection);
        Assert.Empty(files.Writes);
        owner.Close();
    }

    [Fact]
    public async Task TypedDimensionsCommitOnEnterAndOnLeavingTheFieldWithoutClosingThePage()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Open();
        page.Editor.SelectForm(SectionEditorType.Rectangle);
        page.Layout();

        var height = page.Box("h");
        Assert.True(height.Focus());
        height.Text = "200";
        Enter(height);
        Assert.Equal(.2, Input(page.Editor, "h").ConfirmedValue!.Value, 12);
        var width = page.Box("b");
        Assert.True(width.Focus());
        width.Text = "100";
        Assert.True(height.Focus());

        Assert.Equal(.1, Input(page.Editor, "b").ConfirmedValue!.Value, 12);
        Assert.Equal(ProjectSetupPage.SectionDefinition, page.Main.Setup.Page);
        page.Window.Close();
    }

    [Fact]
    public async Task TheOpenMainMenuProtectsATypedDimensionOnFocusLoss()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Open();
        page.Editor.SelectForm(SectionEditorType.Rectangle);
        page.Layout();
        var height = page.Box("h");
        Assert.True(height.Focus());
        height.Text = "150";
        page.Main.SetMainMenuOpen(true);

        Assert.True(page.Box("b").Focus());

        Assert.True(Input(page.Editor, "h").IsPending);
        Assert.Null(Input(page.Editor, "h").ConfirmedValue);
        page.Main.SetMainMenuOpen(false);
        page.Window.Close();
    }

    [Fact]
    public async Task SelectingAListedSectionTakesItsValuesOverAndSavingIsAnExtraAction()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        await main.SaveSectionAsync(new("Listed", new CircleSectionGeometry(M(.06))));
        main.NewCommand.Execute(null);
        main.Setup.ShowSections();
        var editor = main.Setup.Definition!;
        var list = editor.Host!;
        foreach (var header in list.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) list.ToggleBlock(header.BlockKey);

        list.SelectedRow = list.Rows.First(r => r.Choice is not null);

        Assert.Equal(SectionEditorType.Circle, editor.Type);
        Assert.Equal("Listed", editor.DisplayName);
        Assert.Equal(.06, Input(editor, "d").ConfirmedValue!.Value, 12);
        Assert.Same(editor, list.Editor);
        Assert.DoesNotContain(list.Rows, r => r.IsDraft);
        Assert.Null(main.Setup.SelectedSection);

        Commit(editor, "d", "70");
        editor.BeginNameEdit();
        editor.PendingName = "Own";
        Assert.True(editor.CommitName());
        Assert.True(await editor.SaveLibraryAsync());
        Assert.Equal(2, main.UserSections.All.Count);
        Assert.Equal(ProjectSetupPage.SectionDefinition, main.Setup.Page);
        Assert.True(await editor.ConfirmAsync());
        Assert.Equal(.07, Assert.IsType<CircleSectionGeometry>(main.Setup.SelectedSection).Diameter.Meters, 12);
    }

    [Fact]
    public async Task EscapeLeavesThePageWithoutChangingTheSegment()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Open(main => main.Setup.SelectedSection = Rectangle);
        var before = page.Main.Setup.SelectedSection;
        Commit(page.Editor, "h", "300");

        page.View.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });

        Assert.Equal(ProjectSetupPage.Overview, page.Main.Setup.Page);
        Assert.Same(before, page.Main.Setup.SelectedSection);
        page.Window.Close();
    }

    [Fact]
    public async Task ACoupledAngleNextToManualValuesShowsTheReasonAndAnAppliedOrientationUnlocksIt()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var profile = new AngleSectionGeometry(M(.12), M(.1), M(.008), M(.01));
        var files = new Files();
        var target = SectionInstallation.FromPlanarAxis(profile, SectionAxisDesignation.U);
        var model = new SectionDefinitionViewModel(initialState: new(profile, new SegmentBending.InstalledGeometry(SectionInstallation.Zero)),
            otherSections: [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))]);
        var constraints = new SectionProjectConstraints { DataContext = model };
        var window = new Window { Content = constraints };
        window.Show();
        ArrangeSection(window, 320, 600);

        Assert.False(model.CanConfirm);
        var hint = constraints.FindControl<TextBlock>("CompatibilityHint")!;
        Assert.True(hint.IsEffectivelyVisible);
        Assert.Equal(Strings.OrientationCoupled, hint.Text);
        var buttons = constraints.GetVisualDescendants().OfType<Button>()
            .Where(b => b.DataContext is InstallationChoice && b.IsEffectivelyVisible).ToArray();
        Assert.Equal(4, buttons.Length);
        var principal = Assert.Single(buttons, b => ((InstallationChoice)b.DataContext!).Installation == target);
        principal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ArrangeSection(window, 320, 600);

        Assert.True(model.CanConfirm);
        Assert.False(hint.IsEffectivelyVisible);
        Assert.True(model.Undo());
        Assert.False(model.CanConfirm);
        Assert.True(model.Redo());
        Assert.True(model.CanConfirm);
        window.Close();
    }

    [Fact]
    public void ManualValuesAreExplainedAsIdealizedOrBlockedByACoupledSection()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new SectionDefinitionViewModel(otherSections:
            [new SectionDescription(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.Zero))]);
        model.SelectForm(SectionEditorType.Manual);
        var constraints = new SectionProjectConstraints { DataContext = model };
        var window = new Window { Content = constraints };
        window.Show();
        ArrangeSection(window, 320, 600);
        Assert.True(constraints.FindControl<TextBlock>("ManualIdealizationHint")!.IsEffectivelyVisible);
        Assert.False(constraints.FindControl<TextBlock>("ManualBlockedHint")!.IsEffectivelyVisible);

        var blocked = new SectionDefinitionViewModel(otherSections:
            [new SectionDescription(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.3)))]);
        constraints.DataContext = blocked;
        ArrangeSection(window, 320, 600);

        Assert.True(constraints.FindControl<TextBlock>("ManualBlockedHint")!.IsEffectivelyVisible);
        Assert.DoesNotContain(blocked.ShapeChoices, f => f.Value == SectionEditorType.Manual);
        window.Close();
    }

    [Fact]
    public void ALocalBendingDefinitionAsksForTheAxisBeforeItCanBeApplied()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new SectionDefinitionViewModel();
        model.SelectForm(SectionEditorType.Rectangle);
        Commit(model, "h", "200");
        Commit(model, "b", "100");
        var constraints = new SectionProjectConstraints { DataContext = model };
        var window = new Window { Content = constraints };
        window.Show();
        ArrangeSection(window, 320, 600);
        var choice = constraints.FindControl<ComboBox>("BendingAxisChoice")!;
        Assert.True(choice.IsEffectivelyVisible);
        Assert.False(model.CanConfirm);

        choice.SelectedIndex = 1;

        Assert.Equal(SectionAxisDesignation.Z, model.SelectedAxis);
        Assert.True(model.CanConfirm);
        window.Close();
    }
}
