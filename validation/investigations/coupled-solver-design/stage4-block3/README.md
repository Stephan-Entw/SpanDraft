# DEV-96 Stage 4, block 3: installed engineering assessment

The contract is
[ENGINEERING.md](../../../../docs/ENGINEERING.md#installed-geometry), the
application boundary [ANALYSIS.md](../../../../docs/ANALYSIS.md). The numerical
certificates of blocks 1 and 2 are consumed unchanged.

## Concept evidence

[engineering_contract_probe.py](engineering_contract_probe.py) checks the
arithmetic contract alone with Python fractions (standard library): directed
division against a bit bisection, signed magnitude bounds and the choice of the
governing segment. It involves no C# code, solve or geometry.

Reproduction on 2026-12-08 (CPython 3.9.6): 4630 checks passed (2056 divisions,
1 zero stress, 2054 intervals, 519 selections);
[prototype-result.json](prototype-result.json) is byte-identical to the
delivered file. The script writes it next to itself:

```sh
python3 -I engineering_contract_probe.py
```

## Implementation

Tests in `tests/SpanDraft.Tests`: `InstalledAssessmentArithmeticTests`,
`InstalledEngineeringTests` and `AnalysisInstalledGateTests`. The former
expectation that direct engineering refuses an installed solution is replaced
by its assessment; the default application gate tests are unchanged.

Bounds, safety factors and the governing segment are checked exactly against
rationals of the stored bits. Only the comparison with the native planar path
widens the certified bounds by a relative 1e-12. Comparisons with
double-evaluated analytical formulas use their own relative accuracy.

Three temporary negative controls were each detected and reverted: no downward
correction of the safety factor (5 failures), the relative tie rule of the
planar path for the governing segment (3), and infinity from a nominal zero
stress (2).

## Known limitations

- A certificate can be very wide, for example with large cancelling loads: the
  safety factor is then conservative and finite but says little.
- The fibre of a witness keeps its exact descriptor and element index; an
  approximate coordinate for display is left to stage 5.
- The default application path still refuses installed beams; Desktop and
  reporting do not present the certificates yet (stages 5 and 6).
- The refusal of the assessment with `IllConditionedSystem` is tested through
  an internal seam of the application; no solved model with such a refusal was
  searched for. `NumericalFailure` is tested with a real model.

## Local acceptance (2026-12-08, macOS ARM64)

```sh
./scripts/agent build
./scripts/agent test numerics
./scripts/agent test product
dotnet build validation/SpanDraft.Validation.sln --configuration Release
dotnet test --solution validation/SpanDraft.Validation.sln --configuration Release --no-build --no-restore
dotnet run --project validation/dotnet/SpanDraft.Validation.Runner --configuration Release --no-build -- compare \
  --report validation/results/local-run/acceptance.json
./scripts/agent verify diff
./scripts/agent verify ignored-sources
```

Numerics 1704 of 1704, Product 4867 of 4867, Validation tests 469 of 469 and the
comparison passed. Core and Solver are unchanged, so the solver source SHA-256
(`89b834e9db9fb9aabc245951a812506a06a8ed55bc01a01496f416f209211e4b`), the CI pin
and the accepted report stay as they are. No mutation campaign and no legacy
capture were run. CI has not run yet.
