# SpanDraft

[![CI](https://github.com/Stephan-Entw/SpanDraft/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Stephan-Entw/SpanDraft/actions/workflows/ci.yml)

SpanDraft is an open-source desktop application for beam analysis. Build a beam
in a technical sketch, place supports and loads, enter exact values and inspect
the structural response.

## Download

Get the Windows x64 installer from [GitHub Releases](https://github.com/Stephan-Entw/SpanDraft/releases)
or use the [Microsoft Store](https://apps.microsoft.com/detail/9NVWB1M86PDZ).
The [SpanDraft website](https://spandraft.com) provides the online manual.
GitHub release 1.2.0 already includes multi-segment beams, spring supports,
and internal hinges. See the release notes for published capabilities and
compatibility. The list below describes this checkout, including changes made
after that release.

## Capabilities in this checkout

- Model one straight beam with one or more segments, each with its own
  material and cross-section. Turn geometric sections by a per-segment angle
  for [coupled bending](docs/DESKTOP.md#installed-geometry), and combine
  decoupled ones with manual section values.
- Combine fixed, pinned, roller and spring supports with internal hinges.
  Apply vertical point forces, bending moments, constant or linearly varying
  distributed loads and optional self-weight.
- Place loads and supports in the sketch, edit positions numerically and
  attach them to a segment. Undo or redo confirmed edits and see updated
  reactions, diagrams and elastic bending assessment.
- Edit projects independently in multiple windows. Save versioned
  `.spandraft` files and use the Recovery Center to recover confirmed work
  after a crash, including unfinished project setup.
- Open prepared examples from the offline help. Use the bundled example file
  when no application handler is registered.
- Preview a calculation report, export it to PDF or print on Windows.
  Reports include vertical diagrams, global resultant maxima and per-segment
  bending assessments.
  Use the German or English interface with separately configured regional
  formatting, units and precision.

SpanDraft uses linear-elastic Euler–Bernoulli bending with small
displacements and rotations. Its scope excludes loaded axial analysis,
shear deformation, 2D or 3D structures, nonlinear response, buckling,
fatigue and code-based design verification. Stress and safety factor are
elastic bending assessments of the mathematical reference model, not design-code safety checks. Built-in materials are curated reference
values. Use the applicable specifications or certificates for actual
material properties. See the [solver contract](docs/SOLVER.md) and
[independent validation](docs/VALIDATION.md).

## Development

Use the .NET 10 SDK. Windows is the primary target. Source development
also works on macOS and Linux. macOS builds create a development
`SpanDraft.app` that uses the local .NET runtime.

```sh
dotnet build SpanDraft.sln
dotnet test --solution SpanDraft.sln --no-build --no-restore
dotnet run --project src/SpanDraft.Desktop
dotnet watch --project src/SpanDraft.Desktop
```

On macOS agent environments, follow [AGENTS.md](AGENTS.md). See
[TESTING.md](docs/TESTING.md) for test selection and verification and
[RELEASING.md](docs/RELEASING.md) for packaging.

| Reference | Responsibility |
| --- | --- |
| [Domain](docs/DOMAIN.md) | Mechanical model and conventions |
| [Solver](docs/SOLVER.md) | Dispatch, solution and public result contract |
| [Coupled bending](docs/COUPLED_BENDING.md) | Equations, signs, stability and reference fixtures |
| [Numerics](docs/NUMERICS.md) | Authoritative reference, range, verification and continuous certificates |
| [Engineering](docs/ENGINEERING.md) | Assessment and number presentation |
| [Analysis](docs/ANALYSIS.md) | Application-facing analysis API |
| [Desktop](docs/DESKTOP.md) | Workspace ownership, activation and interaction |
| [Project format](docs/PROJECT_FORMAT.md) | Files, compatibility and recovery |
| [Libraries](docs/LIBRARIES.md) | Material and section libraries |

## License

SpanDraft is licensed under the [GNU General Public License v3.0](LICENSE).
See also the [third-party notices](THIRD_PARTY_NOTICES.txt).
