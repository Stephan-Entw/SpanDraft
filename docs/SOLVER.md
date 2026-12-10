# Beam solver

`EulerBernoulliBeamSolver.Solve(BeamModel)` is the product solver entry point
for both beam contracts. It validates the [Core model](DOMAIN.md), adapts it
to the state solver and returns an immutable `BeamSolution` referencing the
original model. Regular projects use `GlobalBending`; the solver automatically
chooses a vertical scalar fast path or a coupled state-transfer path after
full stability checks. `LegacyPlanar` is a historical scalar reference, not a
regular product mode. See [dispatch](#installed-geometry) and
[NUMERICS.md](NUMERICS.md) for proof and range requirements.

## Mechanical formulation

The regular model uses linear-elastic Euler–Bernoulli bending in two
transverse directions with small displacements and rotations and piecewise
constant section stiffness. The [global equations and signs](COUPLED_BENDING.md)
define the vector generalization of the scalar formulas below. A geometric
section is never replaced by a planar approximation. The following scalar
formulas describe the legacy kernel and the exact decoupled vertical reduction,
except where the global net-load contract supersedes legacy load preparation.

With displacement w, rotation θ, bending moment M, shear V and distributed
load intensity q, the open-interval equations are θ = w′, EI θ′ = M,
M′ = V and V′ = q. Positive M is sagging. Positive axial force would denote
tension. The public load model has no external axial loads. Axial displacement
u and axial force N are exactly +0 everywhere. An axial restraint has a
present, exactly +0 reaction. The solver does not form EA.

Mechanical stations are the beam ends, supports, hinges and stiffness
boundaries, including boundaries between equal sections. The free components
of the right-sided state (w, θ, M, V) are the unknowns. Prescribed components
are eliminated exactly. All other point-load positions and distributed-load
endpoints add event stations for output, even for zero loads. They add no
unknowns and do not change the mechanical matrix. Equal stored global
coordinates share a station, including signed zeros. Distinct coordinates
remain distinct. Each interval belongs to the segment at its left endpoint,
using exact boundary comparisons. Identity, order and presence decisions on
coordinates and spring stiffnesses read the stored bits, and coordinate
differences that decide a range rule or form a coefficient round with
gradual underflow. They agree with the native operations in gradual mode and
do not depend on the DAZ/FTZ state of the calling thread.

For distance s from the beginning of a mechanical interval, with right-sided
initial state (w₀, θ₀, M₀, V₀), transfer has the form:

```text
V(s) = V₀ + P_V(s)
M(s) = M₀ + V₀ s + P_M(s)
θ(s) = θ₀ + (M₀ s + V₀ s²/2 + P_θ(s)) / EI
w(s) = w₀ + θ₀ s + (M₀ s²/2 + V₀ s³/6 + P_w(s)) / EI
```

For n = 0, 1, 2 and 3 these P terms are, in order, the integral of
`q(t)(s − t)^n/n!` from 0 to s, plus the sum of
`P(s − t)^n/n!` over included point forces. From n = 1 onward subtract
`C(s − t)^(n−1)/(n−1)!` for each included point moment. The evaluation
side determines whether a point load at s is included. Loads at mechanical
stations act through the jump conditions. Linear distributed loads are
integrated as constant and ramp terms using distances from stored global
coordinates. Clipped parts of a load interpolate their intensities, with
interpolation error included in the bound. Overlapping loads add. Fields
are evaluated directly from the origin
of the mechanical interval, avoiding propagation through intermediate event
stations.

| Support | Prescribed zero components |
| --- | --- |
| Fixed | u, w, θ |
| Pinned | u, w |
| Roller | w |
| Spring | u, and w for rigid transverse translation |

In global mechanics each vertical rigid or elastic displacement restraint
also imposes rigid lateral translation; each vertical rigid or elastic slope
restraint imposes rigid lateral slope. No lateral spring is introduced. A
rotational spring alone does not impose lateral translation. See the
[global restraint table](COUPLED_BENDING.md#supports-and-directional-features).
Coincident rigid supports take the union of restraints. The solver returns
one reaction per station and effective direction, including a zero reaction
where applicable. Free directions have absent reactions.

Across an interior event the force jump is
`V⁺ − V⁻ = Σ point forces + ReactionY` and the moment jump is
`M⁺ − M⁻ = −(Σ point moments + ReactionMoment)`. An absent reaction counts
as zero. A change in distributed-load intensity changes derivatives and
leaves V and M continuous. A stiffness boundary alone preserves w, θ, M
and V, while curvature is M/EI on each side.

A translational spring contributes `R = −k w⁺` and a rotational spring
contributes `C = −k_θ θ⁺`. The corresponding spring terms enter the jump
equations while the elastically restrained state components remain unknown. In the shear jump
move `+k w⁺` to the left side. In the moment jump move `−k_θ θ⁺` to the
left side.
For each spring reaction the jump and spring law are evaluated with separate
verified bounds. Their difference must fit the sum of the bounds. A violation
is an internal inconsistency. The smaller bound determines the reported
reaction, with the jump selected on a tie.

A hinge prescribes zero M (My) on both sides and allows θ (psi_z) to jump.
In global mechanics wy, psi_y, Mz and Vy remain continuous, except for the
ordinary applicable event jumps; the hinge itself introduces no lateral release. The moment
condition replaces rotational continuity. Transverse displacement is
continuous and shear follows the usual jump law, including a coincident force
or reaction. A computed hinge moment outside its propagated zero bound is an
internal inconsistency. Valid coincidences are defined by the
[domain model](DOMAIN.md#supports-hinges-and-validation).

## Stability and verified output

Core validation precedes the exact kinematic stability check. Stability
requires an axial restraint and full rank for the bending rigid-body modes on
the stored Binary64 positions. Each part between hinges has motion
`w = a + bx`, `θ = b`. Enforce equal w at each hinge, zero w at each
transverse restraint on each part touching it and zero slope at each
rotational restraint. Springs count in their effective directions regardless
of their stiffness. A stiffness boundary adds no restraint. Full rank binds
all `2 × (hinge count + 1)` bending modes. Without a hinge, this needs a
transverse and rotational restraint or transverse restraints at two distinct
positions. For global beams the lateral affine field must also be fully restrained,
including manual-compatible models. The check runs for unloaded models and
takes precedence over numerical range failures, including an out-of-range
adapter EI product.

The solver forms a reduced linear system from the transfer and station
conditions. Power-of-two normalization and Ruiz equilibration precede dense
LU factorization with partial pivoting and refinement. For a loaded model,
adjoint residuals and a directed contraction proof with μ < 1 bound the error
of the candidate. The output gate requires a verified error bound for
event sides, reactions and entire open pieces. At every delivered
position and side, the bound must meet the exact threshold relative to
the mechanical reference scale. That scale measures solver error on the
specified inputs and remains meaningful where individual field values vanish.

The [floating-point contract](../validation/investigations/solver-rework/FLOATING_POINT_CONTRACT.md)
defines the reference, excitation norm, scale formulas, directed comparison
and all range requirements. It covers the rounding of the adapter EI product.
The proof and bounds are internal. A stable model may still fail range
checks or the proof. Close positions alone do not imply a mechanism and
receive no snapping, grouping or regularization.

After validation, stability and numerical setup, the legacy reference can
return exact zeros without factorization when every primitive is zero. Its
nonzero cancelling primitives retain the loaded path. Global beams instead
use exact net loads: complete cancellation is unloaded. Loads on rigid
restraints can prove zero deformation with nonzero reactions; separate exact
proofs can establish zero moment or shear without zero deformation. A nominal
zero or zero rounded right-hand side proves none of these states. See
[net loads and zero proofs](NUMERICS.md#exact-net-loads-and-zero-proofs).
A rejection returns no partial solution.

## Public errors

A null model raises `ArgumentNullException`. Expected rejections raise
`BeamSolverException` with a structured code.

| Code | Meaning |
| --- | --- |
| `InvalidModel` | The model violates a Core validation rule or an equivalent kernel precondition. Core failures carry the original `ValidationErrors`. |
| `UnstableModel` | The exact kinematic check leaves an axial or bending rigid-body mode. |
| `IllConditionedSystem` | The loaded system has a zero pivot (`ZeroPivot`), a missing proof (`NotVerified`) or a failed output gate (`Gate`). A condition-number estimate does not determine this code. |
| `NumericalFailure` | A numerical range rule failed (`NumericalRange`), a required value was nonfinite (`NonFinite`) or an internal consistency check failed (`InternalInconsistency`). A nonzero pivot at or below the normal boundary is a range failure. |

Kernel rejections preserve their cause as the inner exception. The cause
types are internal. Other codes carry an empty validation error list.
[ANALYSIS.md](ANALYSIS.md) defines the application-level outcome.

## Result fields and extrema

`Nodes` is the immutable list of event stations in position order, with
displacements, rotation and nullable reactions. `RotationRadians` at a
hinge gives the right rotation and `RotationLeftRadians` gives the left
rotation. The latter is absent at other stations.

`EvaluateAt(Length position, EvaluationSide side)` returns u, w, θ, N, V and
M in SI. A side is required. At an interior event it selects the one-sided
limit. Both sides agree within an open piece and select the inner limit at
a beam endpoint. At an event, continuous w and θ match the node bit for bit,
except for θ at a hinge. Prescribed zeros remain exact and V and M keep
their individual limits. An out-of-range coordinate or undefined side raises
`ArgumentOutOfRangeException`. There is no solver sampling grid.

On an open piece with a linear load the maximum degrees of w, θ, M and V are
5, 4, 3 and 2. For constant intensity each degree is one lower. Signed global
minima and maxima of w, V and M use the interior sides of piece ends and the
interior roots of θ, q and V respectively. An interior extremum has no side.
At 0 the reported side is Right and at L it is Left. A constant interval is
represented by an endpoint.

Local root decisions use 32ε for endpoint assignment and root
deduplication and 64ε for rounding comparisons, where ε = 2⁻⁵². Unresolvable
root clusters may have one representative. For value ties under the relative
comparison `|a/scale − b/scale| ≤ 64ε`, with `scale = max(|a|, |b|)`,
prefer the smallest global position, then Left before Right. Two zeros
also tie.
There is no absolute SI tie tolerance. Each result can be reproduced by
`EvaluateAt` at its published position and side. The output bound covers
the value there, not a general bound on the missed continuous component
maximum or on the exact extremum position. Candidate completeness has
separate independent tests; the legacy root-candidate limitation is tracked
separately. Global resultant and stress maxima use continuous certificates
rather than assuming completeness of these component candidates.

`SegmentExtrema` restricts the same calculation to each segment's pieces.
At a shared boundary, each segment uses its own interior side. The
[engineering assessment](ENGINEERING.md) uses these segment extrema.

## Installed geometry

An installed beam bends in global y and z with the authoritative principal
representation of each segment: E, the principal moments I1 ≥ I2 and the
stored direction of principal axis 1, never the rounded projection.
[COUPLED_BENDING.md](COUPLED_BENDING.md) defines the mechanics and signs and
[NUMERICS.md](NUMERICS.md) the numerical contract.
Dispatch validates the model, builds the immutable input, checks full
stability (axial, lateral and vertical), classifies coupling by stored bits,
and runs the numerical range checks for the selected path before solving.
When every section is decoupled, the scalar kernel uses only active vertical
EI products. This includes mixed and manual beams. Every geometric
principal moment must still be positive and finite and its direction valid.
The coupled path checks both principal products of every geometric section.
See the [range contract](NUMERICS.md#normalization-and-range).

There is no
local principal-axis solve, segmentwise fallback or threshold on a projected
product moment. The public error codes are those of the planar solver: a
lateral rigid-body mode is `UnstableModel`; a failed coefficient range,
proof or output gate maps as above.

`BeamSolution.BendingMode` names the mode. For an installed beam the
historical scalar members are the vertical aliases: `TransverseDisplacement`
is wz, `RotationRadians` and `RotationLeftRadians` are ψZ, `ShearForce` is
Vz, `BendingMoment` is My, `ReactionY` is the vertical force reaction and
`ReactionMoment` the moment reaction about y. Directional members hold both
directions: `DisplacementY/Z`, `SlopeY/Z`, `ShearForceY/Z`,
`BendingMomentZ` (Mz) and `BendingMomentY` (My) per section;
`DisplacementY/Z`, `SlopeY/Z`, `SlopeLeftZ` (only at a release, which frees
ψZ only), `ReactionForceY/Z`, `ReactionMomentY` (conjugate to ψZ) and
`ReactionMomentZ` (conjugate to ψY) per node. A reaction exists exactly for
a bound direction; the axial reaction and every lateral reaction of a
decoupled beam are +0. `Extrema` and `SegmentExtrema` are vertical (wz, Vz,
My); `LateralExtrema` and `LateralSegmentExtrema` describe wy, Vy and Mz.
The continuous norms of displacement, shear and moment and signed segment
stresses are certified by internal postprocessing of the accepted solution
and exposed through [Engineering](ENGINEERING.md#installed-geometry), not by
combining separate component extrema. Global bending uses
[exact net loads](NUMERICS.md#exact-net-loads-and-zero-proofs); the legacy
reference keeps individual loads.
For a planar beam every directional member is null: its other direction is
not modeled, which differs from the exact +0 of a decoupled installed beam.

## Migration comparison

Historical projects are converted by the [project reader](PROJECT_FORMAT.md#bending-representation).
The contract preserves the represented mechanical inputs and side conventions,
not the legacy accumulation order or numerical acceptance decisions. Exact net
loads and distinct proof gates can change whether a model is accepted. For two
successful solutions of the same exact reference, a corresponding node value
satisfies `|legacy - global| <= B_legacy + B_global` using the respective
certified bounds; no extra comparison tolerance is necessary. A mechanically
equivalent decoupled global model has exact zero lateral fields. Historical
fixture tests additionally require the observed success/failure status and code
to agree; that evidence is not a universal equivalence theorem.

## Limits and evidence

The model supports coupled bending of a straight beam with piecewise-constant
stiffness and externally applied vertical loads and generalized My couples.
Loaded axial mechanics, arbitrary lateral loads, axial or shear releases,
spring hinges, support movement, shear deformation, nonlinear mechanics and
general spatial structures are outside its scope. Torsion, nonlinear distributed-load profiles
and continuously varying stiffness are also outside the model. Dense
matrices require quadratic storage and cubic solve and verification work in
the number of unknowns. The solver has no general size or latency guarantee.
Short pieces far from the origin can limit the representability of interior
extremum positions. See [TESTING.md](TESTING.md) and [VALIDATION.md](VALIDATION.md)
for the product tests and independent acceptance.
