using SpanDraft.Desktop.Presentation;
using static SpanDraft.Tests.DesktopControlEnvironment;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>Section compatibility controls (docs/DESKTOP.md#installed-geometry).</summary>
[Collection("Avalonia")]
public sealed class AutomaticBendingCompatibilityControlTests : SectionDefinitionPrototypeTestSupport
{
    private static ManualSectionDefinition Manual => new(SpanDraft.Core.Units.Area.FromSquareMeters(.003),
        new ManualSectionAxis(SectionAxisDesignation.Y, SpanDraft.Core.Units.SecondMomentOfArea.FromMetersToTheFourth(1e-5),
            SpanDraft.Core.Units.SectionModulus.FromCubicMeters(1e-4)));
    private static RectangleSectionGeometry Rectangle => new(M(.04), M(.08));

    [Fact]
    public async Task AManualOnlyRegularProjectShowsTheGlobalAxesNote()
    {
        using var environment = new DesktopControlEnvironment();
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        main.Setup.SelectedSection = Manual;
        CompleteSetup(main);
        Assert.True(await main.Setup.ConfirmAsync());
        var editor = main.Editor!;
        var support = new EditorSupport(Guid.NewGuid(), M(0), SupportType.Fixed, "A");
        var legacy = new EditorViewModel(new EditorDocument(editor.Document.Segments, [support]), () => { });
        var global = new EditorViewModel(new EditorDocument(editor.Document.Segments, [support],
            mechanics: BeamMechanics.GlobalBending), () => { });
        // A manual axis is proven purely vertical, so its note and plane selector are hidden; a rotated, loaded rectangle keeps both.
        var coupled = new EditorViewModel(new EditorDocument(
            [new EditorSegment(editor.Document.Segments[0].Material, Rectangle,
                new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.6))) { Length = M(2) }], [support],
            [EditorPointLoad.Create(Guid.NewGuid(), M(2), PointLoadKind.Force, -1000, "F")]), () => { });
        foreach (var (model, shown) in new[] { (global, false), (legacy, false), (coupled, true) })
        {
            var view = new EditorView { DataContext = model };
            var window = new Window { Content = view };
            window.Show();
            ArrangeSection(window, 1280, 800);
            var note = view.FindControl<TextBlock>("GlobalAxesNote")!;
            Assert.Equal(shown, note.IsEffectivelyVisible);
            if (shown)
            {
                Assert.True(view.FindControl<TabStrip>("ResultPlaneSelector")!.IsVisible);
                Assert.True(note.Bounds.Top >= 0);
            }
            window.Close();
        }
        Assert.True(global.Presentation.IsSuccess);
        Assert.Equal(BeamMechanics.GlobalBending, editor.Document.Mechanics);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AngleProfileIsPickedInOneStepWithItsOwnInitialOrientation(bool withManual)
    {
        using var environment = new DesktopControlEnvironment();
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        setup.SelectedSection = new ISectionGeometry(M(.1), M(.1), M(.012), M(.01), M(.005));
        setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.Zero.AddQuarterTurns(3));
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 1;
        var profile = new AngleSectionGeometry(M(.12), M(.1), M(.008), M(.01));
        setup.SelectedSection = profile;
        setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromPlanarAxis(profile, SectionAxisDesignation.U));
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 2;
        if (withManual) setup.SelectedSection = Manual;
        setup.SelectedSegmentIndex = 0;
        var anchor = new Button { Width = 440 };
        var owner = new Window { Content = anchor };
        owner.Show();
        ArrangeSection(owner, 1100, 650);
        var picker = new DefinitionPicker(anchor, setup, true);
        picker.Open();
        ArrangeSection(owner, 1100, 650);

        var rows = picker.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.DoesNotContain(rows, b => b.Tag is InstallationChoice);
        var row = Assert.Single(rows, b => b.GetVisualDescendants().OfType<SectionFormIcon>()
            .Any(icon => icon.Type == SectionEditorType.Angle));
        Assert.True(row.IsEffectivelyEnabled);
        // A row says before the choice that the section would have to be turned, but stays available.
        string Angle(double radians) => QuantityFormatter.FormatInstallationAngle(radians, setup.ResultPresentation);
        string note = string.Format(Strings.OrientationWillAdjust, Angle(0), Angle(SectionInstallation.FromPlanarAxis(profile, SectionAxisDesignation.U).Radians));
        Assert.Equal(withManual ? 1 : 0, row.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text == note && t.Bounds.Height > 0));
        row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.True(setup.IsOverview);
        Assert.IsType<AngleSectionGeometry>(setup.SelectedSection);
        var target = withManual ? SectionInstallation.FromPlanarAxis(profile, SectionAxisDesignation.U) : SectionInstallation.Zero;
        Assert.Equal(new SegmentBending.InstalledGeometry(target), setup.Bending);
        Assert.Equal(withManual, setup.SelectedCard.DiscreteInstallation);
        owner.Close();
    }

    /// <summary>The segment card with its angle panel open, as the project page shows it.</summary>
    private static (ProjectSetupViewModel Setup, Window Window, Slider Slider, TextBox Input) OpenAnglePanel(SectionInstallation installation)
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        setup.SelectedSection = Rectangle;
        setup.Bending = new SegmentBending.InstalledGeometry(installation);
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view };
        window.Show();
        ArrangeSection(window, 1100, 800);
        setup.SelectedCard.Expanded = true;
        ArrangeSection(window, 1100, 800);
        T Named<T>(string name) where T : Control =>
            Assert.Single(view.GetVisualDescendants().OfType<T>(), c => c.Name == name && c.IsEffectivelyVisible);
        return (setup, window, Named<Slider>("DraftAngleSlider"), Named<TextBox>("AngleInput"));
    }

    private static SectionInstallation Installation(ProjectSetupViewModel setup) =>
        Assert.IsType<SegmentBending.InstalledGeometry>(setup.Bending).Installation;

    [Fact]
    public void LosingThePointerCaptureEndsTheSliderMagnet()
    {
        using var environment = new DesktopControlEnvironment();
        var (setup, window, slider, _) = OpenAnglePanel(SectionInstallation.Zero);
        var pointer = new Pointer(73, PointerType.Mouse, true);
        var point = slider.TranslatePoint(new Point(slider.Bounds.Width / 2, slider.Bounds.Height / 2), window)!.Value;
        slider.RaiseEvent(new PointerPressedEventArgs(slider, pointer, window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        pointer.Capture(slider);
        // With the pointer, one pixel around a multiple of 15 degrees belongs to it, which is more than half a degree here.
        Assert.InRange(slider.Bounds.Width, 360, 590);
        slider.SetCurrentValue(RangeBase.ValueProperty, 89.4);
        Assert.Equal(90, slider.Value);

        pointer.Capture(null);
        slider.SetCurrentValue(RangeBase.ValueProperty, 75d);
        slider.SetCurrentValue(RangeBase.ValueProperty, 89.4);

        Assert.Equal(89, slider.Value);
        Assert.Equal(89 * Math.PI / 180, Installation(setup).Radians, 12);
        window.Close();
    }

    [Fact]
    public void DraggingTheSliderThumbSnapsToTheQuarterTurn()
    {
        using var environment = new DesktopControlEnvironment();
        var (setup, window, slider, input) = OpenAnglePanel(SectionInstallation.Zero);
        var thumb = Assert.Single(slider.GetVisualDescendants().OfType<Thumb>());
        var pointer = new Pointer(75, PointerType.Mouse, true);
        var start = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
        var end = start + new Vector((slider.Bounds.Width - thumb.Bounds.Width) / 4, 0);
        pointer.Capture(thumb);
        thumb.RaiseEvent(new PointerPressedEventArgs(thumb, pointer, window, start, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        Assert.Same(thumb, pointer.Captured);
        foreach (var point in new[] { start + new Vector((end.X - start.X) / 2, 0), end })
            thumb.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, thumb, pointer, window, point, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
        thumb.RaiseEvent(new PointerReleasedEventArgs(thumb, pointer, window, end, 2,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
        pointer.Capture(null);

        Assert.Equal(SectionInstallation.QuarterTurn, Installation(setup));
        Assert.Equal(90, slider.Value);
        Assert.Equal("90", input.Text);
        window.Close();
    }

    [Theory]
    [InlineData("de-DE", "30,5")]
    [InlineData("en-US", "30.5")]
    public void TheAngleFieldShowsShortDegreesAndOnlyARealEditChangesTheExactOrientation(string language, string edited)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        var original = SectionInstallation.FromRadians(Math.PI / 6);
        var (setup, window, slider, input) = OpenAnglePanel(original);
        Assert.Equal("30", input.Text);

        Assert.True(input.Focus());
        Assert.True(slider.Focus());
        Assert.Equal("30", input.Text);
        Assert.Equal(original, Installation(setup));

        Assert.True(input.Focus());
        input.Text = edited;
        input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Assert.NotEqual(original, Installation(setup));
        Assert.Equal(30.5 * Math.PI / 180, Installation(setup).Radians, 12);
        window.Close();
    }

    [Fact]
    public void ARealEditWithTheSameDisplayedAngleReplacesTheExactOrientation()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var exact = SectionInstallation.FromParts(1, -double.Epsilon);
        var (setup, window, _, input) = OpenAnglePanel(exact);
        Assert.Equal(SectionInstallation.QuarterTurn.Radians, exact.Radians);
        Assert.Equal("90", input.Text);
        Assert.Equal(exact, Installation(setup));

        Assert.True(input.Focus());
        input.Text = "90,0";
        input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });

        Assert.Equal(SectionInstallation.QuarterTurn, Installation(setup));
        window.Close();
    }
}
