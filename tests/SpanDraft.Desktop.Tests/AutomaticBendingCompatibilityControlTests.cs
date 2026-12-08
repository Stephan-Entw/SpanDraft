using static SpanDraft.Tests.DesktopControlEnvironment;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The controls of docs/AUTOMATIC_BENDING_COMPATIBILITY.md, section 6.</summary>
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
        var list = view.FindControl<ItemsControl>("OrientationChoiceList")!;
        var choices = list.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.Equal(model.OrientationChoices.Count, choices.Length);
        Assert.NotEmpty(choices);
        Assert.All(choices, button => Assert.True(button.IsEffectivelyVisible && button.Bounds.Width > 0));
        var quarter = choices.Single(button => ((InstallationChoice)button.DataContext!).Installation.Radians == Math.PI / 2);
        quarter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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
    public async Task AManualOnlyRegularProjectShowsTheGlobalAxesNoteAndOffersNoReport()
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
            Assert.Equal(shown, view.FindControl<TextBlock>("GlobalAxesNote")!.IsEffectivelyVisible);
            window.Close();
        }
        Assert.True(global.Presentation.IsSuccess);
        Assert.Equal(BeamMechanics.GlobalBending, editor.Document.Mechanics);
        Assert.False(main.CanReport);
    }
}
