# Coupled bending solver — Stage 2 verification specification (DEV-96)

Status: proposed Stage 2 acceptance contract, for independent design review.
Read [the technical design](COUPLED_SOLVER_DESIGN.md) and the frozen
[mechanics](COUPLED_BENDING.md) first. Baseline: commit
[813495f](https://github.com/Stephan-Entw/SpanDraft/commit/813495f3f12bfff687531d067abc5394b33994a7).
This is a test and evidence specification, not a report of a completed
production implementation. Follow [TESTING.md](TESTING.md), including test
integrity, independent expected results and risk-based verification.
Do not weaken existing test contracts or change pinned numerical references
without explicit approval.

## 1. Reference hierarchy

Use independent evidence at three levels:

1. Frozen analytical mechanics and literal fixtures in COUPLED_BENDING.md:
   signs, directions, physical boundary conditions and known exact results.
   For rational fixture rotations, compare exact rational reference cases
   with the intended exact stiffness; when testing product angle conversion,
   separately account for upstream geometry/installation rounding.
2. Exact mechanics of stored Binary64 inputs: interpret E, I1, I2, dy, dz,
   coordinates, loads and spring stiffnesses as exact rationals. A test
   adapter may extract these bits from the product snapshot. Independently
   form the unrounded tensor from projectors and solve the exact mechanics.
   Never import the rounded projection or the production compliance
   implementation as the expected answer. This is the numerical solver
   reference, distinct from upstream approximation.
3. Independent certified-arithmetic assertions: verify each enclosure
   (coefficients, RHS, residual, adjoints, contraction, state, fields,
   reactions and SI gate) against exact or independently bounded values.
   The final result matching a plausible reference does not prove that the
   advertised error enclosure is sound.

The existing test-only rational Hermite oracle in
`tests/SpanDraft.Numerics.Tests/SolverReference` is the primary independent
global reference. Preserve its independence from Core/Solver production
implementation, adapters, geometry/installation, and Math.NET. Keep its
inputs as rational data. Extend it for the missing capabilities below.
Do not use the proposed transfer implementation as its own oracle.

### 1.1 Complete the reference oracle

- Use two cubic Hermite displacement components per element, with nodal
  displacement and slope in each direction and exact K = integral B^T E J B.
  Split at all section boundaries, supports, releases, point events and load
  endpoints. A test mesh may contain extra subdivision without changing
  mechanics. A production mechanical station is a different concept.
- Duplicate only the left/right psiZ DOF at a release. Keep both
  displacements and psiY shared. No artificial hinge at a section change.
- Add rigid z translation with rotational spring, z-only translation and
  rotation springs; use radial fixed/pinned/roller semantics. Check axial
  constraint separately (the oracle has no axial strain mechanics).
- Use exact consistent nodal loads from integrating shape functions times
  each constant or linear q on its element. Support overlapping/clipped
  loads and sign changes. Nodal point force and moment are conjugate to
  the appropriate DOFs; no moment acts on an undefined released side.
- Recover exact interior fields, not just cubic interpolation under load.
  For q(t)=q0+q1 t, form the particular polynomial
  wp(t)=H(q0 t^4/24+q1 t^5/120), subtract its own cubic Hermite endpoint
  interpolant, then add this zero-endpoint-value/slope correction to the
  nodal interpolant. Derive psi=w', m=E J w'', v=m'. This solves the
  element differential equations and preserves the exact nodal solution.
- Compute rigid reactions from the independent constrained equilibrium
  residual and elastic reactions from the spring law. Compare both
  one-sided internal fields and externally applied loads. Validate the
  oracle itself against the frozen cantilever literals, closed forms,
  subdivision, energy and reciprocity identities.
- Independently assemble an exact reduced transfer system for coefficient,
  RHS and verification-internal assertions as needed. This is a second
  numerical reference, not a replacement for the Hermite mechanics check.

## 2. Acceptance matrix

All IDs below are mandatory unless a justified, explicitly approved
contract change replaces a criterion with equivalent or stronger evidence.
Keep a traceable table linking ID to test name, reference, outcome and any
negative control. A build error is not an adequate numerical regression
test. Separate exact-input numerical accuracy from geometric-input accuracy.

### A — Mechanics

| ID | Case | Required result |
| --- | --- | --- |
| A1 | Rotated rectangle, frozen alpha and -alpha | All eight fields and reactions match the analytical/reference solution, signs included |
| A2 | Sharp L section | Frozen displacement and slope literals; correct global fields and reactions |
| A3 | Point moment at tip and internal event | Correct negative moment jump, unchanged shear, continuous kinematics except legal releases |
| A4 | Constant distributed load | Analytical interior fields and reactions, not just nodes |
| A5 | Linear distributed load including sign change | Exact degree-five displacement recovery, all eight fields, clipped intensity and reaction checks |
| A6 | Multiple segments with different orientations | Global state continuity and exact reference, including +alpha/-alpha fixture |
| A7 | Different E and principal moments | Correct interval-specific compliance, no wrong section at boundary |
| A8 | Point loads at support/section boundary/end | Exactly one inclusion, correct one-sided fields |
| A9 | Overlapping/coincident and canceling loads; self-weight | Exact linear superposition in the reference; identical treatment of equivalent z primitives |
| A10 | Reactions | Global force and generalized moment equilibrium in both directions within directed propagated bounds |

Frozen minimum tip-force fixtures (E=L=1, Pz=-1, see COUPLED_BENDING.md):

| Case | wy(L) | wz(L) | psiY(L) | psiZ(L) |
| --- | --- | --- | --- | --- |
| Rectangle, 0 | 0 | -2 | 0 | -3 |
| Rectangle, 90 degrees | 0 | -1/2 | 0 | -3/4 |
| Rectangle, +alpha | 18/25 | -73/50 | 27/25 | -219/100 |
| Rectangle, -alpha | -18/25 | -73/50 | -27/25 | -219/100 |
| Sharp L | -16/105 | -44/105 | -8/35 | -22/35 |
| +alpha then -alpha, half spans | 27/50 | -73/50 | 27/50 | -219/100 |

Include the frozen applied-moment and intermediate two-segment values.
These literals define the exact rational fixtures, not a demand for bitwise
equality of arbitrary rounded angle conversions. Also test real product
geometry at cardinal and oblique angles through the public solver with
independent stored-bit reference and separately verified tensor conversion.

### B — Stability and boundary conditions

| ID | Case | Required result |
| --- | --- | --- |
| B1 | Pinned at 0 + z translational spring at L | Planar stable, installed unstable, even for decoupled installed tensor |
| B2 | Pinned + psiZ spring | Lateral mechanism, including zero loads |
| B3 | Two distinct radial restraints with axial restraint | Lateral stability independent of orientation, coupling and stiffness ratio |
| B4 | Only rollers | Axial mechanism despite sufficient radial bindings |
| B5 | Fixed at 0 + free interior release | Vertical mechanism, no false lateral release |
| B6 | Fixed + release + z spring beyond it | Stable; spring binds remaining vertical mode |
| B7 | Multiple releases and combinations of supports/springs | Exact rank equals independent energy-matrix nullity; stable and unstable cases |
| B8 | Bit-adjacent distinct support positions | Exact kinematic distinction; a subsequent range/proof failure is not instability |
| B9 | Mechanism plus out-of-range E*I or loads | UnstableModel takes precedence after valid Core model |
| B10 | Unloaded mechanism; nonzero loads with zero assembled resultant | Never bypass stability; only all exact-zero primitives use unloaded fast path |
| B11 | Rigid translation with rotational spring | Wz rigid; Wy remains free; absence of lateral spring reaction |
| B12 | Release and legal coincident force/support/section boundary | My exactly zero both sides, psiZ may jump, psiY and Mz continuous; nonzero Mz/vertical curvature allowed |

Also test illegal coincidences and invalid model precedence using the
existing Core rules; axial presence and zero reaction; the union of
coincident rigid restraints; positive spring stiffness regardless of its
magnitude for the exact nullspace test. Include multiple stable systems
with actual nonzero lateral reactions and an internal release transmitting
nonzero Mz. Verify reduced dimension n=8N-4-r-h and exact row/column
bijection for varied legal topologies, independent of load event count.

### C — Coefficients and certified global system

| ID | Case | Required result |
| --- | --- | --- |
| C1 | Exact rational compliance | Each normalized coefficient agrees with independently inverted exact, unrounded tensor |
| C2 | Direction not exactly unit length | Exact squared norm in denominator; distinguish from unnormalized projectors |
| C3 | Strong anisotropy and extreme binary exponents | Preserve both principal moments; avoid intermediate product overflow/underflow; no ratio cutoff |
| C4 | Indefinite or singular rounded projection | No projection inversion or determinant-based mechanical rejection |
| C5 | Subnormal direction and stored structural zeros | Bit-exact classification; nonzero direction remains nonzero even if projected Iyz=0 |
| C6 | Transfer coefficient range and normal-boundary neighbors | Exact nonzero cannot become an unbudgeted matrix zero; typed range rejection when required |
| C7 | Matrix and RHS | Exact data, normalized and equilibrated, enclosed in entrywise bounds including load interpolation and off-diagonal terms |
| C8 | Residuals | Exact residual enclosed by certified residual + rounding + matrix/RHS data terms |
| C9 | Adjoints and contraction | Every stated inequality encloses exact values; finite positive weights, mu<1, conservative directed bound |
| C10 | State error | Every component of exact reduced/full solution lies in the reported bound |
| C11 | Back-scaling and SI threshold | Include normalized/state loss and SI loss; test exact threshold and adjacent accepted/rejected values |
| C12 | Failed certification | Correct cause for zero pivot, range, missing contraction, or output gate; no partial or planar fallback |

For C1-C6 cover zero, both signs, subnormal and normal boundaries,
near-isotropy, extreme anisotropy, exact powers and neighboring bits,
normal outputs from extreme products, large finite inputs, exact zero
coupling and nonzero coupling with a rounded-zero projection. Include
the deterministic indefinite-projection fixture of Stage 1 and
I1=MaxDouble, I2=Epsilon, d=(1,Epsilon) at the stored-bit boundary.
Separate tests of local algebra/dispatch from tests that require the full
model to satisfy all analysis range rules. The latter extreme may
legitimately fail the solver range gate; it must not be reclassified as
mechanically decoupled or unstable.

Positive acceptance is mandatory, not merely safe rejection. At minimum
all nondegenerate frozen fixtures and ordinary engineering-scale mixed
segment, spring and release fixtures must solve and pass the output gate.
Include stable loaded oblique cantilever cases with synthetic exact
principal stiffness ratios 10^4 and 10^8 (e.g. weak stiffness 1, strong
stiffness ratio, length 1, unit tip force, direction (4/5,3/5) or stored
Binary64 equivalents) as explicit positive test targets. Include an
indeterminate multi-section model with substantially different principal
stiffnesses and orientations. Choose and pin the detailed positive
fixture set before implementation. This is not a universal promise for
every topology at those ratios. Investigate unexpected proof failures;
do not quietly drop a positive fixture or relax tau. For more extreme
cases a typed, explained range/proof failure is acceptable. Report
attempted, accepted and rejected cases by category, not just successes.

### D — Fields, reactions and events

| ID | Case | Required result |
| --- | --- | --- |
| D1 | Left/right limits at load, support and section events | Correct force and moment jumps, no averaging |
| D2 | Beam ends | Both query sides select physical inward limits |
| D3 | Continuous station kinematics | Bitwise shared prescribed/continuous values |
| D4 | Directional release | Only psiZ may jump; no loss of transmitted Mz |
| D5 | Spring reactions | Independently enclosed jump and spring law, consistency comparison and deterministic smaller-bound choice |
| D6 | Interior field under constant/linear/overlapping/clipped load | Exact Hermite-plus-bubble reference and certified component bounds |
| D7 | Bit-adjacent positions and tiny local distances | No new numeric range failure after successful whole-piece certification |
| D8 | Continuous output gate | Uniform enclosure and SI range proof for every open piece, not point sampling |
| D9 | Component extrema | Correct root/candidate coverage against independent reference; values reproducible at published x/side |
| D10 | Null reaction vs absent reaction | Explicit presence per direction, including zero axial or decoupled lateral reaction |

Test opposite endpoint sides separately, cancellation of signed terms,
large normalized compliance and tiny distances, and short load intervals
far from origin. For D8 audit every positive majorant, range bound,
denominator and normalization/underflow term against the chosen query
evaluation order. Test an adversarial interior cancellation case where
the endpoint computed errors or field values alone are insufficient.
Independent rational checks at interior points are additional evidence,
not a substitute for the uniform proof. For D9 retain root completeness
and position checks separately from field-value certification; do not
extend to resultant/stress extrema in this stage.

### E — Compatibility, application boundary and modes

| ID | Case | Required result |
| --- | --- | --- |
| E1 | PlanarAxis | Existing scalar output, stability, ordering, error codes, proof and acceptance unchanged |
| E2 | Fully decoupled installed stable model | Vertical mechanics matches scalar input with actual installed vertical EI; full stability first |
| E3 | Decoupled lateral solution | All modeled lateral fields exactly +0, reactions present only in bound directions |
| E4 | Mixed coupled/decoupled segments, all installed | One global coupled solve; possible nonzero lateral fields even in decoupled neighbor |
| E5 | V6 | Existing representation and round-trip semantics unchanged |
| E6 | V1-V5, historical projects | Still planar; no hidden installed conversion or changed mechanics |
| E7 | Application/engineering gate | Direct coupled solver succeeds; application refuses Installed in a typed way; direct engineering cannot silently use M/W or invalid BendingAxisProperties |
| E8 | Gradual, FTZ, DAZ, FTZ+DAZ | Bit-based zero classification and certified arithmetic remain correct in supported execution modes |
| E9 | Axial | u and N exact +0; reaction presence preserved |
| E10 | Current planar validation | Fresh acceptance fully PASS, original accepted report/hash pin unchanged |

Exercise legacy ReactionY as the vertical alias, explicit new y/z
reaction names, distinction between unmodeled planar and exact-zero
installed fields, invalid side/position handling and original BeamModel
identity. A direct solver result must not inadvertently activate old
engineering through BeamAnalysis, desktop or reporting. Check the
application's Core validation precedence.

For E8 test a managed-code dispatch using already constructed stored
tensor bits under supported floating-point modes. Record actual mode and
platform; demonstrate that DAZ comparison mutation is caught on a
platform where it is meaningful. Upstream geometry construction under
altered modes is a distinct, unproven contract. The native SSE probe
is not sufficient to mark the .NET check passed. If an environment
cannot exercise a mode, report the check as blocked with the remaining
platform verification needed, not as success.

## 3. Mathematical invariants and metamorphic tests

Use exact reference transformation rules and account for any rounded input
changes. Do not equate exact mechanical invariance with bitwise equality
of separately solved and rounded numerical candidates.

| Invariant | Check |
| --- | --- |
| Global y reflection | Reflect all authoritative directions in y (equivalently flip coupling sign); wy, psiY, Mz, Vy and corresponding reactions flip; z values unchanged |
| Exact half turn | d and -d represent identical mechanics; use symbolic/exact transformations, not rounded a+PI |
| Quarter turn | For exact transformed tensor, verify appropriate solution; simple swapping of results needs transformed loads and restraints too |
| Load scaling | All fields and reactions linear in common load factor |
| Elastic scaling | Multiply E and all spring stiffnesses by common factor; displacement/slope inverse, resultants/reactions invariant |
| Subdivision | Split identical material/tensor interval at exact position; unchanged exact fields, with correct event ownership |
| Permutation | Deterministic sorted mechanical/load inputs and outputs |
| Zero load event | Adds output event only; matrix, mechanical unknown count and stiffness unchanged |
| Equivalent load decomposition | Identical exact mechanic, no accidental cancellation shortcut |
| Reciprocity | Maxwell-Betti equality of work-conjugate load/displacement pairs on same stable structure |
| Energy | Exact positive strain/spring energy; total load work equals twice stored elastic energy for zero prescribed supports |

Use the same reference for each physical invariant, compare certified
computed outputs within justified propagated bounds. For root checks use
independent exact rational polynomial isolation or validated high-precision
reference, not the product root finder. At a moment release compare
the correct conjugate side; do not invent an applied released-side moment.

## 4. Targeted negative controls

The following mutations are proposed coverage requirements, not a
claim that they have been run. Temporary mutations must leave the baseline
source restored even on timeout or interrupt; report compile failures,
assertion failures, timeouts and surviving mutations separately. A surviving
mutation needs a stronger test or an explicit explanation of equivalence.

| Mutation | Principal checks |
| --- | --- |
| M01 Reverse compliance off-diagonal sign | A1, A2, A6, reflection |
| M02 Set coupling to zero | A1, C1, E4 |
| M03 Swap I1 and I2 | A1, C1, C3 |
| M04 Invert global rounded projection | C3, C4 |
| M05 Assume direction norm=1 | C2 |
| M06 Omit lateral stability | B1, B2, B10, E2 |
| M07 Treat z-only spring or rigid translation as radial | B1, B11, D10 |
| M08 Apply release to both directions | B5-B7, B12, D4 |
| M09 Enforce psiZ continuity at release | B12, D4 |
| M10 Zero both My and Mz at release | B12, D4 |
| M11 Use incorrect section/omit coupling across boundary | A6-A8, E4 |
| M12 Reverse point moment jump sign | A3, D1 |
| M13 Reverse translational/rotational spring term | B6, D5 |
| M14 Remove coefficient or RHS data error | C7-C10, adversarial exact enclosure test |
| M15 Bypass contraction proof | C9, C12, proof-failure fixture |
| M16 Skip continuous output gate | D7-D8, interior/range failure fixture |
| M17 Dispatch on rounded Projection.Iyz | C5, E4, E8 |
| M18 Floating equality instead of stored-bit zero | C5, E8 managed DAZ case |
| M19 Unloaded shortcut before stability/setup | B9-B10, E2 |
| M20 Swap y/z reaction result mappings | A10, D10, E9 |

Where necessary include distinct mutations for each spring sign, omitted
RHS or matrix bound, reduced-state mapping and endpoint event inclusion.
Critical proof mutations must be caught by evidence of an invalid
enclosure or an incorrectly accepted fixture, not just checking that
a method was called. Document the concrete counterexample for each
numerical mutation. Use bounded runtime per mutation/class and check
the restored diff before continuing.

## 5. Ordered development gates

These are six internal technical blocks within Stage 2, not six new issues
or automatic permission to edit. The reviewed implementation plan must
map actual files, data structures, arithmetic order and tests onto these
gates.

| Block | Required completion before advancing |
| --- | --- |
| 1 — numerical primitives | Exact rational coefficients, normalized range, bit-zero decisions, independent local bounds (C1-C6, E8 boundary) |
| 2 — mechanics/system | Exact rank, station/event ownership, reduced mapping and exact coefficient/RHS enclosure (B, A6-A9, C7) |
| 3 — verified state | Candidate, adjoints, directed contraction, exact state enclosure, classified rejections (C8-C12) |
| 4 — fields/reactions | Analytic one-sided fields, continuous proof and range, reaction consistency and component extrema (A, D) |
| 5 — result and dispatch | Full installed/planar boundary, scalar fast path, application refusal, persistence/legacy regression (E) |
| 6 — review and verification | All mandatory tests, mutation evidence, independent adversarial code review, full risk-based suites and fresh validation |

The existing acceptance matrix validates legacy results; it cannot alone
certify coupled mechanics. Stage 2 must already demonstrate independently
verified local fields, reactions and useful coupled solves. Stage 3 adds
the broader independent coupled acceptance campaign, challenges the range
and proof success profile, checks the extended oracle and certifies the
new solver baseline. Only after Stage 3 may the temporary source-hash
exception be removed and the approved baseline re-pinned. No postponement
of a known Stage 2 correctness defect to Stage 3.

### 5.1 Final Stage 2 report

- Record commit, source hash, platform/runtime, exact commands, test counts,
  skips, mutation results, exact oracle fixtures/seeds and outcomes.
- Run relevant focused tests with repository agent commands, full Product
  and Numerics, affected Desktop/analysis/persistence/recovery, and
  affected rendering/tooling/other modules as determined by dependency
  closure. Check `verify diff` and `verify ignored-sources`.
- Run the actual fresh independent Validation workflow/build, tests and
  acceptance compare. A `verify validation` instruction to run another
  workflow is not evidence that the workflow ran. Retain the approved
  planar accepted report and hash pin. Report new source hash and all
  acceptance counts. Branch-specific warning policy unchanged.
- Report coupled acceptance/rejection by reason and phase, including
  required positive fixtures, maximum certified error ratios, and proof
  contraction diagnostics. Report performance measurements (dimension,
  matrix memory, setup/solve/verification/evaluation timings and adjoint
  counts); do not claim theoretical complexity factors are measurements.
- Independently review implementation against the design, particularly
  exact coefficient range, errors in all nonzero/zero data entries,
  continuous majorants and failure precedence. Record remaining limitations
  and blocked platform checks explicitly.
- Require green CI on the actual commit and explicit user acceptance
  before declaring Stage 2 finished. Do not start Stage 3 or activate
  engineering/UI automatically.

## 6. Reproduced concept evidence (2026-12-06)

The scripts under
[validation/investigations/coupled-solver-design](../validation/investigations/coupled-solver-design/README.txt)
are the original independent concept investigation, preserved as historical
evidence. They are not product tests or a replacement for the oracle in
the Numerics test project. They were rerun with Python 3 and SymPy 1.14.0
while preparing this specification.

| Script | Reproduced result |
| --- | --- |
| spandraft_dev96_concept.py | 8 three-segment exact transfer vs Hermite cases, 896 field/reaction comparisons PASS |
| spandraft_dev96_rank.py | 160 exact nullity comparisons PASS; 81 stable and 79 unstable including axial test |
| spandraft_dev96_events.py | 80 exact convolution/composition cases, 640 components PASS |
| spandraft_dev96_compliance.py | 1200 spectral datasets, 3600 coefficients exactly agree with unrounded stiffness inversion; 2773 normal nonzero coefficient roundings <= u, max observed 0.9883151978835242 u |
| spandraft_daz.c | Four x86-64 SSE modes; DAZ makes stored Epsilon compare equal to zero, bits unchanged |

The compliance sample deliberately covers extreme exponents: 655 nonzero
coefficients outside the chosen normal range, 172 exact zeros, 711 of 1200
sets with both principal products in the finite normal range. These are
not practical-model solver acceptance rates. The deterministic Stage 1
fixture's projected determinant is exactly -2^-160 while I1 I2 > 0.

Limitations: the exact mechanics script uses rational stiffnesses and
point loads at its modeled stations, the rank script uses a finite topology
sample, the event script does not exercise production event assignment,
the compliance script does not run C# RoundExact, and the SSE test does
not execute the managed property/JIT. There is no coupled production C#
implementation or local C# test run in this investigation. The global
Binary64 proof, continuous output majorants, managed mode boundary and
actual solver acceptance remain to be established.

## 7. Independent review before implementation

Challenge the design and this specification rather than treating the
previous investigation as proof of all requirements. In particular:

- Try to falsify exact reference selection, scaling/range conditions,
  structural zero and one-round coefficient claims, including DAZ/FTZ.
- Verify equations and dimension count for every legal station combination;
  search for missing restraints or released-direction errors.
- Check every assumption of the shared numerical proof, including
  normalization and sparsity. Derive counterexamples to a weaker error
  budget. Review the continuous majorant construction and require an
  explicit, implementable enclosure proof.
- Challenge useful acceptance (not just numerical refusal) and integration
  boundaries. Check actual downstream consumers and repository instructions.
- Distinguish demonstrated errors, evidence-backed risks and unproven
  hypotheses. Report reproducible examples and residual uncertainties.

Review findings are resolved or explicitly accepted before a file-level
implementation plan is approved. Publication of this document is not a
Stage 2 implementation request or an implementation acceptance.
