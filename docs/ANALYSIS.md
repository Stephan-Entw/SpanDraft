# Analysis API

`BeamAnalysis.Analyze(BeamModel beam)` is the synchronous application entry
point used by Desktop. It is `Analyze(beam, allowInstalledGeometry: false)`.
It calls the [solver](SOLVER.md) once and runs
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

By default an installed beam ([segment bending](DOMAIN.md#segment-bending))
is refused before the solver, because the consumers of this path do not yet
present its certificates. Analysis validates Core first: a Core-invalid
installed beam returns `InvalidModel` with its original validation errors and
the solver's message. Every Core-valid installed beam, whether stable or in
range or not, returns `InvalidModel` with empty validation errors and the
technical message "Installed bending engineering assessment is not available
yet." No new failure code exists for this temporary gate. Desktop presents it
as an incomplete model. A direct solver call still performs its complete
validation, stability and numerical sequence.

`allowInstalledGeometry: true` analyzes an installed beam with one solve and
one [assessment](ENGINEERING.md#installed-geometry). For planar beams the flag
has no effect. For an installed beam a `BeamSolverException` of the assessment
is a failure too, with the mapped code and a technical message that names the
postprocessing and its underlying diagnostic. Desktop and reporting do not use
this path yet.

A failure carries no partial or previous result. Other engineering exceptions
and unexpected failures propagate to the caller. The presentation and lifetime
of results belong to the [desktop workspace](DESKTOP.md).

Analysis coordinates Core, Solver and Engineering. It has no dependency on
Desktop, Avalonia or Reporting. Core owns the [mechanical model](DOMAIN.md).
Reporting is independent of the analysis pipeline.
