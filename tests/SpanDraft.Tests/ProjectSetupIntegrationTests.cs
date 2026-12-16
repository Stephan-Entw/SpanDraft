using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class ProjectSetupIntegrationTests
{
    [Fact]
    public async Task AStandaloneLibraryProtectsTheStartWorkspaceAndHiddenCreationCheckpoint()
    {
        var app = new App(create: false);
        var main = app.Main;
        main.MaterialsCommand.Execute(null);
        var materials = Assert.IsType<MaterialSelectionViewModel>(main.CurrentViewModel);
        Assert.True(materials.IsManagement);
        Assert.False(main.IsSafelyEmpty);
        Assert.False(main.CanOpenProject);
        Assert.False(main.ProfilesCommand.CanExecute(null));
        Assert.DoesNotContain(materials.ProjectFilter, materials.SourceFilters);
        materials.BackCommand.Execute(null);
        Assert.Same(main.StartPage, main.CurrentViewModel);
        Assert.True(await main.NewAsync());
        var setup = main.Setup;
        setup.SetInformation(new ProjectInfo(null, null, "Ref", null));
        main.ProfilesCommand.Execute(null);
        Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel);
        Assert.Equal("Ref", main.CurrentDraft?.Reference);
        Assert.Null(await main.CheckpointRecoveryAsync());
        var slot = app.Storage.OnlySlot(RecoverySlotKind.Setup);
        Assert.Equal("Ref", ProjectSetupRecovery.Decode(app.Storage.Data[slot]).Draft.Reference);
        Assert.False(await main.RequestCloseAsync());
        Assert.True(main.IsLibraryOpen);
        main.CloseLibrary();
        Assert.Same(setup, main.CurrentViewModel);
    }

    [Fact]
    public async Task FailedProjectSaveRetainsBothTheSegmentBufferAndTheNestedTemplate()
    {
        var app = new App();
        var main = app.Main;
        main.EditProject();
        var setup = main.Setup;
        setup.LengthInput.Begin(); setup.LengthInput.Text = "-";
        main.ProfilesCommand.Execute(null);
        main.EditTemplate(null);
        var editor = Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel).Editor!;
        editor.SelectForm(SectionEditorType.Rectangle);
        editor.Parameters[0].PendingText = "31";
        app.Dialogs.DiscardDraft = true;
        app.Dialogs.Leave = LeaveDecision.Save;
        app.Files.FailWritePath = app.Dialogs.SavePath;
        Assert.False(await main.RequestCloseAsync());
        Assert.Contains(Strings.MySections, Assert.Single(app.Dialogs.DraftQuestions));
        Assert.Single(app.Dialogs.Errors);
        Assert.Same(editor, Assert.IsType<SectionLibraryViewModel>(main.CurrentViewModel).Editor);
        Assert.Equal("31", editor.Parameters[0].PendingText);
        Assert.Same(setup, main.Setup);
        Assert.Equal("-", setup.LengthInput.Text);
        Assert.False(main.IsWorkspaceBusy);
        Assert.True(main.Session!.IsDirty);
    }

    [Fact]
    public async Task FreshAuthorSuggestionAndCancelledDialogNeverEnterTheCreationDraft()
    {
        var dialogs = new Dialogs();
        var main = new MainWindowViewModel(dialogs: dialogs, services: TestServices.Create(
            settings: UserSettings.Default with { LastAuthor = "Previous" }));
        Assert.True(await main.NewAsync());
        dialogs.EditInfo = editor =>
        {
            Assert.Equal("Previous", editor.AuthorInput.Text);
            editor.ReferenceInput.Text = "Transient";
            return false;
        };
        Assert.False(await main.EditInformationAsync());
        Assert.False(main.Setup.HasPendingChanges);
        Assert.Null(main.Setup.Draft.Author);
        main.Setup.LengthInput.Begin(); main.Setup.LengthInput.Text = "1000";
        main.Setup.SelectedSection = ProjectTemplates.Section;
        main.Setup.SelectedMaterial = ProjectTemplates.Material;
        Assert.True(await main.Setup.ConfirmAsync());
        Assert.Equal("Previous", main.Settings.LastAuthor);
        Assert.Null(main.Session!.CurrentRevision.State.Info);
    }

    [Fact]
    public async Task OptionalInformationIsTransactionalAndMechanicalEditsPreserveIt()
    {
        var app = new App(create: false);
        Assert.True(await app.Main.NewAsync());
        var setup = app.Main.Setup;
        setup.LengthInput.Begin(); setup.LengthInput.Text = "1000";
        setup.SelectedSection = ProjectTemplates.Section; setup.SelectedMaterial = ProjectTemplates.Material;
        Assert.True(await setup.ConfirmAsync());
        var session = app.Main.Session!;
        Assert.Null(session.CurrentRevision.State.Info);
        var calls = app.Analyses;
        app.Dialogs.EditInfo = input => { input.ReferenceInput.Text = " cancel "; return false; };
        Assert.False(await app.Main.EditInformationAsync()); Assert.Empty(session.UndoHistory);
        app.Dialogs.EditInfo = input => { input.ReferenceInput.Text = " Ref "; return true; };
        Assert.True(await app.Main.EditInformationAsync());
        var expected = new ProjectInfo(null, null, "Ref", null);
        Assert.Equal(expected, session.CurrentRevision.State.Info);
        Assert.Single(session.UndoHistory); Assert.Equal(calls, app.Analyses);
        app.Main.EditProject();
        app.Main.Setup.LengthInput.Begin(); app.Main.Setup.LengthInput.Text = "1500";
        Assert.True(await app.Main.Setup.ConfirmAsync());
        Assert.Equal(expected, session.CurrentRevision.State.Info);
        Assert.True(app.Main.Undo()); Assert.Equal(expected, session.CurrentRevision.State.Info);
        Assert.True(app.Main.Undo()); Assert.Null(session.CurrentRevision.State.Info);
    }

    public static IEnumerable<object[]> CreateFields() => Enumerable.Range(0, 32).Select(i => new object[] { i });

    [Theory]
    [MemberData(nameof(CreateFields))]
    public async Task CreateOnlyRequiresTechnicalValues(int fields)
    {
        var app = new App(create: false); Assert.True(await app.Main.NewAsync()); var setup = app.Main.Setup;
        if ((fields & 1) != 0) { setup.LengthInput.Begin(); setup.LengthInput.Text = "1500"; }
        if ((fields & 2) != 0) setup.SelectedSection = new RectangleSectionGeometry(M(.1), M(.2));
        if ((fields & 4) != 0) setup.SelectedMaterial = ProjectTemplates.Material;
        if ((fields & 8) != 0) setup.CalculationTitleInput.Text = "Calculation";
        if ((fields & 16) != 0) setup.AuthorInput.Text = "Author";
        Assert.Equal((fields & 7) == 7, setup.CanApply); Assert.Equal((fields & 7) == 7, setup.ApplyCommand.CanExecute(null));
        Assert.Equal((fields & 7) == 7, await setup.ConfirmAsync());
        if ((fields & 7) == 7)
        {
            Assert.Equal(M(1.5), app.Main.Editor!.Document.Length);
            Assert.Equal(ProjectInfo.Normalize(new((fields & 8) != 0 ? "Calculation" : null, null, null, (fields & 16) != 0 ? "Author" : null)), app.Main.Session!.CurrentRevision.State.Info);
        }
        else { Assert.Null(app.Main.Editor); Assert.Null(app.Main.Session); Assert.Equal(0, app.Analyses); }
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public async Task LastRequiredValueRefreshesTheCreateCommand(int last)
    {
        var app = new App(create: false); Assert.True(await app.Main.NewAsync()); var setup = app.Main.Setup;
        void SetField(int field)
        {
            if (field == 0) { setup.LengthInput.Begin(); setup.LengthInput.Text = "1500"; }
            else if (field == 1) setup.SelectedSection = ProjectTemplates.Section;
            else if (field == 2) setup.SelectedMaterial = ProjectTemplates.Material;
            else setup.CalculationTitleInput.Text = "Calculation";
        }
        foreach (int field in Enumerable.Range(0, 4).Where(i => i != last)) SetField(field);
        Assert.Equal(last == 3, setup.CanApply); bool enabled = false;
        setup.ApplyCommand.CanExecuteChanged += (_, _) => enabled = setup.ApplyCommand.CanExecute(null);
        SetField(last); Assert.True(enabled); Assert.True(setup.CanApply);
    }

    [Fact]
    public async Task CompleteCreateDraftIsBlockedOnSubpagesAndWhileLibrariesAreBusy()
    {
        var files = new Files(); var main = new MainWindowViewModel(files: files, services: TestServices.Create(materialStore: new(files, "materials")));
        Assert.True(await main.NewAsync()); CompleteSetup(main); var setup = main.Setup;
        Assert.True(setup.CanApply);
        setup.ShowMaterials(); Assert.False(setup.CanApply); setup.Escape(); Assert.True(setup.CanApply);
        setup.ShowSections(); Assert.False(setup.CanApply); setup.Escape(); Assert.True(setup.CanApply);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // A running library operation (here a held write) makes the workspace busy; loading is no workspace state any more.
        files.BeforeWrite = (_, _, _) => release.Task;
        var loading = main.SaveMaterialAsync(MaterialTestEntries.Entry("Busy"));
        try
        {
            Assert.True(setup.IsBusy); Assert.False(setup.CanApply); Assert.False(setup.ApplyCommand.CanExecute(null));
            Assert.False(await setup.ConfirmAsync()); Assert.Null(main.Session);
        }
        finally { release.TrySetResult(); await loading; }
        Assert.True(setup.CanApply); Assert.True(await setup.ConfirmAsync()); Assert.NotNull(main.Session);
    }

    [Fact]
    public async Task EveryBusyDependentSetupCommandLearnsWhenALibraryOperationStartsAndFinishes()
    {
        var files = new Files(); var main = new MainWindowViewModel(files: files, services: TestServices.Create(materialStore: new(files, "materials")));
        Assert.True(await main.NewAsync()); var setup = main.Setup;
        setup.AddSegmentCommand.Execute(null); Assert.Equal(2, setup.Cards.Count);
        var commands = new List<(string Name, System.Windows.Input.ICommand Command)>
        {
            ("Cancel", setup.CancelCommand), ("ChangeMaterial", setup.ChangeMaterialCommand),
            ("ChangeSection", setup.ChangeSectionCommand), ("AddSegment", setup.AddSegmentCommand),
        };
        foreach (var card in setup.Cards)
            commands.AddRange(new (string, System.Windows.Input.ICommand)[]
            {
                ("card.ChangeSection", card.ChangeSectionCommand), ("card.ChangeMaterial", card.ChangeMaterialCommand),
                ("card.InsertBefore", card.InsertBeforeCommand), ("card.InsertAfter", card.InsertAfterCommand),
                ("card.Duplicate", card.DuplicateCommand), ("card.Remove", card.RemoveCommand),
            });
        var raised = commands.ToDictionary(c => c, _ => 0);
        foreach (var entry in commands) entry.Command.CanExecuteChanged += (_, _) => raised[entry]++;
        Assert.All(commands, c => Assert.True(c.Command.CanExecute(null), c.Name));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.BeforeWrite = (_, _, _) => release.Task;
        var loading = main.SaveMaterialAsync(MaterialTestEntries.Entry("Busy"));
        try
        {
            Assert.True(setup.IsBusy);
            // A view binds to a command by reading CanExecute once and then only follows the event.
            Assert.All(commands, c => { Assert.False(c.Command.CanExecute(null), c.Name); Assert.True(raised[c] > 0, c.Name + " was not told about the busy phase"); });
            foreach (var entry in commands) raised[entry] = 0;
        }
        finally { release.TrySetResult(); await loading; }
        Assert.False(setup.IsBusy);
        Assert.All(commands, c => { Assert.True(c.Command.CanExecute(null), c.Name); Assert.True(raised[c] > 0, c.Name + " was not told that the library operation finished"); });
    }

    [Fact]
    public async Task EmptySelectionsStayEmptyOnCancelAndOnlyConfirmedSectionIsTransferred()
    {
        var app = new App(create: false); Assert.True(await app.Main.NewAsync()); var setup = app.Main.Setup;
        Assert.Null(setup.SelectedLength); Assert.Empty(setup.LengthInput.Text); Assert.False(setup.HasLengthError);
        Assert.Null(setup.SelectedSection); Assert.Null(setup.SelectedMaterial); Assert.False(setup.HasSection);
        Assert.Equal(Strings.SectionSelection, setup.SectionName); Assert.Empty(setup.AxisSummary);
        Assert.Empty(setup.Area); Assert.Empty(setup.Inertia); Assert.Empty(setup.Modulus);
        Assert.Equal(Strings.SelectMaterialRequired, setup.MaterialName); Assert.Empty(setup.MaterialSummary);
        setup.ShowSections(); Assert.True(setup.Definition!.IsChoosingForm); Assert.False(setup.CanApply);
        setup.Definition.SelectForm(SectionEditorType.Rectangle);
        foreach (var input in setup.Definition.Parameters) { input.PendingText = "100"; Assert.True(input.Commit()); }
        Assert.Null(setup.SelectedSection); setup.Escape(); Assert.Null(setup.SelectedSection);
        setup.ShowMaterials(); setup.Escape(); Assert.Null(setup.SelectedMaterial);
        setup.ShowSections(); Assert.True(setup.Definition!.IsChoosingForm);
        setup.Definition.SelectForm(SectionEditorType.Rectangle);
        foreach (var input in setup.Definition.Parameters) { input.PendingText = "100"; Assert.True(input.Commit()); }
        Assert.True(await setup.Definition.ConfirmAsync()); Assert.True(setup.HasSection);
        Assert.IsType<RectangleSectionGeometry>(setup.SelectedSection); Assert.NotEmpty(setup.AxisSummary);
        Assert.False(setup.CanApply); Assert.Null(app.Main.Session);
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public async Task EmptyLengthRemainsAbsentAcrossRefreshUnitChangesAndCancel(string culture)
    {
        using var scope = new UiCultureScope(culture);
        var app = new App(create: false); Assert.True(await app.Main.NewAsync()); var setup = app.Main.Setup;
        foreach (var profile in new[] { UnitProfile.UnitedStates, UnitProfile.StructuralEngineering, UnitProfile.Default })
        {
            Assert.True(app.Main.SetResultPresentation(profile, 3));
            setup.LengthInput.Refresh(); Assert.Empty(setup.LengthInput.Text); Assert.Empty(setup.LengthInput.DisplayText);
            Assert.Null(setup.SelectedLength); Assert.False(setup.LengthInput.TryGetLength(out _));
            Assert.False(setup.HasLengthError); Assert.False(setup.CanApply);
        }
        setup.LengthInput.Begin(); Assert.False(setup.LengthInput.TryGetLength(out _));
        setup.LengthInput.Text = "-"; Assert.False(setup.HasLengthError);
        Assert.False(setup.LengthInput.Confirm()); Assert.True(setup.HasLengthError);
        setup.LengthInput.Cancel(); Assert.Empty(setup.LengthInput.Text); Assert.Null(setup.SelectedLength);
        Assert.False(setup.HasLengthError);
    }

    [Theory]
    [InlineData("de-DE", "1234,5")] [InlineData("en-US", "1234.5")]
    public async Task EmptyLengthAndConfirmedInputOnlyChangeTheDraft(string culture, string text)
    {
        using var scope = new UiCultureScope(culture);
        var app = new App(create: false); Assert.True(await app.Main.NewAsync()); var setup = app.Main.Setup; CompleteProjectInfo(setup);
        Assert.Null(setup.SelectedLength); Assert.Empty(setup.LengthInput.Text);
        Assert.False(setup.HasLengthError); Assert.False(setup.CanApply);
        setup.SelectedSection = ProjectTemplates.Section; setup.SelectedMaterial = ProjectTemplates.Material;
        Assert.True(setup.CanCancel);
        setup.LengthInput.Begin(); setup.LengthInput.Text = text;
        Assert.True(setup.CanApply); Assert.True(setup.LengthInput.Confirm());
        Assert.Equal(1234.5, setup.SelectedLength!.Value.Millimeters); Assert.Null(app.Main.Session); Assert.Equal(0, app.Analyses);
        Assert.True(await setup.ConfirmAsync()); Assert.Equal(setup.SelectedLength, app.Main.Editor!.Document.Length);
        Assert.Null(app.Main.Session!.FilePath); Assert.True(app.Main.Session.IsDirty);
        Assert.Equal(0, app.Dialogs.SaveQuestions);
    }

    [Theory]
    [InlineData("-")] [InlineData("0")] [InlineData("-1")]
    [InlineData("NaN")] [InlineData("Infinity")] [InlineData("1e400")]
    public async Task RejectedLengthSurvivesBlurAndPreventsCreation(string text)
    {
        var app = new App(create: false); Assert.True(await app.Main.NewAsync()); var setup = app.Main.Setup; CompleteProjectInfo(setup);
        setup.SelectedSection = ProjectTemplates.Section; setup.SelectedMaterial = ProjectTemplates.Material;
        setup.LengthInput.Begin(); setup.LengthInput.Text = text;
        Assert.False(setup.HasLengthError); Assert.False(setup.CanApply);
        setup.LengthInput.LoseFocus();
        Assert.Equal(text, setup.LengthInput.Text); Assert.True(setup.LengthInput.IsEditing);
        Assert.True(setup.HasLengthError); Assert.False(setup.CanApply);
        Assert.False(await setup.ConfirmAsync()); Assert.Null(app.Main.Session);
        setup.LengthInput.Cancel(); Assert.False(setup.HasLengthError); Assert.False(setup.CanApply);
        Assert.Null(setup.SelectedLength); Assert.Empty(setup.LengthInput.Text);
    }

    [Theory]
    [InlineData("")] [InlineData(" ")] [InlineData("\t")]
    public async Task MissingCreateLengthStaysNeutralAfterBlurAndConfirmation(string text)
    {
        var app = new App(create: false); Assert.True(await app.Main.NewAsync()); var setup = app.Main.Setup; CompleteProjectInfo(setup);
        setup.SelectedSection = ProjectTemplates.Section; setup.SelectedMaterial = ProjectTemplates.Material;
        setup.LengthInput.Begin(); setup.LengthInput.Text = text; setup.LengthInput.LoseFocus();
        Assert.False(setup.HasLengthError); Assert.False(setup.LengthInput.HasError); Assert.Null(setup.LengthError);
        Assert.Null(setup.SelectedLength); Assert.Empty(setup.LengthInput.Text); Assert.False(setup.LengthInput.IsEditing);
        Assert.False(setup.CanApply); Assert.False(await setup.ConfirmAsync()); Assert.False(setup.HasLengthError);
        Assert.Null(app.Main.Session); Assert.Equal(0, app.Analyses);
        setup.LengthInput.Begin(); Assert.False(setup.LengthInput.Confirm()); Assert.False(setup.HasLengthError);
        Assert.True(setup.LengthInput.IsEditing); setup.LengthInput.LoseFocus();
        Assert.True(app.Main.SetResultPresentation(UnitProfile.UnitedStates, 3));
        Assert.Empty(setup.LengthInput.Text); Assert.Null(setup.SelectedLength);
    }

    [Theory]
    [InlineData("")] [InlineData("0")] [InlineData("-")]
    public async Task ExistingLengthOnlyShowsErrorsAfterValidationAndKeepsTheDocument(string text)
    {
        var app = new App(); var document = app.Main.Editor!.Document;
        app.Main.EditProject(); var setup = app.Main.Setup;
        setup.LengthInput.Begin(); setup.LengthInput.Text = text;
        Assert.False(setup.HasLengthError); Assert.False(setup.CanApply);
        Assert.False(await setup.ConfirmAsync()); Assert.True(setup.HasLengthError);
        Assert.Same(document, app.Main.Editor.Document); Assert.Equal(document.Length, setup.SelectedLength);
        setup.LengthInput.Cancel(); Assert.False(setup.HasLengthError); Assert.True(setup.CanApply);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public async Task ExistingEntitiesBlockShorteningWithoutMovingOrDeletingAnything(int entity)
    {
        var app = new App(); var d = app.Main.Editor!.Document;
        d = entity switch
        {
            0 => d.WithSupports([new(Guid.NewGuid(), M(.8), SupportType.Fixed, "A")]),
            1 => d.WithLoads([new EditorPointForce(Guid.NewGuid(), M(.8), Force.FromNewtons(-10), "F1")]),
            2 => d.WithLoads([new EditorPointMoment(Guid.NewGuid(), M(.8), Moment.FromNewtonMeters(10), "M1")]),
            _ => d.WithDistributedLoads([new(Guid.NewGuid(), M(.2), M(.8), ForcePerLength.FromNewtonsPerMeter(-10), "q1")])
        };
        Assert.True(app.Main.Session!.Commit(new(d, new())));
        var revision = app.Main.Session.CurrentRevision; var analysis = app.Main.Editor.Presentation;
        app.Main.EditProject(); var setup = app.Main.Setup;
        setup.LengthInput.Begin(); setup.LengthInput.Text = "799";
        Assert.False(setup.HasLengthError); Assert.False(setup.CanApply); setup.LengthInput.LoseFocus();
        Assert.True(setup.HasLengthError); Assert.Contains(entity == 0 ? Strings.LengthExcludesSupports : Strings.LengthExcludesEntities, setup.LengthError!);
        Assert.False(await setup.ConfirmAsync()); Assert.Same(revision, app.Main.Session.CurrentRevision); Assert.Same(analysis, app.Main.Editor.Presentation);
        setup.LengthInput.Text = "800"; Assert.True(await setup.ConfirmAsync());
        Assert.Equal(M(.8), app.Main.Editor.Document.Length);
        Assert.Equal(d.NamedEntities, app.Main.Editor.Document.NamedEntities);
        Assert.True(app.Main.Undo()); Assert.Same(revision, app.Main.Session.CurrentRevision);
    }

    [Theory]
    [InlineData("de-DE", 0)] [InlineData("en-US", 0)]
    [InlineData("de-DE", 1)] [InlineData("en-US", 1)]
    [InlineData("de-DE", 2)] [InlineData("en-US", 2)]
    public async Task UnchangedLengthKeepsExactSiAndUnitChangesProtectPendingText(string culture, int profile)
    {
        using var scope = new UiCultureScope(culture);
        var app = new App(); var options = profile switch { 0 => UnitProfile.Default, 1 => UnitProfile.StructuralEngineering, _ => UnitProfile.UnitedStates };
        Assert.True(app.Main.SetResultPresentation(options, 3));
        app.Main.Session!.Commit(app.Main.Session.CurrentRevision.State with { Document = app.Main.Editor!.Document with { Length = M(1.2345678901234567) } });
        var revision = app.Main.Session.CurrentRevision; app.Main.EditProject();
        Assert.True(await app.Main.Setup.ConfirmAsync()); Assert.Same(revision, app.Main.Session.CurrentRevision);
        app.Main.EditProject(); var input = app.Main.Setup.LengthInput; input.Begin(); input.Text = "unfinished";
        var other = options.WithUnit(QuantityKind.BeamLength, options[QuantityKind.BeamLength].Id == UnitCatalog.Inch.Id ? UnitCatalog.Millimeter : UnitCatalog.Inch);
        Assert.False(app.Main.SetResultPresentation(other, 3)); Assert.Equal("unfinished", input.Text);
        Assert.True(app.Main.SetResultPresentation(options, 5)); Assert.Equal("unfinished", input.Text);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public async Task EveryParametricFormLoadsItsValuesAxisAndExplicitName(int kind)
    {
        var section = SectionTestShapes.Shape(kind, r: .5); var axis = section.Axes[^1].AxisDesignation;
        var initial = new SectionDefinitionInitialState(section, new SegmentBending.PlanarAxis(axis), "HEB 200");
        var vm = new SectionDefinitionViewModel(initialState: initial);
        Assert.False(vm.IsChoosingForm); Assert.True(vm.CanConfirm); Assert.Equal(axis, vm.ResultAxis);
        Assert.Equal((SectionEditorType)kind, vm.Type); Assert.Equal("HEB 200", vm.DisplayName);
        Assert.All(vm.Parameters, p => Assert.False(p.IsPending));
        SectionDefinitionResult? result = null; vm.CloseRequested += r => result = r;
        Assert.True(await vm.ConfirmAsync()); Assert.NotNull(result); Assert.False(result.IsAutomaticName);
        var expected = State().Document.WithSection(section, axis, "HEB 200");
        var bendingAxis = Assert.IsType<SegmentBending.PlanarAxis>(result.Bending).Axis;
        var actual = expected.WithSection(result.Section, bendingAxis, result.DisplayName);
        Assert.True(ProjectState.DocumentContentEquals(expected, actual));
    }

    [Theory]
    [InlineData(SectionAxisDesignation.Y)] [InlineData(SectionAxisDesignation.Z)]
    [InlineData(SectionAxisDesignation.U)] [InlineData(SectionAxisDesignation.V)]
    public async Task ManualSingleAxisAndBothAxisPairsAreInitializedExactly(SectionAxisDesignation axis)
    {
        foreach (bool pair in new[] { false, true })
        {
            var first = axis is SectionAxisDesignation.Y or SectionAxisDesignation.Z ? SectionAxisDesignation.Y : SectionAxisDesignation.U;
            var second = first == SectionAxisDesignation.Y ? SectionAxisDesignation.Z : SectionAxisDesignation.V;
            ManualSectionAxis A(SectionAxisDesignation value) => new(value, SecondMomentOfArea.FromMetersToTheFourth(1.2345678901234567e-6), SectionModulus.FromCubicMeters(2.345678901234567e-5));
            var section = new ManualSectionDefinition(Area.FromSquareMeters(.0012345678901234567), A(pair ? first : axis), pair ? A(second) : null);
            var vm = new SectionDefinitionViewModel(initialState: new(section, new SegmentBending.PlanarAxis(axis)));
            Assert.Equal(SectionEditorType.Manual, vm.Type); Assert.Equal(axis, vm.ResultAxis); Assert.True(vm.CanConfirm);
            SectionDefinitionResult? result = null; vm.CloseRequested += r => result = r;
            Assert.True(await vm.ConfirmAsync()); Assert.True(result!.IsAutomaticName);
            Assert.Equal(section.Area, result.Section.Area); Assert.Equal(section.Axes, result.Section.Axes);
        }
    }

    [Fact]
    public async Task SectionApplyAndDiscardAreDraftOnlyAndOneUndoRestoresAllProperties()
    {
        var app = new App(); var revision = app.Main.Session!.CurrentRevision; int analyses = app.Analyses;
        app.Main.EditProject(); var setup = app.Main.Setup; setup.ShowSections(); var vm = setup.Definition!;
        vm.BeginNameEdit(); vm.PendingName = "HEB 200"; vm.CommitName(); Assert.True(await vm.ConfirmAsync());
        Assert.Equal("HEB 200", setup.SectionDisplayName); Assert.Same(revision, app.Main.Session.CurrentRevision);
        setup.ShowSections(); vm = setup.Definition!; vm.BeginNameEdit(); vm.PendingName = "Discarded"; vm.CommitName(); setup.Escape();
        Assert.Equal("HEB 200", setup.SectionDisplayName);
        setup.LengthInput.Begin(); setup.LengthInput.Text = "1500"; setup.LengthInput.Confirm();
        setup.SelectedMaterial = ProjectTemplates.Material;
        setup.SelectedSection = new RectangleSectionGeometry(M(.1), M(.2));
        var turned = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(Math.PI / 2)); setup.Bending = turned;
        Assert.True(await setup.ConfirmAsync()); Assert.Single(app.Main.Session.UndoHistory);
        Assert.Equal(analyses + 1, app.Analyses); Assert.Equal(M(1.5), app.Main.Editor!.Document.Length);
        Assert.Equal("HEB 200", app.Main.Editor.Document.SectionDisplayName); Assert.Equal(turned, app.Main.Editor.Document.Segments[0].Bending);
        Assert.True(app.Main.Undo()); Assert.Same(revision, app.Main.Session.CurrentRevision);
        Assert.True(app.Main.Redo()); Assert.Equal("HEB 200 · 90 °", app.Main.Editor.Overview.Section);
    }

    [Fact]
    public async Task NameOnlyChangesArePersistedAndUndoableWithoutAnalysis()
    {
        var app = new App(); Assert.True(await app.Main.SaveAsync()); var revision = app.Main.Session!.CurrentRevision;
        var presentation = app.Main.Editor!.Presentation; int analyses = app.Analyses;
        app.Main.EditProject(); app.Main.Setup.ShowSections(); var vm = app.Main.Setup.Definition!;
        vm.BeginNameEdit(); vm.PendingName = "HEB 200"; vm.CommitName(); Assert.True(await vm.ConfirmAsync());
        Assert.True(await app.Main.Setup.ConfirmAsync()); Assert.True(app.Main.Session.IsDirty); Assert.Equal(analyses, app.Analyses);
        Assert.Same(presentation, app.Main.Editor.Presentation); Assert.Equal("HEB 200 · 0 °", app.Main.Editor.Overview.Section);
        Assert.True(app.Main.Undo()); Assert.Same(revision, app.Main.Session.CurrentRevision); Assert.False(app.Main.Session.IsDirty);
        Assert.True(app.Main.Redo()); Assert.Equal(analyses, app.Analyses); Assert.True(await app.Main.SaveAsync());
        var reopened = new App(create: false); reopened.Files.Data[app.Main.Session.FilePath!] = app.Files.Data[app.Main.Session.FilePath!];
        reopened.Dialogs.OpenPath = app.Main.Session.FilePath; Assert.True(await reopened.Main.OpenAsync());
        Assert.Equal("HEB 200", reopened.Main.Editor!.Document.SectionDisplayName);
        reopened.Main.EditProject(); reopened.Main.Setup.ShowSections(); Assert.Equal("HEB 200", reopened.Main.Setup.Definition!.DisplayName);
        reopened.Main.Setup.Definition.ResetName(); Assert.True(await reopened.Main.Setup.Definition.ConfirmAsync());
        Assert.Null(reopened.Main.Setup.SectionDisplayName); Assert.True(await reopened.Main.Setup.ConfirmAsync());
        Assert.Null(reopened.Main.Editor.Document.SectionDisplayName); Assert.Equal(1, reopened.Analyses);
    }

    [Fact]
    public async Task NewDraftKeepsExistingSessionRecoveryAndEditorBuffersUntilConfirmation()
    {
        var app = new App(); app.ChangeLength(); app.Delay.ReleaseAll(); await app.Recovery.DrainAsync();
        var session = app.Main.Session!; var editor = app.Main.Editor!; var revision = session.CurrentRevision;
        var recovery = app.RecoveryBytes; var analysis = editor.Presentation;
        editor.DimensionLength.Begin(); editor.DimensionLength.Text = "2500";
        Assert.True(await app.Main.NewAsync()); Assert.Equal(0, app.Dialogs.LeaveQuestions);
        Assert.Same(session, app.Main.Session); Assert.True(app.Main.Setup.CanCancel);
        editor.DimensionLength.LoseFocus(); Assert.Equal("2500", editor.DimensionLength.Text); Assert.Same(revision, session.CurrentRevision);
        Assert.Equal(recovery, app.RecoveryBytes); app.Main.Setup.CancelCommand.Execute(null);
        Assert.Same(editor, app.Main.Editor); Assert.Same(analysis, editor.Presentation); Assert.Same(revision, session.CurrentRevision);
        Assert.True(await app.Main.NewAsync()); CompleteSetup(app.Main);
        Assert.False(await app.Main.Setup.ConfirmAsync()); Assert.Same(session, app.Main.Session);
        app.Dialogs.Leave = LeaveDecision.Discard; Assert.True(await app.Main.Setup.ConfirmAsync());
        Assert.NotSame(session, app.Main.Session); Assert.Null(app.Main.Session!.FilePath); Assert.True(app.Main.Session.IsDirty);
    }

    [Fact]
    public async Task SectionWorkspaceBlocksGlobalActionsButKeepsLibrarySavingFunctional()
    {
        var files = new Files(); var main = new MainWindowViewModel(files: files, services: TestServices.Create(sectionStore: new(files, "sections"))); main.NewCommand.Execute(null);
        await main.Services.InitializeAsync(); CompleteSetup(main); Assert.True(await main.Setup.ConfirmAsync()); main.EditProject(); main.Setup.ShowSections();
        Assert.True(main.IsSectionWorkspace); Assert.False(main.NewCommand.CanExecute(null)); Assert.False(main.SaveCommand.CanExecute(null));
        Assert.False(main.OpenCommand.CanExecute(null)); Assert.False(main.UndoCommand.CanExecute(null));
        Assert.False(await main.SaveAsync()); Assert.False(await main.NewAsync()); Assert.False(await main.OpenAsync());
        Assert.True(await main.Setup.Definition!.SaveLibraryAsync()); Assert.Single(main.UserSections.All);
        main.Setup.Escape(); Assert.False(main.IsSectionWorkspace); Assert.False(main.SaveCommand.CanExecute(null));
        main.Setup.CancelCommand.Execute(null); Assert.True(main.SaveCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task TheEntryNameIsSharedByItsFormsAndOnlyTheActiveDraftIsPersisted(bool fromLibrary)
    {
        var files = new Files();
        var ih = new ISectionGeometry(M(.2), M(.1), M(.005), M(.01), M(0));
        files.Data["sections"] = SectionLibraryCodec.Serialize(new([new("HEB 200", ih)]));
        var main = new MainWindowViewModel(files: files, services: TestServices.Create(sectionStore: new(files, "sections"))); main.NewCommand.Execute(null);
        await main.Services.InitializeAsync(); main.Setup.SelectedSection = ih;
        var installation = SectionInstallation.FromRadians(Math.PI / 2); main.Setup.Bending = new SegmentBending.InstalledGeometry(installation);
        CompleteSetup(main); Assert.True(await main.Setup.ConfirmAsync());
        main.EditProject(); main.Setup.ShowSections(); var vm = main.Setup.Definition!;
        if (fromLibrary) vm.LoadPreset(main.UserSections.All.Single());
        else { vm.BeginNameEdit(); vm.PendingName = "HEB 200"; Assert.True(vm.CommitName()); }
        var ihInputs = vm.Parameters.ToArray();
        vm.SelectForm(SectionEditorType.Circle); Assert.True(vm.HasCustomName); Assert.Equal("HEB 200", vm.DisplayName);
        var diameter = Assert.Single(vm.Parameters); diameter.PendingText = "80"; Assert.True(diameter.Commit());
        vm.BeginNameEdit(); vm.PendingName = "Welle 80"; Assert.True(vm.CommitName());
        for (int pass = 0; pass < 3; pass++)
        {
            vm.SelectForm(SectionEditorType.ISection); Assert.Equal("Welle 80", vm.DisplayName);
            Assert.Equal(ihInputs, vm.Parameters); Assert.Equal(installation, vm.PreviewInstallation);
            vm.SelectForm(SectionEditorType.Circle); Assert.Equal("Welle 80", vm.DisplayName); Assert.Same(diameter, Assert.Single(vm.Parameters));
        }
        vm.ResetName(); Assert.False(vm.HasCustomName);
        vm.SelectForm(SectionEditorType.ISection); Assert.False(vm.HasCustomName); Assert.NotEqual("Welle 80", vm.DisplayName);
        vm.SelectForm(SectionEditorType.Circle); vm.BeginNameEdit(); vm.PendingName = "Welle 80"; Assert.True(vm.CommitName());
        Assert.True(await vm.ConfirmAsync()); Assert.True(await main.Setup.ConfirmAsync());
        Assert.IsType<CircleSectionGeometry>(main.Editor!.Document.Section);
        // Another form gets its standard orientation.
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.Zero), main.Editor.Document.Segments[0].Bending); Assert.Equal("Welle 80", main.Editor.Document.SectionDisplayName);
        main.EditProject(); main.Setup.ShowSections(); vm = main.Setup.Definition!;
        Assert.Equal("Welle 80", vm.DisplayName);
        vm.SelectForm(SectionEditorType.ISection); Assert.True(vm.HasCustomName); Assert.Equal("Welle 80", vm.DisplayName);
        vm.CancelCommand.Execute(null); Assert.Equal("Welle 80", main.Setup.SectionDisplayName);
        main.Setup.CancelCommand.Execute(null); Assert.False(await main.Setup.ConfirmAsync());
    }

    [Theory]
    [InlineData(null)] [InlineData("HEB 200")]
    public async Task OptionalV2NameAndRecoveryRoundTripPreserveTheCompleteDocument(string? name)
    {
        var state = State() with { Document = State().Document with { SectionDisplayName = name } };
        var bytes = ProjectFileCodec.Serialize(state); var wire = JsonNode.Parse(bytes)!;
        Assert.Equal(name is not null, wire["document"]!.AsObject().ContainsKey("sectionDisplayName"));
        Assert.True(Regular(state).ContentEquals(ProjectFileCodec.Deserialize(bytes)));
        var d = state.Document;
        foreach (var copy in new[] { d.WithSupports(d.Supports), d.WithLoads(d.Loads), d.WithDistributedLoads(d.DistributedLoads), d.WithSection(d.Section, d.BendingAxis), d.WithBendingAxis(d.BendingAxis), d with { Length = M(2) } })
            Assert.Equal(name, copy.SectionDisplayName);
        var recovery = new ProjectRecovery(new TestRecoveryStorage(), RecoverySlot.Project(RecoveryId.New()));
        await recovery.FlushAsync(state, null); Assert.True(Regular(state).ContentEquals((await recovery.ReadAsync())!.State));
        foreach (string invalid in new[] { "", " ", " HEB 200 " })
        {
            wire["document"]!["sectionDisplayName"] = invalid;
            Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Encoding.UTF8.GetBytes(wire.ToJsonString())));
        }
        wire["document"]!["sectionDisplayName"] = null;
        Assert.Null(ProjectFileCodec.Deserialize(Encoding.UTF8.GetBytes(wire.ToJsonString())).Document.SectionDisplayName);
    }
    [Fact]
    public async Task SetupCommitsInfoAndBeamTogetherAndInfoOnlyDoesNotAnalyze()
    {
        var app = new App(); Assert.True(await app.Main.SaveAsync());
        var session = app.Main.Session!; var before = session.CurrentRevision.State; int calls = app.Analyses;
        Assert.Equal("Beam01.spandraft", app.Main.ProjectFileName);
        Assert.Equal("Test calculation", before.Info!.CalculationTitle);
        app.Main.EditProject(); var setup = app.Main.Setup;
        Assert.Equal(before.Info!.CalculationTitle, setup.CalculationTitleInput.Text);
        setup.CalculationTitleInput.Text = " Beam 2 "; setup.AuthorInput.Text = " New author ";
        setup.ProjectTitleInput.Text = " Project A "; setup.ReferenceInput.Text = " Drawing 2 ";
        setup.LengthInput.Begin(); setup.LengthInput.Text = "2000";
        Assert.Same(before, session.CurrentRevision.State);
        Assert.True(await setup.ConfirmAsync()); Assert.Single(session.UndoHistory); Assert.Equal(calls + 1, app.Analyses);
        var after = session.CurrentRevision.State;
        Assert.Equal(new ProjectInfo("Beam 2", "Project A", "Drawing 2", "New author"), after.Info);
        Assert.Equal(M(2), after.Document.Length);
        Assert.True(app.Main.Undo()); Assert.Same(before, session.CurrentRevision.State); Assert.False(session.IsDirty);
        Assert.True(app.Main.Redo()); Assert.Same(after, session.CurrentRevision.State);
        calls = app.Analyses; app.Main.EditProject(); setup = app.Main.Setup;
        setup.ReferenceInput.Text = "Drawing 3"; Assert.True(await setup.ConfirmAsync());
        Assert.Equal(calls, app.Analyses); Assert.Equal(2, session.UndoHistory.Count);
        app.Delay.ReleaseAll(); await WaitFor(app.Recovery.DrainAsync());
        Assert.Equal(session.CurrentRevision.State.Info, app.ProjectSnapshot()!.State.Info);
        Assert.True(app.Main.Undo()); Assert.True(app.Main.Redo()); Assert.Equal(calls, app.Analyses);
    }

    [Fact]
    public async Task ExistingTitleCanBeClearedAndCancelPreservesTheRevision()
    {
        var app = new App(); var revision = app.Main.Session!.CurrentRevision;
        app.Main.EditProject(); var setup = app.Main.Setup;
        var input = setup.CalculationTitleInput;
        input.Begin(); input.Text = " "; Assert.True(setup.CanApply);
        Assert.True(input.Confirm()); Assert.False(input.HasError);
        Assert.Same(revision, app.Main.Session.CurrentRevision);
        setup.CancelCommand.Execute(null); Assert.Same(revision, app.Main.Session.CurrentRevision);
        app.Main.EditProject(); app.Main.Setup.SetInformation(null);
        Assert.True(await app.Main.Setup.ConfirmAsync()); Assert.Null(app.Main.Session.CurrentRevision.State.Info);
        Assert.True(app.Main.Undo()); Assert.Same(revision, app.Main.Session.CurrentRevision);
    }

    [Fact]
    public async Task LegacyCanBeOpenedEditedAndSavedWithOptionalInfo()
    {
        var app = new App(create: false); var path = TestPath("legacy.spandraft");
        var json = AsHistorical(JsonNode.Parse(ProjectFileCodec.Serialize(State()))!, 2);
        app.Files.Data[path] = Encoding.UTF8.GetBytes(json.ToJsonString());
        Assert.True(await app.Main.OpenAsync(path)); Assert.False(app.Main.Session!.IsDirty);
        Assert.Null(app.Main.Session.CurrentRevision.State.Info); app.Main.EditProject();
        var setup = app.Main.Setup;
        Assert.Empty(setup.CalculationTitleInput.Text); Assert.Empty(setup.AuthorInput.Text);
        setup.LengthInput.Begin(); setup.LengthInput.Text = "2000";
        Assert.True(await setup.ConfirmAsync()); Assert.Null(app.Main.Session.CurrentRevision.State.Info);
        Assert.True(await app.Main.SaveAsync()); Assert.False(app.Main.Session.IsDirty);
        Assert.Equal(ProjectFileCodec.Version, JsonNode.Parse(app.Files.Data[path])!["formatVersion"]!.GetValue<int>());
        app.Main.EditProject(); setup = app.Main.Setup;
        setup.ReferenceInput.Text = "Drawing"; Assert.True(setup.CanApply);
        Assert.True(await setup.ConfirmAsync()); Assert.Equal("Drawing", app.Main.Session.CurrentRevision.State.Info!.Reference);
        Assert.True(app.Main.Undo()); app.Main.EditProject(); setup = app.Main.Setup;
        Assert.Null(app.Main.Session.CurrentRevision.State.Info);
        setup.ReferenceInput.Text = " "; Assert.True(await setup.ConfirmAsync()); Assert.False(app.Main.Session.IsDirty);
        app.Main.EditProject(); setup = app.Main.Setup;
        setup.CalculationTitleInput.Text = "Beam";
        Assert.True(await setup.ConfirmAsync()); Assert.Equal(new ProjectInfo("Beam", null, null, null), app.Main.Session.CurrentRevision.State.Info);
        Assert.True(app.Main.Undo()); Assert.Null(app.Main.Session.CurrentRevision.State.Info);
        Assert.False(app.Main.Session.IsDirty);
    }

    [Fact]
    public async Task SuccessfulCreationRemembersOnlyTheFinalAuthorAndPrefillsTheNextFreshDraft()
    {
        var files = new Files(); var store = new LocalSettingsStore(files, "settings");
        var dialogs = new Dialogs { Leave = LeaveDecision.Discard };
        var main = new MainWindowViewModel(files: files, dialogs: dialogs, services: TestServices.Create(settingsStore: store));
        Assert.True(await main.NewAsync()); Assert.Empty(main.CreateInformationEditor().AuthorInput.Text);
        CompleteSetup(main); main.Setup.AuthorInput.Text = " First author ";
        Assert.Null(main.Settings.LastAuthor); Assert.True(await main.Setup.ConfirmAsync());
        Assert.Equal("First author", main.Session!.CurrentRevision.State.Info!.Author);
        Assert.Equal("First author", main.Settings.LastAuthor);
        Assert.Equal("First author", (await store.LoadAsync()).LastAuthor);
        Assert.True(await main.NewAsync()); Assert.Equal("First author", main.CreateInformationEditor().AuthorInput.Text);
        CompleteSetup(main); main.Setup.AuthorInput.Text = " Second author ";
        Assert.True(await main.Setup.ConfirmAsync());
        Assert.Equal("Second author", main.Settings.LastAuthor);
        Assert.Equal("Second author", (await store.LoadAsync()).LastAuthor);
        Assert.True(await main.NewAsync()); Assert.Equal("Second author", main.CreateInformationEditor().AuthorInput.Text);
    }

    [Theory]
    [InlineData("de-DE", "")] [InlineData("en-US", "")]
    [InlineData("de-DE", " \t ")] [InlineData("en-US", " \t ")]
    public async Task SuccessfulCreationWithoutAuthorClearsLastAuthorAndRetainsTheWindowsFallback(string culture, string author)
    {
        using var scope = new ResultCultureScope(culture, culture);
        var files = new Files(); var store = new LocalSettingsStore(files, "settings");
        var main = new MainWindowViewModel(files: files,
            dialogs: new Dialogs { Leave = LeaveDecision.Discard },
            userNameProvider: () => "windows.user", services: TestServices.Create(settingsStore: store, settings: UserSettings.Default with { LastAuthor = "Previous author" }));
        Assert.True(await main.NewAsync()); Assert.Equal("Previous author", main.CreateInformationEditor().AuthorInput.Text);
        CompleteSetup(main); main.Setup.AuthorInput.Text = author;
        Assert.True(main.Setup.CanApply); Assert.True(await main.Setup.ConfirmAsync());
        Assert.Null(main.Session!.CurrentRevision.State.Info!.Author);
        Assert.Null(main.Settings.LastAuthor); Assert.Null((await store.LoadAsync()).LastAuthor);
        Assert.True(await main.NewAsync()); Assert.Equal("windows.user", main.CreateInformationEditor().AuthorInput.Text);
    }

    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public async Task ClearingAuthorIsAnUndoableMetadataEditAndCancelDoesNotApplyIt(string culture)
    {
        using var scope = new ResultCultureScope(culture, culture);
        var app = new App(); var session = app.Main.Session!;
        var original = session.CurrentRevision.State;
        Assert.True(await app.Main.SaveAsync()); int analyses = app.Analyses;
        app.Main.EditProject(); app.Main.Setup.AuthorInput.Text = " ";
        Assert.True(app.Main.Setup.CanApply); Assert.True(await app.Main.CancelSetupAsync());
        Assert.Same(original, session.CurrentRevision.State); Assert.False(session.IsDirty);
        app.Main.EditProject(); app.Main.Setup.AuthorInput.Text = " \t ";
        Assert.True(await app.Main.Setup.ConfirmAsync()); Assert.True(session.IsDirty);
        Assert.Equal(new ProjectInfo(original.Info!.CalculationTitle, original.Info.ProjectTitle, original.Info.Reference, null),
            session.CurrentRevision.State.Info);
        Assert.Equal(analyses, app.Analyses);
        Assert.True(app.Main.Undo()); Assert.Same(original, session.CurrentRevision.State); Assert.False(session.IsDirty);
        Assert.True(app.Main.Redo()); Assert.Null(session.CurrentRevision.State.Info!.Author);
        Assert.Equal(analyses, app.Analyses);
        Assert.Equal(original.Info.Author, app.Main.Settings.LastAuthor);
        Assert.True(await app.Main.SaveAsync());
        Assert.True(session.CurrentRevision.State.ContentEquals(ProjectFileCodec.Deserialize(app.Files.Data[session.FilePath!])));
    }

    [Fact]
    public async Task AuthorInputConfirmationInvalidCreationAndCancelDoNotRememberTheAuthor()
    {
        var files = new Files();
        var main = new MainWindowViewModel(files: files, services: TestServices.Create(settingsStore: new(files, "settings"), settings: UserSettings.Default with { LastAuthor = "Previous author" }));
        Assert.True(await main.NewAsync());
        var setup = main.Setup; setup.AuthorInput.Begin(); setup.AuthorInput.Text = " Changed author ";
        Assert.Equal("Previous author", main.Settings.LastAuthor);
        Assert.True(setup.AuthorInput.Confirm()); Assert.Equal("Changed author", setup.Draft.Author);
        setup.AuthorInput.Begin(); setup.AuthorInput.Text = "Another author"; setup.AuthorInput.LoseFocus();
        Assert.Equal("Previous author", main.Settings.LastAuthor);
        Assert.False(await setup.ConfirmAsync()); Assert.Equal("Previous author", main.Settings.LastAuthor);
        Assert.True(await main.CancelSetupAsync()); Assert.Equal("Previous author", main.Settings.LastAuthor);
        Assert.Empty(files.Writes); Assert.True(await main.NewAsync()); Assert.Equal("Previous author", main.CreateInformationEditor().AuthorInput.Text);
    }

    [Theory]
    [InlineData(false, false)] [InlineData(true, false)]
    [InlineData(false, true)] [InlineData(true, true)]
    public async Task LastAuthorPersistenceFailureKeepsTheCreatedSessionAndItsNormalRecovery(bool unauthorized, bool withoutAuthor)
    {
        var files = new Files(); var dialogs = new Dialogs(); var delay = new Delay(); var storage = new TestRecoveryStorage();
        var recovery = new WorkspaceRecoveryContext(storage, delay.Wait, () => Now);
        var store = new LocalSettingsStore(files, "settings", () =>
        {
            if (unauthorized) throw new UnauthorizedAccessException("Injected");
        });
        var main = new MainWindowViewModel(files: files, dialogs: dialogs,
            recovery: recovery, services: TestServices.Create(settingsStore: store, settings: UserSettings.Default with { LastAuthor = "Previous author" }));
        Assert.True(await main.NewAsync()); CompleteSetup(main);
        delay.ReleaseAll(); await WaitFor(recovery.DrainAsync());
        Assert.NotNull(await recovery.ReadSetupAsync());
        if (!unauthorized) files.FailWritePath = "settings";
        main.Setup.AuthorInput.Text = withoutAuthor ? " " : " New author ";
        Assert.True(await main.Setup.ConfirmAsync());
        var session = main.Session!;
        Assert.Equal(MainViewMode.Editor, main.Mode); Assert.True(session.IsDirty);
        string? expected = withoutAuthor ? null : "New author";
        Assert.Equal(expected, session.CurrentRevision.State.Info!.Author);
        Assert.Equal(expected, main.Settings.LastAuthor); Assert.Empty(dialogs.Errors);
        Assert.Empty(storage.Slots(RecoverySlotKind.Setup)); Assert.False(files.Data.ContainsKey("settings"));
        delay.ReleaseAll(); await WaitFor(recovery.DrainAsync());
        Assert.True(session.CurrentRevision.State.ContentEquals((await recovery.ReadAsync())!.State));
        Assert.True(await main.NewAsync()); Assert.Equal(expected ?? "", main.CreateInformationEditor().AuthorInput.Text);
    }

    [Fact]
    public async Task ForeignProjectsEditHistoryAndSaveNeverChangeTheLocalLastAuthor()
    {
        var files = new Files(); var dialogs = new Dialogs();
        var store = new LocalSettingsStore(files, "settings");
        var main = new MainWindowViewModel(files: files, projectIdentities: Identities, dialogs: dialogs, services: TestServices.Create(settingsStore: store, settings: UserSettings.Default with { LastAuthor = "Local author" }));
        var path = TestPath("foreign.spandraft");
        files.Data[path] = ProjectFileCodec.Serialize(State() with { Info = new("Foreign beam", null, null, "Foreign author") });
        Assert.True(await main.OpenAsync(path)); Assert.Equal("Local author", main.Settings.LastAuthor);
        main.EditProject(); main.Setup.AuthorInput.Text = "Edited author";
        Assert.True(await main.Setup.ConfirmAsync()); Assert.Equal("Local author", main.Settings.LastAuthor);
        Assert.True(main.Undo()); Assert.True(main.Redo());
        Assert.True(await main.SaveAsync()); Assert.True(await main.SaveAsync(saveAs: true));
        Assert.Equal("Local author", main.Settings.LastAuthor); Assert.False(files.Data.ContainsKey("settings"));
        Assert.True(await main.NewAsync()); Assert.Equal("Local author", main.CreateInformationEditor().AuthorInput.Text);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task NormalProjectRecoveryNeitherLearnsNorInjectsTheLocalAuthor(bool hasInfo)
    {
        var files = new Files();
        var info = hasInfo ? new ProjectInfo("Recovered beam", null, null, "Recovered author") : null;
        var state = State() with { Info = info };
        var main = new MainWindowViewModel(files: files, projectIdentities: Identities, dialogs: new Dialogs(),
            recovery: new(new TestRecoveryStorage()), services: TestServices.Create(settingsStore: new(files, "settings"), settings: UserSettings.Default with { LastAuthor = "Local author" }));
        main.RestoreProject(new(state, null, Now), RecoverySlot.Project(RecoveryId.New()), null);
        Assert.Equal(info, main.Session!.CurrentRevision.State.Info);
        Assert.Equal("Local author", main.Settings.LastAuthor);
        Assert.False(files.Data.ContainsKey("settings"));
        Assert.True(await main.NewAsync()); Assert.Equal("Local author", main.CreateInformationEditor().AuthorInput.Text);
    }

    [Fact]
    public async Task WindowsUserNameIsAnEditableSuggestionUntilSuccessfulCreation()
    {
        var files = new Files(); var store = new LocalSettingsStore(files, "settings");
        string windowsUserName = " windows.user ";
        var main = new MainWindowViewModel(files: files,
            dialogs: new Dialogs { Leave = LeaveDecision.Discard }, userNameProvider: () => windowsUserName, services: TestServices.Create(settingsStore: store));
        Assert.True(await main.NewAsync());
        Assert.Equal("windows.user", main.CreateInformationEditor().AuthorInput.Text);
        Assert.Null(main.Setup.Draft.Author);
        Assert.Null(main.Settings.LastAuthor); Assert.Empty(files.Writes);
        Assert.False(await main.Setup.ConfirmAsync()); Assert.Null(main.Settings.LastAuthor);
        Assert.True(await main.CancelSetupAsync()); Assert.Null(main.Settings.LastAuthor); Assert.Empty(files.Writes);
        Assert.True(await main.NewAsync());
        main.Setup.SetInformation(main.CreateInformationEditor().Value);
        CompleteSetup(main); Assert.True(await main.Setup.ConfirmAsync());
        Assert.Equal("windows.user", main.Session!.CurrentRevision.State.Info!.Author);
        Assert.Equal("windows.user", main.Settings.LastAuthor);
        Assert.Equal("windows.user", (await store.LoadAsync()).LastAuthor);
        windowsUserName = "another.login";
        Assert.True(await main.NewAsync()); Assert.Equal("windows.user", main.CreateInformationEditor().AuthorInput.Text);
        CompleteSetup(main); main.Setup.AuthorInput.Text = " Changed author ";
        Assert.True(await main.Setup.ConfirmAsync());
        Assert.Equal("Changed author", main.Session!.CurrentRevision.State.Info!.Author);
        Assert.Equal("Changed author", main.Settings.LastAuthor);
        Assert.Equal("Changed author", (await store.LoadAsync()).LastAuthor);
    }

    [Fact]
    public async Task LastAuthorHasPriorityWithoutReadingTheWindowsUserName()
    {
        int lookups = 0;
        var main = new MainWindowViewModel(userNameProvider: () => { lookups++; return "windows.user"; }, services: TestServices.Create(settings: UserSettings.Default with { LastAuthor = "Local author" }));
        Assert.True(await main.NewAsync());
        Assert.Equal("Local author", main.CreateInformationEditor().AuthorInput.Text); Assert.Equal(0, lookups);
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("  ")]
    public async Task UnavailableWindowsUserNameLeavesTheAuthorEmpty(string? userName)
    {
        var main = new MainWindowViewModel(userNameProvider: () => userName);
        Assert.True(await main.NewAsync()); Assert.Empty(main.CreateInformationEditor().AuthorInput.Text);
        Assert.Null(main.Setup.Draft.Author); Assert.Null(main.Settings.LastAuthor);
    }

    [Theory]
    [InlineData("lookup")] [InlineData("security")] [InlineData("access")] [InlineData("win32")]
    public async Task WindowsUserNameLookupFailureDoesNotPreventNewProjects(string failure)
    {
        var dialogs = new Dialogs();
        var main = new MainWindowViewModel(dialogs: dialogs, userNameProvider: () => throw (failure switch
        {
            "lookup" => new InvalidOperationException("Injected"),
            "security" => new System.Security.SecurityException("Injected"),
            "access" => new UnauthorizedAccessException("Injected"),
            _ => (Exception)new System.ComponentModel.Win32Exception()
        }));
        Assert.True(await main.NewAsync()); Assert.Empty(main.CreateInformationEditor().AuthorInput.Text);
        Assert.Null(main.Settings.LastAuthor); Assert.Empty(dialogs.Errors);
    }

    [Theory]
    [InlineData(false, false)] [InlineData(false, true)]
    [InlineData(true, false)] [InlineData(true, true)]
    public async Task WindowsUserNameNeverEntersExistingOrRecoveredProjectInfo(bool recover, bool hasInfo)
    {
        var files = new Files(); var dialogs = new Dialogs();
        var info = hasInfo ? new ProjectInfo("Existing beam", null, null, "Original author") : null;
        var state = State() with { Info = info };
        var path = TestPath("existing.spandraft");
        files.Data[path] = ProjectFileCodec.Serialize(state);
        if (recover) files.Data.TryRemove(path, out _);
        var main = new MainWindowViewModel(files: files, projectIdentities: Identities, dialogs: dialogs, recovery: new(new TestRecoveryStorage()),
            userNameProvider: () => "windows.user");
        if (recover) main.RestoreProject(new(state, path, Now), RecoverySlot.Project(RecoveryId.New()), null);
        else Assert.True(await main.OpenAsync(path));
        Assert.Equal(info, main.Session!.CurrentRevision.State.Info);
        main.EditProject(); Assert.Equal(info?.Author ?? "", main.Setup.AuthorInput.Text);
        Assert.True(await main.CancelSetupAsync()); Assert.True(await main.SaveAsync());
        Assert.Null(main.Settings.LastAuthor);
        Assert.True(await main.NewAsync()); Assert.Equal("windows.user", main.CreateInformationEditor().AuthorInput.Text);
    }

}
