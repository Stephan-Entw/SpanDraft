using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// Checks a coupled kernel result against the exact Hermite oracle of the same stored-bit model: every component on both
/// physical sides of every event station, sampled interior positions of every open piece and every present reaction lie
/// in value ± bound, decided exactly.
/// </summary>
internal static class CoupledResultChecks
{
    internal static readonly CoupledComponent[] All = Enum.GetValues<CoupledComponent>();

    internal static SolverExactNumber Exact(CoupledField field, CoupledComponent component) => component switch
    {
        CoupledComponent.Wy => field.W.Y,
        CoupledComponent.Wz => field.W.Z,
        CoupledComponent.PsiY => field.Psi.Y,
        CoupledComponent.PsiZ => field.Psi.Z,
        CoupledComponent.Mz => field.M.Y,
        CoupledComponent.My => field.M.Z,
        CoupledComponent.Vy => field.V.Y,
        _ => field.V.Z
    };

    internal static void Encloses(SolverExactNumber exact, VerifiedOutput output, string what)
    {
        SolverExactNumber error = (exact - SolverExactNumber.From(output.Value)).Abs();
        Assert.True(error.CompareTo(SolverExactNumber.From(output.VerifiedOutputBound)) <= 0,
            $"{what}: {output.Value:R} ± {output.VerifiedOutputBound:R} misses {ToDouble(exact):R}.");
    }

    internal static void Field(CoupledOracleSolution solution, CoupledOutputField field, string what)
    {
        CoupledField exact = solution.FieldAt(SolverExactNumber.From(field.Position), leftLimit: field.Side == FieldSide.Left);
        foreach (CoupledComponent component in All)
            Encloses(Exact(exact, component), field[component], $"{what} {component} at {field.Position:R} {field.Side}");
    }

    /// <summary>Positions strictly inside each open piece: one third, the midpoint and nine tenths.</summary>
    internal static IEnumerable<double> InteriorSamples(CoupledResult result)
    {
        foreach (CoupledPiece piece in result.Pieces)
            foreach (double share in new[] { 1.0 / 3, 0.5, 0.9 })
            {
                double x = piece.Start + (piece.End - piece.Start) * share;
                if (ExactOrder.Greater(x, piece.Start) && ExactOrder.Less(x, piece.End))
                    yield return x;
            }
    }

    internal static CoupledDof Dof(CoupledReactionKind kind) => kind switch
    {
        CoupledReactionKind.ForceY => CoupledDof.Wy,
        CoupledReactionKind.ForceZ => CoupledDof.Wz,
        CoupledReactionKind.MomentZ => CoupledDof.PsiY,
        CoupledReactionKind.MomentY => CoupledDof.PsiZ,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    /// <summary>All field and reaction checks; returns the number of checked values.</summary>
    internal static int Check(InstalledTestCase test, CoupledResult result, string name)
    {
        CoupledReferenceModel model = test.Reference();
        CoupledBendingReferenceOracle oracle = model.Oracle();
        CoupledOracleSolution solution = oracle.Solve();
        int checks = 0;
        foreach (CoupledStation station in result.Stations)
            foreach (CoupledOutputField? side in new[] { station.Left, station.Right })
                if (side is not null)
                {
                    Field(solution, side, $"{name} station");
                    checks += 8;
                }
        foreach (double x in InteriorSamples(result))
        {
            Field(solution, result.EvaluateAt(x, FieldSide.Interior), $"{name} interior");
            checks += 8;
        }
        return checks + Reactions(oracle, solution, result.Reactions, name);
    }

    /// <summary>
    /// The same checks for an installed result of either path: both sides of every event station, three interior positions
    /// between consecutive event stations and every reaction.
    /// </summary>
    internal static int Check(InstalledTestCase test, InstalledResult result, string name)
    {
        CoupledBendingReferenceOracle oracle = test.Reference().Oracle();
        CoupledOracleSolution solution = oracle.Solve();
        int checks = 0;
        foreach (CoupledStation station in result.Stations)
            foreach (CoupledOutputField? side in new[] { station.Left, station.Right })
                if (side is not null)
                {
                    Field(solution, side, $"{name} station");
                    checks += 8;
                }
        foreach (double x in InteriorSamples(result))
        {
            Field(solution, result.EvaluateAt(x, FieldSide.Left), $"{name} interior");
            checks += 8;
        }
        return checks + Reactions(oracle, solution, result.Reactions, name);
    }

    /// <summary>One third, the midpoint and nine tenths of every open piece between consecutive event stations.</summary>
    internal static IEnumerable<double> InteriorSamples(InstalledResult result)
    {
        for (int i = 1; i < result.Stations.Length; i++)
        {
            double start = result.Stations[i - 1].Position, end = result.Stations[i].Position;
            foreach (double share in new[] { 1.0 / 3, 0.5, 0.9 })
            {
                double x = start + (end - start) * share;
                if (ExactOrder.Greater(x, start) && ExactOrder.Less(x, end))
                    yield return x;
            }
        }
    }

    /// <summary>Every axial reaction is the exact +0; every other reaction encloses the exact oracle reaction.</summary>
    internal static int Reactions(CoupledBendingReferenceOracle oracle, CoupledOracleSolution solution,
        IEnumerable<CoupledReaction> reactions, string name)
    {
        int checks = 0;
        foreach (CoupledReaction reaction in reactions)
        {
            if (reaction.Kind == CoupledReactionKind.Axial)
            {
                Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(reaction.Output.Value));
                Assert.Equal(0UL, BitConverter.DoubleToUInt64Bits(reaction.Output.VerifiedOutputBound));
                continue;
            }
            int node = oracle.NodeAt(SolverExactNumber.From(reaction.Position));
            SolverExactNumber exact = solution.Reaction(CoupledBendingReferenceOracle.Index(node, Dof(reaction.Kind)));
            Encloses(exact, reaction.Output, $"{name} reaction {reaction.Kind} at {reaction.Position:R}");
            checks++;
        }
        return checks;
    }

    internal static string Profile(CoupledResult result)
    {
        CoupledQuality quality = result.Quality;
        // The certified quotient B / (tau S) per phase and component; acceptance needs at most 1.
        string Row(int phase) => string.Join(" ", quality.Ratios[phase].Select(r => (r * 1e8).ToString("0.0e0",
            System.Globalization.CultureInfo.InvariantCulture)));
        return $"mu {quality.Mu?.ToString("0.0e0", System.Globalization.CultureInfo.InvariantCulture)}; " +
            $"B/(tau S) side [{Row(0)}]; reaction [{Row(1)}]; piece [{Row(2)}]";
    }
}
