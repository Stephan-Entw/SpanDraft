using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class DesktopSegmentSetupControlTests
{

    // The model and results panels are separate views; this finds a named control in whichever one hosts it.
    private static T? Named<T>(Visual root, string name) where T : class =>
        root.GetSelfAndVisualDescendants().OfType<UserControl>().Where(c => c is ModelPanelView or ResultsPanelView)
            .Select(c => c.FindControl<Control>(name)).OfType<T>().FirstOrDefault();

    private static Length M(double value) => Length.FromMeters(value);
    private static Material Steel(string name) => new(name, Pressure.FromPascals(210e9), Pressure.FromPascals(235e6),
        MaterialStrengthType.Re);

    private static ProjectSetupViewModel Setup(int segments)
    {
        var document = segments == 1
            ? new EditorDocument(M(3), Steel("Steel"), new RectangleSectionGeometry(M(.1), M(.2)), SectionAxisDesignation.Y,
                [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A")])
            : new EditorDocument(M(3), [M(1), M(2)],
                [new(Steel("Steel with a rather long descriptive name"), new RectangleSectionGeometry(M(.1), M(.2)), SectionAxisDesignation.Y),
                    new(Steel("Aluminium"), new CircleSectionGeometry(M(.06)), SectionAxisDesignation.Y),
                    new(Steel("Steel"), new RectangleSectionGeometry(M(.05), M(.1)), SectionAxisDesignation.Z)],
                [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A")]);
        document = ProjectTestSupport.Regular(new(document, new())).Document;
        var first = document.Segments[0];
        return new(ProjectSetupMode.Edit, first.Section, first.Bending, first.Material, _ => Task.FromResult(true),
            () => { }, originalDocument: document);
    }

    private static void Arrange(Window window, double width, double height)
    {
        window.Measure(new Size(width, height));
        window.Arrange(new Rect(0, 0, width, height));
        window.UpdateLayout();
    }

    [Fact]
    public void EscapeRestoresTheAngleLastConfirmedByEnterOrByLeavingTheAnglePanel()
    {
        using var environment = new DesktopControlEnvironment();
        var setup = Setup(1);
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view, Width = 1100, Height = 900 };
        window.Show();
        var card = setup.Cards[0];
        T Find<T>(string name) where T : Control =>
            view.GetVisualDescendants().OfType<T>().Single(x => x.Name == name && x.IsEffectivelyVisible);
        void Settle() { Dispatcher.UIThread.RunJobs(); Arrange(window, 1100, 900); }
        static void Press(TextBox box, Key key) =>
            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
        TextBox Open()
        {
            card.Expanded = true;
            Settle();
            var box = Find<TextBox>("AngleInput");
            Assert.True(box.Focus());
            return box;
        }
        Settle();
        card.ApplyAngle(SectionInstallation.FromRadians(Math.PI / 6));

        var input = Open();
        input.Text = "50";
        Press(input, Key.Enter);
        input.Text = "60";
        Press(input, Key.Escape);
        Settle();
        Assert.Equal(50, card.Degrees, 8);

        input = Open();
        input.Text = "70";
        Assert.True(Find<TextBox>("SetupLengthInput").Focus());
        Assert.True(input.Focus());
        input.Text = "80";
        Press(input, Key.Escape);
        Settle();
        Assert.Equal(70, card.Degrees, 8);
        window.Close();
    }

    [Fact]
    public void ModelPanelShowsTheDashedFormIconForAManualSectionAndTheProfileForGeometricOnes()
    {
        using var environment = new DesktopControlEnvironment();
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        ProjectTestSupport.CompleteSetup(main);
        main.Setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        main.Setup.DuplicateSegment(main.Setup.Cards[0].Id);
        main.Setup.Activate(main.Setup.Cards[1].Id);
        main.Setup.SelectedSection = new CircleSectionGeometry(M(.05));
        main.Setup.ApplyCommand.Execute(null);
        var shell = new MainWindow(); var content = shell.Content; shell.Content = null;
        var window = new Window { Content = content, DataContext = main, Width = 1300, Height = 800 };
        foreach (var template in shell.DataTemplates) window.DataTemplates.Add(template);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var blocks = window.GetVisualDescendants().OfType<StackPanel>().Where(x => x.Name == "SegmentBlock").ToArray();
        Assert.Equal(2, blocks.Length);
        var manual = blocks[0].GetVisualDescendants();
        var form = Assert.Single(manual.OfType<SectionFormIcon>());
        Assert.True(form.IsEffectivelyVisible);
        Assert.Equal(SectionEditorType.Manual, form.Type);
        Assert.False(Assert.Single(manual.OfType<SectionShapeIcon>()).IsEffectivelyVisible);
        var geometric = blocks[1].GetVisualDescendants();
        Assert.False(Assert.Single(geometric.OfType<SectionFormIcon>()).IsEffectivelyVisible);
        Assert.True(Assert.Single(geometric.OfType<SectionShapeIcon>()).IsEffectivelyVisible);
        window.Close();
    }

    [Theory]
    [InlineData(1100, 650)]
    [InlineData(1300, 800)]
    public void DockedEditorKeepsSegmentRowsStableAndPreservesTheDraft(int width, int height)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        ProjectTestSupport.CompleteSetup(main);
        main.Setup.SelectedSection = new ISectionGeometry(M(.1), M(.1), M(.012), M(.01), M(.005));
        main.Setup.DuplicateSegment(main.Setup.Cards[0].Id);
        main.Setup.DuplicateSegment(main.Setup.Cards[1].Id);
        main.Setup.Activate(main.Setup.Cards[1].Id);
        main.Setup.SelectedSection = new CircleSectionGeometry(M(.05));
        main.Setup.ApplyCommand.Execute(null);
        var editor = main.Editor!;
        var document = editor.Document.WithSupports([new(Guid.NewGuid(), M(0), SupportType.Fixed, "A")])
            .WithLoads([new EditorPointForce(Guid.NewGuid(), M(2), Force.FromNewtons(-1000), "F1")]);
        Assert.True(editor.Session.Commit(new(document, editor.EditorPresentation)));
        var shell = new MainWindow(); var content = shell.Content; shell.Content = null;
        var window = new Window { Content = content, DataContext = main, Width = width, Height = height };
        foreach (var template in shell.DataTemplates) window.DataTemplates.Add(template);
        window.Show();
        void Capture(string name)
        {
            Dispatcher.UIThread.RunJobs();
            Arrange(window, width, height);
            if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is not { Length: > 0 } directory) return;
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"dock-{name}{width}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        T Find<T>(Control root, string name) where T : Control =>
            root.GetVisualDescendants().OfType<T>().Single(x => x.Name == name && x.IsEffectivelyVisible);
        Rect[] Rows(Control root) => root.GetVisualDescendants().OfType<StackPanel>()
            .Where(x => x.Name == "SegmentBlock").Select(x => new Rect(x.TranslatePoint(default, window)!.Value, x.Bounds.Size)).ToArray();
        Capture("normal");
        var rows = Rows(window);
        Assert.Equal(3, rows.Length);
        var supportTable = Named<ItemsControl>(window, "SupportTable")!;
        var supportName = Find<OverviewEntityName>(supportTable, "EntityName");
        var supportLeft = supportName.TranslatePoint(default, window)!.Value.X;
        foreach (var block in window.GetVisualDescendants().OfType<StackPanel>().Where(x => x.Name == "SegmentBlock"))
        {
            var title = Find<TextBlock>(block, "SegmentBlockTitle");
            var range = Find<TextBlock>(block, "SegmentBlockRange");
            var description = Find<TextBlock>(block, "SegmentBlockDescription");
            var icon = block.GetVisualDescendants().OfType<SpanDraft.Desktop.Controls.SectionShapeIcon>().Single();
            Assert.Equal(supportLeft, title.TranslatePoint(default, window)!.Value.X, .5);
            Assert.Null(Assert.IsType<Border>(icon.Parent).Background);
            Assert.Single(range.TextLayout.TextLines);
            Assert.False(range.TextLayout.TextLines[0].HasCollapsed);
            Assert.Equal(title.TranslatePoint(new Rect(title.Bounds.Size).Center, block)!.Value.Y,
                range.TranslatePoint(new Rect(range.Bounds.Size).Center, block)!.Value.Y, 1);
            Assert.True(title.TranslatePoint(new Point(0, title.Bounds.Height), block)!.Value.Y <= icon.TranslatePoint(default, block)!.Value.Y);
            Assert.True(icon.TranslatePoint(new Point(icon.Bounds.Width, 0), block)!.Value.X <= description.TranslatePoint(default, block)!.Value.X);
        }
        var normalMenu = Assert.IsType<MenuFlyout>(window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "RowMenu").Flyout);
        normalMenu.ShowAt(window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "RowMenu"));
        Capture("normalmenu");
        Assert.Equal(MainViewMode.Editor, main.Mode);
        normalMenu.Hide();
        Assert.IsType<MenuItem>(normalMenu.Items[2]).Command!.Execute(null);
        Assert.Equal(MainViewMode.Editor, main.Mode);
        Assert.Equal(4, editor.Document.Segments.Count);
        Assert.True(editor.Undo());
        Capture("restored");
        Assert.Same(document, editor.Document);
        main.EditProject();
        Capture("standard");
        var setup = main.Setup;
        var view = window.GetVisualDescendants().OfType<ProjectSetupView>().Single();
        var panel = Find<ContentControl>(view, "DraftPanel");
        var dialog = Find<Border>(view, "SetupDialog");
        Assert.Equal(rows, Rows(panel));
        Assert.Equal(panel.Bounds.Right, dialog.Bounds.Left, .5);
        var material = Find<Button>(view, "MaterialCardButton").TranslatePoint(default, window);
        var card = setup.SelectedCard;
        var menuButton = panel.GetVisualDescendants().OfType<Button>().First(b => b.Name == "RowMenu");
        var menu = Assert.IsType<MenuFlyout>(menuButton.Flyout);
        menu.ShowAt(menuButton);
        Capture("menu");
        Assert.All(menu.Items.OfType<MenuItem>(), item => Assert.IsType<PathIcon>(item.Icon));
        Assert.Same(card.DuplicateCommand, Assert.IsType<MenuItem>(menu.Items[2]).Command);
        menu.Hide();
        Find<Button>(view, "OtherAngleButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(card.Expanded);
        card.AngleText = "32,5";
        Capture("angle");
        Assert.Equal(material, Find<Button>(view, "MaterialCardButton").TranslatePoint(default, window));
        Assert.True(card.ShowInstalledIcon);
        var slider = Find<Slider>(view, "DraftAngleSlider");
        var input = Find<TextBox>(view, "AngleInput");
        slider.Focus();
        slider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
        // The slider offers whole degrees, whatever was entered before.
        Assert.Equal(33, slider.Value, 8);
        Assert.Equal(slider.Value, card.Degrees);
        Assert.Equal(card.AngleText, input.Text);
        var pointer = new Pointer(74, PointerType.Mouse, true);
        var point = slider.TranslatePoint(new Point(slider.Bounds.Width / 2, slider.Bounds.Height / 2), window)!.Value;
        slider.RaiseEvent(new PointerPressedEventArgs(slider, pointer, window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        slider.SetCurrentValue(RangeBase.ValueProperty, 89d);
        slider.SetCurrentValue(RangeBase.ValueProperty, 91d);
        Assert.Equal(90, slider.Value);
        Assert.Equal("90", input.Text);
        Assert.Equal(-90, card.IconRotation);
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.QuarterTurn), setup.Bending);
        pointer.Capture(null);
        setup.SelectedSegmentIndex = 2;
        var third = setup.SelectedSection!;
        setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        setup.SelectedSegmentIndex = 0;
        Capture("manual");
        var info = Find<TextBlock>(view, "DiscreteAngleInfo");
        Assert.Equal("Aufgrund eines manuell definierten Querschnitts sind nur entkoppelte Einbaulagen verfügbar.", info.Text);
        Assert.True(info.Bounds.Height > 0);
        Assert.True(card.DiscreteInstallation);
        slider.Focus();
        foreach (var degrees in new[] { -180, -90, 0, 90, 180, -180, 180 })
        {
            slider.SetCurrentValue(RangeBase.ValueProperty, (double)degrees);
            Capture($"quarter-{degrees}");
            var presets = Find<Grid>(view, "OrientationRow").GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("orientation")).ToArray();
            Assert.Equal(2, presets.Length);
            var active = Assert.Single(presets, b => b.Classes.Contains("selected"));
            var label = Assert.Single(active.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible);
            string expected = degrees.ToString(System.Globalization.CultureInfo.InvariantCulture).Replace("-", "−");
            Assert.Equal(expected + "°", label.Text);
            Assert.Equal(expected, input.Text!.Replace("-", "−"));
            Assert.Equal(degrees, slider.Value);
            Assert.Contains(expected + " °", card.Description);
            Assert.False(card.HasAngleError);
        }
        setup.SelectedSegmentIndex = 2;
        setup.SelectedSection = third;
        setup.SelectedSegmentIndex = 0;
        card.Expanded = true;
        Capture("continuous");
        Assert.False(info.IsEffectivelyVisible);
        Assert.False(card.DiscreteInstallation);
        card.AngleText = "32,5";
        Assert.Equal(32.5, slider.Value, 8);
        setup.SelectedSegmentIndex = 1;
        Capture("round");
        Assert.False(setup.SelectedCard.ShowOrientation);
        setup.SelectedSegmentIndex = 0;
        Assert.True(card.Expanded);
        card.AngleText = "-";
        Assert.False(setup.CanApply);
        setup.SelectedSegmentIndex = 1;
        Assert.False(setup.CanApply);
        setup.SelectedSegmentIndex = 0;
        Assert.Equal("-", card.AngleText);
        card.Slide(-180, 300);
        Assert.Equal(-180, card.Degrees);
        card.Slide(44, 300);
        Assert.Equal(45, card.Degrees);
        card.Slide(89, 300);
        Assert.True(setup.CanApply);
        Assert.Contains(card.Orientations, option => option.Selected);
        Assert.True(card.Expanded);
        card.AngleText = "37,5";
        Assert.Equal(37.5, card.Degrees, 8);
        setup.SelectedSection = new AngleSectionGeometry(M(.1), M(.06), M(.008), M(.01));
        card.Expanded = true;
        Capture("max");
        var profile = Assert.IsType<AngleSectionGeometry>(setup.SelectedSection);
        setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromPlanarAxis(profile, SectionAxisDesignation.U));
        setup.SelectedSegmentIndex = 1;
        setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        setup.SelectedSegmentIndex = 0;
        Capture("restricted");
        var other = Find<Button>(view, "OtherAngleButton");
        Assert.True(other.IsEffectivelyEnabled);
        Assert.Equal(Strings.DiscreteAnglesOnly, ToolTip.GetTip(other));
        if (!card.Expanded) other.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Capture("discrete-slider");
        Assert.True(card.Expanded);
        slider = Find<Slider>(view, "DraftAngleSlider");
        input = Find<TextBox>(view, "AngleInput");
        slider.Focus();
        var principal = card.Installation;
        slider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
        Assert.Equal(principal.AddQuarterTurns(1), card.Installation);
        Assert.Equal(card.Degrees, slider.Value);
        Assert.Equal(card.AngleText, input.Text);
        slider.SetCurrentValue(RangeBase.ValueProperty, principal.Radians * 180 / Math.PI + 4);
        Assert.Equal(principal, card.Installation);
        Assert.Equal(card.Degrees, slider.Value);
        input.Text = "15";
        input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Assert.Equal(principal.AddQuarterTurns(1), card.Installation);
        Assert.Equal(card.FormatAngle(card.Installation), input.Text);
        Assert.Equal(card.Degrees, slider.Value);
        Assert.False(card.HasAngleError);
        var buttons = Find<Grid>(view, "OrientationRow").GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("orientation") && b.IsEffectivelyEnabled).ToArray();
        Assert.Equal(4, card.Choices.Count);
        Assert.Equal(2, buttons.Length);
        Assert.All(buttons, b => Assert.True(b.Bounds.Width > 0 && b.IsEffectivelyVisible));
        Assert.True(dialog.Bounds.Bottom <= view.Bounds.Height);
        setup.CancelCommand.Execute(null);
        Capture("cancel");
        Assert.Equal(rows, Rows(window));
        Assert.Same(document, editor.Document);
        Button MenuAt(Control root, int index) => root.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RowMenu").ElementAt(index);
        void Remove(Control root, int index)
        {
            var button = MenuAt(root, index);
            var menu = Assert.IsType<MenuFlyout>(button.Flyout);
            menu.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            var remove = Assert.IsType<MenuItem>(menu.Items[4]);
            Assert.True(remove.IsEffectivelyEnabled);
            Assert.True(remove.Command!.CanExecute(null));
            remove.Command.Execute(null);
            menu.Hide();
            Capture("removed");
        }
        Remove(window, 1);
        Assert.Equal(MainViewMode.Editor, main.Mode);
        Assert.Null(editor.SegmentRejection);
        Assert.Equal(2, editor.Document.Segments.Count);
        Assert.DoesNotContain(editor.Document.Segments, c => c.Id == document.Segments[1].Id);
        Assert.True(editor.Undo());
        Assert.Same(document, editor.Document);
        Capture("undoRemove");
        main.EditProject();
        Capture("beforeRemove");
        Remove(window.GetVisualDescendants().OfType<ProjectSetupView>().Single(), 2);
        Assert.Null(main.Setup.SegmentError);
        Assert.Equal(2, main.Setup.Cards.Count);
        main.Setup.ApplyCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, editor.Document.Segments.Count);
        window.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefusedRemovalSaysWhyBelowTheSegmentAndMarksTheElements(bool inDock)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        ProjectTestSupport.CompleteSetup(main);
        main.Setup.DuplicateSegment(main.Setup.Cards[0].Id);
        main.Setup.DuplicateSegment(main.Setup.Cards[1].Id);
        main.Setup.ApplyCommand.Execute(null);
        var editor = main.Editor!;
        var roller = new EditorSupport(Guid.NewGuid(), editor.Document.Length, SupportType.Roller, "B");
        var force = new EditorPointForce(Guid.NewGuid(), M(1.5), Force.FromNewtons(-1000), "F1")
        { Reference = new PositionRef.FromSegmentStart(editor.Document.Segments[1].Id, M(.5)) };
        var document = editor.Document.WithSupports([new(Guid.NewGuid(), M(0), SupportType.Fixed, "A"), roller])
            .WithLoads([force]);
        Assert.True(editor.Session.Commit(new(document, editor.EditorPresentation)));
        var shell = new MainWindow(); var content = shell.Content; shell.Content = null;
        var window = new Window { Content = content, DataContext = main, Width = 1600, Height = 900 };
        foreach (var template in shell.DataTemplates) window.DataTemplates.Add(template);
        window.Show();
        void Settle() { Dispatcher.UIThread.RunJobs(); Arrange(window, 1600, 900); Dispatcher.UIThread.RunJobs(); }
        Settle();
        if (inDock) { main.EditProject(); Settle(); }
        Control Root() => inDock ? window.GetVisualDescendants().OfType<ProjectSetupView>().Single() : window;
        MenuFlyout Open(int row)
        {
            var button = Root().GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RowMenu").ElementAt(row);
            var menu = Assert.IsType<MenuFlyout>(button.Flyout);
            button.Focus();
            menu.ShowAt(button);
            Settle();
            return menu;
        }
        void Remove(int row)
        {
            var menu = Open(row);
            Assert.IsType<MenuItem>(menu.Items[4]).Command!.Execute(null);
            menu.Hide();
            Settle();
        }

        Remove(1);

        if (inDock)
        {
            // Giving a length field the focus, as opening the dock does, must not erase the reason.
            var field = Root().GetVisualDescendants().OfType<TextBox>().First(b => b.IsEffectivelyVisible);
            field.Focus();
            Settle();
            Assert.Equal(3, main.Setup.Cards.Count);
            Assert.NotNull(main.Setup.SegmentError);
            window.Close();
            return;
        }
        Assert.Equal(MainViewMode.Editor, main.Mode);
        Assert.Same(document, editor.Document);
        Guid[] both = [force.Id, roller.Id];
        Assert.Equal(both, editor.ConflictEntityIds);
        Assert.Equal(both, window.GetVisualDescendants().OfType<BeamCanvas>().Single().ConflictEntityIds);
        TextBlock[] Messages() => window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Name == "SegmentRejectionText" && t.IsEffectivelyVisible).ToArray();
        Button[] Buttons(string name) => window.GetVisualDescendants().OfType<Button>()
            .Where(x => x.Name == name && x.IsEffectivelyVisible).ToArray();
        void Click(string name)
        {
            Assert.Single(Buttons(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle();
        }
        void Escape(Control target)
        {
            target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Settle();
        }
        string[] Named() => window.GetVisualDescendants().OfType<ItemsControl>().Single(x => x.Name == "SegmentRejectionElements")
            .ItemsSource!.Cast<string>().ToArray();
        var popup = window.GetVisualDescendants().OfType<ModelPanelView>().Single().FindControl<Popup>("SegmentRejectionPopup")!;
        var message = Assert.Single(Messages());
        Assert.Equal(Strings.SegmentRemoveBlocked, message.Text);
        Assert.Equal([Strings.PointForce + " F1", Strings.Support + " B"], Named());

        // Beside its row, which stays marked; Cancel has the focus and only the removal is destructive.
        var row = Assert.IsType<Button>(popup.PlacementTarget);
        Assert.Equal(document.Segments[1].Id, Assert.IsAssignableFrom<ISegmentRow>(row.DataContext).Id);
        Assert.Contains("pending", row.Classes);
        Assert.False(popup.IsLightDismissEnabled);
        var card = Assert.IsType<Border>(popup.Child);
        Assert.True(card.TranslatePoint(default, window)!.Value.X >= row.TranslatePoint(new Point(row.Bounds.Width, 0), window)!.Value.X);
        var confirm = Assert.Single(Buttons("ConfirmSegmentRemovalButton"));
        Assert.Contains("destructive", confirm.Classes);
        Assert.Equal(Strings.SegmentRemoveAll, confirm.Content);
        var keep = Assert.Single(Buttons("CancelSegmentRejectionButton"));
        Assert.True(confirm.TranslatePoint(new Point(confirm.Bounds.Width, 0), card)!.Value.X <= keep.TranslatePoint(default, card)!.Value.X);
        Assert.True(Assert.Single(Buttons("CancelSegmentRejectionButton")).IsFocused);

        // It steps aside for the flyout of one of the elements and comes back.
        editor.EditSupport(roller.Id);
        Settle();
        Assert.False(popup.IsOpen);
        editor.CancelEditorInteraction();
        Settle();
        Assert.True(popup.IsOpen);

        // With the panel closed there is no row to stand beside.
        editor.ToggleModelPanelCommand.Execute(null);
        Settle();
        Assert.False(popup.IsOpen);
        editor.ToggleModelPanelCommand.Execute(null);
        Settle();
        Assert.True(popup.IsOpen);

        // Working on the elements keeps the refusal open: other menus, ending an interaction, changing the model.
        Open(0).Hide();
        editor.CancelEditorInteraction();
        Settle();
        Assert.Single(Messages());
        Assert.True(editor.Session.Commit(new(document.WithLoads([]), editor.EditorPresentation)));
        Settle();
        Assert.Equal([Strings.Support + " B"], Named());
        Assert.Equal(Strings.SegmentRemoveBlockedOne, Assert.Single(Messages()).Text);
        Assert.Equal([roller.Id], editor.ConflictEntityIds);
        Assert.True(editor.Session.Commit(new(editor.Document.WithSupports([editor.Document.Supports[0]]), editor.EditorPresentation)));
        Settle();
        Assert.Equal(Strings.SegmentRemoveUnblocked, Assert.Single(Messages()).Text);
        Assert.Equal(Strings.SegmentRemove, Assert.Single(Buttons("ConfirmSegmentRemovalButton")).Content);
        Assert.Empty(Named());
        Assert.Empty(editor.ConflictEntityIds);
        Assert.Equal(3, editor.Document.Segments.Count);
        Assert.True(editor.Undo());
        Assert.True(editor.Undo());
        Settle();
        Assert.Equal(both, editor.ConflictEntityIds);

        // Cancel ends it without touching the model.
        Click("CancelSegmentRejectionButton");
        Assert.Empty(Messages());
        Assert.Empty(editor.ConflictEntityIds);
        Assert.Same(document, editor.Document);

        // Escape first ends the running tool, then the refusal, also with the focus outside the editor.
        Remove(1);
        editor.ForceToolCommand.Execute(null);
        Escape(Assert.Single(Buttons("CancelSegmentRejectionButton")));
        Assert.Single(Messages());
        Escape(Assert.Single(Buttons("CancelSegmentRejectionButton")));
        Assert.Empty(Messages());
        Remove(1);
        Escape(window);
        Assert.Empty(Messages());

        // Confirming deletes the elements in the way and the segment in one undo step.
        Remove(1);
        Click("ConfirmSegmentRemovalButton");
        Assert.Null(editor.SegmentRejection);
        Assert.Equal(2, editor.Document.Segments.Count);
        Assert.DoesNotContain(editor.Document.Segments, x => x.Id == document.Segments[1].Id);
        Assert.Empty(editor.Document.Loads);
        Assert.Equal("A", Assert.Single(editor.Document.Supports).Name);
        Assert.True(editor.Undo());
        Settle();
        Assert.Same(document, editor.Document);
        Assert.Empty(Messages());

        // The project setup ends it.
        Remove(1);
        main.EditProject();
        Assert.Null(editor.SegmentRejection);
        window.Close();
    }

    [Fact]
    public void MigratedSectionCardsShowInstallationsAndKeepSegmentActionsAvailable()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var setup = Setup(3);
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view };
        window.Show();
        Arrange(window, 1100, 650);
        Assert.Null(view.FindControl<Button>("UpgradeBendingButton"));
        Assert.All(setup.Cards, card => Assert.Contains(Strings.InstallationAngle, card.AxisSummary));
        Assert.Equal(SectionInstallation.QuarterTurn,
            Assert.IsType<SegmentBending.InstalledGeometry>(setup.BuildSegments()[2].Bending).Installation);
        if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(1100, 650), new Vector(96, 96));
            bitmap.Render(view);
            bitmap.Save(Path.Combine(directory, "installed-setup-de.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        setup.Cards[^1].DuplicateCommand.Execute(null);
        Assert.Equal(4, setup.Cards.Count);
        Assert.Equal(setup.BuildSegments()[2].Bending, setup.BuildSegments()[3].Bending);
        window.Close();
    }

    [Theory]
    [InlineData(1100, 650)]
    [InlineData(1250, 800)]
    [InlineData(1440, 900)]
    [InlineData(1920, 1080)]
    public void SegmentCardsShareTheirThreeAreasStayInsideTheViewAndOfferTheirActions(double width, double height)
    {
        using var environment = new DesktopControlEnvironment();
        var setup = Setup(3);
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view, Width = width, Height = height };
        window.Show();
        Arrange(window, width, height);

        var cards = view.Cards();
        Assert.Equal(3, cards.Count);
        Rect Bounds(Control control) => control.TranslatePoint(default, window) is { } origin
            ? new Rect(origin, control.Bounds.Size) : default;

        // Containment: nothing leaves its card horizontally and every card stays inside the window.
        foreach (var card in cards)
        {
            Assert.True(Bounds(card).Right <= window.Bounds.Width + 0.5);
            foreach (var control in card.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is TextBlock or TextBox or Button))
                Assert.True(Bounds(control).Right <= Bounds(card).Right + 0.5, control.GetType().Name);
        }

        // Alignment and equal sizes: the areas of every card start and end at the same x; the two picker fields share the input column.
        foreach (string name in new[] { "SectionCardButton", "MaterialCardButton", "SegmentMenuButton" })
        {
            var parts = cards.Select(card => Bounds(card.Part<Button>(name))).ToArray();
            Assert.All(parts, bounds => Assert.Equal(parts[0].X, bounds.X, 1.5));
            Assert.All(parts, bounds => Assert.Equal(parts[0].Width, bounds.Width, 1.5));
        }
        foreach (var card in cards)
        {
            var section = card.Part<Button>("SectionCardButton");
            var material = card.Part<Button>("MaterialCardButton");
            Assert.True(section.BorderThickness.Left > 0);
            Assert.Equal(section.BorderThickness, material.BorderThickness);
            Assert.Equal(Bounds(section).X, Bounds(material).X, 1.5);
            Assert.Equal(Bounds(section).X, Bounds(card.Part<TextBox>("SetupLengthInput")).X, 1.5);
            Assert.Equal(section.Bounds.Size, material.Bounds.Size);
            Assert.True(Bounds(section).Bottom <= Bounds(material).Y);
        }
        Assert.All(cards, card => Assert.True(card.Part<TextBlock>("SegmentTitle").IsEffectivelyVisible));
        Assert.Equal([1, 2, 3], cards.Select(card => ((SetupSegmentCard)card.DataContext!).Number));

        // The cards are stacked in order; the add button spans the cards and the total stays in the footer.
        Assert.True(Bounds(cards[1]).Y >= Bounds(cards[0]).Bottom - 0.5 && Bounds(cards[2]).Y >= Bounds(cards[1]).Bottom - 0.5);
        var add = view.Part<Button>("AddSegmentButton");
        Assert.True(add.IsEffectivelyVisible && add.IsEffectivelyEnabled);
        Assert.True(Bounds(add).Top >= Bounds(cards[^1]).Bottom - 0.5);
        Assert.Equal(Bounds(cards[0]).Left, Bounds(add).Left, 1.5);
        var heading = view.Part<TextBlock>("SegmentsTitle");
        Assert.Equal(Strings.BeamTotalLength, heading.Text);
        Assert.Equal(Bounds(cards[0]).Right, Bounds(add).Right, 1.5);
        Assert.True(heading.IsEffectivelyVisible);
        Assert.True(Bounds(view.Part<Border>("SetupFooter")).Contains(Bounds(heading)));
        Assert.True(Bounds(heading).Top >= Bounds(view.Part<ScrollViewer>("SetupScroll")).Bottom);
        Assert.Equal(setup.Cards[0].Id, ((SetupSegmentCard)cards[0].DataContext!).Id);
        if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)width, (int)height), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"segments-{width}x{height}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        window.Close();
    }

    [Fact]
    public void TheMenuIsAFlyoutOfTheHeaderButtonAlignedToItsLeftEdgeAndAlsoOpensFromTheCard()
    {
        using var environment = new DesktopControlEnvironment();
        var setup = Setup(3);
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view, Width = 1100, Height = 650 };
        window.Show();
        Arrange(window, 1100, 650);

        var card = view.Cards()[1];
        var model = (SetupSegmentCard)card.DataContext!;
        var title = card.Part<TextBlock>("SegmentTitle");
        var button = card.Part<Button>("SegmentMenuButton");
        // The range shares the header with the title and the trailing actions.
        double gap = button.TranslatePoint(default, window)!.Value.X - (title.TranslatePoint(default, window)!.Value.X + title.Bounds.Width);
        Assert.True(gap >= 0);
        Assert.Equal(title.TranslatePoint(default, window)!.Value.Y + title.Bounds.Height / 2,
            button.TranslatePoint(default, window)!.Value.Y + button.Bounds.Height / 2, 1.5);
        Assert.Equal(Strings.SegmentMenu, AutomationProperties.GetName(button));
        Assert.Equal(Strings.SegmentMenu, ToolTip.GetTip(button));

        // One menu serves the button and, by right click or Shift+F10, the whole card.
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);
        Assert.Equal(PlacementMode.BottomEdgeAlignedLeft, flyout.Placement);
        Assert.Same(flyout, card.ContextFlyout);

        flyout.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        var items = flyout.Items.OfType<MenuItem>().ToArray();
        Assert.Equal([Strings.SegmentInsertBefore, Strings.SegmentInsertAfter, Strings.SegmentDuplicate, Strings.SegmentRemove],
            items.Select(item => item.Header));
        Assert.Same(model.InsertBeforeCommand, items[0].Command);
        Assert.Same(model.InsertAfterCommand, items[1].Command);
        Assert.Same(model.DuplicateCommand, items[2].Command);
        Assert.Same(model.RemoveCommand, items[3].Command);
        // Deleting is the last entry, set apart by a separator.
        Assert.IsType<Separator>(flyout.Items[3]);
        Assert.Same(items[3], flyout.Items[4]);
        flyout.Hide();
        window.Close();
    }

    [Fact]
    public void AddingASegmentShowsAnEmptyCardAndTheTitlesAppearWithOneSegmentAlready()
    {
        using var environment = new DesktopControlEnvironment();
        var setup = Setup(1);
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view, Width = 1100, Height = 650 };
        window.Show();
        Arrange(window, 1100, 650);

        var only = view.FirstCard();
        Assert.True(only.Part<TextBlock>("SegmentTitle").IsEffectivelyVisible);
        var menu = only.Part<Button>("SegmentMenuButton");
        Assert.True(menu.IsEffectivelyVisible);
        var flyout = Assert.IsType<MenuFlyout>(menu.Flyout);
        flyout.ShowAt(menu);
        Dispatcher.UIThread.RunJobs();
        Assert.False(flyout.Items.OfType<MenuItem>().Last().IsEffectivelyEnabled);
        flyout.Hide();

        view.Part<Button>("AddSegmentButton").Command!.Execute(null);
        Arrange(window, 1100, 650);

        var cards = view.Cards();
        Assert.Equal(2, cards.Count);
        Assert.All(cards, card => Assert.True(card.Part<TextBlock>("SegmentTitle").IsEffectivelyVisible));
        Assert.Empty(cards[1].Part<TextBox>("SetupLengthInput").Text!);
        Dispatcher.UIThread.RunJobs();
        Assert.True(cards[1].Part<TextBox>("SetupLengthInput").IsFocused);
        window.Close();
    }

    [Fact]
    public void ACreateSetupAlsoOffersTheCardsAndTheAddButton()
    {
        using var environment = new DesktopControlEnvironment();
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var view = new ProjectSetupView { DataContext = main.Setup };
        var window = new Window { Content = view, Width = 1100, Height = 650 };
        window.Show();
        Arrange(window, 1100, 650);
        Assert.Single(view.Cards());
        Assert.True(view.Part<Button>("AddSegmentButton").IsEffectivelyVisible);
        window.Close();
    }

    [Fact]
    public async Task TheAddButtonAndTheCardActionsOfACreateSetupBoundWhileTheLibrariesLoadBecomeAvailableWhenTheyAreLoaded()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new ProjectTestSupport.Files(); var main = new MainWindowViewModel(files: files, services: TestServices.Create(materialStore: new(files, "materials")));
        Assert.True(await main.NewAsync());
        // Continuations run inline when the gate opens, so that the end of the busy phase happens on the UI thread.
        var release = new TaskCompletionSource();
        files.BeforeWrite = (_, _, _) => release.Task;
        var loading = main.SaveMaterialAsync(MaterialTestEntries.Entry("Pending"));
        // The view reads the availability of every command for the first time while a library operation is still running.
        var view = new ProjectSetupView { DataContext = main.Setup };
        var window = new Window { Content = view, Width = 1100, Height = 650 };
        window.Show();
        Arrange(window, 1100, 650);
        var add = view.Part<Button>("AddSegmentButton");
        var menu = view.FirstCard().Part<Button>("SectionCardButton");
        try { Assert.True(main.Setup.IsBusy); Assert.False(add.IsEffectivelyEnabled); Assert.False(menu.IsEffectivelyEnabled); }
        finally { release.TrySetResult(); Assert.Null(await loading); }
        Arrange(window, 1100, 650);
        Assert.False(main.Setup.IsBusy);
        Assert.True(add.IsEffectivelyEnabled); Assert.True(menu.IsEffectivelyEnabled);
        Assert.True(add.Focusable && add.IsTabStop);
        add.Focus(); Assert.True(add.IsFocused);
        add.Command!.Execute(null);
        Arrange(window, 1100, 650);
        Assert.Equal(2, view.Cards().Count);
        Assert.All(view.Cards(), card => Assert.True(card.Part<Button>("SectionCardButton").IsEffectivelyEnabled));
        window.Close();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(1)]
    public void TheOverviewListsEverySegmentAsABlockAndNamesTheGoverningOneOnlyForSeveral(int segments)
    {
        using var environment = new DesktopControlEnvironment();
        var setup = Setup(segments);
        var document = new EditorDocument(setup.BuildSegments(),
            [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A")], [new EditorPointForce(Guid.NewGuid(), M(3), Force.FromNewtons(-1000), "F1")]);
        var editor = new EditorViewModel(document, () => { });
        var view = new EditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 1250, Height = 900 };
        window.Show();
        Arrange(window, 1250, 900);
        var overview = view;
        var table = Named<ItemsControl>(overview, "SegmentTable")!;
        var block = Named<Grid>(overview, "ProjectBlock")!;
        var assessments = Named<ItemsControl>(overview, "SegmentAssessmentList")!;

        // Every segment is a block, a single one included; only the governing indicator belongs to several.
        Assert.True(table.IsEffectivelyVisible);
        Assert.Equal(segments - 1, assessments.ItemCount);
        Assert.Equal(segments > 1, Named<Grid>(overview, "GoverningSegmentRow")!.IsVisible);
        Assert.Equal(segments > 1, Named<SpanDraft.Desktop.Controls.ModelGroup>(overview, "AdditionalSegmentsGroup")!.IsVisible);
        Assert.Equal(segments > 1 ? 1 : 0, editor.Overview.SegmentAssessments.Count(row => row.IsGoverning));
        Assert.Equal(segments, editor.Overview.Segments.Count);
        var blocks = table.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Name == "SegmentBlock").ToArray();
        Assert.Equal(segments, blocks.Length);
        Assert.Equal(editor.Overview.Segments.Select(s => s.Title),
            blocks.Select(b => b.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "SegmentBlockTitle").Text));
        // The description wraps between words, never between a number and its unit.
        Assert.Equal(editor.Overview.Segments.Select(s => SpanDraft.Desktop.Presentation.TechnicalLineBreaks.JoinUnits(s.Description)),
            blocks.Select(b => b.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "SegmentBlockDescription").Text));
        // Blocks stack without overlap and stay inside the overview block.
        for (int i = 1; i < blocks.Length; i++)
            Assert.True(blocks[i].TranslatePoint(default, window)!.Value.Y >= blocks[i - 1].TranslatePoint(default, window)!.Value.Y + blocks[i - 1].Bounds.Height - 0.5);
        Assert.All(blocks, b => Assert.True(b.TranslatePoint(new Point(b.Bounds.Width, 0), block)!.Value.X <= block.Bounds.Width + 0.5));
        if (segments > 1)
        {
            var governing = Assert.Single(editor.Overview.SegmentAssessments, assessment => assessment.IsGoverning);
            Assert.Equal(editor.Overview.Segments[editor.Presentation.Result!.Engineering.GoverningSegmentIndex].Title,
                governing.Heading);
            var row = Named<Grid>(overview, "GoverningSegmentRow")!;
            Assert.True(row.IsEffectivelyVisible);
            Assert.Equal(new[] { Strings.ReportGoverningSegment, governing.Heading }, row.Children.OfType<TextBlock>().Select(t => t.Text));
        }
        window.Close();
    }
}
