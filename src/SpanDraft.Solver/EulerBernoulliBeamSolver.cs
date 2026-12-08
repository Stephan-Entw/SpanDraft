using SpanDraft.Core.Beams;
using SpanDraft.Core.Validation;
using SpanDraft.Solver.Kernel;

namespace SpanDraft.Solver;

/// <summary>Linear elastic Euler-Bernoulli analysis of one straight beam along global x.</summary>
public sealed class EulerBernoulliBeamSolver
{
    /// <summary>
    /// The only product entry for both mechanical contracts: Core model, adapter, kernel, <see cref="BeamSolution"/>. A
    /// legacy planar beam uses the scalar solver unchanged. A global bending beam takes the installed dispatch: exact
    /// stability (axial, lateral, vertical), the range check, then the scalar path when every section is decoupled or
    /// manual, otherwise one coupled y/z solve of the whole beam; it is never projected onto a planar axis. Every
    /// expected rejection is a <see cref="BeamSolverException"/> whose inner exception keeps the kernel cause; no
    /// rejection leads to another path.
    /// </summary>
    public BeamSolution Solve(BeamModel beam)
    {
        ArgumentNullException.ThrowIfNull(beam);
        IReadOnlyList<ValidationError> errors = BeamModelValidator.Validate(beam);
        if (errors.Count != 0)
            throw new BeamSolverException(SolverErrorCode.InvalidModel,
                "Beam model validation failed. Inspect ValidationErrors for all model errors.", errors);

        try
        {
            if (beam.Mechanics == BeamMechanics.LegacyPlanar)
                return new BeamSolution(beam, SolverKernel.Solve(Adapt(beam)));
            return new BeamSolution(beam, beam.HasManualSection
                ? InstalledSolver.Solve(InstalledBeamModelAdapter.AdaptManualCompatible(beam))
                : InstalledSolver.Solve(InstalledBeamModelAdapter.Adapt(beam)));
        }
        catch (MechanicalMechanismException mechanism)
        {
            throw new BeamSolverException(SolverErrorCode.UnstableModel, beam.MomentReleases.Count == 0
                ? "Supports leave an axial translation or a transverse rigid-body motion unconstrained."
                : "Supports and moment releases leave an axial translation or a rigid-body motion of a beam part " +
                    "unconstrained.", innerException: mechanism);
        }
        catch (InvalidMechanicalModelException invalid)
        {
            throw new BeamSolverException(SolverErrorCode.InvalidModel, invalid.Message, innerException: invalid);
        }
        catch (NumericalRangeException range)
        {
            throw BeamSolverException.Rejected(range.Cause, range);
        }
        catch (KernelFailureException failure)
        {
            throw BeamSolverException.Rejected(failure.Cause, failure);
        }
    }

    private static MechanicalInput Adapt(BeamModel beam)
    {
        try
        {
            return BeamModelAdapter.Adapt(beam);
        }
        catch (NumericalRangeException)
        {
            // The exact mechanism check precedes every range rule, including the adapter's EI product.
            (IEnumerable<RigidRestraint> rigid, IEnumerable<ElasticRestraint> elastic) =
                BeamModelAdapter.AdaptRestraints(beam);
            SolverKernel.RequireStable(rigid, elastic, BeamModelAdapter.AdaptReleases(beam), beam.Length.Meters);
            throw;
        }
    }
}
