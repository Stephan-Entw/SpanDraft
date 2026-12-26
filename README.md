# SpanDraft

[![CI](https://github.com/Stephan-Entw/SpanDraft/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Stephan-Entw/SpanDraft/actions/workflows/ci.yml)

SpanDraft is an open-source desktop application for beam analysis. Build a beam
in a technical sketch, place supports and loads, enter exact values and inspect
the structural response.

![SpanDraft main window with the beam model, sketch, diagrams and results](docs/images/hero-project-en-US.png)

## Download

Get the Windows x64 installer from [GitHub Releases](https://github.com/Stephan-Entw/SpanDraft/releases)
or use the [Microsoft Store](https://apps.microsoft.com/detail/9NVWB1M86PDZ).
The [release notes](release-notes/en.md) list the changes and file compatibility
of each version. An offline manual in English and German is included. The
[SpanDraft website](https://spandraft.com) provides technical background.

## Capabilities

- **Model:** Build a straight beam from one or more segments, each with its own
  material, cross-section and orientation. Combine fixed, pinned, roller and
  spring supports with internal hinges. Apply vertical point forces, bending
  moments, constant or linearly varying distributed loads and self-weight.
- **Bending in both directions:** Rotate geometric sections about the beam axis
  and calculate the [vertical and lateral response](docs/DESKTOP.md#installed-geometry).
- **Results:** View deflection, shear force and bending moment as vertical,
  lateral or combined diagrams, and read values at any position with the probe.
  See support reactions, bending stress and safety factor per segment.
- **Editing:** Work in the sketch or with exact values, attach supports and
  loads to segments and add notes to them. Undo and redo changes, open several
  projects in separate windows and recover unsaved work after a crash.
- **Libraries:** Define sections from eight parametric shapes, from DXF or DWG
  drawings or from tabulated properties, and organize them in groups and
  favorites. Use the built-in materials or add your own. Earlier library
  versions can be restored.
- **Report:** Preview a calculation report with the vertical diagrams and
  save it as PDF, or print it on Windows.
- **Interface:** Use SpanDraft in English or German with separate settings for
  regional formatting, units and rounding. F1 opens context help.

SpanDraft uses linear-elastic Euler–Bernoulli bending with small
displacements and rotations. Its scope excludes axial loads, shear
deformation, 2D or 3D structures, nonlinear response, buckling, fatigue and
code-based design verification. Stress and safety factor are elastic
assessments of the mathematical model, not design-code safety checks.
Built-in materials are curated reference values. Use the applicable
specifications or certificates for actual material properties. See the
[solver contract](docs/SOLVER.md) and [independent validation](docs/VALIDATION.md).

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

The offline manual is built separately, see [help/README.md](help/README.md).
Coding agents follow [AGENTS.md](AGENTS.md). See
[TESTING.md](docs/TESTING.md) for test selection and verification,
[RELEASING.md](docs/RELEASING.md) for packaging and
[CONTRIBUTING.md](CONTRIBUTING.md) for bug reports and suggestions.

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
| [CAD import](docs/CAD_IMPORT.md) | From the DXF or DWG file to the verified section: reading, selection, repair, conversion and error bounds |

## License

SpanDraft is licensed under the [GNU General Public License v3.0](LICENSE).
See also the [third-party notices](THIRD_PARTY_NOTICES.txt).
