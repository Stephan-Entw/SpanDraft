# CAD import reader and raw data

`SpanDraft.Import` contains the reader boundary for the UI-free import
pipeline. It builds one fully materialized `RawCadDocument` for one import
session. Later derivation can take the raw document and user decisions as
inputs. The module has no SpanDraft project dependencies.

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
materialization limits apply. Validate peak memory and runtime on representative
large and malformed files, and establish acceptable cancellation behavior,
before exposing the product import to drawing files.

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
conflates, or assigns incorrectly. ASCII pairs, legacy escaped byte codes,
and modern 16-bit binary codes use separate lexical handling. Scoped fields
include header units, DXF spline field presence, the common DIMENSION
measurement, and the two SPATIAL_FILTER matrices. The inspector correlates
records only with evidence from their type, owner, sequence, and unique
handles. Unresolved order or ownership is reported. Source-only graphics are
retained as placeholders rather than silently removed.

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
XRef, overlay and external-dependency flags identify external definitions.
A path on an unflagged block is provenance. A resolved local definition
with contents remains local, while a path without established local contents
leaves the target ambiguous. External links retain their source information
without opening files or network resources.

The DWG reader provides `$INSUNITS` from R2000 onwards. The stored DWG
DIMENSION measurement is consumed internally and discarded by ACadSharp. The
raw adapter records that limitation and leaves the later explicit scale and
reference-measurement paths available. Fit-only SPLINE reconstruction can use
the retained source fit points, degree, available flags, parameterization,
tolerances, tangents and coordinate context. Missing evidence remains missing.
Reconstruction accuracy against the source CAD curve is a separate validation
contract.

## Identity, roles and diagnostics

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

## Dependency and verification

The adapter pins [ACadSharp 3.8.35](https://www.nuget.org/packages/ACadSharp/3.8.35),
commit [90c6f871](https://github.com/DomCR/ACadSharp/tree/90c6f871ff6f37a66170316ebd7a736c1b1ca828).
The package SHA-256 is
`020013744e7415e6d7e244d1b2376be25614b83c2596a0ec3a9056237db759d4`. Its
`net10.0` asset is managed with no transitive NuGet package or native runtime
assets. It embeds CSMath and CSUtilities from the pinned CSUtilities
submodule. See the [ACadSharp MIT notice](https://github.com/DomCR/ACadSharp/blob/90c6f871ff6f37a66170316ebd7a736c1b1ca828/LICENSE)
and the [embedded-code MIT notice](https://github.com/DomCR/CSUtilities/blob/a6505ab24bb45eac91e912179b2049136b7e88af/LICENSE).
Desktop third-party notices follow its shipped runtime dependency graph.
Package inclusion and notices must be verified when the reader is first
bundled for Windows/MSIX and macOS.

The existing Product test module exercises the product adapter offline. See
the [DEV-79 investigation](../validation/investigations/cad-readers/README.md)
for historical evidence, the [public fixture record](../tests/SpanDraft.Tests/Fixtures/CadImport/README.md)
for DWG generation and independent checks, and [DEV-82](https://linear.app/stephan-projects/issue/DEV-82/validierung-des-konturimports-unabhangige-fixtures-und-eigene-cad)
for the independent product acceptance gate by format and geometry scope.
