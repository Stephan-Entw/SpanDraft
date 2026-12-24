# Numerical reference and verification

This is the numerical contract of the current global beam paths. The
[mechanical model](COUPLED_BENDING.md), [solver API](SOLVER.md) and
[engineering result contract](ENGINEERING.md) define its inputs and public
meaning. The historical scalar reference retains its original
[floating-point contract](../validation/investigations/solver-rework/FLOATING_POINT_CONTRACT.md).
The global scalar fast path reuses its verified kernel with exact net loads
and the global stability and engineering gates. Numerical refusal is not
domain invalidity, instability or permission to fall back to another model.

## Exact reference

Interpret stored finite Binary64 values as exact dyadic numbers. Geometric
stiffness is the authoritative spectral tensor, including the deliberate
canonicalization specified in [Coupled bending](COUPLED_BENDING.md#numerical-contract).
The reference is not the rounded component projection, mathematical
unrounded input angle, ideal CAD shape or actual component. The solver
does not account for upstream geometry integration, material or input errors.
Stress uses the represented contour and retained integration-frame centroid.
Manual sections have only the known vertical EI and directed W; their
homogeneous lateral solution is proved mechanically, without invented data.

## Compliance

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

## Normalization and range

Use integer exponents l = floor(log2 L), k = floor(log2 maximum active EI), and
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

For global paths the excitation is the exact net load norm defined below,
not a sum of the magnitudes of individual overlapping primitives. The
stiffness reference uses both principal products for coupled input and
only the active vertical product for decoupled input, including mixed or
manual models. The unloaded case has no excitation.

- Read finite positive E and principal moments and finite nonzero direction
  from stored bits. A subnormal operand can be valid if its exact active
  stiffness product is in range. Check active exact SI products against
  the normal finite range before rounding; the scalar EI is rounded once
  nearest-even with a one-round data error. Never form an invented
  lateral product for manual input.
- Check active normalized stiffnesses and nonzero matrix coefficients
  against the exact range rules in `InstalledRange` and `ExactRange`.
  Nonzero normalized matrix entries must be strictly above the minimum
  normal lambda = 2^-1022 and finite, including after rounding and
  equilibration. Structural zeros are exact, with zero data error.
- Enforce the existing length, position, spring, normalized net load,
  clipped-width and SI reference and magnitude limits. Check original
  structural inputs even if net loads cancel. No anisotropy cutoff,
  snapping, regularization or blanket absolute SI tolerance.
- Exact normalized compliance and transfer coefficients are formed with
  integer/rational arithmetic and rounded once; never pre-round E I,
  squared direction length or distance powers. Interior evaluation
  coefficients may be subnormal or round to zero with absolute loss
  enclosed. This is distinct from the matrix range rule.
- The independent componentwise coefficient box can lose correlation
  information and refuse well-posed, highly anisotropic indeterminate
  systems. There is no universal permissible stiffness ratio. The
  [review counterexample](../validation/investigations/coupled-solver-design/spandraft_dev96_review.py)
  illustrates why neither more accurate candidates alone nor relaxed
  tolerances repair that proof limitation.

## Reduced system and verified solution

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
directed residuals, and contraction proof. EquilibratedSystem
constructs Rows/Columns from stored nonzero entries and derives matrix
data errors from relative rounding counts. This is safe only when a stored
zero is exact and all necessary nonzero entries stay normal through scaling.
The range rules above enforce that condition. Do not attach a positive error to a zero
entry and then omit it from the proof.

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

The same proof machinery serves the scalar and coupled layouts; the latter
uses eight state components per mechanical station. Exact stability precedes
the range checks and dispatch. A test-only forced-general path allows
independent comparisons with the exact scalar reduction. It is not a public
override.

## Output scales and continuous verification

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
the evaluated domain.

Keep tau = exact 1/100000000. For each delivered component and reaction
require |fhat-f_exact| <= B_f <= tau S_f. Use outward upper B_f,
directed lower reference D and ThresholdDown(D), not a diagnostic ratio.
Keep the existing SI reference limits [2^-969,2^1000], magnitude majorant
limit 2^1000, and budget for normalized flush and SI underflow. Unloaded
exact zero and structurally zero lateral fields of the proven fast path
need no invented nonzero error or reference-scale test of their own.

Certify every inward event side, reaction and complete open piece, not a
sampling grid. The lower scale is an acceptance reference, not a pointwise
relative-error promise. Bounds on physical magnitudes, intermediate
arithmetic and SI conversion are separate requirements. Each global
component has its own scale; a large response in one direction does not
directly loosen the other direction's budget.

The field evaluation is a fixed bounded expression from the mechanical
interval origin. Exact net load integrals supply uniform bounds on each
closed event piece using Bernstein coefficients. Other distance-dependent
leaves have nondecreasing outward magnitude/error majorants on the piece;
constant operands, divisors and branch membership are fixed. Every
intermediate, including the directed bound arithmetic and discarded
operands, must stay representable. Neither endpoint value cancellation
nor exact rounding at both endpoints establishes a uniform bound.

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
smaller evaluation bound at every query.

The native gradual/DAZ/FTZ result can differ, especially under cancellation;
error and magnitude enclose the possible loss. Exact zero shortcuts depend
on structural evidence, not nominal values. Directed bound operations must
enclose subnormal loss and preserve outward bounds across modes. In
particular SI conversion requires its own majorant, not an assumption
that scaling a rounded bound is monotone:

`DirectedScale(v, e, up)` is not monotone: `DirectedScale(BitDecrement(1),
-1022, up)` is nextUp(lambda), `DirectedScale(1, -1022, up)` is lambda. For
v zero or normal, v 2^e <= DirectedScale(v, e, up) <= max(v 2^e,
nextUp(lambda)) (L4a, from its branches). `Add(lambda, lambda, up)` and
`Add(nextUp(lambda), lambda, up)` are the same bits (L4b: the second sum is
a tie that rounds to the even 2 lambda). Hence for every bound beta <= B,
both in {0} or normal, `ToSi(value, beta, e)` reports a bound of at most
`OutputGateCheck.Check(B, D, e).BoundSI`, whichever of its two conditional
lambda additions occur. `Check` is therefore a valid SI
majorant for event sides and, with the uniform majorant B(x1), for pieces.
`SolverCoupledOutputGateTests` pins the non-monotone case, L4b and the
theorem over boundary bounds and exponents.

See `SolverCoupledBoundedMajorantTests`, `SolverCoupledOutputGateTests`
and `SolverCoupledFloatingPointModeTests`. The complete proofs, rounding
inventory and negative controls are preserved in the
[reviewed implementation record](https://github.com/Stephan-Entw/SpanDraft/blob/b41ee4eed089768e34b8b522878eb092e72299f4/docs/COUPLED_SOLVER_DESIGN.md#11-implementation-record).
Upstream geometric construction under altered FP modes is not claimed.

## Exact net loads and zero proofs

Both global paths (scalar fast path, including manual sections, and coupled
kernel) solve one immutable description of the net loads (`NetLoads`). The
planar reference solver keeps summing the individual loads and is unchanged.
This rule applies to every global path, including the scalar fast path.

For stable models, exact feasibility proves global zero moment or shear without
replacing the verified numerical solution. Zero moment implies zero curvature:
the proof propagates vertical displacement and slope, imposing station and
spring conditions and freeing slope at releases. Zero shear implies constant
moment between events: the proof propagates displacement, slope and moment,
including exact section compliance and all event jumps. Manual-compatible input
uses three vertical states; geometric input uses six coupled states. Affine-set
intersection and free-coordinate operations preserve feasibility exactly.
Nonzero line load or force away from transverse restraint rules out either proof.

Each exact feasibility proof is bounded to 100,000 checked operations, 8,192 bits per reduced
numerator or denominator and a binary exponent magnitude of 16,384. Exhaustion
means unknown, never zero. On shear proof exhaustion the earlier symmetric
zero-shear proof remains a fallback, comparing original and reflected section
partitions by a linear merge. Cheap static proofs remain independent of this
budget. These caps are resource limits, not completeness guarantees.
Proved moment and shear components and their bounds are exact zero; displacement
and slopes still use the verified solve. Where a proof applies to reactions, the corresponding proved reaction
opposes the exact station load. The unloaded and full-zero-deformation shortcuts
remain distinct from these field proofs.

### Net data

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

### Excitation and range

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

- **Zero bending:** no net line load, every net force on a rigid transverse
  restraint and every net couple on a rigid rotational restraint. The loads do
  no work, so the stable beam's state is zero. No linear system is solved; the
  reactions oppose the loads and pass the reaction gate.
- **Zero shear:** no net line load, every net force on a transverse restraint,
  and either exactly one such station, or exactly two without any rotational
  restraint and net couples summing to zero. Vy and Vz are published as exact
  zeros, replace the solved shear states in field evaluation, and the force
  reactions are the opposed station forces.

These cheap sufficient conditions complement the bounded exact feasibility
proofs above. Outside a successful proof, small computed values do not
establish zero.

The full-zero-deformation shortcut, zero moment and zero shear are different
proofs; a zero moment field can have nonzero piecewise affine displacement
at releases. A proof budget refusal leaves the field unknown and does not
by itself reject the ordinary verified solve. Compact directional display
requires exactly zero coefficient intervals on every piece; a resultant
zero requires its zero upper certificate. Neither is inferred from a
rounded field or from nominal component extrema.

## Continuous resultant certificates

Each pair of consecutive event stations is one piece belonging to one
section, with exact h = b-a and t = (x-a)/h. Enclose the initial right-sided
state using its verified field bounds. For the exact net affine load
q(t) = e_z (q0 + dq t) and exact compliance H:

```text
v(t) = v0 + h e_z q0 t + h e_z dq t^2/2
m(t) = m0 + h v0 t + h^2 e_z q0 t^2/2 + h^2 e_z dq t^3/6
w(t) = w0 + h psi0 t + h^2 H m0 t^2/2 + h^3 H v0 t^3/6
       + h^4 H e_z q0 t^4/24 + h^4 H e_z dq t^5/120
```

All polynomial coefficients use exact rational interval operations. The
displacement coefficients are then
[rounded outwards](#bounded-coefficient-length); shear and moment
coefficients stay exact. Dropping
correlations widens the enclosure, never narrows it. The manual-compatible
specialization applies exact vertical compliance to the vertical coefficients;
lateral coefficients are structurally zero. Use the same pieces for all
three norm maxima and stress, without another solve.

Bernstein control boxes enclose each polynomial by convexity. For degree n,
control k is the sum of c_j times C(k,j)/C(n,j) for j <= k. The largest
control-box norm bounds the whole piece. Exact de Casteljau halving refines
the largest unresolved upper bound. Offer both inward endpoints and
representable midpoints. Convert the candidate position to Binary64 once,
then evaluate the lower witness at that exact stored position, not its
unrounded precursor. Exact ties prefer earlier x, then Left before Right.

For squared upper and lower bounds U2 and L2, the scale gap
sqrt(U2)-sqrt(L2) <= T is decided exactly by
d = U2-L2-T^2 <= 0 or d^2 <= 4 T^2 L2. The low-level tolerance is the sum
of the corresponding lower SI component scales divided by 10^8. Constant
pieces whose positive-order intervals are exactly zero retain their
permanent upper bounds outside the refinement queue. The maximum over all
active and terminal bounds and the witness remains the upper bound.
Search is bounded by 4096 + 64 times the number of pieces splits and
depth 128. No narrow leaf, exhausted queue or budget grants acceptance.

Norm bounds bracket square roots on the nonnegative Binary64 bit lattice
with exact comparisons; the nominal stored-field norm is rounded nearest
even by midpoint-square comparison. The outward interval contains the
exact continuous maximum, not necessarily the nominal witness value;
the error bound encloses the discrepancy. A witness is reproducible and
near-maximizing, not a proof of exact or earliest argmax. Both sides of
discontinuities participate.

### Engineering resultant accuracy

The same search tries the relative witness test
U2 <= (1+tau)^2 L2 and the relative published-value criterion, or the mixed
criterion in [Engineering](ENGINEERING.md#installed-geometry).
A positive upper bound requires a positive nominal value. The mixed gate
is scale-relative absolute accuracy, not a claim about physical significance.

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

## Continuous stress certificates

Each segment has independent signed tensile and compressive certificates,
over its own closed longitudinal domain and section fibres. For a shared
boundary use each segment's inward side. The two signed extrema are not
formed by separately maximizing the two moments. The nominal value is
evaluated from the stored SI moments and the selected witness; for geometry
it uses the midpoint of the enclosed installation rotation. The exact
interval and outward error enclose the reference stress and its maximum
or minimum. They do not prove an exact argmax. A proved unloaded result
uses deterministic fibres or manual sides and exact zero.

With the local, centroid-relative fibre p = (y, z), the installation angle
alpha, R = [[cos, -sin], [sin, cos]] and m = (Mz, My) from the event pieces above:

```text
sigma(x, p) = p . g(x)         g = -R^T J^-1 m
J^-1 = E H = 1/(I1 I2 n) [[I1 dy^2 + I2 dz^2, (I1 - I2) dy dz],
                          [(I1 - I2) dy dz,   I1 dz^2 + I2 dy^2]],  n = dy^2 + dz^2
```

The stored principal direction d is authoritative for J, not for the rotation
of the contour: d and -d give the same tensor, while a half turn of the contour
changes tension into compression. J^-1 comes exactly from the compliance formula above times E.

The contour uses the [stored installation](COUPLED_BENDING.md), an exact
quarter turn count and a dyadic offset alpha. Enclose sine and cosine of alpha
first, then apply the exact quarter-turn permutation of the two intervals.
For u = |alpha| <= 2^-64,
sin u is in [u - u^3/6, u] and cos in [1 - u^2/2, 1] (alternating series).
Otherwise the Taylor polynomials with 40 terms (degrees 78 and 79) carry the
Lagrange remainders |alpha|^79/79! and |alpha|^80/80!; for |alpha| <= 4 these
dominate the first omitted terms. The endpoints are
[rounded outwards](#bounded-coefficient-length).

### Bounded coefficient length

The exact inverse tensor and compliance have long denominators, and the
fractions formed with them reach several hundred bits. Carried through a search,
they dominate its cost without adding useful accuracy, because the coefficients
already enclose verified field bounds. Three
kinds of intervals are therefore rounded outwards once, before a search uses
them: sine and cosine of the installation, the gradient coefficients g of the
stress pieces and of the unit moments in T, and the displacement coefficients.

The endpoints are rounded outwards on the grid
2^(floor(log2(largest magnitude)) - 128) of each component interval. The result
contains the exact interval, so every upper and lower bound remains proved; each
endpoint moves by at most 2^-128 of the largest magnitude. Exact zero stays
exact, so zero proofs and constant pieces are unaffected. The searches
themselves add no rounding, and the nominal stress uses the unrounded gradient.

### Represented geometry and support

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

### Preselection of candidates

Most elements of a slotted or finely divided contour can never be extreme for a
given gradient. Before the exact evaluation, binary64 values leave out the
candidates that are proved to be below another one. They decide only what is left
out; bounds, witnesses and ties come from the exact evaluation of the rest, in
unchanged order, and are identical to those of all candidates.

For corner gradients g (one for an upper bound, up to four for a witness), a
fixed fibre p has the value min p . g over the corners. A sector with centre c
and radius r has min (c . g + r |g|), the value of its full circle, which no
point of the arc exceeds. The threshold is the largest value of the fixed fibres
only, because these belong to the contour. A candidate is left out if its value
is below the threshold minus the reserve 2^-40 M G, where M is the largest
|p_y| + |p_z| or |c_y| + |c_z| + 2 r of the section and G the largest
|g_y| + |g_z| of the corners.

With u = 2^-53, every input is rounded once. A radial limit c + d sqrt(r^2 / |d|^2)
then has an error of at most 8 u M in the sum of its components. Rounding g adds
u M G, and the products and sums at most 3 u M G. For a sector, the rounded
centre, the radius, |g|, the products and the sums add up to at most 10 u M G.
Including second-order terms, each value is therefore within 16 u M G of its exact
value, and two values within 32 u M G. The reserve is 8192 u M G; it also covers
the rounding of M, G and the threshold, the 2^-96 brackets of the exact values,
and the doubled unit error of a directed rounding mode.

The bound needs results without overflow and with negligible underflow.
Preselection therefore applies only if M and G lie in [2^-250, 2^250] and all
squared radii and direction lengths in [2^-500, 2^500]. Otherwise every
candidate is evaluated exactly.

### Manual section stress

For the selected directed moduli W+ and W-, the two fixed side stresses
are -My/W+ and +My/W-. Current manual input has W+=W-=W; unequal directed
moduli are only an internal arithmetic case, not a supported new input.
An unused axis supplies no contour or lateral tensor. Use the convex
maximum of the two stress coefficients as the support; its lower witness
selects a fixed side and the larger lower endpoint (positive side on a tie).
For compression maximize the negated stresses. No fictitious fibre
coordinates are attached.

### Stress search and acceptance

Per segment, sigma and -sigma are maximized separately over its event pieces.
The cubic gradient boxes give Bernstein controls
b0 = c0, b1 = c0 + c1/3, b2 = c0 + 2 c1/3 + c2/3, b3 = c0 + c1 + c2 + c3, whose
largest support bounds a leaf; leaves are halved by exact de Casteljau, and
witnesses, sides and ties follow the resultant witness rules above.

With D_Mz and D_My, deterministic lower bounds of the largest stress magnitude
of a unit moment component of the section, and S_Mz, S_My, the lower SI moment
scales of the solve (S_Mz = 0 on the scalar fast path):

```text
T = (S_Mz D_Mz + S_My D_My) / 10^8
```

The search stops exactly when U - L <= T. It refuses beyond 4096 + 64 pieces of
the segment splits or depth 128. T refers to the reference scale of the solve,
not to the actual stress: for a small response it can be far larger than the
stress, and the certificate, though correct, then says little. The assessment must use the bounds for safety and distinguish uncertain
zero from proved zero.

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

For manual input the scale tolerance is S_My max(1/W+,1/W-)/10^8.
The global stress/utilization and safety gate is defined in
[Engineering](ENGINEERING.md#installed-geometry). Local presentation
classification is separate. All searches share the existing finite
budgets; an unresolved proof is a typed failure, not a partial report.

## Evidence and retained derivations

The active [validation matrix](VALIDATION.md#global-bending-evidence) identifies
the independent references, tests and acceptance scope. Historical derivations,
review counterexamples, implementation audits and their original instructions
are available at the reviewed revision:
[solver design](https://github.com/Stephan-Entw/SpanDraft/blob/b41ee4eed089768e34b8b522878eb092e72299f4/docs/COUPLED_SOLVER_DESIGN.md),
[verification specification](https://github.com/Stephan-Entw/SpanDraft/blob/b41ee4eed089768e34b8b522878eb092e72299f4/docs/COUPLED_SOLVER_VERIFICATION.md)
and [automatic compatibility design](https://github.com/Stephan-Entw/SpanDraft/blob/b41ee4eed089768e34b8b522878eb092e72299f4/docs/AUTOMATIC_BENDING_COMPATIBILITY.md).
They describe their respective development stages, not additional active
requirements. The current contracts take precedence.
