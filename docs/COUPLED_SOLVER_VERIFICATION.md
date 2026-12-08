# Coupled bending solver — Stage 2 verification specification (DEV-96)

Status: acceptance specification after independent concept and follow-up
reviews (F1–F8, N1–N3, 2026-12-06); ready for implementation planning.
The implementation plan and its approval remain required.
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

For the path-specific range contract, B5-F1 (decoupled N2) enters the
scalar path with active EI = 2^-1000 and encloses the independent oracle.
Forced-general B5-F1 and coupled N2 retain their coupled preflight
refusals. For B6-F2a (the unloaded spring witness), the scalar preflight
rejects the spring normalized with active EI before entering the kernel.
B6-F2b still completes the forced coupled setup. The earlier acceptance
records retain their original semantics.

### B — Stability and boundary conditions

| ID | Case | Required result |
| --- | --- | --- |
| B1 | Pinned at 0 + z translational spring at L | Stable in both models; the spring guides Wy |
| B2 | Pinned + psiZ spring | Stable, including zero loads; the spring guides PsiY |
| B3 | Two distinct radial restraints with axial restraint | Lateral stability independent of orientation, coupling and stiffness ratio |
| B4 | Only rollers | Axial mechanism despite sufficient radial bindings |
| B5 | Fixed at 0 + free interior release | Vertical mechanism, no false lateral release |
| B6 | Fixed + release + z spring beyond it | Stable; spring binds remaining vertical mode |
| B7 | Multiple releases and combinations of supports/springs | Exact rank equals independent energy-matrix nullity; stable and unstable cases |
| B8 | Bit-adjacent distinct support positions | Exact kinematic distinction; a subsequent range/proof failure is not instability |
| B9 | Mechanism plus out-of-range E*I or loads | UnstableModel takes precedence after valid Core model |
| B10 | Unloaded mechanism; nonzero loads with zero assembled resultant | Never bypass stability; only all exact-zero primitives use unloaded fast path |
| B11 | Rigid translation with rotational spring | Wy and Wz rigid; PsiY rigid; PsiZ elastic |
| B12 | Release and legal coincident force/support/section boundary | My exactly zero both sides, psiZ may jump, psiY and Mz continuous; nonzero Mz/vertical curvature allowed |

Block 1 supersedes the spring expectations at baseline
`651b4d2a8136e08e11ffc05d4f53faa273d67e3d`. The
[independent reference data](../validation/investigations/dev96-block1/block1-reference.json)
give the guided cantilever fields and reactions and the exact rank enumeration.
Removing either lateral spring guide makes its associated cantilever test fail.
In F2, the lateral displacement is exactly zero throughout; the numerical
candidate polynomial can have an interior root from rounded state
coefficients. The candidate field enclosure must contain the exact zero.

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
Separate tests of local algebra/dispatch from the full model. C5 has
four distinct fixtures (see design section 3.1):

- Both signed zeros and exact cardinal directions: mechanically decoupled.
- I1=MaxDouble, I2=Epsilon, d=(1,Epsilon), E=L=1, fixed at 0, nonzero
  vertical tip load: mechanically coupled, stable, required NumericalFailure
  under normalized compliance/range rules. It must not reach scalar dispatch.
  Test classification separately: the full model could reject before the
  wrong branch is observable. This cannot be a test of upstream geometry
  construction in altered modes.
- I1=2^1023, I2=2^-1000, d=(1,2^-1023), E=L=1, fixed at 0,
  Pz=-2^100 at L: both SI principal stiffnesses normal, mechanically
  coupled, but exact normalized K2/K*=2^-2023 rounds to zero. Require
  NumericalFailure before either installed solve path and assert the
  scalar fast path was not entered. Check bit classification independently
  in each managed mode. A floating-comparison mutant can also fail the
  mandatory shared range check, so a failed solve alone cannot kill M18.
- I1=2*Epsilon, I2=Epsilon, beta=0.3, E=2^1000, L=1, fixed at 0,
  Pz=-1 at L: normal direction components, mechanically coupled despite
  projected Iyz=0. Both exact principal products are normal and normalized
  H is finite and normal. Required positive kernel fixture, with actual
  stored-bit independent reference and nonzero lateral displacement.
  Use a synthetic snapshot if public geometry cannot produce those inputs.

Construct these tensors in gradual mode before any altered-mode scope.
Ensure direct classification and data ingestion read bits, not floating
comparisons. No test may conflate subnormal moments with subnormal direction.

Positive acceptance is mandatory, not merely safe rejection. At minimum
all nondegenerate frozen fixtures and ordinary engineering-scale mixed
segment, spring and release fixtures must solve and pass the output gate.
Include stable loaded oblique cantilever cases with synthetic exact
principal stiffness ratios 10^4 and 10^8 (e.g. weak stiffness 1, strong
stiffness ratio, length 1, unit tip force, direction (4/5,3/5) or stored
Binary64 equivalents) as explicit positive test targets. For the stored-bit kernel tests use the following additional fixed positive
targets, all with E=L=1, both ends fixed, a single uniform qz=-1 over the
whole beam, sections [0,1/2] and [1/2,1], and no other loads or releases:

| Fixture | First section (I1,I2,d) | Second section (I1,I2,d) |
| --- | --- | --- |
| C13a | (10^4,1,(0.6,0.8)) | (2*10^4,2,(0.8,-0.6)) |
| C13b | (10^5,1,(0.6,0.8)) | (2*10^5,2,(0.8,-0.6)) |

Use the exact stored Binary64 components of the listed directions.
These are concrete acceptance targets, not already proven accepted cases.
The reviewer and follow-up numerical experiments do not establish their
actual Binary64 proof success. Pin detailed remaining ordinary cases
before implementation. Investigate unexpected proof failures; do not
quietly drop a positive fixture or relax tau. There is no global rho
cutoff; the selected indeterminate ratios are fixture choices only.

C14 is a mandatory negative certification fixture under the current
independent-box proof: fixed-fixed, single section, L=E=I2=1, I1=10^8,
d=(stored 0.6,stored 0.8), uniform qz=-1. Verify the exact initial resultants
[0,-1/12,0,1/2], the positive mechanical stability and normal coefficient
range. Reproduce the two in-box matrix-only witness solutions in the
review script. Their Vy half-separation is >2.387*tau*S_V,y, with S_V,y=1.
The original proof/output gate must reject this case as IllConditionedSystem
(no contraction or inadequate certified output), not InvalidModel,
UnstableModel or an artificial ratio-range rejection. This is a property of
the specified independent coefficient box and reference budget; not a
universal impossibility of certifying the exact model by other methods.
Do not use C14 alone as a negative control for multiple proof mutations:
a mutant can still reject for another reason. Check the violated enclosure
or gate decision directly with focused witnesses.

For other extreme cases a typed, explained range/proof failure is
acceptable. Report attempted, accepted and rejected cases by topology,
orientation, stiffness ratio and phase, not just successes.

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
Also pin the exact local coefficient rounding counterexample Hzz=1/2,
t in [0,1], c=t^2/4: endpoint discrepancies are zero, but at the actual
Binary64 point t=BitDecrement(1) the error is 2^-108. A maximum of actual
endpoint rounding discrepancies cannot be the uniform coefficient bound.
Test the uniform Bounded recurrence for addition, multiplication, division,
exact-zero shortcut and underflow loss against exact independent inputs;
include cancellation where stored Magnitude exceeds |Value| (e.g. Value=0,
Magnitude=2 multiplied by a nonzero operand with Magnitude=3). Require
uniform bounds to enclose the actual pointwise Bounded Magnitude and
Error, not only the mathematical exact field error. In particular test
that cancellation does not trigger an exact-zero shortcut and that
using only |Value| in the recurrence fails this focused check;
instantiate all divisor and range requirements. Verify that upper physical
field bounds include the other moment direction even when qy=0.
Independent rational checks at interior points are additional evidence,
not a substitute for the uniform proof. For D9 retain root completeness
and position checks separately from field-value certification; do not
extend to resultant/stress extrema in this stage.

### E — Compatibility, application boundary and modes

| ID | Case | Required result |
| --- | --- | --- |
| E1 | PlanarAxis | Existing scalar output, stability, ordering, error codes, proof and acceptance unchanged |
| E2 | Fully decoupled installed stable model | Three-way comparison: scalar fast path, test-only forced general coupled path, independent exact oracle; full stability first |
| E3 | Decoupled lateral solution | All modeled lateral fields exactly +0, reactions present only in bound directions |
| E4 | Mixed coupled/decoupled segments, all installed | One global coupled solve; possible nonzero lateral fields even in decoupled neighbor |
| E5 | V6 | Existing representation and round-trip semantics unchanged |
| E6 | V1-V5, historical projects | Still planar; no hidden installed conversion or changed mechanics |
| E7 | Application/engineering gate | Core-invalid keeps structured diagnostics; Core-valid Installed returns existing InvalidModel before Solve, even if unstable/out of range; direct engineering throws NotSupportedException before scalar access |
| E8 | Architecture-specific modes | x86-64: four MXCSR DAZ/FTZ combinations; AArch64: gradual and FPCR.FZ; stored-bit classification and solver proof under actual managed execution |
| E9 | Axial | u and N exact +0; reaction presence preserved |
| E10 | Current planar validation | Fresh acceptance fully PASS, original accepted report/hash pin unchanged |

Exercise legacy ReactionY as the vertical alias, explicit new y/z
reaction names, distinction between unmodeled planar and exact-zero
installed fields, invalid side/position handling and original BeamModel
identity. A direct solver result must not inadvertently activate old
engineering through BeamAnalysis, desktop or reporting. Check the
application's Core validation precedence and distinct technical diagnosis
for the temporary application gate. No new public failure code. The
existing desktop IncompleteModel mapping is a known temporary presentation
limitation, not a reason to add an unhandled enum member. Verify direct
solver failure codes independently of the pre-Solve application refusal.
For E2 exercise both cardinal axes, differing segments, vertical springs,
releases, loaded/unloaded models and zero reaction presence. The forced
coupled path is an internal test seam only. Compare exact references and
certified errors, not an unconditional bitwise identity between algorithms.

For E8 test managed-code dispatch and representative coefficient/range,
state proof and field evaluation cases using mechanical snapshots created
before altering the floating-point environment. Record architecture, OS,
runtime, actual control register values and effective mode. A minimal native
helper may set/read/restore MXCSR or FPCR on the calling thread; report
this new shared test infrastructure explicitly as required by AGENTS.md; isolate
the test from other suites, do not cross async/thread boundaries, restore
original bits in finally/cleanup, and independently verify the mode is
active during the relevant managed operations. Catch the floating-compare
mutation with the subnormal direction fixture on a mode where it differs
from the bit test. A native comparison probe or Python simulation alone
cannot mark managed E8 passed. Do not expect separate x86 DAZ/FTZ modes on
AArch64. Upstream geometry creation under these modes is not claimed.

If local infrastructure cannot exercise a required architecture, report
that specific check as blocked, with compensating exact arithmetic/bit
checks and concrete platform verification plan. Local Block 1 can proceed
conditionally with that documented deferral; by Block 6 the managed
checks on both architectures must pass (locally or in an appropriate CI
job). No final Stage 2 acceptance with E8 silently skipped.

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
| M07 Omit the lateral guide of a vertical restraint | B1, B2, B11 and the guided cantilever fixtures |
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
| M21 Use Kmin instead of Kmax in the lower reference | C11, direction-specific scale fixture |
| M22 Merge y/z lower scales | C11, one direction exceeds own budget but fits other |
| M23 Replace ThresholdDown with round-to-nearest division or diagnostic ratio | C11, exact boundary witness |
| M24 Use actual endpoint rounding error maximum as the uniform bound | D8, t=BitDecrement(1) coefficient witness |
| M25 Omit cross-direction term in physical magnitude upper bound | D7-D8, nonzero orthogonal moment and curvature |
| M26 Move application gate after Solve or skip Core validation | E7, unstable/range/invalid Installed fixtures |

Where necessary include distinct mutations for each spring sign, omitted
RHS or matrix bound, reduced-state mapping and endpoint event inclusion.
Pin local gate counterexamples rather than relying solely on C14. For
M21 use L=F_exc=S_M=1, Kmax=100, Kmin=1, A_psi=0 and error 5e-9:
correct S_psi=0.01 rejects, incorrect Kmin scale accepts. For M22 use
S_y=1, S_z=100 and B_y=5e-8: correct y gate rejects, shared max accepts.
These are isolated gate-input fixtures, not claimed beam solutions.
For M23 require both layers, with D=1 and r=RN(1/100000000):

- Isolated threshold comparison: b=r must reject and b=BitDecrement(r)
  must accept under b<=ThresholdDown(D). The nearest-division mutant
  accepts b=r. These b values are the already inflated SI bounds.
- Actual output gate: use denominator=1 and exponent=0. With the existing
  two outward additions of lambda, input bound=BitDecrement(BitDecrement(r))
  produces BoundSI=r, which must reject but is accepted by the nearest-
  division mutant. The input three decrements below r produces BoundSI
  one decrement below r and must accept. Assert the actual BoundSI,
  DenominatorSI and decision; if a separately proved gate changes the
  inflation sequence, derive a new end-to-end witness for that sequence.
  The review script emulates these operations but does not execute C#.

For M24 test the uniform coefficient bound itself with the exact interior
rounding discrepancy; an unrelated rejection is not detection. For M25
choose m_j=0, m_other nonzero, H_j,other nonzero, zero q_j; the required
upper curvature bound is nonzero. Add actual model fixtures that exercise
these contracts where useful. For M14 verify exact A*,b* containment
and candidate-error enclosure directly; include a fixed-fixed oblique
rho=10^6 reference case, with independent exact and rounded-data solves.
Do not treat every perturbation witness as the actual input error.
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
| 1 — numerical primitives | Exact rational coefficients, normalized range, bit-zero decisions, independent local bounds (C1-C6); architecture-specific E8 may be locally deferred only as documented above |
| 2 — mechanics/system | Exact rank, station/event ownership, reduced mapping and exact coefficient/RHS enclosure (B, A6-A9, C7) |
| 3 — verified state | Candidate, adjoints, directed contraction, exact state enclosure, classified rejections (C8-C12) |
| 4 — fields/reactions | Analytic one-sided fields, continuous proof and range, reaction consistency and component extrema (A, D) |
| 5 — result and dispatch | Full installed/planar boundary, scalar fast path, application refusal, persistence/legacy regression (E) |
| 6 — review and verification | All mandatory tests (including deferred managed E8 mode checks), mutation evidence, independent adversarial code review, full risk-based suites and fresh validation |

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

### 6.1 Independent review and follow-up (2026-12-06)

The external concept review reported reproducing the four Python scripts,
400 additional exact reduced-system topology checks (216 stable, 184
unstable), agreement with frozen fixtures and spring signs, and an
AArch64 native FZ comparison experiment. Its scratchpad scripts were not
available for direct inspection here; these are reported reviewer results,
not rerun evidence. The reviewer did not execute a managed solver or
complete a coupled Binary64 proof.

The new [review follow-up script](../validation/investigations/coupled-solver-design/spandraft_dev96_review.py)
is an independent reproducible check of F1, F2 and F5. It constructs the
actual rounded coefficient centers for the fixed-fixed reduced system,
uses exact RHS and matrix-only perturbations inside the specified
one-round box, and solves both systems exactly. Results for d=(0.6,0.8):

| rho | Matrix-only witness half-width / (tau*S_V,y) |
| --- | ---: |
| 10^5 | 0.00238741314717 |
| 10^6 | 0.023874225475 |
| 10^7 | 0.238742349845 |
| 10^8 | 2.38742353844 |

At rho=10^8 with d=(0.8,0.6) the matrix-only value is 1.34292575669.
These are lower bounds on the required radius for the independent-box
proof, not predicted solver errors or acceptance rates. The script also
reproduces the representable interior rounding counterexample (2^-108)
and the normal-direction, subnormal-moment counterexample with projected
Iyz=0, coupling about 0.1957684, and ordinary normalized compliance.
It does not prove actual C# acceptance or the continuous gate.

Review disposition: F1 proof scope/fixtures (design 6.3, C13/C14), F2
uniform majorants (design 8.2, D8), F3 pre-Solve application gate (design
9, E7), F4 mode-specific verification and deferred local gate (E8), F5
separate subnormal direction/moment cases and corrected false implication
(design 3.1, C5), F6 cross-direction physical magnitude bounds (design
8.1), F7 focused gate mutations (M21-M26), F8 three-way fast-path checks
and bounded optimization/weight policy (design 7,10, E2). The mechanics
and frozen reference values remain unchanged. No general anisotropy limit
or new precision algorithm is introduced.

The focused follow-up review of 89c8018 gave Go for implementation planning,
with small findings N1–N3. It reproduced the review script, confirmed the
coefficient-box argument, and reported first-order station proof estimates
of 6.4e-5 and 6.4e-4 of tau*S for C13a/b. These are reviewer estimates, not
actual proof runs or evidence of the continuous gate. N1 is addressed by
separate threshold and full-gate witnesses; N2 by the extra normal-SI-
stiffness fixture, mandatory common range check and direct classification
assertion; N3 by bounding stored Magnitude instead of just |Value|. The
reviewer's scratchpad scripts were not inspected here. A native test
helper must be reported under repository instructions. No further full
concept review is required; the concrete implementation plan must still
be reviewed, including instantiated continuous majorants and all gates.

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

Concept review findings F1–F8 and N1–N3 are addressed in this revision.
Review the concrete file-level implementation plan before approval. Publication of this document is not a
Stage 2 implementation request or an implementation acceptance.
