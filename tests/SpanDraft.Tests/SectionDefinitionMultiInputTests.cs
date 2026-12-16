using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>The library editor validates and confirms several typed dimensions as one set; the project editor keeps its one-by-one contract.</summary>
public sealed class SectionDefinitionMultiInputTests : SectionDefinitionRedesignTestSupport
{
    private static Length Mm(double v) => Length.FromMillimeters(v);

    private static (SectionDefinitionViewModel Vm, List<SectionLibraryEntry> Saved) LibraryEditor()
    {
        var saved = new List<SectionLibraryEntry>();
        var vm = new SectionDefinitionViewModel(saveTemplate: entry => { saved.Add(entry); return Task.FromResult<string?>(null); }, mode: SectionEditorMode.LibraryEntry);
        vm.SelectForm(SectionEditorType.RectangularHollow);
        foreach (var (key, text) in new[] { ("b", "100"), ("h", "100"), ("t", "40"), ("r", "0") })
        {
            var input = vm.Parameters.Single(p => p.Key == key); input.PendingText = text; Assert.True(input.Commit());
        }
        Assert.True(vm.CanConfirm);
        return (vm, saved);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SeveralPendingDimensionsAreValidatedTogetherWhateverTheTypingOrder(bool heightFirst)
    {
        var (vm, saved) = LibraryEditor();
        var h = vm.Parameters.Single(p => p.Key == "h"); var t = vm.Parameters.Single(p => p.Key == "t");
        if (heightFirst) { h.PendingText = "50"; t.PendingText = "20"; } else { t.PendingText = "20"; h.PendingText = "50"; }
        // Neither h = 50 with t = 40 nor the other single change is valid on its own; the set is.
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        Assert.True(await vm.ConfirmAsync());
        var section = Assert.IsType<RectangularHollowSectionGeometry>(Assert.Single(saved).Section);
        Assert.Equal(Mm(50), section.Height); Assert.Equal(Mm(20), section.WallThickness); Assert.Equal(Mm(100), section.Width);
    }

    [Fact]
    public void AnInvalidSetConfirmsNothingAndKeepsTheConfirmedValues()
    {
        var (vm, saved) = LibraryEditor();
        var h = vm.Parameters.Single(p => p.Key == "h"); var t = vm.Parameters.Single(p => p.Key == "t");
        h.PendingText = "50"; t.PendingText = "40"; // wall thickness 40 in a height of 50 is impossible
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.False(vm.ConfirmAsync().GetAwaiter().GetResult());
        Assert.Empty(saved);
        Assert.Equal(Mm(100), Assert.IsType<RectangularHollowSectionGeometry>(vm.Section).Height);
    }

    [Fact]
    public void AJointChangeIsOneUndoStep()
    {
        var (vm, _) = LibraryEditor();
        var h = vm.Parameters.Single(p => p.Key == "h"); var t = vm.Parameters.Single(p => p.Key == "t");
        h.PendingText = "50"; t.PendingText = "20";
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        vm.ConfirmCommand.Execute(null);
        // ConfirmAsync leaves through the template; the dimensions were committed together.
        Assert.Equal(Mm(50), ((RectangularHollowSectionGeometry)vm.Section!).Height);
        Assert.True(vm.CanUndo);
        vm.Undo();
        var restored = (RectangularHollowSectionGeometry)vm.Section!;
        Assert.Equal(Mm(100), restored.Height); Assert.Equal(Mm(40), restored.WallThickness);
    }

    [Fact]
    public void TheProjectEditorKeepsItsOneAtATimeContract()
    {
        var vm = new SectionDefinitionViewModel();
        vm.SelectForm(SectionEditorType.RectangularHollow);
        foreach (var (key, text) in new[] { ("b", "100"), ("h", "100"), ("t", "40"), ("r", "0") })
        {
            var input = vm.Parameters.Single(p => p.Key == key); input.PendingText = text; Assert.True(input.Commit());
        }
        vm.Parameters.Single(p => p.Key == "h").PendingText = "50";
        vm.Parameters.Single(p => p.Key == "t").PendingText = "20";
        Assert.False(vm.ConfirmCommand.CanExecute(null)); // two pending inputs are not accepted together here
    }

    [Fact]
    public void TheEditorModeIsExplicitAndMustMatchThePresenceOfASavePath()
    {
        Assert.Equal(SectionEditorMode.ProjectDefinition, new SectionDefinitionViewModel().Mode);
        Assert.False(new SectionDefinitionViewModel().IsManagement);
        Assert.Throws<ArgumentException>(() => new SectionDefinitionViewModel(saveTemplate: _ => Task.FromResult<string?>(null)));
        Assert.Throws<ArgumentException>(() => new SectionDefinitionViewModel(mode: SectionEditorMode.LibraryEntry));
        var library = new SectionDefinitionViewModel(saveTemplate: _ => Task.FromResult<string?>(null), mode: SectionEditorMode.LibraryEntry);
        Assert.True(library.IsManagement);
    }

    [Fact]
    public async Task ALibraryEntryOfAnAngleSectionSavesWithoutAxisSelectionOrInstallation()
    {
        var saved = new List<SectionLibraryEntry>();
        var vm = new SectionDefinitionViewModel(saveTemplate: entry => { saved.Add(entry); return Task.FromResult<string?>(null); },
            mode: SectionEditorMode.LibraryEntry);
        vm.SelectForm(SectionEditorType.Angle);
        foreach (var (key, text) in new[] { ("b", "60"), ("h", "40"), ("t", "6"), ("r", "0") })
        {
            var input = vm.Parameters.Single(p => p.Key == key); input.PendingText = text; Assert.True(input.Commit());
        }
        Assert.False(vm.RequiresAxisSelection);
        Assert.True(await vm.ConfirmAsync());
        Assert.Single(saved);
    }

    private static (SectionDefinitionViewModel Vm, SectionLibraryGroup Group) EditorOfExistingEntry()
    {
        var section = new RectangleSectionGeometry(Length.FromMillimeters(70), Length.FromMillimeters(100));
        var group = new SectionLibraryGroup("Frästeile");
        var vm = new SectionDefinitionViewModel(
            initialState: new(section, new SegmentBending.PlanarAxis(section.Axes[0].AxisDesignation), "Original"),
            saveTemplate: _ => Task.FromResult<string?>(null), mode: SectionEditorMode.LibraryEntry);
        vm.BeginLibraryEntry(SectionGroupTarget.Shape, false);
        return (vm, group);
    }

    private static void SetHeight(SectionDefinitionViewModel vm, string text, bool commit = true)
    {
        var h = vm.Parameters.Single(p => p.Key == "h"); h.PendingText = text;
        if (commit) Assert.True(h.Commit());
    }

    private static double Height(SectionDefinitionViewModel vm) => vm.Parameters.Single(p => p.Key == "h").ConfirmedValue!.Value;

    [Fact]
    public void DimensionGroupAndFavoriteShareOneHistoryThatUndoesAndRedoesInOrder()
    {
        var (vm, group) = EditorOfExistingEntry();
        double original = Height(vm);
        SetHeight(vm, "120");
        Assert.True(vm.SetGroupTarget(new SectionGroupTarget.Existing(group)));
        Assert.True(vm.SetFavorite(true));
        Assert.True(vm.HasPendingChanges);

        Assert.True(vm.Undo()); Assert.False(vm.IsFavorite); Assert.IsType<SectionGroupTarget.Existing>(vm.GroupTarget);
        Assert.True(vm.Undo()); Assert.IsType<SectionGroupTarget.ByShape>(vm.GroupTarget); Assert.Equal(.12, Height(vm), 9);
        Assert.True(vm.Undo()); Assert.Equal(original, Height(vm));
        Assert.False(vm.HasPendingChanges);

        Assert.True(vm.Redo()); Assert.Equal(.12, Height(vm), 9); Assert.IsType<SectionGroupTarget.ByShape>(vm.GroupTarget);
        Assert.True(vm.Redo()); Assert.Same(group, Assert.IsType<SectionGroupTarget.Existing>(vm.GroupTarget).Group);
        Assert.True(vm.Redo()); Assert.True(vm.IsFavorite);
        Assert.False(vm.CanRedo);
    }

    [Fact]
    public void UnreadableTypedTextSurvivesChangesUndoAndRedoAndIsNeverApplied()
    {
        var (vm, group) = EditorOfExistingEntry();
        double original = Height(vm);
        var t = vm.Parameters.Single(p => p.Key == "b"); t.PendingText = "7x";
        SetHeight(vm, "120");
        vm.SetGroupTarget(new SectionGroupTarget.Existing(group));
        vm.SetFavorite(true);
        for (int i = 0; i < 3; i++) { Assert.True(vm.Undo()); Assert.Equal("7x", t.PendingText); }
        Assert.Equal(original, Height(vm));
        for (int i = 0; i < 3; i++) { Assert.True(vm.Redo()); Assert.Equal("7x", t.PendingText); }
        Assert.True(vm.IsFavorite); Assert.Equal(.12, Height(vm), 9);
        Assert.True(vm.HasPendingChanges);
    }

    [Fact]
    public void ReturningEveryPartOfTheDraftToTheOriginalIsNoUnsavedChange()
    {
        var (vm, group) = EditorOfExistingEntry();
        double original = Height(vm);
        SetHeight(vm, "120"); vm.SetFavorite(true); vm.SetGroupTarget(new SectionGroupTarget.Existing(group));
        Assert.True(vm.HasPendingChanges);
        SetHeight(vm, "100"); vm.SetFavorite(false); vm.SetGroupTarget(SectionGroupTarget.Shape);
        Assert.Equal(original, Height(vm));
        Assert.False(vm.HasPendingChanges);
    }

    [Fact]
    public void AProjectDefinitionEditorHasNoLibraryMetadataHistory()
    {
        var vm = new SectionDefinitionViewModel();
        Assert.False(vm.SetFavorite(true));
        Assert.False(vm.SetGroupTarget(new SectionGroupTarget.Existing(new SectionLibraryGroup("G"))));
        Assert.False(vm.IsFavorite);
    }

    [Fact]
    public void TextTypedAfterTheChangesStaysPendingThroughUndoAndRedoWithoutBeingCommitted()
    {
        var (vm, group) = EditorOfExistingEntry();
        double original = Height(vm);
        SetHeight(vm, "120");
        vm.SetGroupTarget(new SectionGroupTarget.Existing(group));
        vm.SetFavorite(true);
        var b = vm.Parameters.Single(p => p.Key == "b");
        b.PendingText = "7x";                       // typed, never committed: still pending
        Assert.True(b.IsPending);
        for (int i = 0; i < 3; i++) { Assert.True(vm.Undo()); Assert.Equal("7x", b.PendingText); Assert.True(b.IsPending); }
        Assert.Equal(original, Height(vm));
        for (int i = 0; i < 3; i++) { Assert.True(vm.Redo()); Assert.Equal("7x", b.PendingText); }
        Assert.True(vm.IsFavorite); Assert.Equal(.07, b.ConfirmedValue!.Value, 9);
    }
}
