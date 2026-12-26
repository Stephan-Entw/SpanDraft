# Mechanical domain model

`SpanDraft.Core` represents one straight beam made of one or more segments. Each
segment has constant material and cross-section properties. Core owns the
mechanical inputs and their validation. [SOLVER.md](SOLVER.md) defines the
formulation and its numerical limits.

## Coordinates and units

The beam axis x runs from left to right, with the origin at the left end.
The right-handed global system has +z upward and +y into the vertical sketch.
External point forces and distributed loads act along z; positive values point
up. Positive vertical slope and applied generalized moment are counterclockwise
in that sketch. Slopes are derivatives of transverse displacement, not rotation
vector components. See [mechanics and signs](COUPLED_BENDING.md#axes-and-state). Positions are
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

Two boundary elements are in contact when they are closer than
`64 × 2⁻⁵²` times the largest of the contour size, the distance of its
coordinates from the coordinate origin and its radii. This is the rounding
budget of the stored coordinates, not a physical tolerance: a rotated or
translated drawing can round an exact contact to a tiny gap. A wider gap is
a gap, and nothing is snapped or repaired. An element shorter than this
distance, such as a residual edge between two tangent arcs, belongs to the
joint of its neighbors. It still counts in the properties. Contours made
only of axis-parallel lines are compared exactly in their stored
coordinates, without a translation or a contact distance.

Neighbors meet in their joint and must not cross again. Rounded coordinates
make about half of all tangent joints cross a second time, close behind the
joint. Such a crossing is ignored if both elements stay closer together up
to there than the contact distance of the contour points alone. A deeper one
is a self-intersection, however close to the joint it is. Radii and centers do
not count here, because the rounding of a distant center only turns the arc
about the joint.

An arc is defined by its center, endpoints and direction. Equal endpoints
denote a full circle. Otherwise the sweep must be representable and nonzero.
The endpoint radii may differ by at most `64 × 2⁻⁵²` times the larger of the
radius and the largest coordinate of the arc, because the rounding of a small
fillet follows its coordinates. The difference may never exceed `2⁻³⁰` of the
radius: coarser coordinates do not define the circle. Consecutive arcs with
the same stored center and direction form a chain. The chain is one circle for
the section properties if all its points together satisfy this condition for
two endpoints. Its radius is then the quadratic mean of the arc radii, and a
closed chain is the circle around its center. So the number and position of
the points that divide a circle do not change its properties. If the radii
drift further apart along the chain, every arc keeps its own circle. Judging
the chain as a whole makes the result independent of the first stored element
and of the direction.

The start radius defines a single arc, endpoints stay fixed, and reversal
preserves the radius and sweep magnitude. Extreme fibers and stresses always
use the circle of the single arc. It differs from the mean radius of a chain
by less than the budget above. The original start point is kept through
reversals: its exact distance from the center is the radius of the represented
circle where an exact boundary is needed
([represented geometry and stress](NUMERICS.md#represented-geometry-and-support)).
The computed properties likewise keep the centroid relative to the
integration origin, since the absolute centroid in meters can round away the
lever arms of a far translated contour.

Section coordinates are signed lengths in meters with y horizontal and z
vertical. For the centroid (yₛ, zₛ) and Y = y − yₛ, Z = z − zₛ, the conventions
are:

- A = ∫ dA, yₛ = ∫ y dA / A, zₛ = ∫ z dA / A.
- Iᵧ = ∫ Z² dA, I_z = ∫ Y² dA, Iᵧz = ∫ YZ dA.
- From origin moments, subtract A zₛ², A yₛ² and A yₛ zₛ respectively.

The kernel integrates contours analytically and includes interior arc extrema
in extreme-fiber distances. Principal moments satisfy I₁ ≥ I₂. Their axes
e₁ = (cos θ, sin θ) and e₂ = (−sin θ, cos θ) diagonalize
`[[Iᵧ, −Iᵧz], [−Iᵧz, I_z]]`. The angle from +y to +z is in
[−π/2, π/2), so a vertical e₁ points toward −z. A difference at most
`64 × 2⁻⁵² × max(Iᵧ, I_z)` sets θ to zero while preserving the computed
moments and product moment. With |Iᵧz| ≤ `64 × 2⁻⁵² × √(Iᵧ I_z)` the axes lie
exactly along y and z, so roundoff cannot exchange their sides.

For bending about e₁ or e₂ use the signed projections (Y, Z) · e₂ or
(Y, Z) · e₁ respectively. For each projection d, the extreme-fiber distances are
c⁺ = max(d) and c⁻ = −min(d), and W⁺ = I/c⁺ and W⁻ = I/c⁻. The signs label
geometric sides. Rotating an axis by π exchanges the two sides. Area, second
moments, extreme-fiber distances and section moduli must remain finite and
positive. Intersection rounding rules apply only to numerical comparisons.
Features lost in the input coordinates cannot be reconstructed.

## Cross-section definitions and axis selection

Historical project axes are converted at the
[project boundary](PROJECT_FORMAT.md#bending-representation). The legacy
planar model remains available for independent solver comparisons.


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

`ContourSectionDefinition` offers a section given directly by its contours.
It has Y and Z when its [idealized](#idealization-of-contour-sections) tensor
is decoupled in the drawn position, which is the installation 0°, and U and V
otherwise. The second moments of Y and Z are those of that tensor, and the
section moduli combine them with the extreme fibers of the actual contour. The
stored geometry is its only input. It accepts no import deviation or drawing
tolerance, so no such value has a mechanical effect.

A manual definition supplies positive finite A and positive finite I and W
per explicitly named axis. Each manual axis has W⁺ = W⁻ = W. One axis can be
Y, Z, U or V. Two axes must be the distinct pair Y/Z or U/V. Axis lists are
immutable and use that canonical order. A manual definition has only the
supplied properties. `GetAxis` raises `ArgumentOutOfRangeException` for an
undefined designation and `KeyNotFoundException` for a defined but absent axis.

Parametric and contour sections implement `IGeometricSectionDefinition`, which
exposes their complete geometry and geometric properties. Manual and legacy
sections do not.

### Rotational symmetry

`RotationalSymmetry` states which turns about the centroid leave the shape of a
section as it is: of the multiples of 45 degrees every one, every second, every
fourth or none, and for concentric circles any angle at all. It is found from the
boundary, for every geometric section alike. A turn counts if every point of the
turned boundary lies within the resolution of the original one. The form of the
section, the division of its boundary into elements, their order and the position
of the drawing do not matter. If this cannot be shown, the shape counts as changed.

The dimensions of a parametric section are exact, so its resolution is rounding
alone: a rectangle of 50 × 50.00001 mm is no square. The coordinates of a contour
are data, and two shapes count as equal up to 10⁻⁴ of the size, which is 0.01 mm at
100 mm.

The symmetry describes how a section looks. It decides which orientations are
worth offering and whether a report needs a sketch of the installed section. No
mechanical decision reads it, and a stored installation never changes because of it.
Equal second moments do not imply it, and rounded coordinates can couple the bending
of a symmetric shape slightly.

### Idealization of contour sections

The coordinates of a contour are data with a limited resolution. Residue in
them gives a nominally symmetric section a tiny product moment and, if it is
nearly isotropic, an arbitrary principal axis angle. A contour section is
therefore idealized by two rules with one limit, ε = 10⁻⁸:

1. With (I₁ − I₂) / (I₁ + I₂) ≤ ε the section is isotropic. Both moments are
   the mean (I₁ + I₂) / 2, and every installation is decoupled.
2. Otherwise, with |Iᵧz| ≤ ε I₂ in the installed position, its principal axes
   are taken along y and z. I₁ and I₂ stay unchanged. Wherever this holds, I₂
   and min(Iᵧ, I_z) differ by no more than a relative ε, so either can state
   the rule.

Otherwise the section keeps its full coupling. The rules know no shape, source
or import tolerance and have no setting. A parametric section is not
idealized: its dimensions are exact, so its smallest angle is meant.

The first rule depends on the principal moments alone. The second one reads
the total angle of the drawn principal axes and the installation. So the same
position has the same mechanics however drawing and installation share the
angle, and a neglected residue does not return as a coupling when the section
is turned back. The rules fit together: a section that satisfies the second
one in every position satisfies the first.

Only the tensor is idealized. `GeometryProperties`, centroid, area, contour
and extreme fibers stay those of the drawing, and stresses use the actual
fibers in the installed position. The resultant axial force of the stresses
remains zero.

ε is an assumption of the model. It does not follow from the
[accuracy of the results](ENGINEERING.md), which holds for the
idealized model. Its effect is bounded separately. The tensor changes by at
most √2 ε I₂ in the spectral norm. For given moments the curvature vector and
the moment equilibrium of the stresses therefore change by at most √2 ε
relative to their magnitude. For statically indeterminate beams the same bound
holds for the displacement in the energy norm. Relating the limit to the
smaller moment makes the bound independent of the ratio I₁/I₂. There is no such
proof for the stress at a fiber far from the axis of bending; in the
investigated shapes it changed by at most 1.6 ε.

At the limits the model changes by the amounts above, but the classification
is discrete: just beyond them a section is coupled and does not fit next to a
manual one. Drawings with about six decimals or fewer can exceed the limit in
an oblique position or with odd dimensions and then stay coupled.

## Segment bending

Each beam segment has exactly one bending definition:

- `PlanarAxis` selects an axis explicitly and resolves its I, W⁺ and W⁻ at
  construction. It is valid for every section definition. The chosen axis
  defines bending in the common plane. The sketch's upward direction does not
  imply that every section is installed along its geometric +z direction.
- `InstalledGeometry` installs a geometric section about global x with a
  `SectionInstallation`. Its exact representation is a quarter-turn count and a dyadic
  offset; the display angle is in (−π, π] without negative zero. The segment resolves the installed centroidal
  tensor once. The stored geometry is never rotated. See the
  [coupled bending contract](COUPLED_BENDING.md#installation-rotation).

Constructors that take an axis create `PlanarAxis`. The old single-segment
constructor accepting a legacy `Section` selects Y. An undefined designation
raises `ArgumentOutOfRangeException`. An unavailable axis raises
`ArgumentException` for `bendingAxis`, or for `bending` with the general
constructor. So does `InstalledGeometry` with a non-geometric section.

Installed geometry exposes no planar axis. Its `BendingAxis` and
`BendingAxisProperties` raise `InvalidOperationException`. A planar segment
has no installed tensor.

The installed tensor is defined as follows:

- A contour section uses its principal moments and total principal axis angle
  within the [idealization](#idealization-of-contour-sections).
- A parametric section that exposes Y and Z as its canonical axes has
  classified its product moment as zero for the domain model. The tensor
  uses the I of these axes with zero coupling.
- Other geometric sections use their principal moments I₁ ≥ I₂ and the
  principal axis angle φ, installed at β = a + φ.
- The tensor is stored as I₁, I₂ and a direction of principal axis 1, is
  positive definite by construction and canonicalizes coupling within
  `64 × 2⁻⁵² × √(Iy Iz)` exactly, for every section. Its rounded component
  projection may be indefinite and is never inverted. See the
  [numerical contract](COUPLED_BENDING.md#numerical-contract).

A beam states its contract in `Mechanics`. `LegacyPlanar` takes planar axes
only. `GlobalBending` takes installed geometric sections and, as planar axes,
manual sections that are idealized as decoupled; next to a manual section
every geometric section must be decoupled. `BendingCompatibility` is the one
rule for models, documents and dialogs. `BendingMode` names the result representation: installed
geometry for every `GlobalBending` beam. The constructors without an explicit
contract accept homogeneous chains only. The solver solves both contracts
([installed geometry](SOLVER.md#installed-geometry)); the application
analyzes `GlobalBending` beams only on explicit request
([ANALYSIS.md](ANALYSIS.md)); Desktop supplies that request, with no user mode picker.

| Beam contract and section mix | Valid | Numerical route |
| --- | --- | --- |
| LegacyPlanar, planar axes only | Yes | Historical scalar reference |
| GlobalBending, geometric, all decoupled | Yes | Vertical scalar fast path |
| GlobalBending, geometric, at least one coupled | Yes | Global coupled path |
| GlobalBending, manual only or mixed with decoupled geometry | Yes | Manual-compatible vertical scalar fast path |
| GlobalBending, manual plus coupled geometry | No | Rejected before solving |

A manual section assumes its selected tabulated axis is principal and mapped to
vertical bending, with its positive side along +z. Lateral stiffness is assumed
finite and positive, but no lateral inertia, compliance or contour is invented.
The unused tabulated axis does not establish a full tensor. A free geometric
rotation of manual data is not supported. The compatibility decision uses the
structural `InstalledSectionTensor.IsDecoupled` state, never a rounded projected
Iyz or load-dependent behavior. It is independent of segment order, loads,
restraints and numerical range. A partial setup checks confirmed descriptions;
an empty partial chain is unconstrained, not a valid complete beam. Explicit
mechanics is required for mixed chains and regular manual-only construction.

## Segments and position references

`BeamModel.Segments` is an ordered list of intervals with absolute start and
end coordinates, material, section and bending definition. A valid list covers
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
