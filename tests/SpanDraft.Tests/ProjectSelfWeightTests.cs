using System.Text.Json;
using System.Text.Json.Nodes;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class ProjectSelfWeightTests
{
    [Theory]
    [InlineData(true, true)] [InlineData(true, false)] [InlineData(false, true)] [InlineData(false, false)]
    public void V5RoundTripRetainsWeightIdentityVisibilityAndAnnotation(bool enabled, bool visible)
    {
        var d = SelfWeightTestProjects.Document(true);
        d = d with { SelfWeight = d.SelfWeight! with { Enabled = enabled } };
        var state = new ProjectState(d, new([new(d.SelfWeight!.Id, new(31.25, -17.75))], visible));
        var bytes = ProjectFileCodec.Serialize(state);
        var json = JsonNode.Parse(bytes)!;
        Assert.Equal(ProjectFileCodec.Version, json["formatVersion"]!.GetValue<int>());
        var weight = json["document"]!["selfWeight"]!.AsObject();
        Assert.Equal(new[] { "id", "enabled" }, weight.Select(e => e.Key));
        Assert.Equal(enabled, weight["enabled"]!.GetValue<bool>());
        var loaded = ProjectFileCodec.Deserialize(bytes);
        Assert.True(Regular(state).ContentEquals(loaded));
        Assert.Equal(state.Document.SelfWeight, loaded.Document.SelfWeight);
        Assert.Equal(visible, loaded.Presentation.SelfWeightVisible);
        Assert.Equal(state.Presentation.AnnotationOffsets, loaded.Presentation.AnnotationOffsets);
        var retained = loaded.Presentation.RetainEntities(loaded.Document.WithLoads([]));
        Assert.Same(loaded.Presentation, retained);
        Assert.Equal(visible, loaded.Presentation.WithOffset(d.Supports[0].Id, new(1, 2)).SelfWeightVisible);
    }

    [Theory]
    [InlineData(2)] [InlineData(3)]
    public void HistoricalDocumentsWithoutWeightPreserveTheirMechanicalResults(int version)
    {
        var state = new ProjectState(SelfWeightTestProjects.Document(), new());
        var json = JsonNode.Parse(ProjectFileCodec.Serialize(state))!.AsObject();
        AsHistorical(json, version);
        json["document"]!.AsObject().Remove("selfWeight");
        json["presentation"]!.AsObject().Remove("selfWeightVisible");
        var loaded = ProjectFileCodec.Deserialize(JsonSerializer.SerializeToUtf8Bytes(json));
        Assert.Null(loaded.Document.SelfWeight); Assert.True(loaded.Presentation.SelfWeightVisible);
        Assert.True(BeamModelMechanicalComparer.AreEquivalent(Regular(state).Document.ToBeamModel(), loaded.Document.ToBeamModel()));
        SolverTestSupport.SameResults(SolverTestSupport.Solve(state.Document.ToBeamModel()), SolverTestSupport.Solve(loaded.Document.ToBeamModel()));
    }

    [Theory]
    [InlineData("density")] [InlineData("emptyId")] [InlineData("duplicateId")]
    [InlineData("missingEnabled")] [InlineData("missingId")] [InlineData("conflict")]
    [InlineData("orphanOffset")] [InlineData("duplicateOffset")]
    public void MalformedWeightDataIsRejected(string field)
    {
        var d = SelfWeightTestProjects.Document(true);
        var state = new ProjectState(d, new([new(d.SelfWeight!.Id, new(1, 2))]));
        var json = JsonNode.Parse(ProjectFileCodec.Serialize(state))!;
        var document = json["document"]!; var weight = document["selfWeight"]!.AsObject();
        switch (field)
        {
            case "density": document["material"]!.AsObject().Remove("density"); break;
            case "emptyId": weight["id"] = Guid.Empty; break;
            case "duplicateId": weight["id"] = d.Supports[0].Id; break;
            case "missingEnabled": weight.Remove("enabled"); break;
            case "missingId": weight.Remove("id"); break;
            case "conflict": document["supports"]![0]!["name"] = "G"; break;
            case "orphanOffset": json["presentation"]!["annotationOffsets"]![0]!["entityId"] = Guid.NewGuid(); break;
            case "duplicateOffset": json["presentation"]!["annotationOffsets"]!.AsArray().Add(json["presentation"]!["annotationOffsets"]![0]!.DeepClone()); break;
        }
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(JsonSerializer.SerializeToUtf8Bytes(json)));
    }

    [Fact]
    public void LegacyReservedNamesRoundTripWithoutWeightAndDisabledWeightDoesNotRequireDensity()
    {
        var d = SelfWeightTestProjects.Document();
        d = d.WithSupports([d.Supports[0] with { Name = "G" }]) with { Material = SelfWeightTestProjects.Steel(null),
            SelfWeight = new(Guid.NewGuid(), false) };
        var state = new ProjectState(d, new([new(d.SelfWeight.Id, new(5, 6))], false));
        Assert.True(Regular(state).ContentEquals(ProjectFileCodec.Deserialize(ProjectFileCodec.Serialize(state))));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task RecoveryRetainsDisabledAndActiveWeightIncludingPresentation(bool enabled)
    {
        var app = new ProjectTestSupport.App();
        var d = SelfWeightTestProjects.Document(true);
        d = d with { SelfWeight = d.SelfWeight! with { Enabled = enabled } };
        var state = new ProjectState(d, new([new(d.SelfWeight!.Id, new(-24, 30))], false));
        Assert.True(app.Main.Session!.Commit(state));
        app.Delay.ReleaseAll(); await WaitFor(app.Recovery.DrainAsync());
        var recovered = Assert.IsType<RecoverySnapshot>(await app.Recovery.ReadAsync());
        Assert.True(Regular(state).ContentEquals(recovered.State));
        Assert.Equal(ProjectFileCodec.Version, JsonNode.Parse(app.RecoveryBytes)!["project"]!["formatVersion"]!.GetValue<int>());
        Assert.True(ProjectSession.Restore(recovered.State, recovered.OriginalFilePath).IsDirty);
    }

    [Theory]
    [InlineData(1, null)] [InlineData(3, null)] [InlineData(1, 5)] [InlineData(3, 5)] [InlineData(1, 3)]
    public void HistoricalNumberedNamesWithActiveWeightDeserializeUnchanged(int segments, int? version)
    {
        var d = ReservedEntityNameResolutionTests.Representative(selfWeight: true, segments: segments);
        // Older formats store constant loads only and no hinge yet: the numbered names on supports and loads remain.
        if (version is not null) d = d.WithMomentReleases([]);
        var state = new ProjectState(d, new([new(d.SelfWeight!.Id, new(3, 4))]));
        var json = JsonNode.Parse(ProjectFileCodec.Serialize(state))!;
        json["document"]!["supports"]![0]!["name"] = "g1"; // Written into the file as a historical editor would have.
        if (version is { } historical) AsHistorical(json, historical);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(json);
        var loaded = ProjectFileCodec.Deserialize(bytes);
        Assert.Equal("g1", loaded.Document.Supports[0].Name); Assert.Equal("g2", loaded.Document.Loads[0].Name);
        Assert.Equal(d.EntityIds.Order(), loaded.Document.EntityIds.Order());
        Assert.Equal(d.SelfWeight, loaded.Document.SelfWeight);
        Assert.Equal(state.Presentation.AnnotationOffsets, loaded.Presentation.AnnotationOffsets);
        Assert.Equal(segments, loaded.Document.SelfWeightLoads.Count);
        // Negative control: the editor's numbered reservation as the activation rule rejects this historical file.
        Assert.Contains(loaded.Document.NamedEntities, e => EntityNaming.IsReserved(e.Name)
            && !StringComparer.OrdinalIgnoreCase.Equals(e.Name, EditorSelfWeight.Symbol));
    }

    [Fact]
    public void AResolvedDocumentSavesAndReopensWithTheConfirmedNamesInTheCurrentVersion()
    {
        var state = new ProjectState(ReservedEntityNameResolutionTests.Representative(selfWeight: true), new());
        var resolved = ReservedEntityNameResolution.Apply(state,
            ReservedEntityNameResolution.FindConflicts(state.Document).ToDictionary(c => c.Id, c => c.Suggestion!));
        var bytes = ProjectFileCodec.Serialize(resolved);
        Assert.Equal(ProjectFileCodec.Version, JsonNode.Parse(bytes)!["formatVersion"]!.GetValue<int>());
        var loaded = ProjectFileCodec.Deserialize(bytes);
        Assert.Equal(resolved.Document.NamedEntities, loaded.Document.NamedEntities);
        Assert.Empty(ReservedEntityNameResolution.FindConflicts(loaded.Document));
    }
}
