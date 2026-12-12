using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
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
    public async Task MaterialCategoriesAndSourcesShareOneRowRhythmAndOneSelection(string culture, int width, int height)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var (window, main) = await Shell(width, height);
        main.NewCommand.Execute(null); main.Setup.ShowMaterials(); Arrange(window, width, height);
        var view = Assert.Single(window.GetVisualDescendants().OfType<MaterialSelectionView>());
        var selection = (MaterialSelectionViewModel)main.Setup.CurrentStep!;
        var categories = view.FindControl<ListBox>("MaterialFilters")!;
        var sources = view.FindControl<ListBox>("MaterialSources")!;
        Assert.Equal(categories.Classes.Where(c => !c.StartsWith(':')), sources.Classes.Where(c => !c.StartsWith(':')));
        var categoryRows = Rows(categories); var sourceRows = Rows(sources);
        Assert.Equal(selection.CategoryFilters.Count, categoryRows.Length);
        Assert.Equal(3, sourceRows.Length);
        foreach (var row in categoryRows.Concat(sourceRows))
        {
            var bounds = In(row, window); var text = Text(row);
            Assert.Equal(In(categoryRows[0], window).Height, bounds.Height, 0.5);
            Assert.Equal(In(categoryRows[0], window).Left, bounds.Left, 0.5);
            Assert.Equal(In(categoryRows[0], window).Right, bounds.Right, 0.5);
            Assert.Equal(In(Text(categoryRows[0]), window).Left, In(text, window).Left, 0.5);
            Assert.Single(text.TextLayout.TextLines);
        }
        // Each group heading sits the same distance above its first row.
        var headings = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("sectionTitle") && t.IsEffectivelyVisible)
            .Where(t => t.Text == Strings.MaterialCategories || t.Text == Strings.MaterialSource).OrderBy(t => In(t, window).Top).ToArray();
        Assert.Equal(2, headings.Length);
        Assert.Equal(In(categoryRows[0], window).Top - In(headings[0], window).Bottom, In(sourceRows[0], window).Top - In(headings[1], window).Bottom, 0.5);
        Assert.Equal(In(headings[0], window).Left, In(headings[1], window).Left, 0.5);
        // Natural German wording, no anglicism in the source list.
        Assert.Equal(new[] { Strings.MaterialCurrentEntry, Strings.BuiltInMaterials, Strings.MyMaterials }, sourceRows.Select(r => Text(r).Text));
        if (culture == "de-DE") Assert.DoesNotContain(sourceRows, r => Text(r).Text!.Contains("Built-in"));

        // One selection across both groups: a source deselects the categories and vice versa; arrow keys move within a group.
        sources.SelectedItem = selection.BuiltInFilter; Arrange(window, width, height);
        Assert.Same(selection.BuiltInFilter, selection.SelectedFilter); Assert.Null(categories.SelectedItem);
        Assert.True(((ListBoxItem)sources.ContainerFromItem(selection.BuiltInFilter)!).IsSelected);
        var focused = (ListBoxItem)sources.ContainerFromItem(selection.BuiltInFilter)!; focused.Focus();
        focused.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down }); Arrange(window, width, height);
        Assert.Same(selection.UserFilter, selection.SelectedFilter);
        categories.SelectedItem = selection.CategoryFilters[1]; Arrange(window, width, height);
        Assert.Same(selection.CategoryFilters[1], selection.SelectedFilter); Assert.Null(sources.SelectedItem);
        Assert.All(sourceRows, r => Assert.False(((ListBoxItem)r).IsSelected));
        window.Close();

        static Control[] Rows(ListBox list) => list.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.IsEffectivelyVisible).ToArray<Control>();
        static TextBlock Text(Control row) => row.GetVisualDescendants().OfType<TextBlock>().First(t => !string.IsNullOrEmpty(t.Text));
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
        var other = first.Part<Button>("OtherAngleButton");
        Assert.True(other.Focus());
        other.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Arrange(window, width, 1000);
        Assert.True(setup.IsOverview);
        var angle = Assert.IsType<TextBox>(window.FocusManager!.GetFocusedElement());
        Assert.Equal("AngleInput", angle.Name);
        var original = setup.Bending;
        angle.Text = "45";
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
        var cards = window.Cards();
        Assert.Equal(3, cards.Count);
        Assert.False(cards[1].Part<Grid>("OrientationRow").IsEffectivelyVisible);
        var icon = cards[0].Part<Control>("InstalledIcon");
        Assert.True(icon.IsEffectivelyVisible);
        Assert.Equal(-30, Assert.IsType<RotateTransform>(icon.RenderTransform).Angle, 8);
        Assert.Equal(culture == "de-DE" ? "ES" : "SS", main.Setup.Cards[0].CategoryCode);
        Assert.Equal("30°", cards[0].Part<TextBlock>("SectionAxisDescription").Text);
        Assert.Equal(FontWeight.SemiBold, cards[0].Part<TextBlock>("SectionDescription").FontWeight);
        var chosen = Assert.Single(cards[2].GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("orientation") && b.Classes.Contains("selected"));
        Assert.Contains("selected", chosen.Classes);
        var square = Assert.Single(chosen.GetVisualDescendants().OfType<SpanDraft.Desktop.Controls.SectionShapeIcon>()).Profile!;
        Assert.Equal(square.Width, square.Height);
        Assert.Equal(culture == "de-DE" ? "KS" : "St", main.Setup.Cards[2].CategoryCode);
        Assert.Equal("0°", Assert.Single(chosen.GetVisualDescendants().OfType<TextBlock>()).Text);
        Capture("03-sections", 1000);
        var menu = cards[0].Part<Button>("SegmentMenuButton");
        var flyout = Assert.IsType<MenuFlyout>(menu.Flyout);
        flyout.ShowAt(menu);
        Arrange(window, width, 1000);
        Assert.True(flyout.IsOpen);
        Capture("05-menu", 1000);
        flyout.Hide();
        cards[1].Part<Button>("EditMaterialButton").Command!.Execute(null);
        Assert.Equal(1, main.Setup.SelectedSegmentIndex);
        Assert.True(Assert.IsType<MaterialSelectionViewModel>(main.Setup.CurrentStep).Editor!.IsProjectDraft);
        main.Setup.Escape();
        window.Height = 650;
        Arrange(window, width, 650);
        var header = In(window.Part<Border>("SetupHeader"), window);
        var footer = In(window.Part<Border>("SetupFooter"), window);
        for (int i = 0; i < 3; i++)
        {
            main.Setup.Cards[^1].DuplicateCommand.Execute(null);
            Arrange(window, width, 650);
        }
        var scroll = window.Part<ScrollViewer>("SetupScroll");
        Assert.Equal(6, window.Cards().Count);
        Assert.True(scroll.Offset.Y > 0);
        Assert.Equal(ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
        Assert.Equal(header, In(window.Part<Border>("SetupHeader"), window));
        Assert.Equal(footer, In(window.Part<Border>("SetupFooter"), window));
        var last = window.Cards()[^1].Part<TextBox>("SetupLengthInput");
        Assert.True(last.IsFocused);
        Assert.True(In(scroll, window).Contains(In(last, window)));
        Capture("04-six", 650);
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
