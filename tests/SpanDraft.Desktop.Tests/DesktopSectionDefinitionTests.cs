using Avalonia.Controls;
using Avalonia;
using Avalonia.Threading;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Persistence;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class DesktopSectionDefinitionTests
{
    public static IEnumerable<object[]> ShapesAndCultures()
    {
        for (int kind = 0; kind < 9; kind++)
            foreach (var culture in new[] { "de-DE", "en-US" }) yield return [kind, culture];
    }

    [Theory]
    [MemberData(nameof(ShapesAndCultures))]
    public async Task LoadedDefinitionsRenderAndUnchangedSetupPreservesSectionAxisAndMaterial(int kind, string culture)
    {
        using var environment = new DesktopControlEnvironment();
        using var scope = new UiCultureScope(culture);
        ISectionDefinition section = kind == 8 ? new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new(SectionAxisDesignation.V, SecondMomentOfArea.FromMetersToTheFourth(8e-6), SectionModulus.FromCubicMeters(.0002)))
            : SectionTestShapes.Shape(kind, r: .5);
        var axis = section.Axes[^1].AxisDesignation;
        var material = new SpanDraft.Core.Materials.Material("Snapshot", ProjectTemplates.Material.YoungsModulus,
            ProjectTemplates.Material.YieldStrength, SpanDraft.Core.Materials.MaterialStrengthType.Re, MassDensity.FromKilogramsPerCubicMeter(7850),
            SpanDraft.Core.Materials.PoissonRatio.FromValue(.3));
        var state = State() with { Document = State().Document.WithSection(section, axis) with { Material = material } };
        var app = new App(create: false); var path = TestPath("loaded.spandraft");
        app.Files.Data[path] = ProjectFileCodec.Serialize(state); app.Dialogs.OpenPath = path;
        Assert.True(await app.Main.OpenAsync());
        var d = app.Main.Editor!.Document; var count = app.Analyses;
        app.Main.EditProject(); var setup = app.Main.Setup;
        Assert.Same(d.Section, setup.SelectedSection); Assert.Same(d.Material, setup.SelectedMaterial);
        Assert.Equal(d.Length, setup.SelectedLength);
        Assert.Equal(InputQuantityFormatter.FormatExact(d.Length.Meters, setup.ResultPresentation.Profile[QuantityKind.BeamLength]), setup.LengthInput.Text);
        Assert.True(setup.CanApply);
        SegmentBending expectedBending = section is IGeometricSectionDefinition geometry
            ? new SegmentBending.InstalledGeometry(SectionInstallation.FromPlanarAxis(geometry, axis))
            : new SegmentBending.PlanarAxis(axis);
        Assert.Equal(expectedBending, setup.Bending);
        Assert.Same(d.Material, setup.OriginalMaterial);
        var selected = d.Section.GetAxis(axis);
        // Stored properties of a manual section are given values; geometric sections derive results.
        string Format(double si, QuantityKind quantity) => SectionDisplay.Property(d.Section, si, quantity,
            setup.ResultPresentation);
        if (expectedBending is SegmentBending.InstalledGeometry installed)
        {
            // A rounded installation angle is shown without "≈", like in its input field.
            Assert.Equal(Strings.InstallationAngle + " " + QuantityFormatter.FormatInstallationAngle(
                installed.Installation.Radians, setup.ResultPresentation), setup.AxisSummary);
            Assert.DoesNotContain("≈", setup.AxisSummary);
            Assert.Empty(setup.Inertia);
            Assert.Empty(setup.Modulus);
        }
        else
        {
            Assert.Equal(Strings.BendingAxis + " " + new AxisChoice(axis).Label, setup.AxisSummary);
            Assert.Equal(Format(selected.SecondMomentOfArea.MetersToTheFourth, QuantityKind.SecondMomentOfArea), setup.Inertia);
            Assert.Equal(Format(selected.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus), setup.Modulus);
        }
        var view = new ProjectSetupView { DataContext = setup };
        var window = new Window { Content = view }; window.Show();
        window.Measure(new Size(1100, 650)); window.Arrange(new Rect(0, 0, 1100, 650)); Dispatcher.UIThread.RunJobs();
        var text = view.FirstCard().Part<TextBlock>("SectionDescription")!;
        var expectedCaption = SectionDisplay.Name(d.Section, setup.ResultPresentation);
        Assert.Equal(expectedCaption, text.Text);
        var expectedOverview = expectedBending is SegmentBending.InstalledGeometry orientation
            ? expectedCaption + " · " + QuantityFormatter.FormatInstallationAngle(
                orientation.Installation.Radians, setup.ResultPresentation)
            : expectedCaption;
        Assert.Equal(expectedOverview, app.Main.Editor.Overview.Section);
        var words = culture == "de-DE"
            ? new[] { "Rechteck", "Rechteckrohr", "Kreis", "Rundrohr", "I/H-Profil", "U-Profil", "T-Profil", "Winkelprofil", "Benutzerdefiniertes Profil" }
            : ["Rectangle", "Rectangular hollow", "Circle", "Circular hollow", "I/H section", "U section", "T section", "Angle", "Custom section"];
        Assert.StartsWith(words[kind], expectedCaption);
        setup.ApplyCommand.Execute(null);
        Assert.Same(d, app.Main.Editor.Document); Assert.False(app.Main.Session!.IsDirty);
        Assert.Equal(count, app.Analyses); Assert.Empty(app.Main.Session.UndoHistory);
        Assert.True(Regular(state).ContentEquals(app.Main.Session.CurrentRevision.State));
        window.Close();
    }
}
