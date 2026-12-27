# Testing and verification

Test each product contract at the cheapest level that can detect its
regression reliably. Cost includes execution environment, isolation and
diagnostic value. Moving a contract to a cheaper level requires equivalent
or stronger evidence.

## Local verification

| Level | Required evidence |
| --- | --- |
| Development | Run the affected classes or methods against a current build. On macOS use `./scripts/agent test <module> -class NAME` or `-method NAME`. |
| Task completion | Run risk-based checks of affected modules and integration boundaries, plus the completion checks below. |
| Merge and release | The complete automated CI quality gate must pass. |

Run `./scripts/agent verify diff` and `./scripts/agent verify ignored-sources`
for a normal change. Pure documentation changes need only the diff
check. Follow each locally started check through exit and evaluate its
result. GitHub CI supplies the complete cross-platform gate.

| Affected inputs | Additional completion check |
| --- | --- |
| Desktop dependencies or bundled font license notices | `./scripts/agent verify notices` |
| Toolbar, Fluent or Own SVG sources, or the icon generator | `./scripts/agent icons --check` |
| Help asset PNGs, example projects or `tools/SpanDraft.HelpAssets` | `./scripts/agent verify help-assets` |
| Core or Solver sources | [Independent solver validation](../validation/README.md) |

CI cannot detect local ignored sources. The ignored-source and notice checks
belong to local task completion. CI also checks generated icons and help
assets. See [AGENTS.md](../AGENTS.md) for the supported agent commands.

Report the check status as **locally verified** when task-completion
checks passed, **CI pending** while the quality gate has no result,
**fully accepted** when all required gates passed, or **blocked** when
an environment or permission prevented a check. A blocked check has
no pass result.

### Execution environment

Platform tests use real IPC, including Unix-domain sockets for .NET named
pipes on macOS, and start separate test processes. One Desktop activation
test also uses a real broker endpoint; CI runs it on Windows, while the
Platform module supplies the Unix-domain socket evidence.
`./scripts/agent ui-launch` needs an interactive macOS display session.
Native checks that must not touch the user's data use
`./scripts/agent ui-launch --data-dir /absolute/existing/dir`: that build alone
honors `SPANDRAFT_DATA_DIR` (build marker `SpanDraftIsolatedDataDir`), uses the
directory as the complete local data area (libraries, settings, recovery,
recents, instance election and IPC endpoint), logs its physical path at start
and refuses to start when the variable is empty, the path is invalid or cannot
be resolved, the directory physically overlaps a regular data area (in either
direction, through symbolic links or junctions too) or contains a link, the
process has an MSIX package identity, or a regular build sees the variable.
Never fall back to the regular area.
Request host access directly when the sandbox blocks these requirements.
An explicit sandbox denial identifies an environment failure. A timeout
or missing broker reply alone is inconclusive. Inspect the log and rerun
the affected scope with the required access. Preserve the test and its
assertions while diagnosing the environment.

## Test responsibilities

| Level | Use it to verify |
| --- | --- |
| Product | Domain, equations, state, ViewModels, formatting, persistence, compatibility and workflows that can be proved without Avalonia controls or rendering, including analysis and engineering orchestration. |
| Numerics | Numerical solver contracts through Core and Solver only: exact and rational oracles, directed rounding, analytical references, invariants, acceptance matrices and the frozen comparison solvers. |
| Desktop | Contracts that depend on Avalonia templates, layout, bindings, visual tree, focus or input. Use an inert platform when it reproduces the required framework behavior. |
| Platform | Contracts that need real operating-system semantics without Avalonia: separate processes, IPC transport, election and library writer locks (including concurrent saves, killed writers and atomic replacement), the wiring of the local data area and native file-system behavior such as case rules, symbolic links and access denial. |
| Rendering | Skia output, fonts, glyphs, diagram geometry, report layout and pagination. |
| Tooling | Generators, screenshot and Store tooling, packaging helpers and other build or release infrastructure. |
| Validation | Separate numerical acceptance through the public solver boundary. |
| Release smoke | The installed artifact and native registration or startup boundaries. |

Choose modules based on actual isolation, environment or dependency needs.
Cover input matrices at the lower level where possible and use
representative end-to-end paths for integration. Multiply expensive
dimensions only when their interaction is the contract. Prefer structural
rendering assertions such as containment, alignment, relative size and
absence of clipping. Exact coordinates or image comparisons need an
intentional and stable contract.

Keep supported historical project and library fixtures immutable in normal
tests. Exercise reading, migration, engineering-value preservation,
invalid input and current round-trips. A fixture replacement is a
compatibility decision.

## Numerical evidence

Use independently derived analytical cases, physical and mathematical
invariants, and [independent validation](VALIDATION.md). Each addresses
different risks. Keep expected results independent of the production
operation being tested. Pin or version external solvers, tools and input
data. The former finite-element solver and solver-rework prototype are
frozen test-only comparisons in `tests/SpanDraft.Numerics.Tests/SolverReference`.
The same folder holds the exact coupled y/z bending oracle of the
[global mechanics reference](COUPLED_BENDING.md#reference-oracle).
Production code must not depend on them. The [global bending evidence matrix](VALIDATION.md#global-bending-evidence) maps the current contracts to their complementary checks.

Use exact equality for discrete and exactly representable contracts.
Justify absolute and relative numerical tolerances using the quantity,
scale and independent reference accuracy. Prefer shared, domain-specific
assertions to a global epsilon. Exercise meaningful range extremes and
keep broad inexpensive matrices. The solver's acceptance threshold and
test tolerances serve different purposes. Source-hash acceptance and
baseline changes are covered by [VALIDATION.md](VALIDATION.md#current-acceptance).

## Determinism, isolation and test changes

Use isolated temporary storage, fixed clocks, deterministic fakes and
explicit cultures. Restore global state in tests that modify it,
including culture, Avalonia services, dispatchers and caches. Where
restoration is unreliable, isolate in another process or module. Product
tests that establish or apply the process culture belong to the
serialized `Process culture` collection, because its defaults reach
every other test thread. Product tests with a time limit belong to the
serialized `Timing` collection, because parallel tests would add their
processor load and garbage collections to the measured time. Keep parsing
and formatting matrices in Product and exercise representative localization
risks at higher levels. Normal test modules do not need a network or the
real user profile. Randomized tests must report enough detail, including a
seed when applicable, to reproduce the failure.

`DesktopControlEnvironment` gives each control test its own dispatcher,
application, windowing and input services. At its end it also drops what
Avalonia keeps in static state for a test that ended early: controls that
wait for their `Loaded` event and the focused element. Only the font manager
belongs to the process, as in the application. State that Avalonia keeps
beyond a test suppresses events in later tests or accumulates every window
until the process ends, so handle a new case there and cover it in
`DesktopControlEnvironmentTests`.

Wait for a concrete task, state or dispatcher condition. Timeouts bound
the wait and provide diagnostic failures. Treat flaky tests as defects.
Retries can help diagnose an issue or handle an unavoidable external
boundary. Repeated runs, arbitrary sleeps and weaker assertions cannot
stand in for a fix. A temporary disable needs a reason and follow-up
under the [test-integrity rules](../AGENTS.md#test-integrity).

Run isolated tests in parallel and retain serialization for shared
process state. Prefer parallel modules to unsafe in-process concurrency
in Avalonia and rendering. Measure material slowdowns across comparable
runs. Move contracts down, remove redundant high-level combinations and
reuse builds or deterministic setup before adding concurrency. Generated
resources must reproduce from versioned inputs in a clean environment.
Cache keys must include the inputs that determine the generated output.

Name tests after the contract and report inputs and expected versus actual
values in failures. Keep test files grouped by behavior and helpers focused
on stable concepts. Before changing a test, identify the protected behavior
and trace its coverage to the retained or replacement check. Follow
[AGENTS.md](../AGENTS.md#test-integrity) for approvals, targeted negative
controls and completion reporting. Introduce new infrastructure only for a
concrete quality need. Use test counts and line coverage diagnostically.

### Managed floating-point modes

The coupled-solver E8 tests run managed code under altered
floating-point modes on the calling thread: gradual, DAZ, FTZ and DAZ+FTZ
on x86-64, gradual and FPCR.FZ on AArch64. The shared infrastructure in
`tests/SpanDraft.Numerics.Tests/Infrastructure` sets the mode through the
test-only native helper `Native/fpmode.c`, which reads and writes MXCSR or
FPCR. The test project builds it with `clang` on Windows and macOS. A scope
verifies the control bits (not the sticky status bits) by reading the
register back and by two run-time probes, and restores the complete
original register. The tests are synchronous, run in a collection without
parallelization and form their inputs in gradual mode before the scope.
On Windows x86-64 and macOS AArch64 a missing helper is a test failure,
never a skip; other platforms skip with a reason. Both CI jobs run the class
`SolverCoupledFloatingPointModeTests` in a separate step with a minimum of
executed cases, the Windows job also on a Numerics marker hit.
`InstalledAssessmentFloatingPointModeTests` covers the safety factor of the
complete analysis. Product links the same infrastructure and builds the helper
from the same source, which leaves the Numerics inputs unchanged. Both CI jobs
run this class with its own minimum of executed cases.

## CI and platform acceptance

[CI](../.github/workflows/ci.yml) runs on branch pushes, pull requests into
`main` and manual dispatch. Its independent jobs are:

- Windows Product builds and runs Product, Numerics, Desktop, Platform,
  Rendering and Tooling tests and checks generated Toolbar, Fluent and Own icons.
  It may reuse an exact Numerics marker. The marker is a GitHub Actions
  cache entry without restore keys. Its key covers the following inputs:
  - the Numerics, Core and Solver sources and project files and the two
    linked support files;
  - the root build and SDK files, the solution, `.gitattributes` and
    `ci.yml`;
  - the runner OS, architecture and image, the .NET SDK and the installed
    runtimes.

  The job records the marker only after a complete successful test run
  that includes Numerics. Its content is never read. On an exact hit, the
  job runs the explicitly listed other five modules and logs the hit and
  the key. A miss, a lookup failure or an unknown runner image always runs
  all six modules. `NumericsDependencyClosureTests` keeps the Numerics
  dependency closure inside the key. It also checks that the solution's
  test modules are exactly the listed five plus Numerics. Release never
  uses this marker ([RELEASING.md](RELEASING.md)).
- macOS platform contracts checks the generated icon resources, app and document icons,
  builds Release, runs the complete Platform module and runs only the
  selected Product, Numerics, Desktop, Rendering and Tooling cases whose
  contract needs macOS, Unix or ARM64 semantics. A test runs on macOS only
  for such a contract, including the AArch64 floating-point mode tests. Add
  new cases of this kind to the filter list of this job;
  [ci.yml](../.github/workflows/ci.yml) is the only source of that selection.
  Each step sets a minimum of executed cases, so a renamed, removed or
  skipped case fails the job.
- Ubuntu Validation builds and tests the independent solution, runs fresh
  acceptance and compares the solver source hash with the pinned baseline.
- Windows Help checks release notes and Store tooling, regenerates and
  validates offline help and checks the published help payload.

The Windows Product and macOS jobs build the solution with warnings as errors.
Local builds only report warnings, and an incremental build repeats them only
for the projects it compiles. Fix the cause of a warning; suppress one only
with a stated reason.

Build once per job where practical and reuse its output. Keep platform
prerequisites and conditions in the tests or their helpers. The complete
gate is required before merge and release. [RELEASING.md](RELEASING.md)
defines publication and package smoke checks. Native GUI interaction,
logout and shutdown need targeted platform acceptance where the affected
behavior cannot be proved with the automated environments.
