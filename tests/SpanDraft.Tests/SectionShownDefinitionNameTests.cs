using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-98 A1: the title, the sketch and the values of the editor always describe one and the same definition: the draft
/// while the typed values are valid, otherwise the last valid state of the active form. An invalid text never reaches a name.
/// </summary>
public sealed partial class SectionShownDefinitionNameTests
{
    private static readonly ResultPresentationOptions Mechanical = new(UnitProfile.MechanicalEngineering, significantDigits: 5);
    private static readonly ResultPresentationOptions UnitedStates = new(UnitProfile.UnitedStates, significantDigits: 5);

    private static RectangleSectionGeometry Rect(double bMm, double hMm) => new(Length.FromMillimeters(bMm), Length.FromMillimeters(hMm));
    private static string Generated(ISectionDefinition section, ResultPresentationOptions? options = null) => SectionDisplay.Name(section, options ?? Mechanical);

    private static SectionDefinitionViewModel Editor(ISectionDefinition section, string? chosen = null, string? stored = null,
        ResultPresentationOptions? options = null) => new(options ?? Mechanical, showLibraryOption: false,
        initialState: new(section, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y), chosen, stored),
        saveTemplate: _ => Task.FromResult<string?>(null), mode: SectionEditorMode.LibraryEntry);

    private static SectionDefinitionInput Input(SectionDefinitionViewModel vm, string key) => vm.Parameters.Single(i => i.Key == key);
    private static void Type(SectionDefinitionViewModel vm, string key, string text) => Input(vm, key).PendingText = text;
    private static void Commit(SectionDefinitionViewModel vm, string key, string text) { Type(vm, key, text); Assert.True(Input(vm, key).Commit()); }

    /// <summary>Everything the pane shows of a definition: the value table of the shown section, its sketch and its technical designation.</summary>
    private static (string Technical, string Values, double Width, double Height) Shown(SectionDefinitionViewModel vm)
    {
        var table = SectionPropertyPresenter.Present(SectionPropertyModel.Of(vm.ShownSection!), Mechanical);
        string values = table.Area + "|" + string.Join(";", table.Blocks.SelectMany(b => b.Rows).SelectMany(r => r.Cells));
        return (vm.TechnicalName!, values, vm.Preview!.Width, vm.Preview.Height);
    }

    private static void AssertDescribes(SectionDefinitionViewModel vm, ISectionDefinition expected, string? expectedTitle = null)
    {
        Assert.NotNull(vm.ShownSection);
        Assert.True(ProjectState.SectionContentEquals(expected, vm.ShownSection!), "The shown section is not the expected definition.");
        var reference = Editor(expected);
        Assert.Equal(Shown(reference), Shown(vm));
        Assert.Equal(Generated(expected), vm.TechnicalName);
        if (expectedTitle is not null) Assert.Equal(expectedTitle, vm.DisplayName);
        Assert.Equal(vm.DisplayName, vm.HeaderTitle);
    }

    private static SectionDefinitionViewModel Rectangle100x200() => Editor(Rect(100, 200));

    [Fact]
    public void AValidUnconfirmedChangeFollowedByAnInvalidTextKeepsTitleSketchAndValuesOnTheLastValidState()
    {
        var vm = Rectangle100x200();
        AssertDescribes(vm, Rect(100, 200), Generated(Rect(100, 200)));
        Type(vm, "b", "150");
        AssertDescribes(vm, Rect(150, 200), Generated(Rect(150, 200)));
        Assert.False(vm.ShowsLastValid);
        Type(vm, "b", "ABC");
        Assert.True(vm.ShowsLastValid);
        // The title is the 150 × 200 mm of the sketch and the values, not the confirmed 100 × 200 mm and never "ABC".
        AssertDescribes(vm, Rect(150, 200), Generated(Rect(150, 200)));
        Assert.DoesNotContain("ABC", vm.DisplayName);
        Assert.False(vm.CanConfirm); Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.Equal(Rect(100, 200).Width, ((RectangleSectionGeometry)vm.Section!).Width);
    }

    [Fact]
    public void AValidUnconfirmedChangeFollowedByAGeometricallyImpossibleNumberKeepsTheLastValidState()
    {
        var vm = Editor(new RectangularHollowSectionGeometry(Length.FromMillimeters(100), Length.FromMillimeters(100), Length.FromMillimeters(10), Length.FromMillimeters(0)));
        Type(vm, "b", "120");
        var wider = new RectangularHollowSectionGeometry(Length.FromMillimeters(120), Length.FromMillimeters(100), Length.FromMillimeters(10), Length.FromMillimeters(0));
        AssertDescribes(vm, wider, Generated(wider));
        // A wall that is thicker than half the section parses but is no section.
        Type(vm, "t", "80");
        Assert.True(vm.ShowsLastValid);
        AssertDescribes(vm, wider, Generated(wider));
        Assert.False(vm.CanConfirm);
        vm.RevealErrorsNow();
        AssertDescribes(vm, wider, Generated(wider));
    }

    [Fact]
    public void TheReturnToAValidValueShowsTheNewDefinitionAndTheReturnToTheStoredOneShowsTheStoredName()
    {
        var stored = Rect(100, 200);
        string storedName = "Gespeicherter Name";
        var vm = Editor(stored, stored: storedName);
        Assert.Equal(storedName, vm.DisplayName);
        Type(vm, "b", "150"); Type(vm, "b", "ABC");
        AssertDescribes(vm, Rect(150, 200), Generated(Rect(150, 200)));
        Type(vm, "b", "175");
        AssertDescribes(vm, Rect(175, 200), Generated(Rect(175, 200)));
        // Back to the stored definition: the stored name is the automatic name again, with typed or confirmed text.
        Type(vm, "b", "100");
        Assert.Equal(storedName, vm.DisplayName); Assert.False(vm.HasCustomName);
        Type(vm, "b", "ABC"); Type(vm, "b", "100");
        Assert.Equal(storedName, vm.DisplayName);
        Assert.False(vm.HasPendingChanges);
    }

    [Fact]
    public void AStoredNameIsNeverReplacedByTheNameOfAnInvalidStateAndTheLastValidStoredDefinitionKeepsIt()
    {
        var stored = Rect(100, 200);
        var vm = Editor(stored, stored: "Gespeichert");
        // The last valid state is the stored definition itself: the invalid text shows it with its stored name.
        Type(vm, "b", "ABC");
        Assert.True(vm.ShowsLastValid);
        Assert.Equal("Gespeichert", vm.DisplayName);
        AssertDescribes(vm, stored, "Gespeichert");
        Assert.False(vm.CanConfirm);
    }

    [Fact]
    public void AChosenNameStaysAndTheTechnicalSecondNameDescribesTheShownState()
    {
        var vm = Editor(Rect(100, 200), chosen: "Mein Träger");
        Type(vm, "b", "150");
        Assert.Equal("Mein Träger", vm.DisplayName); Assert.Equal(Generated(Rect(150, 200)), vm.TechnicalName);
        Type(vm, "b", "ABC");
        Assert.Equal("Mein Träger", vm.DisplayName); Assert.True(vm.HasCustomName);
        AssertDescribes(vm, Rect(150, 200), "Mein Träger");
        Type(vm, "b", "100");
        Assert.Equal(Generated(Rect(100, 200)), vm.TechnicalName);
    }

    [Fact]
    public void AFormChangeShowsTheNameOfTheLastValidStateOfThatFormAndNeverOneOfAnotherForm()
    {
        var vm = Rectangle100x200();
        Type(vm, "b", "150"); Type(vm, "b", "ABC");
        vm.SelectForm(SectionEditorType.Circle);
        // The circle was never valid: it shows its template and the incomplete name, not the rectangle.
        Assert.False(vm.ShowsLastValid);
        Assert.DoesNotContain("150", vm.DisplayName);
        Assert.Null(vm.TechnicalName);
        vm.SelectForm(SectionEditorType.Rectangle);
        AssertDescribes(vm, Rect(150, 200), Generated(Rect(150, 200)));
    }

    [Fact]
    public void UndoAndRedoKeepTitleAndStateTogetherAlsoWhileTheTextIsInvalid()
    {
        var vm = Rectangle100x200();
        Commit(vm, "h", "300");
        AssertDescribes(vm, Rect(100, 300), Generated(Rect(100, 300)));
        Type(vm, "b", "150"); Type(vm, "b", "ABC");
        AssertDescribes(vm, Rect(150, 300), Generated(Rect(150, 300)));
        Assert.True(vm.Undo());
        // Back before the confirmation: the typed text stays in its field, the shown state is the one of that step.
        Assert.True(vm.ShowsLastValid);
        AssertDescribes(vm, Rect(100, 200), Generated(Rect(100, 200)));
        Assert.True(vm.Redo());
        Assert.True(vm.ShowsLastValid);
        var redone = Assert.IsType<RectangleSectionGeometry>(vm.ShownSection);
        Assert.Equal(Length.FromMillimeters(300).Meters, redone.Height.Meters, 12);
        AssertDescribes(vm, redone, Generated(redone));
    }

    [Fact]
    public void ALanguageOrUnitChangeWhileTheTextIsInvalidDescribesTheShownStateWithTheNewSettingsAndKeepsAStoredName()
    {
        var stored = Rect(100, 200);
        var vm = Editor(stored, stored: "Gespeichert");
        Type(vm, "b", "150"); Type(vm, "b", "ABC");
        vm.ApplyResultPresentation(UnitedStates);
        var shown = Rect(150, 200);
        Assert.Equal(Generated(shown, UnitedStates), vm.DisplayName);
        Assert.Equal(vm.DisplayName, vm.TechnicalName);
        vm.ApplyResultPresentation(Mechanical);
        Assert.Equal(Generated(shown), vm.DisplayName);
        // The stored definition keeps its stored name through every display change.
        Type(vm, "b", "ABC"); Type(vm, "b", "100");
        vm.ApplyResultPresentation(UnitedStates);
        Assert.Equal("Gespeichert", vm.DisplayName);
    }

    [Fact]
    public void ADefinitionThatWasNeverCompletelyValidKeepsTheExistingIncompleteDisplay()
    {
        var vm = new SectionDefinitionViewModel(Mechanical, showLibraryOption: false,
            saveTemplate: _ => Task.FromResult<string?>(null), mode: SectionEditorMode.LibraryEntry);
        vm.StartWithForm(SectionEditorType.Rectangle);
        Assert.False(vm.ShowsLastValid); Assert.Null(vm.ShownSection);
        string incomplete = vm.DisplayName;
        Type(vm, "b", "100");
        Assert.Null(vm.ShownSection);
        Type(vm, "h", "ABC");
        Assert.Null(vm.ShownSection); Assert.False(vm.ShowsLastValid);
        Assert.DoesNotContain("ABC", vm.DisplayName);
        Assert.Null(vm.TechnicalName);
        Assert.False(vm.CanConfirm);
        Assert.Equal(incomplete.Split(' ')[0], vm.DisplayName.Split(' ')[0]);
    }
}
