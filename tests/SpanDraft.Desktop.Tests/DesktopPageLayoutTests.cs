using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>Layout invariants shared by the pages of the start and setup flow.</summary>
[Collection("Avalonia")]
public sealed class DesktopPageLayoutTests
{
    [Theory]
    [InlineData("de-DE", 1300, 800)] [InlineData("en-US", 1300, 800)]
    [InlineData("de-DE", 1100, 650)] [InlineData("en-US", 1100, 650)]
    public async Task NavigatingBetweenStartSetupSectionAndMaterialKeepsThePageHeaderInPlace(string culture, int width, int height)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var (window, main) = await Shell(width, height);
        var pages = new List<(string Page, Rect Header, Rect Title, Rect? Actions)> { Measure("start") };
        main.NewCommand.Execute(null); Arrange(window, width, height);
        var dialog = window.Part<Border>("SetupDialog");
        var header = window.Part<Border>("SetupHeader");
        var footer = window.Part<Border>("SetupFooter");
        var title = window.Part<TextBlock>("SetupTitle");
        Assert.True(In(dialog, window).Contains(In(header, window)));
        Assert.True(In(dialog, window).Contains(In(footer, window)));
        Assert.True(In(header, window).Contains(In(title, window)));
        Assert.Single(title.TextLayout.TextLines);
        Assert.True(title.TextLayout.WidthIncludingTrailingWhitespace <= title.Bounds.Width + 0.5);
        var apply = In(window.Part<Button>("ApplySetupButton"), window);
        var cancel = In(window.Part<Button>("CancelSetupButton"), window);
        Assert.True(In(footer, window).Contains(apply.Union(cancel)));
        Assert.Equal(apply.Top, cancel.Top, 0.5);
        Assert.Equal(apply.Bottom, cancel.Bottom, 0.5);
        Assert.Equal(In(dialog, window).Right - apply.Right, In(title, window).Left - In(dialog, window).Left, 0.5);
        main.Setup.ShowSections(); Arrange(window, width, height); pages.Add(Measure("section gallery"));
        main.Setup.Definition!.SelectForm(SectionEditorType.ISection); Arrange(window, width, height); pages.Add(Measure("section form"));
        main.Setup.ShowOverview(); main.Setup.ShowMaterials(); Arrange(window, width, height); pages.Add(Measure("material"));

        var first = pages[0];
        foreach (var page in pages)
        {
            Assert.True(first.Header == page.Header, $"{page.Page}: header {page.Header} differs from {first.Header}");
            Assert.True(Math.Abs(first.Title.Left - page.Title.Left) < 0.5 && Math.Abs(first.Title.Top - page.Title.Top) < 0.5
                && Math.Abs(first.Title.Height - page.Title.Height) < 0.5, $"{page.Page}: title {page.Title} differs from {first.Title}");
        }
        var actions = pages.Where(p => p.Actions is not null).Select(p => p.Actions!.Value).ToArray();
        Assert.Equal(3, actions.Length);
        Assert.All(actions, a =>
        {
            Assert.Equal(actions[0].Top, a.Top, 0.5); Assert.Equal(actions[0].Bottom, a.Bottom, 0.5); Assert.Equal(actions[0].Right, a.Right, 0.5);
            Assert.Equal(width - first.Title.Left, a.Right, 0.5);
        });
        window.Close();

        (string, Rect, Rect, Rect?) Measure(string page)
        {
            // One page title per page; its header is the bar it sits in, whatever that bar is built from.
            var title = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("pageTitle") && t.IsEffectivelyVisible && (page == "start" || t.FindAncestorOfType<ProjectSetupView>() is not null));
            var header = title.GetVisualAncestors().OfType<Border>().First(b => b.BorderThickness.Bottom > 0);
            Assert.Single(title.TextLayout.TextLines);
            Assert.True(title.TextLayout.WidthIncludingTrailingWhitespace <= title.Bounds.Width + 0.5, $"{page}: title clipped");
            var buttons = header.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content is string).Select(b => In(b, window)).ToArray();
            Rect? actions = buttons.Length == 0 ? null : buttons.Aggregate((a, b) => a.Union(b));
            if (actions is { } bounds) Assert.True(In(header, window).Contains(bounds), $"{page}: actions outside the header");
            return (page, In(header, window), In(title, window), actions);
        }
    }

    [Theory]
    [InlineData("de-DE", 1300, 800)] [InlineData("en-US", 1300, 800)]
    [InlineData("de-DE", 1100, 650)] [InlineData("en-US", 1100, 650)]
    public async Task MaterialCategoryAndSourceSelectorsAlignAndFilterIndependently(string culture, int width, int height)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var (window, main) = await Shell(width, height);
        main.NewCommand.Execute(null); main.Setup.ShowMaterials(); Arrange(window, width, height);
        var view = Assert.Single(window.GetVisualDescendants().OfType<MaterialSelectionView>());
        var selection = (MaterialSelectionViewModel)main.Setup.CurrentStep!;
        // The two-column browser replaces the mutually exclusive sidebar with two keyboard selectors.
        var categories = view.Part<ComboBox>("MaterialFilters");
        var sources = view.Part<ComboBox>("MaterialSources");
        Assert.Equal(selection.CategoryFilters, categories.Items.Cast<MaterialFilter>());
        Assert.Equal(new[] { Strings.AllSources, Strings.PickerProject, Strings.MyMaterials, Strings.BuiltInMaterials },
            sources.Items.Cast<MaterialFilter>().Select(f => f.Label));
        Assert.Equal(In(categories, window).Top, In(sources, window).Top, .5);
        Assert.Equal(categories.Bounds.Height, sources.Bounds.Height, .5);
        Assert.True(In(categories, window).Right < In(sources, window).Left);
        Assert.True(In(sources, window).Right < In(view.Part<Button>("NewMaterialButton"), window).Left);
        Assert.True(sources.Focus());
        sources.SelectedItem = selection.BuiltInFilter;
        var category = selection.CategoryFilters.First(f => f.Category == selection.BuiltInEntries[0].Material.Category);
        categories.SelectedItem = category;
        Arrange(window, width, height);
        Assert.Same(selection.BuiltInFilter, sources.SelectedItem);
        Assert.Same(category, categories.SelectedItem);
        Assert.Equal(selection.BuiltInEntries.Where(e => e.Material.Category == category.Category), selection.FilteredEntries);
        sources.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Up });
        Arrange(window, width, height);
        Assert.Same(selection.UserFilter, selection.SourceFilter);
        Assert.Same(category, selection.CategoryFilter);
        Assert.Empty(selection.FilteredEntries);
        sources.SelectedIndex = 0;
        categories.SelectedIndex = 0;
        Arrange(window, width, height);
        Assert.Equal(selection.AllEntries, selection.FilteredEntries);
        window.Close();
    }

    [Theory]
    [InlineData("de-DE", 1300, 800)] [InlineData("en-US", 1300, 800)]
    [InlineData("de-DE", 1100, 650)] [InlineData("en-US", 1100, 650)]
    [InlineData("de-DE", 1600, 900)] [InlineData("en-US", 1600, 900)]
    public async Task SectionGalleryIsCenteredBelowItsSingleTitle(string culture, int width, int height)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var (window, main) = await Shell(width, height);
        main.NewCommand.Execute(null); main.Setup.ShowSections(); Arrange(window, width, height);
        var view = Assert.Single(window.GetVisualDescendants().OfType<SectionDefinitionView>());
        var title = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("pageTitle") && t.IsEffectivelyVisible);
        var chooser = view.FindControl<StackPanel>("FormChooser")!;
        var group = view.FindControl<TextBlock>("ParametricGroupTitle")!;
        Assert.Contains("sectionTitle", group.Classes);
        var viewport = view.FindControl<ScrollViewer>("GalleryScroll")!.GetVisualDescendants().OfType<ScrollContentPresenter>().Single();
        var viewportBounds = In(viewport, window);
        var chooserBounds = In(chooser, window);
        Assert.Equal(chooserBounds.Left - viewportBounds.Left, viewportBounds.Right - chooserBounds.Right, 0.5);
        Assert.Equal(chooserBounds.Left, In(group, window).Left, 0.5);
        Assert.True(In(title, window).Bottom < In(group, window).Top);
        var grid = Assert.Single(chooser.GetVisualDescendants().OfType<UniformGrid>());
        Assert.Equal(4, grid.Columns);
        var tiles = grid.Children.OfType<Control>().Select(c => c.GetVisualDescendants().OfType<Button>().First()).ToArray();
        Assert.Equal(8, tiles.Length);
        var manual = view.FindControl<Button>("ManualFormButton")!;
        foreach (var tile in tiles)
        {
            Assert.Equal(tiles[0].Bounds.Size, tile.Bounds.Size);
            Assert.True(tile.Bounds.Width > tile.Bounds.Height, "tiles stay a landscape gallery, not a compact strip");
            foreach (var text in tile.GetVisualDescendants().OfType<TextBlock>().Where(t => !string.IsNullOrEmpty(t.Text)))
                Assert.True(text.TextLayout.Width <= text.Bounds.Width + 0.5);
        }
        // The custom entry is a different way in, but it shares the gallery's edges.
        Assert.Equal(In(tiles[0], window).Left, In(manual, window).Left, 0.5);
        Assert.Equal(In(tiles[3], window).Right, In(manual, window).Right, 1.0);
        Assert.True(manual.Bounds.Height < tiles[0].Bounds.Height);
        window.Close();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public async Task SegmentDialogLocksOnlyItsOwnerAndScrollsNewCardsIntoView(string culture)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        const int width = 1300;
        var (window, main) = await Shell(width, 1000);
        var start = Assert.Single(window.GetVisualDescendants().OfType<StartPageView>());
        Capture("01-start", 1000);
        main.NewCommand.Execute(null);
        Arrange(window, width, 1000);
        Assert.Same(start, Assert.Single(window.GetVisualDescendants().OfType<StartPageView>()));
        Assert.False(start.IsEffectivelyEnabled);
        Assert.False(start.Part<Button>("NewProjectButton").Focus());
        var first = window.FirstCard();
        Assert.Equal(Strings.SingleBeam, first.Part<TextBlock>("SegmentTitle").Text);
        Assert.False(window.Part<TextBlock>("SegmentsTitle").IsEffectivelyVisible);
        Assert.True(window.Part<Border>("SetupDialog").Bounds.Height < start.Bounds.Height - 32);
        Assert.True(first.Part<TextBox>("SetupLengthInput").IsFocused);
        Assert.False(first.Part<Button>("EditSectionButton").IsEffectivelyVisible);
        Assert.False(first.Part<Button>("EditMaterialButton").IsEffectivelyVisible);
        Capture("02-create", 1000);
        main.Setup.SelectedSection = new RectangleSectionGeometry(Mm(50), Mm(50));
        Arrange(window, width, 1000);
        Assert.Equal(2, first.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("orientation")));
        Assert.True(first.Part<Button>("OtherAngleButton").IsEffectivelyVisible);
        Capture("07-square", 1000);
        var setup = main.Setup;
        var steel = main.BuiltInMaterials!.Find("X5CrNi18-10")!;
        setup.LengthInput.Begin();
        setup.LengthInput.Text = "2000";
        Assert.True(setup.LengthInput.Confirm());
        setup.SelectedMaterial = main.BuiltInMaterials.Find("S235JR")!;
        setup.SelectedSection = new TSectionGeometry(Mm(60), Mm(60), Mm(7), Mm(7), Mm(0));
        Arrange(window, width, 1000);
        Capture("06-new-project", 1000);
        var dialogs = new ProjectDialogs(window);
        var local = new MaterialEditorViewModel(setup, setup.SelectedMaterial, SetupEditorMode.ProjectDraft);
        var edit = dialogs.ShowMaterialEditorAsync(local);
        Arrange(window, width, 650);
        var form = Assert.Single(window.GetVisualDescendants().OfType<WorkspaceForm>());
        // The page stays behind the form; it is locked, not removed.
        Assert.True(first.IsEffectivelyVisible);
        Assert.False(first.IsEffectivelyEnabled);
        Assert.False(start.IsEffectivelyEnabled);
        Assert.True(form.Part<TextBox>("MaterialNameInput").IsFocused);
        Assert.Equal(Strings.UseFor(setup.Cards[0].Title), form.Part<Button>("Accept").Content);
        Assert.True(In(form.Part<Button>("Accept"), window).Bottom <= 650);
        Capture("09-material", 650);
        form.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Assert.True(edit.IsCompletedSuccessfully);
        var information = dialogs.EditInformationAsync(new ProjectInfoEditor(null));
        Arrange(window, width, 1000);
        form = Assert.Single(window.GetVisualDescendants().OfType<WorkspaceForm>());
        Assert.True(form.Part<TextBox>("CalculationTitleInput").IsFocused);
        Capture("10-info", 1000);
        form.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Assert.False(await information);
        Arrange(window, width, 1000);
        Assert.True(first.IsEffectivelyVisible);
        setup.ShowMaterials();
        Arrange(window, width, 1000);
        Capture("13-material-library", 1000);
        setup.ShowOverview();
        Arrange(window, width, 1000);
        var other = first.Part<Button>("OtherAngleButton");
        Assert.True(other.Focus());
        other.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Arrange(window, width, 1000);
        Assert.True(setup.IsOverview);
        var angle = Assert.IsType<TextBox>(window.FocusManager!.GetFocusedElement());
        Assert.Equal("AngleInput", angle.Name);
        Assert.Null(FlyoutBase.GetAttachedFlyout(other));
        Assert.Same(Assert.Single(first.GetVisualDescendants().OfType<SegmentEditor>()), angle.FindAncestorOfType<SegmentEditor>());
        Assert.True(In(first.Part<Button>("MaterialCardButton"), window).Bottom <= In(other, window).Top);
        Assert.True(In(other, window).Bottom <= In(angle, window).Top);
        Capture("create-inline", 1000);
        var original = setup.Bending;
        angle.Text = "45";
        Assert.Equal("45°", setup.SelectedCard.Orientation);
        angle.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Arrange(window, width, 1000);
        Assert.Equal(original, setup.Bending);
        Assert.True(other.IsFocused);
        other.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Arrange(window, width, 1000);
        angle = Assert.IsType<TextBox>(window.FocusManager!.GetFocusedElement());
        angle.Text = "45";
        angle.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Arrange(window, width, 1000);
        Assert.Equal("45°", setup.Cards[0].Orientation);
        setup.SelectedSection = new ISectionGeometry(Mm(100), Mm(100), Mm(10), Mm(12), Mm(5));
        setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(Math.PI / 4));
        Arrange(window, width, 1000);
        var diagonal = first.Part<Control>("InstalledIcon");
        var upright = first.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("orientation"))
            .GetVisualDescendants().OfType<SpanDraft.Desktop.Controls.SectionShapeIcon>().Single();
        Assert.True(diagonal.IsEffectivelyVisible);
        Assert.True(diagonal.Bounds.Width * Math.Sqrt(2) <= upright.Bounds.Width + 1);
        Capture("08-diagonal", 1000);
        setup.Cards[0].Orientations[0].Command.Execute(null);
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 1;
        setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        setup.SelectedSegmentIndex = 0;
        Arrange(window, width, 1000);
        Assert.True(other.Focus());
        other.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Arrange(window, width, 1000);
        angle = Assert.IsType<TextBox>(window.FocusManager!.GetFocusedElement());
        var presetLabels = first.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("orientation"))
            .SelectMany(b => b.GetVisualDescendants().OfType<TextBlock>()).Where(t => t.IsEffectivelyVisible);
        Assert.Equal(new[] { "0°", "90°" }, presetLabels.Select(t => t.Text));
        Assert.Equal(2, window.GetVisualDescendants().OfType<SegmentEditor>().Count());
        var slider = first.Part<Slider>("DraftAngleSlider");
        Assert.True(slider.Focus());
        slider.SetCurrentValue(RangeBase.ValueProperty, 77d);
        Assert.Equal(90, slider.Value);
        Assert.Equal("90", angle.Text);
        Assert.Equal(SectionInstallation.QuarterTurn, setup.Cards[0].Installation);
        Capture("create-discrete", 1000);
        Assert.True(angle.Focus());
        angle.Text = "-82";
        Assert.Equal(-90, slider.Value);
        angle.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Arrange(window, width, 1000);
        Assert.Equal(SectionInstallation.Zero.AddQuarterTurns(3), setup.Cards[0].Installation);
        setup.Cards[1].RemoveCommand.Execute(null);
        Assert.False(setup.Cards[0].DiscreteInstallation);
        window.Height = 650;
        setup.DuplicateSegment(setup.Cards[0].Id);
        Arrange(window, width, 650);
        var second = window.Cards()[1];
        var openSecond = second.Part<Button>("OtherAngleButton");
        openSecond.Focus();
        openSecond.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Arrange(window, width, 650);
        var secondAngle = second.Part<TextBox>("AngleInput");
        Assert.True(secondAngle.IsFocused);
        Assert.True(In(window.Part<ScrollViewer>("SetupScroll"), window).Contains(In(second.Part<Border>("AnglePanel"), window)));
        secondAngle.Text = "32";
        Arrange(window, width, 650);
        Assert.Equal(32, setup.Cards[1].Degrees, 8);
        Assert.Equal(-90, setup.Cards[0].Degrees);
        Assert.True(first.Part<Border>("AnglePanel").IsVisible);
        Capture("create-two-editors", 650);
        secondAngle.Text = "-";
        Assert.True(setup.Cards[1].HasAngleError);
        Assert.False(setup.Cards[0].HasAngleError);
        secondAngle.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Assert.False(setup.Cards[1].HasAngleError);
        Assert.Equal(-90, setup.Cards[1].Degrees);
        setup.Cards[1].RemoveCommand.Execute(null);
        window.Height = 1000;
        Arrange(window, width, 1000);
        for (int i = 0; i < 3; i++)
        {
            if (i > 0) setup.AddSegmentCommand.Execute(null);
            setup.SelectedSegmentIndex = i;
            var input = setup.Cards[i].LengthInput;
            input.Begin();
            input.Text = (1200 + i * 300).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(input.Confirm());
            setup.SelectedMaterial = i == 2 ? main.BuiltInMaterials!.Find("S235JR")! : steel;
            setup.SelectedSection = i switch
            {
                0 => new ISectionGeometry(Mm(200), Mm(100), Mm(6), Mm(10), Mm(8)),
                1 => new CircleSectionGeometry(Mm(60)),
                _ => new RectangleSectionGeometry(Mm(50), Mm(50))
            };
            if (i == 0) setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(Math.PI / 6));
        }
        Assert.True(await setup.ConfirmAsync());
        Arrange(window, width, 1000);
        var editor = Assert.Single(window.GetVisualDescendants().OfType<EditorView>());
        main.EditProject();
        Arrange(window, width, 1000);
        Assert.Same(editor, Assert.Single(window.GetVisualDescendants().OfType<EditorView>()));
        Assert.False(editor.IsEffectivelyEnabled);
        Assert.True(window.Part<Border>("SetupDialog").Bounds.Width <= 680);
        // D1 keeps all segment actions in the model panel, with one active form.
        var draftPanel = window.Part<ContentControl>("DraftPanel");
        Button[] Menus() => draftPanel.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RowMenu").ToArray();
        Border Select(int index)
        {
            main.Setup.SelectedSegmentIndex = index;
            Arrange(window, width, 1000);
            var active = Assert.Single(window.Cards(), c => c.IsEffectivelyVisible);
            Assert.Same(main.Setup.Cards[index], active.DataContext);
            return active;
        }
        Assert.Equal(3, Menus().Length);
        Assert.Equal(3, main.Setup.Cards.Count);
        Assert.Single(window.Cards());
        Assert.Single(window.GetVisualDescendants().OfType<SegmentEditor>());
        Assert.False(Select(1).Part<Grid>("OrientationRow").IsEffectivelyVisible);
        var installed = Select(0);
        var icon = installed.Part<Control>("InstalledIcon");
        Assert.True(icon.IsEffectivelyVisible);
        Assert.Equal(-30, Assert.IsType<RotateTransform>(icon.RenderTransform).Angle, 8);
        Assert.Equal(culture == "de-DE" ? "ES" : "SS", main.Setup.Cards[0].CategoryCode);
        Assert.Equal("30°", installed.Part<TextBlock>("SectionAxisDescription").Text);
        Assert.Equal(FontWeight.SemiBold, installed.Part<TextBlock>("SectionDescription").FontWeight);
        var chosen = Assert.Single(Select(2).GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("orientation") && b.Classes.Contains("selected"));
        Assert.Contains("selected", chosen.Classes);
        var square = Assert.Single(chosen.GetVisualDescendants().OfType<SpanDraft.Desktop.Controls.SectionShapeIcon>()).Profile!;
        Assert.Equal(square.Width, square.Height);
        Assert.Equal(culture == "de-DE" ? "KS" : "St", main.Setup.Cards[2].CategoryCode);
        Assert.Equal("0°", Assert.Single(chosen.GetVisualDescendants().OfType<TextBlock>()).Text);
        installed = Select(0);
        Capture("03-sections", 1000);
        foreach (bool sections in new[] { true, false })
        {
            var anchor = installed.Part<Button>(sections ? "SectionCardButton" : "MaterialCardButton");
            anchor.Focus();
            anchor.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Arrange(window, width, 1000);
            var popup = Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(anchor));
            var picker = Assert.IsType<DefinitionPicker>(popup.Content);
            var pickerScroll = Assert.Single(picker.Children.OfType<ScrollViewer>());
            Assert.Equal(ScrollBarVisibility.Disabled, pickerScroll.HorizontalScrollBarVisibility);
            Assert.True(pickerScroll.Extent.Width <= pickerScroll.Viewport.Width + 1);
            foreach (var outer in picker.GetVisualAncestors().OfType<ScrollViewer>())
                Assert.True(outer.Extent.Width <= outer.Viewport.Width + 1, "The flyout itself must not scroll horizontally");
            var presenter = picker.FindAncestorOfType<FlyoutPresenter>()!;
            Assert.True(picker.Bounds.Width <= presenter.Bounds.Width - 2);
            Assert.True(Assert.Single(picker.Children.OfType<TextBox>()).IsFocused);
            Assert.Equal(2, picker.GetVisualDescendants().OfType<Button>().Count(b => b.Content is string));
            var texts = picker.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Single(texts, text => text == "✓");
            Assert.Contains(Strings.PickerProject, texts);
            if (sections)
            {
                Assert.Equal(3, texts.Count(t => t?.StartsWith("I  ") == true && t.Contains("\nW  ")));
                Assert.Single(texts, t => t?.StartsWith("I  ") == true && t.Contains(" – "));
            }
            else Assert.Contains(texts, t => t?.Contains("1.4301") == true && t.Contains(main.Setup.Cards[1].Title));
            Capture(sections ? "11-sections-picker" : "12-materials-picker", 1000);
            popup.Hide();
            Arrange(window, width, 1000);
        }
        var menu = Menus()[0];
        var flyout = Assert.IsType<MenuFlyout>(menu.Flyout);
        flyout.ShowAt(menu);
        Arrange(window, width, 1000);
        Assert.True(flyout.IsOpen);
        Capture("05-menu", 1000);
        flyout.Hide();
        var round = Select(1);
        var pencil = round.Part<Button>("EditMaterialButton");
        Assert.True(pencil.Focus());
        pencil.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Assert.Equal(1, main.Setup.SelectedSegmentIndex);
        Assert.True(main.Setup.MaterialEditor!.IsProjectDraft);
        main.Setup.Escape();
        Arrange(window, width, 1000);
        Assert.True(pencil.IsFocused);
        var sectionPencil = round.Part<Button>("EditSectionButton");
        Assert.True(sectionPencil.Focus());
        sectionPencil.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Arrange(window, width, 1000);
        Assert.True(main.Setup.IsSectionDefinition);
        main.Setup.Escape();
        Arrange(window, width, 1000);
        Assert.True(sectionPencil.IsFocused);
        window.Height = 650;
        Arrange(window, width, 650);
        // Compare equal content heights. The round profile above has no orientation controls.
        main.Setup.SelectedSegmentIndex = main.Setup.Cards.Count - 1;
        Arrange(window, width, 650);
        var header = In(window.Part<Border>("DockHeader"), window);
        var footer = In(window.Part<Border>("SetupFooter"), window);
        for (int i = 0; i < 3; i++)
        {
            main.Setup.Cards[^1].DuplicateCommand.Execute(null);
            Arrange(window, width, 650);
        }
        var scroll = window.Part<ScrollViewer>("SetupScroll");
        Assert.Equal(6, main.Setup.Cards.Count);
        Assert.Single(window.Cards());
        Assert.Single(window.GetVisualDescendants().OfType<SegmentEditor>());
        Assert.Equal(6, Menus().Length);
        Assert.Same(main.Setup.Cards[^1], Assert.Single(window.Cards(), c => c.IsEffectivelyVisible).DataContext);
        var list = draftPanel.Part<ScrollViewer>("ModelScroll");
        Assert.True(In(list, window).Contains(In(Menus()[^1], window)), $"List {In(list, window)} menu {In(Menus()[^1], window)} offset {list.Offset} extent {list.Extent}");
        if (list.Extent.Height > list.Viewport.Height) Assert.True(list.Offset.Y > 0);
        Assert.Equal(ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
        Assert.Equal(header, In(window.Part<Border>("DockHeader"), window));
        Assert.Equal(footer, In(window.Part<Border>("SetupFooter"), window));
        var last = window.Cards()[^1].Part<TextBox>("SetupLengthInput");
        Assert.True(last.IsFocused);
        Assert.True(In(scroll, window).Contains(In(last, window)));
        Capture("04-six", 650);
        main.OpenLibrary(true, forSelection: true);
        Arrange(window, width, 650);
        var library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        Assert.True(library.IsSelection);
        Assert.Equal(3, library.Entries.Count);
        Assert.All(library.Entries, item => Assert.True(item.IsProject));
        Assert.False(library.DeleteCommand.CanExecute(null));
        Assert.True(library.UseCommand.CanExecute(null));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b =>
            b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) is "Individuell anpassen…" or "Customize locally…");
        Capture("14-section-library", 650);
        var selected = library.Selected;
        Assert.True(selected!.IsCurrent);
        Assert.Contains("I  ", library.Metrics);
        Assert.Contains("W  ", library.Metrics);
        library.CreateCommand.Execute(null);
        Assert.True(main.Setup.IsSectionDefinition);
        main.Setup.Escape();
        Assert.Same(library, main.CurrentViewModel);
        Assert.Same(selected, library.Selected);
        library.UseCommand.Execute(null);
        Assert.True(main.Setup.IsOverview);
        main.Setup.Cards[1].ChangeSectionCommand.Execute(null);
        Assert.True(main.Setup.IsSectionDefinition);
        Assert.True(await main.Setup.Definition!.ConfirmAsync());
        Assert.Same(main.Setup, main.CurrentViewModel);
        Assert.True(main.Setup.IsOverview);
        Assert.Equal(1, main.Setup.SelectedSegmentIndex);
        main.OpenLibrary(true, forSelection: true);
        library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        library.BackCommand.Execute(null);
        Arrange(window, width, 650);
        Assert.Same(main.Setup, main.CurrentViewModel);

        window.Close();

        static Length Mm(double value) => Length.FromMillimeters(value);
        void Capture(string name, int height)
        {
            if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is not { Length: > 0 } directory) return;
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"{name}-{culture}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
    }

    [Theory]
    [InlineData("de-DE", 1300, 800)]
    [InlineData("en-US", 1300, 800)]
    [InlineData("de-DE", 1100, 650)]
    [InlineData("en-US", 1100, 650)]
    public async Task MaterialLibraryKeepsTargetSeparateFromBrowsing(string culture, int width, int height)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        var (window, main) = await Shell(width, height);
        Assert.Null(await main.SaveMaterialAsync(MaterialTestEntries.Entry("X2CrNiMo17-12-2 · A")));
        main.MaterialsCommand.Execute(null);
        var standalone = Assert.IsType<MaterialSelectionViewModel>(main.CurrentViewModel);
        standalone.SelectedEntry = Assert.Single(standalone.UserEntries);
        Arrange(window, width, height);
        Assert.DoesNotContain(standalone.ProjectFilter, standalone.SourceFilters);
        Assert.DoesNotContain(standalone.AllEntries, entry => entry.IsProject);
        Assert.False(standalone.ShowMenu);
        CheckActions(3);
        Capture("19-standalone-" + width, height);
        var search = window.Part<TextBox>("MaterialSearchInput");
        Assert.Equal(width == 1100 ? Strings.PickerSearch : Strings.MaterialSearchHint, search.PlaceholderText);
        var allSources = standalone.SourceFilter;
        standalone.SourceFilter = standalone.UserFilter;
        Assert.Equal(new[] { Strings.CategoryStainlessSteel }, standalone.Rows.OfType<MaterialGroupRow>().Select(g => g.Title));
        standalone.SourceFilter = allSources;
        Assert.Equal(MaterialSelectionViewModel.Categories().Select(c => c.Label).Where(label => standalone.AllEntries.Any(e => e.CategoryLabel == label)),
            standalone.Rows.OfType<MaterialGroupRow>().Select(g => g.Title));
        standalone.BackCommand.Execute(null);
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        setup.SelectedMaterial = main.BuiltInMaterials!.Find("S235JR")!;
        int target = width == 1100 ? 11 : 1;
        for (int i = 0; i < target; i++) setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = target;
        var alloy = main.BuiltInMaterials!.All.First(m => m.Category == Core.Materials.MaterialCategory.AlloySteel);
        setup.SelectedMaterial = new Core.Materials.Material(alloy.Name, alloy.YoungsModulus, Pressure.FromMegapascals(700),
            alloy.StrengthType!.Value, alloy.Density, alloy.PoissonRatio, alloy.Category, alloy.MaterialNumber, alloy.OtherStandards, alloy.Note);
        setup.ShowMaterials();

        Arrange(window, width, height);
        var materials = Assert.IsType<MaterialSelectionViewModel>(setup.CurrentStep);
        var current = Assert.Single(materials.FilteredEntries, e => e.IsCurrent);
        Assert.Same(current, materials.SelectedEntry);
        // The project snapshots lead; the user's and the built-in materials share the category groups below.
        Assert.Equal(Strings.PickerProject, Assert.IsType<MaterialGroupRow>(materials.Rows[0]).Title);
        Assert.Same(current, materials.Rows[1]);
        var stainless = materials.Rows.SkipWhile(r => r is not MaterialGroupRow { Category: Core.Materials.MaterialCategory.StainlessSteel })
            .Skip(1).TakeWhile(r => r is MaterialSelectionItem).Cast<MaterialSelectionItem>().ToArray();
        Assert.Equal(MaterialSelectionKind.User, stainless[0].Kind);
        Assert.Contains(stainless, e => e.Kind == MaterialSelectionKind.BuiltIn);
        var actions = window.Part<UniformGrid>("MaterialDetailActions");
        Assert.All(actions.Children.Where(c => c.IsVisible), c => Assert.True(c.Bounds.Right <= actions.Bounds.Width + 1));
        Assert.True(In(actions, window).Bottom <= height, In(actions, window).ToString());
        CheckActions(1, selection: true);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b =>
            b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) is "Individuell anpassen…" or "Customize locally…");
        Capture("15-project-" + width, height);
        materials.SelectedEntry = Assert.Single(materials.UserEntries);
        Arrange(window, width, height);
        Assert.True(materials.ShowMenu);
        Assert.True(current.IsCurrent);
        Assert.False(materials.SelectedEntry.IsCurrent);
        CheckActions(3, selection: true);
        Capture("16-user-" + width, height);
        materials.SelectedEntry = materials.BuiltInEntries.First(e => e.Material == alloy);

        Arrange(window, width, height);
        Assert.True(materials.UseSelectedCommand.CanExecute(null));
        Assert.False(materials.ShowDelete);
        Assert.True(In(actions, window).Bottom <= height, In(actions, window).ToString());
        CheckActions(1, selection: true);
        Capture("17-built-in-" + width, height);
        materials.UseSelectedCommand.Execute(null);
        Assert.True(setup.IsOverview);
        Assert.Same(alloy, setup.SelectedMaterial);
        setup.Cards[target].EditMaterialCommand.Execute(null);
        var editing = Assert.IsType<MaterialSelectionViewModel>(setup.ActiveMaterials);
        Assert.True(setup.ShowsOverview);
        var local = Assert.IsType<MaterialEditorViewModel>(editing.Editor);
        Assert.True(local.IsProjectDraft);
        local.Name = "Local copy";
        Assert.True(await local.ConfirmAsync());
        Assert.True(editing.SelectedEntry!.IsAdjusted);
        Assert.Same(current, Assert.Single(materials.FilteredEntries, e => e.IsCurrent));
        Assert.True(setup.IsOverview);
        Assert.Equal("Local copy", setup.SelectedMaterial!.Name);
        Assert.DoesNotContain(main.UserMaterials.All, m => m.Name == "Local copy");
        setup.SelectedMaterial = current.Material;
        setup.ShowMaterials();
        var retry = Assert.IsType<MaterialSelectionViewModel>(setup.CurrentStep);
        retry.CreateCommand.Execute(null);
        Assert.True(retry.Editor!.IsProjectDraft);
        retry.EndEdit();
        Assert.Same(retry, setup.CurrentStep);
        retry.BackCommand.Execute(null);
        Assert.Same(current.Material, setup.SelectedMaterial);
        main.MaterialsCommand.Execute(null);
        var management = Assert.IsType<MaterialSelectionViewModel>(main.CurrentViewModel);
        management.SelectedEntry = management.AllEntries.First(e => e.IsProject && e.Material == setup.SelectedMaterial);
        Arrange(window, width, height);
        Assert.False(management.ShowMenu);
        Assert.False(management.CanUseSelected);
        Assert.True(management.ShowSave);
        Assert.DoesNotContain(management.AllEntries, e => e.IsCurrent);
        CheckActions(1);
        Capture("18-management-" + width, height);
        management.BackCommand.Execute(null);
        Assert.Equal(target, setup.SelectedSegmentIndex);
        window.Close();

        void CheckActions(int count, bool selection = false)
        {
            var bar = window.Part<Panel>("MaterialDetailActions");
            var buttons = bar.Children.OfType<Button>().Where(b => b.IsVisible).ToArray();
            Assert.Equal(count, buttons.Length);
            Assert.Equal(selection, window.Part<Button>("MaterialMore").IsEffectivelyVisible);
            if (selection)
            {
                Assert.False(bar.IsEffectivelyVisible);
                var more = window.Part<Button>("MaterialMore");
                Assert.True(In(more, window).Right <= width);
                Assert.True(In(more, window).Bottom <= height);
                var menu = Assert.IsType<MenuFlyout>(more.Flyout);
                menu.ShowAt(more);
                Arrange(window, width, height);
                var items = menu.Items.OfType<MenuItem>().Where(i => i.IsVisible).ToArray();
                Assert.Equal(count, items.Length);
                Assert.All(items, item => Assert.NotNull(item.Command));
                menu.Hide();
                Arrange(window, width, height);
                return;
            }
            Assert.All(buttons, button =>
            {
                Assert.True(button.Bounds.Right <= bar.Bounds.Width + 1);
                Assert.InRange(Math.Abs(button.Bounds.Width - buttons[0].Bounds.Width), 0, 1);
                Assert.InRange(Math.Abs(button.Bounds.Top - buttons[0].Bounds.Top), 0, 1);
            });
            Assert.InRange(Math.Abs(bar.Bounds.Width - buttons[^1].Bounds.Right - buttons[0].Bounds.Left), 0, 1);
            Assert.True(In(bar, window).Bottom <= height);
        }

        void Capture(string name, int height)
        {
            if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is not { Length: > 0 } directory) return;
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"{name}-{culture}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MaterialFormKeepsThePageItWasOpenedFromBehindIt(bool fromSelection)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope("de-DE");
        const int width = 1300, height = 1000;
        var (window, main) = await Shell(width, height);
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        setup.SelectedMaterial = main.BuiltInMaterials!.Find("S235JR")!;
        setup.SelectedSection = new RectangleSectionGeometry(M(0.05), M(0.05));
        Arrange(window, width, height);
        MaterialSelectionViewModel? selection = null;
        Button? pencil = null;
        if (fromSelection)
        {
            setup.ShowMaterials();
            Arrange(window, width, height);
            selection = Assert.IsType<MaterialSelectionViewModel>(setup.CurrentStep);
            selection.CreateCommand.Execute(null);
        }
        else
        {
            pencil = window.FirstCard().Part<Button>("EditMaterialButton");
            Assert.True(pencil.Focus());
            pencil.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        }
        var editor = Assert.IsType<MaterialEditorViewModel>(setup.MaterialEditor);
        var closed = new ProjectDialogs(window).ShowMaterialEditorAsync(editor);
        Arrange(window, width, height);

        var form = Assert.Single(window.GetVisualDescendants().OfType<WorkspaceForm>());
        AssertBehind();
        Assert.True(main.IsWorkspaceBusy);
        Assert.False(setup.CanApply);

        form.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Assert.True(closed.IsCompletedSuccessfully);
        Arrange(window, width, height);
        AssertBehind();
        Assert.False(setup.IsEditingMaterial);
        Assert.False(main.IsWorkspaceBusy);
        if (pencil is not null)
        {
            Assert.True(setup.IsOverview);
            Assert.Same(pencil, window.FocusManager!.GetFocusedElement());
        }
        window.Close();

        void AssertBehind()
        {
            Assert.Equal(!fromSelection, window.Part<Border>("SetupDialog").IsEffectivelyVisible);
            Assert.Equal(fromSelection,
                window.GetVisualDescendants().OfType<MaterialSelectionView>().Any(v => v.IsEffectivelyVisible));
        }
    }

    private static async Task<(Window Window, MainWindowViewModel Main)> Shell(int width, int height)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        var shell = new MainWindow(); var content = shell.Content; shell.Content = null;
        var window = new Window { Content = content, DataContext = main, Width = width, Height = height };
        foreach (var template in shell.DataTemplates) window.DataTemplates.Add(template);
        window.Show(); Arrange(window, width, height);
        return (window, main);
    }

    private static Rect In(Visual visual, Visual root) => new Rect(visual.Bounds.Size).TransformToAABB(visual.TransformToVisual(root)!.Value);

    private static void Arrange(Window window, int width, int height)
    {
        window.ApplyTemplate();
        for (int i = 0; i < 3; i++)
        {
            window.Measure(new Size(width, height)); window.Arrange(new Rect(0, 0, width, height));
            var content = (Control)window.Content!;
            content.InvalidateMeasure(); content.Measure(new Size(width, height));
            content.InvalidateArrange(); content.Arrange(new Rect(0, 0, width, height));
            Dispatcher.UIThread.RunJobs();
        }
    }
}
