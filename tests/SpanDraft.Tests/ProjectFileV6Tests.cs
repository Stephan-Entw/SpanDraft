using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// Historical wire validation, migration to global bending and V8 roundtrips.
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
    public void TheCurrentWriteVersionIsNine() => Assert.Equal(9, ProjectFileCodec.Version);

    [Theory]
    [MemberData(nameof(HistoricalFixtures))]
    public void HistoricalFixturesMigrateAtLoadWithTheSameVerticalMechanics(string version, string name)
    {
        byte[] bytes = Fixture(version, name);
        var root = JsonNode.Parse(bytes)!;
        Assert.Equal(int.Parse(version[1..], CultureInfo.InvariantCulture), root["formatVersion"]!.GetValue<int>());
        var raw = ProjectFileCodec.ReadHistorical(bytes);
        var loaded = ProjectFileCodec.Deserialize(bytes);
        Assert.Equal(BeamMechanics.LegacyPlanar, raw.Document.Mechanics);
        Assert.Equal(BeamMechanics.GlobalBending, loaded.Document.Mechanics);
        Assert.Equal(WireAxes(root), raw.Document.Segments.Select(segment => SectionAxisWire.Write(segment.BendingAxis)));
        Assert.Equal(raw.Info, loaded.Info);
        Assert.Equal(raw.Document.Supports, loaded.Document.Supports);
        Assert.Equal(raw.Document.Loads, loaded.Document.Loads);
        Assert.Equal(raw.Document.DistributedLoads, loaded.Document.DistributedLoads);
        Assert.Equal(raw.Document.MomentReleases, loaded.Document.MomentReleases);
        foreach (var (oldSegment, newSegment) in raw.Document.Segments.Zip(loaded.Document.Segments))
        {
            Assert.Equal((oldSegment.Id, oldSegment.Length, ProjectFileCodec.MaterialToDto(oldSegment.Material), oldSegment.SectionDisplayName),
                (newSegment.Id, newSegment.Length, ProjectFileCodec.MaterialToDto(newSegment.Material), newSegment.SectionDisplayName));
            Assert.Equal(oldSegment.Section.Area, newSegment.Section.Area);
            if (newSegment.Section is IGeometricSectionDefinition geometry)
            {
                var installed = Assert.IsType<SegmentBending.InstalledGeometry>(newSegment.Bending);
                var tensor = InstalledSectionTensor.For(geometry, installed.Installation);
                Assert.True(tensor.IsDecoupled);
                Assert.Equal(Bits(oldSegment.Section.GetAxis(oldSegment.BendingAxis).SecondMomentOfArea.MetersToTheFourth),
                    Bits(tensor.VerticalSecondMoment.MetersToTheFourth));
            }
            else
                Assert.Equal(oldSegment.Bending, newSegment.Bending);
        }

        var original = BeamAnalysis.Analyze(raw.Document.ToBeamModel());
        var migrated = BeamAnalysis.Analyze(loaded.Document.ToBeamModel(), allowInstalledGeometry: true);
        Assert.True(original.IsSuccess == migrated.IsSuccess,
            $"{version}/{name}: old {original.Failure?.TechnicalMessage ?? "solved"}; new {migrated.Failure?.TechnicalMessage ?? "solved"}");
        Assert.Equal(original.Failure?.Code, migrated.Failure?.Code);
        if (original.Result is { } e)
        {
            var a = migrated.Result!;
            AssertNodeValuesAgreeWithinBounds(e.Solution, a.Solution);
            Assert.All(a.Solution.Nodes, n => Assert.Equal(0L, Bits(n.DisplacementY!.Value.Meters)));
        }

        byte[] saved = ProjectFileCodec.SerializeRecovery(loaded);
        Assert.Equal(ProjectFileCodec.Version, JsonNode.Parse(saved)!["formatVersion"]!.GetValue<int>());
        Assert.Equal(saved, ProjectFileCodec.SerializeRecovery(ProjectFileCodec.Deserialize(saved)));
    }

    // The planar reference path and the global path round differently (docs/SOLVER.md#migration-comparison).
    // Each certifies |value - exact| <= B for the same exact solution, so the two values differ by at most the sum of
    // their own bounds. The comparison is exact; there is no further tolerance.
    private static void AssertNodeValuesAgreeWithinBounds(BeamSolution original, BeamSolution migrated)
    {
        BendingResult planar = SolverKernel.Solve(BeamModelAdapter.Adapt(original.Beam));
        InstalledResult global = migrated.Beam.HasManualSection
            ? InstalledSolver.Solve(InstalledBeamModelAdapter.AdaptManualCompatible(migrated.Beam))
            : InstalledSolver.Solve(InstalledBeamModelAdapter.Adapt(migrated.Beam));
        Assert.Equal(original.Nodes.Select(n => Bits(n.Position.Meters)), migrated.Nodes.Select(n => Bits(n.Position.Meters)));
        Assert.Equal(original.Nodes.Count, planar.Stations.Length);
        Assert.Equal(migrated.Nodes.Count, global.Stations.Length);
        for (int i = 0; i < original.Nodes.Count; i++)
        {
            bool end = i == original.Nodes.Count - 1;
            BendingField p = (end ? planar.Stations[i].Left : planar.Stations[i].Right)!;
            CoupledOutputField g = (end ? global.Stations[i].Left : global.Stations[i].Right)!;
            AssertAgree(original.Nodes[i].TransverseDisplacement.Meters, p.Bending[0],
                migrated.Nodes[i].TransverseDisplacement.Meters, g[CoupledComponent.Wz]);
            AssertAgree(original.Nodes[i].RotationRadians, p.Bending[1],
                migrated.Nodes[i].RotationRadians, g[CoupledComponent.PsiZ]);
        }
    }

    private static void AssertAgree(double original, VerifiedOutput planar, double migrated, VerifiedOutput global)
    {
        // The bounds belong to exactly the values the product publishes.
        Assert.Equal(Bits(planar.Value), Bits(original));
        Assert.Equal(Bits(global.Value), Bits(migrated));
        CandidateFraction difference = (CandidateFraction.From(original) - CandidateFraction.From(migrated)).Abs();
        CandidateFraction bound = CandidateFraction.From(planar.VerifiedOutputBound) +
            CandidateFraction.From(global.VerifiedOutputBound);
        Assert.True(CandidateFraction.Compare(difference, bound) <= 0,
            $"|{original:R} - {migrated:R}| exceeds {planar.VerifiedOutputBound:R} + {global.VerifiedOutputBound:R}");
    }

    [Theory]
    [InlineData("-1", "0")]
    [InlineData("4", "0")]
    [InlineData("1", "-0")]
    [InlineData("1", "3.141592653589793")]
    [InlineData("1", "1e999")]
    public void V8RejectsInvalidInstallationParts(string turns, string offset)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(ProjectFileCodec.Deserialize(Fixture("V6", "installed-geometry"))))!;
        root["document"]!["installation"] = JsonNode.Parse(
            $$"""{"quarterTurns":{{turns}},"offsetRadians":{{offset}}}""");
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root)));
    }

    [Theory]
    [InlineData("mechanics")]
    [InlineData("installationAngleRadians")]
    [InlineData("bendingAxis")]
    [InlineData("missing quarterTurns")]
    [InlineData("missing offsetRadians")]
    public void V8RejectsMissingOrContradictoryBendingFields(string field)
    {
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(ProjectFileCodec.Deserialize(Fixture("V6", "installed-geometry"))))!;
        var document = root["document"]!.AsObject();
        switch (field)
        {
            case "mechanics":
            case "installationAngleRadians":
                document[field] = null;
                break;
            case "bendingAxis":
                document[field] = "y";
                break;
            default:
                document["installation"]!.AsObject().Remove(field["missing ".Length..]);
                break;
        }
        Assert.Throws<ProjectFormatException>(() => ProjectFileCodec.Deserialize(Bytes(root)));
    }

    [Fact]
    public void HistoricalVOrientationSurvivesCurrentProjectAndSetupRecoveryBytes()
    {
        var previous = JsonNode.Parse(Fixture("V6", "planar-geometric"))!;
        previous["document"]!["bendingAxis"] = "v";
        var project = ProjectFileCodec.Deserialize(Bytes(previous));
        var segment = project.Document.Segments[0];
        var installation = Assert.IsType<SegmentBending.InstalledGeometry>(segment.Bending).Installation;
        double phi = ((IGeometricSectionDefinition)segment.Section).GeometryProperties.PrincipalAxisAngleRadians;
        Assert.Equal((1, Bits(-phi)), (installation.QuarterTurns, Bits(installation.OffsetRadians)));
        byte[] current = ProjectFileCodec.Serialize(project);
        var reopened = ProjectFileCodec.Deserialize(current);
        Assert.Equal(segment.Bending, reopened.Document.Segments[0].Bending);
        Assert.Equal(current, ProjectFileCodec.Serialize(reopened));

        var oldDraft = new JsonObject
        {
            ["recoveryVersion"] = 4,
            ["writtenAtUtc"] = "2026-10-07T10:00:00Z",
            ["draft"] = new JsonObject
            {
                ["mechanics"] = "legacyPlanar",
                ["bendingAxis"] = "v",
                ["section"] = previous["document"]!["section"]!.DeepClone(),
                ["sectionDisplayName"] = "Angle V",
                ["furtherSegments"] = new JsonArray(new JsonObject { ["length"] = 1 })
            }
        };
        var migratedDraft = ProjectSetupRecovery.Decode(Bytes(oldDraft));
        Assert.Equal(segment.Bending, migratedDraft.Draft.Bending);
        Assert.Null(migratedDraft.Draft.Length);
        Assert.Null(migratedDraft.Draft.Material);
        Assert.Equal("Angle V", migratedDraft.Draft.SectionDisplayName);
        var empty = Assert.Single(migratedDraft.Draft.FurtherSegments!);
        Assert.Null(empty.Section);
        Assert.Null(empty.Material);
        byte[] currentDraft = ProjectSetupRecovery.Encode(migratedDraft);
        var wireDraft = JsonNode.Parse(currentDraft)!;
        Assert.Equal(5, wireDraft["recoveryVersion"]!.GetValue<int>());
        Assert.False(wireDraft["draft"]!.AsObject().ContainsKey("mechanics"));
        Assert.Null(wireDraft["draft"]!["furtherSegments"]![0]!["installation"]);
        var recovered = ProjectSetupRecovery.Decode(currentDraft);
        Assert.True(migratedDraft.Draft.ContentEquals(recovered.Draft));
        Assert.Equal(currentDraft, ProjectSetupRecovery.Encode(recovered));
    }

    [Fact]
    public void DirectHistoricalHollowSectionRetainsTheNormalizedContourInertia()
    {
        ProjectState old = State(1);
        var original = old.Document.Segments[0].Section;
        var solver = new SpanDraft.Solver.EulerBernoulliBeamSolver();
        Assert.Equal(BendingMode.PlanarAxis, solver.Solve(old.Document.ToBeamModel()).BendingMode);
        Assert.Equal(0x3EEA9257EB43B4BFL,
            Bits(original.GetAxis(SectionAxisDesignation.Y).SecondMomentOfArea.MetersToTheFourth));

        var migrated = ProjectFileCodec.MigrateToCurrent(old);
        var segment = migrated.Document.Segments[0];
        var geometry = Assert.IsType<SpanDraft.Core.Sections.Parametric.RectangularHollowSectionGeometry>(segment.Section);
        var installation = Assert.IsType<SegmentBending.InstalledGeometry>(segment.Bending).Installation;
        var tensor = InstalledSectionTensor.For(geometry, installation);
        Assert.True(tensor.IsDecoupled);
        Assert.Equal(SectionInstallation.Zero, installation);
        // Independently calculated from the represented inner and outer contour coordinates.
        Assert.Equal(0x3EEA9257EB43B4C2L, Bits(tensor.VerticalSecondMoment.MetersToTheFourth));
        Assert.Equal(migrated.Document.Segments[0].Bending,
            ProjectFileCodec.Deserialize(ProjectFileCodec.Serialize(migrated)).Document.Segments[0].Bending);
    }

    [Fact]
    public void HistoricalStrongAxisMigratesAndSolvesWithEngineering()
    {
        var root = JsonNode.Parse(Fixture("V6", "planar-geometric"))!;
        var document = root["document"]!.AsObject();
        document.Remove("furtherSegments");
        document["length"] = 1;
        document["pointLoads"]![0]!["position"] = 1;
        document["pointLoads"]![0]!["value"] = -Math.ScaleB(1, -830);
        document["bendingAxis"] = "z";
        document["section"] = new JsonObject { ["type"] = "rectangle", ["width"] = 1, ["height"] = Math.ScaleB(1, -100) };
        document["material"]!["youngsModulus"] = Math.ScaleB(1, -730);
        byte[] bytes = Bytes(root);
        var legacy = ProjectFileCodec.ReadHistorical(bytes);
        var migrated = ProjectFileCodec.Deserialize(bytes);
        var solver = new SpanDraft.Solver.EulerBernoulliBeamSolver();
        Assert.Equal(-4d, solver.Solve(legacy.Document.ToBeamModel()).Nodes[^1].TransverseDisplacement.Meters);
        var reopened = ProjectFileCodec.Deserialize(ProjectFileCodec.Serialize(migrated));
        Assert.Equal(BeamMechanics.GlobalBending, reopened.Document.Mechanics);
        var beam = reopened.Document.ToBeamModel();
        var solution = solver.Solve(beam);
        Assert.Equal(-4d, solution.Nodes[^1].TransverseDisplacement.Meters);
        var engineering = BeamAnalysis.Analyze(beam, allowInstalledGeometry: true);
        Assert.True(engineering.IsSuccess, engineering.Failure?.TechnicalMessage);
        Assert.True(engineering.Result!.Engineering.GoverningSegment.InstalledStress!.IsNonzeroStressProven);
        Assert.True(double.IsFinite(engineering.Result.Engineering.SafetyFactor));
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
        Assert.True(main.ReportCommand.CanExecute(null));
        main.EditProject();
        Assert.Equal(MainViewMode.ProjectSetup, main.Mode);
        Assert.False(main.ReportCommand.CanExecute(null));
        main.Setup.ShowSections();
        Assert.NotNull(main.Setup.Definition!.InstallationInput);
        Assert.True(await main.Setup.Definition.ConfirmAsync());
        Assert.True(await main.Setup.ConfirmAsync());
        Assert.Same(document, main.Session.CurrentRevision.State.Document);
        Assert.False(main.Session.IsDirty);
    }

    [Fact]
    public async Task ExplicitSaveOfCleanHistoricalVProjectPublishesTheCurrentVersionAndReopensExactly()
    {
        var root = JsonNode.Parse(Fixture("V6", "planar-geometric"))!;
        root["document"]!["bendingAxis"] = "v";
        byte[] original = Bytes(root);
        var files = new Files();
        var dialogs = new Dialogs();
        string path = TestPath("historical-v.spandraft");
        files.Data[path] = original;
        using (var main = new MainWindowViewModel(files: files, dialogs: dialogs, projectIdentities: Identities))
        {
            Assert.True(await main.OpenAsync(path));
            Assert.False(main.Session!.IsDirty);
            Assert.Empty(files.Writes);
            Assert.Equal(original, files.Data[path]);
            Assert.True(await main.SaveAsync());
            Assert.False(main.Session.IsDirty);
        }
        byte[] current = files.Data[path];
        Assert.Equal(ProjectFileCodec.Version, JsonNode.Parse(current)!["formatVersion"]!.GetValue<int>());
        using var reopened = new MainWindowViewModel(files: files, dialogs: dialogs, projectIdentities: Identities);
        Assert.True(await reopened.OpenAsync(path));
        Assert.False(reopened.Session!.IsDirty);
        Assert.True(reopened.Editor!.Presentation.IsSuccess);
        Assert.True(reopened.ReportCommand.CanExecute(null));
        Assert.Equal(current, ProjectFileCodec.Serialize(reopened.Session.CurrentRevision.State));
    }

    [Fact]
    public void ThePlanarGeometricFixtureMigratesAndRoundTripsDeterministically()
    {
        var loaded = ProjectFileCodec.Deserialize(Fixture("V6", "planar-geometric"));
        Assert.Equal(BeamMechanics.GlobalBending, loaded.Document.Mechanics);
        Assert.All(loaded.Document.Segments, s => Assert.IsType<SegmentBending.InstalledGeometry>(s.Bending));
        Assert.All(loaded.Document.Segments, s => Assert.IsAssignableFrom<IGeometricSectionDefinition>(s.Section));
        Assert.True(BeamAnalysis.Analyze(loaded.Document.ToBeamModel(), allowInstalledGeometry: true).IsSuccess);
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
        Assert.Equal(0.5235987755982988, written["document"]!["installation"]!["offsetRadians"]!.GetValue<double>());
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
        Assert.All(loaded.Document.Segments, s => Assert.Equal(BendingMode.InstalledGeometry, s.Mode));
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
        Assert.Equal(Bits(0.1), Bits(JsonNode.Parse(saved)!["document"]!["installation"]!["offsetRadians"]!.GetValue<double>()));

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
