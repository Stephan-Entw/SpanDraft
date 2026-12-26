using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Platform;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Units;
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
/// The category icons of the section forms: one central assignment, the 24 x 24 artboard scaled as a whole, the theme foreground
/// and every place that identifies a form. The installation depictions (<see cref="SectionShapeIcon"/> with profile and angle) are not part of this.
/// </summary>
[Collection("Avalonia")]
public sealed class SectionFormIconTests
{
    private static readonly (SectionEditorType Type, string Key)[] Assignment =
    [
        (SectionEditorType.Rectangle, "OwnIcon.SectionRectangle"),
        (SectionEditorType.RectangularHollow, "OwnIcon.SectionRectangularTube"),
        (SectionEditorType.Circle, "OwnIcon.SectionCircle"),
        (SectionEditorType.CircularHollow, "OwnIcon.SectionRoundTube"),
        (SectionEditorType.ISection, "OwnIcon.SectionIProfile"),
        (SectionEditorType.USection, "OwnIcon.SectionUProfile"),
        (SectionEditorType.TSection, "OwnIcon.SectionTProfile"),
        (SectionEditorType.Angle, "OwnIcon.SectionAngleProfile"),
        (SectionEditorType.Contour, "OwnIcon.SectionContour"),
        (SectionEditorType.Manual, "OwnIcon.SectionCustom"),
    ];

    public static TheoryData<SectionEditorType> Forms() => new(Enum.GetValues<SectionEditorType>());

    private static Geometry Resource(string key) => Assert.IsAssignableFrom<Geometry>(Application.Current!.FindResource(key));

    [Fact]
    public void EveryFormHasExactlyOneOwnDistinctGeometryFromTheCentralAssignment()
    {
        using var environment = new DesktopControlEnvironment();
        Assert.Equal(Enum.GetValues<SectionEditorType>().Order(), Assignment.Select(a => a.Type).Order());
        Assert.Equal(Assignment.Length, Assignment.Select(a => a.Key).Distinct().Count());
        foreach (var (type, key) in Assignment)
        {
            Assert.Equal(key, SectionFormIcon.ResourceKey(type));
            Assert.Same(Resource(key), new SectionFormIcon { Type = type }.Data);
        }
        Assert.Equal(Assignment.Length, Assignment.Select(a => Resource(a.Key)).Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => SectionFormIcon.ResourceKey((SectionEditorType)99));
    }

    [Fact]
    public void ChangingTheFormSwitchesTheGeometryOfTheSameIcon()
    {
        using var environment = new DesktopControlEnvironment();
        var icon = new SectionFormIcon { Type = SectionEditorType.Circle };
        Assert.Same(Resource("OwnIcon.SectionCircle"), icon.Data);
        icon.Type = SectionEditorType.Angle;
        Assert.Same(Resource("OwnIcon.SectionAngleProfile"), icon.Data);
    }

    [Fact]
    public void TheIconIsTwentyByTwentyOnThe24ArtboardTemplateAndKeepsItsOwnSizeWhenSet()
    {
        using var environment = new DesktopControlEnvironment();
        var icon = new SectionFormIcon();
        Assert.Equal(20, SectionFormIcon.ListSize);
        Assert.Equal((20d, 20d), (icon.Width, icon.Height));
        Assert.Contains("fluentIcon24", icon.Classes);
        icon.Measure(new Size(100, 100));
        Assert.Equal(new Size(20, 20), icon.DesiredSize);
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void ScalingKeepsTheWholeArtboardIncludingItsInnerPadding(SectionEditorType type)
    {
        using var environment = new DesktopControlEnvironment();
        var bounds = Resource(SectionFormIcon.ResourceKey(type)).Bounds;
        // Inked bounds at 20 DIP are the artboard bounds scaled by 20 / 24: a template that stretched the ink to the box would fill it.
        foreach (double size in new[] { 20d, 16d })
        {
            var ink = Ink(new SectionFormIcon { Type = type, Width = size, Height = size, Foreground = Brushes.Black }, (int)size);
            double scale = size / 24;
            Assert.InRange(ink.Left, bounds.Left * scale - 1.2, bounds.Left * scale + 1.2);
            Assert.InRange(ink.Top, bounds.Top * scale - 1.2, bounds.Top * scale + 1.2);
            Assert.InRange(ink.Right, bounds.Right * scale - 1.2, bounds.Right * scale + 1.2);
            Assert.InRange(ink.Bottom, bounds.Bottom * scale - 1.2, bounds.Bottom * scale + 1.2);
            Assert.True(ink.Left >= 1 && ink.Top >= 1 && ink.Right <= size - 1 && ink.Bottom <= size - 1, $"{type} touches the edge at {size}");
        }
    }

    [Fact]
    public void TheIconTakesTheInheritedForegroundAndDoesNotPaintAnyOtherColor()
    {
        using var environment = new DesktopControlEnvironment();
        foreach (var (type, _) in Assignment)
        {
            var host = new Border { Child = new SectionFormIcon { Type = type }, Width = 20, Height = 20, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            TextElement.SetForeground(host, Brushes.Lime);
            var pixels = Pixels(host, 20);
            Assert.Contains(pixels, p => p.A > 200);
            Assert.All(pixels.Where(p => p.A > 0), p => Assert.True(p.G >= p.A * 0.95 && p.R <= 2 && p.B <= 2, $"{type}: {p}"));
        }
    }

    [Fact]
    public void TheInkFollowsTheForegroundTokenOfTheAppAndAnyOtherForeground()
    {
        // The app ships the light theme only (App.axaml pins RequestedThemeVariant to Light and the tokens have no dark variant),
        // so the color contract is checked against the token and against a light foreground, as a dark theme would supply it.
        using var environment = new DesktopControlEnvironment();
        double Luminance(IBrush foreground)
        {
            var host = new Border { Child = new SectionFormIcon { Type = SectionEditorType.ISection, Foreground = foreground }, Width = 20, Height = 20,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            var ink = Pixels(host, 20).Where(p => p.A > 200).ToList();
            Assert.NotEmpty(ink);
            return ink.Average(p => 0.2126 * p.R + 0.7152 * p.G + 0.0722 * p.B);
        }
        Assert.True(Application.Current!.TryGetResource("TextPrimary", Application.Current.ActualThemeVariant, out var token));
        Assert.True(Luminance(Assert.IsAssignableFrom<IBrush>(token)) < 80);
        Assert.True(Luminance(Brushes.WhiteSmoke) > 200);
    }

    [Fact]
    public async Task TheFormListsOfTheEditorUseTheCategoryIconAndNotTheSilhouette()
    {
        using var environment = new DesktopControlEnvironment();
        foreach (var manual in new[] { false, true })
        {
            var (library, view, window) = await Editor(manual);
            var combo = Assert.Single(view.GetVisualDescendants().OfType<ComboBox>(), c => ReferenceEquals(c.ItemsSource, library.Editor!.ShapeChoices));
            var template = Assert.IsAssignableFrom<IDataTemplate>(combo.ItemTemplate);
            foreach (var form in library.Editor!.ShapeChoices)
            {
                var item = Assert.IsAssignableFrom<Control>(template.Build(form));
                item.DataContext = form;
                var icon = Assert.Single(item.GetVisualDescendants().Prepend(item).OfType<SectionFormIcon>());
                Assert.Equal(form.Value, icon.Type);
                Assert.Equal((20d, 20d), (icon.Width, icon.Height));
                Assert.Empty(item.GetVisualDescendants().OfType<SectionShapeIcon>());
            }
            // The selected form is shown in the box itself.
            Assert.Contains(combo.GetVisualDescendants().OfType<SectionFormIcon>(), i => i.Type == library.Editor.Type && i.IsEffectivelyVisible);
            window.Close();
        }
    }

    [Fact]
    public async Task TheGroupFieldAndItsChoicesUseTheCategoryIconAtTwentyDip()
    {
        using var environment = new DesktopControlEnvironment();
        var (library, view, window) = await Editor(manual: false);
        var field = Assert.Single(view.GetVisualDescendants().OfType<SectionGroupField>());
        var shown = Assert.Single(field.GetVisualDescendants().OfType<SectionFormIcon>(), i => i.IsEffectivelyVisible);
        Assert.Equal(library.Editor!.Type, shown.Type);
        Assert.Equal(20, shown.Bounds.Width);
        Assert.Empty(field.GetVisualDescendants().OfType<SectionShapeIcon>());

        var button = Assert.Single(field.GetVisualDescendants().OfType<Button>());
        button.Flyout!.ShowAt(button);
        var content = Assert.IsAssignableFrom<Control>(((Flyout)button.Flyout).Content);
        var icon = Assert.Single(content.GetVisualDescendants().OfType<SectionFormIcon>());
        Assert.Equal(library.Editor.Type, icon.Type);
        Assert.Empty(content.GetVisualDescendants().OfType<SectionShapeIcon>());
        button.Flyout.Hide();
        window.Close();
    }

    [Fact]
    public async Task TheNewSectionMenuOffersEveryFormWithItsCategoryIcon()
    {
        using var environment = new DesktopControlEnvironment();
        var (library, _, window) = await Editor(manual: false);
        var menu = SectionLibraryView.BuildNewMenu(library);
        var all = menu.Items.OfType<MenuItem>().Where(m => m.Icon is not null).ToList();
        var items = all.Where(m => m.Icon is SectionFormIcon).ToList();
        Assert.Equal(library.NewMenuForms.Select(f => f.Value).Append(SectionEditorType.Manual), items.Select(i => Assert.IsType<SectionFormIcon>(i.Icon).Type));
        Assert.All(all, i => Assert.Equal((20d, 20d), (((Control)i.Icon!).Width, ((Control)i.Icon).Height)));
        // The import is no form: it stands between two separators, before the custom section.
        var import = Assert.Single(all.Except(items));
        int at = menu.Items.IndexOf(import);
        Assert.Equal(Strings.ImportCadSection, import.Header);
        Assert.True(menu.Items[at - 1] is Separator && menu.Items[at + 1] is Separator);
        Assert.Same(items[^1], menu.Items[at + 2]);
        window.Close();
    }

    private static async Task<MainWindowViewModel> Workspace(params (string Name, ISectionDefinition Geometry)[] entries)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        foreach (var (name, geometry) in entries) Assert.Null(await main.SaveSectionAsync(new(name, geometry)));
        return main;
    }

    private static readonly (string Name, ISectionDefinition Geometry, SectionEditorType Form)[] Samples =
    [
        ("Plate", new RectangleSectionGeometry(M(.1), M(.02)), SectionEditorType.Rectangle),
        ("Round bar", new CircleSectionGeometry(M(.05)), SectionEditorType.Circle),
        ("Beam", new ISectionGeometry(M(.2), M(.1), M(.006), M(.01), M(0)), SectionEditorType.ISection),
        ("Custom", new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4))), SectionEditorType.Manual),
    ];

    [Fact]
    public async Task EveryLibraryRowAndTheDraftRowShowTheCategoryIconOfItsForm()
    {
        using var environment = new DesktopControlEnvironment();
        var main = await Workspace(Samples.Select(x => (x.Name, x.Geometry)).ToArray());
        main.OpenLibrary(true);
        var library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        foreach (var header in library.Rows.Where(r => r.IsHeader && !r.Expanded).ToList()) library.ToggleBlock(header.BlockKey);
        library.StartNew(SectionEditorType.Angle);
        var view = new SectionLibraryView { DataContext = library };
        var window = new Window { Content = view };
        window.Show();
        ArrangeSection(window, 1300, 800);

        var list = Assert.Single(view.GetVisualDescendants().OfType<ListBox>(), l => l.Name == "SectionEntries");
        Assert.DoesNotContain(list.GetVisualDescendants(), c => c is SectionShapeIcon);
        var shown = list.GetVisualDescendants().OfType<SectionFormIcon>().Where(i => i.IsEffectivelyVisible).Select(i => i.Type).ToList();
        foreach (var form in Samples.Select(x => x.Form).Append(SectionEditorType.Angle)) Assert.Contains(form, shown);
        Assert.Equal(library.Rows.Count(r => !r.IsHeader), shown.Count);
        Assert.All(list.GetVisualDescendants().OfType<SectionFormIcon>().Where(i => i.IsEffectivelyVisible), i => Assert.Equal((20d, 20d), (i.Width, i.Height)));
        window.Close();
    }

    [Fact]
    public async Task TheSectionPickerRowsUseTheCategoryIcon()
    {
        using var environment = new DesktopControlEnvironment();
        var main = await Workspace(Samples.Select(x => (x.Name, x.Geometry)).ToArray());
        main.NewCommand.Execute(null);
        var anchor = new Button { Width = 440 };
        var owner = new Window { Content = anchor };
        owner.Show();
        ArrangeSection(owner, 1100, 650);
        var picker = new DefinitionPicker(anchor, main.Setup, true);
        picker.Open();
        ArrangeSection(owner, 1100, 650);

        Assert.DoesNotContain(picker.GetVisualDescendants(), c => c is SectionShapeIcon);
        var forms = picker.GetVisualDescendants().OfType<SectionFormIcon>().Select(i => i.Type).ToList();
        foreach (var form in Samples.Select(x => x.Form)) Assert.Contains(form, forms);
        owner.Close();
    }

    [Fact]
    public async Task TheSectionButtonOfASegmentIdentifiesTheFormByItsCategoryIconAndKeepsTheInstallationDepictions()
    {
        using var environment = new DesktopControlEnvironment();
        var main = await Workspace();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        setup.SelectedSection = new ISectionGeometry(M(.2), M(.1), M(.006), M(.01), M(0));
        setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(Math.PI / 4));
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view };
        window.Show();
        ArrangeSection(window, 1100, 650);

        var button = Assert.Single(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "SectionCardButton");
        var icon = Assert.Single(button.GetVisualDescendants().OfType<SectionFormIcon>(), i => i.IsEffectivelyVisible);
        Assert.Equal(SectionEditorType.ISection, icon.Type);
        Assert.DoesNotContain(button.GetVisualDescendants(), c => c is SectionShapeIcon { IsEffectivelyVisible: true });
        // The installation depictions of the same card keep their real profile and angle.
        var installed = Assert.Single(view.GetVisualDescendants().OfType<SectionShapeIcon>(), i => i.Name == "InstalledIcon");
        Assert.True(installed.IsEffectivelyVisible);
        Assert.NotNull(installed.Profile);
        Assert.Equal(-45, Assert.IsType<RotateTransform>(installed.RenderTransform).Angle, 8);
        window.Close();
    }

    [Fact]
    public void TheLibraryEntranceUsesTheIProfileIconOnTheSixteenDipScale()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new Window { Content = new StartPageView { DataContext = new MainWindowViewModel() } };
        window.Show();
        ArrangeStartPage(window);
        var button = ((StartPageView)window.Content!).FindControl<Button>("SectionLibraryButton")!;
        var icon = Assert.Single(button.GetVisualDescendants().OfType<PathIcon>());
        Assert.Same(Resource(SectionFormIcon.ResourceKey(SectionEditorType.ISection)), icon.Data);
        Assert.Equal((16d, 16d), (icon.Width, icon.Height));
        Assert.Contains("fluentIcon24", icon.Classes);
        window.Close();
    }

    [Fact]
    public async Task TheSectionPickerEntranceToTheLibraryUsesTheIProfileIconOnTheSixteenDipScale()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        main.NewCommand.Execute(null);
        var anchor = new Button { Width = 440 };
        var owner = new Window { Content = anchor };
        owner.Show();
        ArrangeSection(owner, 1100, 650);
        var picker = new DefinitionPicker(anchor, main.Setup, true);
        picker.Open();
        ArrangeSection(owner, 1100, 650);

        var entrance = Assert.Single(picker.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, Strings.ProfilesMenu));
        var icon = Assert.Single(entrance.GetVisualDescendants().OfType<PathIcon>());
        Assert.Same(Resource(SectionFormIcon.ResourceKey(SectionEditorType.ISection)), icon.Data);
        Assert.Equal((16d, 16d), (icon.Width, icon.Height));
        Assert.Contains("fluentIcon24", icon.Classes);
        owner.Close();
    }

    private static void ArrangeStartPage(Window window) { window.Width = 1000; window.Height = 700; window.UpdateLayout(); }

    private static async Task<(SectionLibraryViewModel Library, SectionLibraryView View, Window Window)> Editor(bool manual)
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, dialogs: new Dialogs(),
            services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections")));
        await main.Services.InitializeAsync();
        Assert.Null(await main.SaveSectionAsync(new("Seed", new RectangleSectionGeometry(M(.1), M(.06)))));
        main.OpenLibrary(true);
        var library = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        library.StartNew(manual ? SectionEditorType.Manual : SectionEditorType.Rectangle);
        var view = new SectionLibraryView { DataContext = library };
        var window = new Window { Content = view };
        window.Show();
        ArrangeSection(window, 1300, 800);
        return (library, view, window);
    }

    private readonly record struct Rgba(byte R, byte G, byte B, byte A);

    private static Rgba[] Pixels(Border host, int size)
    {
        // The PathIcon template is applied through the styles, so the control has to live in a window.
        var window = new Window { Content = host, Width = 100, Height = 100, SizeToContent = SizeToContent.Manual };
        window.Show();
        window.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(new PixelSize(size, size));
        bitmap.Render(host);
        window.Close();
        var buffer = new byte[size * size * 4];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try { bitmap.CopyPixels(new PixelRect(0, 0, size, size), handle.AddrOfPinnedObject(), buffer.Length, size * 4); }
        finally { handle.Free(); }
        // The target is premultiplied BGRA or RGBA depending on the platform; the first and third channel are looked up by format.
        bool bgra = bitmap.Format == PixelFormat.Bgra8888;
        return Enumerable.Range(0, size * size).Select(i =>
        {
            var (b0, b1, b2, a) = (buffer[i * 4], buffer[i * 4 + 1], buffer[i * 4 + 2], buffer[i * 4 + 3]);
            return bgra ? new Rgba(b2, b1, b0, a) : new Rgba(b0, b1, b2, a);
        }).ToArray();
    }

    private static Rect Ink(Control control, int size)
    {
        var pixels = Pixels(new Border { Child = control, Width = size, Height = size, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top }, size);
        var inked = Enumerable.Range(0, pixels.Length).Where(i => pixels[i].A > 40).ToList();
        Assert.NotEmpty(inked);
        double left = inked.Min(i => i % size), right = inked.Max(i => i % size) + 1;
        double top = inked.Min(i => i / size), bottom = inked.Max(i => i / size) + 1;
        return new Rect(left, top, right - left, bottom - top);
    }
}
