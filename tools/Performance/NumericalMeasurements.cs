using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using SpanDraft.Core.Beams;
using SpanDraft.Engineering;
using SpanDraft.Solver;

namespace SpanDraft.Performance;

internal static class NumericalMeasurements
{
    private sealed record Sample(decimal SolveMs, decimal EngineeringMs, decimal TotalMs,
        long SolveBytes, long EngineeringBytes);

    public static int Run(MeasureOptions options)
    {
        var started = DateTimeOffset.UtcNow;
        var results = new List<object>();
        bool rejected = false;
        foreach (string scenario in ReferenceScenarios.Select(options.Scenario))
        {
            var beam = ReferenceScenarios.Create(scenario).Document.ToBeamModel();
            var solver = new EulerBernoulliBeamSolver();
            var samples = new List<Sample>(options.Iterations);
            var rejections = new List<object>();
            for (int i = 0; i < options.Warmup; i++) Attempt(i, warmup: true);
            int[] before = CollectionCounts();
            for (int i = 0; i < options.Iterations; i++) Attempt(i, warmup: false);
            int[] collections = CollectionCounts().Zip(before, (end, start) => end - start).ToArray();
            Statistics? Stats(Func<Sample, decimal> select) => Statistics.Calculate(samples.Select(select));
            results.Add(new
            {
                scenario, samples, rejections, collections,
                statistics = new
                {
                    solveMs = Stats(s => s.SolveMs), engineeringMs = Stats(s => s.EngineeringMs),
                    totalMs = Stats(s => s.TotalMs), solveBytes = Stats(s => s.SolveBytes),
                    engineeringBytes = Stats(s => s.EngineeringBytes),
                    totalBytes = Stats(s => s.SolveBytes + s.EngineeringBytes)
                }
            });
            Console.WriteLine($"{scenario}: {samples.Count} complete samples, {rejections.Count} rejections.");

            void Attempt(int index, bool warmup)
            {
                try
                {
                    var sample = Measure(solver, beam);
                    if (!warmup) samples.Add(sample);
                }
                catch (BeamSolverException error)
                {
                    rejections.Add(new { index, warmup, error = error.ToString() });
                    rejected = true;
                }
            }
        }

        var run = new
        {
            protocolVersion = ReferenceProtocol.Current, startedAtUtc = started,
            build = BuildSource.Read(typeof(Program).Assembly),
            environment = new { os = RuntimeInformation.OSDescription,
                arch = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription,
                serverGc = System.Runtime.GCSettings.IsServerGC, options.EnvironmentId },
            configuration = new { options.Scenario, options.Warmup, options.Iterations },
            results
        };
        Directory.CreateDirectory(Path.GetDirectoryName(options.Output)!);
        using var output = new FileStream(options.Output, FileMode.CreateNew);
        JsonSerializer.Serialize(output, run, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        });
        return rejected ? 1 : 0;
    }

    private static Sample Measure(EulerBernoulliBeamSolver solver, BeamModel beam)
    {
        long initialBytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var solution = solver.Solve(beam);
        long solved = Stopwatch.GetTimestamp();
        long solveBytes = GC.GetAllocatedBytesForCurrentThread();
        long engineeringStart = Stopwatch.GetTimestamp();
        var assessment = BeamEngineeringAnalysis.Analyze(solution);
        long end = Stopwatch.GetTimestamp();
        long engineeringBytes = GC.GetAllocatedBytesForCurrentThread() - solveBytes;
        GC.KeepAlive(assessment);
        return new(Milliseconds(start, solved), Milliseconds(engineeringStart, end), Milliseconds(start, end),
            solveBytes - initialBytes, engineeringBytes);
    }

    private static decimal Milliseconds(long start, long end) => (end - start) * 1000m / Stopwatch.Frequency;
    private static int[] CollectionCounts() => Enumerable.Range(0, GC.MaxGeneration + 1).Select(GC.CollectionCount).ToArray();
}
