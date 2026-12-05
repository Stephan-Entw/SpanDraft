# Mechanical domain model

`SpanDraft.Core` represents one straight beam made of one or more segments. Each
segment has constant material and cross-section properties. Core owns the
mechanical inputs and their validation. [SOLVER.md](SOLVER.md) defines the
formulation and its numerical limits.

## Coordinates and units

The beam axis x runs from left to right, with the origin at the left end.
Positive transverse displacement, point force and distributed load point up.
Positive rotation and applied moment are counterclockwise. Positions are
distances from the beam origin and may include both ends unless a specific
object requires an interior position.

Immutable value types store finite canonical SI values. The base units are m,
N, N·m, Pa, m², m⁴, m³, N/m and kg/m³. Length, area, second moment of area and
section modulus are nonnegative as quantities. Their owning objects require
positive beam lengths, section dimensions and section properties. Zero is the
default quantity value and a valid origin, load or signed pressure. Explicit
factories and named properties perform unit conversion. Invalid object
arguments and unrepresentable section properties raise argument exceptions.

## Materials and loads

A material requires a nonblank name, finite positive Young's modulus E and a
finite positive strength value of type `Re` (yield strength) or `Rp02` (0.2%
proof strength). Only historical readers can construct an unresolved strength
type. Density is optional and strictly positive when supplied. Poisson's ratio
is independently optional and must satisfy −1 < ν < 0.5 when supplied. Missing
values mean unknown. Poisson's ratio does not activate shear deformation.

The category is one of `StructuralSteel`, `StainlessSteel`, `AlloySteel`,
`Aluminium` and `Other`, which is the default. It supplies no mechanical values
or strength type. Material numbers and ordered alternative standards are
trimmed. Blank optional values are omitted. The immutable note contains a
trimmed, nonblank default text and optional nonblank translations with unique,
lowercase language tags in deterministic order. Desktop tries the exact
culture, its parents and then the default text. Notes are plain text and form
part of the material snapshot and revision history. Reports omit notes.

A distributed load varies linearly between its two signed end intensities.
Equal values give a constant load. Zero intensity and a change of sign are
valid. The model carries the intensities and interval. A load with zero
resultant has no defined resultant centroid.

When explicitly enabled, self-weight contributes one constant downward load
per segment, `q_g = −ρ A g₀`, where `g₀ = 9.80665 m/s²`. Every segment then
requires a known density. The self-weight factory requires positive length,
density and area and rejects a nonfinite intensity. Density affects mechanics
only with self-weight enabled. Notes, names, classification, identifiers,
alternative standards, strength type alone and Poisson's ratio are project
content without changing the current analysis inputs.

## Cross-section geometry

The legacy `Section` types supply one centroidal Y axis and equal section
moduli on both sides. Their analytical properties are retained for callers
that use these types. A rectangle's height is transverse and its width is
parallel to the bending axis.

The general geometry kernel represents a connected material region by one
simple outer contour and optional simple holes. Holes lie strictly inside the
outer contour and cannot touch, overlap or contain one another. Contours use
ordered line segments and exact circular arcs with matching endpoints. They
must not self-intersect or have overlapping elements. Either contour
orientation gives the same properties. Holes always subtract material.

An arc is defined by its analytic center and radius, its stored endpoints,
and its direction. Equal endpoints denote a full circle. Otherwise the
stored directions determine a nonzero sweep. The public sweep is binary64
and may round to one turn for a major arc. The convenience constructor derives
a radius from the start point. Construction from canonical data retains the
supplied radius. The two endpoint radii must agree with one another and with
the supplied radius within `64 × 2⁻⁵²` relative.

Stored endpoints establish the ordered contour connectivity. The kernel
resolves one analytic boundary from these binary64 inputs:

- Between lines the stored point is the analytic vertex.
- At a line–arc join or between arcs on the same support circle, the ray from
  the center through the stored vertex determines the point on the circle.
  The line joins its resolved endpoints, so a closing chord is the analytic
  chord even for shallow arcs.
- At a join of distinct support circles the stored point is used if it lies
  exactly on both. Otherwise there must be exactly one circle intersection
  within `64 × 2⁻⁵²` times each circle's radius of that point. This budget
  associates rounded data with a join. It has no role in excluding other
  intersections.

Resolving a boundary leaves all stored coordinates, radii, and segment
identities intact and adds no connectors. Missing or ambiguous joins are
invalid. A rounded rigid transformation may lose an exact tangential join
when its rounded support circles are disjoint or have intersections away
from the declared join. Parametric builders can preserve shared constructions
when that information follows from their original dimensions.

Section coordinates are signed lengths in meters with y horizontal and z
vertical. For the centroid (yₛ, zₛ) and Y = y − yₛ, Z = z − zₛ, the conventions
are:

- A = ∫ dA, yₛ = ∫ y dA / A, zₛ = ∫ z dA / A.
- Iᵧ = ∫ Z² dA, I_z = ∫ Y² dA, Iᵧz = ∫ YZ dA.
- From origin moments, subtract A zₛ², A yₛ² and A yₛ zₛ respectively.

Topology, integration, projection and transformation checks use the same
analytic boundary. The kernel checks intersections analytically, removes
only a proven common join from the intersection results, and uses half-open
ray crossings for containment. A contact with a separate boundary is invalid
even if another point on that boundary lies strictly inside. Complete circles
use exact squared-distance comparisons for contact and clearance. Other
predicates use algebraic incidence and outward enclosures of constructed
points. An unresolved comparison fails validation.

A simple closed chain of arcs on the same circle with the same direction
covers the circle once. The disk moments are analytic. Other co-circular
runs may be joined for integration, including across the stored seam. The
additive moment integrals use a chord and a factored small circular segment;
a large segment uses the disk minus the small complement. Oppositely
oriented identical chords cancel before evaluation. The contour area used
for transformation checks comes from the same analytic contributions as
the section's mechanical properties.

Principal moments satisfy I₁ ≥ I₂. Their axes
e₁ = (cos θ, sin θ) and e₂ = (−sin θ, cos θ) diagonalize
`[[Iᵧ, −Iᵧz], [−Iᵧz, I_z]]`. The angle from +y to +z is in
[−π/2, π/2), so a vertical e₁ points toward −z. A difference at most
`64 × 2⁻⁵² × max(Iᵧ, I_z)` sets θ to zero while preserving the computed
moments and product moment.

For bending about e₁ or e₂ use the signed projections (Y, Z) · e₂ or
(Y, Z) · e₁ respectively. For each projection d, the extreme-fiber distances are
c⁺ = max(d) and c⁻ = −min(d), and W⁺ = I/c⁺ and W⁻ = I/c⁻. The signs label
geometric sides. Rotating an axis by π exchanges the two sides. Area, second
moments, extreme-fiber distances and section moduli must remain finite and
positive. Features lost in the input coordinates cannot be reconstructed.

### Numerical accuracy

Write ε = 2⁻⁵² and δ = 256ε. The error budget applies to the mechanical
properties of the resolved canonical boundary. Positive areas, both tensor
diagonals, both principal moments, each extreme-fiber distance and each
section modulus require a relative pre-output error at most δ, using a
positive lower bound of the quantity as scale. For a centroid component use
δ times the boundary span in that coordinate. For the product moment use
δ times the geometric mean of the lower bounds of the two tensor diagonals.
For a resolved anisotropic principal direction the absolute angle error is
at most δ radians and the sign of the principal direction must select the
correct fiber sides. Within the isotropy threshold the prescribed angle is
zero.

Algebraic constructions retain their defining inputs. Exact signs are decided
on dyadic or rational expressions where available. Outward bounds include
rounding, square roots, series remainders, accumulation and cancellation.
Bounded evaluation normally uses 128 mantissa bits and retries an unresolved
case at 256 bits. Polygons use exact weighted dyadic sums through
centralization. The smaller principal moment uses the scaled determinant.
A reflection of the resolved boundary may prove exact zero coupling at the
directed vertical-axis branch. If the necessary sign or accuracy cannot be
certified, calculation fails with an argument error. These finite precision
stages define an acceptance limit, even for mathematically valid sections.

Validated quantities are scaled to SI before final binary64 rounding. The
certificate for the normalized calculation and the SI rounding contribution
are separate. The rounding contribution in the subnormal range is at most
2⁻¹⁰⁷⁵ in the quantity's SI unit. The entire enclosure of a positive output
must round to positive finite values. An SI product moment may round to zero.
The numerical error budget excludes uncertainty of the input dimensions and
any CAD approximation.

## Cross-section definitions and axis selection

Parametric shapes retain their original dimensions. The general geometry
kernel computes their properties. Shapes use a bounding box with its lower
left corner at (0, 0).

| Shape | Dimensions and orientation |
| --- | --- |
| Rectangle | Outer width and height. |
| Rectangular tube | Outer width, height, wall thickness t and outer radius r. The inner contour is inset by t and its radius is max(0, r − t). |
| Round bar and round tube | Outer diameter d, with center (d/2, d/2). The tube has a concentric hole of diameter d − 2t. |
| I/H section | Height, width, web and flange thicknesses, and root radius. The centered web and equal flanges give double symmetry and four root fillets. |
| Channel | The same five dimensions, with the web on the left and two equal right-facing flanges. |
| T section | The same five dimensions, with the flange on top and a centered web. |
| Angle | Width, height, equal leg thickness and inner root radius. The legs lie at the left and bottom and can have unequal lengths. |

Zero radius denotes a sharp corner. Radii describe exact arcs. Outside edges
of I/H, channel, T and angle sections stay sharp. At a valid limiting radius
a straight portion may disappear. Positive widths, holes and geometric
details must stay representable. Invalid dimensions are rejected.

Rectangles, tubes, round bars, I/H sections, channels and T sections offer
the Y and Z centroidal axes. For Y the positive side is +z, and for Z it
is +y. Angles offer U and V, the larger and smaller principal axes, with sides
from the directed axes above. Their full geometry retains y/z properties.
Y/Z and U/V retain distinct identities even when properties are equal.

A contour definition retains its geometry and derives its section properties
from that geometry. An optional import tolerance records how the canonical
geometry was produced. An optional import deviation δ is a certified bound on
the distance between each stored boundary point and the source boundary,
along a common parameterization, including the resolution of the source
coordinates. Both are carried through transformations, whose rounding stays
far below the source resolution. Neither participates in geometry validation
or integration. The definition offers Y/Z when ρ = |Iᵧz| / √(Iᵧ I_z) ≤
`64 × 2⁻⁵²`, or when a recorded δ can explain the product moment, and U/V
otherwise. The dimensionless ρ is the absolute off-diagonal entry
of the inertia tensor after normalizing both diagonal entries to one. The
threshold bounds the change in this normalized tensor when its coupling is
omitted for axis selection. It uses the geometry kernel's rounding budget.
The integration evaluates ρ in its scaled frame, so the decision survives
underflow of Iᵧz in SI units. A badly conditioned geometry can amplify input
rounding, and the threshold does not bound that error.

Displacing the boundary by at most δ keeps the symmetric difference of the
true and stored regions in the tube of radius δ around the stored boundary.
About the stored centroid c the product moment changes by at most the tube
integral of |y − cᵧ|·|z − c_z|; the centroid shift adds at most the product
of the tube's first absolute moments divided by the smallest possible true
area. Lines contribute 2δ times their length, arcs their annular sector,
convex corners the uncovered normal sector, each weighted by its largest
coordinate distances. The definition offers Y/Z when |Iᵧz| plus `256 × 2⁻⁵²`
√(Iᵧ I_z) does not exceed this bound and the tube area stays below half the
section area. Coupling within the bound cannot be distinguished from zero by
the certified geometry. Ignoring it changes a bending stiffness by at most
ρ relative, the order of the certified uncertainty of the moments
themselves. Every coupling beyond the bound keeps the principal axes.

Contour rotations, reflections about Y or Z, and vertical edge alignment
operate about the coordinate origin. Positive rotation in degrees moves +y
toward +z. Quarter turns use coordinate exchanges and sign changes. Edge
alignment uses the smallest rotation to vertical, with +90° for a horizontal
edge. The alignment computes the cross and dot products with the resolved
analytic edge and divides by its length before rounding the new coordinates.
A reflection reverses arc direction. Transformed boundaries retain their
analytic radii and pass the same geometry validation as newly constructed
boundaries.

For a partial arc, the relative change in the endpoint angle (the omitted
angle for a major arc) must be at most one seventh of the kernel's rounding
budget. The factor of seven covers the leading angular sensitivity of a
shallow circular segment's moments, which scale with the fifth and seventh
powers of its small angle. Area scales with the third power. General
rotations and edge alignment check the mapped boundary, individual contour
areas, net area, centroid, complete inertia tensor, principal moments and
extreme-fiber distances and moduli in the directions obtained by mapping
the original principal directions, including the original convention
directions in the isotropic case. A mapped modulus uses the centroidal
moment projected onto that bending direction and the extreme-fiber
distance normal to it. The budget of `256 × 2⁻⁵²` uses each quantity's
geometric scale. Directed support checks reuse a bound on the boundary
and centroid displacement when it suffices. A transformation fails if the
rounded coordinates lose more geometry than these checks permit.

The transformed section derives its offered Y/Z or U/V axes and their
properties from its own canonical boundary using the ordinary axis selection
and isotropy rules. Directional preservation compares corresponding spatial
directions. The moment gap controls the sensitivity of the principal
directions to a tensor perturbation, so a nearly isotropic tensor can change
axes or offered moduli appreciably after coordinate rounding even when its
principal moments and mapped directional quantities satisfy the check.
The isotropy convention can also select a global direction after rotation,
and Y/Z always denotes the global coordinate axes.

A manual definition supplies positive finite A and positive finite I and W
per explicitly named axis. Each manual axis has W⁺ = W⁻ = W. One axis can be
Y, Z, U or V. Two axes must be the distinct pair Y/Z or U/V. Axis lists are
immutable and use that canonical order. A manual definition has only the
supplied properties. `GetAxis` raises `ArgumentOutOfRangeException` for an
undefined designation and `KeyNotFoundException` for a defined but absent axis.

Each beam segment selects an axis explicitly and resolves its I, W⁺ and W⁻ at
construction. The old single-segment constructor accepting a legacy `Section`
selects Y. An undefined designation raises `ArgumentOutOfRangeException` and
an unavailable axis raises `ArgumentException`, both for `bendingAxis`.
The chosen axis defines bending in the common plane. The sketch's upward
direction does not imply that every section is installed along its geometric
+z direction.

## Segments and position references

`BeamModel.Segments` is an ordered list of intervals with absolute start and
end coordinates, material, section and selected axis. A valid list covers
[0, L] exactly. The first start is zero, each following start equals the
previous end, and the last end equals L. Gaps and overlaps produce
`SegmentsNotContiguous` on the offending start or last end. The single-segment
accessors `Material`, `Section`, `BendingAxis` and `BendingAxisProperties`
raise `InvalidOperationException` on a multi-segment model.

The editor stores a nonempty ordered chain of segments with stable IDs.
Lengths and their partial sums define the boundaries. A support, point load,
hinge and each distributed-load endpoint can store one of three references:

- `FromBeamStart` is a fixed distance from the beam origin.
- `FromSegmentStart` is a fixed distance from a segment's start, from zero
  through its length.
- `AtSegmentEnd` follows the end of the named segment and has no offset.

References are editor data. Core and Solver receive resolved global positions.
A segment edit preserves the reference for every affected position. The edit
fails atomically and identifies the affected objects if any reference would
be missing or invalid after the edit. This includes a reference to a deleted
segment and a distributed load whose endpoints would cease to define a positive
interval. The segment chain always retains at least one segment.

New placements on a single segment use beam-relative distance. On a
multi-segment beam, they use the segment under the point, taking the segment
that starts at an internal boundary and the last segment at the beam end. A
moved segment-relative point keeps its segment while it remains within that
segment, including its endpoints. On a foreign boundary it stays on the
approach side. A beam-relative point stays beam-relative. Binding to a segment
end requires an explicit action at that exact end. Moving a bound point
converts it to a fixed offset. A point that does not move retains its reference.

## Supports, hinges and validation

Supports are fixed, pinned, roller or spring. `Support.CreateSpring` accepts a
translational stiffness in N/m, a rotational stiffness in N·m/rad or both.
Supplied values must be finite and positive. Rigid transverse translation
requires a rotational spring with no translational spring. Solver restraint
directions and spring laws are in [SOLVER.md](SOLVER.md).

A `MomentRelease` is an internal hinge. Its position must be strictly inside
the beam. A second hinge at the same position or a hinge on a fixed support,
rotational spring or point moment is invalid, even when the applied moment
is zero. A hinge may coincide with a pin, roller, pure translational spring,
segment boundary, point force or distributed load.

`BeamModel` can represent an incomplete model made of intrinsically valid
objects. `BeamModelValidator.Validate` reports all detected errors with a
structured code, message and property path with zero-based indices. It checks
missing supports, bounds, segment coverage, duplicate supports with the same
type and position, spring/support coincidences and the hinge rules above.
Positions are compared exactly, including adjacent representable values.
Different rigid support types at the same position, overlapping loads and
overhangs are valid. The solver decides stability.
