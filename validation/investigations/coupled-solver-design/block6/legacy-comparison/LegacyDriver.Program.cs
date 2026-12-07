using System.Reflection;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Validation;

if (args[0] == "replay-public")
{
    // Public planar inputs that only tests of the final revision solve, rebuilt with the constructor calls of those tests.
    // The capture keys every input by its dumped bits, so a rebuilt model resolves a final-only key in compare.py only if
    // every bit of the model agrees; a different rebuild leaves the key unresolved and the comparison fails.
    int replayed = 0;
    foreach (BeamModel beam in FinalOnlyPublicModels())
    {
        try
        {
            new EulerBernoulliBeamSolver().Solve(beam);
        }
        catch (BeamSolverException)
        {
        }
        replayed++;
    }
    Console.WriteLine("replayed public inputs " + replayed);
    return;
}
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

// SolverInstalledApiTests.DecoupledLateralFieldsAreExactZerosAndPlanarOnesAreNotModeled (final revision): the planar
// steel cantilever whose directional members must be null.
static IEnumerable<BeamModel> FinalOnlyPublicModels()
{
    var steel = new Material("Steel", Pressure.FromMegapascals(210000), Pressure.FromMegapascals(235), MaterialStrengthType.Re);
    yield return new BeamModel(Length.FromMeters(3),
        [new BeamSegment(Length.FromMeters(0), Length.FromMeters(3), steel,
            new RectangleSectionGeometry(Length.FromMeters(0.1), Length.FromMeters(0.2)), SectionAxisDesignation.Y)],
        [new Support(default, SupportType.Fixed)], [new PointForce(Length.FromMeters(3), Force.FromNewtons(-1))]);
}
