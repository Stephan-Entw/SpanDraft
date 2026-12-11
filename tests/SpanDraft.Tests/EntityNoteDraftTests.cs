using SpanDraft.Analysis;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>
/// The note of the four entity drafts: it starts empty for a new entity and with the stored note for an existing one,
/// it is committed normalized together with the other changes, a note-only edit never calls the solver, and it
/// survives drags and freezes of the open draft.
/// </summary>
public sealed class EntityNoteDraftTests
{
    public enum Kind { Support, Force, Distributed, Release }

    private static Length Mm(double value) => Length.FromMillimeters(value);

    private sealed class Session
    {
        public int Calls { get; private set; }
        public MainWindowViewModel Main { get; }
        public EditorViewModel Editor => Main.Editor!;

        public Session()
        {
            Main = new(beam => { Calls++; return BeamAnalysis.Analyze(beam, allowInstalledGeometry: true); });
            Main.NewCommand.Execute(null);
            ProjectTestSupport.CompleteSetup(Main); Main.Setup.ApplyCommand.Execute(null);
        }

        public void NewDraft(Kind kind)
        {
            switch (kind)
            {
                case Kind.Support:
                    Editor.ToggleSupportTool(SupportType.Fixed); Editor.HoverPlacement(Mm(300)); Assert.True(Editor.PlaceSupport()); break;
                case Kind.Force:
                    Editor.ToggleLoadTool(PointLoadKind.Force); Editor.HoverLoadPlacement(Mm(400)); Assert.True(Editor.PlaceLoad()); break;
                case Kind.Distributed:
                    Editor.ToggleDistributedLoadTool();
                    Editor.HoverDistributedLoadPlacement(Mm(200)); Assert.True(Editor.PlaceDistributedLoadEndpoint());
                    Editor.HoverDistributedLoadPlacement(Mm(800)); Assert.True(Editor.PlaceDistributedLoadEndpoint()); break;
                case Kind.Release:
                    Editor.ToggleMomentReleaseTool(); Editor.HoverMomentReleasePlacement(Mm(500)); Assert.True(Editor.PlaceMomentRelease()); break;
            }
        }

        public string NoteText
        {
            get => Editor.SupportDraft?.NoteText ?? Editor.LoadDraft?.NoteText ?? Editor.DistributedLoadDraft?.NoteText
                ?? Editor.MomentReleaseDraft!.NoteText;
            set
            {
                if (Editor.SupportDraft is { } s) s.NoteText = value;
                else if (Editor.LoadDraft is { } l) l.NoteText = value;
                else if (Editor.DistributedLoadDraft is { } q) q.NoteText = value;
                else Editor.MomentReleaseDraft!.NoteText = value;
            }
        }

        public string NameText
        {
            set
            {
                if (Editor.SupportDraft is { } s) s.NameText = value;
                else if (Editor.LoadDraft is { } l) l.NameText = value;
                else if (Editor.DistributedLoadDraft is { } q) q.NameText = value;
                else Editor.MomentReleaseDraft!.NameText = value;
            }
        }

        public bool HasDraft => Editor.SupportDraft is not null || Editor.LoadDraft is not null
            || Editor.DistributedLoadDraft is not null || Editor.MomentReleaseDraft is not null;

        public bool Confirm() => Editor.SupportDraft is not null ? Editor.ConfirmSupport()
            : Editor.LoadDraft is not null ? Editor.ConfirmLoad()
            : Editor.DistributedLoadDraft is not null ? Editor.ConfirmDistributedLoad()
            : Editor.ConfirmMomentRelease();

        public void Cancel()
        {
            if (Editor.SupportDraft is not null) Editor.CancelSupportInteraction();
            else if (Editor.LoadDraft is not null) Editor.CancelLoadInteraction();
            else if (Editor.DistributedLoadDraft is not null) Editor.CancelDistributedLoadInteraction();
            else Editor.CancelMomentReleaseInteraction();
        }

        public Guid Create(Kind kind, string? note = null)
        {
            NewDraft(kind);
            if (note is not null) NoteText = note;
            Assert.True(Confirm());
            return Ids(kind)[^1];
        }

        public IReadOnlyList<Guid> Ids(Kind kind) => kind switch
        {
            Kind.Support => Editor.Document.Supports.Select(s => s.Id).ToArray(),
            Kind.Force => Editor.Document.Loads.Select(l => l.Id).ToArray(),
            Kind.Distributed => Editor.Document.DistributedLoads.Select(l => l.Id).ToArray(),
            _ => Editor.Document.MomentReleases.Select(r => r.Id).ToArray(),
        };

        public void Edit(Kind kind, Guid id) => Assert.True(kind switch
        {
            Kind.Support => Editor.EditSupport(id),
            Kind.Force => Editor.EditLoad(id),
            Kind.Distributed => Editor.EditDistributedLoad(id),
            _ => Editor.EditMomentRelease(id),
        });

        public string? Note(Guid id) => Editor.Document.Supports.FirstOrDefault(s => s.Id == id)?.Note
            ?? Editor.Document.Loads.FirstOrDefault(l => l.Id == id)?.Note
            ?? Editor.Document.DistributedLoads.FirstOrDefault(l => l.Id == id)?.Note
            ?? Editor.Document.MomentReleases.FirstOrDefault(r => r.Id == id)?.Note;

        public string Name(Guid id) => Editor.Document.NamedEntities.Single(e => e.Id == id).Name;

        public Length Position(Guid id) => Editor.Document.Supports.FirstOrDefault(s => s.Id == id)?.Position
            ?? Editor.Document.Loads.FirstOrDefault(l => l.Id == id)?.Position
            ?? Editor.Document.DistributedLoads.FirstOrDefault(l => l.Id == id)?.StartPosition
            ?? Editor.Document.MomentReleases.Single(r => r.Id == id).Position;

        public void Drag(Kind kind, Guid id, Length to)
        {
            switch (kind)
            {
                case Kind.Support: Assert.True(Editor.BeginSupportDrag(id)); Editor.UpdateSupportDrag(to); Assert.True(Editor.EndSupportDrag()); break;
                case Kind.Force: Assert.True(Editor.BeginLoadDrag(id)); Editor.UpdateLoadDrag(to); Assert.True(Editor.EndLoadDrag()); break;
                case Kind.Distributed:
                    Assert.True(Editor.BeginDistributedLoadDrag(id, DistributedLoadEndpoint.Start));
                    Editor.UpdateDistributedLoadDrag(to); Assert.True(Editor.EndDistributedLoadDrag()); break;
                default: Assert.True(Editor.BeginMomentReleaseDrag(id)); Editor.UpdateMomentReleaseDrag(to); Assert.True(Editor.EndMomentReleaseDrag()); break;
            }
        }
    }

    public static TheoryData<Kind> Kinds => new() { Kind.Support, Kind.Force, Kind.Distributed, Kind.Release };

    [Theory, MemberData(nameof(Kinds))]
    public void ANewDraftStartsWithoutANoteAndCommitsTheNormalizedNote(Kind kind)
    {
        var s = new Session();
        s.NewDraft(kind);
        Assert.Equal("", s.NoteText);
        s.NoteText = "  first line\r\nsecond line\r\n  ";
        Assert.True(s.Confirm());
        Assert.Equal("  first line\nsecond line\n  ", s.Note(s.Ids(kind)[^1]));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void ANewDraftWithAWhitespaceNoteCommitsNoNote(Kind kind)
    {
        var s = new Session();
        Assert.Null(s.Note(s.Create(kind, " \n\t ")));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void ANoteOnlyEditIsOneMetadataCommitWithoutSolverCall(Kind kind)
    {
        var s = new Session();
        var id = s.Create(kind, "old");
        s.Edit(kind, id);
        Assert.Equal("old", s.NoteText);
        int calls = s.Calls, history = s.Editor.Session.UndoHistory.Count;
        var position = s.Position(id);
        s.NoteText = "new";
        // A note change never touches the mechanical preview, so it never analyses.
        Assert.Equal(calls, s.Calls);
        Assert.True(s.Confirm());
        Assert.Equal("new", s.Note(id));
        Assert.Equal(position, s.Position(id));
        Assert.Equal(calls, s.Calls);
        Assert.Equal(history + 1, s.Editor.Session.UndoHistory.Count);
        Assert.True(s.Editor.Undo());
        Assert.Equal("old", s.Note(id));
        Assert.True(s.Editor.Redo());
        Assert.Equal("new", s.Note(id));
        Assert.Equal(calls, s.Calls);
    }

    [Theory, MemberData(nameof(Kinds))]
    public void RemovingANoteCommitsNoNote(Kind kind)
    {
        var s = new Session();
        var id = s.Create(kind, "old");
        s.Edit(kind, id);
        s.NoteText = "";
        Assert.True(s.Confirm());
        Assert.Null(s.Note(id));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void AnUnchangedNoteIsNoChange(Kind kind)
    {
        var s = new Session();
        var id = s.Create(kind, "one\ntwo");
        int history = s.Editor.Session.UndoHistory.Count;
        s.Edit(kind, id);
        // Only the line endings differ: the normalized note is the stored one.
        s.NoteText = "one\r\ntwo";
        s.Confirm();
        Assert.Equal(history, s.Editor.Session.UndoHistory.Count);
        Assert.Equal("one\ntwo", s.Note(id));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void CancelDiscardsTheNote(Kind kind)
    {
        var s = new Session();
        var id = s.Create(kind, "kept");
        s.Edit(kind, id);
        s.NoteText = "discarded";
        s.Cancel();
        Assert.False(s.HasDraft);
        Assert.Equal("kept", s.Note(id));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void ANameAndNoteEditIsOneCommit(Kind kind)
    {
        var s = new Session();
        var id = s.Create(kind);
        int history = s.Editor.Session.UndoHistory.Count;
        s.Edit(kind, id);
        s.NameText = "Zed";
        s.NoteText = "both";
        Assert.True(s.Confirm());
        Assert.Equal(history + 1, s.Editor.Session.UndoHistory.Count);
        Assert.Equal(("Zed", "both"), (s.Name(id), s.Note(id)));
        Assert.True(s.Editor.Undo());
        Assert.Null(s.Note(id));
        Assert.NotEqual("Zed", s.Name(id));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void AnInvalidNameBlocksTheDraftWithItsNote(Kind kind)
    {
        var s = new Session();
        var id = s.Create(kind, "old");
        s.Edit(kind, id);
        s.NoteText = "new";
        s.NameText = "TooLong";
        Assert.False(s.Confirm());
        Assert.True(s.HasDraft);
        Assert.Equal("new", s.NoteText);
        Assert.Equal("old", s.Note(id));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void AMechanicalEditKeepsTheStoredNote(Kind kind)
    {
        var s = new Session();
        var id = s.Create(kind, "kept");
        // A drag without an open flyout commits through a fresh draft of the stored entity.
        s.Drag(kind, id, Mm(600));
        if (s.HasDraft) Assert.True(s.Confirm());
        Assert.Equal("kept", s.Note(id));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void ADragWithTheFlyoutOpenKeepsTheEditedNote(Kind kind)
    {
        var s = new Session();
        var id = s.Create(kind, "old");
        s.Edit(kind, id);
        s.NoteText = "typed";
        s.Drag(kind, id, Mm(650));
        Assert.Equal("typed", s.NoteText);
        Assert.True(s.Confirm());
        Assert.Equal("typed", s.Note(id));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void AFrozenSessionNeitherChangesNorLosesTheDraftNote(Kind kind)
    {
        var s = new Session();
        var id = s.Create(kind, "old");
        s.Edit(kind, id);
        s.NoteText = "typed";
        s.Editor.Session.SetFrozen(true);
        s.NoteText = "ignored";
        Assert.Equal("typed", s.NoteText);
        s.Editor.Session.SetFrozen(false);
        Assert.True(s.Confirm());
        Assert.Equal("typed", s.Note(id));
    }

    // ---- Position references ----

    private static readonly SpanDraft.Core.Materials.Material RefSteel = new("Steel", Pressure.FromPascals(210e9),
        Pressure.FromPascals(235e6), SpanDraft.Core.Materials.MaterialStrengthType.Re);

    /// <summary>
    /// Three one-metre segments; every entity has a note and a position measured from the beam start, at a segment
    /// end where an end binding applies.
    /// </summary>
    private static (EditorViewModel Editor, Guid Id) ReferencedEntity(Kind kind)
    {
        var segments = Enumerable.Range(0, 3).Select(_ => new EditorSegment(RefSteel,
            new SpanDraft.Core.Sections.Parametric.RectangleSectionGeometry(Mm(100), Mm(200)),
            SpanDraft.Core.Sections.SectionAxisDesignation.Y) { Length = Mm(1000), Id = Guid.NewGuid() }).ToArray();
        var id = Guid.NewGuid();
        PositionRef Start(double mm) => new PositionRef.FromBeamStart(Mm(mm));
        var support = new EditorSupport(kind == Kind.Support ? id : Guid.NewGuid(), Mm(kind == Kind.Support ? 2000 : 0),
            SupportType.Fixed, "A") { Reference = Start(kind == Kind.Support ? 2000 : 0), Note = kind == Kind.Support ? "old" : null };
        var document = new EditorDocument(segments, [support]);
        document = kind switch
        {
            Kind.Force => document.WithLoads([new EditorPointForce(id, Mm(2000), Force.FromNewtons(-1000), "F1")
                { Reference = Start(2000), Note = "old" }]),
            Kind.Distributed => document.WithDistributedLoads([new EditorDistributedLoad(id, Mm(500), Mm(2000),
                ForcePerLength.FromNewtonsPerMeter(-500), "q1") { StartReference = Start(500), EndReference = Start(2000), Note = "old" }]),
            Kind.Release => document.WithMomentReleases([new EditorMomentRelease(id, Mm(2000), "G1")
                { Reference = Start(2000), Note = "old" }]),
            _ => document,
        };
        return (new EditorViewModel(document, () => { }), id);
    }

    private static void ToSegmentAndEnd(PositionReferenceDraft reference, bool holdEnd)
    {
        reference.SelectedOption = reference.Options.First(o => o.Segment is not null);
        Assert.True(reference.IsSegmentBased);
        if (!holdEnd) return;
        Assert.True(reference.CanHoldEnd);
        reference.HoldEnd = true;
        Assert.IsType<PositionRef.AtSegmentEnd>(reference.Current);
    }

    [Theory, MemberData(nameof(Kinds))]
    public void ChangingThePositionReferenceKeepsTheEditedNote(Kind kind)
    {
        var (editor, id) = ReferencedEntity(kind);
        const string edited = "edited\n\nsecond paragraph";
        switch (kind)
        {
            case Kind.Support:
                Assert.True(editor.EditSupport(id));
                editor.SupportDraft!.NoteText = edited;
                ToSegmentAndEnd(editor.SupportDraft.Reference, holdEnd: true);
                Assert.Equal(edited, editor.SupportDraft.NoteText);
                Assert.True(editor.ConfirmSupport());
                var support = editor.Document.Supports.Single(s => s.Id == id);
                Assert.Equal((edited, true), (support.Note, support.Reference is PositionRef.AtSegmentEnd));
                break;
            case Kind.Force:
                Assert.True(editor.EditLoad(id));
                editor.LoadDraft!.NoteText = edited;
                ToSegmentAndEnd(editor.LoadDraft.Reference, holdEnd: true);
                Assert.Equal(edited, editor.LoadDraft.NoteText);
                Assert.True(editor.ConfirmLoad());
                var load = editor.Document.Loads.Single(l => l.Id == id);
                Assert.Equal((edited, true), (load.Note, load.Reference is PositionRef.AtSegmentEnd));
                break;
            case Kind.Distributed:
                Assert.True(editor.EditDistributedLoad(id));
                editor.DistributedLoadDraft!.NoteText = edited;
                ToSegmentAndEnd(editor.DistributedLoadDraft.StartReference, holdEnd: false);
                ToSegmentAndEnd(editor.DistributedLoadDraft.EndReference, holdEnd: true);
                Assert.Equal(edited, editor.DistributedLoadDraft.NoteText);
                Assert.True(editor.ConfirmDistributedLoad());
                var distributed = editor.Document.DistributedLoads.Single(l => l.Id == id);
                Assert.Equal(edited, distributed.Note);
                Assert.IsType<PositionRef.FromSegmentStart>(distributed.StartReference);
                Assert.IsType<PositionRef.AtSegmentEnd>(distributed.EndReference);
                break;
            default:
                Assert.True(editor.EditMomentRelease(id));
                editor.MomentReleaseDraft!.NoteText = edited;
                ToSegmentAndEnd(editor.MomentReleaseDraft.Reference, holdEnd: true);
                Assert.Equal(edited, editor.MomentReleaseDraft.NoteText);
                Assert.True(editor.ConfirmMomentRelease());
                var release = editor.Document.MomentReleases.Single(r => r.Id == id);
                Assert.Equal((edited, true), (release.Note, release.Reference is PositionRef.AtSegmentEnd));
                break;
        }
    }
}
