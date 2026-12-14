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

    private static (SectionDefinitionView View, Window Window) Show(SectionDefinitionViewModel model)
    {
        var view = new SectionDefinitionView { DataContext = model };
        var window = new Window { Content = view };
        window.Show();
        ArrangeSection(window, 1100, 650);
        return (view, window);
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
        var original = new ISectionGeometry(M(.1), M(.1), M(.012), M(.01), M(.005));
        setup.SelectedSection = original;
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
        if (withManual && Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } output)
        {
            Directory.CreateDirectory(output);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(
                PixelSize.FromSize(picker.Bounds.Size, 1), new Vector(96, 96));
            bitmap.Render(picker);
            bitmap.Save(Path.Combine(output, "profile-picker.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        var rows = picker.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.DoesNotContain(rows, b => b.Tag is InstallationChoice);
        var row = Assert.Single(rows, b => b.GetVisualDescendants().OfType<SpanDraft.Desktop.Controls.SectionShapeIcon>()
            .Any(icon => icon.Type == SectionEditorType.Angle));
        Assert.True(row.IsEffectivelyEnabled);
        row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(setup.IsOverview);
        Assert.IsType<AngleSectionGeometry>(setup.SelectedSection);
        var target = withManual ? SectionInstallation.FromPlanarAxis(profile, SectionAxisDesignation.U) : SectionInstallation.Zero;
        Assert.Equal(new SegmentBending.InstalledGeometry(target), setup.Bending);
        Assert.Equal(withManual, setup.SelectedCard.DiscreteInstallation);
        owner.Close();
    }

    [Fact]
    public void ExplicitlyIncompatibleAngleCanStillBeCorrectedInTheDefinition()
    {
        using var environment = new DesktopControlEnvironment();
        var profile = new AngleSectionGeometry(M(.12), M(.1), M(.008), M(.01));
        var target = SectionInstallation.FromPlanarAxis(profile, SectionAxisDesignation.U);
        var model = new SectionDefinitionViewModel(initialState: new(profile, new SegmentBending.InstalledGeometry(target)),
            otherSections: [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))]);
        model.InstallationInput!.PendingText = "-90";
        model.InstallationInput.Commit();
        var (view, window) = Show(model);
        Assert.False(model.CanConfirm);
        if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(1100, 650), new Vector(96, 96));
            bitmap.Render(view);
            bitmap.Save(Path.Combine(directory, "principal-angles.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        var buttons = view.GetVisualDescendants().OfType<Button>()
            .Where(b => b.DataContext is InstallationChoice && b.IsEffectivelyVisible).ToArray();
        Assert.Equal(4, buttons.Length);
        var scroll = view.FindControl<ScrollViewer>("InputScroll")!;
        Assert.All(buttons, b => Assert.True(b.TranslatePoint(new Point(0, b.Bounds.Height), scroll)!.Value.Y <= scroll.Bounds.Height));
        var principal = Assert.Single(buttons, b => ((InstallationChoice)b.DataContext!).Installation == target);
        Assert.True(principal.IsEffectivelyEnabled);
        principal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ArrangeSection(window, 1100, 650);
        Assert.True(model.CanConfirm);
        Assert.Equal(target, model.PreviewInstallation);
        Assert.False(model.HasCompatibilityMessage);
        Assert.True(model.Undo());
        Assert.False(model.CanConfirm);
        Assert.True(model.Redo());
        Assert.Equal(target, model.PreviewInstallation);
        Assert.True(model.CanConfirm);
        window.Close();
    }

    [Fact]
    public void RestrictedSliderReturnsVisiblyToTheSameExactChoice()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.Zero)),
            otherSections: [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))]);
        var (view, window) = Show(model);
        var slider = view.FindControl<Slider>("InstallationSlider")!;
        slider.Value = 10;
        Assert.Equal(SectionInstallation.Zero, model.PreviewInstallation);
        Assert.Equal(0, slider.Value);
        var labels = view.FindControl<Canvas>("InstallationTickLabels")!;
        Assert.NotEmpty(labels.Children);
        window.Close();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public async Task RestrictedAngleUsesResultPrecisionWithoutChangingTheExactChoice(string language)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        var section = new AngleSectionGeometry(M(.1), M(.06), M(.008), M(.01));
        var model = new SectionDefinitionViewModel(initialState: new(section, new SegmentBending.InstalledGeometry(SectionInstallation.Zero)),
            otherSections: [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))]);
        var (view, window) = Show(model);
        var choice = model.OrientationChoices.First(c => c.Installation.OffsetRadians != 0);
        model.ChooseOrientation(choice);
        var exact = choice.Installation;
        var field = model.InstallationInput!;
        var expected = SpanDraft.Desktop.Presentation.QuantityFormatter.Input(exact.Radians, SpanDraft.Desktop.Presentation.UnitCatalog.Degree, model.Presentation).Number;
        Assert.Equal(expected, field.PendingText);
        var inputControl = view.FindControl<ContentControl>("InstallationAngleInput")!;
        Assert.DoesNotContain(inputControl.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "≈");
        Assert.False(field.IsPending);
        ArrangeSection(window, 1100, 650);
        // Installation angles carry no approximation mark anywhere, also not in the slider's tick labels.
        Assert.All(model.OrientationChoices, c => Assert.DoesNotContain("≈", c.Label));
        var ticks = view.FindControl<Canvas>("InstallationTickLabels")!.GetVisualDescendants().OfType<TextBlock>().ToArray();
        Assert.Contains(ticks, t => t.Text == choice.Label.Replace(" °", "°") || t.Text == choice.Label);
        Assert.All(ticks, t => Assert.DoesNotContain("≈", t.Text));
        if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(1100, 650), new Vector(96, 96));
            bitmap.Render(view);
            bitmap.Save(Path.Combine(directory, $"rounded-angle-{language}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        SectionDefinitionResult? result = null;
        model.CloseRequested += value => result = value;
        Assert.True(await model.ConfirmAsync());
        Assert.Equal(exact, Assert.IsType<SegmentBending.InstalledGeometry>(result!.Bending).Installation);
        model.ApplyResultPresentation(new(significantDigits: 5));
        Assert.NotEqual(expected, field.PendingText);
        Assert.Equal(SpanDraft.Desktop.Presentation.QuantityFormatter.Input(exact.Radians, SpanDraft.Desktop.Presentation.UnitCatalog.Degree, model.Presentation).Number, field.PendingText);
        Assert.Equal(exact, model.PreviewInstallation);
        field.PendingText = "17";
        model.ApplyResultPresentation(new(significantDigits: 3));
        Assert.Equal("17", field.PendingText);
        Assert.True(field.Commit());
        Assert.NotEqual(exact, model.PreviewInstallation);
        Assert.True(model.Undo());
        Assert.Equal(exact, model.PreviewInstallation);
        field.PendingText = "invalid";
        Assert.False(field.Commit());
        model.ApplyResultPresentation(new(significantDigits: 5));
        Assert.Equal("invalid", field.PendingText);
        Assert.True(field.HasError);
        window.Close();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void ExactQuarterTurnTickLabelsAreExactAndIncludeBothEnds(string language)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.Zero)),
            otherSections: [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))]);
        var (view, window) = Show(model);
        var labels = view.FindControl<Canvas>("InstallationTickLabels")!.Children.OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.Equal(new[] { "-180°", "-90°", "0°", "90°", "180°" }, labels);
        var slider = view.FindControl<Slider>("InstallationSlider")!;
        slider.Value = -180;
        Assert.Equal(SectionInstallation.HalfTurn, model.PreviewInstallation);
        Assert.Equal(-180, slider.Value);
        slider.Value = 180;
        Assert.Equal(180, slider.Value);
        Assert.Equal(SectionInstallation.HalfTurn, model.PreviewInstallation);
        ArrangeSection(window, 1100, 650);
        if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(1100, 650), new Vector(96, 96));
            bitmap.Render(view);
            bitmap.Save(Path.Combine(directory, $"quarter-turns-{language}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        window.Close();
    }

    [Fact]
    public void FreeSliderMagnetizesOnlyDuringPointerGesture()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.Zero)));
        var (view, window) = Show(model);
        var slider = view.FindControl<Slider>("InstallationSlider")!;
        slider.Value = 89;
        Assert.Equal(89, slider.Value);
        var pointer = new Pointer(74, PointerType.Mouse, true);
        var point = slider.TranslatePoint(new Point(slider.Bounds.Width / 2, slider.Bounds.Height / 2), window)!.Value;
        slider.RaiseEvent(new PointerPressedEventArgs(slider, pointer, window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        slider.Value = 75;
        slider.Value = 89;
        Assert.Equal(90, slider.Value);
        slider.Value = 75;
        Assert.InRange(slider.Value, 74.999999999, 75.000000001);
        pointer.Capture(null);
        window.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SliderPointerDragSnapsAndMakesOneUndoableEdit(bool discrete)
    {
        using var environment = new DesktopControlEnvironment();
        var model = new SectionDefinitionViewModel(
            initialState: new(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.Zero)),
            otherSections: discrete ? [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))] : []);
        var (view, window) = Show(model);
        var slider = view.FindControl<Slider>("InstallationSlider")!;
        var thumb = Assert.Single(slider.GetVisualDescendants().OfType<Thumb>());
        var pointer = new Pointer(75, PointerType.Mouse, true);
        var start = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
        double track = slider.Bounds.Width - thumb.Bounds.Width;
        var end = start + new Vector(track / 4, 0);
        pointer.Capture(thumb);
        thumb.RaiseEvent(new PointerPressedEventArgs(thumb, pointer, window, start, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        Assert.Same(thumb, pointer.Captured);
        foreach (var point in new[] { start + new Vector(track / 6, 0), end })
            thumb.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, thumb, pointer, window, point, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
        thumb.RaiseEvent(new PointerReleasedEventArgs(thumb, pointer, window, end, 2,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));

        Assert.Equal(SectionInstallation.QuarterTurn, model.PreviewInstallation);
        var later = discrete ? SectionInstallation.Zero : SectionInstallation.FromRadians(Math.PI / 3);
        model.MoveInstallation(later.Radians * 180 / Math.PI);
        Assert.True(model.Undo());
        Assert.Equal(SectionInstallation.QuarterTurn, model.PreviewInstallation);
        Assert.True(model.Undo());
        Assert.Equal(SectionInstallation.Zero, model.PreviewInstallation);
        Assert.False(model.Undo());
        Assert.True(model.Redo());
        Assert.Equal(SectionInstallation.QuarterTurn, model.PreviewInstallation);
        model.ApplyResultPresentation(new(SpanDraft.Desktop.Presentation.UnitProfile.UnitedStates, 5));
        Assert.Equal(90, slider.Value);
        pointer.Capture(null);
        window.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DefinitionSketchAxesFollowInstallationAcrossFormChanges(bool installed)
    {
        using var environment = new DesktopControlEnvironment();
        SegmentBending bending = installed ? new SegmentBending.InstalledGeometry(SectionInstallation.Zero)
            : new SegmentBending.PlanarAxis(SectionAxisDesignation.Y);
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, bending), otherSections: installed ? [] : null);
        var (view, window) = Show(model);
        var sketch = view.FindControl<SpanDraft.Desktop.Controls.SectionPreviewControl>("SectionPreview")!;
        var orientation = view.FindControl<SpanDraft.Desktop.Controls.SectionPreviewControl>("OrientationPreview")!;
        Assert.Equal(installed, sketch.HideAxes);
        Assert.Equal(installed, orientation.IsEffectivelyVisible);
        model.SelectForm(SectionEditorType.Manual);
        ArrangeSection(window, 1100, 650);
        Assert.True(model.IsManual);
        Assert.False(sketch.HideAxes);
        Assert.True(model.Undo());
        ArrangeSection(window, 1100, 650);
        Assert.Equal(installed, sketch.HideAxes);
        window.Close();
    }

    [Fact]
    public void CaptureLossEndsTheSliderGestureWithoutMergingTheNextEdit()
    {
        using var environment = new DesktopControlEnvironment();
        var exact = SectionInstallation.FromParts(1, .123456789012345);
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(exact)));
        var (view, window) = Show(model);
        var slider = view.FindControl<Slider>("InstallationSlider")!;
        var pointer = new Pointer(73, PointerType.Mouse, true);
        var point = slider.TranslatePoint(new Point(slider.Bounds.Width / 2, slider.Bounds.Height / 2), window)!.Value;
        slider.RaiseEvent(new PointerPressedEventArgs(slider, pointer, window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        pointer.Capture(slider);
        slider.Value = 20;
        slider.Value = 25;
        pointer.Capture(null);
        var first = model.PreviewInstallation;
        slider.Value = 40;
        Assert.True(model.Undo());
        Assert.Equal(first, model.PreviewInstallation);
        Assert.True(model.Undo());
        Assert.Equal(exact, model.PreviewInstallation);
        window.Close();
    }

    [Fact]
    public void RestrictedSliderKeyboardStepsBetweenExactCompatibleChoices()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new SectionDefinitionViewModel(initialState: new(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.Zero)),
            otherSections: [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))]);
        var (view, window) = Show(model);
        var slider = view.FindControl<Slider>("InstallationSlider")!;
        slider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
        Assert.Equal(SectionInstallation.QuarterTurn, model.PreviewInstallation);
        Assert.True(model.Undo());
        Assert.Equal(SectionInstallation.Zero, model.PreviewInstallation);
        window.Close();
    }

    [Theory]
    [InlineData("de-DE", "free", 1100)]
    [InlineData("en-US", "free", 1250)]
    [InlineData("de-DE", "restricted", 1100)]
    [InlineData("en-US", "restricted", 1250)]
    [InlineData("de-DE", "free", 1250)]
    [InlineData("en-US", "free", 1100)]
    [InlineData("en-US", "circle", 1100)]
    [InlineData("de-DE", "manual", 1100)]
    public void InstallationControlsFollowTheSectionAndFitTheExistingDialog(string language, string scenario, int width)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(language);
        ISectionDefinition section = scenario switch
        {
            "circle" => new CircleSectionGeometry(M(.06)),
            "manual" => Manual,
            _ => new AngleSectionGeometry(M(.1), M(.06), M(.008), M(.01))
        };
        SegmentBending bending = scenario == "manual" ? new SegmentBending.PlanarAxis(SectionAxisDesignation.Y)
            : new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.3));
        var others = scenario == "restricted" ? new[] { new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y)) } : [];
        var model = new SectionDefinitionViewModel(initialState: new(section, bending), otherSections: others);
        var (view, window) = Show(model);
        ArrangeSection(window, width, 650);
        var controls = view.FindControl<StackPanel>("InstallationControls")!;
        Assert.Equal(scenario is "free" or "restricted", controls.IsEffectivelyVisible);
        Assert.Equal(scenario == "restricted", model.DiscreteInstallation);
        var definition = view.FindControl<SpanDraft.Desktop.Controls.SectionPreviewControl>("SectionPreview")!;
        if (scenario != "manual") { Assert.True(definition.HideAxes); Assert.Null(definition.Installation); }
        if (controls.IsEffectivelyVisible)
        {
            var preview = view.FindControl<SpanDraft.Desktop.Controls.SectionPreviewControl>("OrientationPreview")!;
            Assert.Same(definition.Geometry, preview.Geometry);
            Assert.True(preview.Bounds.Width >= 80 && preview.Bounds.Height >= 80);
        }
        if (Environment.GetEnvironmentVariable("SPANDRAFT_VISUAL_TEST_OUTPUT") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(width, 650), new Vector(96, 96));
            bitmap.Render(view);
            bitmap.Save(Path.Combine(directory, $"{scenario}-{language}-{width}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        window.Close();
    }

    [Fact]
    public void ACoupledAngleNextToManualValuesShowsTheReasonAndSelectableOrientations()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var model = new SectionDefinitionViewModel(
            initialState: new(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.Zero)),
            otherSections: [new SectionDescription(Manual, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y))]);
        var (view, window) = Show(model);
        var confirm = view.FindControl<Button>("ConfirmButton")!;
        var hint = view.FindControl<TextBlock>("CompatibilityHint")!;
        Assert.True(confirm.IsEffectivelyEnabled);
        Assert.False(hint.IsEffectivelyVisible);
        var box = Assert.Single(view.GetVisualDescendants().OfType<TextBox>(),
            box => ReferenceEquals(box.DataContext, model.InstallationInput));
        box.Text = "30";
        model.InstallationInput!.Commit();
        ArrangeSection(window, 1100, 650);
        Assert.False(confirm.IsEffectivelyEnabled);
        Assert.True(hint.IsEffectivelyVisible);
        Assert.Equal(Strings.OrientationCoupled, hint.Text);
        var slider = view.FindControl<Slider>("InstallationSlider")!;
        Assert.True(slider.IsEffectivelyVisible);
        Assert.True(model.DiscreteInstallation);
        Assert.Contains(model.OrientationChoices, choice => choice.Installation == SectionInstallation.QuarterTurn);
        slider.Value = 90;
        ArrangeSection(window, 1100, 650);
        Assert.Equal(SectionInstallation.QuarterTurn, model.PreviewInstallation);
        Assert.True(confirm.IsEffectivelyEnabled);
        Assert.False(hint.IsEffectivelyVisible);
        window.Close();
    }

    [Fact]
    public void ManualValuesAreExplainedAsIdealizedOrBlockedByACoupledSection()
    {
        using var environment = new DesktopControlEnvironment();
        var model = new SectionDefinitionViewModel(otherSections:
            [new SectionDescription(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.Zero))]);
        model.SelectForm(SectionEditorType.Manual);
        var (view, window) = Show(model);
        Assert.True(view.FindControl<TextBlock>("ManualIdealizationHint")!.IsEffectivelyVisible);
        Assert.False(view.FindControl<TextBlock>("ManualBlockedHint")!.IsEffectivelyVisible);
        window.Close();

        var blocked = new SectionDefinitionViewModel(otherSections:
            [new SectionDescription(Rectangle, new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.3)))]);
        (view, window) = Show(blocked);
        Assert.True(view.FindControl<TextBlock>("ManualBlockedHint")!.IsEffectivelyVisible);
        window.Close();
    }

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
        foreach (var (model, shown) in new[] { (global, true), (legacy, false) })
        {
            var view = new EditorView { DataContext = model };
            var window = new Window { Content = view };
            window.Show();
            window.Measure(new Size(1280, 800));
            window.Arrange(new Rect(0, 0, 1280, 800));
            window.UpdateLayout();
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
}
