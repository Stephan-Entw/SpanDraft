using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-98 A1: the explicit return to the automatic name generates it afresh from the definition the editor shows, with the
/// current settings, also while the typed text of a value is invalid. It changes the draft only; the library is written by saving.
/// </summary>
public sealed partial class SectionShownDefinitionNameTests
{
    private sealed class Library
    {
        public readonly HashSet<string> Taken = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<SectionLibraryEntry> Saved = [];
    }

    /// <summary>A library entry editor as the library hosts it: the name check is attached, nothing is written until it is confirmed.</summary>
    private static SectionDefinitionViewModel EntryEditor(ISectionDefinition section, Library library, string? chosen = null, string? stored = null)
    {
        var vm = new SectionDefinitionViewModel(Mechanical, showLibraryOption: false,
            initialState: new(section, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y), chosen, stored),
            saveTemplate: entry => { library.Saved.Add(entry); return Task.FromResult<string?>(null); }, mode: SectionEditorMode.LibraryEntry)
        { NameTaken = library.Taken.Contains };
        vm.BeginLibraryEntry(SectionGroupTarget.Shape, false);
        return vm;
    }

    // The name an entry was stored with under other display settings: the very case in which a stored name outlives a setting change.
    private static string StoredUnderOtherSettings(ISectionDefinition section) => Generated(section, UnitedStates);

    [Fact]
    public void AResetWhileATextIsInvalidGeneratesTheNameOfTheShownStateWithTheCurrentSettings()
    {
        var section = Rect(100, 200);
        string stored = StoredUnderOtherSettings(section);
        Assert.NotEqual(Generated(section), stored);
        var vm = EntryEditor(section, new(), stored: stored);
        Type(vm, "b", "ABC");
        Assert.True(vm.ShowsLastValid);
        Assert.Equal(stored, vm.DisplayName);
        vm.ResetName();
        Assert.Equal(Generated(section), vm.DisplayName);
        Assert.False(vm.HasCustomName);
        AssertDescribes(vm, section, Generated(section));
        // The invalid text stays as typed and still blocks confirming.
        Assert.Equal("ABC", Input(vm, "b").PendingText);
        Assert.False(vm.CanConfirm); Assert.False(vm.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public void AResetWhileAValidUnconfirmedChangeIsTypedNamesTheDraftAndAlsoWhenItEqualsTheStoredDefinition()
    {
        var stored = Rect(100, 200);
        var vm = EntryEditor(stored, new(), stored: "Gespeichert");
        Type(vm, "b", "150");
        Assert.Equal(Generated(Rect(150, 200)), vm.DisplayName);
        vm.ResetName();
        Assert.Equal(Generated(Rect(150, 200)), vm.DisplayName);
        // The typed text that returns to the stored definition would keep the stored name; after the reset it is generated afresh.
        var returned = EntryEditor(stored, new(), stored: "Gespeichert");
        Commit(returned, "b", "150");
        Type(returned, "b", "100");
        Assert.Equal("Gespeichert", returned.DisplayName);
        returned.ResetName();
        Assert.Equal(Generated(stored), returned.DisplayName);
        Assert.False(returned.HasCustomName);
    }

    [Fact]
    public void AResetAfterAValidUnconfirmedChangeFollowedByAnInvalidTextNamesTheLastValidState()
    {
        var stored = Rect(100, 200);
        var vm = EntryEditor(stored, new(), stored: "Gespeichert");
        Commit(vm, "b", "150");
        Type(vm, "b", "100"); Type(vm, "b", "ABC");
        Assert.True(vm.ShowsLastValid);
        Assert.Equal("Gespeichert", vm.DisplayName);
        vm.ResetName();
        AssertDescribes(vm, stored, Generated(stored));
        Assert.Equal("ABC", Input(vm, "b").PendingText);
        Assert.False(vm.CanConfirm);
        // The same step with a draft that is not the stored definition names that draft.
        var other = EntryEditor(stored, new(), stored: StoredUnderOtherSettings(stored));
        Type(other, "b", "150"); Type(other, "b", "ABC");
        other.ResetName();
        AssertDescribes(other, Rect(150, 200), Generated(Rect(150, 200)));
    }

    [Theory]
    [InlineData("chosen")]
    [InlineData("stored")]
    public void UndoRestoresTheNameAndItsKindBeforeTheResetAndRedoRepeatsTheReset(string before)
    {
        var section = Rect(100, 200);
        string? chosen = before == "chosen" ? "Eigener Name" : null;
        string? stored = before == "stored" ? StoredUnderOtherSettings(section) : null;
        var vm = EntryEditor(section, new(), chosen, stored);
        Type(vm, "b", "ABC");
        string original = chosen ?? stored ?? Generated(section);
        Assert.Equal(original, vm.DisplayName); Assert.Equal(before == "chosen", vm.HasCustomName);
        vm.ResetName();
        Assert.Equal(Generated(section), vm.DisplayName); Assert.False(vm.HasCustomName);
        Assert.True(vm.Undo());
        Assert.Equal(original, vm.DisplayName); Assert.Equal(before == "chosen", vm.HasCustomName);
        Assert.Equal("ABC", Input(vm, "b").PendingText);
        Assert.True(vm.Redo());
        Assert.Equal(Generated(section), vm.DisplayName); Assert.False(vm.HasCustomName);
        AssertDescribes(vm, section, Generated(section));
    }

    [Fact]
    public async Task AResetChangesTheDraftOnlyAndTheCorrectedGeometrySavesTheGeneratedNameAsAutomatic()
    {
        var section = Rect(100, 200);
        var library = new Library();
        var vm = EntryEditor(section, library, stored: StoredUnderOtherSettings(section));
        Type(vm, "b", "ABC");
        vm.ResetName();
        Assert.Empty(library.Saved);
        Assert.False(await vm.ConfirmAsync());
        Assert.Empty(library.Saved);
        Type(vm, "b", "150");
        Assert.Equal(Generated(Rect(150, 200)), vm.DisplayName);
        Assert.True(await vm.ConfirmAsync());
        var saved = Assert.Single(library.Saved);
        Assert.Equal(Generated(Rect(150, 200)), saved.Name);
        Assert.True(saved.IsAutomaticName);
        Assert.True(ProjectStateEquals(Rect(150, 200), saved.Section));
    }

    [Fact]
    public void AResetToANameThatAnotherEntryHasShowsTheConflictAtOnceAlsoForAnInvalidTextAndTheCorrectionRemovesIt()
    {
        var section = Rect(100, 200);
        var library = new Library();
        library.Taken.Add(Generated(section));
        var vm = EntryEditor(section, library, stored: StoredUnderOtherSettings(section));
        Assert.Null(vm.NameMessage);
        Type(vm, "b", "ABC");
        vm.ResetName();
        Assert.Equal(Strings.LibraryNameTaken, vm.NameMessage);
        Assert.False(vm.CanConfirm);
        // Changing the geometry changes the automatic name: the conflict is gone and confirming is possible again.
        Commit(vm, "b", "150");
        Assert.Equal(Generated(Rect(150, 200)), vm.DisplayName);
        Assert.Null(vm.NameMessage);
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        Assert.Empty(library.Saved);
    }

    private static bool ProjectStateEquals(ISectionDefinition a, ISectionDefinition b) => SpanDraft.Desktop.State.ProjectState.SectionContentEquals(a, b);
}
