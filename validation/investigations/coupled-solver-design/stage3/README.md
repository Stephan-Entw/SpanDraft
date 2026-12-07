# DEV-96 Stage 3: independent solver acceptance

Verdict: **PASS** (21 of 21 cases), fully accepted: locally verified on macOS
ARM64, independently reviewed and approved, and
[CI run 47826693454](https://github.com/Stephan-Entw/SpanDraft/actions/runs/47826693454) of `3e017cb`
passed all jobs. Machine-readable result: [result.json](result.json).

- Reference revision: `f175853`. The solver and Core sources are unchanged
  since then; Stage 3 changes tests and adds this evidence only.
- Solver source SHA-256:
  `6ea0559d961a663f92e479e549205d51954348d66cb1e0195a6627d84596a9e6`.
  After the approval it became the CI pin, replacing `4e95f6cc...`, and the
  temporary DEV-96 exception was removed. The accepted comparison report is
  [acceptance-coupled-bending.json](../../../results/acceptance-coupled-bending.json).
- Tests: `tests/SpanDraft.Numerics.Tests/SolverCoupledAcceptanceTests.cs`.

## Reference methods

- **PA** (principal axes). The stored direction `d` of principal axis 1 gives
  the exact projectors `d dT / n` (stiffness `E I2`) and `dperp dperpT / n`
  (stiffness `E I1`), `n = dy^2 + dz^2`. The projectors split the global z
  load, each part is solved by a closed scalar Euler-Bernoulli polynomial in
  exact rationals, and the two solutions are added. No product compliance
  matrix, transfer equation or finite-element matrix is used. The sections come
  from Core geometry through the product adapter. All eight field components
  at both beam ends and five interior positions and every force and moment
  reaction lie within the certified bounds. In-test controls: exchanged
  principal moments and a mirrored axis are not enclosed.
- **MS** (multi-segment). The existing exact rational Hermite oracle of the
  stored bits: all fields on both sides of every event station, three interior
  positions per piece and every reaction; exact global force and moment
  equilibrium in y and z. D: statically determinate, I: indeterminate,
  S: springs, R: moment releases. MS-D1 has coupled and decoupled neighbours.
- **NP** (numerical profile). The existing fixtures with their specified
  acceptance; accepted results are checked against the Hermite oracle.

## Matrix

`n` is the reduced dimension, `mu` the contraction parameter and Quotient the
largest certified `B / (tau S)`; acceptance needs at most 1. A dash marks a
value that does not exist for the case.

| ID | Case | Expected | Actual | Path | n | mu | Quotient | Rejection (cause, phase) | Verdict |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA1 | rotated rectangle, cantilever with tip force | accepted | accepted | Coupled | 8 | 5.3e-16 | 3.5e-07 | - | PASS |
| PA2 | rotated rectangle, cantilever with linear line load | accepted | accepted | Coupled | 8 | 1.1e-15 | 1.5e-06 | - | PASS |
| PA3 | unequal angle section, cantilever with tip moment | accepted | accepted | Coupled | 8 | 1.5e-15 | 7.8e-08 | - | PASS |
| PA4 | pinned and roller, oblique installation, uniform load | accepted | accepted | Coupled | 8 | 5.1e-16 | 2.3e-07 | - | PASS |
| MS-D1 | determinate cantilever, coupled and decoupled neighbours | accepted | accepted | Coupled | 24 | 2.3e-15 | 4.9e-07 | - | PASS |
| MS-D2 | determinate overhanging beam | accepted | accepted | Coupled | 24 | 1.1e-14 | 1.4e-06 | - | PASS |
| MS-I1 | indeterminate fixed-fixed beam, four sections | accepted | accepted | Coupled | 28 | 7.5e-15 | 2.9e-06 | - | PASS |
| MS-I2 | indeterminate continuous beam on four supports | accepted | accepted | Coupled | 34 | 1.4e-14 | 7.9e-07 | - | PASS |
| MS-S1 | vertical spring | accepted | accepted | Coupled | 24 | 2.7e-15 | 2.7e-07 | - | PASS |
| MS-S2 | rotational spring and combined springs | accepted | accepted | Coupled | 32 | 9.0e-15 | 9.4e-07 | - | PASS |
| MS-R1 | moment release in a propped cantilever | accepted | accepted | Coupled | 21 | 4.2e-15 | 1.0e-05 | - | PASS |
| MS-R2 | two moment releases | accepted | accepted | Coupled | 40 | 1.3e-14 | 1.1e-06 | - | PASS |
| NP-K4 | K4 | accepted | accepted | Coupled | 8 | 5.1e-16 | 3.6e-07 | - | PASS |
| NP-K8 | K8 | accepted | accepted | Coupled | 8 | 5.6e-16 | 3.6e-07 | - | PASS |
| NP-C13a | C13a | accepted | accepted | Coupled | 12 | 2.4e-14 | 5.6e-03 | - | PASS |
| NP-C13b | C13b | accepted | accepted | Coupled | 12 | 2.4e-14 | 5.6e-02 | - | PASS |
| NP-C14 | C14 | rejected | rejected | Coupled | 4 | 3.0e-07 | 1.7e+09 | Gate, output gate (Side); first: Side Mz at x = 0 | PASS |
| NP-C5-4 | C5-4 | accepted | accepted | Coupled | 8 | 5.6e-16 | 1.9e-07 | - | PASS |
| NP-N2 | N2 | rejected | rejected | none | - | - | - | NumericalRange, shared range check | PASS |
| NP-B6-F2a | B6-F2, dispatch | rejected | rejected | ScalarFastPath | - | - | - | NumericalRange, scalar kernel | PASS |
| NP-B6-F2b | B6-F2, forced coupled | accepted | accepted | Coupled | 16 | - | 0 | - | PASS |

NP-B6-F2a and NP-B6-F2b are the same unloaded decoupled model: the dispatch
takes the scalar fast path, which rejects in its own spring normalization,
while the forced coupled path (test seam only) returns the exact zero solution.
This is the accepted rule of design section 11.12.

## Targeted negative controls

Eight mutants of the block 6 catalogue, each applied in an isolated copy and run
against the new class only. This is not a repetition of the campaign.

| Mutant | Mutation | Failing cases |
| --- | --- | --- |
| M01 | sign of N_yz | 17 of 21 |
| M03 | I1 <-> I2 | 17 of 21 |
| M08 | release also frees psiY (Mz released) | 2 of 21 |
| M11 | wrong section assignment of the transfer coefficients | 10 of 21 |
| M12 | moment jump m+ - m- = +c | 6 of 21 |
| M13a | sign of the translational spring | 2 of 21 |
| M13b | sign of the rotational spring | 1 of 21 |
| M20 | y/z reactions swapped | 17 of 21 |

## Gates

| Gate | Result |
| --- | --- |
| Product build | passed |
| Numerics tests | 1581 passed |
| Product tests | 4790 passed |
| Validation solution tests | 469 passed |
| Fresh `compare` without `--actual` | PASS: 40 cases, 5088 external and 3137 analytical comparisons, 228 metamorphic tests |
| `verify diff`, `verify ignored-sources` | passed |

## Reused Stage 2 evidence

Not repeated, since the solver sources are unchanged:

- Legacy before/after comparison: 14,844 inputs bit-identical
  ([result](../block6/legacy-comparison/result.json)).
- Mutation campaign: 48 mutants, 47 killed, M30c proven equivalent
  ([result](../block6/mutation/result.json)).
- E8 floating-point modes on Windows x86-64 and macOS ARM64:
  [CI run at `f175853`](https://github.com/Stephan-Entw/SpanDraft/actions/runs/47821755874).
- Stability, reflection, exact half turn, the 90 degree references,
  equilibrium, energy, reciprocity and the decoupled fast path against the
  forced coupled path: see [traceability](../stage2-traceability.md); these
  tests are part of the Numerics run above.

## Reproduce

```sh
SPANDRAFT_ACCEPTANCE_RESULT=/tmp/cases.json \
  ./scripts/agent test numerics -class SpanDraft.Tests.SolverCoupledAcceptanceTests
```

The run writes the platform and `cases` fields of `result.json`. The other
fields record the gate runs above; the fresh comparison follows
[validation/README.md](../../../README.md).

## Limits

- PA covers single-section, statically determinate beams.
- MS and NP exercise the installed kernel; the public result mapping is covered
  by `SolverInstalledApiTests`.
- The application gate for installed beams stays closed.
