# DEV-96 Stage 4, block 2: combined bending stress

The contract is section 13 of
[COUPLED_SOLVER_DESIGN.md](https://github.com/Stephan-Entw/SpanDraft/blob/72ed168ef068ae86d4948e257802a4ba8e93dc8f/docs/COUPLED_SOLVER_DESIGN.md). This
directory keeps the independent concept evidence that preceded the
implementation and the recorded results of the implementation.

## Concept evidence

[stress_prototype.py](stress_prototype.py) implements the support function,
the radical bracket, the rotation enclosure and the Bernstein search with
Python fractions and checks them against SymPy's exact stationary-root
isolation, analytical arc values and mpmath. Its fixtures are synthetic
gradients and contours, not solved beams, actual section geometry or the C#
code.

Reproduction on 2026-12-07 (CPython 3.9.6, SymPy 1.14.0, mpmath 1.3.0): 101
cases, 99 certified, 2 expected refusals, at most 18 splits, 7 radical and 12
rotation checks; [prototype-result.json](prototype-result.json) is
byte-identical to the delivered file.

```sh
python3 -m venv .venv
.venv/bin/python -m pip install sympy==1.14.0 mpmath==1.3.0
.venv/bin/python stress_prototype.py --output prototype-result.json
```

## Implementation

Tests: `SolverStressPrimitiveTests`, `SolverStressBeamTests` and
`CombinedBendingStressIsCertifiedInEveryMode` in
`tests/SpanDraft.Numerics.Tests`, and `InstalledBendingStressBridgeTests` in
`tests/SpanDraft.Tests`.

Beam references use the exact Hermite oracle of the stored bits, moments
interpolated per element at four exact points, J^-1 and the rotation formed
independently, and the stored contour about the retained computed centroid.
Straight-sided sections give one stress polynomial per vertex, with stationary
points from Sturm sequences. The eight parametric families on a cantilever with
a tip force have the closed-form support of their outer boundary at the clamp.
Containment of the extreme, the gap at the actual witness and the error bound
are checked separately.

Recorded on macOS ARM64 (Apple M5), Release, second call on a solved result
(diagnostic values, no threshold):

| Case | Splits | Time | Allocated |
| --- | ---: | ---: | ---: |
| Rectangle (PA1) | 0 | 3.1 ms | 0.94 MiB |
| Rounded rectangular tube, 0.37 rad | 0 | 22 ms | 6.7 MiB |
| Three segments, fixed-fixed | 0 | 14 ms | 4.4 MiB |

Over the beam cases of the tests the search needed at most 10 splits and the
largest (U - L) / T of a published interval was 0.64.

For line loads of -2^55 and +2^55 N/m that cancel to 2t - 1 on a cantilever,
the certificate holds with Value 0 and the interval of about -21 to 32 MPa,
since T is then about 3e14 Pa.

## Local acceptance (2026-12-07, macOS ARM64)

```sh
./scripts/agent build
./scripts/agent test numerics
./scripts/agent test product
dotnet build validation/SpanDraft.Validation.sln --configuration Release
dotnet test --solution validation/SpanDraft.Validation.sln --configuration Release --no-build --no-restore
dotnet run --project validation/dotnet/SpanDraft.Validation.Runner --configuration Release --no-build -- compare \
  --report validation/results/acceptance-combined-bending-stress.json
./scripts/agent verify diff
./scripts/agent verify ignored-sources
```

Numerics 1704 of 1704, Product 4812 of 4812, Validation tests 469 of 469 and the
comparison passed. The new solver source SHA-256 and the CI pin are recorded in
[VALIDATION.md](../../../../docs/VALIDATION.md#current-acceptance). No mutation
campaign and no legacy capture were run. The floating-point mode
test ran with the ARM64 modes only; the x86-64 modes and Windows are covered by
CI, which has not run yet.
