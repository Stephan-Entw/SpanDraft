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

An arc is defined by its center, analytic radius, endpoints and direction.
Equal endpoints denote a full circle. Otherwise the sweep is derived from the
endpoints and direction and must be representable and nonzero. The convenience
constructor derives the radius from the start point. Construction from the
canonical geometry retains the supplied radius. The two endpoint radii must
agree with one another and with the analytic radius within `64 × 2⁻⁵²`
relative. Endpoints stay fixed, and reversal preserves the radius and sweep
magnitude. Compensated cross and dot products of scaled radial vectors
determine the signed principal angle between the endpoints. This angle
retains a major arc's omitted angle even if the public sweep rounds to one
turn. Full circles are identified by their geometry, including the closure
of a complete chain, independently of that rounding.

Section coordinates are signed lengths in meters with y horizontal and z
vertical. For the centroid (yₛ, zₛ) and Y = y − yₛ, Z = z − zₛ, the conventions
are:

- A = ∫ dA, yₛ = ∫ y dA / A, zₛ = ∫ z dA / A.
- Iᵧ = ∫ Z² dA, I_z = ∫ Y² dA, Iᵧz = ∫ YZ dA.
- From origin moments, subtract A zₛ², A yₛ² and A yₛ zₛ respectively.

The kernel integrates contours analytically and includes interior arc extrema
in extreme-fiber distances. A validated simple closed chain of arcs with
exactly the same center, radius and direction covers that circle once. It uses
the disk integrals πr² and πr⁴/4, translated by the parallel-axis theorem,
and the exact circle support distances. The integration keeps the low bits
of the disk moments through hole subtraction, including for thin annuli.
For other contours, consecutive arcs on the same circle and with the same
direction are integrated as one arc when their combined sweep and endpoints
are representable. This prevents arbitrary subdivisions from changing the
rounding in a thin wall. The stored segments and the topology checks retain
the original boundaries.

Topology uses the same canonical circle as integration and projection.
Full circles use squared distance predicates in a power-of-two frame.
Two circular holes require center separation greater than the sum of their
radii. A circular hole in a circular outer boundary requires a larger outer
radius and center separation strictly below the difference of the radii.
The predicates retain the low bits of the sum or difference. An unresolved
comparison fails validation. For a circle against a line or partial arc,
the checks use closest approach or the arc's covered distance extrema and
account for any displacement of a stored arc endpoint from its support
circle.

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
positive. Intersection rounding rules apply only to numerical comparisons.
Features lost in the input coordinates cannot be reconstructed.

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
from that geometry. It offers Y/Z when ρ = |Iᵧz| / √(Iᵧ I_z) ≤ `64 × 2⁻⁵²`,
and U/V otherwise. The dimensionless ρ is the absolute off-diagonal entry
of the inertia tensor after normalizing both diagonal entries to one. The
threshold bounds the change in this normalized tensor when its coupling is
omitted for axis selection. It uses the geometry kernel's rounding budget.
The integration evaluates ρ in its scaled frame, so the decision survives
underflow of Iᵧz in SI units. A badly conditioned geometry can amplify input
rounding, and the threshold does not bound that error.

Contour rotations, reflections about Y or Z, and vertical edge alignment
operate about the coordinate origin. Positive rotation in degrees moves +y
toward +z. Quarter turns use coordinate exchanges and sign changes. Edge
alignment uses the smallest rotation to vertical, with +90° for a horizontal
edge. The alignment computes the cross and dot products with the original
edge vector and divides by its length before rounding the new coordinates.
A reflection reverses arc direction. Transformed boundaries retain their
analytic radii and pass the same geometry validation as newly constructed
boundaries.

For a partial arc, the relative change in the endpoint angle (the omitted
angle for a major arc) must be at most one seventh of the kernel's rounding
budget. The factor of seven covers the leading angular sensitivity of a
shallow circular segment's moments, which scale with the fifth and seventh
powers of its small angle. Area scales with the third power. General
rotations and edge alignment also check the enclosed area of every boundary,
the net area and both principal moments with a relative budget of
`256 × 2⁻⁵²` for the chained calculations. A transformation fails if the
rounded coordinates lose more geometry than these checks permit.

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
