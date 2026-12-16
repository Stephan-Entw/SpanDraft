using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>Both editor modes validate and confirm several typed dimensions as one set.</summary>
public sealed class SectionDefinitionMultiInputTests : SectionDefinitionRedesignTestSupport
{
    private static Length Mm(double v) => Length.FromMillimeters(v);

    // Applied holds what left the editor: the saved entry of the library or the result handed to the project.
    private static (SectionDefinitionViewModel Vm, List<ISectionDefinition> Applied) Editor(bool library)
    {
        var applied = new List<ISectionDefinition>();
        var vm = library ? new SectionDefinitionViewModel(saveTemplate: entry => { applied.Add(entry.Section); return Task.FromResult<string?>(null); }, mode: SectionEditorMode.LibraryEntry)
            : new SectionDefinitionViewModel();
        if (!library) vm.CloseRequested += result => { if (result is not null) applied.Add(result.Section); };
        vm.SelectForm(SectionEditorType.RectangularHollow);
        foreach (var (key, text) in new[] { ("b", "100"), ("h", "100"), ("t", "40"), ("r", "0") })
        {
            var input = vm.Parameters.Single(p => p.Key == key); input.PendingText = text; Assert.True(input.Commit());
        }
        Assert.True(vm.CanConfirm);
        return (vm, applied);
    }

    private static SectionDefinitionInput Field(SectionDefinitionViewModel vm, string key) => vm.Parameters.Single(p => p.Key == key);

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task SeveralPendingDimensionsAreValidatedTogetherWhateverTheTypingOrder(bool library, bool heightFirst)
    {
        var (vm, applied) = Editor(library);
        var h = Field(vm, "h"); var t = Field(vm, "t");
        // The result stays square, so that the project editor asks for no bending axis.
        if (heightFirst) { h.PendingText = "50"; t.PendingText = "20"; Field(vm, "b").PendingText = "50"; }
        else { Field(vm, "b").PendingText = "50"; t.PendingText = "20"; h.PendingText = "50"; }
        // Neither h = 50 with t = 40 nor the other single changes are valid on their own; the set is.
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        Assert.True(await vm.ConfirmAsync());
        var section = Assert.IsType<RectangularHollowSectionGeometry>(Assert.Single(applied));
        Assert.Equal(Mm(50), section.Height); Assert.Equal(Mm(20), section.WallThickness); Assert.Equal(Mm(50), section.Width);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnInvalidSetConfirmsNothingAndKeepsTheConfirmedValues(bool library)
    {
        var (vm, applied) = Editor(library);
        Field(vm, "h").PendingText = "50"; Field(vm, "t").PendingText = "45"; // wall thickness 45 in a height of 50 is impossible
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.False(await vm.ConfirmAsync());
        Assert.False(vm.CommitInput(Field(vm, "t")));
        Assert.Empty(applied);
        Assert.Equal(Mm(100), Assert.IsType<RectangularHollowSectionGeometry>(vm.Section).Height);
        Assert.Equal(Mm(100).Meters, Field(vm, "h").ConfirmedValue); Assert.Equal(Mm(40).Meters, Field(vm, "t").ConfirmedValue);
        Assert.True(Field(vm, "h").IsPending); Assert.True(Field(vm, "t").IsPending);
        Assert.True(Field(vm, "t").HasError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AConfirmedUnreadableTextIsNotCoveredByAValidSet(bool library)
    {
        var (vm, applied) = Editor(library);
        Field(vm, "b").PendingText = "7x"; Assert.False(Field(vm, "b").Commit());
        Field(vm, "h").PendingText = "50"; Field(vm, "t").PendingText = "20";
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.False(vm.CommitInput(Field(vm, "t")));
        Assert.Empty(applied);
        Assert.Equal(Mm(100).Meters, Field(vm, "h").ConfirmedValue); Assert.Equal(Mm(40).Meters, Field(vm, "t").ConfirmedValue);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EnterOrBlurWithSeveralPendingFieldsConfirmsThemAsOneStep(bool library)
    {
        var (vm, _) = Editor(library);
        Field(vm, "h").PendingText = "50"; Field(vm, "t").PendingText = "20";
        Assert.True(vm.CommitInput(Field(vm, "h")));
        Assert.Equal(Mm(50).Meters, Field(vm, "h").ConfirmedValue); Assert.Equal(Mm(20).Meters, Field(vm, "t").ConfirmedValue);
        Assert.True(vm.Undo());
        Assert.Equal(Mm(100).Meters, Field(vm, "h").ConfirmedValue); Assert.Equal(Mm(40).Meters, Field(vm, "t").ConfirmedValue);
        Assert.False(Field(vm, "h").IsPending); Assert.False(Field(vm, "t").IsPending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoOfOneCommitKeepsTheOtherTypedTextAndNotTheConfirmedOne(bool library)
    {
        var (vm, _) = Editor(library);
        Field(vm, "b").PendingText = "12x";
        Field(vm, "h").PendingText = "120"; Assert.True(Field(vm, "h").Commit());
        Assert.True(vm.Undo());
        Assert.Equal("100", Field(vm, "h").PendingText); Assert.False(Field(vm, "h").IsPending);
        Assert.Equal("12x", Field(vm, "b").PendingText); Assert.True(Field(vm, "b").IsPending);
        Assert.True(vm.Redo());
        Assert.Equal(Mm(120).Meters, Field(vm, "h").ConfirmedValue); Assert.False(Field(vm, "h").IsPending);
        Assert.Equal("12x", Field(vm, "b").PendingText);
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
        vm.Parameters.Single(p => p.Key == "b").PendingText = "7x";
        SetHeight(vm, "120");
        vm.SetGroupTarget(new SectionGroupTarget.Existing(group));
        vm.SetFavorite(true);
        for (int i = 0; i < 3; i++) { Assert.True(vm.Undo()); Assert.Equal("7x", Field(vm, "b").PendingText); }
        Assert.Equal(original, Height(vm));
        for (int i = 0; i < 3; i++) { Assert.True(vm.Redo()); Assert.Equal("7x", Field(vm, "b").PendingText); }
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
        Field(vm, "b").PendingText = "7x";          // typed, never committed: still pending
        Assert.True(Field(vm, "b").IsPending);
        for (int i = 0; i < 3; i++) { Assert.True(vm.Undo()); Assert.Equal("7x", Field(vm, "b").PendingText); Assert.True(Field(vm, "b").IsPending); }
        Assert.Equal(original, Height(vm));
        for (int i = 0; i < 3; i++) { Assert.True(vm.Redo()); Assert.Equal("7x", Field(vm, "b").PendingText); }
        Assert.True(vm.IsFavorite); Assert.Equal(.07, Field(vm, "b").ConfirmedValue!.Value, 9);
    }
}
