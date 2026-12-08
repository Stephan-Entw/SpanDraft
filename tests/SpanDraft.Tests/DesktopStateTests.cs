using System.Globalization;
using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Layout;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

public class DesktopStateTests
{
    private sealed class UiCultureScope : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;
        private readonly CultureInfo _previousNumeric = CultureInfo.CurrentCulture;
        public UiCultureScope(string culture) => CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        public void Dispose() { CultureInfo.CurrentUICulture = _previous; CultureInfo.CurrentCulture = _previousNumeric; }
    }

    private sealed class Session
    {
        public int Calls { get; private set; }
        public BeamModel? LastBeam { get; private set; }
        public MainWindowViewModel Main { get; }
        public EditorViewModel Editor => Main.Editor!;

        public Session()
        {
            Main = new(beam =>
            {
                Calls++;
                LastBeam = beam;
                return BeamAnalysis.Analyze(beam, allowInstalledGeometry: true);
            });
        }

        public void Create() { Main.NewCommand.Execute(null); ProjectTestSupport.CompleteSetup(Main); Main.Setup.ApplyCommand.Execute(null); }
    }

    [Fact]
    public void StartupHasStartAndNoDocumentOrAnalysis()
    {
        var s = new Session();
        Assert.Equal(MainViewMode.Start, s.Main.Mode);
        Assert.Null(s.Main.Editor);
        Assert.Same(s.Main.StartPage, s.Main.CurrentViewModel);
        Assert.Equal(ProjectSetupMode.Create, s.Main.Setup.Mode);
        Assert.Null(s.Main.Setup.SelectedLength); Assert.Empty(s.Main.Setup.LengthInput.Text);
        Assert.Null(s.Main.Setup.SelectedSection); Assert.Null(s.Main.Setup.SelectedMaterial);
        Assert.False(s.Main.Setup.CanApply);
        Assert.Equal(0, s.Calls);
    }

    [Fact]
    public void CreateBuildsExpectedImmutableBeamAndAnalyzesOnce()
    {
        var s = new Session();
        s.Create();
        Assert.Equal(MainViewMode.Editor, s.Main.Mode);
        Assert.Same(s.Editor, s.Main.CurrentViewModel);
        Assert.Equal(1000, s.Editor.Document.Length.Millimeters);
        var section = Assert.IsType<SpanDraft.Core.Sections.Parametric.RectangularHollowSectionGeometry>(s.Editor.Document.Section);
        Assert.Equal(100, section.Width.Millimeters);
        Assert.Equal(100, section.Height.Millimeters);
        Assert.Equal(5, section.WallThickness.Millimeters);
        Assert.Equal(0, section.OuterRadius.Millimeters);
        Assert.Equal("S235JR", s.Editor.Document.Material.Name);
        Assert.Equal(210e9, s.Editor.Document.Material.YoungsModulus.Pascals);
        Assert.Equal(235e6, s.Editor.Document.Material.YieldStrength.Pascals);
        Assert.Empty(s.LastBeam!.Supports);
        Assert.Empty(s.LastBeam.Loads);
        Assert.Equal(s.Editor.Document.Length, s.LastBeam.Length);
        Assert.Same(section, s.LastBeam.Section);
        Assert.Equal(1, s.Calls);
    }

    [Theory]
    [InlineData("de-DE", "1000,5")]
    [InlineData("en-US", "1000.5")]
    public void InlineLengthCommitsToOneDocumentAndRefreshesDisplay(string cultureName, string text)
    {
        using var culture = new UiCultureScope(cultureName);
        var s = new Session();
        s.Create();
        EditorDocument previous = s.Editor.Document;
        var input = s.Editor.DimensionLength;
        input.Begin();
        input.Text = text;
        Assert.Same(previous, s.Editor.Document);
        Assert.Equal(1, s.Calls);
        Assert.Equal("1\u202f000 mm", s.Editor.DimensionLength.DisplayText);
        Assert.True(input.Confirm());
        input.LoseFocus();
        Assert.Equal(1000.5, s.Editor.Document.Length.Millimeters);
        Assert.NotSame(previous, s.Editor.Document);
        Assert.Equal(1000, previous.Length.Millimeters);
        Assert.Equal(s.Editor.Document.Length, s.LastBeam!.Length);
        Assert.Equal(text, input.Text);
        // The stored length keeps its digits; the display rounds it like every other value and marks it.
        Assert.Equal("≈ 1\u202f001 mm", s.Editor.DimensionLength.DisplayText);
        Assert.False(input.IsEditing);
        Assert.Equal(2, s.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e312")]
    [InlineData("1e-323")]
    [InlineData("1,000.5")]
    public void InvalidEnterRetainsCommittedStateAndAllowsCorrection(string text)
    {
        using var culture = new UiCultureScope("en-US");
        var s = new Session();
        s.Create();
        var previous = s.Editor.Document;
        var input = s.Editor.DimensionLength;
        input.Begin();
        input.Text = text;
        Assert.False(input.Confirm());
        Assert.True(input.IsEditing);
        Assert.True(input.HasError);
        Assert.Same(previous, s.Editor.Document);
        Assert.Equal(1, s.Calls);
        input.Text = "1200";
        Assert.False(input.HasError);
        Assert.True(input.Confirm());
        Assert.Equal(1200, s.Editor.Document.Length.Millimeters);
        Assert.Equal(2, s.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EscapeDiscardsValidOrInvalidInputWithoutAnalysis(bool valid)
    {
        var s = new Session();
        s.Create();
        var original = s.Editor.Document;
        var input = s.Editor.DimensionLength;
        input.Begin();
        input.Text = valid ? "1500" : "invalid";
        input.Cancel();
        input.LoseFocus();
        Assert.False(input.IsEditing);
        Assert.False(input.HasError);
        Assert.Equal("1000", input.Text);
        Assert.Same(original, s.Editor.Document);
        Assert.Equal(1, s.Calls);
    }

    [Theory]
    [InlineData("1500", 1500, 2)]
    [InlineData("invalid", 1000, 1)]
    [InlineData("1000", 1000, 1)]
    public void FocusLossCommitsOrRestoresAndCannotCommitTwice(string text, double expected, int calls)
    {
        var s = new Session();
        s.Create();
        var input = s.Editor.DimensionLength;
        input.Begin();
        input.Text = text;
        input.LoseFocus();
        input.LoseFocus();
        Assert.False(input.IsEditing);
        Assert.False(input.HasError);
        Assert.Equal(expected, s.Editor.Document.Length.Millimeters);
        Assert.Equal(InputQuantityFormatter.FormatExact(s.Editor.Document.Length.Meters, UnitCatalog.Millimeter), input.Text);
        Assert.Equal(calls, s.Calls);
    }

    [Fact]
    public void UnchangedEnterDoesNotAnalyze()
    {
        var s = new Session();
        s.Create();
        s.Editor.DimensionLength.Begin();
        Assert.True(s.Editor.DimensionLength.Confirm());
        Assert.Equal(1, s.Calls);
    }

    [Fact]
    public void EditCancelDiscardsTemporaryChoicesAndPreservesEditorIdentity()
    {
        var s = new Session();
        s.Create();
        var editor = s.Editor;
        var document = editor.Document;
        s.Main.EditProject();
        Assert.Equal(ProjectSetupMode.Edit, s.Main.Setup.Mode);
        Assert.Same(document.Section, s.Main.Setup.SelectedSection);
        Assert.Same(document.Material, s.Main.Setup.SelectedMaterial);
        s.Main.Setup.SelectedMaterial = new("Temporary", Pressure.FromPascals(100e9), Pressure.FromMegapascals(100), MaterialStrengthType.Re);
        s.Main.Setup.SelectedSection = new RectangleSection(Length.FromMillimeters(30), Length.FromMillimeters(40));
        Assert.Same(document, editor.Document);
        s.Main.Setup.CancelCommand.Execute(null);
        Assert.Equal(MainViewMode.Editor, s.Main.Mode);
        Assert.Same(editor, s.Editor);
        Assert.Same(document, s.Editor.Document);
        Assert.Equal(1, s.Calls);
    }

    [Fact]
    public void EditApplyKeepsLengthAndCommitsSectionAndMaterialTogetherOnce()
    {
        var s = new Session();
        s.Create();
        s.Editor.DimensionLength.Begin();
        s.Editor.DimensionLength.Text = "1500";
        s.Editor.DimensionLength.Confirm();
        var editor = s.Editor;
        s.Main.EditProject();
        var material = new Material("Alternative", Pressure.FromPascals(100e9), Pressure.FromMegapascals(100), MaterialStrengthType.Re);
        var section = new SpanDraft.Core.Sections.Parametric.RectangleSectionGeometry(Length.FromMillimeters(30), Length.FromMillimeters(40));
        s.Main.Setup.SelectedMaterial = material;
        s.Main.Setup.SelectedSection = section;
        Assert.Equal(2, s.Calls);
        s.Main.Setup.ApplyCommand.Execute(null);
        Assert.Same(editor, s.Editor);
        Assert.Same(section, s.Editor.Document.Section);
        Assert.Same(material, s.Editor.Document.Material);
        Assert.Equal(1500, s.Editor.Document.Length.Millimeters);
        Assert.Same(section, s.LastBeam!.Section);
        Assert.Same(material, s.LastBeam.Material);
        Assert.Equal(3, s.Calls);
        Assert.Equal(MainViewMode.Editor, s.Main.Mode);
    }

    [Fact]
    public void ApplyUnchangedSetupPreservesDocumentAndDoesNotAnalyzeAgain()
    {
        var s = new Session();
        s.Create();
        var document = s.Editor.Document;
        s.Main.EditProject();
        s.Main.Setup.ApplyCommand.Execute(null);
        Assert.Equal(1, s.Calls);
        Assert.Same(document, s.Editor.Document);
    }

    [Theory]
    [InlineData("de-DE", "1000,5")]
    [InlineData("en-US", "1000.5")]
    public void ParsingAndFormattingUseRegionalCultureEvenWhenUiCultureDiffers(string culture, string input)
    {
        using var scope = new ResultCultureScope(culture, culture == "de-DE" ? "en-US" : "de-DE");
        Assert.True(InputQuantityFormatter.TryParseLength(input, UnitCatalog.Millimeter, out var length));
        Assert.Equal(1000.5, length.Millimeters);
        Assert.Equal(input, InputQuantityFormatter.FormatExact(length.Meters, UnitCatalog.Millimeter));
        Assert.Equal("1000", InputQuantityFormatter.FormatExact(1, UnitCatalog.Millimeter));
    }

    [Theory]
    [InlineData("de-DE", "Querschnitt", "Projekt erstellen")]
    [InlineData("en-US", "Section", "Create Project")]
    [InlineData("fr-FR", "Section", "Create Project")]
    public void ResourcesLocalizeAndFallbackToEnglish(string culture, string section, string create)
    {
        using var scope = new UiCultureScope(culture);
        Assert.Equal(section, Strings.Section);
        Assert.Equal(create, Strings.CreateProject);
    }

    private static BeamModel AnalysisBeam(IEnumerable<Support> supports, IEnumerable<BeamLoad>? loads = null) =>
        new(Length.FromMeters(2), ProjectTemplates.Material,
            new CustomSection(Area.FromSquareMeters(0.01),
                SecondMomentOfArea.FromMetersToTheFourth(1e-6), SectionModulus.FromCubicMeters(0.001)),
            supports, loads ?? []);

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void MissingSupportsUsesStructuredCodeAndNoTechnicalDiagnostic(string uiCulture)
    {
        using var culture = new UiCultureScope(uiCulture);
        var outcome = BeamAnalysis.Analyze(AnalysisBeam([]));
        var state = AnalysisPresentationState.FromOutcome(outcome);
        Assert.Equal(AnalysisPresentationKind.MissingSupports, state.Kind);
        Assert.Equal(uiCulture == "de-DE" ? "Noch keine Ergebnisse" : "No results yet", state.StatusTitle);
        Assert.Equal(uiCulture == "de-DE"
            ? "Ergänze eine Lagerung, damit das Modell berechnet werden kann."
            : "Add supports to calculate results for this model.", state.StatusText);
        Assert.DoesNotContain(outcome.Failure!.TechnicalMessage, state.StatusText);
        Assert.Null(state.Result);
        Assert.False(state.IsSuccess);
        Assert.Empty(state.Displacement);
    }

    [Theory]
    [InlineData("de-DE", AnalysisPresentationKind.IncompleteModel)]
    [InlineData("en-US", AnalysisPresentationKind.IncompleteModel)]
    [InlineData("de-DE", AnalysisPresentationKind.UnstableModel)]
    [InlineData("en-US", AnalysisPresentationKind.UnstableModel)]
    [InlineData("de-DE", AnalysisPresentationKind.IllConditionedSystem)]
    [InlineData("en-US", AnalysisPresentationKind.IllConditionedSystem)]
    [InlineData("de-DE", AnalysisPresentationKind.NumericalFailure)]
    [InlineData("en-US", AnalysisPresentationKind.NumericalFailure)]
    public void StructuredAnalysisFailuresMapToLocalizedPresentation(string uiCulture, AnalysisPresentationKind kind)
    {
        using var culture = new UiCultureScope(uiCulture);
        var fixedSupport = new Support(Length.FromMeters(0), SupportType.Fixed);
        BeamModel beam = kind switch
        {
            AnalysisPresentationKind.IncompleteModel => AnalysisBeam([new(Length.FromMeters(3), SupportType.Fixed)]),
            AnalysisPresentationKind.UnstableModel => AnalysisBeam([new(Length.FromMeters(0), SupportType.Roller),
                new(Length.FromMeters(2), SupportType.Roller)]),
            // The solver's own output gate rejects this stable model: supports 2^-28 m apart under a symmetric load.
            AnalysisPresentationKind.IllConditionedSystem => AnalysisBeam(
                [new(Length.FromMeters(1), SupportType.Pinned), new(Length.FromMeters(1 + Math.ScaleB(1, -28)), SupportType.Roller)],
                [new DistributedLoad(Length.FromMeters(0.25), Length.FromMeters(1.75), ForcePerLength.FromNewtonsPerMeter(3))]),
            _ => AnalysisBeam([fixedSupport],
                [new PointForce(Length.FromMeters(2), Force.FromNewtons(double.MaxValue)),
                 new PointForce(Length.FromMeters(2), Force.FromNewtons(double.MaxValue))])
        };
        var outcome = BeamAnalysis.Analyze(beam);
        var state = AnalysisPresentationState.FromOutcome(outcome);
        Assert.Equal(kind, state.Kind);
        if (kind == AnalysisPresentationKind.IllConditionedSystem)
            Assert.Equal(BeamAnalysisFailureCode.IllConditionedSystem, outcome.Failure!.Code);
        Assert.Null(state.Result);
        Assert.DoesNotContain(outcome.Failure!.TechnicalMessage, state.StatusText);
        var (title, text) = (uiCulture, kind) switch
        {
            ("de-DE", AnalysisPresentationKind.IncompleteModel) => ("Noch keine Ergebnisse",
                "Prüfe, ob alle Modellangaben vollständig und gültig sind."),
            ("en-US", AnalysisPresentationKind.IncompleteModel) => ("No results yet",
                "Check that all model inputs are complete and valid."),
            ("de-DE", AnalysisPresentationKind.UnstableModel) => ("Modell nicht stabil",
                "Prüfe die Lagerung. Das Modell ist nicht ausreichend gehalten."),
            ("en-US", AnalysisPresentationKind.UnstableModel) => ("Model is unstable",
                "Check the supports. The model is not sufficiently restrained."),
            ("de-DE", AnalysisPresentationKind.IllConditionedSystem) => ("Berechnung nicht möglich",
                "Für dieses Modell konnte kein numerisch verlässliches Ergebnis ermittelt werden. Prüfe Lagerabstände und Steifigkeiten."),
            ("en-US", AnalysisPresentationKind.IllConditionedSystem) => ("Calculation not possible",
                "A numerically reliable result could not be obtained for this model. Check support spacing and stiffness values."),
            ("de-DE", _) => ("Berechnung nicht möglich",
                "Die Berechnung konnte nicht abgeschlossen werden. Prüfe das Modell und die Eingabewerte."),
            _ => ("Calculation not possible",
                "The calculation could not be completed. Check the model and input values.")
        };
        Assert.Equal(title, state.StatusTitle);
        Assert.Equal(text, state.StatusText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuccessDisplaysExistingEngineeringResultAndInfinity(bool loaded)
    {
        using var culture = new UiCultureScope("de-DE");
        var outcome = BeamAnalysis.Analyze(AnalysisBeam([new(Length.FromMeters(0), SupportType.Fixed)],
            loaded ? [new PointForce(Length.FromMeters(2), Force.FromNewtons(-1000))] : []));
        var state = AnalysisPresentationState.FromOutcome(outcome);
        Assert.Equal(AnalysisPresentationKind.Success, state.Kind);
        Assert.True(state.IsSuccess);
        Assert.Same(outcome.Result, state.Result);
        var engineering = outcome.Result!.Engineering;
        Assert.Equal(QuantityFormatter.FormatResult(engineering.TransverseDisplacementMagnitude.Meters,
            QuantityKind.TransverseDisplacement), state.Displacement);
        Assert.Equal(QuantityFormatter.FormatResult(engineering.BendingMomentMagnitude.NewtonMeters,
            QuantityKind.Moment), state.Moment);
        Assert.Equal(QuantityFormatter.FormatResult(engineering.MaximumBendingStress.Pascals,
            QuantityKind.Stress), state.Stress);
        Assert.Equal(QuantityFormatter.FormatResult(engineering.SafetyFactor, QuantityKind.SafetyFactor), state.SafetyFactor);
        if (!loaded) Assert.Equal("∞", state.SafetyFactor);
    }

    [Theory]
    [InlineData(900, 500, 1)]
    [InlineData(1100, 650, 2.5)]
    [InlineData(1, 1, 1e-12)]
    [InlineData(900, 500, 1e300)]
    public void ViewportMapsEndpointsAndRoundTripsInteriorWithoutMillimeterPixelCoupling(
        double width, double height, double length)
    {
        var viewport = DesktopLayoutFixture.Fit(width, height, length);
        Assert.Equal(viewport.Layout.Stations[0].ScreenX, viewport.Layout.Transform.PhysicalToScreen(0));
        Assert.Equal(viewport.Layout.Stations[^1].ScreenX, viewport.Layout.Transform.PhysicalToScreen(length));
        NumericAssert.Close(length * 0.25, viewport.Layout.Transform.ScreenToPhysical(viewport.Layout.Transform.PhysicalToScreen(length * 0.25)));
        Assert.True(viewport.Layout.Stations[^1].ScreenX > viewport.Layout.Stations[0].ScreenX);
        Assert.Equal(Math.Max(0, height - SchematicMetrics.BelowBeamSpace), viewport.Viewport.BeamY);
    }
}
