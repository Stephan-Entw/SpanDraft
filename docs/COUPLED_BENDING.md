# Global coupled bending mechanics

This reference defines the mechanical equations, signs and frozen analytical
fixtures for the global beam model. Changes to the equations, signs or fixture
values require explicit approval. See [Domain](DOMAIN.md#segment-bending),
[Solver](SOLVER.md), [Numerics](NUMERICS.md) and [Validation](VALIDATION.md).

## Scope

The model is linear-elastic Euler–Bernoulli bending of a straight beam in
two transverse directions with small displacements and rotations. Each
segment has constant E and a constant centroidal section tensor. All
transverse force resultants are bending-only idealizations acting through
the shear center. Torsion, warping, shear deformation, axial–bending
interaction and shear-center eccentricity are outside the supported model.

## Axes and state

The global axes are right-handed: x runs along the beam, z points upward
and y completes the system. A positive installation rotation is about +x,
turning +y toward +z.

The state uses directional beam slopes, not a 3D rotation vector:

```text
w   = [wy, wz]            transverse displacement
psi = w' = [dwy/dx, dwz/dx]
m   = [Mz, My]            generalized bending resultants
v   = [Vy, Vz]            generalized transverse shear resultants
J   = [[Iz, Iyz], [Iyz, Iy]]   centroidal section tensor
```

`J` is the tensor `∫ [Y Z]ᵀ [Y Z] dA` in centroidal coordinates. Its
entries follow the [section conventions](DOMAIN.md#cross-section-geometry).
`psi_z` reproduces the historical scalar rotation Θ; `My` reproduces the
positive-sagging scalar moment M. These are generalized work-conjugate
components, not the Cartesian components of a spatial rotation vector. For
infinitesimal bending the rotation vector is (0, −psi_z, psi_y), so a physical
applied torque about +y has the opposite sign of the generalized couple Cy;
about +z it has the same sign as Cz. The model's labels and reaction signs
follow the generalized convention. No additional moment direction is exposed.

## Equations

On open intervals:

```text
w'   = psi
psi' = (E J)^-1 m
m'   = v
v'   = q
```

The strain energy is `1/2 ∫ kappaᵀ (E J) kappa dx` with
`kappa = [wy'', wz'']`, so `m = E J kappa`.

Current product loads remain `q = [0, qz]`, point force `p = [0, Pz]` and
point moment `c = [0, Cy]`. The point moment `c` is work-conjugate to
`psi`. Across an interior event:

```text
v+ − v− = p
m+ − m− = −c
```

Support reactions enter these jumps as in [SOLVER.md](SOLVER.md#mechanical-formulation).
With Iyz = 0 and only z loads, the z equations are today's planar solver.

## Bending stress

For centroid-relative section coordinates (y, z):

```text
sigma_x(y, z) = −[y z] J^-1 m
```

With Iyz = 0 and m = [0, My], this reduces to `−My z / Iy`, where tension
is positive and a sagging moment puts the bottom fiber in tension.

## Installation rotation

The mechanical installation rotation `a` is separate from the stored
section geometry. The stored geometry and its y/z properties are unchanged.

```text
R(a) = [[cos a, −sin a], [sin a, cos a]]
J(a) = R(a) J0 R(a)ᵀ
```

The Binary64 values 0, ±`Math.PI/2` and `Math.PI` denote the exact angles
0, ±π/2 and π, both as installation rotations and as principal axis angles.
Every other finite value denotes itself. The installed principal axis angle
is β = a + φ without rounding; see [Numerical contract](#numerical-contract).
So 0° gives `J0`, ±180° gives `J0`, and ±90° gives
`[[Iy0, −Iyz0], [−Iyz0, Iz0]]` exactly. No other angle is snapped.

The solver has no Iyz tolerance of its own. Canonicalization of near-zero
coupling belongs to the section and domain geometry. The solver consumes
the canonical tensor as given.

## Numerical contract

**Representation.** The installed tensor is authoritatively stored as two
Binary64 principal moments I₁ ≥ I₂ > 0, taken exactly from the section or as
their mean for an [isotropic contour](DOMAIN.md#idealization-of-contour-sections), and
a Binary64 direction d = (dy, dz) of principal axis 1. It represents exactly

```text
J = I₂ ê êᵀ + I₁ ê⊥ ê⊥ᵀ,   ê = d / |d|
```

J is positive definite by construction and its eigenvalues are exactly I₁
and I₂. d is an exact cardinal vector if and only if β is exactly cardinal
or the tensor was canonicalized. `IsDecoupled` reports exactly that state.
d and −d represent the same tensor; record equality is structural and
distinguishes them.

**Angle reduction.** Angles are held as k·π/2 + δ with an exact dyadic δ.
The residual r = δ − j·π/2 to the nearest quarter turn needs no π when
j = 0 and is then exact. Otherwise it uses π/2 to 256 bits; a residual
that needs π is then at least 2⁻¹¹⁴ in magnitude. So the residual is
correctly rounded (faithful in the theoretical case of an exact rounding
midpoint) and never falsely zero. For |r̃| ≤ 2⁻²⁷ the direction is (1, r̃), which is
correctly rounded without a platform function; larger residuals use the
platform sin and cos.

**Canonicalization.** The frozen criterion
`|Jyz| ≤ 64 × 2⁻⁵² × √(Jyy Jzz)` is applied exactly to the represented
tensor before any rounded projection, as the equivalent integer inequality
`dy² dz² Δ² (2⁹² − 1) ≤ |d|⁴ I₁ I₂` with Δ = I₁ − I₂. If it holds, d is set
to the cardinal vector of the nearest quadrant. I₁ and I₂ stay exact. A
contour section applies the wider limit of its
[idealization](DOMAIN.md#idealization-of-contour-sections) in the same place and
arithmetic. E2 below states the roundoff criterion only.

**Projection.** `Projection` returns (Iz, Iyz, Iy) as rounded Binary64
components. The formula branch depends only on component magnitudes, so
quarter and half turns map the projection bitwise. β → −β mirrors it bitwise
when the platform sin is odd, as in common libraries. The
diagonals lie in [I₂, I₁] and never overflow. The projection as a whole can
be singular or indefinite for strongly anisotropic sections, and a projected
Iyz of zero does not mean decoupled. Analysis must therefore never invert
the projection; it must evaluate the compliance from (I₁, I₂, d).

**Error bounds.** With u = 2⁻⁵³:

| Bound | Statement |
| --- | --- |
| E1 direction | angle(d) − β ≤ 4u·\|r\| + 2⁻¹⁰⁷⁵ before canonicalization. Assumes platform sin and cos within 1 ulp for \|r\| > 2⁻²⁷. |
| E2 canonicalization | Removes only coupling within the criterion. Each diagonal moves by at most 2⁻⁴⁵ relative. This is a deliberate change, not rounding. |
| E3 projection | Each component against the represented tensor: Iz, Iy ≤ 8u and Iyz ≤ 6u relative, plus 2⁻¹⁰⁷³ absolute. No platform assumption. |

For a tensor that is not canonicalized, each projected component is within
16u of the mathematical tensor of the given (a, φ, I₁, I₂), plus the
absolute term. The bound excludes E2.

**Totality and persistence.** Tensor construction is total for finite
I₁ ≥ I₂ > 0, a finite φ and a canonical installation. Every valid installed
segment can therefore be constructed, saved, read and recovered unchanged.
Numerical limits of the coupled solver are analysis errors, never read
failures.

**Limitations.**

- Results are not bitwise equal across platforms: the direction depends on
  the platform sin and cos, and φ comes from the platform `Atan2`. One ulp in
  φ can change the sign of a tiny Iyz or the canonicalization decision near
  an alignment.
- The geometric kernel determines φ with an error of about u·I₁/(I₁ − I₂)
  and I₂ as det/I₁. Under high anisotropy this uncertainty dominates.
- In the subnormal range the projection has only absolute resolution.

## Planar compatibility and axis conversion

Each segment has exactly one mechanical bending description, subject to the
[beam-level compatibility rule](DOMAIN.md#segment-bending):

- `PlanarAxis` is scalar bending about one selected axis. It is valid for
  every section definition. It is the permanent state of manual sections and
  the compatibility state of historical geometric sections.
- `InstalledGeometry` installs the complete geometric section about x with
  the rotation `a` defined above. Only a geometric section can be installed.

The [project reader](PROJECT_FORMAT.md#bending-representation) validates
historical axis descriptions and converts geometric segments on open.
The table specifies the installed orientation for each historical axis. It chooses the
installation rotation that maps the positive transverse side of the old
selected axis to global +z. This preserves the side and therefore the sign
of displacement and stress, not only I. φ is the angle of principal axis e₁
from +y toward +z, as in [DOMAIN.md](DOMAIN.md#cross-section-geometry).

| Old axis | Positive transverse side | Installation rotation |
| --- | --- | --- |
| Y | +z | 0° |
| Z | +y | +90° |
| U (e₁) | e₂ | −φ |
| V (e₂) | e₁ | 90° − φ |

An installation stores q · π/2 + d modulo 2π, where q is in 0–3 and
d is an exact Binary64 offset in (−π, π) with canonical positive zero.
Numeric input keeps the existing exact cardinal meanings. A raw offset,
including a value with the bits of `Math.PI / 2`, is always dyadic.
U and V cancel φ exactly using the offset and differ by one exact quarter
turn. The scalar angle in (−π, π] is used for display. A committed numeric
edit sets a new installation.

## Supports and directional features

| Support or feature | Restrained or acting components |
| --- | --- |
| Fixed | wy, wz, psi_y, psi_z, axial U |
| Pinned | wy, wz, axial U |
| Roller | wy, wz; axial U stays free |
| Spring support | axial U, as today |
| Translational spring | rigid wy guide, elastic wz |
| Rotational spring | rigid psi_y guide, elastic psi_z |
| Rigid transverse translation option | rigid wy and wz |
| Moment release (hinge) | releases My only; psi_z may jump |

At a moment release, wy, psi_y, Mz and Vy remain continuous. Existing
directional features stay directional. In particular, no spring acts in y.

## Stability

The full kinematic check runs before solver dispatch. Rigid lateral guides
preserve the stability classification of the scalar model, including
unloaded models. A moment release still affects only vertical bending.
See the [stability contract](SOLVER.md#stability-and-verified-output).

Full axial, lateral and vertical stability applies to every `GlobalBending`
beam, including manual-only and mixed compatible beams. Only the internal
`LegacyPlanar` reference omits lateral mechanics. Lateral rigid-body motion
has two coefficients wy = a + bx throughout the beam: releases do not free
psi_y. A rigid lateral translation imposes a + bx = 0, and a rigid lateral
rotation imposes b = 0. Rank two eliminates both coefficients. Vertical rank
uses a separate affine field per part between releases and continuity of wz
at releases. Springs constrain their effective directions regardless of
stiffness magnitude.

For decoupled global beams the lateral problem has no external work. Testing
the homogeneous equilibrium by its own displacement gives
`integral E Iz (wy'')² dx = 0`. The assumed finite positive lateral stiffness
then implies zero curvature; continuity and rank two imply wy = psi_y =
Mz = Vy = 0. This proof includes manual sections without assigning them a
numerical lateral stiffness. Reactions are zero only in actually bound
directions; free reactions are absent.

## Frozen fixtures

All fixtures use E = L = 1 and a cantilever fixed at x = 0. The base
rectangle has b = 2 along y and h = 1 along z, so
`J0 = [[2/3, 0], [0, 1/6]]`. The rational rotation has cos α = 4/5 and
sin α = 3/5.

| Case | J | Tip load | w(1) | psi(1) |
| --- | --- | --- | --- | --- |
| Rectangle, α = 0 | [[2/3, 0], [0, 1/6]] | Pz = −1 | [0, −2] | [0, −3] |
| Rectangle, α = +90° | [[1/6, 0], [0, 2/3]] | Pz = −1 | [0, −1/2] | [0, −3/4] |
| Rectangle, +α | [[73/150, 6/25], [6/25, 26/75]] | Pz = −1 | [18/25, −73/50] | [27/25, −219/100] |
| Rectangle, −α | [[73/150, −6/25], [−6/25, 26/75]] | Pz = −1 | [−18/25, −73/50] | [−27/25, −219/100] |
| Sharp L | [[11/12, −1/3], [−1/3, 11/12]] | Pz = −1 | [−16/105, −44/105] | [−8/35, −22/35] |
| Rectangle, +α | as above | Cy = +1 | [−27/25, 219/100] | [−54/25, 219/50] |
| +α on [0, 1/2], −α on [1/2, 1] | piecewise | Pz = −1 | [27/50, −73/50] | [27/50, −219/100] |

The sharp L is an outer 2 × 2 square with the upper-right 1 × 1 square
removed, which equals an angle with b = h = 2, t = 1 and r = 0. Its centroid
is [5/6, 5/6] in stored coordinates. In the two-segment case, x = 1/2 gives
`w = [9/40, −73/160]` and `psi = [81/100, −657/400]`.

For a one-segment cantilever with tip force p:

```text
w(L)   = J^-1 p L³ / (3E)
psi(L) = J^-1 p L² / (2E)
```

For the two-segment case, the expected values come from integrating
`m(x) = p (L − x)` over the piecewise constant `(E J)^-1`.

The stress fixture uses the +α rectangle under tip Pz = −1. At x = 0,
m = [0, −1]. The unrotated rectangle corner at the centroid-relative corner
(y, z) = (1, 1/2) rotates to (1/2, 1) and gives `sigma_x = +33/10`. The
opposite corner gives `−33/10`. These are centroid-relative section
coordinates, not coordinates of the stored SpanDraft geometry, whose
bounding box starts at (0, 0).

## Reference oracle

`tests/SpanDraft.Numerics.Tests/SolverReference` contains a test-only
global y/z finite-element oracle (`CoupledBendingReferenceOracle`). It uses
cubic Hermite interpolation per component, with nodal degrees of freedom
[wy, psi_y, wz, psi_z] and `K = ∫ Bᵀ (E J) B dx`. A separate closed form
(`CoupledCantileverClosedForm`) integrates the cantilever directly. Both
work in exact rational arithmetic, and the tests validate the closed form
against the frozen literals before the oracle.

The oracle stays independent of production code. It uses no Core or Solver
types, no product solver, adapter, geometry or installation code, no frozen
planar reference FE and no Math.NET. Its inputs are plain rationals.
Reflection tests guard the type and signature boundaries. Code structure
and review guard the implementation.

Coverage and limits:

- The test oracle supports nodal forces and moments and constant or affine
  distributed loads in both directions. Its independently specified restraints
  include fixed, pinned and roller supports and vertical springs; the fixtures
  impose lateral guides and rigid translation separately. These test inputs
  are not additional product load capabilities.
- Axial U is decoupled and not modeled. Axial restraints, including the
  axial restraint of spring supports, are outside the oracle.
- Nodal w and psi are exact for the supported loads. `FieldAt` adds the exact
  load bubble to the cubic Hermite solution for interior w, psi, m and v.
  `ElementEndMoment` deliberately refuses distributed loads because that
  older query does not include the bubble.
- A release splits only the psi_z degree of freedom. Fixtures declare releases
  before loads and incompatible rotational restraints; lateral continuity is
  preserved. See the [verification evidence](VALIDATION.md#global-bending-evidence).
