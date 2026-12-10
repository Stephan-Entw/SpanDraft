# DEV-96 Stage 4, block 1: resultant displacement

The contract is section 12 of
[COUPLED_SOLVER_DESIGN.md](https://github.com/Stephan-Entw/SpanDraft/blob/72ed168ef068ae86d4948e257802a4ba8e93dc8f/docs/COUPLED_SOLVER_DESIGN.md). This
directory keeps the independent concept evidence that preceded the
implementation and the recorded results of the implementation.

## Concept evidence

[resultant_prototype.py](resultant_prototype.py) implements the
interval/Bernstein search with Python fractions and checks it against SymPy's
exact rational stationary-root isolation. It covers synthetic exact polynomials
and local mechanically consistent piece data, not solved beam models, the C#
solver, its bound formation or production performance. The two resource and
uncertainty refusals are intentional.

Reproduction on 2026-12-07 (CPython 3.9.6, SymPy 1.14.0): 137 cases, 135
accepted, 2 expected refusals, 20 root rounding checks;
[prototype-result.json](prototype-result.json) is byte-identical to the
delivered file. The script rewrites that file next to itself:

```sh
python3 -m venv .venv
.venv/bin/python -m pip install sympy==1.14.0
.venv/bin/python resultant_prototype.py
```

## Implementation

Tests: `SolverResultantSearchTests`, `SolverResultantBeamTests` and
`ResultantDisplacementIsCertifiedInEveryMode` in
`tests/SpanDraft.Numerics.Tests`, and `InstalledResultantBridgeTests` in
`tests/SpanDraft.Tests`. The beam reference is the exact Hermite oracle of the
stored bits: both components interpolated per piece at six exact rational
points, squared and added, stationary points isolated by Sturm sequences. The
global maximum, the gap at the actual witness and the published error bound are
checked separately. All 18 accepted Stage 3 cases are certified.

Recorded on macOS ARM64 (Apple M5), Release, second call on a solved result
(diagnostic values, no threshold):

| Case | Splits | Gap / T | Time | Allocated |
| --- | ---: | ---: | ---: | ---: |
| NP-K4 | 0 | 8.2e-8 | 0.5 ms | 0.28 MiB |
| NP-C13a | 13 | 0.95 | 7.5 ms | 2.65 MiB |
| MS-R2 | 0 | 3.4e-8 | 1.7 ms | 1.00 MiB |

Over the Stage 3 cases and the further installed cases of the tests the search
needed at most 16 splits, and the largest Gap / T was 0.95 (NP-C13a), that is,
within the contract.

The tolerance follows the reference scale of the solve, not the actual
displacement. For line loads of -2^55 and +2^55 N/m that cancel to 2t - 1 on a
cantilever, the certificate holds with the published value 0 and an absolute
error bound of about 23 m.

## Local acceptance (2026-12-07, macOS ARM64)

```sh
./scripts/agent build
./scripts/agent test numerics
./scripts/agent test product
dotnet build validation/SpanDraft.Validation.sln --configuration Release
dotnet test --solution validation/SpanDraft.Validation.sln --configuration Release --no-build --no-restore
dotnet run --project validation/dotnet/SpanDraft.Validation.Runner --configuration Release --no-build -- compare \
  --report validation/results/acceptance-resultant-displacement.json
./scripts/agent verify diff
./scripts/agent verify ignored-sources
```

Numerics 1631 of 1631, Product 4792 of 4792, Validation tests 469 of 469 and the
comparison passed. The new solver source SHA-256 and the CI pin are recorded in
[VALIDATION.md](../../../../docs/VALIDATION.md#current-acceptance). The
floating-point mode test ran with the ARM64 modes only; the x86-64 modes and
Windows are covered by CI, which has not run yet. No mutation campaign and no
legacy capture were run: the existing solve arithmetic and paths are unchanged.
