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
}
