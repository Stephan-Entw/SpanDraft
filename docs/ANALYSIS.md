# Analysis API

`BeamAnalysis.Analyze(BeamModel beam)` is the synchronous application entry
point used by Desktop. It calls the [solver](SOLVER.md) once and runs
[engineering assessment](ENGINEERING.md) once on a successful solution. A null
beam raises `ArgumentNullException` with parameter `beam`.

The immutable `BeamAnalysisOutcome` contains either a result or a failure.
`IsSuccess` is true exactly when `Result` is present. A result contains the
original `BeamSolution` and its `BeamEngineeringResult`. Its `Beam` refers
to the original input model.

Only `BeamSolverException` from the solve call becomes a
`BeamAnalysisFailure`. The solver's four public codes carry over as
`InvalidModel`, `UnstableModel`, `IllConditionedSystem` and `NumericalFailure`.
An unknown code raises `ArgumentOutOfRangeException`. The original validation
errors retain their codes, paths, messages and order. `TechnicalMessage`
preserves the exception message for diagnosis. Desktop localizes failures
using structured codes and paths.

A failure carries no partial or previous result. Engineering exceptions and
unexpected failures propagate to the caller. The presentation and lifetime
of results belong to the [desktop workspace](DESKTOP.md).

Analysis coordinates Core, Solver and Engineering. It has no dependency on
Desktop, Avalonia or Reporting. Core owns the [mechanical model](DOMAIN.md).
Reporting is independent of the analysis pipeline.
