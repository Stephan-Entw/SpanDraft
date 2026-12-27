using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// A section that refers to a group the file does not list is never resolved silently: loading reports it, changes are
/// blocked, and only a repair the user confirmed writes the file, after keeping it verbatim as a backup.
/// </summary>
public sealed class SectionLibraryReviewTests
{
    private static readonly DateTime Clock = new(2026, 12, 17, 10, 30, 0);
    private const string Path = "section-library.json";

    private static byte[] File(string groups, params (string Name, string? Group)[] entries)
    {
        var json = new JsonObject
        {
            ["format"] = SectionLibraryCodec.Format, ["formatVersion"] = 2,
            ["groups"] = JsonNode.Parse(groups),
            ["entries"] = new JsonArray(entries.Select(e =>
            {
                var entry = new JsonObject { ["name"] = e.Name, ["section"] = new JsonObject { ["type"] = "circle", ["diameter"] = 0.03 } };
                if (e.Group is not null) entry["group"] = e.Group;
                return (JsonNode)entry;
            }).ToArray())
        };
        return Encoding.UTF8.GetBytes(json.ToJsonString());
    }

    private static async Task<SectionLibraryService> Loaded(Files files)
    {
        var service = new SectionLibraryService(new SectionLibraryStore(files, Path, clock: () => Clock));
        await service.LoadAsync();
        return service;
    }

    [Fact]
    public void MissingGroupsAreReportedInTheOrderOfTheirFirstReferenceWithAllSpellings()
    {
        var read = SectionLibraryCodec.Read(File("[{ \"name\": \"Wellen\" }]",
            ("W1", "Wellen"), ("T1", "Träger"), ("S1", "Stützen"), ("T2", "träger"), ("T3", "Träger"), ("W2", "WELLEN"), ("P1", null)));

        var review = Assert.IsType<SectionLibraryReview>(read.Review);
        Assert.Equal(["Träger", "Stützen"], review.MissingGroups.Select(g => g.Name));
        Assert.Equal(["T1", "T2", "T3"], review.MissingGroups[0].Members);
        Assert.Equal(["Träger", "träger"], review.MissingGroups[0].Spellings);
        Assert.Equal(["S1"], review.MissingGroups[1].Members);
        // Until the review the entries are listed in their shape groups; known groups resolve in any letter case.
        Assert.All(read.Library.All.Where(e => e.Name is "T1" or "T2" or "T3" or "S1" or "P1"), e => Assert.Null(e.GroupName));
        Assert.All(read.Library.All.Where(e => e.Name.StartsWith('W')), e => Assert.Equal("Wellen", e.GroupName));
        // Negative control: a consistent file has no review.
        Assert.Null(SectionLibraryCodec.Read(File("[{ \"name\": \"Wellen\" }]", ("W1", "wellen"))).Review);
    }

    [Fact]
    public async Task AReviewBlocksEveryChangeAndLoadingWritesNothing()
    {
        var files = new Files();
        files.Data[Path] = File("[]", ("T1", "Träger"));
        var service = await Loaded(files);

        Assert.NotNull(service.Review); Assert.True(service.State.IsAvailable); Assert.False(service.CanMutate);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await service.AddAsync("New", SectionTestShapes.Shape(1))).Outcome);
        Assert.Equal(LibraryMutationOutcome.Unavailable, (await service.SetFavoriteAsync(service.State.Snapshot!.All[0], true)).Outcome);
        Assert.Empty(files.Writes);
    }

    [Fact]
    public async Task TheConfirmedRepairKeepsTheFileVerbatimAndRestoresTheGroupsAtTheEnd()
    {
        var files = new Files();
        byte[] original = File("[{ \"name\": \"Wellen\" }]", ("T1", "Träger"), ("W1", "Wellen"), ("S1", "Stützen"), ("T2", "träger"));
        files.Data[Path] = original;
        var service = await Loaded(files);

        var result = await service.RepairAsync(service.Review!);

        Assert.True(result.Succeeded);
        // The unchanged file is kept as the version before the repaired one.
        var kept = files.FilesIn(System.IO.Path.Combine("Backups", "section-library"));
        Assert.Equal(2, kept.Length);
        Assert.EndsWith("_existing.json.gz", kept[0], StringComparison.Ordinal); Assert.Equal(original, LibraryVersionTestSupport.Content(files, kept[0]));
        Assert.EndsWith("_repaired.json.gz", kept[1], StringComparison.Ordinal); Assert.Equal(files.Content(Path), LibraryVersionTestSupport.Content(files, kept[1]));
        Assert.Null(service.Review); Assert.True(service.CanMutate);
        var reread = SectionLibraryCodec.Read(files.Content(Path)!);
        Assert.Null(reread.Review);
        Assert.Equal(["Wellen", "Träger", "Stützen"], reread.Library.Groups.Select(g => g.Name));
        Assert.Equal(["Träger", "Wellen", "Stützen", "Träger"], reread.Library.All.Select(e => e.GroupName));
        Assert.True((await service.AddAsync("New", SectionTestShapes.Shape(1))).Succeeded);
    }

    [Theory]
    [InlineData("reloaded")]
    [InlineData("changed")]
    [InlineData("backup fails")]
    [InlineData("write fails")]
    public async Task AFailedOrOutdatedRepairWritesNothingAndKeepsTheReview(string failure)
    {
        var files = new Files();
        byte[] original = File("[]", ("T1", "Träger"));
        files.Data[Path] = original;
        var service = await Loaded(files);
        var shown = service.Review!;
        switch (failure)
        {
            case "reloaded": await service.ReloadAsync(); break;
            case "changed": files.Data[Path] = File("[]", ("T1", "Träger"), ("T2", "Träger")); break;
            case "backup fails": files.FailWritePrefix = System.IO.Path.Combine("Backups", "section-library"); break;
            default: files.FailWritePath = Path; break;
        }
        byte[] before = files.Content(Path)!;

        var result = await service.RepairAsync(shown);

        Assert.False(result.Succeeded);
        Assert.Equal(before, files.Content(Path));
        Assert.NotNull(service.Review); Assert.False(service.CanMutate);
        Assert.Equal(failure switch
        {
            "reloaded" => LibraryConflictKind.StateChanged,
            "changed" => LibraryConflictKind.FileChanged,
            _ => (LibraryConflictKind?)null
        }, result.Conflict);
        if (failure == "reloaded")
            // The current review can still be confirmed.
            Assert.True((await service.RepairAsync(service.Review!)).Succeeded);
    }

    [Fact]
    public async Task RestoringTheVersionBeforeARepairBringsTheReviewBackWithoutRepairingIt()
    {
        var files = new Files();
        byte[] original = File("[]", ("T1", "Träger"));
        files.Data[Path] = original;
        var service = await Loaded(files);
        Assert.True((await service.RepairAsync(service.Review!)).Succeeded);

        var versions = await service.ListVersionsAsync();
        var before = Assert.Single(versions.Versions, v => v.Reason == LibraryVersionReason.Existing);
        // A version that needs a review can be restored on request, but it is never offered as the intact state.
        Assert.Equal(LibraryVersionStatus.NeedsReview, before.Status); Assert.True(before.CanRestore); Assert.False(before.IsIntact);
        var candidate = await service.RestoreCandidateAsync(before);
        Assert.True(candidate.CanRestore); Assert.IsType<SectionLibraryReview>(candidate.Review);
        Assert.True((await service.RestoreAsync(candidate, service.State)).Succeeded);

        Assert.Equal(original, files.Content(Path));
        Assert.NotNull(service.Review); Assert.False(service.CanMutate);
    }

    [Theory]
    [InlineData("Rechteck")]
    [InlineData("Favoriten")]
    [InlineData("Custom")]
    public async Task AMissingGroupWithAReservedNameIsRestoredLikeAnyOtherBecauseItIsStoredData(string reserved)
    {
        var files = new Files();
        files.Data[Path] = File("[{ \"name\": \"Wellen\" }]", ("R1", reserved), ("W1", "Wellen"));
        var service = await Loaded(files);
        Assert.Equal(reserved, Assert.Single(service.Review!.MissingGroups).Name);

        Assert.True((await service.RepairAsync(service.Review!)).Succeeded);

        var library = service.State.Snapshot!;
        Assert.Equal(["Wellen", reserved], library.Groups.Select(g => g.Name));
        Assert.Equal(reserved, library.Find("R1")!.GroupName);
        // The reservation still applies to names the user enters.
        Assert.False((await service.AddAsync("New", SectionTestShapes.Shape(1), new SectionGroupTarget.New(reserved == "Rechteck" ? "Kreis" : "Favorites"))).Succeeded);
        Assert.False((await service.RenameGroupAsync(library.Groups[0], "Rectangle")).Succeeded);
    }
}
