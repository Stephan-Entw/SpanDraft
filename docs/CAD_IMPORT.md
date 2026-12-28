# CAD cross-section import

Start with `CadReaders.CreateDefault().Read` and create an import session from the
immutable `RawCadDocument`. `CadSectionMeasurement.ImportAutomatic` is the UI-free
product entry point for a usable section. The neutral importer prepares and converts
the selected material boundary. The engineering bridge validates and measures the
result with the existing Core geometry operations and
[simplifies divided contours](#simplifying-divided-contours).
`CadSectionMeasurement.Import` converts with explicit decisions only, without
preparation or simplification; the independent validation uses it. ASCII DXF, binary DXF and DWG
share the same path after the reader. `CadSourceTopology.Analyze` supplies
connectivity for drawing preview. Preview findings describe the displayed scope
and may differ from the findings for the selected material boundary.

## Read and resource contract

Call `CadReaders.CreateDefault().Read(stream, format, token)` with a readable,
seekable stream at position zero and an explicit DXF or DWG format. The call
takes ownership of the stream, including on failure or cancellation. It reads
the source sequentially into a bounded snapshot and closes it before decoding.
The DXF inspector and the single ACadSharp document read share that snapshot.
Input is dispatched by the requested format and checked against the DXF
drawing structure and signatures. The result carries ASCII DXF, binary DXF
or DWG encoding. The source stream, snapshot, reader, and mutable CAD objects
have no lifetime beyond the call.

| Result | Contract |
| --- | --- |
| `Complete` | Materialization completed within the documented extraction scope. A valid empty drawing can be complete. |
| `Partial` | The document structure is usable and diagnostics identify known or possible losses. |
| `Failed` | There is no reliable usable raw document, for example after a fatal format, I/O, or budget error. |
| `Cancelled` | The call observed cancellation at a supported checkpoint. |

The staging limits are one active reader per process, 64 MiB per source,
one million charged items, and 128 MiB of accounted variable data. Item and
data accounting includes the inspection index and the copied raw contents,
including vertices, knots, weights, strings, HATCH paths and edges. These
are technical guards. They do not measure peak process memory. The diagnostic
log retains up to 1,024 entries, with a document-level omission summary if
the entry or text budget is exhausted. An unexpected implementation exception
propagates even if a reader recovery path originally reported it as a notice.

Cancellation is checked while waiting for the reader, during copying and DXF
inspection, between extraction steps, and after ACadSharp returns. The pinned
readers are synchronous. A running parser operation has no reliable
interruption mechanism. DWG decompresses sections internally before the
materialization limits apply. The measured runtime and peak memory are listed
under the version qualification. Peak memory is a multiple of the source size,
so the 64 MiB source limit does not bound it. The import page reads in the
background, stays operable and ignores the result of a cancelled read, whose
parser operation still runs to its end. Large malformed files have no separate
qualification.

## Raw geometry and field provenance

Raw points and vectors are separate binary64 value types. Lengths are in drawing
units. A field in the owner's coordinate frame is in drawing WCS for a drawing
space and in the local definition frame inside a block. Normals are vectors in
that frame, including when they define an entity's OCS. The adapter preserves
ordered values before applying OCS conversion, scale, plane selection,
clipping, expansion, or approximation.

| Type | Coordinates and representation |
| --- | --- |
| LINE | Endpoints in the owner frame. Normal and thickness are independent. |
| ARC and CIRCLE | Centre in OCS. ARC retains the original start and end angles in radians without wrapping. The types distinguish a full circle from an arc. |
| LWPOLYLINE and 2D POLYLINE | OCS vertex coordinates and header elevation are separate. The 2D LWPOLYLINE XY has a zero Z component in the storage type. Legacy stored vertex Z is retained separately from the elevation semantics. Bulges are signed and belong to the segment starting at the vertex. |
| 3D POLYLINE and meshes | Vertex coordinates in the owner frame. Original variant, flags, available mesh dimensions and face indices are retained. Meshes have no ordinary polyline contour contract. |
| ELLIPSE | Centre and semimajor vector in the owner frame, axis ratio scalar, and unwrapped parameter range. |
| SPLINE | Control and fit points and tangent vectors in the owner frame. Degree, flags, parameters, tolerances, weights, and knots retain their distinct meanings. |
| INSERT and ATTRIB | Insertion and attribute anchor points in OCS. Array spacing is in local drawing units. Raw scale and rotation are separate from base point and normal. Clip boundary coordinates belong to the clip frame. The two 4-by-3 matrix arrays retain their wire order. |
| DIMENSION | Definition and most subtype reference points in the owner frame. Text midpoint, clone insertion point, and the two-line angular arc point are in OCS. The extension-angle unit follows the source reader representation. Fields with unverified representation, including arc-length leader point frames and arc-length bounds, are marked accordingly. |
| HATCH | Path XY in OCS with entity elevation and orientation retained separately. Arc direction is explicit. The library's packed polyline bulge and spline weight values become scalars, not Z coordinates. The paths are selection evidence and reference their original graphics when known. |
| Other graphics | Type, entity properties and available native anchors. An anchor does not establish a footprint. |

`RawField<T>` distinguishes missing, explicitly stored, proven format
default, reader value of unproven provenance, and unavailable data. Use its
presence before consuming a value. A zero or an empty array can be genuine
data. Reader-provided handles and source handles also have separate provenance.
The DWG builder can assign replacement handles. DXF source evidence can
identify duplicate handles without assigning those handles as keys.

DXF source inspection is limited to format framing, source record inventory,
ownership and sequence evidence, and fields that the pinned reader drops,
conflates, or assigns incorrectly. It retains standard handle references and
the dictionary slots used to resolve INSERT clipping and prove the narrow
presentation classifications below. ASCII pairs, legacy escaped byte codes,
and modern 16-bit binary codes use separate lexical handling. Scoped fields
include header units, DXF spline field presence, the common DIMENSION
measurement, the two SPATIAL_FILTER matrices, the [ARC geometry](#dxf-arc-geometry),
the [subclass markers](#dxf-subclass-markers), the
[pre-R13 INSERT groups and elevation](#pre-r13-dxf-insert-and-elevation), and
the pre-R13 linear DIMENSION groups that the reader drops.
The inspector correlates
records only with evidence from their type, owner, sequence, and unique
handles. Unresolved order or ownership is reported. Source-only graphics are
retained as placeholders rather than silently removed.

### DXF ARC geometry

The geometry of a DXF ARC that is tied to its source record comes from that
record alone, in every DXF version and in the ASCII and binary forms. The
centre is groups 10, 20 and 30, the radius group 40, the start and end angle
groups 50 and 51 converted from degrees to radians, the thickness group 39 and
the normal groups 210, 220 and 230. The raw location is that centre. An absent
group 30 or 39 is 0, and an entirely absent normal is (0, 0, 1). `RawArc` holds
plain values, so it does not distinguish these format defaults from stored
values.

A repeated, unreadable or non-finite group, a nonpositive radius, a missing
group 10, 20, 40, 50 or 51 and a partial normal leave the entity incomplete
without geometry. An `InvalidField` diagnostic names the group. The values of
the reader are not compared with the source. Record binding is unchanged: an
ARC without a unique source record stays incomplete with the unverified values
of the reader. DWG arcs come from the reader. From R13 on, the record also needs
its [subclass markers](#dxf-subclass-markers).

### DXF subclass markers

From R13 on, the reader assigns the groups of a record by its subclass markers.
A drawing whose `$ACADVER` is `AC1012` or later, or declared more than once,
needs these markers:

| Record | Type marker |
| --- | --- |
| LINE | `AcDbLine` |
| CIRCLE | `AcDbCircle` |
| ARC | `AcDbCircle`, then `AcDbArc` |
| ELLIPSE | `AcDbEllipse` |
| LWPOLYLINE | `AcDbPolyline` |
| INSERT | `AcDbBlockReference` or `AcDbMInsertBlock` |
| POLYLINE | `AcDb2dPolyline`, `AcDb3dPolyline`, `AcDbPolygonMesh` or `AcDbPolyFaceMesh` |
| VERTEX | `AcDb2dVertex`, `AcDb3dPolylineVertex`, `AcDbPolygonMeshVertex`, `AcDbPolyFaceMeshVertex` or `AcDbFaceRecord` |
| BLOCK | `AcDbBlockBegin` |

Each type marker occurs once and precedes the geometry groups it covers.
`AcDbEntity`, and `AcDbVertex` of a VERTEX, may precede it once; the reader does
not need them. A missing, repeated, foreign or late marker leaves the entity
incomplete without geometry, with an `InvalidField` diagnostic for
`DXF subclass markers`. A violating VERTEX does the same to its POLYLINE. A
violating BLOCK record leaves the block base point unavailable, so placement
refuses its references. No value is reconstructed or compared with the reader.

Pre-R13 drawings need no markers, and a [pre-R13 INSERT](#pre-r13-dxf-insert-and-elevation)
must not have any. A drawing without `$ACADVER` is treated like them, because
the reader reads it that way.

### Pre-R13 DXF INSERT and elevation

The placement of a pre-R13 DXF INSERT that is tied to its source record comes
from that record, in any group order. The block reference follows the common
reference rules.

| Value | Groups | Value of an absent group |
| --- | --- | --- |
| Insertion point | 10, 20, 30 | 10 and 20 are required; 30 is 0 |
| Scale | 41, 42, 43 | 1 each |
| Rotation in degrees | 50 | 0 |
| Column and row count | 70, 71 | 1 each |
| Column and row spacing | 44, 45 | 0 each |
| Normal | 210, 220, 230 | (0, 0, 1) if all three are absent |

A missing required group, a partial normal, a repeated, unreadable or
non-finite group, a zero scale and a count outside 1 to 32767 leave the entity
incomplete without geometry. An `InvalidField` diagnostic names the group. The
values of the reader are not compared with the source.

That format defines no subclass markers. A pre-R13 INSERT with any group 100 is
malformed: it is incomplete without geometry, with an `InvalidField` diagnostic
for `DXF subclass markers`, and nothing is reconstructed. This includes a
drawing with such markers but without `$ACADVER`.

Group 38 is the entity elevation of drawings before R11. The reader applies it
to LWPOLYLINE only. In a drawing before `AC1009`, or without `$ACADVER`, a
single nonzero value of a LINE, CIRCLE, ARC or INSERT that stores no group 30 or
31 becomes the Z coordinate of both LINE end points, the centre or the insertion
point, in the frame of those points. Every other record of a pre-R13 drawing
with a nonzero or repeated group 38 is incomplete without geometry, with an
`InvalidField` diagnostic for `DXF group 38`. This includes all `AC1009` records,
a stored Z coordinate next to the elevation, and a POLYLINE whose header or
vertex carries the group. A BLOCK record with such a group has no usable base
point. LWPOLYLINE keeps the elevation of the reader.

### Other source checks

The DXF inspector checks each LWPOLYLINE vertex's X and Y groups and the
declared count against the source sequence and decoded vertices. Historical
coordinate vertices need X and Y, plus Z for 3D and mesh coordinates. A 2D
vertex can omit its unused Z. Polyface face records use indices in place
of coordinates. SPLINE control and fit points need all three components.
Declared knot, control-point and fit-point counts must agree with both
inventories. An omitted fit-point count means zero fits. An entirely omitted
weight series means unit weights for the existing control points. A supplied
series must contain one weight per control point. Ambiguous point groups,
missing mandatory coordinates and count mismatches yield incomplete graphics
with scoped diagnostics. Adjacent decoded graphics remain available.

The R12 reader can split handled and handleless vertices. A mixed sequence is
used only when its anchored vertices can be reconciled with the complete
handleless subsequence. Some old variants expose only part of their mesh
data. Known producer-specific clipping inversion markers are retained when
exposed. Unknown effective clipping remains a reference issue.
Both DXF encodings verify the stored INSERT extension dictionary, its
`ACAD_FILTER` dictionary, and the declared `SPATIAL` target against the unique
handles, ownership, types and decoded spatial filter. A missing, malformed,
ambiguous or wrong-type target yields an unavailable clip.
`RawInsert.ClipDependencies` preserves the known handles, roles and resolution
states. In DWG, read-stage progress retains the INSERT's extension-dictionary
declaration, including a target the document builder could not resolve. A
decoded `ACAD_FILTER` entry must resolve to a spatial filter. The reader can
rename built dictionary entries, so a present DWG extension dictionary with
unproved stored keys cannot establish the absence of clipping. A named proxy
in the root dictionary tree carries an unresolved dependency finding.

### Presentation evidence

The DXF inspector can classify the pinned notice families for detail view
styles, section view styles, table cell style maps and unnamed text styles.
Every potential source subject in the reported family must have a unique
handle, the corresponding standard owner path and only the permitted standard
handle uses. The original notices are retained with optional-information
impact. Missing or conflicting source evidence preserves the original
completeness impact. DWG notices lack equivalent coverage of opaque reference
payloads, so this classification is limited to DXF.
XRef, overlay and external-dependency flags identify external definitions.
A path on an unflagged block is provenance. A resolved local definition
with contents remains local, while a path without established local contents
leaves the target ambiguous. External links retain their source information
without opening files or network resources.

The DWG reader provides `$INSUNITS` from R2000 onwards. The stored DWG
DIMENSION measurement is consumed internally and discarded by ACadSharp. The
raw adapter records that limitation and leaves the later explicit scale and
reference-measurement paths available.

The DWG reader replaces an ELLIPSE ratio of 0 or less by 1e-12 and a ratio
above 1 by 1, and it retains a zero INSERT scale factor, all without a notice.
An ELLIPSE with a ratio of exactly 1e-12 or exactly 1 is therefore incomplete,
with a `FieldUnavailable` diagnostic. An INSERT with a zero scale factor is
incomplete with an `InvalidField` diagnostic. Both diagnostics have the impact
`GeometryUnavailable`. The raw geometry is retained for diagnosis only and
must not be used as verified contour geometry. This also affects valid
ellipses: a stored 1 cannot be told from a replaced ratio above 1, nor a stored
1e-12 from a replaced ratio of 0 or less. The comparisons are exact, without a
tolerance. The DXF source states the stored values and keeps its own checks.

Fit-only SPLINE reconstruction can use
the retained source fit points, degree, available flags, parameterization,
tolerances, tangents and coordinate context. Missing evidence remains missing.
Reconstruction accuracy against the source CAD curve is a separate validation
contract.

## Identity, roles and diagnostics

An entity whose geometry has a `GeometryUnavailable` finding is never
`Extracted`. `RawSupport` carries this itself and does not depend on the
bounded diagnostic log.

Raw entity and block IDs are document-local and assigned before any later
selection. Ownership and the roles of drawing graphics, INSERT attributes,
attribute definitions and dimension pictures determine where an item is
eligible for later processing. A definition is stored once. References can be
resolved, missing, ambiguous, external, unsupported or cyclic. Block graph
analysis does not create geometric instances.

An instance ID combines a raw entity ID with its ordered path of INSERT IDs
and zero-based array row and column coordinates. An optional source segment
index addresses a polyline segment by its start vertex. Endpoint IDs extend
that instance/segment ID with directed start or end. Full analytic curves have
no artificial seam endpoint. Path equality is structural. IDs remain stable
across selection, clipping, and approximation.

Diagnostics carry stable codes, severity, step, impact, and the narrowest
known document, block, entity or field scope, with origin and coordinates
when available. `OptionalInformation` covers losses such as a stored
dimension measurement. `GeometryUnavailable` and
`ContourCompletenessUncertain` cover different cases, including retained
uninterpretable geometry versus graphics the reader may have omitted.
`ReferenceUnresolved` associates missing, cyclic, ambiguous or otherwise
unsafe paths with the affected reference. Reader free text is retained for
investigation. Later stages decide relevance from the scope and impact of the
diagnostic together with the user selection, regardless of `Partial` alone.

## Placement and planar analytic geometry

`CadPlacement.Place(document, token)` is a deterministic function of the raw
document. It expands block instances, composes their affine placements and
returns analytic curves in the coordinates of their drawing space. Raw data and
raw diagnostics stay unchanged. Placement does not approximate, repair
endpoints, build topology, convert units or select.

| Status | Contract |
| --- | --- |
| `Complete` | No placement diagnostic. Entities can still be `Deferred`. |
| `Partial` | The result is usable and its diagnostics name missing or limited geometry. |
| `Failed` | The data budget or the depth limit was exceeded. There are no entities or curves. |
| `Cancelled` | Cancellation was observed. There are no entities or curves. |

The limits are 256 MiB of estimated retained data, 64 nested block instances
and angles of at most 2^20 radians. The size of an INSERT array is checked
before it is expanded.

### Instances

Model space and then the paper space blocks are traversed in block order. Every
instantiated entity is retained with its `ImportEntityId`, drawing space and
placement. Only `Extracted` entities with the `Drawing` role yield curves or
expand. Graphics without an established owner are only reported. An INSERT
expands for a resolved local definition with a usable base point, a rotation in
radians, finite nonzero scales, a usable normal, positive array counts and a
finite spacing wherever it is used. Cyclic references are refused.

An array cell is the parent placement applied to
`OCS(N) * (P + Rz(a) * (column * dx, row * dy, 0) + Rz(a) * S * (p - base))`.
The full affine map including shear is kept. A placement that is not finite and
provably non-singular is refused. Every declared row and column stays a separate
instance, even where zero spacing makes instances coincide. This preserves the
source; ezdxf yields only distinct positions.

Clips are not applied. A clipped INSERT instance has one `UnresolvedClip`
diagnostic, and its descendants carry the clip with the placements needed to
apply it. Their curves are in `Curves`, so a consumer must evaluate
`PlacedEntity.Clips`.

### Curves

Object coordinates follow the DXF Arbitrary Axis Algorithm with its strict
1/64 threshold. The axis choice is proved with exact arithmetic on the
unnormalized components and their error bounds. A conic is
`P(t) = Center + U cos t + V sin t` from a start
parameter over a signed sweep in source order. `U` and `V` need not be
orthogonal or equally long. `CircleRadius` is set only where the placed basis is
circular within the placement roundoff.

| Source | Result |
| --- | --- |
| LINE, 3D POLYLINE | Lines. A polyline segment ID uses the index of its start vertex. |
| ARC | Counter-clockwise from the stored start angle, reduced with the binary64 period. An exact nonzero multiple of the period is a full turn. Equal angles, or a sweep within 8 ULP of zero or a full turn without being exact, are refused. ELLIPSE parameters follow the same rule. |
| CIRCLE | Closed, without endpoints or a seam. |
| ELLIPSE | `U` is the major axis and `V = ratio * |U| * unit(N x U)`. |
| LWPOLYLINE, 2D POLYLINE | Vertices in OCS at the header elevation. A bulge is the circular arc with the signed sweep `4 atan(bulge)`; its endpoints are the placed vertices. |
| Spline-fit and curve-fit polylines, meshes | Refused. |
| SPLINE, DIMENSION, HATCH and other graphics | `Deferred`. |

`PlacedCurve` represents the placed analytic base curve. `Curves` holds only
verified base curves, and `PlacedEntity.Source` preserves non-zero source
thickness. Stage 4 leaves thickness unapplied and produces no extruded
geometry. Consumers must account for source effects separately from the
verified base curves. A later derivation stage must explicitly decide
whether geometry with non-zero thickness is admissible as section-contour
input. Zero-length or indistinguishable geometry is reported and, where
representable, kept in `DegenerateCurves`.

### Numerical contract

Raw values are exact inputs. Each placement operation adds a bound for its own
rounding; exact operations add none. Sine, cosine and arctangent are evaluated
internally with a bound. Circularity, coplanarity and non-degeneracy are decided
with exact dyadic arithmetic against the propagated bounds. A positive claim is
also withheld where a bound exceeds 2^-26 of the relevant scale; this limit
never creates equality. The identity placement keeps model space values bit for
bit, and no endpoint is snapped.

### Plane projection

`CadPlaneProjection.Project(curves)` checks that all selected curves belong
to the same drawing space before proving that they share a plane. On success
it returns the curves in plane coordinates in the supplied order. A mixed
selection returns `DifferentDrawingSpaces` with the first curve outside the
first curve's drawing space as evidence, and no frame or projected curves.
The largest component of the frame normal is positive, the axes follow the
Arbitrary Axis Algorithm and the origin is the lexicographically smallest
witness point, so the frame does not depend on curve order. The other refusal
statuses are `Empty`, `DegenerateInput`, `PlaneUndetermined`, `NotCoplanar` and
`InsufficientPrecision`. The latter also covers a proved plane whose axis
choice is numerically undecidable. No coordinate is dropped. Tilted geometry
whose raw decimals are not exactly coplanar after placement is refused with
the deviation as evidence. Normalization is a later stage.

## Curve derivation

`CadCurveDerivation.Derive(placement, tolerance, token)` derives Stage-5
geometry in the placed 3D drawing space. The caller supplies a finite,
strictly positive absolute tolerance in drawing units. Stage 6 determines
the tolerance to request after scale and units are known. Stage 5 carries
through the original `PlacedLine` and circular `PlacedConic` objects. It
derives line approximations of general conics and qualified control-point
splines. Source thickness and unresolved clips remain available through
`PlacedEntity`. The output describes the base curves. Topology, section
selection, clipping, and thickness admissibility belong to later stages.

Each approximation has the original `ImportEntityId`, including its structural
`SourceSegment`, and the original `PlacedEntity` with its drawing space.
Segment index i joins nodes i and i + 1 and records its parameter interval and
upper curve-to-segment deviation bound. Conics use a fraction from 0 to 1
along the signed Stage-4 interval. Splines use their source knot parameters.
The curve bound is the largest segment bound. For open curves, the first and
last nodes represent the source endpoints. Open conics reuse the Stage-4
endpoints, and clamped splines use the placed end control points. Closed
curves have no source endpoints. An approximation repeats its first internal
node at the end to represent the seam.

For a conic the linear interpolation error is bounded by
`M * width^2 / 8`, with `M` bounded by the sum of the two placed basis-vector
L1 norms in angle coordinates. The proof includes the parameter conversion,
bounded trigonometry, and displacement of the output chord endpoints from
their evaluated positions. Spline evaluation uses homogeneous De Boor.
Stage 5 validates degrees 1 through 11, the stored knot and control structure,
and strictly positive rational weights. It supports non-clamped ends of
explicit knot vectors and refuses interior knot jumps and unproved closure.
Each nonempty span is converted to homogeneous Bézier controls. Positive
weights give a convex combination of the placed Euclidean controls. An
upward distance bound from each enclosed control to a point on the finite
chord therefore bounds the entire piece. Midpoint subdivision uses the
actual split parameter, with homogeneous De Casteljau for splines. All
accepted bounds include roundoff. Tighter tolerances retain or increase the
segment count and retain or reduce the reported curve bound for successful
derivations of the same curve.

`Partial` can carry exact curves and fully verified approximations together
with individual derivation diagnostics. A partial input placement also gives
a partial derivation. A non-progressing interval, an unproved bound after 64
subdivisions along one path, and unsupported source geometry refuse the
affected curve. A 64 MiB estimated data budget charges retained curves,
segments, diagnostics, and active spline control arrays. Cancellation and
global budget exhaustion discard all Stage-5 geometry and return
`Cancelled` or `Failed`.

Fit-only candidates use an independently implemented source-space cubic
interpolant with stored chord parameterization. The candidate uses natural
end conditions when both tangents are absent and uses both stored nonzero
tangent directions when present. Its chord parameter is unnormalized, so the
clamped derivative has unit magnitude in that parameter. It solves a
bounded tridiagonal system and then applies affine placement to the Bézier
controls. The analytical and ezdxf 1.4.3 tests compare the complete cubics
and cover anisotropy after reconstruction. The synthetic DEV-79 ODA DWG
also exercises stored directions. Its positive stored fit tolerance does
not establish exact interpolation for other drawings. Independent
full-curve validation on the real DWG corpus is pending. Until that gate
passes, matching raw definitions produce `FitOnlyUnqualified`. Missing or
different parameterization, closed or periodic fit-only curves, and
ambiguous tangents produce `UnsupportedFitOnly`.

## Source topology

Create a `CadImportSession` from the immutable raw document to compute and
retain placement once. Only an import
[far from the drawing origin](#sections-far-from-the-drawing-origin) places the
document a second time. `CadSourceTopology.Analyze` reuses it with immutable
`CadImportDecisions`. The decisions in this stage are a root drawing space
and explicit inclusion or exclusion of whole placed entity instances.
Classification keys use structural `ImportEntityId` equality. Unknown IDs
are stale, and existing but inadmissible overrides are reported separately.
`SelectedElements` optionally supplies the whole placed element instances to
process, including instance paths. Null retains the classification contract;
an empty selection imports nothing. In explicit selection mode, classification
overrides cannot be combined with the selection. Only selected instances and
their required INSERT ancestors participate in source qualification. Scoped raw
diagnostics remain relevant for selected source elements and required blocks;
placement diagnostics retain their instance identity. Unlocated structured
loss and errors remain blocking. A global unscoped ReaderNotice warning without
an exception remains visible but does not block explicit selection. A verified
section does not establish that the reader captured the whole drawing.

A valid explicit space controls analysis. A single plausible space can be
chosen automatically; multiple plausible spaces require a decision. A
definition has no topology of its own outside a placed instance.

Semantic annotation and evidence entities are auxiliary. The explicit
source-type list also recognizes these when the reader has no geometry
contract for them. Layer and linetype do not establish relevance. An
unavailable or unknown source remains blocking wherever its relevance cannot
be ruled out. Entity-specific losses for known auxiliary types do not
establish a boundary loss. In the legacy classification mode, unscoped source-completeness warnings and
unplaced unknown graphics remain blocking even with an explicit space.
An explicit exclusion can resolve a known, individually identified decoded
SOLID occurrence. The finding still blocks if a relevant occurrence of the
same definition remains unresolved. A source-only placeholder or a proxy
cannot use this exclusion contract.
Unresolved clipping blocks potentially relevant descendants. Source
thickness and polyline width remain in the raw provenance. Affected base
curves do not enter the graph, and classification cannot authorize using
their centerlines.

Nodes group directed source endpoint IDs by exact equality of the finite
placed XYZ coordinates. The original points, identities and placements
remain available. Analytic endpoints come from placement. Supported
control-point splines use the same source validation, evaluation and closure
proof as curve derivation. Fit-only remains gated. Neither tessellation nodes
nor seams of intrinsically closed curves enter the graph. The component
kinds describe connectivity only. Component `Members` is connectivity
membership in traversal order. Consumers derive chain order from the
endpoint graph. Output is ordered by placement traversal,
source segment and endpoint incidence; no decisions refer to output indices.

Analysis with open chains, branches or unresolved choices can retain the
verified graph. A source blocker can retain independently usable topology
with structured findings. Cancelled or resource-failed results carry no
topology. Topology charges estimated bytes for inventories, descriptors,
graph storage, worklists, findings, and result copies. It uses the part of
the 256 MiB placement accounting envelope left after the existing placement
charge. Raw and placed objects are shared by reference. This is accounting
for pipeline data, not a bound on process memory or on results retained by a
caller across multiple analyses.

## Selected contour candidate

`CadContourCandidate.Derive` reevaluates immutable decisions using the
session's exact source analysis. Preview and preparation share one endpoint
graph algorithm. The final import builds the directed graph after selection,
normalization and explicit repairs, without building a separate preview
graph. With an explicit outer-ring source, preparation discards other closed
components only when their conservative footprints prove separation. An
overlapping footprint at a different elevation can still block as a possible
hole or an inconsistent section plane. A crop is a rectangle in a plane fixed by
three explicit source references in the selected space. These may address
true source endpoints, conic basis witnesses, or spline control points.
The frame is derived from the anchors alone. A curve on a provably separate
plane is outside even when its footprint overlaps. Line intervals,
conservative conic parameter-interval bounds and positive-weight spline
control hulls bound whole elements. A boundary crossing requires evidence
and a whole-element decision. An unproved relationship stays unresolved.
No crop operation splits source geometry.

Normalization and repairs work in placed 3D coordinates. Exact joins retain
their source endpoints. For a circular ARC at the stored zero parameter and
a LINE, the common-owner-point proof requires an exact owner-frame point and
the same affine instance. The ARC's existing point can represent the joint
only if it satisfies the unchanged analytic circle and the eligible pair is
unique. The result records original points, the shared representation, and
bounds on the displacement and evaluation errors. Decimal digits alone
provide no quantization interval. ASCII DXF groups 50 and 51 do not establish
the export precision or rounding rule used for an individual value. The
reduced-precision ARC requires explicit geometric repair unless independent
evidence proves original point identity.

Explicit merges retain the requested target and cannot collapse a segment.
Moving a circular endpoint requires an exact circle-membership proof and
distinct directed endpoints. A gap edge connects current free endpoints and
has an identity derived from their canonical pair. Conflicting repairs are
reported before the batch is applied. Directed traversal uses incidences
and stable IDs. Closed sources have no new endpoint IDs. A single shared
plane is proved for the selected, effective source curves and repairs,
including analytic witnesses and spline control points together. The
effective endpoint positions remain available in the graph.
The automatic path first proves the original common plane after identifying
mathematically coincident endpoints and building contour chains. A
non-coplanar result can prepare a parallel XY reconciliation only through
the existing closed-contour proof. This requires a valid scale, proved
horizontal source geometry and enough room in the physical plane and
contour budgets. Starting automatic preparation authorizes this bounded
projection of different stored planes. The operation retains the source
geometry, records the displacement and must still pass downstream topology,
material and budget validation. When the original common plane follows
from the roundoff enclosure, no displacement is needed. Necessary plane
reconciliation and necessary connection repair cannot be combined.

Scale proposals rank explicit endpoint references and qualified Aligned
dimensions above stored insertion units and the millimetre fallback.
Dimension evidence is limited to direct model-space dimensions whose
extension origins match two selected endpoints, with a matching stored
measurement, an understood inch display format and an applicable positive
linear factor. Conflicting evidence stays visible. Confirmation consists of
one positive finite metres-per-drawing-unit value for the selected space.
The automatic prototype uses the visible valid unit and ratio at the start
of each run. Its preview shows indicative XY extents from the selected
drawing strokes before preparation and reports proved planar bounds when
available. Missing or conflicting scale evidence remains visible. Any
future project adoption must accept the concrete displayed scale as part
of that action. With a valid scale, the contour candidate can find tolerance-based
connections after normalization. The prototype starts at 0.0001 mm. Each
connection repair identifies two degree-one endpoints with mutually unique partners
within the physical tolerance. Nearby third endpoints, existing incidences,
and potential collapses prevent a repair and are kept as conflicts with their
reason. Repairs are ordered by stable endpoint IDs and leave the drawing intact.
The [automatic preparation](#automatic-preparation-and-decisions) applies the
small ones. A decision of the user addresses the current session revision,
selection, scale, and connection tolerance. A changed input requires a new
decision. Where two ends meet is described in
[Where a repair joins two elements](#where-a-repair-joins-two-elements).

The analysis charges one shared 256 MiB estimated data envelope for
placement, Block 1 and this derivation. It includes the retained structures
and temporary working storage of both analysis blocks. Exhaustion and
cancellation discard the candidate topology.

### Automatic preparation and decisions

`CadSectionImport.DeriveAutomatic` accepts an explicit selection, a
valid drawing scale and physical tolerances. It infers the drawing space
from the selected placed instances. A supplied space must agree with the
selection. The unit/ratio overload converts the unit once using
`metresPerUnit × actual / drawing`. The placement already includes block and
view transformations. The user-supplied ratio applies to the selected
stored geometry, independently of visual sheet layout.

After the original plane proof, the candidate stage searches automatically
for connections only if unbranched chains remain open and the source is
eligible. The physical search cap is the lesser of the connection tolerance
and the contour tolerance. The tolerance is never raised, no element is added,
and an end without a unique partner is never joined.

In the same run, the preparation applies every repair of up to 0.01 mm
(`CadPreparationTolerances.UnattendedRepairMeters`). The limit holds for the gap,
for the way of both ends, for division points that follow them and for every point
of an arc that is fitted to repaired ends. The complete conversion, topology and Core
validation follows. These repairs are derived geometry. The user accepts them
with the finished section, so the preparation does not record a consent that
nobody gave.

The limit equals the default contour tolerance, so an unattended repair changes
the contour no more than the import may do by default. It does not follow a raised
connection tolerance, because the geometric validation cannot detect a lost
detail: if the end faces of a channel with 1 mm walls are missing, joining the
ends at a tolerance of 1.5 mm gives a valid contour with 68.5 instead of 98 mm².

The limit alone does not protect small details. A repair also needs a decision if
the two sides that end at the gap stay within ten gap widths of each other all along
the shorter one (`CadConnectionProposal.MayReplaceElement`). Such sides can belong to a
thin wall or slot whose end face is missing, and joining their ends would let it run
out to a point. The sides of a corner, a smooth connection or an intended tip soon
leave the gap far behind. The rule compares lengths of the drawing with each other
only. It depends on neither scale, position, direction nor order of the elements, and
there is no size below which it stops. A side shorter than a few gap widths is asked
about as well, because the repair would change much of it. Joining a wall of 0.009 mm
at a tolerance of 0.01 mm would remove half of its area.

A side is a straight line or a circular arc of the drawing, not an element of it: a CAD
system may divide it anywhere (`ConnectionSide`). It continues from one element to the
next where these two alone meet, go on in the same direction and lie on the same line
or circle. Division points can be rounded, so they may lie beside it by a tenth of the
gap, the same proportion the rule itself uses, and in any case by the rounding of their
coordinates. Further gaps between such parts do not end the side, and a gap in the course
of one line or circle needs no decision on this account. A corner, a branch, a change
from line to arc or of the radius, a spline and an open end finish the side, and only its
real length is compared.
Division points of the two sides themselves are no further partners of their ends. A
side that is not longer than the ways of its two ends together would vanish or turn
around, so these ends stay open.

`CadPreparationPlan` lists the repairs that were found, and `DecisionRequired`
those that are not applied without a decision. If only these are missing for closed contours,
`DecisionPending` is set and the result asks for a `CadPreparationApproval`.
The same type carries the exclusion of single repairs. It states exactly the
repairs to apply and is bound to the session revision, geometry selection, scale,
crop, outer selection and local tolerances. A different contour tolerance creates
a new revision with the same underlying placement. Every decision is followed by
the complete preparation. An excluded repair always leaves its contour open.

`OpenEnds` names each end that is still open, the reason and the distance to the
nearest other open end. A finding about two elements that cross, touch or come
too close names both. This proof cannot tell a contact from a crossing. Explicitly
supplied legacy gap decisions still use their existing validation.

The automatic path uses proved displacement, conversion and approximation
bounds in one contour budget. Connection and plane tolerances are local
caps. The direct bound established by local topology refinement already
encloses its source and output, so the final check takes the maximum of that
bound and the ordinary conversion and approximation budget before adding
the plane displacement. A contour error certificate does not specify the
error of each calculated section property.

The preview runs reading, placement, curve preparation and import in the
background and reports actual processing phases. Only one step runs at a time. A
change withdraws the previous result before anything is calculated, cancels the
running step if it became useless, and lets the next step start from the latest
state. Any number of quick changes therefore needs at most one more run. The
synchronous reader and Core calls can finish their current operation before
cancellation takes effect. Cancelled, failed or superseded steps release nothing: a
section can be applied only while it is the verified result of the current state.
The previous section stays on display meanwhile and is marked as outdated only if
the calculation takes longer than a moment. The normal workflow retains reader
diagnostics and uses the existing evidence-based relevance rules.

A correction, a step back or a reset is complete once the drawing on display contains
it. Decisions and the selection need no other drawing, so they are complete at once. If
placing the drawing fails or the user stops it, the elements, the decisions, the
orientations, what the corrections changed in the selection, and the history all return
to the state before the first change that had not been placed. A step taken back in that way can therefore
be taken back again. Stopping or failing later, during the preparation, only leaves the
present state unexamined.

Selection, markings, places and expected connections belong to the active drawing
space. Changing the space clears them. The added elements stay in the space they were
drawn in, and the decisions stay with their two ends.

The window has the same frame as a project window. A panel on the left holds what concerns the
drawing itself, in the groups and rows of the model panel: its size with the unit and the scale
that correct it, what is selected, and the limits. It hints only at what needs a check, such as
a unit the file does not name or evidence against the present scale. Only the user closes it, and another file opens it again. The status bar says in one
sentence what is finished, wrong or next, and leads back to open places. The menu is defined once
in the window. macOS mirrors it in its menu bar while the window is active, and Windows shows it
in the title bar. Undo takes back the last point of an element being drawn before any step, and an
input with the focus takes back its own entries. Another file asks first if corrections would be
lost. Details of the preparation and technical diagnostics are not shown. "Copy import diagnosis"
puts them on the clipboard.

The panel counts the connections that were corrected without a question, as long as there are
any. An eye beside the number shows and hides their places in the drawing, and they are hidden at
first. Small diamonds mark them, unlike the dots and rings of open places. Places that
would cover each other share one mark until the drawing is enlarged. The pointer tells how the
elements were joined and how far the end that moved most was moved. All of this only shows what the
result contains. It changes neither the drawing, the selection, the calculation nor the history.
Gaps the user has closed are decisions and not counted.

The preview distinguishes three outcomes. A verified section is shown at once with
its values and the number of corrected connections, if any. Open connections,
branches, several material regions and larger gaps ask the user to look at the
drawing. Crossing contours, unusable elements and unproved planes are refused.
Every place can be located in the drawing.

The user can add straight lines and circular arcs that a contour lacks. They join
an in-memory copy of the document as ordinary entities of the active drawing
space with identities the file does not use, so placement, preparation and
verification treat them like all other elements. The file and the document that
was read never change, and opening a drawing discards the additions. An added
element takes over end points with their exact source coordinates. Arcs are
stored as a bulged segment between their two end points, because centre, radius
and angles would only come close to them. Existing identities, the selection
and the decisions stay valid when an element is added or removed. While drawing,
end points come first, then intersections, and then the corner in which two
straight lines would meet beyond their open ends. With a selection only its open
ends count, so that dimension lines give no corners.

The added elements, the decisions about gaps, the loose elements taken out at a
place and the [orientation of the drawing](#orientation-of-the-drawing) are the
corrections of the user. They form one history in the order in which they were made. A
step contains the state before it: the list of added elements, which it shares with the
other steps, the decisions, the orientations, and what the correction itself changed in
the selection. Going back leaves the same kind of step for the way forward again. A new
step ends that way, while selecting single elements and viewing keep it. The
[choice of areas](#choosing-the-material) and clearing the selection are steps in the same order,
but no corrections. Going back to a selection that had been calculated calculates it again,
however its elements were selected.
A step holds neither the drawing nor a result. Repairs confirmed together are one step.
Selecting single elements, viewing, choosing tools and going through the places are none,
and steps whose effect the user has already reversed by hand are skipped.
While an element is being drawn, undo first takes back its points. "Reset changes"
removes all corrections in one step, which can be undone as well. It selects the loose
elements again that corrections had taken out, shows the drawing as in the file, and
keeps the file, the other choices in the selection, unit, scale and tolerances. A change of unit, scale or tolerance
removes the decisions from the whole history. Every restored state is examined like any other change.

The first preparation starts by itself as soon as the selection encloses an area, whether it was
[chosen by its area](#choosing-the-material), line by line or by a drag, and opens a round of
corrections. Until then the open ends of a selection are marked quietly, because a selection in
progress is no mistake. "Calculate section" in the menu examines any selection.
From then on, every change of the selection, the unit or a repair decision is
prepared again without a request, and a typed number once its entry is
finished. The previous result is withdrawn at once and never applies to the
changed inputs. The places of a round keep their order.
A place is recognized by the ends of the elements that meet there, also when the kind
of its problem changes. Its position decides only where all of these elements have
been replaced, within the tolerance or the rounding of the coordinates. The distance
from the drawing origin has no other influence. A place counts as
solved only when a later run has examined it and no longer finds the problem,
or when its elements are deselected. A run that stops earlier, for example at
a branch, leaves the state of contour crossings unchanged. Branches and open
ends are reported together. Small gaps beside a branch, which the preparation
closes without a decision afterwards, are not reported.

A selected element that most likely belongs to no contour is reported as one
place with the whole element instead of one place for each end. This concerns
a single element without a connection at either end, such as a centre line,
and a chain that leaves a contour at a branch and ends freely while the
contour continues without it. An end counts as free when no repair applies to
it and the nearest foreign end is farther away than a tenth of the length of
its element or chain. Ends whose gap closes without a decision and ends of
elements already recognized as loose are not considered there. One end of a
single element may also stop within the connection tolerance of a complete
corner, or touch or cross the neighboring element near its end, as extension
and dimension lines do. Chains of several elements without a branch, single
segments of a polyline and branches where the contour cannot be told apart
keep the places of their ends. The classification only presents the findings
of the import. An element leaves the selection only when the user deselects it.

A decision about a gap belongs to the two ends it joins. It outlives every
change of the selection, so a refused repair never comes back by itself. It ends
with a change of unit, scale or tolerance or with another file. Each run derives its `CadPreparationApproval` from a new plan.

`CadConnectionOutlook` tells before a run what the preparation will do with each free
end. It uses the search and the limits of the preparation itself, so following a contour,
the markings in the drawing and the run cannot disagree about the same elements. It
examines single connections only, neither the common plane nor the contours, and never
stands for a verified section.

| Connection | Following a contour | Marking |
| --- | --- | --- |
| Closed, or closed by the preparation without a decision | Continues | None |
| Needs a decision, or has several possible partners | Stops | Ring |
| Too far apart, on a spline or ellipse, impossible, or refused by the user | Stops | Dot |

Following a contour judges the whole drawing space, because it has to find out which
elements belong together. The markings and the number of closed contours concern the
selection alone, like the preparation. An end outside the selection can therefore stop
it at a gap that is no question for the selected elements. The judgement
follows the unit, the scale, the tolerances and the decisions already made.

The note at a place says in a few words what is wrong and what to do. Where the two ends of
a gap are clear, it offers the ways to close it, and the drawing shows with dashes what each
of them would give:

- **Merge** applies the repair, which [lengthens or shortens](#where-a-repair-joins-two-elements)
  the adjoining elements or brings their ends together in the middle.
- **Line** adds the straight line between the two ends.
- **Corner** adds the straight extensions of both sides up to the point where they meet. It is
  offered for straight lines that do meet, close to the gap, and not beside a merge, which
  gives the same corner.
- **Arc** adds the one arc up to half a circle that continues both sides without a kink. If
  there is none, one click in the drawing sets the curvature.

Only a merge changes existing elements. The others add elements as one step of the history.
They are offered only if each end is the nearest open end of the other, neither has several
possible partners, and no unselected element continues there. Nothing is added without the
user, because only the user knows what is missing. Ends of splines and ellipses are never
moved. The import diagnosis names adjusted and added elements separately. Merging all gaps
that wait for a decision concerns no single place, so it is an entry of the menu.

### Choosing the material

The area tool fills areas that contours enclose, profiles and voids alike, and what is filled is
material. A click fills the area below the pointer, and another one empties it. An area that
adjoins the filled ones is added, so a click into a void removes that void from the section. Any
other area replaces them, because a section is one piece. Exactly on a line the smaller area
counts. Every choice is a step of the history and is prepared at once. The view stays as long
as one of the areas stays.

A drawing with exactly one closed profile is opened with that profile filled. The import of
several drawings takes over the same profile without a further question, so a doubtful one is
left to the user. A frame around a solid or an open profile looks like a profile with a void.
Nothing is filled if the contours in its void have areas in them, as with the double border of a
sheet, or if a text or a dimension lies on the material of a rectangle, as on a sheet. A click
still finds the profile. A frame with neither around a solid profile cannot be told from a tube.

Areas that are not connected, and parts whose edges go on beyond them, are no error: the status
bar says what is missing, and nothing is prepared until the next click completes them.

`CadProfileAreas` finds the areas together with the placement of the drawing. It only names
elements: the preparation examines them like any other selection, and nothing of the areas
becomes geometry of the section. The selection of elements stays the authority. Which areas are
filled is derived from it, also after single elements were selected, and a selection with an
open contour fills nothing on its own. A finished section is filled from the contours the
preparation has found, so the drawing shows what was calculated. Elements selected or
deselected by hand stay so when another area changes.

`CadCurveGraph` cuts all curves of the drawing space where they meet and finds the faces in
between. Elements that belong to no contour have to be left out first. The rules use neither
layers nor line types, because drawings use them in different ways:

- A line that ends freely and crosses or touches others on its way only runs through, such as
  an extension, dimension or centre line. If the contour would be open without it, it stays. A
  round contour does not end freely at a small gap, and an axis through that gap is not needed.
- A straight line that ends in the middle of an element that goes on at both sides divides
  nothing, such as a hatch line or an axis. A contour would have a corner there.
- A rectangle that is mostly empty and shares its edges with several fields is the sheet with
  its title block. A contour whose void contains material is a frame.

Lines that end at corners can still divide a profile. Each part is then an area of its own, and
the line between two filled parts is not part of the selection. A line that the user draws
beside a complete choice is not selected either. It only closes another area, such as a slot,
which a click can then fill.

Two free ends that are each other's nearest, or the two ends of one chain, count as the sides
of a gap as long as at most a third of the contour is missing. The profile is then found
although it is open, and the preparation leads the user through the open places. Such a profile
is not selected by opening the drawing.

Lines in the material that enclose nothing are selected as well if they bend, so that a void with a
gap is never left out unnoticed. This includes lines that were left out before, such as the
sides of a notch on an edge that goes on, and a bore that touches or crosses another contour.
Only the course of the lines counts, never the number of elements: a single arc is treated like
the same arc in several parts. What is straight has no width and is ignored. Lines that lead back
beside themselves have one, however narrow it is. The arc of a
thread around a bore is no contour, but the import asks about it.

What a click finds depends only on the contours there. Neither the extent of the drawing, a distant
element or the length of an axis, nor the position of the drawing has an influence:

- Two points are the same only within the accuracy of the calculation, which follows from the size
  of the coordinates at that place. A tolerance that grows with the drawing would make a slot
  disappear as soon as something is drawn far enough away.
- Coordinates rounded in the file leave ends that meet nothing. Only such a free end is joined with
  the nearest end, or with the line it ends on up to one millionth of what is connected there. The
  smaller contour always limits the distance to 1/10000 of its size, because a line of any length
  can pass beside it. What is connected already never moves, so no closed contour can collapse,
  however narrow it is, and separate contours stay separate.
- Joining only finds the area. The area counts as open if the largest distance between two elements
  that follow each other exceeds one millionth of the profile. The preparation works with the
  elements as they were drawn and is not affected.
- Parts of a line that go on in the same direction, and round elements that follow each other, are
  one element here as long as nothing else meets them where they are joined.
- Whether something lies inside of a contour is decided by the exact arcs, not by the points they
  are drawn with. Otherwise a thin tube could lose its void.
- Neighbouring segments are found with a tree over the segments (`CadSegmentTree`), so a distant
  element does not slow down the search either.

A click concerns a line instead of an area where the tool finds none: on lines that are connected
but enclose nothing, and while a selection made by hand forms no area. It then follows the
contour as far as its connections are clear. If several separate sections are selected together,
the tool takes the others out. The import itself could also be told one outer contour, but the
window no longer offers that.

### Where a repair joins two elements

A repair keeps the shape that was drawn (`ConnectionJoint`). Only the geometry decides:
the order, direction, names and division of the elements have no influence, and neither
symmetry nor a right angle is ever assumed. A contour that is closed already is not
changed.

1. **Extension.** Both elements end where their lines or circles meet, so they are only
   lengthened or shortened. A line keeps its direction, an arc its center and radius.
   Of several such points the one with the shortest way is taken. The way of either end
   has to stay within the limit of the repair, which can be far more than the gap at an
   acute corner.
2. **Approximation.** If there is no such point, the ends meet in the middle of the gap.
   Between a line and an arc this point lies on the circle, and the line turns a little.
   Two arcs that miss each other give way alike and stay arcs, as described for
   [kept arcs](#final-section-import).

A crossing with an arc counts only if the arc ends nearer to it than to the place where
it runs parallel to the other element. The reason is a smooth transition with rounded
coordinates: line and circle then cross at a shallow angle far beside the place where they
touch, and meeting there would add a bend that nobody drew. With four decimals it
would move the ends by almost 0.01 mm and leave a bend of 0.18°, against 0.00015 mm and
0.001° without it. A fixed ratio between way and gap does not serve: it would treat tips of
5° and 6° differently, although both can be restored exactly. Two lines need no such
rule, because their directions do not change on the way.

Every joint is derived from the drawing, never from another repair. A side, however, can
contain several of them: its elements may be divided by common points and by further gaps.
`RepairedSides` therefore finds each side once, from the drawing alone, and moves it as a
whole. No repair takes precedence, so the order of the elements has no influence:

- Lines belong to one side as long as no point between them lies farther than 0.01 mm, or
  a stricter connection tolerance, beside the straight connection of its ends. Arcs belong
  to one side if they lie on the same circle within the same distance.
- If the side leaves its line or circle at one of its ends, all points in between follow in
  proportion, those at gaps as well as common ones. A line stays straight and an arc round.
  What was drawn beside the side, such as a flat bend, keeps its distance.
- Parts that end beside each other at a gap form a step. All steps of a side are spread
  over its length, so that none of them leaves a bend.
- Along a side, division points stay where they are, unless the part next to a gap is too
  short to be lengthened or shortened alone. An arc is lengthened on its circle first, and
  only what remains changes the circle.
- No point may go farther from its drawn place than the largest repair of the side allows.
  If the whole side cannot keep that, its gaps divide it into parts that are treated the
  same way. If a part cannot keep it either, only the ends at the gaps move.
- A gap that the user leaves open ends the side and stays open.

`CadContourCandidateResult.AppliedConnections` reports what was done. A gap within a side
that moved counts as an approximation with the full way of its ends, although the proposal
for this gap alone would only have lengthened the two elements.

The same rule applies to repairs the user confirms. What remains is the inaccuracy of
the drawing: ends that lie beside their true lines, as with few decimals, are joined within
the limit, but no rule can restore the place that was meant.

## Final section import

`CadImportSession.Create` can freeze a finite, positive physical contour
tolerance in metres. The final `CadSectionImport.Derive` entry point requires
that parameter, resolved selection and topology, a proved common plane, and an
explicitly confirmed scale. An explicitly excluded, fully extracted fit-only
instance can stay out of the selected set even in the current drawing space.
An unresolved qualified-form fit-only instance still carries
`FitOnlyUnqualified`. Exclusion cannot override independent source loss.

Selective curve derivation accepts stable curve IDs, including polyline
segment IDs, and visits only those curves in the original placement. The
existing full-placement entry point retains its diagnostic scope. Preparation
caches validated spline definitions by raw definition and retains the placed
endpoints for conversion. Before approximation, the final import reserves a conversion bound from the proved
frame, confirmed scale, and conservative spatial envelopes. It rounds the
remaining drawing-unit tolerance down. An approximation node outside the
proved numerical envelope, an unrepresentable tolerance, or an unproved
total physical bound refuses the snapshot. The scaled Stage-5 deviation and
conversion bounds are reported separately. Their conservative sum must fit
the frozen tolerance. Normalization displacement and explicit repair counts
remain separate from the Stage-5 bound.

Circular arcs stay analytic where the following conditions hold. A contour of
lines and kept arcs has no approximation error: the contour tolerance does not
enter its geometry, and dividing an arc changes it only within the certified
conversion bound. This is no guarantee for the axes. The
[axis criterion](DOMAIN.md#cross-section-definitions-and-axis-selection) is
itself at the level of rounding, so a section close to it can change sides with
the rounding of additional points. Where arcs become chords, the result depends
on the division and on the tolerance within the certified contour error.

Stored coordinates are rounded, and a joint of two arcs lies on neither circle
exactly. An arc is kept if both stored ends fit its circle within the
[radius budget of the Core](DOMAIN.md#cross-section-definitions-and-axis-selection).
If they do not, the similar arc with the same sweep through the stored ends
replaces it, up to a sweep of two thirds of a turn. This happens in two cases:

- The ends differ from the source by rounding only. The displacement of the
  arc is part of the conversion bound.
- A connection repair moves an end beside the circle of its arc, because two arcs miss
  each other. The connection tolerance limits the displacement of
  every point of the arc, not only of its ends, and without a decision on a larger
  repair the unattended limit does. With both ends repaired, the
  middle moves by up to the larger end displacement divided by
  `cos(sweep / 4)`. The certified displacement is part of the reported repair
  bound and does not widen the comparisons between lines and arcs.

Endpoints remain unchanged unless a separate repair was authorized. An arc
that cannot be fitted within these limits turns the arcs of its contour into
Stage-5 chords in the automatic path. If the topology of the kept arcs cannot
be proved, that path repeats the conversion with chords for the arcs of every
contour that needs one of these allowances. That result, including a refusal,
is final. An arc next to a spline or ellipse segment is such a case.

Chords follow the original parameter intervals and retain source bounds for
nonadjacent topology checks. A projected control hull and both chord
endpoints strictly inside the error-enclosed disk of a retained analytic
circle are separated from its circular boundary. The existing projection
checks and refinement remain applicable where radial separation is unproved.
At a confirmed repaired joint, adjacent segments are checked
on the generated contour. The repair contribution is bounded by the largest
endpoint displacement under linear interpolation. The converter reserves it
along with numerical conversion before subdivision and checks the combined
physical budget. The repaired model passes the section region and Core
validation gates. Where multiple boundaries are being
classified together, the chord allocation is one quarter of the remaining
physical budget to reduce error when subtracting boundary moments. Mechanical
accuracy still uses the independent case-specific evidence.

Each effective joint is projected and scaled once. Its immutable point-table
ID is shared by adjacent segments. These IDs are local to the result and
never identify source decisions. Circular geometry retains its analytical
radius and orientation in the proved plane. A full turn uses one
representation seam without creating a source endpoint. A moved arc
endpoint must have an unambiguous lift relative to its original parameter,
preserving direction, closure class and sweep branch. An unjustified endpoint
adjustment never makes an arc admissible. The earlier conclusion about
reduced-precision ASCII DXF ARC angles still applies.

The neutral snapshot stores only ordered metre lines and circular arcs, their
provenance, one outer ring, its holes and import metadata. A positive-weight
control hull encloses every approximated piece. This includes rational conic
subarcs and subdivided spline spans. Conversion checks monotone projections
within pieces, strict separation of nonadjacent hulls and separation at
adjacent joints. The proof includes the final metre chords. Subdivision
handles geometric error and local monotonicity, then bisects pieces whose
pair relationships remain unproved. Each replacement chord has its own
physical bound measured in the final representation. The summary records the
maximum replacement bound. Exhaustion of the depth, comparison or memory
budget refuses the affected conversion. Unresolved intersections and
containment are blocking. Disjoint containment determines material regions
independent of source winding. A nested material island is a separate
candidate. Select among multiple candidates by any source ID on the chosen
outer ring.

The import, placement and curve-derivation stages share one estimated-data
budget. The final pipeline also respects the stricter curve-derivation limit.
Cancellation and global budget exhaustion discard final geometry.
A line tangent to an arc meets its circle a second time in the shared joint,
and so do two tangent arcs. Rounding moves this second point to either side of
the joint, by a distance that grows with the radius. Both count as one point if
their distance is within the certified conversion bound, or if the two elements
stay closer together than this bound all the way up to the second point. An arc
of more than three quarters of a turn must also leave the joint towards that
point; otherwise it comes back to it after almost a full turn. Every other
crossing is refused. Two arcs of one divided circle have no defined
intersection. They are separate if neither contains an end of the other.

The [closure release matrix](../validation/investigations/cad-import-dev82/PRODUCT_RESULTS.md#closure-release-matrix)
of the independent DEV-82 validation gates release by format and geometry
coverage. It qualifies DWG for the listed selections and not in general, and it
qualifies no fit-only source.

### Handing the section to the Core

`CadSectionMeasurement` builds `SectionContour`, `SectionGeometry` and
`ContourSectionDefinition` from the points, lines and arcs of the snapshot and
hands over nothing else. A Core refusal of the imported contour blocks the
measured result. Tolerances and error bounds stay in the import summary. They state how far the geometry
may be from the drawing and never enter the
[axis selection](DOMAIN.md#cross-section-definitions-and-axis-selection) or
another mechanical decision, so equal geometry has equal properties whatever
its source or deviation. Coordinate residue of an exported, nominally
symmetric contour stays in the geometry and is not straightened. The Core
neglects its mechanical effect within the fixed limit of the
[idealization of contour sections](DOMAIN.md#idealization-of-contour-sections).

The Core takes the radius of an arc from its start point, while the snapshot
keeps the converted radius for the topology proofs. Every stored arc end misses
that radius by less than half of the difference the Core allows between both
ends, and the conversion bound contains this difference, so the circle of the
Core lies inside the certified contour error. The bridge checks the radius difference against the conversion bound
and refuses a snapshot that violates it.

### Simplifying divided contours

Many drawings hold a curve as a long run of short lines, and the import itself
divides ellipses, splines and arcs it cannot keep. The automatic import therefore
replaces such runs by single lines and arcs. This makes files smaller and loading
faster. It does not change the drawing, the decisions of the user or the import
result: `CadMeasuredSection.Geometry` still describes the imported contour with its
sources, and `Simplification` holds the contour the section consists of.

`CadContourSimplification` works on the verified snapshot, before the section is
turned or mirrored:

- Arcs of the snapshot and closed gaps stay. A run ends beside them, at a corner of
  more than 8 degrees and where neighbouring lengths differ by more than a factor of
  three, as they do between a side and its divided fillet.
- An arc has the ends of its run and encloses the same area with their chord. An arc
  through the points would lie outside of all lines and enlarge the section
  systematically: the second moments of a tube of 80 x 0.5 mm with an outer circle of
  512 lines by 0.1 %. A closed contour on one circle becomes a full circle of the same
  area about its centroid. A line does not keep the area, so it replaces only what is
  straight within a twentieth of the limit.
- A run that no single element fits is divided in the middle of its length. If the
  middle lies between two points, the line there stays. The division of a closed
  contour without a corner starts at the point farthest from its centroid. The result
  therefore depends on the form of the contour, not on its first point or direction, and
  a symmetric contour is divided symmetrically.

The deviation is at most 0.001 mm and at most what the contour tolerance leaves. It is
an upper bound with outward rounding, valid in both directions, because every
replaced run advances along its line or turns about the centre of its arc throughout.
It is added to the total bound of the import. Repair limits do not change.

A small distance alone does not make two sections equal. Points that lose their
symmetry couple the bending directions, although area and distance look alike. So the
section is measured before and after, and the imported contour stays unless the Core
accepts the simplified one and

- area, second moments (relative to I₂) and the section moduli of the axes in use change
  by no more than 10⁻⁴,
- the axes keep their designation,
- the section is coupled, decoupled or isotropic as before at every multiple of 15
  degrees and in the position with upright principal axes, rounded to 10⁻⁴ degrees, and
- a contour with an axis of symmetry is so in the exact position too, for the principal
  axes of both contours. A shape drawn at any angle can therefore be turned back.

The exact position is not compared where no drawing shows the axes. The principal axes of
an unequal angle or a Z section are only calculated and move with the contour; the user
turns the section by its own. Coordinates rounded to a few digits already couple a section
in the position it is drawn in, if that is a multiple of 15 degrees within 10⁻⁴ degrees. A
symmetric contour drawn at another angle with such coordinates mostly stays as imported.

There is no second attempt with a smaller limit. The copied import diagnosis names the
number of elements before and after and the proved deviation. Stored sections are never
simplified later. A drawing imported again can therefore differ from a section stored before.

### Sections far from the drawing origin

A drawing can hold its section kilometres from the origin. The stored
coordinates still describe the shape finely, but a computed arc end or block
point rounded at that distance does not. The import of an explicit selection
therefore places the selected drawing space again relative to a zero point near
the selection if an axis coordinate exceeds eight times the largest half
extent. The zero point is subtracted from the source values before any other
operation. The subtraction is exact for points near it, and bounded otherwise.
`LocalOrigin` of the candidate names the zero point; `ToDrawing` leads back to
drawing coordinates. Nearer selections keep the drawing coordinates bit for
bit. Unselected geometry has no influence on the zero point.

A block placement is anchored in the block base point for the same reason, and
the centre of a bulged segment is computed from its first vertex.

This removes rounding that the import itself would add. The rounding stored in
the file remains: a coordinate near 10⁹ mm resolves about 10⁻⁷ mm. It is part of
the imported geometry and is neither estimated nor repaired.

### Orientation of the drawing

The user can turn and mirror the drawing, freely or until a picked straight edge is
level or upright. This changes only how the drawing is shown. Placement, selection,
connections, repairs, additions and results keep the coordinates of the drawing, so an
orientation never causes a preparation and never changes what one finds. The preview
converts between the drawing and its shown position in one place, for display and input
alike.

`CadOrientation` describes every sequence of steps as at most one mirroring followed by
one counter-clockwise turn. The angle is a decimal number of degrees with 18 places and
is added exactly. Inverse steps therefore cancel completely, and quarter turns exchange
coordinates without rounding. An edge is turned the shorter way, by at most 90 degrees,
and a deviation below 10⁻¹⁰ degrees counts as the rounding of its coordinates.

Each drawing space has its own orientation. It covers the whole space, including what is
not selected. The middle of the outer dimensions of the selection stays in place, or the
middle of the visible area without a selection. As long as the selection or the view is
the same as for the last step, the point of the drawing found then remains the reference
point. The outer dimensions of a turned section have another middle, and a turn back
about that one would displace the drawing.

A section the user has asked for or was correcting is shown with a margin around it as
soon as it is finished, and the rest of the drawing may lie outside. It is fitted again
when it is turned or mirrored or when the size of the window changes. This ends as soon
as the user chooses another view, and a selection that is examined again by itself does
not move the drawing. In every other view an orientation keeps the zoom.

`CadSectionOrientation` turns the verified section from the one the preparation has
measured, never from an earlier orientation, and the original orientation is that
section itself. The Core validates and measures the turned geometry like any other. The
result is the basic position of the section, to which an installation angle of zero
refers. Contours that are separated by no more than the rounding of their coordinates,
about 10⁻¹² mm, can touch in another orientation. The section is then refused there.

### Measuring

The user can measure the distance between two points of the contour, the distance from a
point to a straight line, and the radius of an arc or a circle. A measurement informs
only: it is no part of the drawing, the selection or the history and never causes a
preparation.

`CadMeasuring` works on the elements as they were placed, in the coordinates of the
drawing, so no orientation affects a result. A point always lies on an element: on the
exact line or conic, and for splines on the lines they are imported with. End points and
intersections within reach come first, as when drawing. The distance to a line is
perpendicular to the line or its extension. A line through the first point is not
offered.

A radius exists only where the drawing holds a circular arc. For a straight line that goes
on with another one of similar length and a slight bend, the tool says that the curve
consists of short lines. The limits are those for
[simplifying divided contours](#simplifying-divided-contours), and bends below 10⁻³ rad
count as rounding. A wrong decision only affects this message, never a value.

Results follow the unit and the scale of the import. They are shown to at most a
thousandth of a millimetre instead of being rounded like calculated results, because they
are compared with the dimensions of a drawing.

## Dependency and verification

The adapter pins [ACadSharp 3.8.60](https://www.nuget.org/packages/ACadSharp/3.8.60),
commit [3a6bc591](https://github.com/DomCR/ACadSharp/tree/3a6bc59164f23529a4367a204c22710e821ea4df).
That commit adds only the publish workflow to the source of tag `v3.8.60`
(`bdc91c95`). The package SHA-256 is
`6c3b40450b0e203a83ef619e40d9c6378128ca49009abafb344a69663ee15ed1`. Its
`net10.0` asset is managed with no transitive NuGet package or native runtime
assets. It embeds CSMath and CSUtilities from the pinned CSUtilities
submodule at `07a173b3`, which added only `ObservableList<T>` since 3.8.35.
See the [ACadSharp MIT notice](https://github.com/DomCR/ACadSharp/blob/3a6bc59164f23529a4367a204c22710e821ea4df/LICENSE)
and the [embedded-code MIT notice](https://github.com/DomCR/CSUtilities/blob/07a173b3f40aeb4164cf86e81976ada7f49e5a9b/LICENSE).
Both license texts are byte-identical to those of 3.8.35. The reader ships with
the application, and the [generated third-party notices](RELEASING.md#generated-release-inputs)
contain both of them.

### Qualification of ACadSharp 3.8.60

The update from 3.8.35 was qualified with the unchanged DEV-79 oracles and
the product adapter on identical inputs: seven public DEV-79 files, the
product fixtures, eleven local CAD files, 23 synthetic ASCII DXF probes written
by a separate stdlib script (AC1009 to AC1032, covering MINSERT, the dimension
kinds except arc length, the known HATCH boundary kinds, splines, bulges,
invalid ELLIPSE ratios and zero scales) and DWG probes written by 3.8.60. The
raw-model dump walks every public property of every runtime type. Its
sensitivity was checked with eight source mutations (HATCH ellipse ratio, HATCH
spline weight, HATCH polyline bulge, SPLINE knot, polyline bulge, ELLIPSE ratio,
INSERT spacing and DIMENSION point), not with every geometry kind or HATCH edge
kind. The comparison preceded the DWG rules for a ratio of 1 and for zero
scales; apart from the library-written probes, no compared DWG input contains
either case.

| Aspect | Result |
| --- | --- |
| DEV-79 audit | All 573 check rows and their measured errors are identical. The recorded status matrix reproduces on both versions with 360 passes and 213 genuine failures. The defects of `Explode`, `ApplyTransform`, `GetTransform` and `PointOnSpline` persist and stay unused. |
| Raw model | Apart from the items below, entities, fields, provenance, order, references and IDs are identical for all inputs. Pre-R13 reader-assigned handles are numbered one lower. |
| Fixed in the library | DWG `MEASUREMENT` is read for zero-filled template sections (an AC1032 file changes from 256 to 1). The spurious DWG TableStyle warning and the DXF VisualStyle dictionary warnings are gone, so five R2000 DXF files change from `Partial` to `Complete`. |
| Regressed, now guarded | A pre-R13 DXF INSERT loses every array group after the first count above one, and a pre-R13 linear DIMENSION loses its extension points. Both were silent. The DXF inspector now supplies these groups and reports repeated ones. DWG ELLIPSE ratios outside (0, 1] and zero DWG INSERT scales, which 3.8.35 rejects with a reader error, pass silently; the adapter reports them as described above. The DWG evidence comes from drawings written by 3.8.60, for zero scales only in R14. |
| Reader limits | The source value behind a replaced DWG ratio is lost, and valid ratios of exactly 1e-12 or 1 are unverified with it. Orphan SPLINE components still throw in the reader. The R12 mesh groups 71 to 74 stay unexposed. With both versions, a pre-R13 INSERT array count of 65536 is reported as an invalid DXF group, while a count of -1 leaves the call as an `OverflowException`. |
| Guards kept | Orphan SPLINE stack-frame match (unchanged method), range exceptions of CIRCLE, ELLIPSE and INSERT as input failures (only CIRCLE still triggers them, the others stay as harmless), DXF checks for INSERT scale and ELLIPSE ratio. The reader's new tolerance for a DXF ellipse ratio a rounding error above 1 does not change product results, because the DXF inspector reports any ratio above 1 as invalid. |

#### Correction: DXF records without subclass markers

This qualification was incomplete, and the raw model row above does not hold for
DXF records without subclass markers. 3.8.35 reads the following probes
correctly. 3.8.60 refuses none of them and only notes unhandled group codes.

- A pre-R13 ARC loses centre, thickness and normal. The adapter takes
  [ARC geometry](#dxf-arc-geometry) from the source record.
- In R13+ drawings without subclass markers, LINE loses both end points, normal
  and thickness; CIRCLE and ARC lose centre, normal and thickness, ARC also its
  angles; INSERT loses insertion point, scale, rotation and normal; ELLIPSE
  loses centre, major axis and parameter range; LWPOLYLINE loses the closed
  flag, elevation, normal and thickness; BLOCK loses its base point. Such
  records are not conformant. SpanDraft does not support them silently: the
  [marker rule](#dxf-subclass-markers) refuses them.

AC1009 probes of LINE, CIRCLE, 2D POLYLINE, BLOCK and a single INSERT without
markers were correct. In a pre-R13 INSERT, the reader drops groups depending on
where an array count above one appears, and subclass markers lose array values;
SpanDraft [places such records from the source or refuses
them](#pre-r13-dxf-insert-and-elevation). The reader ignores group 38 except on
LWPOLYLINE, which the same section covers.

The reader also throws on R13+ POLYLINE vertices without their type marker and
on a repeated POLYLINE type marker; that exception leaves the read call.

Reader runtime and memory were measured in separate cold processes on
Windows x64 with .NET 10.0.15, in alternating order with seven repetitions per
input and five for the largest. The serialization used for the comparison is
excluded. The 3.8.60 values were measured with the adapter before its
corrections and were not repeated.

| Input | Read time 3.8.35 / 3.8.60 | Peak working set increase 3.8.35 / 3.8.60 |
| --- | --- | --- |
| 20 files from 15 to 346 KiB | 132 to 178 / 132 to 183 ms, medians per file at most 2.5 % apart. JIT start dominates; warm reads take 1 to 19 ms. | 17 to 37 / 17 to 33 MiB. Only one file differs by more than 1 MiB (37 / 33 MiB). |
| Synthetic ASCII DXF, 4.3 MiB, about 23,000 entities | 377 / 356 ms | 162 / 142 MiB |
| Synthetic ASCII DXF, 21 MiB, about 104,500 entities | 1.31 / 1.19 s | 525 / 434 MiB |

The spread between repetitions has a median of 3 % of the median time; one
164 ms input reached 19 %. The absolute peak working set of any run was 573 MiB
for 3.8.35 and 482 MiB for 3.8.60. The 21 MiB input raises the peak working set
by about 25 (3.8.35) or 21 (3.8.60) times its size. The 768 MiB and 90 s limits
of the DEV-79 worker bound that investigation only; the product has no runtime
or memory guard. The DEV-79 audit analysis itself is too slow for inputs of
this size and hit the 90 s limit on both versions.

The existing Product test module exercises the product adapter offline. See
the [DEV-79 investigation](../validation/investigations/cad-readers/README.md)
for historical evidence, the [public fixture record](../tests/SpanDraft.Tests/Fixtures/CadImport/README.md)
for DWG generation and independent checks, and the
[DEV-82 product evidence](../validation/investigations/cad-import-dev82/PRODUCT_RESULTS.md)
for the observed acceptance matrix and remaining format and geometry gates. The
[DXF-V2 replay](../validation/investigations/cad-import-dev82/DXF_V2_REPLAY.md)
repeats this evidence on the current section kernel.
