using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

// Package 2 acceptance contracts, deliberately independent of the proposed implementation.
public sealed class SectionEditorPackage2ContractTests : SectionDefinitionRedesignTestSupport
{
    private static Length Mm(double value) => Length.FromMillimeters(value);
    private static SectionDefinitionInput Field(SectionDefinitionViewModel vm, string key) =>
        vm.Parameters.Single(p => p.Key == key);

    private static SectionDefinitionViewModel Open(bool management, ISectionDefinition? section = null, string? name = null)
    {
        SectionDefinitionInitialState? initial = section is null ? null : new(section,
            management ? new SegmentBending.PlanarAxis(section.Axes[0].AxisDesignation)
                : new SegmentBending.InstalledGeometry(SectionInstallation.Zero), name);
        return management
            ? new(initialState: initial, mode: SectionEditorMode.LibraryEntry, saveTemplate: _ => Task.FromResult<string?>(null))
            : new(initialState: initial, otherSections: []);
    }

    private static void Set(SectionDefinitionViewModel vm, string key, string text)
    {
        Field(vm, key).PendingText = text;
        Assert.True(Field(vm, key).Commit());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FormChangeKeepsEntryNameButDoesNotCopyDimensionsBetweenForms(bool management)
    {
        using var culture = new UiCultureScope("en-US");
        var vm = Open(management);
        vm.SelectForm(SectionEditorType.ISection);
        Set(vm, "h", "100"); Set(vm, "b", "60");
        vm.BeginNameEdit(); vm.PendingName = "Customer profile"; Assert.True(vm.CommitName());
        vm.SelectForm(SectionEditorType.Rectangle);
        Assert.Equal("Customer profile", vm.DisplayName);
        Assert.True(vm.HasCustomName);
        Assert.All(vm.Parameters, p => { Assert.Null(p.ConfirmedValue); Assert.Equal("", p.PendingText); });
        Set(vm, "h", "40"); Set(vm, "b", "30");
        vm.SelectForm(SectionEditorType.ISection);
        Assert.Equal(Mm(100).Meters, Field(vm, "h").ConfirmedValue);
        Assert.Equal(Mm(60).Meters, Field(vm, "b").ConfirmedValue);
        vm.SelectForm(SectionEditorType.Rectangle);
        Assert.Equal(Mm(40).Meters, Field(vm, "h").ConfirmedValue);
        Assert.Equal(Mm(30).Meters, Field(vm, "b").ConfirmedValue);
        Assert.Equal("Customer profile", vm.DisplayName);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoRedoOfFormSwitchDoesNotLoseTextInTheRestoredForm(bool management)
    {
        using var culture = new UiCultureScope("en-US");
        var vm = Open(management, new RectangleSectionGeometry(Mm(60), Mm(100)), "Profile");
        vm.SelectForm(SectionEditorType.Circle);
        Field(vm, "d").PendingText = "7x";
        Assert.True(vm.Undo());
        Assert.Equal(SectionEditorType.Rectangle, vm.Type);
        Assert.Equal(Mm(100).Meters, Field(vm, "h").ConfirmedValue);
        Assert.True(vm.Redo());
        Assert.Equal(SectionEditorType.Circle, vm.Type);
        // Reacquire the live input: history rebuilds its objects.
        Assert.Equal("7x", Field(vm, "d").PendingText);
        Assert.Null(Field(vm, "d").ConfirmedValue);
        Assert.False(vm.ConfirmCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidCommittedTextSurvivesAFormRoundTrip(bool management)
    {
        using var culture = new UiCultureScope("en-US");
        var vm = Open(management, new RectangleSectionGeometry(Mm(60), Mm(100)));
        Field(vm, "h").PendingText = "7x";
        Assert.False(Field(vm, "h").Commit());
        vm.SelectForm(SectionEditorType.Circle);
        vm.SelectForm(SectionEditorType.Rectangle);
        Assert.Equal("7x", Field(vm, "h").PendingText);
        Assert.False(vm.ConfirmCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task ValidJointChangeCanBeAcceptedAndUndoneAsOneStep(bool management, bool heightFirst)
    {
        using var culture = new UiCultureScope("en-US");
        var vm = Open(management, new RectangularHollowSectionGeometry(Mm(100), Mm(100), Mm(40), Mm(0)));
        if (heightFirst) { Field(vm, "h").PendingText = "50"; Field(vm, "t").PendingText = "20"; }
        else { Field(vm, "t").PendingText = "20"; Field(vm, "h").PendingText = "50"; }
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        Assert.True(await vm.ConfirmAsync());
        var after = Assert.IsType<RectangularHollowSectionGeometry>(vm.Section);
        Assert.Equal(Mm(50), after.Height); Assert.Equal(Mm(20), after.WallThickness);
        Assert.True(vm.Undo());
        var before = Assert.IsType<RectangularHollowSectionGeometry>(vm.Section);
        Assert.Equal(Mm(100), before.Height); Assert.Equal(Mm(40), before.WallThickness);
        Assert.False(vm.CanUndo);
        Assert.True(vm.Redo());
        Assert.Equal(Mm(50), Assert.IsType<RectangularHollowSectionGeometry>(vm.Section).Height);
        Assert.False(vm.CanRedo);
    }

    [Fact]
    public void LoadingATemplateOfAnotherFormIsOneHistoryStep()
    {
        using var culture = new UiCultureScope("en-US");
        var vm = Open(false, new RectangleSectionGeometry(Mm(60), Mm(100)), "Previous");
        vm.LoadTemplate(new CircleSectionGeometry(Mm(80)), "Template");
        Assert.Equal("Template", vm.DisplayName);
        Assert.IsType<CircleSectionGeometry>(vm.Section);
        Assert.True(vm.Undo());
        Assert.Equal("Previous", vm.DisplayName);
        Assert.IsType<RectangleSectionGeometry>(vm.Section);
        Assert.False(vm.CanUndo);
        Assert.True(vm.Redo());
        Assert.Equal("Template", vm.DisplayName);
        Assert.Equal(Mm(80), Assert.IsType<CircleSectionGeometry>(vm.Section).Diameter);
        Assert.False(vm.CanRedo);
    }

    [Fact]
    public void AMetadataUndoPreservesTheInvalidTextInTheLiveField()
    {
        using var culture = new UiCultureScope("en-US");
        var vm = Open(true, new RectangleSectionGeometry(Mm(60), Mm(100)), "Profile");
        Assert.True(vm.SetFavorite(true));
        Field(vm, "b").PendingText = "7x";
        Assert.True(vm.Undo());
        Assert.False(vm.IsFavorite);
        Assert.Equal("7x", Field(vm, "b").PendingText);
        Assert.True(Field(vm, "b").IsPending);
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.True(vm.Redo());
        Assert.True(vm.IsFavorite);
        Assert.Equal("7x", Field(vm, "b").PendingText);
    }

    private static SectionDescription ManualNeighbor() => new(
        new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y,
                SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4))),
        new SegmentBending.PlanarAxis(SectionAxisDesignation.Y));

    [Fact]
    public async Task EditingDimensionsPreservesAnExistingCompatibleExactInstallation()
    {
        using var culture = new UiCultureScope("en-US");
        var section = new RectangleSectionGeometry(Mm(60), Mm(100));
        var installation = SectionInstallation.Zero.AddQuarterTurns(1);
        var vm = new SectionDefinitionViewModel(initialState: new(section, new SegmentBending.InstalledGeometry(installation)),
            otherSections: [ManualNeighbor()]);
        Set(vm, "h", "120");
        SectionDefinitionResult? result = null;
        vm.CloseRequested += r => result = r;
        Assert.True(await vm.ConfirmAsync());
        Assert.Equal(installation, Assert.IsType<SegmentBending.InstalledGeometry>(result!.Bending).Installation);
    }

    [Fact]
    public async Task AChangedAngleCanBeAcceptedWithACompatibleInstallationWithoutEditingAnAngleInTheEditor()
    {
        using var culture = new UiCultureScope("en-US");
        var section = new AngleSectionGeometry(Mm(60), Mm(60), Mm(6), Mm(0));
        var original = SectionInstallation.FromPlanarAxis(section, SectionAxisDesignation.U);
        var other = ManualNeighbor();
        var vm = new SectionDefinitionViewModel(initialState: new(section, new SegmentBending.InstalledGeometry(original)),
            otherSections: [other]);
        Set(vm, "h", "40");
        // The old exact principal-axis installation need not remain compatible after changing the leg ratio.
        var changed = Assert.IsType<AngleSectionGeometry>(vm.DraftSection);
        Assert.False(BendingCompatibility.Evaluate(BeamMechanics.GlobalBending,
            new[] { other, new SectionDescription(changed, new SegmentBending.InstalledGeometry(original)) }).IsValid);
        SectionDefinitionResult? result = null;
        vm.CloseRequested += r => result = r;
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        Assert.True(await vm.ConfirmAsync());
        Assert.NotNull(result);
        Assert.IsType<SegmentBending.InstalledGeometry>(result!.Bending);
        Assert.True(BendingCompatibility.Evaluate(BeamMechanics.GlobalBending,
            new[] { other, new SectionDescription(result.Section, result.Bending) }).IsValid);
    }

}
