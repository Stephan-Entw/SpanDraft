using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

public sealed class DesktopNamingAndPresentationTests
{
    private static Length Mm(double value) => Length.FromMillimeters(value);

    private sealed class Session
    {
        public int Calls { get; private set; }
        public BeamModel? LastBeam { get; private set; }
        public MainWindowViewModel Main { get; }
        public EditorViewModel Editor => Main.Editor!;
        public Session()
        {
            Main = new(beam => { Calls++; LastBeam = beam; return BeamAnalysis.Analyze(beam, allowInstalledGeometry: true); });
            Main.NewCommand.Execute(null);
            ProjectTestSupport.CompleteSetup(Main); Main.Setup.ApplyCommand.Execute(null);
        }
        public void NewDraft(AutoNameKind kind, double mm = 300)
        {
            if (kind == AutoNameKind.Support)
            {
                Editor.ToggleSupportTool(SupportType.Fixed);
                Editor.HoverPlacement(Mm(mm));
                Assert.True(Editor.PlaceSupport());
            }
            else
            {
                Editor.ToggleLoadTool(kind == AutoNameKind.Force ? PointLoadKind.Force : PointLoadKind.Moment);
                Editor.HoverLoadPlacement(Mm(mm));
                Assert.True(Editor.PlaceLoad());
            }
        }
        public string NameText
        {
            get => Editor.SupportDraft?.NameText ?? Editor.LoadDraft!.NameText;
            set { if (Editor.SupportDraft is { } support) support.NameText = value; else Editor.LoadDraft!.NameText = value; }
        }
        public AutoNameCandidate Candidate => (Editor.SupportDraft?.AutoCandidate ?? Editor.LoadDraft?.AutoCandidate)!.Value;
        public bool Confirm() => Editor.SupportDraft is not null ? Editor.ConfirmSupport() : Editor.ConfirmLoad();
        public Guid Create(AutoNameKind kind, double mm = 300, string? name = null)
        {
            NewDraft(kind, mm);
            if (name is not null) NameText = name;
            Assert.True(Confirm());
            return kind == AutoNameKind.Support ? Editor.Document.Supports[^1].Id : Editor.Document.Loads[^1].Id;
        }
        public void Edit(AutoNameKind kind, Guid id) => Assert.True(kind == AutoNameKind.Support ? Editor.EditSupport(id) : Editor.EditLoad(id));
        public string Name(Guid id) => Editor.Document.NamedEntities.Single(e => e.Id == id).Name;
        public void Delete(AutoNameKind kind, Guid id)
        {
            Edit(kind, id);
            if (kind == AutoNameKind.Support) Editor.DeleteSupport(); else Editor.DeleteLoad();
        }
    }

    [Theory]
    [InlineData(1, "A")]
    [InlineData(2, "B")]
    [InlineData(3, "C")]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(28, "AB")]
    [InlineData(52, "AZ")]
    [InlineData(53, "BA")]
    [InlineData(702, "ZZ")]
    [InlineData(703, "AAA")]
    public void SupportOrdinalsUseTheStableAlphabeticSequence(long ordinal, string name) =>
        Assert.Equal(name, EntityNaming.Format(AutoNameKind.Support, ordinal));

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void SuccessfulCreatesAssignThreeConsecutiveNamesAndAdvanceOnlyTheirCounter(AutoNameKind kind)
    {
        var s = new Session();
        for (int i = 1; i <= 3; i++)
        {
            var id = s.Create(kind, i * 100);
            Assert.Equal(EntityNaming.Format(kind, i), s.Name(id));
        }
        Assert.Equal(4, s.Editor.Document.NamingState.Next(kind));
        foreach (var other in Enum.GetValues<AutoNameKind>().Where(k => k != kind))
            Assert.Equal(1, s.Editor.Document.NamingState.Next(other));
        Assert.Equal(4, s.Calls);
    }

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void CancelAndFailedCommitDoNotConsumeTheDraftCandidate(AutoNameKind kind)
    {
        var s = new Session();
        var original = s.Editor.Document;
        s.NewDraft(kind);
        var candidate = s.Candidate;
        s.NameText = " ";
        Assert.False(s.Confirm());
        Assert.Same(original, s.Editor.Document);
        Assert.Equal(1, s.Calls);
        s.NameText = "Tmp";
        s.Editor.CancelEditorInteraction();
        s.NewDraft(kind);
        Assert.Equal(candidate, s.Candidate);
        Assert.Equal(candidate.Name, s.NameText);
        s.Editor.CancelEditorInteraction();
        Assert.Same(original, s.Editor.Document);
        Assert.Equal(1, s.Editor.Document.NamingState.Next(kind));
    }

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void CreateConsumesTheProposedNameEvenAfterManualRename(AutoNameKind kind)
    {
        var s = new Session();
        var id = s.Create(kind, 100, "  Mm  ");
        Assert.Equal("Mm", s.Name(id));
        Assert.Equal(2, s.Editor.Document.NamingState.Next(kind));
        s.NewDraft(kind, 200);
        Assert.Equal(EntityNaming.Format(kind, 2), s.NameText);
        Assert.Equal(2, s.Calls);
    }

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void DeleteAndRenameNeverReuseConsumedNamesOrDeriveCountersFromStrings(AutoNameKind kind)
    {
        var s = new Session();
        var id = s.Create(kind);
        var naming = s.Editor.Document.NamingState;
        s.Edit(kind, id);
        s.NameText = EntityNaming.Format(kind, 99);
        Assert.True(s.Confirm());
        Assert.Same(naming, s.Editor.Document.NamingState);
        Assert.Equal(2, s.Calls);
        s.Delete(kind, id);
        Assert.Same(naming, s.Editor.Document.NamingState);
        Assert.Empty(s.Editor.Document.NamedEntities);
        s.NewDraft(kind);
        Assert.Equal(EntityNaming.Format(kind, 2), s.NameText);
        Assert.Equal(3, s.Calls);
    }

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void ManuallyOccupiedFutureCandidatesAreSkippedPermanentlyAfterCreate(AutoNameKind kind)
    {
        var s = new Session();
        var manual = s.Create(kind, 100, EntityNaming.Format(kind, 3).ToLowerInvariant());
        var second = s.Create(kind, 200);
        Assert.Equal(EntityNaming.Format(kind, 2), s.Name(second));
        var fourth = s.Create(kind, 300);
        Assert.Equal(EntityNaming.Format(kind, 4), s.Name(fourth));
        Assert.Equal(5, s.Editor.Document.NamingState.Next(kind));
        s.Delete(kind, manual);
        var fifth = s.Create(kind, 400);
        Assert.Equal(EntityNaming.Format(kind, 5), s.Name(fifth));
    }

    [Fact]
    public void NamesAreTrimmedAndCaseInsensitiveAcrossAllEntityKinds()
    {
        var s = new Session();
        var force = s.Create(AutoNameKind.Force, name: " Drv ");
        Assert.Equal("Drv", s.Name(force));
        var document = s.Editor.Document;
        foreach (var kind in new[] { AutoNameKind.Support, AutoNameKind.Moment })
        {
            s.NewDraft(kind);
            s.NameText = " dRv ";
            Assert.False(s.Confirm());
            Assert.Same(document, s.Editor.Document);
            Assert.Equal(2, s.Calls);
            s.Editor.CancelEditorInteraction();
        }
        s.Edit(AutoNameKind.Force, force);
        s.NameText = "drv";
        Assert.True(s.Confirm());
        Assert.Equal("drv", s.Name(force));
        Assert.Equal(2, s.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\n")]
    public void EmptyNamesAreRejectedByEntitiesAndDrafts(string name)
    {
        Assert.Throws<ArgumentException>(() => new EditorSupport(Guid.NewGuid(), Mm(0), SupportType.Fixed, name));
        Assert.Throws<ArgumentException>(() => EditorPointLoad.Create(Guid.NewGuid(), Mm(0), PointLoadKind.Force, 1, name));
        var s = new Session();
        s.NewDraft(AutoNameKind.Force);
        s.NameText = name;
        Assert.True(s.Editor.LoadDraft!.HasNameError);
        Assert.False(s.Confirm());
        Assert.Equal(1, s.Calls);
    }

    [Fact]
    public void DocumentBoundaryRejectsCrossKindDuplicatesAndCounterRollback()
    {
        var support = new EditorSupport(Guid.NewGuid(), Mm(0), SupportType.Fixed, " A ");
        var load = EditorPointLoad.Create(Guid.NewGuid(), Mm(0), PointLoadKind.Force, 10, " a ");
        Assert.Equal("A", support.Name);
        Assert.Equal("a", load.Name);
        Assert.Throws<ArgumentException>(() => new EditorDocument(Mm(1000), ProjectTemplates.Material, ProjectTemplates.Section, [support], [load]));
        var document = new EditorDocument(Mm(1000), ProjectTemplates.Material, ProjectTemplates.Section, [support], namingState: new(3, 4, 5));
        Assert.Throws<ArgumentException>(() => document.WithSupports([], new(2, 4, 5)));
        Assert.Throws<ArgumentException>(() => document.WithLoads([], new(3, 3, 5)));
        Assert.Throws<ArgumentException>(() => document.WithLoads([], new(3, 4, 4)));
        Assert.Same(document.NamingState, document.WithSupports([]).NamingState);
        Assert.Same(document.NamingState, document.WithLoads([]).NamingState);
        Assert.Same(document.NamingState, (document with { Length = Mm(2000) }).NamingState);
    }

    [Fact]
    public void AutomaticNamesNeverExceedThreeCharactersAndAnUnnamedEntityNeedsAHandTypedName()
    {
        var document = new EditorDocument(Mm(1000), ProjectTemplates.Material, ProjectTemplates.Section,
            [new(Guid.NewGuid(), Mm(0), SupportType.Fixed, "A")], [], new(1, 99, 1));
        // F99 is the last force name with two digits; the hundredth force would be F100 and is not offered.
        var last = EntityNaming.Peek(document, AutoNameKind.Force);
        Assert.Equal("F99", last!.Value.Name);
        var after = document.NamingState.Consume(last.Value);
        var full = document.WithLoads([], after);
        Assert.Null(EntityNaming.Peek(full, AutoNameKind.Force));
        Assert.False(EntityNaming.TryNormalize(full, "", null, out _, out var error));
        Assert.Equal(NameValidationError.Empty, error);
        // Identifiers are limited to three characters: F100 is rejected, a free short name is typed by hand.
        Assert.False(EntityNaming.TryNormalize(full, "F100", null, out _, out error));
        Assert.Equal(NameValidationError.TooLong, error);
        Assert.True(EntityNaming.TryNormalize(full, "Fx", null, out var manual, out _));
        Assert.Equal("Fx", manual);

        // Supports count in letters: ZZZ is the last three-letter name, AAAA is never offered.
        var supports = new EditorDocument(Mm(1000), ProjectTemplates.Material, ProjectTemplates.Section, [], [],
            new(nextSupportOrdinal: 18278));
        Assert.Equal("ZZZ", EntityNaming.Peek(supports, AutoNameKind.Support)!.Value.Name);
        var beyond = new EditorDocument(Mm(1000), ProjectTemplates.Material, ProjectTemplates.Section, [], [],
            new(nextSupportOrdinal: 18279));
        Assert.Null(EntityNaming.Peek(beyond, AutoNameKind.Support));
    }

    [Theory]
    [InlineData("B", "B", NameValidationError.None)]
    [InlineData("F1", "F1", NameValidationError.None)]
    [InlineData("WWW", "WWW", NameValidationError.None)]
    [InlineData("F 1", "F 1", NameValidationError.None)]
    [InlineData(" F1 ", "F1", NameValidationError.None)]
    [InlineData("  III  ", "III", NameValidationError.None)]
    [InlineData("G1", "G1", NameValidationError.None)]
    [InlineData("F100", "F100", NameValidationError.TooLong)]
    [InlineData("ABCD", "ABCD", NameValidationError.TooLong)]
    [InlineData("g", "g", NameValidationError.Reserved)]
    [InlineData("G", "G", NameValidationError.Reserved)]
    [InlineData("g1", "g1", NameValidationError.Reserved)]
    [InlineData("g01", "g01", NameValidationError.Reserved)]
    [InlineData("g123", "g123", NameValidationError.Reserved)]
    [InlineData("a", "a", NameValidationError.Duplicate)]
    [InlineData("", "", NameValidationError.Empty)]
    [InlineData("   ", "", NameValidationError.Empty)]
    public void IdentifiersHaveOneToThreeCharactersAfterTrimming(string input, string normalized,
        NameValidationError expected)
    {
        var document = new EditorDocument(Mm(1000), ProjectTemplates.Material, ProjectTemplates.Section,
            [new(Guid.NewGuid(), Mm(0), SupportType.Fixed, "A")], []);
        Assert.Equal(expected == NameValidationError.None,
            EntityNaming.TryNormalize(document, input, null, out var result, out var error));
        Assert.Equal((normalized, expected), (result, error));
        Assert.Equal(expected == NameValidationError.None ? null : EntityNaming.Message(expected) ?? "",
            EntityNaming.Message(error));
        Assert.Equal(3, EntityNaming.MaxNameLength);
        Assert.Equal(EntityNaming.MaxNameLength, EntityNaming.MaxAutoNameLength);
    }

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void ALongIdentifierIsRejectedWithoutCreationHistoryCounterOrAnalysis(AutoNameKind kind)
    {
        var s = new Session();
        var naming = s.Editor.Document.NamingState;
        var entities = s.Editor.Document.NamedEntities.Count();
        int calls = s.Calls, history = s.Editor.Session.UndoHistory.Count;
        s.NewDraft(kind);
        s.NameText = "Maschinenlager";
        Assert.False(s.Confirm());
        s.NameText = " ABCD ";
        Assert.False(s.Confirm());
        Assert.Equal(entities, s.Editor.Document.NamedEntities.Count());
        Assert.Same(naming, s.Editor.Document.NamingState);
        Assert.Equal((calls, history), (s.Calls, s.Editor.Session.UndoHistory.Count));
        // The open draft keeps the text, and a valid short identifier then commits normally.
        Assert.Equal(" ABCD ", s.NameText);
        s.NameText = " WWW ";
        Assert.True(s.Confirm());
        Assert.Contains(s.Editor.Document.NamedEntities, e => e.Name == "WWW");
    }

    [Theory]
    [InlineData("F1", false)]
    [InlineData("WWW", false)]
    [InlineData("G1", false)]
    [InlineData("g1", true)]
    [InlineData("Left end", true)]
    [InlineData("g123", true)]
    public void OnlyReservedOrLongIdentifiersRequireResolution(string name, bool expected) =>
        Assert.Equal(expected, EntityNaming.RequiresNameResolution(name));

    [Fact]
    public void ExplicitProjectCounterIsIndependentOfNamesAndCollisionsIncludeOtherEntityKinds()
    {
        var document = new EditorDocument(Mm(1000), ProjectTemplates.Material, ProjectTemplates.Section,
            [new(Guid.NewGuid(), Mm(0), SupportType.Fixed, "f2")],
            [EditorPointLoad.Create(Guid.NewGuid(), Mm(100), PointLoadKind.Moment, 10, "F999")], new(1, 2, 1));
        var candidate = EntityNaming.Peek(document, AutoNameKind.Force)!.Value;
        Assert.Equal("F3", candidate.Name);
        Assert.Equal(2, document.NamingState.NextForceNumber);
        var consumed = document.NamingState.Consume(candidate);
        Assert.Equal(4, consumed.NextForceNumber);
        Assert.Equal(1, consumed.NextSupportOrdinal);
        Assert.Throws<ArgumentException>(() => consumed.Consume(candidate));
        Assert.Throws<OverflowException>(() => new NamingState(nextForceNumber: long.MaxValue)
            .Consume(new(AutoNameKind.Force, long.MaxValue, EntityNaming.Format(AutoNameKind.Force, long.MaxValue))));
    }

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void RenameOnlyIsTransactionalAndPreservesAnalysisAndCoreValues(AutoNameKind kind)
    {
        var s = new Session();
        var id = s.Create(kind);
        var document = s.Editor.Document;
        var analysis = s.Editor.Presentation;
        var beam = s.LastBeam;
        s.Edit(kind, id);
        s.NameText = "Cxl";
        s.Editor.CancelEditorInteraction();
        Assert.Same(document, s.Editor.Document);
        s.Edit(kind, id);
        s.NameText = "Ren";
        Assert.True(s.Confirm());
        Assert.Equal("Ren", s.Name(id));
        Assert.Equal(2, s.Calls);
        Assert.Same(analysis, s.Editor.Presentation);
        Assert.Same(beam, s.LastBeam);
        Assert.Same(document.NamingState, s.Editor.Document.NamingState);
        Assert.True(BeamModelMechanicalComparer.AreEquivalent(document.ToBeamModel(), s.Editor.Document.ToBeamModel()));
        var renamed = s.Editor.Document;
        s.Edit(kind, id);
        Assert.True(s.Confirm());
        Assert.Same(renamed, s.Editor.Document);
        Assert.Equal(2, s.Calls);
    }

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void RenameAndMechanicalChangeCommitTogetherWithOneAnalysis(AutoNameKind kind)
    {
        var s = new Session();
        var id = s.Create(kind);
        int commits = 0;
        s.Editor.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(EditorViewModel.Document)) commits++; };
        s.Edit(kind, id);
        s.NameText = "Cmb";
        if (kind == AutoNameKind.Support) s.Editor.SupportDraft!.PositionText = "400";
        else { s.Editor.LoadDraft!.PositionText = "400"; s.Editor.LoadDraft.ValueText = "123"; }
        Assert.True(s.Confirm());
        Assert.Equal(1, commits);
        Assert.Equal(3, s.Calls);
        Assert.Equal("Cmb", s.Name(id));
        Assert.Equal(Mm(400), kind == AutoNameKind.Support ? s.Editor.Document.Supports[0].Position : s.Editor.Document.Loads[0].Position);
        if (kind != AutoNameKind.Support) Assert.Equal(123, s.Editor.Document.Loads[0].Value);
    }

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void NamesAndDraftRenameSurviveRepeatedDrags(AutoNameKind kind)
    {
        var s = new Session();
        var id = s.Create(kind, name: "Org");
        s.Edit(kind, id);
        s.NameText = "Drg";
        var naming = s.Editor.Document.NamingState;
        foreach (double x in new[] { 400d, 500 })
        {
            if (kind == AutoNameKind.Support)
            {
                Assert.True(s.Editor.BeginSupportDrag(id));
                s.Editor.UpdateSupportDrag(Mm(x));
                Assert.True(s.Editor.EndSupportDrag());
            }
            else
            {
                Assert.True(s.Editor.BeginLoadDrag(id));
                s.Editor.UpdateLoadDrag(Mm(x));
                Assert.True(s.Editor.EndLoadDrag());
            }
            Assert.Equal("Drg", s.NameText);
            Assert.Equal("Org", s.Name(id));
            Assert.Equal(2, s.Calls);
        }
        Assert.True(s.Confirm());
        Assert.Equal("Drg", s.Name(id));
        Assert.Same(naming, s.Editor.Document.NamingState);
        Assert.Equal(3, s.Calls);
    }

    [Theory]
    [InlineData(AutoNameKind.Support)]
    [InlineData(AutoNameKind.Force)]
    [InlineData(AutoNameKind.Moment)]
    public void OffsetChangesAreSessionMetadataAndDeletingAnEntityPrunesOnlyItsOffset(AutoNameKind kind)
    {
        var s = new Session();
        var id = s.Create(kind, 100);
        var other = s.Create(kind, 200);
        var document = s.Editor.Document;
        var analysis = s.Editor.Presentation;
        var beam = s.LastBeam;
        Assert.True(s.Editor.SetAnnotationOffset(id, new(12, -3)));
        Assert.True(s.Editor.SetAnnotationOffset(other, new(-4, 5)));
        var state = s.Editor.EditorPresentation;
        Assert.True(s.Editor.SetAnnotationOffset(id, new(12, -3)));
        Assert.Same(state, s.Editor.EditorPresentation);
        Assert.Same(document, s.Editor.Document);
        Assert.Same(analysis, s.Editor.Presentation);
        Assert.Same(beam, s.LastBeam);
        Assert.Equal(3, s.Calls);
        s.Editor.CancelEditorInteraction();
        Assert.Same(state, s.Editor.EditorPresentation);
        Assert.False(s.Editor.SetAnnotationOffset(Guid.NewGuid(), new(1, 2)));
        s.Delete(kind, id);
        Assert.False(s.Editor.EditorPresentation.AnnotationOffsets.ContainsKey(id));
        Assert.Equal(new AnnotationOffset(-4, 5), s.Editor.EditorPresentation.AnnotationOffsets[other]);
        Assert.Equal(4, s.Calls);
        Assert.True(s.Editor.SetAnnotationOffset(other, null));
        Assert.Empty(s.Editor.EditorPresentation.AnnotationOffsets);
        Assert.Equal(4, s.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetupNavigationPreservesNamesCountersAndSessionPresentation(bool apply)
    {
        var s = new Session();
        var support = s.Create(AutoNameKind.Support, 0, "Brg");
        var force = s.Create(AutoNameKind.Force, 700, "Drv");
        s.Create(AutoNameKind.Moment, 500, "Trq");
        s.Editor.SetAnnotationOffset(force, new(14, 21));
        var editor = s.Editor;
        var document = editor.Document;
        var presentation = editor.EditorPresentation;
        s.Main.EditProject();
        Assert.Same(editor, s.Editor);
        s.Main.Setup.SelectedMaterial = new("Other", Pressure.FromPascals(200e9), Pressure.FromMegapascals(355), MaterialStrengthType.Re);
        if (apply) s.Main.Setup.ApplyCommand.Execute(null); else s.Main.Setup.CancelCommand.Execute(null);
        Assert.Same(editor, s.Editor);
        Assert.Same(presentation, s.Editor.EditorPresentation);
        Assert.Same(document.NamingState, s.Editor.Document.NamingState);
        Assert.Equal(document.Supports, s.Editor.Document.Supports);
        Assert.Equal(document.Loads, s.Editor.Document.Loads);
        Assert.Equal("Brg", s.Name(support));
        Assert.Equal("Drv", s.Name(force));
        Assert.Equal(apply ? 5 : 4, s.Calls);
    }

    [Fact]
    public async Task NewProjectSessionStartsWithNewPresentationAndNamingState()
    {
        var s = new Session();
        var id = s.Create(AutoNameKind.Force);
        s.Editor.SetAnnotationOffset(id, new(5, 6));
        var previous = s.Editor;
        s.Main.Session!.MarkSaved(s.Main.Session.CurrentRevision, ProjectTestSupport.TestPath("old-project.spandraft"));
        Assert.True(await s.Main.NewAsync());
        Assert.Same(previous, s.Editor);
        ProjectTestSupport.CompleteSetup(s.Main); Assert.True(await s.Main.Setup.ConfirmAsync());
        Assert.NotSame(previous, s.Editor);
        Assert.Empty(s.Editor.EditorPresentation.AnnotationOffsets);
        Assert.Empty(s.Editor.Document.NamedEntities);
        Assert.Equal(new NamingState(), s.Editor.Document.NamingState);
        Assert.Equal(new AnnotationOffset(5, 6), previous.EditorPresentation.AnnotationOffsets[id]);
    }

    [Fact]
    public void PresentationCopiesAreDefensiveAndOffsetsMustBeFinite()
    {
        var id = Guid.NewGuid();
        var source = new Dictionary<Guid, AnnotationOffset> { [id] = new(1, 2) };
        var state = new EditorPresentationState(source);
        source[id] = new(3, 4);
        Assert.Equal(new AnnotationOffset(1, 2), state.AnnotationOffsets[id]);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<Guid, AnnotationOffset>)state.AnnotationOffsets).Clear());
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnnotationOffset(double.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnnotationOffset(0, double.PositiveInfinity));
        var reset = state.WithOffset(id, null);
        Assert.Empty(reset.AnnotationOffsets);
        Assert.Equal(new AnnotationOffset(1, 2), state.AnnotationOffsets[id]);
    }

    [Fact]
    public void MetadataCommitsPreserveRejectedLengthSessionAndConflict()
    {
        var s = new Session();
        var id = s.Create(AutoNameKind.Force, 900);
        s.Editor.DimensionLength.Begin();
        s.Editor.DimensionLength.Text = "700";
        Assert.False(s.Editor.DimensionLength.Confirm());
        var conflict = s.Editor.ConstraintConflict;
        var analysis = s.Editor.Presentation;
        s.Edit(AutoNameKind.Force, id);
        s.NameText = "Rdc";
        Assert.True(s.Confirm());
        s.Editor.SetAnnotationOffset(id, new(1, 2));
        Assert.Same(conflict, s.Editor.ConstraintConflict);
        Assert.True(s.Editor.DimensionLength.IsEditing);
        Assert.True(s.Editor.DimensionLength.HasError);
        Assert.Equal("700", s.Editor.DimensionLength.Text);
        Assert.Same(analysis, s.Editor.Presentation);
        Assert.Equal(2, s.Calls);
    }

    [Fact]
    public void EquivalentNewSetupObjectsCommitMetadataWithoutAnalysis()
    {
        var s = new Session();
        var document = s.Editor.Document;
        var material = new Material("Alternate name", document.Material.YoungsModulus, document.Material.YieldStrength, MaterialStrengthType.Re,
            document.Material.Density, document.Material.PoissonRatio);
        var original = Assert.IsType<SpanDraft.Core.Sections.Parametric.RectangularHollowSectionGeometry>(document.Section);
        var section = new SpanDraft.Core.Sections.Parametric.RectangularHollowSectionGeometry(
            original.Width, original.Height, original.WallThickness, original.OuterRadius);
        Assert.NotSame(original, section);
        var analysis = s.Editor.Presentation;
        Assert.True(s.Editor.ApplySetup([document.Segments[0].WithSection(section, document.Segments[0].Bending, null).WithMaterial(material)],
            s.Editor.Session.CurrentRevision.State.Info));
        Assert.Same(material, s.Editor.Document.Material);
        Assert.Same(section, s.Editor.Document.Section);
        Assert.Same(analysis, s.Editor.Presentation);
        Assert.Equal(1, s.Calls);
    }
}
