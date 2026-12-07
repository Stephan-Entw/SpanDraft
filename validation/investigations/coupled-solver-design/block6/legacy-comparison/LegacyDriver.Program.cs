using System.Reflection;
using SpanDraft.Solver;
using SpanDraft.Validation;

if (args[0] == "replay")
{
    Type replay = typeof(EulerBernoulliBeamSolver).Assembly.GetType("SpanDraft.Solver.Kernel.LegacyCapture")!;
    Console.WriteLine("replayed, solved " + replay.GetMethod("Replay", BindingFlags.Static | BindingFlags.NonPublic)!
        .Invoke(null, [File.ReadAllLines(args[1])]));
    return;
}
int cases = 0, failures = 0;
foreach (string id in Catalog.CaseIds)
{
    try
    {
        new EulerBernoulliBeamSolver().Solve(Catalog.Load(id).ToBeam());
        cases++;
    }
    catch (BeamSolverException)
    {
        failures++;
    }
}
Type capture = typeof(EulerBernoulliBeamSolver).Assembly.GetType("SpanDraft.Solver.Kernel.LegacyCapture")!;
int solved = (int)capture.GetMethod("RunCorpus", BindingFlags.Static | BindingFlags.NonPublic)!
    .Invoke(null, [int.Parse(args[0]), int.Parse(args[1])])!;
int valid = (int)capture.GetMethod("RunValidCorpus", BindingFlags.Static | BindingFlags.NonPublic)!
    .Invoke(null, [int.Parse(args[0]) + 1, int.Parse(args[2])])!;
Console.WriteLine($"validation cases solved {cases}, rejected {failures}; adversarial corpus solved {solved}; valid-biased corpus solved {valid} of {args[2]}");
