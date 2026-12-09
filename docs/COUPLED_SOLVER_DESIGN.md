# Coupled bending solver — Stage 2 technical design (DEV-96)

> **DEV-96 correction (2026-12-08):** [Automatic bending compatibility](AUTOMATIC_BENDING_COMPATIBILITY.md) supersedes the homogeneous segment-mode invariant and regular-project activation workflow. It extends the existing verified scalar and coupled paths without redesigning their numerical kernels. The original design below remains the historical and numerical reference.

Status: design reviewed for implementation planning (F1–F8 and N1–N3,
2026-12-06). A concrete implementation plan and its approval are still
required. Not a
released capability, a completed verification, or permission to start Stage 2
implementation. Baseline: [813495f](https://github.com/Stephan-Entw/SpanDraft/commit/813495f3f12bfff687531d067abc5394b33994a7)
on `feat/coupled-bending`, with Stage 1 accepted. Issue:
[DEV-96](https://linear.app/stephan-projects/issue/DEV-96/reale-querschnittseinbaulage-mit-gekoppelter-biegung).

## 1. Authority, scope and decisions

[COUPLED_BENDING.md](COUPLED_BENDING.md) owns the frozen mechanics, signs,
installation semantics, authoritative tensor and analytical fixtures. This
document specifies the proposed Stage 2 solver design; it does not change
those contracts. [SOLVER.md](SOLVER.md) and the existing
[floating-point contract](../validation/investigations/solver-rework/FLOATING_POINT_CONTRACT.md)
continue to govern the legacy path. The companion
[verification specification](COUPLED_SOLVER_VERIFICATION.md) defines the
required evidence and gates. Consolidate these development specifications into
the permanent references after their purpose is fulfilled.

Stage 2 implements verified linear-elastic Euler–Bernoulli bending in the two
global transverse directions, with piecewise constant material and installed
section properties. Only Fz, qz (constant or linear), My and the existing
vertical self-weight load primitives are accepted externally. No arbitrary y
loads, torsion, eccentric load application, warping, shear deformation, axial
loading, buckling, continuously varying stiffness or general spatial frames.
Do not start combined stress or resultant-displacement extrema (Stage 4),
desktop activation (Stage 5), report changes, or a new format version.

Decisions for review:

- Keep the existing planar solver as a regression reference and production
  legacy path. Add a separate coupled analytical state-transfer path, not a
  meshed FE production solver.
- Use the principal representation, not the rounded global projection, as
  the exact mechanical reference. Form small normalized compliance and
  transfer coefficients by exact rational arithmetic and round once.
- Retain the existing verified Binary64 linear solve under its proven input
  conditions. No arbitrary regularization, relaxed gates, or fallback to a
  physically different planar problem.
- Installed models require full axial and two-direction kinematic stability
  even if every segment is decoupled. Use the existing planar kernel as an
  exact vertical fast path only after the installed stability check.
- Keep installed solutions behind an explicit application/engineering gate
  until later stages. Core model and V6 persistence remain valid independently
  of numerical analysis limits.

## 2. Existing implementation and reuse boundary

The current flow in SpanDraft.Solver is BeamModelAdapter -> StationModel ->
BendingPreparation and PreparedBendingLoads -> BendingSystem ->
BendingStateSolver -> BendingFields, BendingReactions and BendingOutputQuality
-> BendingResult -> BeamSolution. EulerBernoulliBeamSolver validates Core
first and currently rejects InstalledGeometry. The state system stores four
right-sided components per mechanical station and eliminates prescribed
zeros. Extra load events do not increase the matrix dimension.

| Existing component | Stage 2 disposition |
| --- | --- |
| BeamModelAdapter / MechanicalInput | Explicit installed adapter and snapshot; share primitive mapping, ordering and load data where appropriate |
| StationModel | Reuse exact station identity, tiling, event assignment and section ownership; derive rigid lateral guides from the vertical restraint flags |
| MechanicalStability | Reuse exact vertical rank; add independent lateral and axial decision |
| BendingPreparation / BendingSystem | Coupled normalization and eight-component assembly; do not overwrite planar formulas |
| BendingLoads / BendingExcitation | Reuse scalar external z-load integrals, clipping, sorting and excitation; no new public load directions |
| Binary64, Directed, Bounded, RoundCounted | Reuse under their documented assumptions |
| EquilibratedSystem, DenseLu, CertifiedResidual, BendingVerification | Reuse dimension-independent proof machinery under the coefficient contract in section 7 |
| BendingStateSolver / BendingSolveContext | Extract only small dimension-independent helpers where justified; keep legacy arithmetic/order stable |
| BendingFields / BendingReactions / BendingQuality | Coupled versions with derived error propagation and continuous gate |
| PolynomialRoots | Existing degree <= 4 component-extremum machinery; no Stage 4 higher-degree search |
| BeamSolution, BeamAnalysis, BeamEngineeringAnalysis | Explicit mode/result mapping and application boundary |

Keep the coupled internals in a dedicated area (e.g. Kernel/Coupled).
Suggested responsibilities: mechanical snapshot, stability, compliance,
preparation, system assembly, state solution, fields, reactions, output
quality, orchestration. These are responsibilities, not a mandated class count.
Do not introduce a general n-DOF framework or duplicate load integration.
Before sharing existing helpers, demonstrate unchanged legacy behavior.

## 3. Dispatch and exact reference

Validate Core before dispatch. PlanarAxis must continue to use its original
scalar mechanics, stability, range and output behavior. InstalledGeometry
takes an immutable snapshot of the installed principal moments, direction
bits, E, positions, supports, releases and external loads. A beam cannot mix
the modes. Installed stability precedes numerical range checks.

Installed branch selection:
1. Check axial, lateral and vertical stability as in section 5.
2. Classify every section using the exact stored direction bits.
3. For fully decoupled beams, use only active vertical EI products for the
   numerical range checks and common stiffness normalization, including
   mixed and manual beams. Both geometric principal moments must be positive
   and finite and the direction finite and nonzero. The unique lateral
   solution under zero lateral external loading is identically zero.
   Adapt the stored products to the scalar kernel, rounding each exact EI
   once with the existing error count, including subnormal operands.
4. For coupled beams and the internal forced-general comparison, check both
   principal EI products of each section, and solve the whole beam in global
   y/z. The same normal-range limits apply to the selected SI and normalized
   products on either path. A preflight or solver failure is terminal.

In the decoupled case, lateral displacements, slopes, internal moments and
shears are exact +0; lateral reactions exist (and are +0) only at restraints
that actually bind that direction. PlanarAxis has no modeled lateral fields.
For a stable unloaded installed model, exact-zero optimization is allowed
only after validation, stability and required numerical setup. A nonzero
stored load list whose resultant or assembled RHS cancels is not unloaded.

The solver reference is the exact mechanics of the stored authoritative
principal representation and stored mechanical primitives, including exact
E times I. Upstream geometry and angle calculation errors and intentional
canonicalization are outside the solver error budget. Do not recover the
original angle or change the canonicalized stiffness in the solver.

### 3.1 Structural zeros and floating-point modes

The current solver contract covers gradual underflow and loss from FTZ/DAZ.
The current InstalledSectionTensor.IsDecoupled uses floating equality to
zero. An x86-64 SSE experiment (see verification evidence) demonstrates that
a stored nonzero subnormal can compare equal to zero under DAZ. It is not a
.NET/JIT reproduction. Treat this as a concrete boundary risk, not proof of
an observed managed-code failure.

Use stored-bit zero tests (mask sign, compare magnitude bits to zero) for
installed dispatch, principal direction ingestion and any structural
coefficient classification. Make IsDecoupled itself bit-exact; this is a
small, explicit Stage 1 boundary correction, not a new tolerance. Document
and test the change. ExactUnits reads direction bits. Do not apply native
arithmetic to subnormal inputs before ingestion. The guarantee begins with
an already constructed mechanical snapshot; upstream geometry construction
under altered modes is outside this guarantee.

Test separately:

- A nonzero subnormal direction component in a noncanonicalized tensor.
  Let s be the smaller absolute direction component, g the larger (g>=1/2
  for the supplied near-unit direction), n=g^2+s^2 and rho=I1/I2. Failure
  of the frozen canonicalization implies
  rho > n^2/(g^2 s^2 (2^92-1)) >= g^2/(s^2 (2^92-1)).
  If 0<s<2^-1022 this gives rho>2^1950. Since K*>K1/2 and the larger
  diagonal of normalized H is at least K*/(2 K2), it exceeds 2^1948.
  A stable loaded snapshot of this kind must be classified coupled and
  rejected as NumericalFailure under section 6.2. Do not conflate this
  with a mechanism or silently take the scalar fast path. The unloaded
  path follows its required setup checks before returning exact zeros.
- Normal direction components with subnormal principal moments and zero
  rounded projected Iyz: I1=2*Epsilon, I2=Epsilon, beta=0.3. Here the
  absolute normalized coupling |Iyz|/sqrt(Iy Iz) is about 0.196 (the same
  correlation magnitude for H), not the normalized off-diagonal entry.
  With E=2^1000 the principal products
  are 2^-73 and 2^-74, and normalized compliance is ordinary. This is a
  mandatory positive coupled kernel fixture, not a mandatory rejection.
  The claim that a coupled rounded-zero projection requires a subnormal
  direction is false. Use an internal stored-bit fixture if a public
  geometry/material adapter cannot represent the synthetic section.
- Additional N2 witness: I1=2^1023, I2=2^-1000, d=(1,2^-1023), E=L=1,
  fixed at 0, Pz=-2^100 at L. Both SI principal stiffnesses are normal,
  but K2/K*=2^-2023 rounds to zero. The exact canonicalization criterion
  retains coupling and normalized H_yy exceeds MaxDouble. Require
  coupled bit classification, pre-dispatch NumericalFailure and no scalar
  fast-path entry. Under a floating-compare mutation, the mandatory common
  normalized principal-stiffness check may still reject the model; do not
  require the mutant to succeed. Test the classification directly.
- Exact cardinal directions, including both signed-zero encodings.

Platform mode testing is specified in verification E8. On x86-64 exercise
all four MXCSR DAZ/FTZ combinations; on AArch64 exercise gradual and
FPCR.FZ, where input and output flushing are not independent in the target
mode. Verify actual control bits and behavior. Use a minimal isolated native
helper if needed, save and restore the calling thread's original mode, and
avoid parallel or asynchronous execution across the affected scope. No
production native dependency is needed. A native comparison experiment is
not evidence of managed-code execution. Local unavailability may defer a
specific platform check but does not waive final platform verification.

## 4. Mechanics and analytic transfer

Use the order s = [wy, wz, psiY, psiZ, Mz, My, Vy, Vz], with
w = [wy,wz], psi = w', m = [Mz,My], v = [Vy,Vz]. These are generalized
resultants and directional slopes, not a physical 3D rotation vector.
The exact centroidal J is defined in COUPLED_BENDING.md. For H = (E J)^-1:

    w' = psi; psi' = H m; m' = v; v' = q
    p = [0,Pz]; c = [0,Cy]; q = [0,qz]
    v+ - v- = p + R
    m+ - m- = -(c + C_R)

Axial u and N remain exact +0; no EA is formed. Axial restraint produces a
present exact-zero reaction. An axially free beam is unstable.

For distance t from the mechanical interval origin and constant H, let P_j
be the j-th scalar z load integral embedded in [0,P_j]. Then:

    v(t)   = v0 + P_1(t)
    m(t)   = m0 + t v0 + P_2(t)
    psi(t) = psi0 + H (t m0 + t^2 v0/2 + P_3(t))
    w(t)   = w0 + t psi0 + H (t^2 m0/2 + t^3 v0/6 + P_4(t))

The homogeneous transfer is a 4-by-4 matrix of 2-by-2 blocks:

    [ I   tI    t^2 H/2   t^3 H/6 ]
    [ 0   I     tH       t^2 H/2 ]
    [ 0   0     I        tI      ]
    [ 0   0     0        I       ]

An included point force at a contributes p (t-a)^(j-1)/(j-1)!;
an included point moment contributes -c (t-a)^(j-2)/(j-2)! for j >= 2.
Distributed loads contribute the convolution of q(a) with the first kernel.
A force at the evaluation position belongs to the right shear limit; a
moment there belongs to the right moment limit; kinematics are continuous
unless a directional release applies. Include station loads once through
station jumps, not also in the interval convolution.

Mechanical stations are beam ends, section boundaries (even identical
neighbors), supports and releases. Additional events are point forces,
point moments and distributed-load endpoints, including zero loads. Exact
stored coordinate equality (including signed zeros) defines identity.
Distinct positions are never snapped or merged. Determine interval section
from its left endpoint, not its midpoint. Evaluate each piece directly from
its mechanical interval origin, not by propagation through event stations.

At a pure section boundary all eight fields are continuous; curvature can
jump because H changes. There is no rotation of the global state into the
next local axes.

## 5. Supports, releases and exact stability

| Support | Axial U | Wy | Wz | PsiY | PsiZ |
| --- | --- | --- | --- | --- | --- |
| Fixed | rigid | rigid | rigid | rigid | rigid |
| Pinned | rigid | rigid | rigid | free | free |
| Roller | free | rigid | rigid | free | free |
| Translational spring | rigid | rigid | elastic | free | free |
| Rotational spring | rigid | free | free | rigid | elastic |
| Both springs | rigid | rigid | elastic | rigid | elastic |
| Rigid translation + rotational spring | rigid | rigid | rigid | rigid | elastic |

Spring terms: Rz = -kw wz, C_R,y = -kpsi psiZ. Insert +kw wz in the
left side of the Vz jump and -kpsi psiZ in the left side of the My jump.
No spring term in y. Preserve the union of coincident rigid restraints and
all existing Core coincidence restrictions.

An internal release frees only psiZ. Enforce My = 0 on both sides; keep
wy, wz, psiY and Mz continuous, with shear jumps as usual. Mz can be nonzero
and psiZ' can be nonzero because H_zy Mz survives when My = 0. No second
hinge in y. The existing bans on fixed supports, rotational springs and
point moments at the release remain.

Stability proof: the strain energy is the integral of
kappa^T E J kappa / 2 plus the nonnegative spring energies. Positive principal
moments and E imply zero energy iff both curvatures vanish and spring
deformations vanish. Thus coupling cannot remove a rigid-body mode.
Axial stability requires at least one axial restraint (including springs).
The lateral affine field wy = a + bx is global across all releases. Its
exact rank is computed from its rigid displacement and rotation guides.
The vertical affine field has h+1 parts for h releases. Reuse the scalar
exact rank test: two unknowns per part; equal wz at each release, zero wz
at transverse restraints on touching parts, zero slope at rotational
restraints. Positive springs count as constraints for nullspace purposes
regardless of magnitude. Section boundaries add no constraint.

A lateral zero-energy affine field obeys every vertical restraint equation
when copied to each vertical part. It also satisfies continuity across all
releases. Full vertical rank therefore forces that field to vanish. Lateral
guides cannot eliminate an axial or vertical mechanism.

Stable iff axial restraint exists, lateral rank is 2 and vertical rank
is 2(h+1) including release-continuity rows. The rank test uses exact stored
coordinates, not an SVD tolerance or a distance cutoff. A model may be
stable and then fail numerical range or proof checks. Stability takes
precedence over every such range failure, including E*I, and applies to
unloaded models.

## 6. Authoritative compliance and scaling

Let I1 >= I2 > 0 and d = (dy,dz) be the stored direction of principal axis 1,
n = dy^2+dz^2 > 0, and K1 = E I1, K2 = E I2, all interpreted exactly.
The authoritative J is I2 ee^T + I1 e_perp e_perp^T, e=d/sqrt(n).
Consequently:

    H = 1/(n K1 K2) *
        [ K1 dy^2 + K2 dz^2,  (K1-K2) dy dz ]
        [ (K1-K2) dy dz,      K1 dz^2 + K2 dy^2 ]

The off-diagonal compliance has the opposite sign to the inertia product
for this convention. The formula includes exact normalization of d; do not
assume its rounded squared norm is 1. Both principal moments remain present.
Derivation follows from the two orthogonal projectors or from exact inversion
of the unrounded tensor. The rounded InstalledSectionProjection is not used
to construct H, determine definiteness or select a numerical fast path.
Even the rounded H may be singular/indefinite at extreme anisotropy; its
rounded determinant is not a validity test.

Use integer exponents l = floor(log2 L), k = floor(log2 max K1), and
f = floor(log2 F_exc) (loaded case) from exact products and excitation. Let
L* = 2^l, K* = 2^k, F* = 2^f; do not materialize these reference powers
when they would be out of range. State scale exponents for both components:

| State/primitive | SI scale exponent |
| --- | --- |
| position | l |
| v or point force | f |
| m or point moment | f+l |
| psi | f+2l-k |
| w | f+3l-k |
| line load | f-l |
| normalized H = K* H | multiply by 2^k |
| normalized kw | multiply by 2^(3l-k) |
| normalized kpsi | multiply by 2^(l-k) |

Use the unchanged excitation norm F_exc = sum |P| + sum |C|/L +
sum (|qa|+|qb|) length/2 and the existing exponent-only scaling conventions.
The unloaded path can use a documented fixed excitation exponent without
dividing by zero. The same units apply in both directions; Ruiz handles
additional row/column scaling.

### 6.1 Exact coefficient formation

Use existing Binary64.ExactUnits, ExactExponent and RoundExact to form
small rational expressions, with a positive integer denominator and separate
binary exponent. E, I, d and coordinate differences are exact stored-bit
values. Avoid pre-rounding E*I, d^2, n, K1*K2 or distance powers. Round the
needed normalized H_ij and the matrix coefficients t, t H_ij,
t^2 H_ij/2 and t^3 H_ij/6 directly once from their respective exact values.
The exact t is the difference of stored SI positions scaled by 2^-l.
Cache segment data and mechanical-interval coefficients. Do not use a
general exact matrix solver in production. For the scalar installed fast
path, the existing scalar kernel may receive a once-rounded exact vertical
EI with its existing one-round data error.

Exact rational coefficient zero is detected before rounding. Otherwise
enforce the normal coefficient range below. Correct nearest rounding of a
normal result is bounded relative to the exact coefficient by u=2^-53;
use the existing one-round count and its conservative computed-value bound.
Identity entries and genuine structural zeros have count zero. Exact
power-of-two scaling adds no rounding while remaining normal. The RHS
uses absolute Bounded error propagation, including z-load integrals
multiplied by both H_yz and H_zz; no assumption that a stored zero RHS or
field implies exact zero.

### 6.2 Initial range policy (deliberately conservative)

This is a proposed Stage 2 analysis range, not a new domain/persistence
restriction or universal solvability guarantee.

- E, I1, I2 are positive finite stored values; d is finite and nonzero.
  Read bits before native arithmetic. Check both exact principal products
  K1 and K2 against [lambda, MaxDouble], lambda=2^-1022. A subnormal
  individual input need not be rejected if its exact product is in range.
- For both installed paths, check both exact normalized principal
  stiffnesses K1/K* and K2/K* of every section before dispatch. Require
  magnitudes strictly greater than lambda and finite, including after
  rounding. Do not waive the weak direction check on the scalar fast path.
  For the general path, require every nonzero normalized compliance and
  mechanical transfer coefficient to satisfy the existing normal-
  intermediate/range conditions. For the matrix use
  strictly greater than lambda in magnitude, both before and after Ruiz
  equilibration, and finite. Test the exact coefficient range before rounding
  where necessary, not just the rounded value. No nonzero exact coefficient
  becomes a structural zero. A conservative rejection is acceptable for
  genuinely out-of-range coefficients.
- Keep the existing length, position, spring, normalized load, clipped
  width, finite bound and SI range checks. No anisotropy ratio cutoff,
  arbitrary absolute SI tolerance or snapping. All exponent arithmetic and
  allocation dimensions must be checked; map expected range failures.
- A zero or subnormal local evaluation coefficient at an arbitrary interior
  position is a different matter: permit it with an outward absolute loss
  bound. Do not require the matrix's normal-coefficient rule at every query.
- Treat invalid models, mechanisms, range limitations and failed verification
  as distinct causes; preserve valid project data.

This range restriction permits reuse of the relative matrix-error contract
without adding general uncertain-zero matrix entries. Correctness of the
proof is distinct from its ability to certify a useful range of models.

### 6.3 Certification limitation (review F1)

Independent one-round matrix data intervals discard correlations between
compliance entries and repeated transfer coefficients. Their worst-case
componentwise sensitivity can grow on the order of rho*u for oblique,
statically indeterminate systems, with topology-, scaling- and output-
dependent factors. There is no universal anisotropy limit at a fixed rho.
Some determinate systems remain easy to certify at much higher rho.

A concrete witness: fixed-fixed, one section, L=E=I2=1, I1=10^8,
d=(stored 0.6, stored 0.8), uniform qz=-1. Exact initial resultants in
order [Mz,My,Vy,Vz] are [0,-1/12,0,1/2]. The exact reduced kinematic
system is A=[H,H/2;H/2,H/6], b=[H[:,z]/6;H[:,z]/24], using normalized
H. Round A entries once. Around their actual stored centers, construct
opposite perturbations of radius u*abs(Aij) for inexact entries, zero
for exact entries. These radii are contained in the prescribed computed-
value one-round error bounds. Hold b exact. Independent exact solves give
half the separation in Vy greater than 2.387*tau*S_V,y (S_V,y=1).
Positive power-of-two equilibration preserves the witness. The same
physical model is perfectly well posed. This is a limitation of certifying
the entire independent coefficient box, not an impossibility of solving
or certifying the exact mechanical model by a stronger method.
See the [reproducible review follow-up](../validation/investigations/coupled-solver-design/spandraft_dev96_review.py).

Stage 2 retains the independent-box proof, including its conservative
rounding counts. The witness is a required numerical proof/output-gate
rejection for that contract, not a general must-reject model for all future
algorithms. Do not introduce a blanket rho cutoff, loosen tau, omit matrix
data errors or enlarge the lower reference to make it pass. Pin the useful
positive cases in verification section C, with moderate indeterminate
anisotropy and the stronger determinate targets. Measure proof success by
topology and stiffness ratio. The concept evidence is not a guarantee of
acceptance of those positive targets; verify the actual implementation.

If useful real models cannot be certified, investigate a structured/exact-
coefficient residual and proof that preserves known correlations before
expanding candidate precision. Neither exact residual alone nor a more
accurate candidate alone is established as a general remedy; double-length
arithmetic is not a Stage 2 requirement. Any stronger proof or range
extension requires independent review and a revised numerical contract.

## 7. Reduced system and verified solution

Right-sided states are the unknowns at each mechanical station. As in the
scalar system, impose fictitious exterior m=v=0 at the ends for equilibrium
only, never as physical field values. Eliminate the four right exterior
force/moment columns at the last station. At a rigid displacement remove
that w column and its corresponding shear jump row; at a rigid slope remove
that psi column and the corresponding moment jump row. For a release
eliminate the right My column and omit psiZ continuity; retain the My jump
to enforce left My=0. Elastic restraints keep the unknown and enter the
appropriate jump equation. Keep all other continuity and jump equations.

For N mechanical stations, r rigid transverse kinematic components and h
releases, n = 8N - 4 - r - h. Independently count the rows:
4(N-1)-h continuity rows + 4N-r equilibrium rows. Assert exact row/column
count and a bijective reduced/full map. Coefficient writes must be unique
or explicitly accumulated with an appropriate error bound. No accidental
overwriting. Stable continuum energy implies nonsingularity of the exact
equivalent reduced system; a numerical zero pivot is not a mechanism.

Reuse Ruiz exponent equilibration, GEPP LU, primary and adjoint refinement,
directed residuals, and contraction proof. EquilibratedSystem currently
constructs Rows/Columns from stored nonzero entries and derives matrix
data errors from relative rounding counts. This is safe only when a stored
zero is exact and all necessary nonzero entries stay normal through scaling.
Section 6 enforces that condition. Do not attach a positive error to a zero
entry and then omit it from the proof. If future support for uncertain zeros
is needed, update all residual, adjoint, scaling and contraction sparsity
paths and prove their enclosure first.

For exact equilibrated A*, b* and stored A,b require |A*-A|<=DeltaA and
|b*-b|<=Deltab componentwise. Enclose

    d >= |b-A xhat| + DeltaA |xhat| + Deltab + delta_round
      >= |b* - A* xhat|.

Adjoints supply R with |I-R A*| <= M. Prove M v <= mu v with finite
positive v >= RawBound >= |R|d and mu < 1. The existing directed formula
RawBound + Mv/(1-mu) bounds the candidate error componentwise. Include
back-scaling loss. All eight components are covered; prescribed zeros are
exact. The candidate generation can use ordinary arithmetic under the
current solver contract; the proof cannot skip range or rounding checks.
Use positive component weights consistent with the two-direction state
scales. The existing VerifyContraction uses them only as a positive floor
(Delta=2^-200 times weights) in the weight candidates; they are not the
acceptance scale. Check representability and any effect on the proof; do
not assume that a rho-dependent weight directly multiplies output errors.
No unverified success path. Keep the existing exception mappings.

## 8. Fields, reactions and continuous output gate

Direct evaluation from the interval origin uses the analytic formulas
in section 4. For point queries use bounded transfer coefficients computed
from exact local distances, including absolute loss when a nonzero
coefficient rounds to zero or is subnormal. A conservative local bound
can use the exact rational rounding discrepancy or the directed normal
rounding bound plus lambda for underflow/DAZ. Do not treat rounded zeros
as Bounded exact zeros unless the exact expression is zero. Include
state error, coefficient error, clipped-load data/evaluation error, sums
and SI conversion. Products such as H_yy Mz + H_yz My can cancel, so
propagate absolute, not solely relative, errors.

At a mechanical station share the verified continuous kinematic values
bitwise; psiZ at a release has distinct one-sided limits. For a propagated
left My at a release, check the enclosure contains exact zero before
reporting zero. Keep distinct M,V limits. At x=0 and L both public
evaluation sides return the physical inward limit. Use exact stored
coordinate comparisons and validate side and position.

For each restrained component, reaction force = V+ - V- - P and reaction
moment = M- - M+ - C. Use the existing adjoint functional proof or an
equivalent verified bound; include all coefficient, constant, evaluation
and scaling errors. For elastic z directions compare independently
enclosed jump and spring-law reactions. Their difference must fit the
sum of the bounds; select the smaller bound, jump on tie. Absence of a
restraint is not a zero reaction. No partial result on failure.

### 8.1 Exact reference scale

For j in {y,z}, let A_M,j, A_psi,j, A_w,j be exact maximum absolute
values over all physical event sides. Let Kmax and Kmin be exact largest
and smallest principal stiffness across all sections. Define:

    S_M,j   = max(A_M,j, F_exc L)
    S_V,j   = max(S_M,j / L, F_exc)
    S_psi,j = max(A_psi,j, S_M,j L / Kmax)
    S_w,j   = max(A_w,j, S_M,j L^2 / Kmax, S_psi,j L)

A directed lower enclosure of each S is used for acceptance. Use outward
station value+error bounds, upper excitation and a directed lower bound of
Kmax to form an upper enclosure of the *same* S for reference range checks.
If a looser Kmin-based reference upper bound is used, it remains only an
upper reference enclosure, not a bound on the physical field. Never use
Kmin for the lower acceptance scale. Keep lower scales separate; an enormous
z displacement must not directly loosen the y displacement error budget.

Physical magnitude and intermediate range bounds are distinct from reference
scale bounds. On a piece of length h, use directed upper bounds of the
start-side magnitudes including state error and Q_j >= sup|q_j|:

    Vbar_j   = V0bar_j + h Q_j
    Mbar_j   = M0bar_j + h Vbar_j
    Cbar_j   = sum_k Hbar_jk Mbar_k
    Psibar_j = Psi0bar_j + h Cbar_j
    Wbar_j   = W0bar_j + h Psibar_j

Here Hbar_jk >= |H_jk|; include both moment components even when qy=0.
Use these physical bounds together with the actual evaluation expression's
intermediate bounds and SI conversion checks. The independent lower
reference scales are not upper bounds on these physical fields.
These are mechanical scale-relative bounds, not pointwise relative error
claims. For moment, shear and their reactions retain the existing optional
local magnitude improvement only with a proved lower bound throughout
the evaluated domain. A simpler conservative implementation may omit
that improvement in the new path, but must demonstrate useful acceptance;
do not change the legacy gate.

Keep tau = exact 1/100000000. For each delivered component and reaction
require |fhat-f_exact| <= B_f <= tau S_f. Use outward upper B_f,
directed lower reference D and ThresholdDown(D), not a diagnostic ratio.
Keep the existing SI reference limits [2^-969,2^1000], magnitude majorant
limit 2^1000, and budget for normalized flush and SI underflow. Unloaded
exact zero and structurally zero lateral fields of the proven fast path
need no invented nonzero error or reference-scale test of their own.

### 8.2 Continuous enclosure: obligation, not an endpoint assumption

For each open event piece certify all positions, not a grid. The following
construction is the recommended starting point for the detailed proof:

- Fix its active point-event inclusion and clipped line-load pieces; use
  maximum distances from the mechanical origin and from each contributing
  load on the closure, including the correct inner endpoint sides.
- Bound absolute values of exact transfer coefficients (constant H and
  nonnegative distance powers), their rounded magnitudes and their
  rounding/loss errors uniformly. Carry explicit zero-exactness.
- For each load-integral formula, bound the magnitude and all Bounded
  input and arithmetic errors with positive majorants. Include clipped
  intensity/rise errors, interpolation and positive divisor lower bounds.
  Sum absolute contributions before bounding signed sums; never infer a
  uniform error bound from cancellation of endpoint values.
- Propagate coefficient and state error through the same product/sum
  expressions as actual field evaluation. Bound every intermediate
  magnitude and denominator needed by Bounded arithmetic, including
  conversion and outward arithmetic, so a valid subsequent query cannot
  discover a new range error. Exact rational coefficient evaluation uses
  finite integer operations; any resulting nonfinite rounded coefficient
  must already be excluded by this piece proof.
- For each component a physical magnitude bound follows from
  |v_j'| <= qbar_j, |m_j'| <= vbar_j, and
  |psi_j'| <= sum_k |H_jk| mbar_k, then |w_j'| <= psibar_j.
  Here qbar_y=0; use the sum of absolute clipped z-load intensities
  including data errors for qbar_z. Use directed arithmetic throughout.
- Include the actual query's normalization/back-conversion loss in the
  continuous bound. Check each event side separately and the uniform
  bound for every open piece against the lower scale.
  Use a uniform positive majorant, not the maximum of pointwise actual
  rounding discrepancies at the endpoints. Even when a coefficient is
  exactly represented at both ends its interior rounding can be nonzero.
  Example: Hzz=1/2, t in [0,1], c=t^2/4. Both endpoints round exactly,
  whereas t=BitDecrement(1) has exact nonzero rounding discrepancy 2^-108.
  The simpler t=1/3 example also illustrates the principle, but the
  bit-adjacent example is an actual Binary64 query position.

For the uniform Bounded recurrence, use upper bounds m>=sup Magnitude
and e>=sup Error over the actual stored Bounded operands on the piece.
Magnitude can exceed |Value| after cancellation, and the operations use
Magnitude, not just |Value|. A bound on |Value| alone is insufficient to
majorize the actual query's reported error. For example, a stored Value=0
with Magnitude=2 from cancellation, multiplied by a nonzero operand of
Magnitude=3, has a pre-rounding magnitude majorant of 6, not zero.
Do not infer exact-zero shortcuts from Value alone. Except for proved
exact-zero shortcuts, set a=e+min(m,lambda) for input DAZ loss, with all
upper arithmetic directed. For two inputs (m1,e1),(m2,e2), bound the
pre-rounding magnitude p and error b as follows:

    add/subtract: p=m1+m2, b=a1+a2
    multiply: p=m1*m2, b=a1*(m2+a2)+m1*a2
    divide: p=m1/d, b=(a1+p*e2)/l

For division require d>0 a uniform lower bound on the normal stored
absolute divisor and l>0 a directed lower bound on d-e2. Set
r=up(u*p+lambda), m_out=up(p+r), e_out=up(b+r), and account for
StoreUpperBound's subnormal inflation. These are majorants of the
existing Bounded operations, not a substitute for checking each actual
intermediate including bound arithmetic. Prove any exact-zero shortcut
on the entire piece or use the conservative nonzero branch. For exact
rational local coefficients use uniform absolute magnitude bounds C and
uniform rounding/loss allowance (at least u*C+lambda, outward rounded),
not exact endpoint discrepancies. Query-specific exact discrepancy may
still tighten the returned point bound. Use the same or a demonstrably
smaller evaluation bound at every query. All normalization, clipping,
range and divisor requirements apply to the actual query expression.

The implementation plan must instantiate these recurrences for the
chosen load/transfer evaluation order and prove its range/divisor
conditions before claiming the continuous gate. This is an open proof
obligation; no coupled Binary64 proof path has been executed.

### 8.3 Extrema and analytic result data

Supply immutable local fields and event-side data usable by Stage 4.
Component extrema can use the existing degree <= 4 root machinery:
wy' = psiY and wz' = psiZ (degree <=4 for linear q), Mz'=Vy and My'=Vz,
Vy'=0 on open pieces, Vz'=qz. Use physical inner endpoint limits and
separate component roots; segment boundaries use their own inner side.
Retain deterministic ordering/ties and reproducibility via EvaluateAt.
A verified field at a returned root is not a proof of root completeness
or exact location. Use independent root/candidate checks; no new claim of
exact extrema beyond the existing contract. Combined resultant extrema
and contour stress belong to Stage 4 (the resultant displacement:
section 12). Keep analytic access to the
authoritative tensor and both moments; later stress evaluation must use
the actual installed section geometry, not replace its orientation with
the canonicalized stiffness direction.

## 9. Public integration and failure semantics

EulerBernoulliBeamSolver.Solve is the solver entry for both modes after
Stage 2. Preserve all scalar API meanings for PlanarAxis. For Installed
provide explicit directional fields and reactions with mode/presence
information. The old TransverseDisplacement, RotationRadians, ShearForce,
BendingMoment refer to wz, psiZ, Vz, My. Historical ReactionY means the
vertical reaction: do not repurpose it as physical global y. Use explicit
new reaction names and retain the historical vertical alias. A planar
unmodeled lateral component is not a zero installed field. A released
left slope is available only in the released direction. Keep original
BeamModel identity and one component-extrema set per segment where
exposed. Decide precise public types in the implementation plan.

BeamAnalysis.Analyze presently calls BeamEngineeringAnalysis immediately
after Solve; the latter reads BendingAxisProperties, invalid for Installed.
Move the unsupported-installed application gate to BeamAnalysis. For an
Installed model, run Core validation first, preserving the original
structured validation errors and message when invalid. For a Core-valid
Installed model return the existing BeamAnalysisFailureCode.InvalidModel,
with empty ValidationErrors and a distinct technical message identifying
that installed engineering assessment is not yet available. Do this
before invoking Solve, regardless of installed stability or numerical
range. Add a small internal BeamAnalysisFailure factory/constructor for
this application-level outcome; do not make a solver exception constructor
public or manufacture a kernel exception. PlanarAxis retains its current
Solve-and-assess path and exception mapping. Direct EulerBernoulliBeamSolver
calls still perform their full validation/stability/numerics sequence.
Direct BeamEngineeringAnalysis.Analyze on an installed solution explicitly
throws NotSupportedException before accessing scalar section properties.

No new public error code: AnalysisPresentationState currently has an
exhaustive switch with an exception fallback. The temporary desktop
presentation of this InvalidModel as IncompleteModel is a known limitation
until application activation; no desktop changes in Stage 2. The technical
diagnostic must distinguish the gate. Tests cover Core-invalid Installed,
Core-valid stable and unstable/out-of-range Installed application refusal,
direct solver success or its genuine typed failure, direct engineering
refusal and unchanged planar analysis. No desktop/report activation, V6
change or historical project reinterpretation.

| Cause | Public failure |
| --- | --- |
| Core/kernel model invalidity | InvalidModel |
| Axial/lateral/vertical mechanism | UnstableModel |
| Stable model, zero pivot, no contraction or failed output gate | IllConditionedSystem |
| Range, nonfinite value, internal bound/consistency failure | NumericalFailure |

Direct solver order: validation -> exact stability -> numerical setup ->
proof -> output gate. Application Installed order: Core validation ->
temporary application refusal, without Solve. An unloaded solver fast path
is after setup, not before stability. No
unverified, approximate-planar or partial solution. Numerical failures are
analysis failures, not project read failures.

## 10. Implementation boundaries and review

Use the six ordered blocks and acceptance matrix in the companion document.
The intended change is a coupled solver path with small shared infrastructure
extensions and an application gate. No V6 format change, unrelated worktree
change, arbitrary new numerical tolerance, or acceptance baseline re-pin.
The existing branch-specific solver source-hash exception remains until the
independent Stage 3 gate. Existing planar acceptance must pass freshly.

Dense matrices imply approximately 4x storage and 8x cubic work for twice
the unknown count, not measured latency. Measure dimensions, preparation,
factorization, adjoints, field evaluation and memory on representative
models. Do not introduce sparse LU or further abstraction without evidence.
Exact rational setup and query costs are also to be measured. Prefer
caching exact segment data and mechanical-interval coefficients. A cheaper
local coefficient evaluation using existing rounding-count chains is
permissible only with an equivalent certified enclosure and explicit
uniform majorants; do not optimize based on an unmeasured speed or error
factor. Use a test-only forced-general path for decoupled installed cases
and compare it with both the scalar fast path and the independent oracle;
no public dispatch override.

Independent concept evidence confirms the exact transfer mechanics, rank
criterion, point-event convolution and compliance formula for the tested
cases. It does not establish a C# implementation, its rounding bounds,
managed DAZ behavior, global proof success rate or continuous output gate.
The independent concept and focused follow-up reviews are complete with
N1–N3 incorporated. The file-level implementation plan must instantiate
and justify the remaining proof obligations and be separately reviewed
before approval. No product implementation is authorized
by publication of this design alone.

## 11. Implementation record

This section records the implementation decisions and closed proof
obligations of Stage 2 as they are completed. Sections 1–10 remain the
contract; where an entry instantiates an open choice, it names the choice.

### 11.1 Exact order and gradual arithmetic

`ExactOrder` orders and identifies stored values by their bits (both zeros
equal, NaN first). It agrees with `double.CompareTo` for every value in
gradual mode, so replacing a native comparison changes nothing there; under
DAZ/FTZ it keeps distinct subnormal positions distinct.
`GradualArithmetic` repeats an addition, subtraction or multiplication
exactly and rounds once with gradual underflow whenever an operand or the
result is subnormal or the result is zero. In gradual mode this is the
native result bit for bit, including the sign of zero and NaN propagation.
The mode independence of `GradualArithmetic` holds for finite operands
only: a non-finite operand takes the native path, so for example
Infinity * Epsilon is Infinity in gradual mode and NaN under DAZ. Its call
sites must pass finite values, such as validated coordinates; the native
arithmetic inventory (11.5) checks this precondition.
`SolverExactOrderTests` checks both properties.

### 11.2 Coefficients and range

`CoupledCompliance` forms N_jk and D of section 6.1 in units of 2^-1074 and
rounds every coefficient once with `RoundExact`. `ExactRange` applies the
range rule of section 6.2: lambda < |exact| <= MaxDouble decided exactly,
then |rounded| > lambda and finite. An exact zero numerator is a structural
zero with count 0. Every other rounded coefficient has count 1, also when it
is exactly representable. `InstalledRange` checks E, I1, I2 and d from their
bits, both exact principal stiffnesses against [lambda, MaxDouble] and both
normalized stiffnesses against the coefficient rule, for both installed
paths, and returns k = floor(log2 Kmax).

### 11.3 Lemma L1: Bounded operations

Audit of `Bounded` and `Directed`, with `SolverCoupledBoundedMajorantTests`
and the managed E8 tests:

- (a) Error and Magnitude of `+`, `-`, `*` and `/` are formed from the
  operand Error and Magnitude and the divisor only: `ErrorWithDaz =
  up(E + min(M, lambda))`, the sum, product and quotient bounds, and
  `Result` with rounding `up(up(u m) + lambda)`. The operand values only
  form the stored Value.
- (b) Every directed upper operation used there is monotone non-decreasing
  in nonnegative operands. `Add` returns 0 only for a (+0, -0) pair, which
  stored bounds never are (`StoreUpperBound`, `Multiply` and `Divide`
  return +0). `Outward` maps 0 and subnormals to lambda and a normal value
  to its successor. `StoreUpperBound` maps 0 to 0, subnormals to lambda and
  keeps normal values. `DirectedScale` is not monotone (see 11.4) and does
  not occur in these operations except with a constant argument.
- (c) |Value| <= Magnitude is preserved, from the operand magnitudes, not
  from the gradual result. Each operand the hardware uses is the stored
  value or, under DAZ, a zero, so its magnitude is at most the stored
  Magnitude. The exact sum, product or quotient of these effective operands
  is at most M1 + M2, M1 M2 or M1 / |d| in magnitude (the divisor is normal,
  so DAZ leaves it unchanged); rounding to nearest is monotone and FTZ only
  replaces a subnormal result by zero, so |Value| <= up(...) <= Magnitude.
  The native result itself can exceed the gradual one under cancellation:
  lambda + (-(lambda - Epsilon)) is Epsilon in gradual mode and lambda
  under DAZ. The enclosure covers it because a subnormal stored value
  carries Magnitude >= lambda and `ErrorWithDaz` adds min(M, lambda) per
  operand. With a finite Magnitude no Value can overflow.
- (d) An exact-zero shortcut depends only on the bits of Magnitude and
  Error. `Result` adds lambda, so an arithmetic result is never an exact
  zero; exact zeros come only from exact-zero leaves.
- (e) Mode independence: the native path of `Directed` is used only when
  neither operand nor the result is subnormal and the result is nonzero, so
  every directed result, and with it every Error and Magnitude, has the same
  bits in all modes. Verified on AArch64 gradual and FZ; the x86-64 run is
  part of the Windows CI job.

### 11.4 Lemma L4: SI conversion of a bound

`DirectedScale(v, e, up)` is not monotone: `DirectedScale(BitDecrement(1),
-1022, up)` is nextUp(lambda), `DirectedScale(1, -1022, up)` is lambda. For
v zero or normal, v 2^e <= DirectedScale(v, e, up) <= max(v 2^e,
nextUp(lambda)) (L4a, from its branches). `Add(lambda, lambda, up)` and
`Add(nextUp(lambda), lambda, up)` are the same bits (L4b: the second sum is
a tie that rounds to the even 2 lambda). Hence for every bound beta <= B,
both in {0} or normal, `ToSi(value, beta, e)` reports a bound of at most
`OutputGateCheck.Check(B, D, e).BoundSI`, whichever of its two conditional
lambda additions occur. The unchanged `Check` is therefore a valid SI
majorant for event sides and, with the uniform majorant B(x1), for pieces.
`SolverCoupledOutputGateTests` pins the non-monotone case, L4b and the
theorem over boundary bounds and exponents.

### 11.5 Native arithmetic inventory

Classes: (i) protected or mode-independent, (ii) covered by a propagated
bound, (iii) candidate data only, (iv) an unprotected decision or datum.
Stage 2 requires class (iv) to be empty. Block 2 completes the inventory of
the shared kernel and the coupled setup; class (iv) is empty.

| Location | Operation | Class |
| --- | --- | --- |
| `Binary64.ThresholdDown` | `denominator / 10^8` | (i): normal operands; a subnormal or flushed quotient both yield 0 |
| `Binary64.StiffnessProduct` | `E * I` | (i): normal operands, exactly checked normal product |
| `Directed`, `ExactOrder`, `GradualArithmetic`, `CoupledCompliance`, `ExactRange`, `InstalledRange` | bit or exact operations | (i) |
| `Bounded` operators | stored Value | (ii): `ErrorWithDaz` covers DAZ/FTZ loss |
| `Bounded.ErrorWithDaz` | `Math.Min(M, lambda)` | (i): stored bounds are 0 or normal |
| `RoundCounted.BoundedDistance` | exact difference | (i) |
| `RoundCounted.Distance` | `x - origin` | (i): `GradualArithmetic` (block 2) |
| `RoundCounted` `*`, `/` | transfer coefficient data | (i): normal operands; a subnormal and a flushed result both set `Underflow`, which `RequireNormal` rejects |
| `BendingPreparation`, `InstalledRange.Check` | load width `End - Start` | (i): `GradualArithmetic` (block 2); natively, FTZ flushed a subnormal width of normal endpoints and rejected it |
| `BendingPreparation`, `InstalledRange.Check` | station distance | (i): `GradualArithmetic` and exact order (block 2) |
| `BendingOutputQuality.Piece` | piece length `x1 - x0` | (i): `GradualArithmetic` (block 2; natively only enlarging) |
| `BendingPiece.CandidatePosition` | `Start + t (End - Start)` | (i): `GradualArithmetic`, exact order for bracketing and side |
| `BendingPiece.Create` | q0, change, polynomial coefficients | (iii) |
| `BendingExtrema.Better` | value ties | (iii): selection among certified outputs |
| `BendingFields`, `SegmentBendingLoads.Integral`, `BendingLoadTerms`, `ScaledLineLoad.Interpolate`, `BendingReactions.Jump` | `Bounded` chains | (ii) |
| `BendingReactions.Jump`, `BendingReactions.LoadTerm` (shared with the coupled jump) | sign of the load term | bits: `Negate` (B4-F2 follow-up); the coefficient signs are constants ±1 |
| `BendingFields.ToSi`, `BendingOutputQuality` gate, scales, piece bounds, `BendingReactions` bounds | `Directed` | (i) |
| `CertifiedResidual` | `a * b`, `acc - p` | (ii): normal operands; `LocalRounding` gives lambda for a subnormal or flushed result |
| `EquilibratedSystem.Correction` | mantissa comparison | (i): normal values |
| `DenseLu`, `EquilibratedSystem.CandidateResidual`, primary and adjoint iterations | candidate and stopping | (iii) |
| `BendingStateSolver.Weights` | `sm / least` | (iii): positive floor of the contraction candidate; the weight precondition of the coupled path is a block 3 check |
| `BendingExcitation` | `Directed`, exact widths | (i) |
| `InstalledStability`, `CoupledPreparation`, `CoupledSystemBuilder` | exact ranks and coefficients, `Bounded` RHS | (i), RHS (ii) |

A call of `GradualArithmetic` counts as class (i) only where its operands
are provably finite: every call site above passes validated finite
coordinates.

Mode independence of the station differences, stated per mode and per
use. Every station position has passed the zero-or-normal input rule
before a station difference is formed, so DAZ never changes an operand.
FTZ can still change the native result: two normal stations closer than
lambda (lambda and nextUp(lambda)) have a subnormal difference, which FTZ
flushes to zero. For the station distance rule this changes the value, not
the decision: 0 and the subnormal difference both lie at or below the
normal threshold lambda, so the native rule rejected in every mode as well
(threshold-safe). `RoundCounted.Distance` forms only differences of
consecutive stations (transfer coefficients, reaction jumps) and runs after
the station distance rule has accepted each of them as greater than
lambda; such a difference is normal, so its native result is the gradual
one in every mode. The native forms were therefore already
mode-independent in their decisions and data on solver inputs, although
the native station difference itself was not. The gradual replacement makes
that value mode-independent and keeps one rule for every coordinate
difference. Consequently the negative control M30b (native `Distance`)
cannot be killed through a solver input; it is killed at unit level, where
`Distance` is called with a subnormal origin
(`SolverInstalledStationModelTests.TransferDistanceFromASubnormalOriginIsTheGradualDifference`
in gradual mode, `ProtectedDistancesAreTheGradualOnesInEveryMode` under
DAZ).

M30c (the native station difference in the station distance rule of
`BendingPreparation.Create`) is an equivalent mutant: it does not change the
decision, the exception or any datum for any input of
`BendingPreparation.Create` with a built station model, in any mode, so no
test can kill it. Proof. The difference is used only in the rule
`difference <= lambda` (bitwise `ExactOrder`), evaluated for consecutive
stations in increasing order; the first failing pair throws the same
exception in both forms. The stations are finite, nonnegative, strictly
increasing, and the first one is +0 (the first section starts at zero).
(a) Both stations zero or normal: DAZ changes no operand, so DAZ alone
gives the correctly rounded difference; FTZ changes the result only if it
is below lambda, and then the gradual result (subnormal or lambda) and the
flushed 0 both satisfy `<= lambda`. The decision is equal, also in gradual
mode, where both forms are the same operation. (b) A subnormal station:
let b be the smallest one; every positive normal value exceeds b, so b is
the smallest positive station and (+0, b) is the first pair. Its gradual
difference is b, its native difference is b or 0 (DAZ, FTZ); all satisfy
`<= lambda`, so both forms throw at this first pair. Subnormal positions of supports, releases and loads are additionally
rejected by the zero-or-normal input rule before the loop; section
boundaries are covered by (b). The gradual form is kept for the uniform
rule of section 11.1, not because the native form decided differently.
`StationDistanceIsDecidedFromTheGradualDifference` pins the gradual
difference of the case (Epsilon, nextUp(lambda)), and
`ProtectedDistancesAreTheGradualOnesInEveryMode` pins the rejection of
lambda and nextUp(lambda) in every mode; both pass with the mutant, as the
proof requires.

### 11.6 Exact comparison audit

Every identity, order and presence decision in the shared kernel and the
coupled setup reads stored bits (`ExactOrder`, `ExactPositionComparer`,
`Binary64.IsZero`) or compares against a normal threshold, which a
subnormal operand read as zero cannot cross. In gradual mode each replaced
comparison is the native one, NaN included (`SolverExactOrderTests`).

| Location | Decision | Class |
| --- | --- | --- |
| `MechanicalPrimitives` | primary sort keys of every primitive list | bits |
| `StationModel` | station keys, occupancy, releases inside the beam, tiling, section assignment, spring presence and validity, load and event grouping | bits |
| `MechanicalStability`, `InstalledStability` | body membership, release cuts, exact ranks | bits, exact integers |
| `SegmentBendingLoads`, `ScaledLineLoad`, `PreparedBendingLoads` | load inclusion and side, intensity ends, assignment to stations and intervals, clipping (`ExactOrder.Max/Min`), `IsConstant` | bits |
| `BendingFields` | query validation, interval search, station identity, event positions | bits |
| `BendingFields` release moment | `abs(Value) <= Error` | threshold: Error >= lambda |
| `BendingOutputQuality` | piece load ownership, physical sides | bits |
| `BendingOutputQuality` | gate, magnitude and scale range, reaction choice | threshold: directed values are 0 or normal |
| `BendingPiece`, `BendingExtrema`, `SolverKernel` | piece load ownership, change bit, candidate position order, section extrema ownership, station sides | bits |
| `BendingPreparation`, `InstalledRange.Check` | length, width and station distance rules | threshold after an exact or gradual difference |
| `RoundCounted`, `EquilibratedSystem`, `DenseLu`, `CertifiedResidual` | underflow flags, entry range, pivot | bits or threshold at lambda |
| primary and adjoint iterations | stopping | candidate |

### 11.7 Mechanics and reduced system (block 2)

- `MechanicalPrimitives` holds the supports, releases and loads of both
  solvers. Its primary sort keys are `ExactOrder.Key` of the positions
  (R1); with `OrderBy` stable, the gradual order is the former one.
- `StationModel.Create(length, spans, primitives)` serves both solvers.
  The installed flags follow section 5: a spring station shares its position
  with no other support, so `RigidWy = RigidW and no spring`,
  `RigidWz = RigidW`, `RigidPsiY = RigidPsiZ = RigidTheta`; springs act in z.
- `InstalledStability` checks axial, lateral (exact rank 2 of the global
  affine wy over radial displacement and rigid slope restraints) and
  vertical (`MechanicalStability`, rank 2 (h + 1)). An unstable model
  reports the combined ranks through `MechanicalMechanismException`.
- `InstalledRange.Check` runs after stability: the section rules of 11.2,
  then the legacy rules for length, positions, springs and loads with k in
  place of the exponent of EI, and the normal range of every present scaled
  spring. `CoupledPreparation` then forms the section compliances and the
  interval coefficients under the coefficient rule; an unloaded beam is set
  up completely.
- `CoupledSystemBuilder` orders the rows by station, then quantity w, psi,
  m, v, then direction y, z, and the columns by station and component
  [wy, wz, psiY, psiZ, Mz, My, Vy, Vz]. Each entry is written once. The
  RHS follows the legacy pattern with `H_jz * P` for the kinematic rows of
  both directions; the lateral equilibrium rows have an exact zero RHS.
- The section 4.4 witnesses with a subnormal position or spring stiffness
  are stable and end in `NumericalFailure`; the triggering rule is the
  zero-or-normal input rule, which precedes the station distance and spring
  scaling rules.
- The exact reduced transfer reference R2
  (`SolverReference/CoupledReducedTransferReference`) assembles the SI system
  from exact rationals of the model, independently of the production station
  model and coefficients. Its exact solve equals the Hermite oracle in all
  eight station components for every block 2 fixture, and every production
  entry and RHS encloses its normalized exact value before and after
  equilibration (C7).

### 11.8 Verified state (block 3)

- `CoupledStateSolver` reuses the scalar proof without change: Ruiz
  equilibration, GEPP, primary refinement, the certified residual with the
  data terms Delta A |y| and Delta b, adjoint refinement and the directed
  contraction. The audit of `DenseLu`, `EquilibratedSystem`,
  `CertifiedResidual`, `BendingStateSolver.Primary`, `ResidualAndD`,
  `FlushStored` and `BendingVerification` finds no dependence on the scalar
  state layout: their only constants are iteration limits (5 refinement
  steps, 4 weight candidates, 8 Ruiz passes). The layout-dependent scalar
  parts, `UnscaleState`, `UnscaleBounds` and the weights, take the full
  index of every reduced component (4 i + q scalar, 8 i + c coupled); the
  scalar overloads delegate with their former order of operations, so the
  scalar results are bit-identical (legacy suites).
- Weights (decision D8): the scalar quantity scales per direction from the
  largest stored right-side magnitudes of that direction, the lower
  excitation bound and the least normalized principal stiffness
  min_i min(K1_i, K2_i) / K* in place of the least EI. They are candidate
  data only. `VerifyContraction` uses them as the positive floor
  2^-200 w of its candidates and accepts a candidate only when v is
  positive and normal, M v is finite and mu < 1; any weight, also zero or
  infinite, can therefore cost acceptance but never soundness. On all
  block 3 fixtures every weight is positive and normal.
- An unloaded beam (all load primitives exact zeros) returns the exact zero
  state after the complete setup; a failure keeps its cause: zero pivot and
  missing contraction (`KernelFailureCause.ZeroPivot`, `NotVerified`) and
  range (`NumericalRangeException`) end without a result and without a
  scalar fallback.
- `SolverCoupledStateProofTests` checks every stated inequality against the
  exact equilibrated system of R2: d >= |b* - A* y| (C8); raw_i >=
  sum_k |z_ik| d_k, |I - R A*| v <= M v <= mu v with v positive normal,
  mu < 1 and the bound >= raw + M v / (1 - mu) (C9); the exact reduced and
  full solution inside the reported bounds, prescribed components exact
  zeros (C10). All block 2 fixtures, C13a/b and the oblique cantilevers
  K4/K8 are proved (mu <= 7.4e-14; largest relative state bound 1.9e-9, for
  C13b).
- C14 proves the contraction (mu = 3.0e-7) and encloses the exact state;
  its contractual IllConditionedSystem must therefore come from the output
  gate (block 4).
- M14c: on the oblique fixed-fixed beam with rho = 10^6 the per-product
  rounding bound of the certified residual already covers the count-1 data
  errors, so omitting Delta A |y| misses no exact residual there. A
  synthetic 2 x 2 witness (2^20 roundings on one entry) pins the decision:
  without the data term d misses the exact residual 2^-34. M15: a forced
  R = 0 fails the contraction (NotVerified), while its zero raw bound would
  miss the exact error.

### 11.9 Fields, reactions, output gate and extrema (block 4)

- `CoupledFields.EvaluateInterior(interval, x, side)` evaluates one fixed
  `Bounded` expression from the right state of the interval's left station
  (DEV-96 plan, section 5.7): s = `BoundedDistance(x, x_j)`, C1 = s Hb,
  C2 = ((s s) / 2) Hb, C3 = (((s s) s) / 6) Hb, the z load integrals
  P_p = `Integral(x, p, side)` and the summation order of section 5.7.
  Every subexpression is evaluated; only the exact-zero shortcuts of
  `Bounded` skip arithmetic.
- Station kinematics (decision): both sides of a mechanical station share
  w and psi of the verified state bitwise, value and state bound, except
  psiZ left of a release. The exact kinematics are continuous, so the state
  bound encloses both sides. The scalar path reports max(propagated, state)
  because its pieces are certified from endpoint bounds; the coupled path
  certifies every open piece with its own uniform majorant, so it keeps the
  tighter state bound. The left My of a release is reported as the exact
  zero after |value| <= error is checked.
- Trace (decision D10, form changed): `BoundedTrace` is a thread-local,
  read-only recording scope; the `Bounded` constructor records every leaf
  and arithmetic result while a scope is open. This replaces the planned
  optional trace parameter of `Integral` and `BendingLoadTerms`: it records
  every node of the expression, including operands that a later exact-zero
  shortcut discards, without changing a shared signature, and it changes no
  value. Outside a scope the constructor reads one thread-static field.
- L3 (audit of `CoupledFields.EvaluateInterior`,
  `SegmentBendingLoads.Integral` and `BendingLoadTerms` on an open event
  piece (x0, x1) and at x1 with the left side):
  - (i) Branches are constant. Every load position, load end and station
    is an event, so it is <= x0 or >= x1. A point load or moment is
    included iff its position is <= x0 (`Greater(x, position)`; the
    equality clause needs the right side). A line load is included iff its
    start is <= x0 and takes the inner branch iff its end is >= x1. The
    loop over p, `HasRamp` and the direction switch do not depend on x.
    The divisor checks of `Bounded./` read only the divisor.
  - (ii) The x-dependent leaves are `BoundedDistance(x, o)` with o <= x0:
    the origin x_j, the load starts, the load ends left of the piece and
    the point positions. On (x0, x1] x differs from o, so no zero shortcut
    occurs; value (RN of the exact difference, exact power-of-two scaling),
    Magnitude and Error (up(u |value|) plus a constant) are nondecreasing
    in x.
  - (iii) The divisors are the constants 1, 2, 6, 24, 120 and the load
    width `BoundedDistance(End, Start)`, all independent of x.
  - (iv) All other leaves are independent of x: the state X, Hb, the
    intensities, the rise and the constants.
  - (v) The exact-zero leaves are independent of x: structural Hb_yz,
    prescribed state components and zero loads.

  With L1 (a)-(d), every node at x has a Magnitude and an Error at most
  those at x1 (L2), and a query raises no range failure when every node at
  x1 is finite. `EveryTracedNodeIsMajorizedByThePieceEnd` checks the node
  count and the node-wise inequalities at interior positions;
  `DiscardedOverflowingOperandIsRejectedByTheMajorant` pins Mtrace.
- Output gate (`CoupledOutputQuality`): the lower scales of section 8.1 per
  direction with the largest normalized principal stiffness plus its data
  error (no Kmin); the upper scales with the largest lower bound of the
  principal stiffnesses only check the SI range. Event sides and pieces use
  D = S (no local M/V improvement, decision D3); reactions use
  D = max(S, |R| - B). Every open piece is checked with the Error of its
  interior expression at x1 (L2) through the unchanged `Check` (L4), and
  max(physical upper bound of section 5.9, Magnitude) must stay at or below
  2^1000. Since the station kinematics carry the state bound, the piece
  check is not implied by the side checks: on one oblique fixed-fixed
  section with rho = 10^4 every side and reaction passes and the piece fails
  (B / (tau S) = 5.2, M16).
- Reactions (`CoupledReactions`): the scalar jump per direction through the
  shared `BendingFunctional.Evaluate` (extracted from `BendingSolveContext`,
  same order of operations); the moment jump uses the interval coefficient
  t of the system (count 1). The z spring laws are compared with
  `BendingReactions.Choose`. Presence: Wy if RigidWy, Wz if RigidWz or
  ElasticWz, MomentZ (psiY) if RigidPsiY, MomentY (psiZ) if RigidPsiZ or
  ElasticPsiZ, axial exact +0 where U is bound (spring supports included).
- Extrema (`CoupledPiece`, `CoupledExtrema`): the candidate polynomials of
  plan section 5.13 with exact candidate data (section 11.10, correcting the
  original formation of q0 and dq as in the scalar `BendingPiece.Create`);
  the scalar root machinery, candidate position and tie rule are shared.
- Shared-code changes, all bit-identical in the scalar path (legacy
  suites): `BendingFunctional`, `BendingOutputQuality.QSum` per interval,
  `BendingPiece.CandidatePosition` per piece bounds,
  `BendingExtrema.Find` per candidate lists, the `BoundedTrace` record call.
- Acceptance profile (certified B / (tau S), largest over the phases): the
  block 2 fixtures <= 4.3e-5 (F1-F4 <= 1.6e-5), K4/K8 3.6e-7, C5-4 1.9e-7,
  C13a 5.6e-3, C13b 5.6e-2, F5 4.9e-5, F6 2.4e-4. C14 is rejected
  (IllConditionedSystem); its first failing decision is the event side Mz
  at x = 0 (8.1), its largest quotient 1.7e9 (piece, psiZ). The in-box
  witness of the review script is reproduced exactly: the Vy half
  separation is 2.3874 tau S_V,y.
- Native arithmetic and comparisons of the coupled path: class (iv) is
  empty.

| Location | Operation or decision | Class |
| --- | --- | --- |
| `CoupledFields`, `CoupledReactions` | `Bounded` chains | (ii) |
| `CoupledFields.EvaluateNormalized` | release moment `abs(Value) <= Error` | threshold: Error >= lambda |
| `CoupledFields` | query validation, interval search, station identity, event positions | bits (`ExactOrder`) |
| `CoupledFields.Majorant` | finiteness of every recorded node | bits |
| `CoupledOutputQuality` | scales, physical bounds, gate, magnitude and range checks | (i): `Directed`; `Math.Max` of 0 or normal directed values |
| `CoupledOutputQuality` | piece length | (i): `GradualArithmetic` |
| `CoupledReactions` | coefficient error, spring law, choice | (i) and (ii), as the scalar reactions |
| `CoupledReactions.Jump`, shared `BendingReactions.LoadTerm` | signs of the jump coefficients and of the load term | bits: `Negate` (B4-F2) |
| `CoupledPreparation.LeastStiffness`, `CoupledStateSolver.Weights` | `Math.Min`, `Math.Max`, `sm / least` | (iii): contraction weights |
| `CoupledPiece.Create` | q0, change, polynomial coefficients | (i): exact `BigInteger` values, one rounding (B4-F1) |
| `PolynomialRoots` (shared) | root search on the coefficients | (iii) |
| `CoupledExtrema` | candidate order and ties | (iii), scalar rule |

### 11.10 Extremum candidates and corrections of the block 4 review

- B4-F1, reproduction: on a cantilever (L = 1, fixed at 0) with the line
  loads -2^55, +2^55 and 2x - 1, the exact intensity 2x - 1 has the root
  0.5, where the exact shear force has its minimum -1/4. The original data
  summed the segment intensities in a running `Bounded` sum in storage
  order (-1, -2^55, +2^55): the small start intensity -1 was absorbed and
  q0 became exactly 0, so the only Vz candidate was tau = 0. The same
  formation with slopes times rounded shares h / width and interpolated
  clip intensities also loses dq.
- Correction: `CoupledPiece.ExactIntensity` accumulates q0 and dq exactly
  (`CandidateFraction`, `BigInteger`) from the authoritative line load
  primitives kept in `CoupledPreparation.LineLoads`: per primitive that
  covers the piece, q0 += (F (E - A) + G (A - S)) / (E - S) and
  dq += (G - F) (B - A) / (E - S) in units of the stored values, times
  2^(e_q - 1074). Clipped and interpolated segment intensities do not
  enter; a load end inside a piece is an internal inconsistency. Every
  other candidate coefficient (plan section 5.13) is the exact value of its
  expression in the exact piece length, the stored compliance values and
  the stored right values at x0, rounded once; dq enters only when it is
  exactly nonzero (R4). The data no longer depend on the floating-point
  mode. The field values, the output gate and the certified evaluation are
  unchanged; the gate is not tightened.
- Distinction from the certified evaluation: the extremum search only
  proposes positions. Every published value is a certified `EvaluateAt`
  output, so value and bound enclose the exact field at the published
  position. Not certified are the completeness of the candidates, their
  exact location and that the published minimum or maximum is the exact
  extremum of the field (section 8.3). In the B4-F1 reproduction the
  candidate 0.5 is now offered and its certified Vz encloses -1/4; with the
  bounds of the 2^55 loads (about 36 N) the certified values do not
  separate it from the endpoints, and the scalar tie rule keeps x = 0.
- Accuracy of the candidate data: q0 and dq are the load data up to one
  rounding, so the Vz candidates match the exact roots. The state-dependent
  components (w_a, My) use the right values at x0 of the verified state.
  Where those values are smaller than their certified bounds (clipped
  cancelling ramps, x0 = 0: Vz = 7e-17 with bound 1.2e-14, normalized), the
  roots of the field are not determined by the candidate data; the tests
  then compare the candidates with the exact roots of the candidate
  polynomial itself.
- `PolynomialRoots` (unchanged, shared with the scalar path) works in
  native binary64 on the coefficients divided by their largest magnitude.
  It accepts a root at a sign change (bisection to a width of 32 u) or where
  |p(t)| <= 64 u sum |c_k| |t|^k at a derivative root or an end; a
  quadratic with |discriminant| <= 64 u (b^2 + |4ac|) has one double root at
  -b / 2a; a cubic whose two stationary values are both near zero reports
  one root at its inflection; roots closer than 32 u merge, and roots within
  32 u of 0 or 1 become the endpoint. Limits: a pair of distinct roots
  closer than these tolerances is reported once; a near-double root whose
  perturbed polynomial has no real root outside the tolerance is not
  reported (the component then has only a nearly stationary inflection
  there); in subnormal coefficient ranges the native arithmetic depends on
  the floating-point mode (class (iii)).
- B4-F2: `CoupledReactions.Jump` applied its signs by multiplication
  (`-sign * load.Value`). Under DAZ or FZ the product with -1 reads a
  subnormal integral as zero, under FTZ it flushes the subnormal result;
  the bound stayed that of the integral. Load leaves are zero or normal, so
  a subnormal integral comes from a `Bounded` operation, whose Error is at
  least lambda (`Result`); the lost value was therefore still enclosed, but
  the enclosure no longer rests on that argument:
  `LoadTerm` and the jump coefficients flip the sign bit (`Negate`), bit
  identical to the product in gradual mode. No other sign or native product
  on stored data remains in the coupled path (table of section 11.9).
- B4-F2 follow-up: the scalar `BendingReactions.Jump` (also the decoupled
  fast path of block 5) had the same product. Both jumps now use the one
  shared `BendingReactions.LoadTerm`. It keeps the former construction
  `new Bounded(value, load.Error)`, so the magnitude is that of the signed
  value (a subnormal value stores lambda), and it is bit identical to the
  former product in gradual mode for every finite integral: the product
  with -1 or +1 is exact and keeps the sign of a zero. Inside a flushing
  mode the integral itself may already lose a subnormal value (for the
  intensity 2^-600 over the normalized width 2^-474, P1 is Epsilon in
  gradual mode and +0 under DAZ, FTZ and FZ) with the same Error and
  Magnitude bits; that loss is covered by `ErrorWithDaz`, and the load term
  keeps the stored bits it receives. The rest of the scalar jump (constant
  coefficient signs, `Bounded` chain, directed bounds) is unchanged.
- B4-F3: E8c checks every reaction of K4, C13a and the spring model B6
  against the exact oracle reactions, and forms both spring reactions of B6
  inside the mode scope from the jump and from the spring law, each
  enclosing the exact reaction, the delivered value being their choice.
- The scalar `BendingPiece.Create` keeps the original running sum (bit
  compatibility). The B4-F1 reproduction on the planar kernel gives q0 = 0
  and no interior V candidate as well; this pre-existing behavior is
  reported, not changed.

### 11.11 Result, dispatch and application boundary (block 5)

- Dispatch: `InstalledSolver.Prepare` forms the station model, runs
  `InstalledStability.Require` and `InstalledRange.Check` and classifies every
  section by its direction bits; `Solve` enters the scalar fast path or the
  coupled kernel. `InstalledSolveOptions.ForceGeneral` is the internal test
  seam of E2. Per-thread path counters (`InstalledSolverDiagnostics`) show
  that a rejection entered no path. An unloaded beam is no separate path
  (deviation from plan section 6.2): both kernels return their exact zeros
  only after their complete setup, which M19 requires.
- A subnormal direction component is classified coupled. It passes the shared
  range check (both principal stiffnesses are normal) and is rejected by the
  coefficient range rule of the coupled setup (section 6.2), so it enters
  the coupled path and never the fast path.
- Fast path: `InstalledSolver.VerticalInput` keeps the stored primitives and
  sets EI = RN(E I_vertical) from the exact product (P2). `InstalledResult`
  presents both paths in the coupled component order. The fast path's lateral
  components are the exact +0 with bound +0, its lateral reactions +0 where
  `CoupledReactions.IsPresent` binds them, its vertical force and moment
  reactions the scalar W and Theta reactions matched by exact position. The
  extrema of an exact zero field take the right side of the range start (tie
  rule).
- Adapters: `BeamModelAdapter.AdaptPrimitives` is shared;
  `InstalledBeamModelAdapter` copies E, I1, I2 and the direction of the
  authoritative tensor without arithmetic. The planar adapter keeps its order
  (loads, stiffness sections, supports and releases).
- Public API as in plan section 6.1: `BeamSolution.BendingMode`,
  `LateralExtrema`, `LateralSegmentExtrema` and the nullable directional
  members of `BeamSectionResult` and `BeamNodeResult`; the historical members
  are the vertical aliases. No new error code. The installed station at L is
  found by exact order.
- Application: `BeamAnalysis.Analyze` validates Core, then refuses every
  Core-valid installed beam with `InvalidModel`, empty errors and its own
  message (`BeamAnalysisFailure.InstalledNotAvailable`); a Core-invalid one
  keeps the solver's errors and message. `BeamEngineeringAnalysis.Analyze`
  threw `NotSupportedException` for an installed solution until stage 4,
  block 3 added its [assessment](ENGINEERING.md#installed-geometry) and an
  explicit application opt-in.
- Native arithmetic of block 5: the vertical EI is exact and rounded once
  (i); dispatch and presence read bits (`IsDecoupled`, `IsPresent`); the
  public position check `x > L` against the normal L is threshold-safe.
  Class (iv) stays empty.
- Tests of the public solver API that need the exact oracle
  (`SolverInstalledApiTests`) are in the Numerics module, where the oracle
  lives; the application gate tests (`AnalysisInstalledGateTests`) are in the
  Product module.
- Quality gate change: separate E8 steps in the Windows job (x86-64, also on a
  Numerics marker hit, at least 54 cases) and the macOS job (AArch64, at
  least 28 cases).

### 11.12 Verification campaign (block 6)

- B5-F1: the decoupled N2 witness (L = E = 1, I1 = 2^1023, I2 = 2^-1000,
  d = (0, 1), tip force -2^-900) has the normal vertical EI = 2^-1000; the
  isolated scalar path accepts it and encloses the oracle, the installed
  dispatch rejects it in `InstalledRange.Check` (K2 / K* = 2^-2023) without
  entering a path, also with `ForceGeneral` and in every floating-point mode.
- B5-F2: E8d runs the complete dispatch for K4 and C13a in every mode: one
  coupled path entry, gate passed, every side, interior query, reaction and
  extremum formed in the mode encloses the oracle, majorant bits gradual. The
  E8 CI minimums are 58 cases (x86-64) and 30 (AArch64).
- Direct legacy comparison (B2-F2): the planar solver of a4e9d7f and of the
  final state, each with scratch-only capture hooks at
  `EulerBernoulliBeamSolver.Solve` and `SolverKernel.Solve`, ran in gradual
  mode over the validation cases, the Numerics and Product suites of each
  revision, 4000 adversarial and 4000 valid-biased seeded random models and
  kernel inputs. Every input is keyed by a dump of its bits; the outputs (the
  complete `BeamSolution` and kernel `BendingResult` with all values and bounds
  as bits, sampled field queries, adapter primitive lists, exception types,
  messages and properties) are compared per key. The first run found one
  difference: since block 2 `StationModel.AssignSections` indexed the section
  spans of an array through `IReadOnlyList`, so a kernel input with a station
  beyond the last section end (unreachable through Core validation) failed
  with `ArgumentOutOfRangeException` instead of the baseline's
  `IndexOutOfRangeException`. The spans are now an `ImmutableArray`, as the
  baseline's sections were. The final comparison is identical for all 14,844
  inputs (9,050 kernel, 5,794 public): 14,827 common keys, and the 16 kernel
  inputs and one public planar model that only tests of the final revision
  produce, replayed against both revisions. The six new derived station
  flags (`RigidWy`, `RigidWz`, `RigidPsiY`, `RigidPsiZ`, `ElasticWz`,
  `ElasticPsiZ`) are additive internal members, removed from the final dumps
  only and checked to be absent from the baseline. The new public members are
  null for every planar solution. B6-F1: `compare.py` fails (exit code 1) on
  any unresolved missing or additional input, any recorded contract
  violation, any inconsistent replay and any output difference, and on
  malformed captures (exit code 2); its negative controls are
  `test_compare.py` and runs on modified copies of the real captures. The
  first report counted 14,843 inputs: the earlier script had not checked the
  key sets and left the one final-only public input unresolved. The harness
  and the machine-readable result (`legacy-comparison/result.json`) are in
  `validation/investigations/coupled-solver-design/block6/`.
- Review R1, accepted fast-path rule (section 3, item 3): the shared range
  check normalizes springs with K* of the stiffest principal direction, the
  scalar fast path with its vertical EI. A z spring 2^1000 on I1 = 2^500,
  I2 = 2^-500, d = (0, 1) passes the shared check but overflows the scalar
  spring normalization after the fast path is entered (`NumericalFailure`).
  Loaded, the coupled kernel rejects the same model as well
  (`NotVerified`, spring to beam stiffness ratio about 2^1500); only the
  failure class differs. Pinned by
  `SolverInstalledDispatchTests.FastPathMayRejectWithItsOwnVerticalSpringNormalization`.
- B6-F2, the R1 witness without external load: the fast path still rejects
  it in its spring normalization after entering the path; the forced coupled
  path completes the whole setup and returns the exact zero solution (every
  station side, interior query and reaction +0 with bound +0, enclosing the
  oracle). The numerical acceptance ranges of the two kernels therefore
  differ for the same decoupled model: the fast path normalizes springs with
  its vertical EI, the coupled kernel with K* of the stiffest principal
  direction, and each kernel checks its own normalized data (section 3,
  item 3). Neither the contract nor the arithmetic changes; the dispatch
  keeps the fast path for every decoupled beam, so such a model is a
  `NumericalFailure` of the installed solver. Pinned by
  `SolverInstalledDispatchTests.FastPathAndCoupledPathHaveDifferentNumericalRanges`;
  the mutants that route unloaded decoupled beams to the coupled kernel
  (MB6F2a) or solve unloaded plans with the scalar kernel (MB6F2b) are
  killed.
- Review R2, corrected: the fast path placed the exact-zero lateral extrema of
  a section at its stored start, -0 for a section stored from -0; they now
  take the station +0, as the coupled path does.
- Review R3, deviation from plan section 5.3: `InstalledRange.Check` runs the
  legacy length and section-span checks before the principal stiffness
  checks, as the scalar preparation does. A model failing both reports the
  length message; the failure class is the same.
- Mutation campaign (plan section 10, isolated copy with SHA-256 manifests,
  worktree unchanged): 48 mutants, 47 killed. The survivor M30c (native
  station distance) is an equivalent mutant (proof in section 11.5). The
  machine-readable result is `mutation/result.json` of the evidence
  directory. At the
  production site of `CoupledQuality.Scales` the merged-direction mutant
  survived the isolated M22 witness and the Kmin mutant was killed only
  indirectly; both are now killed by
  `SolverCoupledOutputGateTests.ProductionLowerScalesUseTheStiffestSectionAndTheirOwnDirection`.
  A mutant that records the trace but omits its check in `Majorant` survived
  the isolated Mtrace witness and is now killed
  by `SolverCoupledFieldTests.MajorantRejectsAnOverflowThatOnlyADiscardedSubtreeHolds`
  (release origin, My exact zero, c1 = s Hb with finite value and overflowing
  magnitude).
- Performance (Apple M5, Release, median of 31 runs, complete coupled kernel):
  K4 n = 8, 0.50 ms; C13a n = 12, 1.10 ms; F5 n = 20, 1.13 ms; one adjoint
  solve per unknown; 312, 848 and 1341 KiB allocated; a field query takes
  4 to 8 microseconds.

## 12. Certified maximum of the resultant displacement

Stage 4, block 1. This section is the contract of
`ResultantDisplacement` and its analytic pieces. It is postprocessing of an
accepted installed solve: no second solve, adaptation or change of the solver
arithmetic, of the component extrema or of the solve outcomes. It is evaluated
only on request, through the internal `BeamSolution` bridge; a planar solution
has no resultant (null, not a fabricated lateral zero). The
[engineering assessment](ENGINEERING.md#installed-geometry) consumes it; the
default application gate for installed beams stays closed
([ANALYSIS.md](ANALYSIS.md)).

### Block 2B: three resultant certificates

The same event pieces and search also certify the continuous norms of shear
`(Vy, Vz)` and bending moment `(Mz, My)`. Shear coefficients in normalized
piece coordinates are `[V0, e_z h q0, e_z h dq / 2]`. Each quantity uses its
own polynomial for both the Bernstein bound and the witness, and its own
corresponding lower SI scales for the existing scale-based tolerance. Both
inward sides of every event participate. The published value is the
nearest-even norm of the stored components at that quantity's witness, not
the certificate upper bound. An unloaded solution returns three exact zeros.
Engineering builds the pieces once and shares them with the existing stress
assessment. The strict engineering path adds the relative acceptance described below;
low-level scale-based searches remain available for numerical tests.

### 12.1 Result

For the exact solution of the stored mechanical snapshot let
M = max over 0 <= x <= L of |w(x)|, w = (wy, wz). The result is a stored
position x\* with its side (Right at the start of an event piece, Left at its
end, none inside), a Value, an interval [LowerBound, UpperBound] and an
AbsoluteErrorBound.

- Value is the nearest-even norm of the stored SI displacements that
  `EvaluateAt` returns at x\*. It need not lie inside the interval.
- The outward rounded interval contains M. AbsoluteErrorBound, rounded
  upwards, bounds |Value - M| and the distance of Value from the exact norm at
  x\*.
- Before publication 0 <= M - |w(x\*)| <= T is proved, with
  T = (S_wy + S_wz) / 10^8 from the lower SI displacement scales of the solve,
  summed exactly (S_wy = 0 on the scalar fast path). T refers to the reference
  scale, not to the actual maximum, so the value is not 1e-8 accurate relative
  to a much smaller maximum. The scale gate of the solve keeps S > 0 for a
  loaded beam.
- x\* is a reproducible near-maximizing witness, not a claim about the exact or
  the earliest argmax.
- An unloaded beam returns x = +0, Right and exact zeros; that is never
  inferred from rounded zero fields or from cancelling loads.

A certificate that cannot be established within the search bounds is a
`Gate` refusal (`IllConditionedSystem`); a nonfinite norm is
`NumericalFailure`. There is no approximate result, tolerance increase,
sampling or fallback.

### 12.2 Pieces

Every pair of consecutive event stations [a, b] is one piece of one section.
With h = b - a exactly, t = (x - a) / h and the line load q0 + dq t of the
original SI primitives (`CoupledPiece.ExactIntensity`, on both paths):

```text
w(t) = c0 + c1 t + ... + c5 t^5
c0 = w(a)          c1 = h psi(a)
c2 = h^2/2 H m(a)  c3 = h^3/6 H v(a)
c4 = h^4/24 H e_z q0   c5 = h^4/120 H e_z dq
m(t) = m(a) + h v(a) t + h^2/2 e_z q0 t^2 + h^2/6 e_z dq t^3
```

w(a), psi(a), m(a) = (Mz, My) and v(a) = (Vy, Vz) are the intervals
value ± bound of the certified right-side field at a. H is the exact
compliance N / D of section 6.1 from the stored principal values. All
operations are exact rational interval sums and signed scalar multiples;
correlations are dropped, which can only widen the enclosure.

### 12.3 Search

The Bernstein control boxes b_k = sum over j <= k of C(k,j)/C(5,j) c_j bound a
piece by their convex hull, so the largest control box norm is an upper bound
everywhere on it; exact de Casteljau halving tightens it. One global queue
refines the leaf with the largest upper bound U2 (then piece and insertion
order) and discards only leaves not above the lower bound L2.

A witness is the exact a + h t rounded once to x; its lower bound is evaluated
at (x - a) / h of the stored x. Both ends and the midpoint of every piece and
the midpoint of every split are offered. Exact ties take the earlier x, then
Left before Right.

The search stops exactly when sqrt(U2) - sqrt(L2) <= T, decided with
d = U2 - L2 - T^2 as d <= 0 or d^2 <= 4 T^2 L2. It refuses beyond
4096 + 64 pieces splits or depth 128; a narrow leaf is never taken as
certified.

For engineering, after the scale gate closes the same queue continues until
U2 <= (1 + tau)^2 L2 and the actual stored-field norm meets the exact relative
value contract in [ENGINEERING.md](ENGINEERING.md#installed-geometry), with
tau = 1/100000000. Exact zero alone accepts a zero maximum. The original split
and depth budgets are cumulative; exhaustion or an empty queue refuses.

A piece whose coefficient intervals of every positive order are exactly zero in
both vector components is constant. Its upper bound is retained in a permanent
terminal bound, outside the splittable queue. The global upper bound remains
the maximum of the witness lower bound, every terminal bound and every active
leaf. Other leaves continue to refine; if none can split and acceptance still
fails, the search refuses.

The roots of L2 and U2 are bracketed on the nonnegative Binary64 bit lattice by
exact comparisons, including zero and subnormals, and Value is decided against
the exact midpoint square with ties to even. No rounded square or floating-point
mode enters a decision.

Evidence: [stage4-block1](../validation/investigations/coupled-solver-design/stage4-block1/README.md).

### 12.4 Engineering resultant accuracy

The Engineering entry point accepts either its existing relative witness and
published-value checks or a mixed check. With outward bounds L and U, actual
stored-field witness norm v, tau = 1/100000000 and scale S, the mixed check
requires U-L <= tau max(L,S) and max(|v-L|, |U-v|) <= tau max(L,S).
A positive upper bound requires v > 0. Exact zero retains its existing proof.
The mixed guarantee bounds absolute numerical error against an excitation
scale; it does not establish that a small physical result is insignificant.

The effective excitation P is the sum of absolute exact net forces except at
rigid vertical translations, absolute exact net couples except at rigid
vertical rotations divided by beam length L, and the integral of the absolute
net affine line intensity. A spring does not exclude its load. Loads remain
in the mechanical model and the existing excitation and solver gates.
The exact rational scales are S_V = P, S_M = P L and S_w = P L³ / Kmax.
Kmax is the maximum exact product E I over the two principal moments for
coupled input, the active vertical moment for scalar geometry, or the known
vertical moment for manual-compatible input.

A single search tries the original acceptance and the mixed alternative.
The alternative uses an exact squared-norm gap prefilter and then checks the
actual published norm and outward-rounded bounds. It neither changes the
search budget nor bypasses the state, field, reaction, stress or safety gates.
A zero effective excitation supplies no mixed budget.

## 13. Certified combined bending stress

Stage 4, block 2. This section is the contract of `InstalledBendingStress`. It
is postprocessing of an accepted installed solve: no second solve and no change
of the solver arithmetic, of the section integration or of the solve outcomes.
Geometry is read and stress quantities are formed only on request, through the
internal `BeamSolution` bridge; a planar solution has none (null). The
[engineering assessment](ENGINEERING.md#installed-geometry) consumes it; the
default application gate for installed beams stays closed
([ANALYSIS.md](ANALYSIS.md)). There is no
axial, shear, torsion, warping, notch, buckling or material assessment.

### 13.1 Result and meaning

Every beam segment has its own maximum and minimum of the signed elastic
longitudinal bending stress (tension positive) over its closed longitudinal
range, with its own inward sides, and its outer cross-section boundary. The
governing magnitude is the larger of the maximum and the negated minimum, not a
sum of separately attained moment maxima.

Each extreme holds a stored position with its side, an exact fibre, a Value,
an interval [LowerBound, UpperBound] and an AbsoluteErrorBound:

- The outward rounded interval contains the exact extreme. AbsoluteErrorBound,
  rounded upwards, bounds the distance of Value from it and from the exact
  stress at the witness.
- Value is the stress of the stored SI Mz and My at the witness position and
  fibre with the midpoint of the rotation enclosure, rounded once to nearest.
  It is not claimed to be the correctly rounded transcendental stress and need
  not lie inside the interval.
- The witness is a reproducible near-extreme state, not a claim about the exact
  or the earliest argmax.
- An unloaded beam returns exact zeros at the segment start, Right, with the
  first stored outer endpoint as fibre. No rotation, support or range check
  runs for it. A loaded response that happens to vanish is still certified.

The certified reference is the exact solution of the **stored mechanical
snapshot** combined with the **represented contour** and the **retained computed
centroid**. It is not a proof of the accuracy of the section integration, of the
material, of the input drawing or of an actual part. The canonical mechanical
tensor of the snapshot is used; no tensor is integrated again.

A certificate that cannot be established is a `Gate` refusal
(`IllConditionedSystem`) naming segment, sign and piece; a nonfinite value or an
unusable representation is `NumericalFailure`. There are no partial results,
approximations or tolerance increases.

### 13.2 Stress gradient and installation

With the local, centroid-relative fibre p = (y, z), the installation angle
alpha, R = [[cos, -sin], [sin, cos]] and m = (Mz, My) from the pieces of 12.2:

```text
sigma(x, p) = p . g(x)         g = -R^T J^-1 m
J^-1 = E H = 1/(I1 I2 n) [[I1 dy^2 + I2 dz^2, (I1 - I2) dy dz],
                          [(I1 - I2) dy dz,   I1 dz^2 + I2 dy^2]],  n = dy^2 + dz^2
```

The stored principal direction d is authoritative for J, not for the rotation
of the contour: d and -d give the same tensor, while a half turn of the contour
changes tension into compression. J^-1 comes exactly from the compliance of
section 6.1 times E.

The contour uses the [stored installation](COUPLED_BENDING.md), an exact
quarter turn count and a dyadic offset alpha. Enclose sine and cosine of alpha
first, then apply the exact quarter-turn permutation of the two intervals.
For |alpha| <= 2^-64,
sin |alpha| is in [u - u^3/6, u] and cos in [1 - u^2/2, 1] (alternating series).
Otherwise the Taylor polynomials with 40 terms (degrees 78 and 79) carry the
Lagrange remainders |alpha|^79/79! and |alpha|^80/80!; for |alpha| <= 4 these
dominate the first omitted terms. The endpoints are rounded outwards on the grid
2^(floor(log2(largest magnitude)) - 128).

### 13.3 Represented geometry and support

Only the outer contour matters: strictly interior holes cannot change an
extremum of a linear function (they still act through the tensor and centroid).

- The centroid is origin + (high + low) 2^exponent of the integration frame,
  retained by `SectionGeometryProperties` in addition to the rounded absolute
  centroid. Stored points are centred by exact subtraction.
- A line contributes its stored endpoints.
- An arc is the closed directed circular sector about its stored centre between
  the rays to its stored endpoints, with the exact squared radius of the
  original start point (`SectionArc` keeps it through reversals). Equal stored
  endpoints are a full circle; distinct endpoints on one ray are refused. The
  stored endpoints and both radial limits belong to the contour. Sector
  membership is decided by exact cross and dot products, never by the rounded
  sweep, which can disagree only for sweeps within rounding of 0 or a full turn.

The support h(g) = max p . g is attained at a stored endpoint, a radial limit or,
if g lies in a sector, at the radial point in direction g. A radial fibre is kept
as centre, squared radius and direction; no rounded arc point is formed. A value
a ± sqrt(q) is bracketed with an integer square root so that the width is at most
2^-96 of its magnitude, also when the terms nearly cancel.

For a box of gradients, the largest support of its four corners bounds every
member, because h is convex. A lower witness takes one fixed fibre and the
smallest of its lower brackets over the four corners; candidates are those
aligned with the midpoint gradient.

### 13.4 Search and tolerance

Per segment, sigma and -sigma are maximized separately over its event pieces.
The cubic gradient boxes give Bernstein controls
b0 = c0, b1 = c0 + c1/3, b2 = c0 + 2 c1/3 + c2/3, b3 = c0 + c1 + c2 + c3, whose
largest support bounds a leaf; leaves are halved by exact de Casteljau, and
witnesses, sides and ties follow 12.3.

With D_Mz and D_My, deterministic lower bounds of the largest stress magnitude
of a unit moment component of the section, and S_Mz, S_My, the lower SI moment
scales of the solve (S_Mz = 0 on the scalar fast path):

```text
T = (S_Mz D_Mz + S_My D_My) / 10^8
```

The search stops exactly when U - L <= T. It refuses beyond 4096 + 64 pieces of
the segment splits or depth 128. T refers to the reference scale of the solve,
not to the actual stress: with cancelling loads it can be far larger than the
stress, and the certificate, though correct, then says little. A consumer of
these results, such as a later safety factor, must use the bounds, not Value
alone, and distinguish an uncertain zero from the exact unloaded zero.

A constant interval gradient is identified by exactly zero coefficient
intervals in both components at every positive order. Its support upper bound
is permanent, outside the splittable queue; it remains in the global upper
bound while other leaves are refined. No remaining splittable leaf with an
open gate results in refusal.

For engineering, both signed searches are prepared once and first advanced to
their scale tolerances. If the full global stress and safety gate in
[ENGINEERING.md](ENGINEERING.md#installed-geometry) fails, the eligible sign
with the largest unresolved gap relative to its segment's global scale resumes.
A sign whose upper bound is strictly below the other sign's lower bound cannot
govern that segment. All unresolved leaves remain in their certificate, and
split/depth budgets remain cumulative. No eligible progress means refusal;
there is no second solve or tolerance relaxation.

Evidence: [stage4-block2](../validation/investigations/coupled-solver-design/stage4-block2/README.md).

## 14. Exact net loads of the global path

Both global paths (scalar fast path, including manual sections, and coupled
kernel) solve one immutable description of the net loads (`NetLoads`). The
planar reference solver keeps summing the individual loads and is unchanged.
This section supersedes the load preparation, excitation and load range rules
of sections 5 to 8 and 11 for the global paths.

For stable models, exact feasibility proves global zero moment or shear without
replacing the verified numerical solution. Zero moment implies zero curvature:
the proof propagates vertical displacement and slope, imposing station and
spring conditions and freeing slope at releases. Zero shear implies constant
moment between events: the proof propagates displacement, slope and moment,
including exact section compliance and all event jumps. Manual-compatible input
uses three vertical states; geometric input uses six coupled states. Affine-set
intersection and free-coordinate operations preserve feasibility exactly.
Nonzero line load or force away from transverse restraint rules out either proof.

Each proof is bounded to 100,000 checked operations, 8,192 bits per reduced
numerator or denominator and a binary exponent magnitude of 16,384. Exhaustion
means unknown, never zero. On shear proof exhaustion the earlier symmetric
zero-shear proof remains a fallback, comparing original and reflected section
partitions by a linear merge. Cheap static proofs remain independent of this
budget. These caps are initial engineering limits, not completeness guarantees.
Proved moment and shear components and their bounds are exact zero; displacement
and slopes still use the verified solve. Proved zero reactions oppose the exact
corresponding station loads. The unloaded and full-zero-deformation shortcuts
remain distinct from these field proofs.

### 14.1 Net data

Point forces and couples are summed exactly per position and kind. On every
open event piece the intensity is the exact sum of the affine intensities of
the original line loads that cover it. Nothing is rounded into new Binary64
primitives. Saved loads, event positions and identities are unchanged.
Assembly, reactions, fields, candidate coefficients, excitation and the
resultant and stress pieces all read these data.

Per mechanical interval, P1 to P4 start at zero. An interior force adds to
P1 and an interior couple subtracts from P2; loads at the interval ends are
station loads. On an event piece starting at a, with q(a + s) = q0 + d s:

    P_p(a + s) = sum_{j=1..p} P_j(a+) s^(p-j)/(p-j)!
                 + q0 s^p/p! + d s^(p+1)/(p+1)!

A query evaluates the exact polynomial and rounds once. Each polynomial has
one bound for its whole closed piece: with B the largest magnitude of its
Bernstein control values, the conversion error is at most u B + lambda and
the magnitude B plus that error. These bounds serve ordinary queries and the
piece majorant. An identically zero polynomial is an exact zero without a
bound. The intensity bound of a piece (`QSum`) is the larger magnitude of the
net end intensities. An unrepresentable bound is refused.

### 14.2 Excitation, range and acceptance changes

The excitation is `sum |F| + sum |C| / L + integral |q| dx` of the net loads,
independent of how they are split. All net loads exactly zero is the unloaded
beam, with zero fields and reactions.

The input validity, geometry, station distance, load width, clipped ramp
width and stability checks still read the original data. The normal range
rule of the normalized loads applies to the nonzero net values instead. This
changes acceptance:

- exactly cancelling loads are unloaded, not a loaded beam with zero result;
- large cancelling loads no longer set the normalization, widen the bounds or
  cause a range refusal;
- a net value outside the normal range is refused although every original
  load is inside it.

Results of the global path are not bit identical to the planar reference, even
without cancellation, because the integrals are rounded once instead of being
accumulated term by term. This is an intended change of the numerical contract.
A migrated historical project therefore agrees with its planar reading as
follows:

- model data, node positions and the success or failure code stay identical;
- the lateral node displacements are exact zeros;
- for the node deflections and rotations, `|planar - global| <= B_planar +
  B_global`, evaluated exactly with the certified output bounds of the two
  results. No additional ULP or relative tolerance applies.

### 14.3 Proved zeros

- **Zero bending:** no net line load, every net force on a rigid transverse
  restraint and every net couple on a rigid rotational restraint. The loads do
  no work, so the stable beam's state is zero. No linear system is solved; the
  reactions oppose the loads and pass the reaction gate.
- **Zero shear:** no net line load, every net force on a transverse restraint,
  and either exactly one such station, or exactly two without any rotational
  restraint and net couples summing to zero. Vy and Vz are published as exact
  zeros, replace the solved shear states in field evaluation, and the force
  reactions are the opposed station forces.

Other loadings are not claimed to be zero, however small the computed values.
