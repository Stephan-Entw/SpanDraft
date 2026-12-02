using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

public sealed class ContourProductTests
{
    internal static ContourSectionDefinition Mixed()
    {
        SectionPoint a = P(-.25, -.125), b = P(.25, -.125), c = P(.25, .125), d = P(-.25, .125);
        var outer = new SectionContour([new SectionLine(a, b), new SectionArc(P(.25, 0), b, c,
            ArcDirection.Counterclockwise, M(.125)), new SectionLine(c, d), new SectionLine(d, a)]);
        var hole = new SectionContour([new SectionArc(P(-.125, 0), P(-.0625, 0), P(-.0625, 0),
            ArcDirection.Clockwise, M(.0625))]);
        return new(new SectionGeometry(outer, [hole, Rectangle(.125, .1875, -.03125, .03125)]), M(.0002));
    }

    private static SectionPoint P(double y, double z) => SectionPoint.FromMeters(y, z);

    private static SectionContour Rectangle(double left, double right, double bottom, double top)
    {
        SectionPoint a = P(left, bottom), b = P(right, bottom), c = P(right, top), d = P(left, top);
        return new([new SectionLine(a, b), new SectionLine(b, c), new SectionLine(c, d), new SectionLine(d, a)]);
    }

    [Fact]
    public void TheSameCanonicalContourRoundTripsThroughAllFourCodecs()
    {
        var contour = Mixed().Rotated(-90);
        var material = State().Document.Material;
        var state = new ProjectState(new EditorDocument(
            [new EditorSegment(material, contour, SectionAxisDesignation.Z, "First") { Length = M(1) },
             new EditorSegment(material, contour, SectionAxisDesignation.Y, "Second") { Length = M(2) }], [], []), new());
        var setup = new ProjectSetupDraft(M(1), material, contour, SectionAxisDesignation.Z, "First",
            FurtherSegments: [new(M(2), material, contour, SectionAxisDesignation.Y, "Second")]);
        var library = new UserSectionLibrary([new("Profile", contour)]);
        var projectBytes = ProjectFileCodec.Serialize(state);
        var libraryBytes = SectionLibraryCodec.Serialize(library);
        var projectRecovery = ProjectRecovery.Encode(new(state, null, Now));
        var setupRecovery = ProjectSetupRecovery.Encode(new(setup, Now));
        JsonNode project = JsonNode.Parse(projectBytes)!;
        JsonNode preset = JsonNode.Parse(libraryBytes)!;
        JsonNode recover = JsonNode.Parse(projectRecovery)!;
        JsonNode draft = JsonNode.Parse(setupRecovery)!;
        Assert.Equal(6, project["formatVersion"]!.GetValue<int>());
        Assert.Equal(2, preset["formatVersion"]!.GetValue<int>());
        Assert.Equal(1, recover["recoveryVersion"]!.GetValue<int>());
        Assert.Equal(6, recover["project"]!["formatVersion"]!.GetValue<int>());
        Assert.Equal(3, draft["recoveryVersion"]!.GetValue<int>());
        var section = project["document"]!["section"]!;
        Assert.Equal(new[] { "holes", "importTolerance", "outerContour", "type" }, section.AsObject().Select(pair => pair.Key).Order());
        Assert.True(JsonNode.DeepEquals(section, project["document"]!["furtherSegments"]![0]!["section"]));
        Assert.True(JsonNode.DeepEquals(section, preset["entries"]![0]!["section"]));
        Assert.True(JsonNode.DeepEquals(section, recover["project"]!["document"]!["section"]));
        Assert.True(JsonNode.DeepEquals(section, draft["draft"]!["section"]));
        Assert.True(JsonNode.DeepEquals(section, draft["draft"]!["furtherSegments"]![0]!["section"]));

        var loaded = ProjectFileCodec.Deserialize(projectBytes);
        Assert.True(state.ContentEquals(loaded));
        Assert.Equal(projectBytes, ProjectFileCodec.Serialize(loaded));
        var recovered = ProjectRecovery.Decode(projectRecovery).State;
        Assert.True(state.ContentEquals(recovered));
        var restored = ProjectSetupRecovery.Decode(setupRecovery).Draft;
        Assert.True(setup.ContentEquals(restored));
        var savedPreset = SectionLibraryCodec.Deserialize(libraryBytes);
        Assert.Equal(libraryBytes, SectionLibraryCodec.Serialize(savedPreset));
        var copies = loaded.Document.Segments.Select(s => s.Section).Concat(recovered.Document.Segments.Select(s => s.Section))
            .Concat([restored.Section!, restored.FurtherSegments![0].Section!, savedPreset.All[0].Section]);
        foreach (var copy in copies)
        {
            var actual = Assert.IsType<ContourSectionDefinition>(copy);
            Assert.True(ProjectState.SectionContentEquals(contour, actual));
            Assert.Equal(contour.Area, actual.Area);
            Assert.Equal(contour.Axes.ToArray(), actual.Axes.ToArray());
            Assert.Equal(contour.GeometryProperties.Centroid, actual.GeometryProperties.Centroid);
            Assert.Equal(contour.GeometryProperties.Iyz, actual.GeometryProperties.Iyz);
            Assert.Equal(contour.GeometryProperties.I1, actual.GeometryProperties.I1);
            Assert.Equal(contour.GeometryProperties.I2, actual.GeometryProperties.I2);
        }

        project["formatVersion"] = 5;
        preset["formatVersion"] = 1;
        recover["project"]!["formatVersion"] = 5;
        draft["recoveryVersion"] = 2;
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(project)));
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(preset)));
        Assert.Throws<ProjectFormatException>(() => ProjectRecovery.Decode(Bytes(recover)));
        Assert.Throws<ProjectFormatException>(() => ProjectSetupRecovery.Decode(Bytes(draft)));
    }

    [Fact]
    public void PrincipalAxesAreValidatedAlsoOnFurtherProjectAndSetupSegments()
    {
        var contour = new ContourSectionDefinition(new SectionGeometry(Rectangle(-.125, .125, -.0625, .0625))).Rotated(17);
        var original = State();
        var first = original.Document.Segments[0];
        var further = new EditorSegment(first.Material, contour, SectionAxisDesignation.V) { Length = M(1) };
        var project = new ProjectState(new EditorDocument([first, further], [], []), new());
        var setup = new ProjectSetupDraft(first.Length, first.Material, first.Section, first.BendingAxis,
            FurtherSegments: [new(further.Length, further.Material, contour, further.BendingAxis, null)]);
        var wire = JsonNode.Parse(ProjectFileCodec.Serialize(project))!;
        var draft = JsonNode.Parse(ProjectSetupRecovery.Encode(new(setup, Now)))!;
        Assert.True(project.ContentEquals(ProjectFileCodec.Deserialize(Bytes(wire))));
        Assert.True(setup.ContentEquals(ProjectSetupRecovery.Decode(Bytes(draft)).Draft));

        wire["formatVersion"] = 5;
        draft["recoveryVersion"] = 2;
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(wire)));
        Assert.Throws<ProjectFormatException>(() => ProjectSetupRecovery.Decode(Bytes(draft)));
        wire["formatVersion"] = 6;
        draft["recoveryVersion"] = 3;
        wire["document"]!["furtherSegments"]![0]!["bendingAxis"] = "y";
        draft["draft"]!["furtherSegments"]![0]!["bendingAxis"] = "y";
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(wire)));
        Assert.Throws<ProjectFormatException>(() => ProjectSetupRecovery.Decode(Bytes(draft)));
    }

    [Theory]
    [InlineData("missing radius")]
    [InlineData("nonfinite coordinate")]
    [InlineData("bad direction")]
    [InlineData("disconnected")]
    [InlineData("duplicate radius")]
    [InlineData("negative tolerance")]
    [InlineData("missing holes")]
    public void BothPublicReadersRejectInvalidContourData(string invalid)
    {
        var contour = Mixed();
        var state = State() with { Document = State().Document.WithSection(contour, SectionAxisDesignation.Y) };
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(state))!;
        var wire = root["document"]!["section"]!.AsObject();
        var arc = wire["outerContour"]![1]!.AsObject();
        switch (invalid)
        {
            case "missing radius": arc.Remove("radius"); break;
            case "nonfinite coordinate": arc["start"]!["z"] = "NaN"; break;
            case "bad direction": arc["direction"] = "right"; break;
            case "disconnected": wire["outerContour"]![0]!["end"]!["y"] = .1875; break;
            case "negative tolerance": wire["importTolerance"] = -.01; break;
            case "missing holes": wire.Remove("holes"); break;
        }
        var library = JsonNode.Parse(SectionLibraryCodec.Serialize(new([new("Profile", contour)])))!;
        library["entries"]![0]!["section"] = wire.DeepClone();
        byte[] Corrupt(JsonNode json) => Encoding.UTF8.GetBytes(invalid == "duplicate radius"
            ? json.ToJsonString().Replace("\"radius\":0.125", "\"radius\":0.125,\"radius\":0.125")
            : json.ToJsonString());
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Corrupt(root)));
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Corrupt(library)));
    }

    [Fact]
    public async Task UnsupportedLibraryVersionIsPreservedByAServiceAndDirectStore()
    {
        var files = new Files();
        var root = JsonNode.Parse(SectionLibraryCodec.Serialize(new([new("Profile", Mixed())])))!;
        root["formatVersion"] = 3;
        var bytes = Bytes(root);
        files.Data["sections"] = bytes;
        var store = new SectionLibraryStore(files, "sections");
        var service = new SpanDraft.Desktop.Services.SectionLibraryService(store);
        await service.LoadAsync();
        Assert.False(service.CanMutate);
        await Assert.ThrowsAsync<LibraryFormatException>(() => store.SaveAsync(new(), TestContext.Current.CancellationToken));
        Assert.Equal(bytes, files.Data["sections"]);
        Assert.Empty(files.Writes);
    }

    [Fact]
    public async Task AxisSetChangesRequireADistinctSelectionThroughConfirmAndHistory()
    {
        var original = new ContourSectionDefinition(new SectionGeometry(Rectangle(-.125, .125, -.0625, .0625)));
        var setup = new ProjectSetupViewModel(ProjectSetupMode.Edit, original, SectionAxisDesignation.Y,
            State().Document.Material, _ => { }, () => { });
        setup.ShowSections();
        var vm = setup.Definition!;
        Assert.True(vm.RotateContour(90));
        Assert.Equal(SectionAxisDesignation.Y, vm.SelectedAxis);
        Assert.True(vm.RotateContour(17));
        var rotated = vm.Section;
        Assert.Null(vm.SelectedAxis);
        Assert.Equal(new[] { SectionAxisDesignation.U, SectionAxisDesignation.V }, vm.AvailableAxes.Select(a => a.Value));
        Assert.False(vm.SelectAxis(SectionAxisDesignation.Y));
        Assert.False(vm.CanConfirm);
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.Throws<InvalidOperationException>(() => vm.ResultAxis);
        Assert.False(await vm.ConfirmAsync());
        Assert.False(await setup.ConfirmAsync());
        Assert.Same(original, setup.SelectedSection);
        Assert.True(vm.SelectAxis(SectionAxisDesignation.V));

        Assert.True(vm.RotateContour(-17));
        Assert.Null(vm.SelectedAxis);
        Assert.False(vm.CanConfirm);
        Assert.Equal(new[] { SectionAxisDesignation.Y, SectionAxisDesignation.Z }, vm.AvailableAxes.Select(a => a.Value));
        Assert.True(vm.Undo());
        Assert.Same(rotated, vm.Section);
        Assert.Equal(SectionAxisDesignation.V, vm.SelectedAxis);
        Assert.True(vm.Redo());
        Assert.Null(vm.SelectedAxis);
        Assert.True(vm.SelectAxis(SectionAxisDesignation.Z));
        Assert.True(await setup.ConfirmAsync());
        Assert.Equal(SectionAxisDesignation.Z, setup.BendingAxis);
        Assert.NotSame(original, setup.SelectedSection);
    }

    [Fact]
    public async Task EquivalentContourAxesStaySelectableAndNeverSupplyAFallback()
    {
        var disk = new ContourSectionDefinition(new SectionGeometry(new SectionContour(
            [new SectionArc(P(0, 0), P(.125, 0), P(.125, 0), ArcDirection.Counterclockwise)])));
        var preset = new SectionLibraryEntry("Disk", disk);
        var vm = new SectionDefinitionViewModel(library: new Library(preset));
        vm.SelectForm(SectionEditorType.Contour);
        vm.LoadPreset(preset);
        Assert.True(vm.AxesEquivalent);
        Assert.True(vm.RequiresAxisSelection);
        Assert.Equal(2, vm.AxisValues.Count);
        Assert.All(vm.AxisValues, row => Assert.True(row.IsSelectable));
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.False(await vm.ConfirmAsync());
        Assert.True(vm.SelectAxis(SectionAxisDesignation.Z));
        Assert.Equal(SectionAxisDesignation.Z, vm.ResultAxis);
        Assert.True(await vm.ConfirmAsync());
    }

    [Fact]
    public void RejectedRotationPreservesTheCurrentContourAxisPreviewAndRedo()
    {
        var original = new ContourSectionDefinition(new SectionGeometry(Rectangle(1, 2, 1, 1 + Math.ScaleB(1, -24))));
        var vm = new SectionDefinitionViewModel(initialState: new(original, SectionAxisDesignation.Y));
        Assert.True(vm.RotateContour(90));
        var quarter = vm.Section;
        Assert.True(vm.Undo());
        var preview = vm.Preview;
        var axes = vm.AvailableAxes.ToArray();
        Assert.Throws<ArgumentException>(() => original.Rotated(31));
        Assert.False(vm.RotateContour("31"));
        Assert.NotNull(vm.ContourError);
        Assert.Same(original, vm.Section);
        Assert.Same(preview, vm.Preview);
        Assert.Equal(axes, vm.AvailableAxes.ToArray());
        Assert.Equal(SectionAxisDesignation.Y, vm.SelectedAxis);
        Assert.True(vm.CanConfirm);
        Assert.False(vm.CanUndo);
        Assert.True(vm.CanRedo);
        Assert.True(vm.Redo());
        Assert.Same(quarter, vm.Section);
        Assert.Null(vm.ContourError);
    }

    private sealed class Library(SectionLibraryEntry entry) : ISectionDefinitionLibrary
    {
        public IReadOnlyList<SectionLibraryEntry> Entries { get; } = [entry];
        public bool CanSave => true;
        public string? Error => null;
        public bool ContainsName(string name) => entry.Name == name;
        public Task<string?> SaveAsync(SectionLibraryEntry newEntry) => Task.FromResult<string?>(null);
        public Task<string?> DeleteAsync(SectionLibraryEntry oldEntry) => Task.FromResult<string?>(null);
    }

    private static byte[] Bytes(JsonNode root) => Encoding.UTF8.GetBytes(root.ToJsonString());
}
