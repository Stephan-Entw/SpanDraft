using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// Project format V6 stores exactly one bending representation per segment: <c>bendingAxis</c> (planar) or
/// <c>installationAngleRadians</c> (installed geometry). V1-V5 always load as planar.
/// </summary>
public sealed class ProjectFileV6Tests
{
    private static byte[] Fixture(string version, string name) => File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", version, name + ".spandraft"));
    private static byte[] Bytes(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString());
    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

    public static TheoryData<string, string> HistoricalFixtures()
    {
        var data = new TheoryData<string, string>();
        foreach (string version in new[] { "V1", "V2", "V3", "V4", "V5" })
        {
            string directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", version);
            if (!Directory.Exists(directory)) continue;
            foreach (string file in Directory.GetFiles(directory, "*.spandraft").Order(StringComparer.Ordinal))
                data.Add(version, Path.GetFileNameWithoutExtension(file));
        }
        return data;
    }

    // The axes a historical file names, in segment order, read independently of the codec.
    private static string[] WireAxes(JsonNode root)
    {
        var document = root["document"]!;
        return [document["bendingAxis"]?.GetValue<string>() ?? "y",
            .. (document["furtherSegments"]?.AsArray() ?? []).Select(s => s!["bendingAxis"]!.GetValue<string>())];
    }

    [Fact]
    public void TheCurrentWriteVersionIsSeven() => Assert.Equal(7, ProjectFileCodec.Version);

    [Theory]
    [MemberData(nameof(HistoricalFixtures))]
    public void EveryHistoricalFixtureLoadsPlanarWithItsOwnAxesAndUnchangedMechanics(string version, string name)
    {
        byte[] bytes = Fixture(version, name);
        var root = JsonNode.Parse(bytes)!;
        Assert.Equal(int.Parse(version[1..], CultureInfo.InvariantCulture), root["formatVersion"]!.GetValue<int>());
        var loaded = ProjectFileCodec.Deserialize(bytes);
        var document = loaded.Document;
        Assert.All(document.Segments, segment => Assert.IsType<SegmentBending.PlanarAxis>(segment.Bending));
        Assert.Equal(WireAxes(root), document.Segments.Select(segment => SectionAxisWire.Write(segment.BendingAxis)));
        Assert.Equal(BendingMode.PlanarAxis, document.BendingMode);

        // The loaded model equals one built independently through the legacy axis constructor, bit for bit.
        var model = document.ToBeamModel();
        var legacy = new BeamModel(model.Length, model.Segments.Select(s =>
                new BeamSegment(s.Start, s.End, s.Material, s.Section, s.BendingAxis)),
            model.Supports, model.Loads, model.MomentReleases);
        Assert.True(BeamModelMechanicalComparer.AreEquivalent(legacy, model));
        var (actual, expected) = (BeamAnalysis.Analyze(model), BeamAnalysis.Analyze(legacy));
        Assert.Equal(expected.IsSuccess, actual.IsSuccess);
        Assert.Equal(expected.Failure?.Code, actual.Failure?.Code);
        if (expected.Result is { } e)
        {
            var a = actual.Result!;
            Assert.Equal(Bits(e.Engineering.SafetyFactor), Bits(a.Engineering.SafetyFactor));
            Assert.Equal(e.Solution.Nodes.Select(n => (Bits(n.TransverseDisplacement.Meters), Bits(n.RotationRadians))),
                a.Solution.Nodes.Select(n => (Bits(n.TransverseDisplacement.Meters), Bits(n.RotationRadians))));
        }

        // Saving writes the current format with the same planar axes, no installation and the planar contract.
        var saved = JsonNode.Parse(ProjectFileCodec.SerializeRecovery(loaded))!;
        Assert.Equal(ProjectFileCodec.Version, saved["formatVersion"]!.GetValue<int>());
        Assert.Equal("legacyPlanar", saved["document"]!["mechanics"]!.GetValue<string>());
        Assert.Equal(WireAxes(root), WireAxes(saved));
        Assert.Null(saved["document"]!["installationAngleRadians"]);
    }

    [Fact]
    public async Task OpeningAnInstalledFixtureAndAcceptingUnchangedSetupPreserveTheProject()
    {
        var files = new Files();
        var dialogs = new Dialogs();
        using var main = new MainWindowViewModel(files: files, dialogs: dialogs, projectIdentities: Identities);
        var path = TestPath("installed.spandraft");
        byte[] original = Fixture("V6", "installed-geometry");
        files.Data[path] = original;
        dialogs.OpenPath = path;
        Assert.True(await main.OpenAsync());
        Assert.Empty(files.Writes);
        Assert.Equal(original, files.Data[path]);
        Assert.False(main.Session!.IsDirty);
        var document = main.Session.CurrentRevision.State.Document;
        Assert.Equal(BendingMode.InstalledGeometry, document.BendingMode);
        Assert.True(main.Editor!.Presentation.IsSuccess);
        Assert.False(main.ReportCommand.CanExecute(null));
        Assert.False(await main.ReportAsync());
        main.EditProject();
        Assert.Equal(MainViewMode.ProjectSetup, main.Mode);
        main.Setup.ShowSections();
        Assert.NotNull(main.Setup.Definition!.InstallationInput);
        Assert.True(await main.Setup.Definition.ConfirmAsync());
        Assert.True(await main.Setup.ConfirmAsync());
        Assert.Same(document, main.Session.CurrentRevision.State.Document);
        Assert.False(main.Session.IsDirty);
    }

    [Fact]
    public void ThePlanarGeometricFixtureLoadsPlanarAndRoundTripsDeterministically()
    {
        var loaded = ProjectFileCodec.Deserialize(Fixture("V6", "planar-geometric"));
        Assert.Equal([new SegmentBending.PlanarAxis(SectionAxisDesignation.U), new SegmentBending.PlanarAxis(SectionAxisDesignation.Z)],
            loaded.Document.Segments.Select(s => s.Bending));
        Assert.All(loaded.Document.Segments, s => Assert.IsAssignableFrom<IGeometricSectionDefinition>(s.Section));
        Assert.True(BeamAnalysis.Analyze(loaded.Document.ToBeamModel()).IsSuccess);
        AssertDeterministicRoundTrip(loaded);
    }

    [Fact]
    public void TheInstalledFixtureLoadsItsExactAnglesAndRoundTripsDeterministically()
    {
        var loaded = ProjectFileCodec.Deserialize(Fixture("V6", "installed-geometry"));
        Assert.Equal([0.5235987755982988, Math.PI / 2], loaded.Document.Segments.Select(s =>
            ((SegmentBending.InstalledGeometry)s.Bending).Installation.Radians));
        var outcome = BeamAnalysis.Analyze(loaded.Document.ToBeamModel());
        Assert.Equal(BeamAnalysisFailureCode.InvalidModel, outcome.Failure!.Code);
        var written = AssertDeterministicRoundTrip(loaded);
        Assert.Null(written["document"]!["bendingAxis"]);
        Assert.Equal(0.5235987755982988, written["document"]!["installationAngleRadians"]!.GetValue<double>());
        Assert.Null(written["document"]!["furtherSegments"]![0]!["bendingAxis"]);
    }

    private static JsonNode AssertDeterministicRoundTrip(ProjectState loaded)
    {
        byte[] first = ProjectFileCodec.Serialize(loaded);
        var again = ProjectFileCodec.Deserialize(first);
        Assert.True(loaded.ContentEquals(again));
        Assert.Equal(first, ProjectFileCodec.Serialize(again));
        return JsonNode.Parse(first)!;
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(-3.1415926535897927)]
    [InlineData(3.141592653589793)]
    [InlineData(5e-324)]
    [InlineData(-1.2345678901234567)]
    [InlineData(2.718281828459045)]
    public void AnArbitraryCanonicalAngleRoundTripsBitForBit(double radians)
    {
        var root = JsonNode.Parse(Fixture("V6", "installed-geometry"))!;
        root["document"]!["installationAngleRadians"] = radians;
        var loaded = ProjectFileCodec.Deserialize(Bytes(root));
        var written = ProjectFileCodec.Serialize(loaded);
        double read = ((SegmentBending.InstalledGeometry)ProjectFileCodec.Deserialize(written).Document.Segments[0].Bending)
            .Installation.Radians;
        Assert.Equal(Bits(radians), Bits(read));
    }

    public static TheoryData<string> InvalidBendingEdits => ["both", "neither", "nullAxis", "minusZero", "minusPi",
        "abovePi", "huge", "string", "manualSection", "mixed", "furtherBoth", "furtherNeither"];

    [Theory]
    [MemberData(nameof(InvalidBendingEdits))]
    public void InvalidBendingRepresentationsAreRejected(string edit)
    {
        var root = JsonNode.Parse(Fixture("V6", "installed-geometry"))!;
        var document = root["document"]!.AsObject();
        var further = document["furtherSegments"]![0]!.AsObject();
        switch (edit)
        {
            case "both": document["bendingAxis"] = "y"; break;
            case "neither": document.Remove("installationAngleRadians"); break;
            case "nullAxis": document.Remove("installationAngleRadians"); document["bendingAxis"] = null; break;
            case "minusZero": document["installationAngleRadians"] = JsonNode.Parse("-0.0"); break;
            case "minusPi": document["installationAngleRadians"] = -Math.PI; break;
            case "abovePi": document["installationAngleRadians"] = 3.2; break;
            case "huge": document["installationAngleRadians"] = JsonNode.Parse("1e999"); break;
            case "string": document["installationAngleRadians"] = "0.5"; break;
            case "manualSection":
                document["section"] = JsonNode.Parse("""
                    {"type":"manual","area":0.01,"axes":[{"designation":"y","secondMomentOfArea":1e-5,"sectionModulus":1e-4}]}
                    """);
                break;
            case "mixed": further.Remove("installationAngleRadians"); further["bendingAxis"] = "y"; break;
            case "furtherBoth": further["bendingAxis"] = "y"; break;
            case "furtherNeither": further.Remove("installationAngleRadians"); break;
        }
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root)));
    }

    [Fact]
    public void AManualSectionIsValidAsAPlanarAxisInVersionSix()
    {
        var root = JsonNode.Parse(Fixture("V6", "planar-geometric"))!;
        root["document"]!["section"] = JsonNode.Parse("""
            {"type":"manual","area":0.01,"axes":[{"designation":"u","secondMomentOfArea":1e-5,"sectionModulus":1e-4}]}
            """);
        var loaded = ProjectFileCodec.Deserialize(Bytes(root));
        Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.U), loaded.Document.Segments[0].Bending);
    }

    [Fact]
    public void AVersionFiveFileNeverReadsAnInstallationAndNeedsItsAxis()
    {
        var root = JsonNode.Parse(Fixture("V5", "segments"))!;
        // V5 does not know the field; it stays an ignored unknown field and the segment stays planar.
        root["document"]!["installationAngleRadians"] = 0.5;
        var loaded = ProjectFileCodec.Deserialize(Bytes(root));
        Assert.All(loaded.Document.Segments, s => Assert.Equal(BendingMode.PlanarAxis, s.Mode));
        root["document"]!.AsObject().Remove("bendingAxis");
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root)));
    }

    [Fact]
    public void VersionFiveAndSixAreDispatchedByTheirOwnLiteralVersions()
    {
        var five = JsonNode.Parse(Fixture("V5", "segments"))!;
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.FromDto(
            System.Text.Json.JsonSerializer.Deserialize<ProjectFileV5>(Bytes(five), ProjectFileCodec.JsonOptions)! with { FormatVersion = 6 }));
        var six = JsonNode.Parse(Fixture("V6", "planar-geometric"))!;
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.FromDto(
            System.Text.Json.JsonSerializer.Deserialize<ProjectFileV6>(Bytes(six), ProjectFileCodec.JsonOptions)! with { FormatVersion = 5 }));
        six["formatVersion"] = ProjectFileCodec.Version + 1;
        Assert.True(Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(six))).IsNewerVersion);
    }

    [Fact]
    public async Task AnExtremelyThinInstalledRectangleSavesReopensRecoversAndAnalyzesWithoutChange()
    {
        // Real product geometry with I1 / I2 = 1e18 at a general installation. Its rounded global components are not
        // positive definite, which made a saved, editor-valid project unreadable before the principal representation.
        var root = JsonNode.Parse(Fixture("V6", "installed-geometry"))!;
        root["document"]!["section"] = JsonNode.Parse("""{"type":"rectangle","width":1,"height":1e-9}""");
        root["document"]!["installationAngleRadians"] = 0.1;
        var loaded = ProjectFileCodec.Deserialize(Bytes(root));
        var segment = loaded.Document.Segments[0];
        var section = Assert.IsAssignableFrom<IGeometricSectionDefinition>(segment.Section);
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(0.1)), segment.Bending);

        var tensor = loaded.Document.ToBeamModel().Segments[0].InstalledTensor;
        Assert.False(tensor.IsDecoupled);
        // Iz = h b^3 / 12 about the width along y is the larger moment; both are taken over exactly.
        Assert.Equal(section.GetAxis(SectionAxisDesignation.Z).SecondMomentOfArea, tensor.I1);
        Assert.Equal(section.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea, tensor.I2);

        byte[] saved = ProjectFileCodec.Serialize(loaded);
        var reopened = ProjectFileCodec.Deserialize(saved);
        Assert.True(loaded.ContentEquals(reopened));
        Assert.Equal(segment.Bending, reopened.Document.Segments[0].Bending);
        Assert.Equal(BendingMode.InstalledGeometry, reopened.Document.BendingMode);
        Assert.Equal(tensor, reopened.Document.ToBeamModel().Segments[0].InstalledTensor);
        Assert.Equal(Bits(0.1), Bits(JsonNode.Parse(saved)!["document"]!["installationAngleRadians"]!.GetValue<double>()));

        var recovery = new ProjectRecovery(new TestRecoveryStorage(), RecoverySlot.Project(RecoveryId.New()));
        await recovery.FlushAsync(reopened, null);
        var restored = (await recovery.ReadAsync())!.State;
        Assert.True(reopened.ContentEquals(restored));
        Assert.Equal(tensor, restored.Document.ToBeamModel().Segments[0].InstalledTensor);

        // The analysis reports the installed-mode limitation instead of failing.
        var outcome = BeamAnalysis.Analyze(restored.Document.ToBeamModel());
        Assert.Equal(BeamAnalysisFailureCode.InvalidModel, outcome.Failure!.Code);
    }

    [Fact]
    public async Task ProjectRecoveryKeepsTheEnvelopeVersionAndPreservesEveryBendingDefinition()
    {
        foreach (string name in new[] { "installed-geometry", "planar-geometric" })
        {
            var recovery = new ProjectRecovery(new TestRecoveryStorage(), RecoverySlot.Project(RecoveryId.New()));
            var state = ProjectFileCodec.Deserialize(Fixture("V6", name));
            await recovery.FlushAsync(state, null);
            var restored = (await recovery.ReadAsync())!.State;
            Assert.True(state.ContentEquals(restored));
            Assert.Equal(state.Document.Segments.Select(s => s.Bending), restored.Document.Segments.Select(s => s.Bending));
        }
    }
}
