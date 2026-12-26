using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Presentation;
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
        // As in the application the editor is created on the UI context, so its delayed error reveal returns to it.
        DesktopControlEnvironment.RunOnDispatcher(() => { main.Setup.ShowSections(); return Task.CompletedTask; });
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
    public async Task AContourStatesItsFormInsteadOfOfferingAChoiceAndShowsItsOwnDrawing()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var tube = new RectangularHollowSectionGeometry(M(.06), M(.1), M(.004), M(.006));
        var contour = new ContourSectionDefinition(tube.Geometry);
        var page = await Open(main => Assert.True(main.Setup.PickSection(contour, "8080")));
        bool Shown(string name) => page.Window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name).IsEffectivelyVisible;

        Assert.True(Shown("ContourHeading"));
        Assert.False(Shown("ShapeSelector"));
        Assert.Contains(page.Window.GetVisualDescendants().OfType<SectionPreviewControl>(),
            control => control is { IsEffectivelyVisible: true, Geometry: { IsContour: true, Contours.Count: 2 } });
        Assert.Same(contour, page.Editor.Section);

        page.Editor.SelectForm(SectionEditorType.Rectangle);
        page.Layout();
        Assert.False(Shown("ContourHeading"));
        Assert.True(Shown("ShapeSelector"));
        page.Window.Close();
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnterOrLeavingOneOfSeveralTypedFieldsConfirmsThemTogetherAsOneStep(bool enter)
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Open();
        page.Editor.SelectForm(SectionEditorType.Rectangle);
        page.Layout();
        Input(page.Editor, "h").PendingText = "200";
        var width = page.Box("b");
        Assert.True(width.Focus());
        width.Text = "100";

        if (enter) Enter(width);
        else Assert.True(page.Box("h").Focus());

        Assert.Equal(.2, Input(page.Editor, "h").ConfirmedValue!.Value, 12);
        Assert.Equal(.1, Input(page.Editor, "b").ConfirmedValue!.Value, 12);
        Assert.True(page.Editor.Undo());
        Assert.All(page.Editor.Parameters, input => Assert.Null(input.ConfirmedValue));
        page.Window.Close();
    }

    [Fact]
    public async Task ARefusedFormSwitchLeavesTheShapeListOnTheActiveForm()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Open();
        page.Editor.SelectForm(SectionEditorType.Rectangle);
        page.Layout();
        var shapes = Assert.Single(page.View.GetVisualDescendants().OfType<ComboBox>(),
            c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == Strings.SectionFormLabel);
        page.Editor.BeginNameEdit();
        page.Editor.PendingName = "";

        shapes.SelectedItem = page.Editor.ShapeChoices.Single(f => f.Value == SectionEditorType.Circle);
        page.Layout();

        Assert.Equal(SectionEditorType.Rectangle, page.Editor.Type);
        Assert.Equal(SectionEditorType.Rectangle, Assert.IsType<SectionDefinitionForm>(shapes.SelectedItem).Value);
        page.Window.Close();
    }

    [Theory]
    [InlineData(SectionEditorType.Rectangle)]
    [InlineData(SectionEditorType.Circle)]
    public async Task ARefusedTemplateIsNotShownAsTakenOverByTheList(SectionEditorType listed)
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        await main.SaveSectionAsync(new("Listed", listed == SectionEditorType.Circle
            ? new CircleSectionGeometry(M(.06)) : new RectangleSectionGeometry(M(.05), M(.07))));
        main.NewCommand.Execute(null);
        DesktopControlEnvironment.RunOnDispatcher(() => { main.Setup.ShowSections(); return Task.CompletedTask; });
        var editor = main.Setup.Definition!;
        var list = editor.Host!;
        foreach (var header in list.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) list.ToggleBlock(header.BlockKey);
        var view = new SectionLibraryView { DataContext = list };
        var window = new Window { Content = view };
        window.Show();
        ArrangeSection(window, 1300, 800);
        editor.SelectForm(SectionEditorType.Rectangle);
        Commit(editor, "b", "100");
        Commit(editor, "h", "200");
        editor.BeginNameEdit();
        editor.PendingName = "";
        var entries = Assert.Single(view.GetVisualDescendants().OfType<ListBox>(), c => c.Name == "SectionEntries");
        var before = list.SelectedRow;
        var values = editor.Parameters.Select(p => (p.Key, p.PendingText, p.ConfirmedValue)).ToArray();
        var steps = UndoSteps(editor);
        var row = list.Rows.First(r => r.Choice is not null);

        entries.SelectedItem = row;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(SectionEditorType.Rectangle, editor.Type);
        Assert.Equal(values, editor.Parameters.Select(p => (p.Key, p.PendingText, p.ConfirmedValue)).ToArray());
        Assert.Same(before, list.SelectedRow);
        Assert.Same(before, entries.SelectedItem);
        Assert.Equal(steps, UndoSteps(editor));

        editor.PendingName = "Own";
        entries.SelectedItem = row;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(listed, editor.Type);
        Assert.Equal("Listed", editor.DisplayName);
        Assert.Equal(listed == SectionEditorType.Circle ? .06 : .05,
            Input(editor, listed == SectionEditorType.Circle ? "d" : "b").ConfirmedValue!.Value, 12);
        window.Close();

        static int UndoSteps(SectionDefinitionViewModel vm) => ((System.Collections.ICollection)typeof(SectionDefinitionViewModel)
            .GetField("_undo", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(vm)!).Count;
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
    public async Task ACoupledAngleNextToManualValuesAppliesTheCompatibleOrientationWithANotice()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var profile = new AngleSectionGeometry(M(.12), M(.1), M(.008), M(.01));
        var model = new SectionDefinitionViewModel(initialState: new(profile, new SegmentBending.InstalledGeometry(SectionInstallation.Zero)),
            otherSections: [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))]);
        var constraints = new SectionProjectConstraints { DataContext = model };
        var window = new Window { Content = constraints };
        window.Show();
        ArrangeSection(window, 320, 600);

        var hint = constraints.FindControl<TextBlock>("CompatibilityHint")!;
        Assert.True(hint.IsEffectivelyVisible);
        string Angle(double radians) => QuantityFormatter.FormatInstallationAngle(radians, ResultPresentationOptions.Default);
        Assert.Equal(string.Format(Strings.OrientationAdjusted, Angle(0), Angle(model.PreviewInstallation!.Value.Radians)), hint.Text);
        Assert.DoesNotContain("validationMessage", hint.Classes);
        Assert.DoesNotContain(constraints.GetVisualDescendants().OfType<Button>(), b => b.DataContext is InstallationChoice);
        Assert.Empty(constraints.GetVisualDescendants().OfType<Slider>());
        var installation = Assert.IsType<SectionInstallation>(model.PreviewInstallation);
        Assert.True(BendingCompatibility.Evaluate(BeamMechanics.GlobalBending,
            [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y)),
             new SectionDescription(profile, new SegmentBending.InstalledGeometry(installation))]).IsValid);

        Assert.True(model.CanConfirm);
        SectionDefinitionResult? result = null;
        model.CloseRequested += value => result = value;
        model.ConfirmCommand.Execute(null);
        Assert.Equal(installation, Assert.IsType<SegmentBending.InstalledGeometry>(result!.Bending).Installation);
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

    [Fact]
    public void APendingDimensionThatMakesTheAxesDifferAsksForTheAxisAndAppliesBoth()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new SectionDefinitionViewModel();
        model.SelectForm(SectionEditorType.RectangularHollow);
        Commit(model, "b", "50");
        Commit(model, "h", "50");
        Commit(model, "t", "10");
        Commit(model, "r", "0");
        var constraints = new SectionProjectConstraints { DataContext = model };
        var window = new Window { Content = constraints };
        window.Show();
        ArrangeSection(window, 320, 600);
        var choice = constraints.FindControl<ComboBox>("BendingAxisChoice")!;
        Assert.False(choice.IsEffectivelyVisible);
        Assert.True(model.CanConfirm);

        Input(model, "b").PendingText = "60";
        ArrangeSection(window, 320, 600);
        Assert.True(choice.IsEffectivelyVisible);
        Assert.False(model.CanConfirm);
        Assert.False(model.ConfirmCommand.CanExecute(null));
        choice.SelectedIndex = 1;

        Assert.Equal(SectionAxisDesignation.Z, model.SelectedAxis);
        Assert.False(Input(model, "b").IsPending);
        Assert.True(model.CanConfirm);
        SectionDefinitionResult? result = null;
        model.CloseRequested += value => result = value;
        model.ConfirmCommand.Execute(null);
        Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.Z), result!.Bending);
        Assert.Equal(.06, Assert.IsType<RectangularHollowSectionGeometry>(result.Section).Width.Meters, 12);
        window.Close();
    }

    // The name is edited in the detail header: the field exists after the pencil is pressed.
    private static TextBox NameBox(Page page)
    {
        if (!page.Editor.IsEditingName)
        {
            Assert.True(page.Editor.EditNameCommand.CanExecute(null));
            page.Editor.EditNameCommand.Execute(null);
            page.Layout();
        }
        return Assert.Single(page.View.GetVisualDescendants().OfType<TextBox>(),
            b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == Strings.SectionNameLabel);
    }

    private static void Press(Control target, Key key) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    [Theory]
    [InlineData("de-DE", SectionEditorType.ISection)]
    [InlineData("en-US", SectionEditorType.ISection)]
    [InlineData("de-DE", SectionEditorType.Manual)]
    [InlineData("en-US", SectionEditorType.Manual)]
    public async Task TypedCharactersKeepTheCaretAtTheInsertionPositionAndTheInputInPlace(string language, SectionEditorType type)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        var page = await Open();
        page.Editor.SelectForm(type);
        page.Layout();
        var box = page.View.GetVisualDescendants().OfType<TextBox>()
            .First(b => b.IsEffectivelyVisible && b.DataContext is SectionDefinitionInput);
        var input = (SectionDefinitionInput)box.DataContext!;
        Assert.True(box.Focus());
        box.ClearSelection();
        box.CaretIndex = 0;
        var presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        // The drawn caret, not only the logical index; Avalonia keeps these coordinates internal.
        var points = typeof(TextPresenter).GetMethod("GetCaretPoints", BindingFlags.Instance | BindingFlags.NonPublic)!;
        void AssertCaret(int index)
        {
            Assert.Equal(index, box.CaretIndex);
            var top = ((ValueTuple<Point, Point>)points.Invoke(presenter, null)!).Item1;
            Assert.InRange(Math.Abs(top.X - presenter.TextLayout.HitTestTextPosition(index).X), 0, 2);
        }
        void Type(string text)
        {
            box.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });
            page.Layout();
            Assert.True(box.IsFocused);
        }

        foreach (string digit in new[] { "4", "5", "6" }) { Type(digit); AssertCaret(input.PendingText.Length); }
        Press(box, Key.Left);
        Type("7");
        Assert.Equal("4576", input.PendingText);
        AssertCaret(3);
        Press(box, Key.Back);
        page.Layout();
        Assert.Equal("456", input.PendingText);
        AssertCaret(2);
        box.SelectAll();
        Type("12");
        Assert.Equal("12", input.PendingText);
        AssertCaret(2);
        Assert.Null(input.ConfirmedValue);
        Press(box, Key.Enter);
        page.Layout();
        Assert.NotNull(input.ConfirmedValue);
        Assert.Equal(2, box.CaretIndex);
        Assert.True(box.IsFocused);
        Assert.Contains(box, page.View.GetVisualDescendants().OfType<TextBox>());
        page.Window.Close();
    }

    [Fact]
    public async Task ApplyingAcceptsAPendingDimensionWithoutMovingTheFocus()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Open();
        page.Editor.SelectForm(SectionEditorType.Circle);
        page.Layout();
        var box = page.Box("d");
        var confirm = page.Part<Button>("ConfirmButton");
        int lost = 0;
        box.LostFocus += (_, _) => lost++;
        Assert.True(box.Focus());
        box.Text = "80";
        page.Layout();
        Assert.True(Input(page.Editor, "d").IsPending);
        Assert.True(confirm.IsEffectivelyEnabled);

        confirm.Command!.Execute(confirm.CommandParameter);

        Assert.Equal(0, lost);
        Assert.Equal(.08, Assert.IsType<CircleSectionGeometry>(page.Main.Setup.SelectedSection).Diameter.Meters, 12);
        Assert.Equal(ProjectSetupPage.Overview, page.Main.Setup.Page);
        page.Window.Close();
    }

    [Fact]
    public async Task TheOpenMainMenuProtectsATypedNameOnFocusLoss()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Open();
        page.Editor.SelectForm(SectionEditorType.Rectangle);
        page.Layout();
        var name = NameBox(page);
        Assert.True(name.Focus());
        name.Text = "Pending name";
        page.Main.SetMainMenuOpen(true);

        Assert.True(page.Box("h").Focus());
        page.Layout();

        Assert.True(page.Editor.IsEditingName);
        Assert.Equal("Pending name", page.Editor.PendingName);
        Assert.NotEqual("Pending name", page.Editor.DisplayName);
        page.Main.SetMainMenuOpen(false);
        page.Window.Close();
    }

    [Fact]
    public async Task TheNameFieldAcceptsWithEnterOrOnLeavingRevertsWithEscapeAndKeepsAnEmptyNameOpen()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Open();
        page.Editor.SelectForm(SectionEditorType.Rectangle);
        page.Layout();
        var automatic = page.Editor.DisplayName;
        var name = NameBox(page);

        Assert.True(name.Focus());
        name.Text = "Temporary";
        Press(name, Key.Escape);
        page.Layout();
        Assert.False(page.Editor.IsEditingName);
        Assert.Equal(automatic, page.Editor.DisplayName);
        Assert.Equal(automatic, name.Text);
        Assert.Equal(ProjectSetupPage.SectionDefinition, page.Main.Setup.Page);

        // The field closes with the edit; the pencil opens it again each time.
        name = NameBox(page);
        name.Text = "Kept";
        Press(name, Key.Enter);
        Assert.False(page.Editor.IsEditingName);
        Assert.Equal("Kept", page.Editor.DisplayName);
        Assert.Equal(ProjectSetupPage.SectionDefinition, page.Main.Setup.Page);

        name = NameBox(page);
        name.Text = "Left";
        Assert.True(page.Box("h").Focus());
        Assert.False(page.Editor.IsEditingName);
        Assert.Equal("Left", page.Editor.DisplayName);

        name = NameBox(page);
        Assert.True(name.Focus());
        name.Text = "  ";
        Assert.True(page.Box("h").Focus());
        page.Layout();
        Assert.True(page.Editor.IsEditingName);
        Assert.True(page.Editor.HasNameError);
        Assert.Contains("error", name.Classes);
        Assert.Equal(page.Editor.NameMessage, ToolTip.GetTip(name));

        page.Editor.ResetName();
        page.Layout();
        Assert.Equal(automatic, name.Text);

        // The longest name stays inside its field and moves no command.
        var confirm = page.Part<Button>("ConfirmButton");
        var commands = confirm.TranslatePoint(default, page.View);
        name = NameBox(page);
        var width = name.Bounds.Width;
        Assert.True(name.Focus());
        name.Text = new string('W', 120);
        Press(name, Key.Enter);
        page.Layout();
        Assert.Equal(120, page.Editor.DisplayName.Length);
        Assert.Equal(width, name.Bounds.Width);
        Assert.Equal(commands, confirm.TranslatePoint(default, page.View));
        page.Window.Close();
    }

    [Theory]
    [InlineData("de-DE", SectionEditorType.ISection, "tw", "6")]
    [InlineData("en-US", SectionEditorType.ISection, "tw", "6")]
    [InlineData("de-DE", SectionEditorType.Manual, "A", "7200")]
    [InlineData("en-US", SectionEditorType.Manual, "A", "7200")]
    public async Task AFieldErrorIsDescribedAtItsInputWithoutMovingTheForm(string language, SectionEditorType type, string key, string valid)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        var page = await Open();
        page.Editor.SelectForm(type);
        Fill(page.Editor, false);
        page.Layout();
        var box = page.Box(key);
        var input = Input(page.Editor, key);
        var position = box.TranslatePoint(default, page.View)!.Value;
        var size = box.Bounds.Size;
        Assert.Null(box.InnerRightContent);

        Assert.True(box.Focus());
        box.Text = "invalid";
        Assert.False(input.HasError);
        Enter(box);
        page.Layout();

        Assert.True(input.HasError);
        Assert.Contains("error", box.Classes);
        var icon = Assert.IsType<PathIcon>(box.InnerRightContent);
        Assert.False(icon.Focusable);
        Assert.False(icon.IsHitTestVisible);
        Assert.Equal(input.Error, ToolTip.GetTip(box));
        Assert.Equal(input.Error, AutomationProperties.GetHelpText(box));
        Assert.Equal(position, box.TranslatePoint(default, page.View)!.Value);
        Assert.Equal(size, box.Bounds.Size);
        Assert.True(box.IsFocused);

        // A click on the error mark is a click into the field: it confirms nothing.
        box.Text = "12x";
        page.Layout();
        int lost = 0;
        box.LostFocus += (_, _) => lost++;
        var point = icon.TranslatePoint(new Point(8, 8), page.Window)!.Value;
        var hit = page.Window.InputHitTest(point) as Control ?? box;
        Assert.True(hit == box || box.IsVisualAncestorOf(hit));
        var pointer = new Avalonia.Input.Pointer(73, PointerType.Mouse, true);
        hit.RaiseEvent(new PointerPressedEventArgs(hit, pointer, page.Window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        pointer.Capture(null);
        page.Layout();
        Assert.True(box.IsFocused);
        Assert.Equal(0, lost);
        Assert.True(input.IsPending);

        box.Text = valid;
        Enter(box);
        page.Layout();
        Assert.False(input.HasError);
        Assert.Null(box.InnerRightContent);
        Assert.DoesNotContain("error", box.Classes);
        page.Window.Close();
    }

    [Fact]
    public async Task TheRadiusHintOpensWithFocusAndEscapeClosesOnlyTheHint()
    {
        using var environment = new DesktopControlEnvironment();
        var page = await Open();
        page.Editor.SelectForm(SectionEditorType.ISection);
        page.Layout();
        var hint = Assert.Single(page.View.GetVisualDescendants().OfType<SectionInputHint>(), h => h.IsEffectivelyVisible);
        Assert.Equal(Strings.SectionDefinitionRadiusHint, hint.Message);

        Assert.True(hint.Focus(NavigationMethod.Tab));
        Dispatcher.UIThread.RunJobs();
        Assert.True(ToolTip.GetIsOpen(hint));
        Press(hint, Key.Escape);

        Assert.False(ToolTip.GetIsOpen(hint));
        Assert.Equal(ProjectSetupPage.SectionDefinition, page.Main.Setup.Page);
        page.Window.Close();
    }

    public static TheoryData<string, int, int, bool> PageSizes()
    {
        var data = new TheoryData<string, int, int, bool>();
        foreach (var language in new[] { "de-DE", "en-US" })
            foreach (var (width, height) in new[] { (1000, 600), (1100, 650), (1300, 800) })
            {
                data.Add(language, width, height, false);
                data.Add(language, width, height, true);
            }
        return data;
    }

    /// <summary>Every form in both unit systems: the commands stay in the window, the mask scrolls to each input and
    /// nothing is wider than its area or clipped.</summary>
    [Theory]
    [MemberData(nameof(PageSizes))]
    public async Task TheDefinitionPageKeepsCommandsAndInputsReachableInEverySizeAndUnitSystem(string language, int width, int height,
        bool imperial)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        var page = await Open();
        page.Editor.ApplyResultPresentation(new(imperial ? UnitProfile.UnitedStates : UnitProfile.Default));
        void Layout() => ArrangeSection(page.Window, width, height);
        Rect? commands = null;
        foreach (var type in page.Editor.ShapeChoices.Select(f => f.Value).ToArray())
        {
            page.Editor.SelectForm(type);
            Layout();
            Check();
            Fill(page.Editor);
            Layout();
            Check();
        }
        page.Window.Close();

        void Check()
        {
            var confirm = page.Part<Button>("ConfirmButton");
            var bounds = new Rect(confirm.TranslatePoint(default, page.View)!.Value, confirm.Bounds.Size);
            Assert.True(bounds.Left >= 0 && bounds.Right <= width && bounds.Top >= 0 && bounds.Bottom <= height, $"{page.Editor.Type}: {bounds}");
            Assert.Equal((commands ??= bounds).Position, bounds.Position);
            var cancel = Assert.Single(page.View.GetVisualDescendants().OfType<Button>(),
                b => b.IsEffectivelyVisible && ReferenceEquals(b.Command, page.Editor.Host!.BackCommand));
            Assert.True(cancel.TranslatePoint(default, page.View)!.Value.X + cancel.Bounds.Width <= bounds.Left);
            var inputs = page.View.GetVisualDescendants().OfType<TextBox>()
                .Where(b => b.IsEffectivelyVisible && b.DataContext is SectionDefinitionInput).ToArray();
            Assert.Equal(page.Editor.Parameters.Count, inputs.Length);
            // Parametric dimensions form one column: every input starts at the same place.
            if (!page.Editor.IsManual) Assert.Single(inputs.Select(b => b.TranslatePoint(default, page.View)!.Value.X).Distinct());
            foreach (var box in inputs)
            {
                Assert.Equal(88, box.Bounds.Width);
                box.BringIntoView();
                Layout();
                var scroll = box.FindAncestorOfType<ScrollViewer>()!;
                var at = new Rect(box.TranslatePoint(default, scroll)!.Value, box.Bounds.Size);
                Assert.True(at.Left >= 0 && at.Right <= scroll.Bounds.Width + .5 && at.Top >= -.5 && at.Bottom <= scroll.Bounds.Height + .5,
                    $"{page.Editor.Type}: unreachable input {at} in {scroll.Bounds}");
                var row = Assert.IsType<Grid>(box.Parent);
                Assert.True(row.Bounds.Width >= row.Children.OfType<Control>().Max(c => c.Bounds.Right) - .5,
                    $"{page.Editor.Type}: input row overflows");
            }
            foreach (var scroll in page.View.GetVisualDescendants().OfType<ScrollViewer>()
                         .Where(s => s.IsEffectivelyVisible && s.FindAncestorOfType<TextBox>() is null))
                Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 1, $"{page.Editor.Type}: horizontal overflow");
            foreach (var text in inputs.SelectMany(b => ((Grid)b.Parent!).GetVisualDescendants().OfType<TextBlock>())
                         .Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text) && t.FindAncestorOfType<TextBox>() is null))
                Assert.True(text.Bounds.Height + 1 >= text.TextLayout.Height && text.Bounds.Width + 1 >= text.TextLayout.Width,
                    $"{page.Editor.Type}: clipped {text.Text}");
        }
    }
}
