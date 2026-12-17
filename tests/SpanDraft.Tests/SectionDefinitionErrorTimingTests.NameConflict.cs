using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// DEV-98 A4: while a value or the name is being typed the message about a taken name may wait for the typing pause; after any
/// finished action it is current, so a blocked save always says why. The validity itself is never delayed.
/// </summary>
public sealed partial class SectionDefinitionErrorTimingTests
{
    private static readonly ResultPresentationOptions Mechanical = new(UnitProfile.MechanicalEngineering, significantDigits: 5);
    private static RectangleSectionGeometry Rect(double bMm, double hMm = 200) => new(Mm(bMm), Mm(hMm));
    private static string Auto(ISectionDefinition section) => SectionDisplay.Name(section, Mechanical);

    /// <summary>The editor as the library hosts it: the name check is attached after construction, then the session begins.</summary>
    private static (SectionDefinitionViewModel Vm, ManualTime Time, HashSet<string> Taken) LibraryEditor(ISectionDefinition section,
        string? chosen = null, string? stored = null, params string[] taken)
    {
        var time = new ManualTime();
        var names = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        var vm = new SectionDefinitionViewModel(Mechanical, showLibraryOption: false,
            initialState: new(section, new SegmentBending.PlanarAxis(SectionAxisDesignation.Y), chosen, stored),
            saveTemplate: _ => Task.FromResult<string?>(null), mode: SectionEditorMode.LibraryEntry)
        { TimeSource = time, NameTaken = names.Contains };
        vm.BeginLibraryEntry(SectionGroupTarget.Shape, false);
        return (vm, time, names);
    }

    private static void Commit(SectionDefinitionViewModel vm, string key, string text)
    { var input = Input(vm, key); input.PendingText = text; Assert.True(input.Commit()); }

    private static void AssertTaken(SectionDefinitionViewModel vm)
    {
        Assert.Equal(Strings.LibraryNameTaken, vm.NameMessage); Assert.True(vm.HasNameMessage);
        Assert.False(vm.ConfirmCommand.CanExecute(null)); Assert.False(vm.CanConfirm);
    }

    private static void AssertFree(SectionDefinitionViewModel vm)
    {
        Assert.Null(vm.NameMessage); Assert.False(vm.HasNameMessage);
        Assert.True(vm.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public void ADuplicateThatOpensWithTheNameOfItsSourceShowsTheConflictFromTheStartAndStaysBlocked()
    {
        var source = Rect(100);
        var (vm, _, _) = LibraryEditor(source, stored: Auto(source), taken: Auto(source));
        AssertTaken(vm);
    }

    [Fact]
    public void ADuplicateWithAChosenNameShowsTheConflictFromTheStart()
    {
        var (vm, _, _) = LibraryEditor(Rect(100), chosen: "Mein Träger", taken: "Mein Träger");
        AssertTaken(vm);
    }

    [Fact]
    public void ResettingToAnAutomaticNameThatAnotherEntryHasShowsTheConflictAtOnce()
    {
        var section = Rect(100);
        var (vm, time, _) = LibraryEditor(section, chosen: "Eigener Name", taken: Auto(section));
        AssertFree(vm);
        vm.ResetName();
        Assert.Equal(Auto(section), vm.DisplayName);
        AssertTaken(vm);
        time.Advance(500);
        AssertTaken(vm);
        // Undoing the reset returns to the free chosen name and removes the message at once.
        Assert.True(vm.Undo());
        AssertFree(vm);
    }

    [Fact]
    public void AConfirmedGeometryChangeThatMakesTheAutomaticNameCollideShowsTheConflictAtOnce()
    {
        var (vm, _, _) = LibraryEditor(Rect(100), taken: Auto(Rect(150)));
        AssertFree(vm);
        Commit(vm, "b", "150");
        Assert.Equal(Auto(Rect(150)), vm.DisplayName);
        AssertTaken(vm);
        Commit(vm, "b", "160");
        AssertFree(vm);
    }

    [Fact]
    public void WhileTypingTheMessageWaitsForThePauseButTheBlockIsImmediateAndAFreeNameClearsItAtOnce()
    {
        var (vm, time, _) = LibraryEditor(Rect(100), taken: Auto(Rect(150)));
        Input(vm, "b").PendingText = "150";
        Assert.Equal(Auto(Rect(150)), vm.DisplayName);
        Assert.False(vm.ConfirmCommand.CanExecute(null)); Assert.Null(vm.NameMessage);
        time.Advance(499); Assert.Null(vm.NameMessage);
        time.Advance(1); Assert.Equal(Strings.LibraryNameTaken, vm.NameMessage);
        // The name is free again: gone at once. A new collision while typing waits for its own pause again.
        Input(vm, "b").PendingText = "151";
        Assert.Null(vm.NameMessage);
        Input(vm, "b").PendingText = "150";
        Assert.Null(vm.NameMessage);
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        time.Advance(500);
        Assert.Equal(Strings.LibraryNameTaken, vm.NameMessage);
    }

    [Fact]
    public void ATakenChosenNameShowsItsMessageAtOnceWhenConfirmedButOnlyAfterThePauseWhileTyped()
    {
        var (vm, time, _) = LibraryEditor(Rect(100), chosen: "Eigener", taken: "Vorhanden");
        vm.BeginNameEdit();
        vm.NameText = "Vorhanden";
        Assert.Null(vm.NameMessage); Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.True(vm.CommitName());                      // the name is confirmed: the conflict is current now
        AssertTaken(vm);
        time.Advance(500);
        AssertTaken(vm);
        Rename(vm, "Frei");
        AssertFree(vm);
    }

    private static void Rename(SectionDefinitionViewModel vm, string name) { vm.BeginNameEdit(); vm.PendingName = name; Assert.True(vm.CommitName()); }

    [Fact]
    public void AFormChangeShowsAConflictOfTheNewAutomaticNameAtOnce()
    {
        var (vm, _, _) = LibraryEditor(Rect(100), taken: Strings.ShapeCircle);
        AssertFree(vm);
        vm.SelectForm(SectionEditorType.Circle);
        Assert.Equal(Strings.ShapeCircle, vm.DisplayName);
        Assert.Equal(Strings.LibraryNameTaken, vm.NameMessage);
        vm.SelectForm(SectionEditorType.Rectangle);
        Assert.Null(vm.NameMessage);
    }

    [Fact]
    public void UndoAndRedoEvaluateTheConflictAgain()
    {
        var (vm, _, _) = LibraryEditor(Rect(100), taken: Auto(Rect(150)));
        Commit(vm, "b", "150");
        AssertTaken(vm);
        Assert.True(vm.Undo()); AssertFree(vm);
        Assert.True(vm.Redo()); AssertTaken(vm);
    }

    [Fact]
    public void AnExternalChangeOfTheLibraryUpdatesAShownConflictInBothDirections()
    {
        var (vm, _, taken) = LibraryEditor(Rect(100), chosen: "Eigener", taken: "Eigener");
        AssertTaken(vm);
        taken.Remove("Eigener");
        vm.RefreshLibraryState();
        AssertFree(vm);
        taken.Add("Eigener");
        vm.RefreshLibraryState();
        AssertTaken(vm);
    }

    [Fact]
    public void ARevealThatWasScheduledBeforeANewStateNeverBringsTheOldConflictBack()
    {
        var (vm, time, _) = LibraryEditor(Rect(100), taken: Auto(Rect(150)));
        Input(vm, "b").PendingText = "150";
        time.Advance(300);
        // The user leaves the typed value before the pause is over: nothing of the old state may appear later.
        Input(vm, "b").PendingText = "100";
        vm.CancelErrorReveal();
        time.Advance(1000);
        Assert.Null(vm.NameMessage);
        AssertFree(vm);
    }

    [Fact]
    public void OpeningWithoutAConflictAndWithoutANameCheckNeverReportsOne()
    {
        var vm = new SectionDefinitionViewModel(Mechanical, showLibraryOption: false,
            initialState: new(Rect(100), new SegmentBending.PlanarAxis(SectionAxisDesignation.Y)),
            saveTemplate: _ => Task.FromResult<string?>(null), mode: SectionEditorMode.LibraryEntry);
        vm.BeginLibraryEntry(SectionGroupTarget.Shape, false);
        Assert.Null(vm.NameMessage); Assert.True(vm.ConfirmCommand.CanExecute(null));
    }
}
