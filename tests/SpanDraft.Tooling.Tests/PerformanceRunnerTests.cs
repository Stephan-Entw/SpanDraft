using System.Reflection;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Solver;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using SpanDraft.Analysis;
using SpanDraft.Desktop.Diagnostics;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Performance;
using Xunit;

namespace SpanDraft.Tests;

public sealed class PerformanceRunnerTests
{
    private static InteractionPerformanceEntry Entry(int scale = 1) => new(DateTimeOffset.UnixEpoch,
        InteractionAction.PointForce, TimeSpan.FromMilliseconds(scale), TimeSpan.FromMilliseconds(2 * scale),
        TimeSpan.FromMilliseconds(3 * scale), TimeSpan.FromMilliseconds(4 * scale), TimeSpan.FromMilliseconds(10 * scale));

    private sealed class Frames : IInteractionFrameProbe
    {
        public Task<long?> ObserveNextFrameAsync(TimeProvider clock, CancellationToken cancellationToken) => Task.FromResult<long?>(clock.GetTimestamp());
    }

    [Theory]
    [InlineData("small", "813fcdcb6163c070d2318002a055b596c090738a0326b86682a8942ebe0b3c9a")]
    [InlineData("typical", "aa8414ff0ac05418a379d64266afced9c2d5f39016ce206a7380457223e3a2f2")]
    [InlineData("large", "603e9c3013778fdf7b5c1a56553896a0ab5080fe2a4843f14c9efadd1db2ee25")]
    public void ReferenceInputSnapshotsCannotSilentlyChangeWithinTheProtocol(string scenario, string expected)
    {
        // The performance inputs remain frozen. Project V8 and later omit the mechanics field and express
        // the old Y axis as the exact zero installation. V9 only adds optional entity notes, which the
        // scenarios do not have. V10 relaxes metadata requirements only, and
        // V11 adds contour sections. Verify the rest against the V7 fingerprint.
        var root = JsonNode.Parse(ProjectFileCodec.Serialize(ReferenceScenarios.Create(scenario)))!.AsObject();
        Assert.Equal(11, root["formatVersion"]!.GetValue<int>());
        Assert.DoesNotContain("\"note\"", root.ToJsonString());
        root["formatVersion"] = 7;
        var document = root["document"]!.AsObject();
        document.Insert(0, "mechanics", "legacyPlanar");
        foreach (var section in (document["furtherSegments"]?.AsArray() ?? []).Prepend(document))
        {
            var segment = section!.AsObject();
            var installation = segment["installation"]!;
            Assert.Equal(0, installation["quarterTurns"]!.GetValue<int>());
            Assert.Equal(0d, installation["offsetRadians"]!.GetValue<double>());
            int index = segment.IndexOf("installation");
            segment.RemoveAt(index);
            segment.Insert(index, "bendingAxis", "y");
        }
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(root, ProjectFileCodec.JsonOptions);
        string actual = Convert.ToHexStringLower(SHA256.HashData(json));
        Assert.True(expected == actual, scenario + ": " + actual);
    }

    [Theory]
    [InlineData("small", 1, 2, 1, 0, 1)]
    [InlineData("typical", 4, 5, 4, 2, 4)]
    [InlineData("large", 14, 15, 20, 2, 4)]
    public void ReferenceProjectsAreDeterministicValidAndFrozen(string id, int segments, int supports, int forces, int moments, int distributed)
    {
        var first = ReferenceScenarios.Create(id); var second = ReferenceScenarios.Create(id);
        Assert.True(first.ContentEquals(second));
        Assert.Equal(ProjectFileCodec.Serialize(first), ProjectFileCodec.Serialize(second));
        var doc = first.Document;
        Assert.Equal(segments, doc.Segments.Count); Assert.Equal(supports, doc.Supports.Count);
        Assert.Equal(forces, doc.Loads.Count(l => l.Kind == PointLoadKind.Force));
        Assert.Equal(moments, doc.Loads.Count(l => l.Kind == PointLoadKind.Moment)); Assert.Equal(distributed, doc.DistributedLoads.Count);
        Assert.Equal(id == "small" ? 6 : id == "typical" ? 12 : 14, doc.Length.Meters);
        Assert.Equal(-10000, doc.Loads.First(l => l.Kind == PointLoadKind.Force).Value);
        Assert.Equal(-2000, doc.DistributedLoads[0].StartIntensity.NewtonsPerMeter);
        Assert.True(BeamAnalysis.Analyze(doc.ToBeamModel(), allowInstalledGeometry: true).IsSuccess);
    }

    public static IEnumerable<object[]> Scenarios() => ReferenceScenarios.Ids.Select(id => new object[] { id });

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task EveryReferenceActionAndUndoRestoreTheSameStateAndBoundedHistory(string scenario)
    {
        var reference = ReferenceScenarios.Create(scenario);
        var files = new MemoryProjectStore(); var recorder = new InteractionPerformance(new Frames());
        var main = new MainWindowViewModel(files: files, performance: recorder, projectIdentities: ProjectTestSupport.Identities);
        string path = Path.Combine(Path.GetTempPath(), "SpanDraft-performance-test.spandraft");
        await files.WriteAtomicAsync(path, ProjectFileCodec.Serialize(reference), TestContext.Current.CancellationToken);
        foreach (var (_, action) in ReferenceProtocol.Select(2, scenario))
        {
            Assert.True(await main.OpenAsync(path));
            ReferenceActions.AssertReference(main, reference, false);
            ProjectState? changed = null;
            for (int i = 0; i < 4; i++)
            {
                ReferenceActions.AssertReference(main, reference, i > 0);
                int terminal = 0; InteractionPerformanceEntry? sample = null;
                void Finished(InteractionPerformanceEntry? entry) { terminal++; sample = entry; }
                recorder.MeasurementFinished += Finished;
                var commit = await ReferenceActions.Prepare(main, action);
                Assert.True(reference.ContentEquals(main.Session!.CurrentRevision.State));
                Assert.Empty(main.Session.UndoHistory);
                Assert.True(await commit());
                recorder.MeasurementFinished -= Finished;
                Assert.Equal(1, terminal); Assert.NotNull(sample); Assert.Equal(ReferenceActions.Kind(action), sample.Action);
                Assert.Single(main.Session!.UndoHistory); Assert.Empty(main.Session.RedoHistory);
                Assert.True(main.Editor!.Presentation.IsSuccess);
                Assert.False(BeamModelMechanicalComparer.AreEquivalent(reference.Document.ToBeamModel(),
                    main.Session.CurrentRevision.State.Document.ToBeamModel()));
                Assert.Equal(scenario.EndsWith("-coupled", StringComparison.Ordinal) || action == ReferenceProtocol.Angle,
                    HasLateralDisplacement(main.Editor.Presentation.Result!.Solution));
                if (action == ReferenceProtocol.Angle)
                {
                    var editorSegment = main.Session.CurrentRevision.State.Document.Segments[0];
                    var installed = Assert.IsType<SegmentBending.InstalledGeometry>(editorSegment.Bending);
                    double radians = scenario.EndsWith("-coupled", StringComparison.Ordinal) ? Math.PI / 4 : Math.PI / 6;
                    Assert.Equal(SectionInstallation.FromRadians(radians), installed.Installation);
                }
                if (changed is null) changed = main.Session.CurrentRevision.State;
                else Assert.True(changed.ContentEquals(main.Session.CurrentRevision.State));
                Assert.Equal(reference.Document.Loads.Count, changed.Document.Loads.Count);
                Assert.Equal(reference.Document.Supports.Count, changed.Document.Supports.Count);
                Assert.Equal(reference.Document.Segments.Count, changed.Document.Segments.Count);
                Assert.True(main.Undo());
                ReferenceActions.AssertReference(main, reference, true);
                Assert.False(main.Session.IsDirty);
            }
            Assert.True(await main.CloseProjectAsync());
        }
    }

    [Theory]
    [InlineData("small-coupled")] [InlineData("typical-coupled")] [InlineData("large-coupled")]
    [InlineData("small-manual")] [InlineData("typical-mixed")] [InlineData("large-mixed")]
    public void VariantsPreserveInputsAndUseTheExpectedMechanicalPath(string scenario)
    {
        var original = ReferenceScenarios.Create(scenario.Split('-')[0]);
        var variant = ReferenceScenarios.Create(scenario);
        Assert.Equal(ProjectFileCodec.Serialize(variant), ProjectFileCodec.Serialize(ReferenceScenarios.Create(scenario)));
        var doc = variant.Document;
        Assert.Equal(BeamMechanics.GlobalBending, doc.Mechanics);
        Assert.Equal(original.Document.Supports.ToArray(), doc.Supports.ToArray());
        Assert.Equal(original.Document.Loads.ToArray(), doc.Loads.ToArray());
        Assert.Equal(original.Document.DistributedLoads.ToArray(), doc.DistributedLoads.ToArray());
        Assert.Equal(original.Document.Segments.Count, doc.Segments.Count);
        bool coupled = scenario.EndsWith("-coupled", StringComparison.Ordinal);
        for (int i = 0; i < doc.Segments.Count; i++)
        {
            var source = original.Document.Segments[i];
            var segment = doc.Segments[i];
            Assert.Equal((source.Id, source.Length), (segment.Id, segment.Length));
            Assert.True(ProjectState.MaterialContentEquals(source.Material, segment.Material));
            if (!coupled && i % 2 == 0)
            {
                var manual = Assert.IsType<ManualSectionDefinition>(segment.Section);
                Assert.Equal(source.Section.Area, manual.Area);
                var expectedAxis = source.Section.GetAxis(SectionAxisDesignation.Y);
                var actualAxis = Assert.Single(manual.Axes);
                Assert.Equal(expectedAxis.SecondMomentOfArea, actualAxis.SecondMomentOfArea);
                Assert.Equal(expectedAxis.PositiveSectionModulus, actualAxis.PositiveSectionModulus);
                Assert.Equal(actualAxis.PositiveSectionModulus, actualAxis.NegativeSectionModulus);
                Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.Y), segment.Bending);
            }
            else
            {
                var geometry = Assert.IsAssignableFrom<IGeometricSectionDefinition>(segment.Section);
                Assert.True(ProjectState.SectionContentEquals(source.Section, segment.Section));
                var installed = Assert.IsType<SegmentBending.InstalledGeometry>(segment.Bending);
                Assert.Equal(coupled ? SectionInstallation.FromRadians(.4 + .05 * (i % 3)) : SectionInstallation.Zero,
                    installed.Installation);
                Assert.Equal(!coupled, InstalledSectionTensor.For(geometry, installed.Installation).IsDecoupled);
            }
        }

        // Reuse the solver's existing test hook without exposing it through the production API.
        var diagnostics = typeof(BeamSolution).Assembly.GetType("SpanDraft.Solver.Kernel.InstalledSolverDiagnostics")!;
        var entries = diagnostics.GetProperty("PathEntries", BindingFlags.Static | BindingFlags.NonPublic)!;
        var before = ((int Scalar, int Coupled))entries.GetValue(null)!;
        var analysis = BeamAnalysis.Analyze(doc.ToBeamModel(), allowInstalledGeometry: true);
        Assert.True(analysis.IsSuccess);
        Assert.Equal(coupled ? (before.Scalar, before.Coupled + 1) : (before.Scalar + 1, before.Coupled),
            ((int, int))entries.GetValue(null)!);
        var solution = analysis.Result!.Solution;
        Assert.Equal(coupled, HasLateralDisplacement(solution));
        if (coupled) return;

        var baseline = new EulerBernoulliBeamSolver().Solve(original.Document.ToBeamModel());
        Assert.Equal(baseline.Nodes.Count, solution.Nodes.Count);
        foreach (var (expected, actual) in baseline.Nodes.Zip(solution.Nodes))
        {
            Assert.Equal(expected.Position, actual.Position);
            Assert.Equal(expected.DisplacementZ, actual.DisplacementZ);
            Assert.Equal(expected.SlopeZ, actual.SlopeZ);
            Assert.Equal(expected.ReactionForceZ, actual.ReactionForceZ);
            Assert.Equal(0d, actual.DisplacementY!.Value.Meters);
            Assert.Equal(0d, actual.SlopeY!.Value);
            foreach (var side in new[] { EvaluationSide.Left, EvaluationSide.Right })
            {
                if ((actual.Position.Meters == 0 && side == EvaluationSide.Left)
                    || (actual.Position == doc.Length && side == EvaluationSide.Right)) continue;
                var field = solution.EvaluateAt(actual.Position, side);
                var originalField = baseline.EvaluateAt(actual.Position, side);
                Assert.Equal(originalField.ShearForceZ, field.ShearForceZ);
                Assert.Equal(originalField.BendingMomentY, field.BendingMomentY);
                Assert.Equal(0d, field.ShearForceY!.Value.Newtons);
                Assert.Equal(0d, field.BendingMomentZ!.Value.NewtonMeters);
            }
        }
    }

    private static bool HasLateralDisplacement(BeamSolution result)
    {
        var lateral = result.LateralExtrema!;
        return lateral.MinimumTransverseDisplacement.Value.Meters != 0
            || lateral.MaximumTransverseDisplacement.Value.Meters != 0;
    }

    [Fact]
    public async Task WarmupPrimingAndResetAreExcludedAndDiscardsAreSeparate()
    {
        InteractionPerformanceEntry?[] attempts = [Entry(99), Entry(100), Entry(1), null, Entry(3)];
        int measures = 0, resets = 0;
        var result = await MeasurementLoop.RunAsync("small", ReferenceActions.Ids[0], 1, 3,
            () => Task.FromResult(attempts[measures++]),
            () => { resets++; return Task.FromResult<InteractionPerformanceEntry?>(null); });
        Assert.Equal(5, measures); Assert.Equal(5, resets);
        Assert.Equal(2, result.ValidSampleCount); Assert.Equal(1, result.DiscardedSampleCount);
        Assert.Equal(0, result.WarmupDiscardedCount); Assert.Equal(5, result.PreparationDiscardedCount);
        Assert.Equal(new[] { 10m, 30m }, result.Samples.Select(s => s.Total));
        Assert.Equal(new Statistics(10, 20, 30, 30), result.Statistics[Phase.Total]);
    }

    [Fact]
    public async Task ANewAttemptWaitsForThePreviousTerminalOutcomeAndReset()
    {
        var pending = new TaskCompletionSource<InteractionPerformanceEntry?>();
        var reset = new TaskCompletionSource<InteractionPerformanceEntry?>();
        int attempts = 0, resets = 0;
        var run = MeasurementLoop.RunAsync("small", ReferenceActions.Ids[0], 0, 1,
            () => ++attempts == 1 ? pending.Task : Task.FromResult<InteractionPerformanceEntry?>(Entry()),
            () => ++resets == 1 ? reset.Task : Task.FromResult<InteractionPerformanceEntry?>(Entry()));
        Assert.Equal(1, attempts); Assert.Equal(0, resets); Assert.False(run.IsCompleted);
        pending.SetResult(null);
        Assert.Equal(1, attempts); Assert.Equal(1, resets); Assert.False(run.IsCompleted);
        reset.SetResult(Entry());
        var result = await run;
        Assert.Equal(2, attempts); Assert.Equal(2, resets); Assert.Single(result.Samples);
    }

    [Fact]
    public async Task AllDiscardedSamplesRemainAValidResultWithoutTimingValues()
    {
        var result = await MeasurementLoop.RunAsync("small", ReferenceActions.Ids[0], 2, 3,
            () => Task.FromResult<InteractionPerformanceEntry?>(null), () => Task.FromResult<InteractionPerformanceEntry?>(null));
        Assert.Empty(result.Samples); Assert.Equal(3, result.DiscardedSampleCount); Assert.Equal(2, result.WarmupDiscardedCount);
        Assert.All(result.Statistics.Values, Assert.Null);
    }

    [Fact]
    public void StatisticsDefineMedianNearestRankP95AndExtremaWithoutDroppingOutliers()
    {
        Assert.Null(Statistics.Calculate([]));
        Assert.Equal(new Statistics(7, 7, 7, 7), Statistics.Calculate([7]));
        Assert.Equal(new Statistics(1, 2.5m, 4, 4), Statistics.Calculate([4, 1, 3, 2]));
        Assert.Equal(new Statistics(1, 10.5m, 19, 20), Statistics.Calculate(Enumerable.Range(1, 20).Select(i => (decimal)i)));
        Assert.Equal(48, Statistics.Calculate(Enumerable.Range(1, 50).Select(i => (decimal)i))!.P95);
        Assert.Equal(new Statistics(1, 2, 10000, 10000), Statistics.Calculate([1, 2, 10000]));
    }

    internal static RunFile Run(int scale = 1)
    {
        var samples = new[] { PhaseValues.From(Entry(scale)) };
        return new(1, 1, "milliseconds", "1.1.0", new(new string('a', 40), false), DateTimeOffset.UnixEpoch,
            new("Test OS", "Arm64", ".NET 10", 1, 1300, 800, 1920, 1080, null, null, "en-US", "en-US", "StructuralEngineering"),
            new("small", 0, 1, "undo-to-reference"), ReferenceActions.Ids.Select(a => ActionResult.Create("small", a, samples, 0, 0, 0)).ToArray());
    }

    [Fact]
    public void JsonRoundtripPreservesExactPhasesProtocolAndUnknownProvenance()
    {
        var run = Run() with { Build = new(null, null) };
        byte[] first = RunFiles.Serialize(run);
        var restored = RunFiles.Deserialize(first);
        Assert.Equal(first, RunFiles.Serialize(restored));
        Assert.Equal(1, restored.SchemaVersion); Assert.Equal(1, restored.ProtocolVersion);
        Assert.Equal("en-US", restored.Environment.UiCulture); Assert.Equal("en-US", restored.Environment.FormattingCulture);
        Assert.Equal("StructuralEngineering", restored.Environment.UnitProfile);
        Assert.Null(restored.Build.Revision); Assert.Null(restored.Build.Dirty);
        string json = Encoding.UTF8.GetString(first);
        Assert.DoesNotContain(".spandraft", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("userName", json); Assert.DoesNotContain("hostname", json); Assert.DoesNotContain("filePath", json);
    }

    [Theory]
    [InlineData("schema")] [InlineData("protocol")] [InlineData("missing")] [InlineData("nullEnvironment")]
    [InlineData("counts")] [InlineData("negative")] [InlineData("total")] [InlineData("stats")]
    [InlineData("duplicate")] [InlineData("extraContent")] [InlineData("revision")] [InlineData("missingPhase")]
    [InlineData("durationRange")] [InlineData("durationPrecision")]
    public void InvalidAndIncompatibleFilesAreRejected(string invalid)
    {
        var node = JsonNode.Parse(RunFiles.Serialize(Run()))!;
        switch (invalid)
        {
            case "schema": node["schemaVersion"] = 2; break;
            case "protocol": node["protocolVersion"] = 3; break;
            case "missing": node.AsObject().Remove("startedAtUtc"); break;
            case "nullEnvironment": node["environment"] = null; break;
            case "counts": node["results"]![0]!["validSampleCount"] = 50; break;
            case "negative": node["results"]![0]!["samples"]![0]!["analysis"] = -1; break;
            case "total": node["results"]![0]!["samples"]![0]!["total"] = 20; break;
            case "stats": node["results"]![0]!["statistics"]!["Total"]!["median"] = 99; break;
            case "duplicate": node["results"]![1]!["actionId"] = ReferenceActions.Ids[0]; break;
            case "extraContent": node["project"] = "private data"; break;
            case "revision": node["build"]!["revision"] = "not a commit"; break;
            case "durationRange": node["results"]![0]!["samples"]![0]!["analysis"] = decimal.MaxValue; break;
            case "durationPrecision": node["results"]![0]!["samples"]![0]!["analysis"] = .00001m; break;
            default: node["results"]![0]!["statistics"]!.AsObject().Remove("UI"); break;
        }
        var error = Record.Exception(() => RunFiles.Deserialize(Encoding.UTF8.GetBytes(node.ToJsonString())));
        Assert.True(error is JsonException or InvalidDataException, error?.ToString() ?? "Invalid file was accepted.");
    }

    [Fact]
    public void ProtocolTwoValidatesItsExactCatalogAndComparesOnlySharedReferences()
    {
        var original = Run();
        var result = original.Results[0];
        var current = original with
        {
            ProtocolVersion = 2,
            Configuration = original.Configuration with { Scenario = "all" },
            Results = ReferenceProtocol.Select(2, "all").Select(pair =>
                result with { ScenarioId = pair.Scenario, ActionId = pair.Action }).ToArray()
        };
        Assert.Equal(31, current.Results.Length);
        Assert.Equal(4, current.Results.Count(r => r.ActionId == ReferenceProtocol.Angle));
        Assert.Equal(31, RunFiles.Deserialize(RunFiles.Serialize(current)).Results.Length);
        Assert.Throws<InvalidDataException>(() => RunFiles.Validate(current with { Results = current.Results[..^1] }));
        Assert.Throws<InvalidDataException>(() => RunFiles.Validate(current with { Results = [..current.Results[..^1],
            result with { ScenarioId = "large-coupled", ActionId = ReferenceProtocol.Angle }] }));
        var filtered = current with
        {
            Configuration = current.Configuration with { Action = ReferenceProtocol.Angle },
            Results = current.Results.Where(r => r.ActionId == ReferenceProtocol.Angle).ToArray()
        };
        Assert.Equal(4, RunFiles.Deserialize(RunFiles.Serialize(filtered)).Results.Length);
        using var output = new StringWriter();
        Comparison.Write(original, current, output);
        Assert.Contains("Measurement protocol differs (1 -> 2)", output.ToString());
        Assert.Contains("small/point-force-value Total |", output.ToString());
        Assert.Contains("small/section-installation-angle: present in only one run", output.ToString());
        Assert.DoesNotContain("small/section-installation-angle Total |", output.ToString());
    }

    [Fact]
    public void CompareShowsDeltasInBothDirectionsAndNoPerformanceVerdict()
    {
        using var output = new StringWriter(); Comparison.Write(Run(), Run(2), output);
        Assert.Contains("10 20 10 100%", output.ToString());
        output.GetStringBuilder().Clear(); Comparison.Write(Run(2), Run(), output);
        Assert.Contains("20 10 -10 -50%", output.ToString());
        output.GetStringBuilder().Clear(); Comparison.Write(Run(), Run(), output);
        Assert.Contains("10 10 0 0%", output.ToString());
        Assert.DoesNotContain("PASS", output.ToString()); Assert.DoesNotContain("FAIL", output.ToString());
        Assert.Null(Comparison.Percent(0, 1)); Assert.Equal(0, Comparison.Percent(0, 0));
        Assert.True(Comparison.Percent(.0001m, TimeSpan.MaxValue.Ticks / 10000m) > 0);
    }

    [Fact]
    public void CompareWarnsAboutEnvironmentAndUnknownOrDirtyBuildsWithoutRejectingThem()
    {
        var baseline = Run();
        var current = Run() with { Build = new(null, true), Environment = Run().Environment with
        { OperatingSystem = "Another OS", Architecture = "X64", DotNetVersion = ".NET 11", RenderScaling = 2,
            RefreshRateHz = 144, EnvironmentId = "reference-b", UiCulture = "de-DE", FormattingCulture = "de-DE", UnitProfile = "MechanicalEngineering" } };
        using var output = new StringWriter(); Comparison.Write(baseline, current, output);
        foreach (string name in new[] { "OS", "architecture", ".NET", "render scaling", "refresh rate", "environment ID", "UI culture", "formatting culture", "unit profile" })
            Assert.Contains("Environment mismatch: " + name, output.ToString());
        Assert.Contains("not directly equivalent", output.ToString()); Assert.Contains("uncommitted", output.ToString());
        Assert.Contains("partially unavailable", output.ToString()); Assert.Contains("10 10 0 0%", output.ToString());
    }

    [Fact]
    public void CompareHandlesDiscardOnlyResultsAndScenarioSubsets()
    {
        var discarded = Run() with { Results = ReferenceActions.Ids.Select(a => ActionResult.Create("small", a, [], 1, 0, 0)).ToArray() };
        using var output = new StringWriter(); Comparison.Write(Run(), discarded, output);
        Assert.Contains("discarded 0 -> 1", output.ToString()); Assert.Contains("10 n/a n/a n/a", output.ToString());
        var all = Run() with { Configuration = Run().Configuration with { Scenario = "all" },
            Results = ReferenceScenarios.Select("all", 1).SelectMany(s => Run().Results.Select(r => r with { ScenarioId = s })).ToArray() };
        output.GetStringBuilder().Clear(); Comparison.Write(Run(), all, output);
        Assert.Contains("present in only one run", output.ToString()); Assert.Contains("small/point-force-value Total", output.ToString());
    }

    [Fact]
    public void CliDefaultsAndOverridesAreStrictAndDoNotCreateAWindowForCompare()
    {
        var defaults = MeasureOptions.Parse(["--output", "run.json"]);
        Assert.Equal("all", defaults.Scenario); Assert.Equal(10, defaults.Warmup); Assert.Equal(50, defaults.Iterations);
        var custom = MeasureOptions.Parse(["--scenario", "typical", "--warmup", "0", "--iterations", "3", "--output", "run.json", "--environment-id", "ref-a"]);
        Assert.Equal(0, custom.Warmup); Assert.Equal(3, custom.Iterations); Assert.Equal("ref-a", custom.EnvironmentId);
        foreach (var args in new[] { new[] { "--output", "run.json", "--other", "1" }, new[] { "--warmup", "-1", "--output", "run.json" },
            new[] { "--iterations", "0", "--output", "run.json" }, new[] { "--output", "one", "--output", "two" },
            new[] { "--scenario", "unknown", "--output", "run.json" }, new[] { "--output", "run.json", "--environment-id", "/private/path" } })
            Assert.NotNull(Record.Exception(() => MeasureOptions.Parse(args)));
        Assert.Null(BuildSource.Read(typeof(PerformanceRunnerTests).Assembly).Revision);
    }
}
