using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class DesktopProjectSetupControlTests
{
    [Theory]
    [InlineData("de-DE", 1100, 650)] [InlineData("en-US", 1100, 650)]
    [InlineData("de-DE", 1250, 800)] [InlineData("en-US", 1250, 800)]
    public async Task AllSetupStatesRenderWithReachableActionsAndNoHorizontalOverflow(string culture, double width, double height)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        var files = new Files(); var dialogs = new Dialogs();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections"), load: false)); main.NewCommand.Execute(null);
        var builtin = main.BuiltInMaterials!.Find("X5CrNi18-10")!;
        files.Data["materials"] = MaterialLibraryCodec.Serialize(new([LibraryTestSupport.WithMetadata(builtin, builtin.Category, builtin.MaterialNumber, ["AISI 304", "UNS S30400"])]));
        files.Data["sections"] = SectionLibraryCodec.Serialize(new([new("My custom angle", new AngleSectionGeometry(M(.1), M(.2), M(.005), M(0)))]));
        await main.Services.InitializeAsync();
        // Use the production shell and its menu in an inert window, without starting local file/recovery I/O.
        var shell = new MainWindow(); var content = shell.Content; shell.Content = null;
        var window = new Window { DataContext = main, Content = content, Width = width, Height = height };
        foreach (var template in shell.DataTemplates) window.DataTemplates.Add(template);
        window.Show();
        Arrange(window, width, height);
        Capture("create-empty");
        Assert.False(main.Setup.CalculationTitleInput.HasError); Assert.False(main.Setup.AuthorInput.HasError);
        Assert.True(main.Setup.CalculationTitleInput.Confirm()); Assert.True(main.Setup.AuthorInput.Confirm());
        Capture("create-info-optional");
        main.Setup.CalculationTitleInput.Cancel(); main.Setup.AuthorInput.Cancel();
        var emptyCard = Assert.Single(window.Cards());
        Assert.Empty(emptyCard.Part<TextBox>("SetupLengthInput")!.Text!);
        Assert.Null(emptyCard.Part<TextBox>("SetupLengthInput")!.InnerRightContent);
        var sectionButton = emptyCard.Part<Button>("SectionCardButton")!;
        Assert.Equal(new[] { Strings.SectionSelection }, sectionButton.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        Assert.DoesNotContain(sectionButton.GetVisualDescendants().OfType<SpanDraft.Desktop.Controls.SectionFormIcon>(), i => i.IsEffectivelyVisible);
        var materialButton = emptyCard.Part<Button>("MaterialCardButton")!;
        Assert.Equal(new[] { Strings.SelectMaterialRequired }, materialButton.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        double emptyHeight = emptyCard.Bounds.Height;
        Assert.Equal(sectionButton.Bounds.Height, materialButton.Bounds.Height);
        main.Setup.LengthInput.Begin(); main.Setup.LengthInput.Text = "0";
        Assert.False(main.Setup.LengthInput.Confirm()); Capture("create-length-invalid");
        Assert.Equal(emptyHeight, emptyCard.Bounds.Height);
        main.Setup.LengthInput.Cancel(); Capture("create-empty-restored");
        main.Setup.SelectedMaterial = builtin; Arrange(window, width, height); Capture("create-material-selected");
        Assert.Equal(emptyHeight, emptyCard.Bounds.Height);
        Assert.True(emptyCard.Part<TextBlock>("MaterialDescription")!.IsEffectivelyVisible);
        AssertMaterialDisplay("X5CrNi18-10 (1.4301) · AISI 304");
        main.Setup.SelectedMaterial = LibraryTestSupport.WithMetadata(builtin, builtin.Category, "9.8765", ["Other standard", "Second standard"]);
        Arrange(window, width, height);
        AssertMaterialDisplay("X5CrNi18-10 (9.8765) · Other standard · Second standard");
        main.Setup.SelectedMaterial = null; Arrange(window, width, height);
        Assert.Equal(Strings.SelectMaterialRequired, main.Setup.MaterialName);
        Assert.Equal(emptyHeight, emptyCard.Bounds.Height);
        main.Setup.SelectedSection = new CircleSectionGeometry(M(.1)); Arrange(window, width, height); Capture("create-section-selected");
        Assert.Equal(emptyHeight, emptyCard.Bounds.Height);
        Assert.False(emptyCard.Part<Grid>("OrientationRow").IsEffectivelyVisible);
        main.Setup.SelectedSection = new RectangleSectionGeometry(M(.1), M(.2));
        Arrange(window, width, height);
        Assert.True(emptyCard.Bounds.Height > emptyHeight);
        var selected = Assert.Single(emptyCard.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("selected") && b.Classes.Contains("orientation"));
        var orientation = Assert.Single(selected.GetVisualDescendants().OfType<TextBlock>());
        Assert.Equal("0°", orientation.Text);
        Assert.True(orientation.IsEffectivelyVisible);
        Assert.True(orientation.Bounds.Height >= orientation.TextLayout.Height);
        Assert.True(orientation.TranslatePoint(default, emptyCard)!.Value.X + orientation.Bounds.Width <= emptyCard.Bounds.Width);
        Assert.True(emptyCard.Part<TextBlock>("SectionDescription")!.IsEffectivelyVisible);
        Assert.False(Assert.Single(window.GetVisualDescendants().OfType<ProjectSetupView>()).FindControl<Button>("ApplySetupButton")!.IsEffectivelyEnabled);
        CompleteSetup(main);
        main.Setup.CalculationTitleInput.Text = culture == "de-DE" ? "Träger 1" : "Beam 1";
        main.Setup.CalculationTitleInput.Confirm(); main.Setup.AuthorInput.Text = culture == "de-DE" ? "Alex Beispiel" : "Alex Example"; main.Setup.AuthorInput.Confirm();
        Arrange(window, width, height); Capture("create-complete");
        Assert.Single(window.Cards());
        var setupView = Assert.Single(window.GetVisualDescendants().OfType<ProjectSetupView>());
        Assert.Equal(Strings.InstallationAngle + " 0 °", main.Setup.AxisSummary);
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.Zero), main.Setup.Bending);
        var quarter = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(Math.PI / 2));
        main.Setup.Bending = quarter; Capture("create-z");
        Assert.Equal(Strings.InstallationAngle + " 90 °", main.Setup.AxisSummary);
        Assert.Equal(quarter, main.Setup.Bending);
        main.Setup.ShowMaterials(); Capture("material-selection-builtins");
        ScrollBottom(); Capture("material-selection-user");
        var materials = Assert.IsType<MaterialSelectionViewModel>(main.Setup.CurrentStep);
        Assert.NotNull(materials.CurrentEntry);
        Assert.Equal("X5CrNi18-10", materials.UserEntries.Single().Name);
        Assert.Equal("1.4301", materials.UserEntries.Single().MaterialNumber); Assert.Equal("AISI 304 · UNS S30400", materials.UserEntries.Single().OtherStandards);
        materials.SelectedEntry = materials.BuiltInEntries[0]; materials.EditSelectedCommand.Execute(null); Capture("builtin-customize");
        var material = Assert.IsType<MaterialEditorViewModel>(Assert.IsType<MaterialSelectionViewModel>(main.Setup.CurrentStep).Editor);
        Assert.True(material.CanConfirm);
        material.Name = "Custom sample"; Capture("material-save");
        main.Setup.Escape(); materials = Assert.IsType<MaterialSelectionViewModel>(main.Setup.CurrentStep);
        materials.SelectedEntry = materials.UserEntries.Single(); materials.EditSelectedCommand.Execute(null); Capture("user-material-edit");
        Assert.True(Assert.IsType<MaterialEditorViewModel>(Assert.IsType<MaterialSelectionViewModel>(main.Setup.CurrentStep).Editor).IsLibraryEdit);
        main.Setup.Escape(); main.Setup.ShowOverview(); main.Setup.ApplyCommand.Execute(null); main.EditProject();
        Capture("edit");
        setupView = Assert.Single(window.GetVisualDescendants().OfType<ProjectSetupView>());
        var cancelSetup = setupView.FindControl<Button>("CancelSetupButton")!;
        var applySetup = setupView.FindControl<Button>("ApplySetupButton")!;
        Assert.Equal(new[] { cancelSetup, applySetup }, ((Grid)applySetup.Parent!).Children.OfType<Button>());
        Assert.True(cancelSetup.Bounds.Right <= applySetup.Bounds.Left);
        Assert.Equal(culture == "de-DE" ? "Abbrechen" : "Cancel", cancelSetup.Content);
        Assert.Equal(culture == "de-DE" ? "Übernehmen" : "Apply", applySetup.Content);
        Assert.Equal(cancelSetup.Content, AutomationProperties.GetName(cancelSetup));
        Assert.Equal(applySetup.Content, AutomationProperties.GetName(applySetup));
        Assert.Same(main.Setup.CancelCommand, cancelSetup.Command);
        Assert.Same(main.Setup.ApplyCommand, applySetup.Command);
        Assert.Contains("secondary", cancelSetup.Classes); Assert.Contains("primary", applySetup.Classes);
        main.Setup.ShowMaterials(); Capture("current-project-material");
        materials = Assert.IsType<MaterialSelectionViewModel>(main.Setup.CurrentStep); materials.EditSelectedCommand.Execute(null);
        Capture("current-material-edit"); main.Setup.Escape();
        main.Setup.ShowSections(); Capture("section-definition");
        var editor=main.Setup.Definition!; editor.SelectForm(SectionEditorType.Angle);
        editor.LoadPreset(main.UserSections.All.Single()); editor.SelectedAxis=SectionAxisDesignation.V;
        Capture("angle-preset"); Assert.True(await editor.ConfirmAsync()); Capture("overview-v");
        main.Setup.ShowSections(); editor=main.Setup.Definition!; editor.SelectForm(SectionEditorType.TSection);
        Fill(editor); Capture("t-section-w-plus-minus"); editor.SelectForm(SectionEditorType.Manual);
        foreach (var config in new[] { ManualAxisConfiguration.YZ, ManualAxisConfiguration.UV })
        {
            editor.Configuration=editor.Configurations.Single(c=>c.Value==config); Fill(editor);
            Capture("manual-"+config); ScrollBottom(); Capture("manual-"+config+"-bottom");
        }
        editor.BeginNameEdit(); editor.PendingName="Manual preset"; editor.CommitName(); Capture("manual-preset-save");
        files.FailWritePath="sections"; Assert.False(await editor.SaveLibraryAsync()); Capture("section-save-error");
        ScrollBottom(); Capture("section-save-error-bottom");
        editor.Parameters[0].PendingText="0"; editor.Parameters[0].Commit(); Assert.False(editor.HasValidSection); Capture("manual-invalid");
        editor.CancelCommand.Execute(null);
        main.Setup.ShowMaterials(); Assert.IsType<MaterialSelectionViewModel>(main.Setup.CurrentStep).NewCommand.Execute(null);
        Capture("material-new-invalid");
        files.Data["materials"] = [123]; files.Data["sections"] = [123];
        main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(materialStore: new(files, "materials"), sectionStore: new(files, "sections"), catalogLoader: () => throw new LibraryFormatException("Injected"))); main.NewCommand.Execute(null);
        await main.Services.InitializeAsync(); window.DataContext = main; Capture("create-unavailable");
        main.Setup.ShowMaterials(); Capture("materials-unavailable");
        Assert.IsType<MaterialSelectionViewModel>(main.Setup.CurrentStep).NewCommand.Execute(null); Capture("material-oneoff-unavailable");
        main.Setup.ShowSections(); Capture("sections-unavailable");
        var unavailable=main.Setup.Definition!; unavailable.SelectForm(SectionEditorType.Rectangle); Fill(unavailable); Capture("section-oneoff-unavailable");

        void AssertMaterialDisplay(string expected)
        {
            var description = emptyCard.Part<TextBlock>("MaterialDescription")!;
            Assert.Equal(expected, main.Setup.MaterialName);
            Assert.Equal("X5CrNi18-10", description.Text);
            Assert.Equal(FontWeight.SemiBold, description.FontWeight);
            var number = emptyCard.Part<TextBlock>("MaterialNumber");
            Assert.Equal(main.Setup.SelectedMaterial!.MaterialNumber, number.Text);
            Assert.True(number.IsEffectivelyVisible);
            Assert.True(description.TranslatePoint(default, number)!.Value.X + description.Bounds.Width <= 0);
            Assert.Equal(expected, ToolTip.GetTip(description));
            Assert.Equal(expected, AutomationProperties.GetHelpText(materialButton));
        }
        void ScrollBottom()
        {
            foreach (var scroll in window.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.FindAncestorOfType<TextBox>() is null))
                scroll.Offset = new(0, scroll.Extent.Height);
        }
        void Capture(string name)
        {
            if (!name.EndsWith("-bottom", StringComparison.Ordinal) && name != "material-selection-user")
                foreach (var scroll in window.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.FindAncestorOfType<TextBox>() is null)) scroll.Offset = default;
            Arrange(window, width, height);
            var root = (Control)window.Content!;
            Assert.Equal(width, root.Bounds.Width); Assert.Equal(height, root.Bounds.Height);
            foreach (var scroll in window.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible && s.FindAncestorOfType<TextBox>() is null))
                Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 1, name + ": horizontal overflow");
            foreach (var text in window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Bounds.Width > 0 && t.Text?.Length > 0))
                Assert.True(text.Bounds.Height + 1 >= text.TextLayout.Height, name + ": clipped text: " + text.Text);
            var interactive = window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible &&
                (c is TextBox || c is ComboBox || c is CheckBox || c is Button { Command: not null } && c.FindAncestorOfType<ProjectSetupView>() is not null));
            Assert.All(interactive, c => Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(c)), name + ": missing automation name"));
            var setup = window.GetVisualDescendants().OfType<ProjectSetupView>().Single();
            // Before a form is chosen the way on is the form list of the input mask.
            Control action = main.Setup.Definition is { IsChoosingForm: true }
                ? setup.GetVisualDescendants().OfType<ComboBox>().First(c => c.IsEffectivelyVisible && c.ItemsSource is IEnumerable<SectionDefinitionForm>)
                : setup.GetVisualDescendants().OfType<Button>().Last(b => b.IsEffectivelyVisible && b.Classes.Contains("primary"));
            var point = action.TranslatePoint(default, setup)!.Value;
            Assert.InRange(point.Y, 0, setup.Bounds.Height - action.Bounds.Height + 1);
            if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is not { Length: > 0 } directory) return;
            Directory.CreateDirectory(directory);
            root.InvalidateVisual();
            foreach (var visual in root.GetVisualDescendants()) visual.InvalidateVisual();
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)width, (int)height), new Vector(96, 96));
            bitmap.Render((Control)window.Content!);
            bitmap.Save(Path.Combine(directory, $"setup-{culture}-{width}x{height}-{name}.png"), PngBitmapEncoderOptions.Default);
        }
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ActualDeleteConfirmationOnlyAcceptsTheExplicitDeleteButton(bool material)
    {
        using var environment = new DesktopControlEnvironment();
        var owner = new Window { Width = 1100, Height = 650 }; owner.Show();
        var type = typeof(MainWindow).Assembly.GetType("SpanDraft.Desktop.ProjectDialogs")!;
        var dialogs = (IProjectDialogs)Activator.CreateInstance(type, [owner])!;
        foreach (var action in new[] { "enter", "escape", "cancel", "delete" })
        {
            const string displayName = "Mine (1.4567) · UNS Example · AISI Shop";
            var pending = material ? dialogs.ConfirmMaterialDeleteAsync(displayName) : dialogs.ConfirmSectionDeleteAsync("Mine");
            var dialog = Assert.Single(owner.OwnedWindows); Arrange(dialog, 520, 300);
            if (material) Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == string.Format(Strings.DeleteMaterialQuestion, displayName));
            var buttons = dialog.GetVisualDescendants().OfType<Button>().Where(b => b.Content is string).ToArray();
            // Delete is destructive: right of Cancel, red, and neither it nor Cancel answers Enter.
            Assert.All(buttons, b => Assert.False(b.IsDefault));
            Assert.Equal(Strings.Cancel, buttons[0].Content); Assert.Equal(Strings.Delete, buttons[1].Content);
            Assert.True(buttons[0].IsCancel); Assert.Contains("destructive", buttons[1].Classes);
            if (action == "enter") { dialog.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter }); Assert.False(pending.IsCompleted); dialog.Close(); await WaitFor(pending); continue; }
            if (action == "escape") dialog.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            else buttons[action == "cancel" ? 0 : 1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(action == "delete", await WaitFor(pending));
        }
        owner.Close();
    }

    [Fact]
    public async Task EnterOnlyConfirmsValidDraftAndEscapeReturnsOneSetupLevel()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files(); var dialogs = new Dialogs();
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(materialStore: new(files, "materials"))); main.NewCommand.Execute(null);
        var view = new ProjectSetupView { DataContext = main.Setup }; var window = new Window { Content = view, Width = 1100, Height = 650 };
        dialogs.MaterialEditorHook = model => new MaterialEditorWindow(model).ShowDialog(window);
        window.Show(); main.Setup.ShowMaterials(); var selection = (MaterialSelectionViewModel)main.Setup.CurrentStep!;
        selection.NewCommand.Execute(null); Arrange(window, 1100, 650);
        var modal = Assert.Single(window.OwnedWindows.OfType<MaterialEditorWindow>()); var editor = selection.Editor!;
        Assert.False(await editor.ConfirmAsync()); Assert.Null(main.Editor);
        editor.Name = "Draft"; editor.Inputs[0].Text = "210"; editor.Inputs[1].Text = "235"; editor.StrengthType = editor.StrengthTypes[0];
        Assert.True(await editor.ConfirmAsync()); Assert.Empty(window.OwnedWindows);
        Assert.Equal(ProjectSetupPage.MaterialSelection, main.Setup.Page); Assert.Null(main.Setup.SelectedMaterial);
        selection.UseSelected(); Assert.Equal(ProjectSetupPage.Overview, main.Setup.Page); Assert.Null(main.Editor);
        main.Setup.ShowSections(); main.Setup.Escape(); Assert.True(main.Setup.IsOverview);
        main.Setup.Escape(); Assert.Equal(MainViewMode.Start, main.Mode);
        Assert.True(await main.NewAsync()); view.DataContext = main.Setup;
        CompleteSetup(main); await main.Setup.ConfirmAsync(); Assert.NotNull(main.Editor); window.Close();
    }

    [Fact]
    public async Task CardsAndLengthUseNativeKeyboardActionsWithoutCreatingAProjectOnEnter()
    {
        using var environment = new DesktopControlEnvironment();
        var main = new MainWindowViewModel(); main.NewCommand.Execute(null); var view = new ProjectSetupView { DataContext = main.Setup };
        var window = new Window { Content = view }; window.Show(); Arrange(window, 1100, 650);
        var card = view.FirstCard();
        var length = card.Part<TextBox>("SetupLengthInput")!;
        var section = card.Part<Button>("SectionCardButton")!;
        var material = card.Part<Button>("MaterialCardButton")!;
        length.Focus(); length.Text = "1500"; Press(length, Key.Enter);
        Assert.Null(main.Session); Assert.Equal(1500, main.Setup.SelectedLength!.Value.Millimeters);
        length.Text = "1750"; Press(length, Key.Enter);
        Assert.Null(main.Session); Assert.Equal(1750, main.Setup.SelectedLength!.Value.Millimeters);
        Assert.True(DesktopControlEnvironment.MoveFocus(window, length, NavigationDirection.Next)); Assert.True(section.IsFocused);
        void Choose(Button anchor, string label)
        {
            var flyout = Assert.IsType<Flyout>(FlyoutBase.GetAttachedFlyout(anchor));
            Assert.True(flyout.IsOpen);
            Assert.Contains("pickerOpen", anchor.Classes);
            var picker = Assert.IsAssignableFrom<Control>(flyout.Content);
            var action = picker.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, label));
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(flyout.IsOpen);
            Assert.DoesNotContain("pickerOpen", anchor.Classes);
        }
        Press(section, Key.Enter);
        Choose(section, Strings.NewSection);
        Arrange(window, 1100, 650);
        Assert.Equal(ProjectSetupPage.SectionDefinition, main.Setup.Page);
        Assert.Empty(window.OwnedWindows); main.Setup.Escape(); Arrange(window, 1100, 650);
        Assert.True(section.IsFocused);
        Assert.True(DesktopControlEnvironment.MoveFocus(window, section, NavigationDirection.Next)); Assert.True(material.IsFocused);
        material.Focus(); Press(material, Key.Space);
        material.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.Space });
        Choose(material, Strings.MaterialsMenu);
        Assert.Equal(ProjectSetupPage.MaterialSelection, main.Setup.Page);
        main.Setup.Escape(); Arrange(window, 1100, 650);
        Assert.True(material.IsFocused);
        // The inert window has no native mouse hit testing; invoke the button's
        // mouse activation path, which raises Click and executes its command.
        typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(section, null);
        Choose(section, Strings.NewSection);
        Assert.True(main.Setup.IsSectionDefinition);
        main.Setup.Definition!.SelectForm(SectionEditorType.Rectangle); Fill(main.Setup.Definition);
        main.Setup.Definition.BeginNameEdit(); main.Setup.Definition.PendingName = new string('W', 250);
        main.Setup.Definition.CommitName(); Assert.True(await main.Setup.Definition.ConfirmAsync()); Arrange(window, 1100, 650);
        var description = card.Part<TextBlock>("SectionDescription")!;
        Assert.Equal(description.Text, ToolTip.GetTip(description)); Assert.Equal(Avalonia.Media.TextTrimming.CharacterEllipsis, description.TextTrimming);
        Assert.Equal(section.Bounds.Height, material.Bounds.Height);
        Assert.True(card.Bounds.Height < window.Bounds.Height);
        foreach (var button in new[] { section, material })
            Assert.All(button.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible), text => Assert.True(text.Bounds.Height >= text.TextLayout.Height));
        var normal = section.Background;
        ((IPseudoClasses)section.Classes).Set(":pointerover", true);
        Assert.NotEqual(normal, section.Background);
        ((IPseudoClasses)section.Classes).Set(":pointerover", false);
        section.Focus(NavigationMethod.Tab);
        Assert.True(Assert.Single(section.GetVisualDescendants().OfType<Border>(), b => b.Name == "FocusRing").IsVisible);
        window.Close();
        static void Press(Control control, Key key) => control.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
    }

    [Theory]
    [InlineData("de-DE", 1100, 650)] [InlineData("en-US", 1100, 650)]
    [InlineData("de-DE", 1250, 800)] [InlineData("en-US", 1250, 800)]
    public async Task SingleCompactBeamCardKeepsHorizontalLengthAndLongNamesInsideItsThreeAreas(string culture, double width, double height)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        var main = new MainWindowViewModel(); main.NewCommand.Execute(null); CompleteSetup(main); var setup = main.Setup;
        setup.SelectedSection = new CircleSectionGeometry(M(.1)); setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(Math.PI / 2));
        setup.ShowSections(); var definition = setup.Definition!;
        definition.BeginNameEdit(); definition.PendingName = new string('W', 250); definition.CommitName();
        Assert.True(await definition.ConfirmAsync());
        setup.SelectedMaterial = new(new string('M', 250), ProjectTemplates.Material.YoungsModulus, ProjectTemplates.Material.YieldStrength, SpanDraft.Core.Materials.MaterialStrengthType.Re);
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view, Width = width, Height = height }; window.Show(); Arrange(window, width, height);
        var card = view.FirstCard();
        var surface = card;
        Assert.Equal(new Thickness(1), surface.BorderThickness);
        Assert.True(surface.Bounds.Bottom <= window.Bounds.Height);
        Assert.True(double.IsNaN(surface.Height));
        var areas = surface.Part<Grid>("BeamAreas");
        Assert.Equal(2, areas.ColumnDefinitions.Count);
        var lengthArea = areas.Children.OfType<Border>().Single(b => b.Name == "LengthSurface");
        Assert.False(lengthArea.Focusable); Assert.Equal(default, lengthArea.BorderThickness);
        var section = areas.Children.OfType<Button>().Single(b => b.Name == "SectionCardButton");
        var material = areas.Children.OfType<Button>().Single(b => b.Name == "MaterialCardButton");
        Assert.True(section.Focusable); Assert.True(material.Focusable);
        Assert.Same(Assert.IsType<SetupSegmentCard>(card.DataContext), section.DataContext); Assert.Same(section.DataContext, material.DataContext);
        Assert.Equal(section.Bounds.Height, material.Bounds.Height);
        foreach (var button in new[] { section, material })
        {
            Assert.True(button.Bounds.Height > 0); Assert.True(button.BorderThickness.Left > 0);
            Assert.All(button.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible), text => Assert.True(text.Bounds.Height >= text.TextLayout.Height));
            // The form icon of the section button is itself a PathIcon; the contract is the single change chevron next to it.
            Assert.True(Assert.Single(button.GetVisualDescendants().OfType<PathIcon>(), i => i is not SpanDraft.Desktop.Controls.SectionFormIcon).IsEffectivelyVisible);
            Assert.Equal(Application.Current!.FindResource("Surface"), button.Background);
        }
        Assert.True(lengthArea.Bounds.Bottom <= section.Bounds.Top);
        Assert.True(section.Bounds.Bottom <= material.Bounds.Top);
        Assert.Equal(section.Bounds.Width, material.Bounds.Width);
        var length = card.Part<TextBox>("SetupLengthInput")!;
        var label = card.Part<TextBlock>("SetupLengthLabel")!; var unit = card.Part<TextBlock>("SetupLengthUnit")!;
        Assert.True(label.Bounds.Right <= lengthArea.Bounds.Left); Assert.True(length.Bounds.Contains(unit.Bounds));
        Assert.True(length.Bounds.Right - length.Padding.Right <= unit.Bounds.Left);
        Assert.InRange(Math.Abs(label.Bounds.Center.Y - lengthArea.Bounds.Center.Y), 0, 1);
        Assert.InRange(Math.Abs(unit.Bounds.Center.Y - length.Bounds.Center.Y), 0, 1);
        // The length stands below the title line, which is level with the labels of the two areas.
        var title = card.Part<TextBlock>("SegmentTitle")!;
        Assert.True(title.IsEffectivelyVisible);
        Assert.True(title.TranslatePoint(default, surface)!.Value.Y + title.Bounds.Height <= length.TranslatePoint(default, surface)!.Value.Y + 0.5);
        Assert.Equal("1000", length.Text); Assert.Equal("mm", unit.Text); Assert.True(length.Bounds.Width >= 60);
        foreach (var name in new[] { "SectionDescription", "MaterialDescription" })
        {
            var text = card.Part<TextBlock>(name)!;
            Assert.Equal(TextTrimming.CharacterEllipsis, text.TextTrimming); Assert.Equal(text.Text, ToolTip.GetTip(text));
            Control button = text.FindAncestorOfType<Button>() ?? (Control)surface;
            var position = text.TranslatePoint(default, button)!.Value;
            Assert.InRange(position.X + text.Bounds.Width, 0, button.Bounds.Width - (button is Button b ? b.Padding.Right : 0));
            Assert.True(text.Bounds.Height >= text.TextLayout.Height);
        }
        // Circular sections retain the installation but have no orientation row.
        Assert.False(card.Part<Grid>("OrientationRow").IsEffectivelyVisible);
        var axis = Assert.IsType<Grid>(card.Part<Button>("OtherAngleButton").Content).Children.OfType<TextBlock>()
            .Single(t => t.Name == "SectionAxisDescription");
        Assert.False(axis.IsEffectivelyVisible);
        Assert.Equal(TextTrimming.CharacterEllipsis, axis.TextTrimming);
        Assert.Equal(Strings.InstallationAngle + " 90 °", ToolTip.GetTip(axis));
        Assert.Equal("90°", axis.Text);
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(Math.PI / 2)), setup.Bending);
        length.Focus(); length.Text = "0";
        Assert.True(DesktopControlEnvironment.MoveFocus(window, length, NavigationDirection.Next));
        Arrange(window, width, height);
        Assert.True(section.IsFocused); Assert.Equal("0", length.Text); Assert.Equal(1000, setup.SelectedLength!.Value.Millimeters);
        var errorIcon = Assert.IsType<PathIcon>(length.InnerRightContent);
        double unitEnd = unit.TranslatePoint(default, length)!.Value.X + unit.Bounds.Width;
        double iconStart = errorIcon.TranslatePoint(default, length)!.Value.X;
        Assert.True(unitEnd <= iconStart, $"Length unit ends at {unitEnd}, error starts at {iconStart}");
        Assert.Equal(setup.LengthError, ToolTip.GetTip(length));
        Assert.DoesNotContain(card.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == setup.LengthError);
        Assert.False(setup.CanApply); Assert.False(setup.ApplyCommand.CanExecute(null));
        Assert.False(view.FindControl<Button>("ApplySetupButton")!.IsEffectivelyEnabled); Assert.Null(main.Session);
        Assert.True(surface.Bounds.Bottom <= window.Bounds.Height);
        window.Close();
    }

    [Theory]
    [InlineData("de-DE", 1100, 650)] [InlineData("en-US", 1250, 800)]
    public async Task LengthErrorsUseInlineContentWithoutLayoutChangesAndEmptyBlurStaysNeutral(string culture, double width, double height)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var main = new MainWindowViewModel(); Assert.True(await main.NewAsync()); var setup = main.Setup;
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view }; window.Show(); Arrange(window, width, height);
        var card = view.FirstCard();
        var length = card.Part<TextBox>("SetupLengthInput")!;
        var before = card.Bounds; var inputBounds = length.Bounds; var padding = length.Padding;
        Assert.True(length.IsFocused);
        length.Focus(); Assert.Null(length.InnerRightContent);
        card.Part<Button>("SectionCardButton")!.Focus(); Arrange(window, width, height);
        Assert.False(setup.HasLengthError); Assert.Null(length.InnerRightContent); Assert.False(setup.CanApply);
        Assert.Null(setup.SelectedLength); Assert.Empty(length.Text!);
        length.Focus(); Press(length, Key.Enter); Assert.False(setup.HasLengthError); Assert.True(setup.LengthInput.IsEditing);
        length.Text = "-"; Arrange(window, width, height);
        Assert.False(setup.HasLengthError); Assert.DoesNotContain("error", length.Classes);
        Press(length, Key.Enter); Arrange(window, width, height);
        Assert.True(setup.HasLengthError); Assert.IsType<PathIcon>(length.InnerRightContent); Assert.Contains("error", length.Classes);
        Assert.Equal(before, card.Bounds); Assert.Equal(inputBounds, length.Bounds); Assert.Equal(padding, length.Padding);
        Assert.Equal(setup.LengthError, ToolTip.GetTip(length));
        Assert.Equal(setup.LengthError, AutomationProperties.GetHelpText(length));
        Assert.True(length.IsFocused);
        length.Focus(); length.Text = "1500"; Press(length, Key.Enter); Arrange(window, width, height);
        Assert.Null(length.InnerRightContent); Assert.False(setup.HasLengthError);
        Assert.Equal(1500, setup.SelectedLength!.Value.Millimeters); Assert.Equal(before, card.Bounds); Assert.Null(main.Session);
        window.Close();
        static KeyEventArgs Press(Control control, Key key)
        {
            var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key };
            control.RaiseEvent(e); return e;
        }
    }

    private static void Fill(SectionDefinitionViewModel model)
    {
        foreach (var input in model.Parameters)
        {
            input.PendingText=input.Key switch { "h"=>"200", "b"=>"100", "tw" or "t"=>"5", "tf"=>"10", "r"=>"0", "A"=>"1000", _ when input.Key.StartsWith('I')=>"1000000", _=>"20000" };
            input.Commit();
        }
        if (model.RequiresAxisSelection) model.SelectedAxis=model.AvailableAxes[0].Value;
    }

    private static void Arrange(Window window, double width, double height)
    {
        window.ApplyTemplate();
        for (int pass = 0; pass < 3; pass++)
        {
            window.Measure(new Size(width, height)); window.Arrange(new Rect(0, 0, width, height));
            var content = (Control)window.Content!;
            foreach (var child in content.GetVisualDescendants().OfType<Control>()) { child.InvalidateMeasure(); child.InvalidateArrange(); }
            content.InvalidateMeasure(); content.InvalidateArrange();
            content.Measure(new Size(width, height)); content.Arrange(new Rect(0, 0, width, height));
            Dispatcher.UIThread.RunJobs();
        }
    }
    [Theory]
    [InlineData("de-DE", 1100, 650)] [InlineData("en-US", 1100, 650)]
    [InlineData("de-DE", 1250, 800)] [InlineData("en-US", 1250, 800)]
    public async Task InfoSurfaceKeepsRowsAlignedAndConfirmsOnlyThroughKeyboardOrBlur(string culture, double width, double height)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new UiCultureScope(culture);
        var main = new MainWindowViewModel(); Assert.True(await main.NewAsync()); var setup = main.Setup;
        var owner = new Window { Width = width, Height = height };
        owner.Show();
        var dialogs = new ProjectDialogs(owner);
        var editor = main.CreateInformationEditor();
        var pending = dialogs.EditInformationAsync(editor);
        var window = Assert.Single(owner.OwnedWindows);
        Arrange(window, 520, 380);
        var card = Assert.Single(window.GetVisualDescendants().OfType<ProjectInfoSetupCard>());
        var inputs = new[] { "CalculationTitleInput", "AuthorInput", "ProjectTitleInput", "ReferenceInput" }
            .Select(name => card.Part<TextBox>(name)).ToArray();
        var widths = inputs.Select(i => i.Bounds.Width).ToArray();
        Point Position(Control input) => input.TranslatePoint(default, card)!.Value;
        var labels = new[] { "TitleLabel", "AuthorLabel", "ProjectLabel", "ReferenceLabel" };
        for (int i = 0; i < inputs.Length; ++i)
        {
            var label = card.Part<TextBlock>(labels[i]);
            Assert.Equal(Position(inputs[0]).X, Position(inputs[i]).X);
            Assert.Equal(inputs[0].Bounds.Size, inputs[i].Bounds.Size);
            Assert.True(Position(label).X + label.Bounds.Width < Position(inputs[i]).X);
            Assert.Equal(Position(label).Y + label.Bounds.Height / 2, Position(inputs[i]).Y + inputs[i].Bounds.Height / 2, 1.0);
            Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(inputs[i])));
            if (i > 0) Assert.True(Position(inputs[i - 1]).Y + inputs[i - 1].Bounds.Height < Position(inputs[i]).Y);
        }
        inputs[0].Focus(); inputs[0].Text = " Beam ";
        Assert.Null(editor.CalculationTitleInput.ConfirmedValue);
        Press(inputs[0], Key.Enter); Assert.Equal("Beam", editor.CalculationTitleInput.ConfirmedValue);
        inputs[0].Text = "unconfirmed"; Press(inputs[0], Key.Escape); Assert.Equal("Beam", inputs[0].Text);
        inputs[0].Text = " "; Press(inputs[0], Key.Enter);
        Assert.Null(editor.Value); Assert.Null(inputs[0].InnerRightContent);
        for (int i = 1; i < inputs.Length; i++)
        {
            Assert.True(DesktopControlEnvironment.MoveFocus(window, inputs[i-1], NavigationDirection.Next));
            Assert.True(inputs[i].IsFocused);
            inputs[i].Text = new string('W', 1000);
        }
        Assert.Equal(inputs[1].Text, editor.AuthorInput.ConfirmedValue);
        Assert.Null(setup.Info); Assert.Null(main.Session);
        Arrange(window, 520, 380);
        Assert.Equal(widths, inputs.Select(i => i.Bounds.Width));
        Assert.All(inputs, input => Assert.True(Position(input).X + input.Bounds.Width <= card.Bounds.Width));
        window.GetVisualDescendants().OfType<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(await WaitFor(pending));
        setup.SetInformation(editor.Value);
        Assert.Equal(inputs[1].Text, setup.Draft.Author);
        Assert.Null(setup.Draft.CalculationTitle);
        owner.Close();
        static void Press(Control control, Key key) => control.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
    }
}
