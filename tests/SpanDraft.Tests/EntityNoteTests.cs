using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>A project in which every note-bearing entity kind carries a note, on a chain of two segments.</summary>
internal static class NotedProjects
{
    internal static readonly Guid Segment1 = new("7e000000-0000-4000-8000-000000000001"),
        Segment2 = new("7e000000-0000-4000-8000-000000000002"), Pinned = new("7e000000-0000-4000-8000-000000000011"),
        Translational = new("7e000000-0000-4000-8000-000000000012"), Rotational = new("7e000000-0000-4000-8000-000000000013"),
        PointForce = new("7e000000-0000-4000-8000-000000000021"), PointMoment = new("7e000000-0000-4000-8000-000000000022"),
        Distributed = new("7e000000-0000-4000-8000-000000000031"), Release = new("7e000000-0000-4000-8000-000000000041");

    internal const string GermanMultiline = "Vereinfachte Lagerung\nzur konservativen Berechnung.\n\nZweiter Absatz.";
    internal const string Unicode = "Ünïcødé — „Zitat“ · 10⁶ N/m² ✓ 😀";
    internal static readonly string Long = string.Concat(Enumerable.Repeat("Nutzlast von Block A einschließlich Aufnahmevorrichtung. ", 400));

    internal static EditorDocument Document(bool notes = true)
    {
        var segment = SelfWeightTestProjects.Document().Segments[0];
        string? N(string note) => notes ? note : null;
        return new EditorDocument(M(4), [M(2)], [segment with { Id = Segment1 }, segment with { Id = Segment2 }],
            [
                new(Pinned, M(0), SupportType.Pinned, "A") { Note = N("Maschinenlager Typ XY") },
                new(Translational, M(4), SupportType.Spring, "B",
                    new SpringData(TranslationalStiffness.FromNewtonsPerMeter(1e6))) { Note = N(GermanMultiline) },
                new(Rotational, M(4), SupportType.Spring, "C",
                    new SpringData(null, RotationalStiffness.FromNewtonMetersPerRadian(2e5))) { Note = N("Rotational spring.\nSecond line.") }
            ],
            [
                new EditorPointForce(PointForce, M(1.035), Force.FromNewtons(-1000), "F1")
                    { Note = N("Nutzlast von Block A\neinschließlich Aufnahmevorrichtung.") },
                new EditorPointMoment(PointMoment, M(1.5), Moment.FromNewtonMeters(250), "M1") { Note = N(Unicode) }
            ],
            new(4, 2, 2, 2, 2),
            [
                new(Distributed, M(0), M(2), ForcePerLength.FromNewtonsPerMeter(-200), ForcePerLength.FromNewtonsPerMeter(-400), "q1")
                    { Note = N(Long), EndReference = new PositionRef.AtSegmentEnd(Segment1) }
            ],
            null,
            [new(Release, M(3), "G1") { Note = N("Gewicht der Führungsschienen"), Reference = new PositionRef.FromSegmentStart(Segment2, M(1)) }]);
    }

    /// <summary>The project as the current format stores it: migrated to global bending.</summary>
    internal static ProjectState State(bool notes = true) => ProjectFileCodec.MigrateToCurrent(
        new(Document(notes), new([new(Distributed, new(4, -3))], true), new ProjectInfo("Notes", "P", "R", "Author")));

    internal static IEnumerable<(Guid Id, string? Note)> Notes(EditorDocument document) =>
        document.Supports.Select(s => (s.Id, s.Note)).Concat(document.Loads.Select(l => (l.Id, l.Note)))
            .Concat(document.DistributedLoads.Select(l => (l.Id, l.Note)))
            .Concat(document.MomentReleases.Select(r => (r.Id, r.Note)));
}

/// <summary>The note of every user-defined entity: normalization, equality and metadata-only changes.</summary>
public sealed class EntityNoteModelTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(" \r\n\t ", null)]
    [InlineData("a\r\nb", "a\nb")]
    [InlineData("a\rb", "a\nb")]
    [InlineData("a\n\nb", "a\n\nb")]
    [InlineData("  indented\ntext  ", "  indented\ntext  ")]
    public void AbsentNotesAreOneStateAndLineEndingsBecomeLf(string? input, string? expected)
    {
        Assert.Equal(expected, EntityNote.Normalize(input));
        var support = new EditorSupport(Guid.NewGuid(), M(0), SupportType.Fixed, "A") { Note = input };
        Assert.Equal(expected, support.Note);
        Assert.Equal(expected, (new EditorPointForce(Guid.NewGuid(), M(0), Force.FromNewtons(1), "F1") { Note = input }).Note);
        Assert.Equal(expected, (new EditorMomentRelease(Guid.NewGuid(), M(1), "G1") { Note = input }).Note);
        Assert.Equal(expected, (new EditorDistributedLoad(Guid.NewGuid(), M(0), M(1), ForcePerLength.FromNewtonsPerMeter(1), "q1")
            { Note = input }).Note);
        Assert.Equal(expected, EditorPointLoad.Create(Guid.NewGuid(), M(0), PointLoadKind.Moment, 1, "M1", input).Note);
    }

    [Fact]
    public void AppendingKeepsBothTextsAsSeparateParagraphs()
    {
        Assert.Equal("Maschinenlager Typ XY", EntityNote.Append(null, "Maschinenlager Typ XY"));
        Assert.Equal("Maschinenlager Typ XY", EntityNote.Append("  ", "Maschinenlager Typ XY"));
        Assert.Equal("Existing engineering information.\n\nMaschinenlager Typ XY",
            EntityNote.Append("Existing engineering information.\r\n", "Maschinenlager Typ XY"));
    }

    [Fact]
    public void RecordEqualityIncludesTheNormalizedNoteAndCopiesKeepIt()
    {
        var document = NotedProjects.Document();
        foreach (var entity in document.Supports)
        {
            Assert.Equal(entity, entity with { Note = entity.Note!.Replace("\n", "\r\n") });
            Assert.NotEqual(entity, entity with { Note = entity.Note + "." });
            Assert.NotEqual(entity, entity with { Note = null });
            Assert.Equal(entity.Note, (entity with { Name = "X", Position = M(1) }).Note);
        }
        foreach (var load in document.Loads)
        {
            Assert.NotEqual(load, load with { Note = "other" });
            Assert.Equal(load.Note, (load with { Name = "X", Reference = null }).Note);
        }
        var q = document.DistributedLoads[0];
        Assert.NotEqual(q, q with { Note = " " });
        Assert.Equal(q, q with { Note = q.Note + "" });
        var r = document.MomentReleases[0];
        Assert.NotEqual(r, r with { Note = "" });
        Assert.False(ProjectState.DocumentContentEquals(document, NotedProjects.Document(notes: false)));
        Assert.True(ProjectState.DocumentContentEquals(document, NotedProjects.Document()));
    }

    public static TheoryData<int> EntityIndexes => [0, 1, 2, 3, 4, 5, 6];

    private static ProjectState Changed(ProjectState state, int index, Func<string?, string?> note)
    {
        var d = state.Document;
        EditorDocument document = index switch
        {
            < 3 => d.WithSupports(d.Supports.Select((s, i) => i == index ? s with { Note = note(s.Note) } : s)),
            < 5 => d.WithLoads(d.Loads.Select((l, i) => i == index - 3 ? l with { Note = note(l.Note) } : l)),
            5 => d.WithDistributedLoads(d.DistributedLoads.Select(l => l with { Note = note(l.Note) })),
            _ => d.WithMomentReleases(d.MomentReleases.Select(r => r with { Note = note(r.Note) }))
        };
        return state with { Document = document };
    }

    [Theory]
    [MemberData(nameof(EntityIndexes))]
    public void AddingChangingAndRemovingANoteIsMetadataOnly(int index)
    {
        var plain = NotedProjects.State(notes: false);
        var noted = Changed(plain, index, _ => "Neue Notiz\nmit Absatz");
        var changed = Changed(noted, index, n => n + " geändert");
        var removed = Changed(changed, index, _ => "  ");
        Assert.Equal(EditorChangeKind.MetadataOnly, EditorChangeClassifier.Classify(plain, noted));
        Assert.Equal(EditorChangeKind.MetadataOnly, EditorChangeClassifier.Classify(noted, changed));
        Assert.Equal(EditorChangeKind.MetadataOnly, EditorChangeClassifier.Classify(changed, removed));
        Assert.Equal(EditorChangeKind.None, EditorChangeClassifier.Classify(plain, removed));
        Assert.Equal(EditorChangeKind.None, EditorChangeClassifier.Classify(noted, Changed(noted, index, n => n!.Replace("\n", "\r\n"))));
        Assert.True(BeamModelMechanicalComparer.AreEquivalent(plain.Document.ToBeamModel(), changed.Document.ToBeamModel()));
    }

    [Fact]
    public void IdentifierOnlyIsMetadataAndAForceWithItsNoteIsMechanical()
    {
        var state = NotedProjects.State();
        var d = state.Document;
        var renamed = state with { Document = d.WithLoads(d.Loads.Select(l => l.Id == NotedProjects.PointForce ? l with { Name = "Fz" } : l)) };
        Assert.Equal(EditorChangeKind.MetadataOnly, EditorChangeClassifier.Classify(state, renamed));
        var both = state with { Document = d.WithLoads(d.Loads.Select(l => l is EditorPointForce f
            ? f with { Force = Force.FromNewtons(-2000), Note = "Doppelte Last" } : l)) };
        Assert.Equal(EditorChangeKind.Mechanical, EditorChangeClassifier.Classify(state, both));
    }

    [Fact]
    public void SessionCommitsNotesAsUndoableMetadataAndIgnoresNoOps()
    {
        var session = ProjectSession.Create(NotedProjects.State(notes: false));
        var noted = Changed(session.CurrentRevision.State, 3, _ => "F1 note");
        Assert.True(session.Commit(noted));
        Assert.False(session.Commit(noted));
        Assert.False(session.Commit(noted with { Document = Changed(noted, 3, n => n).Document }));
        Assert.Single(session.UndoHistory);
        Assert.True(session.Undo()); Assert.Null(session.CurrentRevision.State.Document.Loads[0].Note);
        Assert.True(session.Redo()); Assert.Equal("F1 note", session.CurrentRevision.State.Document.Loads[0].Note);

        // Deleting a noted entity and undoing the deletion restores the note with the entity.
        var d = session.CurrentRevision.State.Document;
        Assert.True(session.Commit(session.CurrentRevision.State with { Document = d.WithLoads(d.Loads.Skip(1)) }));
        Assert.DoesNotContain(session.CurrentRevision.State.Document.Loads, l => l.Id == NotedProjects.PointForce);
        Assert.True(session.Undo());
        Assert.Equal("F1 note", session.CurrentRevision.State.Document.Loads.Single(l => l.Id == NotedProjects.PointForce).Note);
    }

    [Fact]
    public void GeometryChangesAndMigrationKeepEveryNote()
    {
        var document = NotedProjects.Document();
        var expected = NotedProjects.Notes(document).ToArray();
        // Resizing the first segment moves the segment-relative positions; the notes follow their entities.
        var resized = document.ResizeSegment(NotedProjects.Segment1, M(2.5)).Document!;
        Assert.Equal(M(3.5), resized.MomentReleases[0].Position);
        Assert.Equal(expected, NotedProjects.Notes(resized));
        var inserted = document.InsertSegment(2, document.Segments[0] with { Id = Guid.NewGuid() }).Document!;
        Assert.Equal(expected, NotedProjects.Notes(inserted));
        Assert.Equal(expected, NotedProjects.Notes(document with { Length = M(5) }));
        Assert.Equal(expected, NotedProjects.Notes(document.WithSupports(document.Supports)));
        Assert.Equal(expected, NotedProjects.Notes(document.WithLoads(document.Loads).WithDistributedLoads(document.DistributedLoads)
            .WithMomentReleases(document.MomentReleases)));
        var migrated = ProjectFileCodec.MigrateToCurrent(new(document, new()));
        Assert.Equal(expected, NotedProjects.Notes(migrated.Document));
    }
}

/// <summary>Format V9: optional entity notes on the V8 structure, and historical compatibility.</summary>
public sealed class ProjectFileV9Tests
{
    private static byte[] Fixture(string version, string name) => File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", version, name + ".spandraft"));
    private static byte[] Bytes(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString());
    private static IEnumerable<JsonNode> EntityNodes(JsonNode root) =>
        new[] { "supports", "pointLoads", "distributedLoads", "momentReleases" }
            .SelectMany(c => root["document"]![c]?.AsArray() ?? []).Select(e => e!);

    [Fact]
    public void EveryNoteBearingEntityRoundTripsExactly()
    {
        var state = NotedProjects.State();
        byte[] bytes = ProjectFileCodec.Serialize(state);
        var root = JsonNode.Parse(bytes)!;
        Assert.Equal(10, root["formatVersion"]!.GetValue<int>());
        var d = root["document"]!;
        Assert.Equal("Maschinenlager Typ XY", d["supports"]![0]!["note"]!.GetValue<string>());
        Assert.Equal(NotedProjects.GermanMultiline, d["supports"]![1]!["note"]!.GetValue<string>());
        Assert.Equal(NotedProjects.Unicode, d["pointLoads"]![1]!["note"]!.GetValue<string>());
        Assert.Equal(NotedProjects.Long, d["distributedLoads"]![0]!["note"]!.GetValue<string>());
        Assert.Equal("Gewicht der Führungsschienen", d["momentReleases"]![0]!["note"]!.GetValue<string>());

        var read = ProjectFileCodec.Deserialize(bytes);
        Assert.Equal(state.Document.Supports, read.Document.Supports);
        Assert.Equal(state.Document.Loads, read.Document.Loads);
        Assert.Equal(state.Document.DistributedLoads, read.Document.DistributedLoads);
        Assert.Equal(state.Document.MomentReleases, read.Document.MomentReleases);
        Assert.True(ProjectState.DocumentContentEquals(state.Document, read.Document));
        Assert.Equal(NotedProjects.Notes(state.Document), NotedProjects.Notes(read.Document));
        Assert.Equal(state.Document.EntityIds, read.Document.EntityIds);
        Assert.Equal(state.Document.Segments.Select(s => s.Id), read.Document.Segments.Select(s => s.Id));
        Assert.Equal(new PositionRef.AtSegmentEnd(NotedProjects.Segment1), read.Document.DistributedLoads[0].EndReference);
        Assert.Equal(new PositionRef.FromSegmentStart(NotedProjects.Segment2, M(1)), read.Document.MomentReleases[0].Reference);
        Assert.Equal(state.Document.NamingState, read.Document.NamingState);
        Assert.Equal(state.Presentation.AnnotationOffsets, read.Presentation.AnnotationOffsets);
        Assert.Equal(state.Info, read.Info);
        // Deterministic: the same project always gives the same bytes.
        Assert.Equal(bytes, ProjectFileCodec.Serialize(read));
        Assert.Equal(bytes, ProjectFileCodec.Serialize(state));
    }

    [Fact]
    public void AProjectWithoutNotesWritesNoNoteField()
    {
        var state = NotedProjects.State(notes: false);
        byte[] bytes = ProjectFileCodec.Serialize(state);
        Assert.All(EntityNodes(JsonNode.Parse(bytes)!), e => Assert.False(e.AsObject().ContainsKey("note")));
        var read = ProjectFileCodec.Deserialize(bytes);
        Assert.All(NotedProjects.Notes(read.Document), n => Assert.Null(n.Note));
        Assert.Equal(bytes, ProjectFileCodec.Serialize(read));
    }

    [Fact]
    public void NullEmptyAndCrLfNotesAreReadAsTheNormalizedNote()
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(NotedProjects.State()))!;
        var d = root["document"]!;
        d["supports"]![0]!["note"] = null;
        d["supports"]![1]!["note"] = "   ";
        d["pointLoads"]![0]!["note"] = "a\r\nb";
        var read = ProjectFileCodec.Deserialize(Bytes(root)).Document;
        Assert.Null(read.Supports[0].Note); Assert.Null(read.Supports[1].Note);
        Assert.Equal("a\nb", read.Loads[0].Note);
    }

    [Theory]
    [InlineData("supports", "12")]
    [InlineData("pointLoads", "true")]
    [InlineData("distributedLoads", "{\"text\":\"x\"}")]
    [InlineData("momentReleases", "[\"x\"]")]
    public void ANoteThatIsNotAStringIsInvalid(string collection, string json)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(NotedProjects.State()))!;
        root["document"]![collection]![0]!["note"] = JsonNode.Parse(json);
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root)));
    }

    [Theory]
    [InlineData("mechanics")]
    [InlineData("installationAngleRadians")]
    public void ObsoleteBendingFieldsStayInvalidInV9(string field)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(NotedProjects.State()))!;
        root["document"]![field] = field == "mechanics" ? "globalBending" : 0;
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root)));
        root = JsonNode.Parse(ProjectFileCodec.Serialize(NotedProjects.State()))!;
        root["document"]!["furtherSegments"]![0]![field] = field == "mechanics" ? "globalBending" : 0;
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root)));
    }

    [Fact]
    public void InvalidEntityDataStaysInvalidInV9()
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(NotedProjects.State()))!;
        root["document"]!["pointLoads"]![1]!["id"] = root["document"]!["pointLoads"]![0]!["id"]!.GetValue<string>();
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root)));
        root = JsonNode.Parse(ProjectFileCodec.Serialize(NotedProjects.State()))!;
        root["formatVersion"] = ProjectFileCodec.Version + 1;
        Assert.True(Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root))).IsNewerVersion);
    }

    [Fact]
    public void AHistoricalV8FileIsReadWithoutNotesAndSavedAsV10()
    {
        byte[] v8 = Fixture("V8", "stepped-shaft");
        Assert.Equal(8, JsonNode.Parse(v8)!["formatVersion"]!.GetValue<int>());
        Assert.All(EntityNodes(JsonNode.Parse(v8)!), e => Assert.Null(e["note"]));
        var read = ProjectFileCodec.Deserialize(v8);
        Assert.All(NotedProjects.Notes(read.Document), n => Assert.Null(n.Note));
        Assert.Equal(["A", "B"], read.Document.Supports.Select(s => s.Name));
        Assert.Contains(read.Document.EntityIds, id => id == new Guid("5d0a0003-0000-4000-8000-000000000006"));
        Assert.Empty(EntityNameResolution.FindConflicts(read.Document));

        var saved = ProjectFileCodec.Serialize(read);
        Assert.Equal(10, JsonNode.Parse(saved)!["formatVersion"]!.GetValue<int>());
        var reread = ProjectFileCodec.Deserialize(saved);
        Assert.True(ProjectState.DocumentContentEquals(read.Document, reread.Document));
        Assert.Equal(read.Presentation.AnnotationOffsets, reread.Presentation.AnnotationOffsets);
        Assert.Equal(read.Info, reread.Info);
        // The V8 schema stays V8: a note there is not part of that format and is never read.
        var withNote = JsonNode.Parse(v8)!;
        withNote["document"]!["pointLoads"]![0]!["note"] = "V8 never had notes";
        Assert.Null(ProjectFileCodec.Deserialize(Bytes(withNote)).Document.Loads[0].Note);
    }

    [Fact]
    public void HistoricalLongIdentifiersStayRepresentableUntilTheyAreResolved()
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(NotedProjects.State()))!;
        root["document"]!["supports"]![0]!["name"] = "Maschinenlager links";
        var read = ProjectFileCodec.Deserialize(Bytes(root));
        Assert.Equal("Maschinenlager links", read.Document.Supports[0].Name);
        var conflict = Assert.Single(EntityNameResolution.FindConflicts(read.Document));
        Assert.Equal((NotedProjects.Pinned, true, false), (conflict.Id, conflict.IsTooLong, conflict.IsReserved));
        // A V5 fixture keeps its long hinge name in the decoded document.
        var v5 = ProjectFileCodec.Deserialize(Fixture("V5", "moment-releases"));
        Assert.Contains(v5.Document.MomentReleases, r => r.Name == "Hinge 2");
    }

    [Fact]
    public async Task RecoveryKeepsNotesAndHistoricalSnapshotsRemainReadable()
    {
        var state = NotedProjects.State();
        var snapshot = new RecoverySnapshot(state, TestPath("Noted.spandraft"), new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero));
        var decoded = ProjectRecovery.Decode(ProjectRecovery.Encode(snapshot));
        Assert.Equal(NotedProjects.Notes(state.Document), NotedProjects.Notes(decoded.State.Document));
        Assert.Equal(snapshot.OriginalFilePath, decoded.OriginalFilePath);
        var serialized = ProjectFileCodec.SerializeRecovery(state);
        Assert.Equal(10, JsonNode.Parse(serialized)!["formatVersion"]!.GetValue<int>());
        Assert.Equal(serialized, ProjectFileCodec.SerializeRecovery(ProjectFileCodec.Deserialize(serialized)));

        // A recovery envelope that embeds a historical V8 project is still decoded.
        var envelope = JsonNode.Parse(ProjectRecovery.Encode(snapshot))!.AsObject();
        string? key = envelope.Select(p => p.Key).Single(k => envelope[k] is JsonObject o && o["formatVersion"] is not null);
        envelope[key] = JsonNode.Parse(Fixture("V8", "stepped-shaft"));
        var historical = ProjectRecovery.Decode(Bytes(envelope));
        Assert.Equal(["A", "B"], historical.State.Document.Supports.Select(s => s.Name));
        await Task.CompletedTask;
    }
}

/// <summary>Lossless resolution of identifiers that are reserved or longer than three characters.</summary>
public sealed class EntityNameNoteTransferTests
{
    private static EditorDocument Historical(NamingState? naming = null) => new(M(4), [], [SelfWeightTestProjects.Document().Segments[0] with { Id = NotedProjects.Segment1 }],
        [
            new(NotedProjects.Pinned, M(0), SupportType.Pinned, "Maschinenlager Typ XY"),
            new(NotedProjects.Translational, M(4), SupportType.Roller, "g1") { Note = "Short reserved name." }
        ],
        [
            new EditorPointForce(NotedProjects.PointForce, M(1), Force.FromNewtons(-1000), "Nutzlast Block A")
                { Note = "Existing engineering information." },
            new EditorPointForce(Guid.NewGuid(), M(1.5), Force.FromNewtons(-10), "F1") { Note = "Unaffected." }
        ],
        naming ?? new(1, 1, 1, 1, 1),
        [new(NotedProjects.Distributed, M(0), M(2), ForcePerLength.FromNewtonsPerMeter(-100), "g123")],
        null,
        [new(NotedProjects.Release, M(3), "WWW")]);

    [Fact]
    public void ConflictsAreOneEntryPerEntityWithTheirReasonAndNote()
    {
        var conflicts = EntityNameResolution.FindConflicts(Historical());
        Assert.Equal([NotedProjects.Pinned, NotedProjects.Translational, NotedProjects.PointForce, NotedProjects.Distributed],
            conflicts.Select(c => c.Id));
        Assert.Equal([(false, true), (true, false), (false, true), (true, true)], conflicts.Select(c => (c.IsReserved, c.IsTooLong)));
        Assert.Equal([true, false, true, true], conflicts.Select(c => c.TransfersNameToNote));
        Assert.Equal([null, "Short reserved name.", "Existing engineering information.", null], conflicts.Select(c => c.Note));
        // Suggestions avoid the unaffected F1, reserved names and one another.
        Assert.Equal(["A", "B", "F2", "q1"], conflicts.Select(c => c.Suggestion));
    }

    [Fact]
    public void ApplyingTransfersLongIdentifiersCompletelyAndKeepsEverythingElse()
    {
        var document = Historical();
        var state = new ProjectState(document, new([new(NotedProjects.PointForce, new(1, 2))], false), new ProjectInfo("T", null, null, null));
        var mapping = EntityNameResolution.FindConflicts(document).ToDictionary(c => c.Id, c => c.Suggestion!);
        var resolved = EntityNameResolution.Apply(state, mapping);
        var r = resolved.Document;
        Assert.Equal(["A", "B"], r.Supports.Select(s => s.Name));
        Assert.Equal("Maschinenlager Typ XY", r.Supports[0].Note);
        Assert.Equal("Short reserved name.", r.Supports[1].Note); // A short reserved name is never moved into the note.
        Assert.Equal(["F2", "F1"], r.Loads.Select(l => l.Name));
        Assert.Equal("Existing engineering information.\n\nNutzlast Block A", r.Loads[0].Note);
        Assert.Equal("Unaffected.", r.Loads[1].Note);
        Assert.Equal(("q1", "g123"), (r.DistributedLoads[0].Name, r.DistributedLoads[0].Note));
        Assert.Equal(("WWW", (string?)null), (r.MomentReleases[0].Name, r.MomentReleases[0].Note));
        Assert.Equal(document.EntityIds, r.EntityIds);
        Assert.Equal(document.NamingState, r.NamingState);
        Assert.Equal(document.Segments, r.Segments);
        Assert.Same(state.Presentation, resolved.Presentation); Assert.Same(state.Info, resolved.Info);
        Assert.IsType<EditorPointForce>(r.Loads[0]);
        Assert.True(BeamModelMechanicalComparer.AreEquivalent(document.ToBeamModel(), r.ToBeamModel()));
        Assert.Empty(EntityNameResolution.FindConflicts(r));

        // Idempotent: the saved result reopens without conflicts and without a second transfer.
        var reopened = ProjectFileCodec.Deserialize(ProjectFileCodec.Serialize(resolved));
        Assert.Empty(EntityNameResolution.FindConflicts(reopened.Document));
        Assert.Equal(NotedProjects.Notes(r), NotedProjects.Notes(reopened.Document));
    }

    [Fact]
    public void ManualReplacementsAreValidatedAndAnExhaustedSequenceNeedsAHandTypedName()
    {
        var document = Historical(new(1, 100, 1, 1, 1));
        var conflicts = EntityNameResolution.FindConflicts(document);
        Assert.Null(conflicts[2].Suggestion);
        var mapping = conflicts.ToDictionary(c => c.Id, c => (string?)c.Suggestion);
        Assert.Equal(ReplacementNameError.Empty, EntityNameResolution.Validate(document, conflicts, mapping)[2]);
        mapping[NotedProjects.PointForce] = "WWW";
        Assert.Equal(ReplacementNameError.Duplicate, EntityNameResolution.Validate(document, conflicts, mapping)[2]);
        mapping[NotedProjects.PointForce] = "Fa";
        Assert.All(EntityNameResolution.Validate(document, conflicts, mapping), e => Assert.Equal(ReplacementNameError.None, e));
        var resolved = EntityNameResolution.Apply(new(document, new()), mapping.ToDictionary(p => p.Key, p => p.Value!));
        Assert.Equal(("Fa", "Existing engineering information.\n\nNutzlast Block A"),
            (resolved.Document.Loads[0].Name, resolved.Document.Loads[0].Note));
    }
}
