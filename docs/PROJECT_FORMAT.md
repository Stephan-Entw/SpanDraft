# Project files and recovery

## File compatibility

A `.spandraft` file is indented UTF-8 JSON with `format` set to
`SpanDraft.Project`, a `formatVersion`, `document`, `presentation` and
optional `info`. V11 is the only write version. The reader accepts V1–V11.
Each element of a contour stands on one line without white space.
The desktop save operation adds the extension if absent, ignoring case.
Writes use LF on every platform and are deterministic for the same content.
The reader accepts CRLF and other JSON whitespace. Physical quantities are
numbers in the [canonical SI units](DOMAIN.md#coordinates-and-units).
String values identify types and axes. DTOs and codec tests define the
field layout.

Unsupported versions, missing required values, duplicate JSON properties,
nonfinite numbers, unsupported types and invalid domain data produce
`ProjectFormatException`. A newer version sets `IsNewerVersion` for a
specific desktop message. Unknown additional fields are ignored. The
reader does not repair invalid data. Entity IDs are nonempty and unique
within the project. Entity names are nonblank, trimmed and unique under
the editor's case-insensitive comparison. The reader does not enforce the
editor's three-character identifier limit: historical long names stay
readable and are resolved before editing, see
[DESKTOP.md](DESKTOP.md#entity-identifiers-and-notes). An annotation can refer once to
each existing entity. Incomplete support layouts and unstable models
remain persistable.

Opening a file leaves it untouched. Automatic format migration alone leaves
the session clean. Confirmed identifier resolution makes the session dirty
without creating an Undo entry. Saving writes V11. Older versions cannot open V11 files. The
document stores unrounded inputs, entity identity and order, naming state,
project metadata and presentation. Analysis results, savepoint and revision
history, file path and transient UI state are rebuilt or omitted. Opening
starts a fresh history and calculates from the loaded inputs.

## Project snapshots

Material and section definitions are self-contained snapshots. A library
or external source is unnecessary for opening, analyzing or saving a file.
The format carries the material data and section definition without library
keys or provenance identifiers.

The material record contains its name, Young's modulus, strength value,
optional type `re` or `rp02`, category and optional metadata. Missing
density or Poisson's ratio stays unknown. Historical files with no category
use `Other`, with no material number use null, and with no alternative
standards use an empty list. A missing strength type stays unresolved.
Public saves and new report output require the type to be resolved. Private
recovery can carry an unresolved type. The optional `note` object uses a
nonblank `default` and optional `translations`. Older files retain the
absence of a note. Nothing is completed from the current catalog.

Parametric sections store only their type and original dimensions, including
independent radii. The reader recomputes properties with the geometry
kernel. Manual sections store A and the entered axes with I and W, in
canonical axis order. Each segment stores its
[bending representation](#bending-representation) separately. An optional trimmed
section display name stays with the confirmed snapshot. A missing name
uses the localized automatic name.

V1 migrates rectangular, rectangular hollow, circular and circular hollow
sections to their parametric equivalents, with outer radius zero for
rectangular tubes. Its `custom` section becomes a manual definition using the
original A, I and W. V1 uses Y and leaves density and Poisson's ratio
unknown. The migration preserves mechanical properties. Writing a legacy
Core section uses the same canonical definitions.

## Segments, supports and loads

The first segment is stored in the document's `length`, `material`,
`section`, bending representation and optional `segmentId` and
`sectionDisplayName`. Further segments use `furtherSegments` with the same content and optional
`id`. Segment lengths are positive and add to the total beam length.
Absent IDs are allocated on read. Explicit IDs must be nonempty and unique.
Early V5 files may use strictly increasing interior `start` values for all
further segments and a total beam length in `length`. The reader derives
segment lengths for that form. Mixing the two segment representations is
invalid.

Each position uses either a beam-relative SI coordinate or a
`positionRef`. The reference carries the segment ID and either an
`offset` from its start or `atEnd: true`. This applies independently to
both ends of a distributed load. Unknown IDs, out-of-range offsets and
ambiguous position forms are invalid. Referenced positions are resolved
from segment lengths. Their resolved coordinates are derived.

Segment boundaries and the beam length are decimal sums of the entered
lengths. SpanDraft 1.2.0 used binary sums and could store one as a
beam-relative position in V5, a rounding unit beside the decimal sum and
possibly outside the beam. The V5 reader moves a position that equals such a
former boundary exactly to the current one. It keeps every other position
and applies no tolerance.

V1–V4 have one distributed-load `intensity`. The reader uses that value
at both ends. V5 and later write both `startIntensity` and `endIntensity`.
V5 also supports spring entries, moment releases, further segments and
position references. Omitting `momentReleases` means there are none. An omitted
`namingState.nextMomentReleaseNumber` starts at 1.

V9 adds an optional `note` string to every support, point load,
distributed load and moment release. A note is plain text with LF line
breaks. Null, empty and whitespace-only notes mean no note and are not
written. A `note` that is not a string or null is invalid. Notes are
metadata: they never enter the mechanical model. Self-weight has no note.
V1–V8 have no notes; their entity types stay unchanged.

Spring entries use `translationalStiffness` or `rotationalStiffness`.
A rotational entry can also carry `rigidTranslation: true`. A pure
translational spring and a pure rotational spring can share a position
as separate editable entities. Desktop combines their contributions for
Core. Other coincident editor supports are invalid. Older V5 entries with
both stiffnesses split deterministically on read. The translational entry
keeps its identity and name, and the rotational entry gets the next
available name and a derived unique ID. The [domain model](DOMAIN.md)
defines the mechanical validity rules.

Self-weight stores only the optional `selfWeight` entity ID and enabled
flag. A missing entry means off. Deactivating retains the ID. Active
self-weight derives one load per segment according to the
[domain model](DOMAIN.md#materials-and-loads). Derived names are not
stored. A user entity named `g` or `G` conflicts with active self-weight;
such a file is invalid, and the name remains readable with self-weight off.
Names such as `g1` decode unchanged in every version; the editor's wider
reservation and its rename dialog are described in
[DESKTOP.md](DESKTOP.md#entity-identifiers-and-notes).
`presentation.selfWeightVisible` defaults to true and affects only
presentation. Annotation offsets are relative device-independent units
keyed by the entity ID, including disabled self-weight. These optional
fields remain readable in V2–V6.

## Contour sections

V11 adds the section type `contour`. It holds the finished geometry and
nothing about its origin: no drawing, import setting, repair or derived
property. Projects, section libraries from version 3 and setup recovery from
version 6 share this description. Earlier versions of all three reject the
type, because no such file was ever written with it.

`geometry` has an `outer` boundary and optional `holes`. A boundary has a
`start` point and its `elements` in order. Each element runs from the end of
the one before it to its `end`, and the last one returns to the start. Points
are `[y, z]` in metres. An element is a line, or with a `center` and a
`direction` (`clockwise` or `counterclockwise`) a circular arc. An arc whose
end is its start is a full circle.

The two ends of an arc can differ in their distance from the centre by
rounding. The radius is the distance of the start, or of the end with
`radiusFrom: "end"`, as for an arc that was mirrored. Coordinates are written
in the shortest form that reads back to the same number. Reading therefore
gives exactly the definition that was written, and the
[comparison of definitions](DESKTOP.md#contour-sections) needs no tolerance.
Incomplete or contradictory elements and boundaries that the Core does not
accept are invalid.

## Bending representation

V8 and later have one document mechanics contract: global bending. Each geometric
segment states an `installation` object with both `quarterTurns` (0–3)
and `offsetRadians` (a finite dyadic offset in (−π, π) with no negative
zero). Each manual segment states an available `bendingAxis`. These choices
are mutually exclusive. The documents of V8 and later and their segments reject historical
`mechanics` and `installationAngleRadians` fields. The installed angle
and compatibility rules are defined in [COUPLED_BENDING.md](COUPLED_BENDING.md)
and [DOMAIN.md](DOMAIN.md#segment-bending).

Historical files are validated according to their original versions before
migration. V1–V5 describe planar axes. V6 has one representation per
segment and requires a homogeneous chain. V7 requires its original
`document.mechanics` discriminator and validates compatibility under
that contract. Migration preserves manual axes and already installed
orientations. A historical geometric axis becomes the exact installation
that aligns its positive transverse side with global +z. The reader
preserves the selected inertia bits within the same representation; a
historical profile normalized to contour geometry follows the existing
[geometry contract](DOMAIN.md#cross-section-geometry). The entire converted
chain is validated before it enters the editor. Mechanical equivalence does
not imply bitwise identical numerical results or identical acceptance decisions
between legacy and global paths. See [migration comparison](SOLVER.md#migration-comparison).
The exact parts, not the rounded angle display, enter content and mechanical
comparison, history and recovery.

## Project information

V10 and V11 retain the V9 document structure and V2 presentation. The four fields
`calculationTitle`, `projectTitle`, `reference` and `author` are independently
optional. Trim each field and treat blanks as null. Omit `info` when all
fields are absent. File and report title fallbacks never become project data.
V1 and V2 have no information. When `info` exists, V3 requires a title
and author and V4 through V9 require a title.

## Recovery

Recovery is private local storage for confirmed unsaved work. It never
writes the user project file. A workspace has at most one active context,
for a dirty project or a Create Setup draft. Idle Start has no slot.
Edit Setup uses the project context. Publication is best effort and can
lag the editor. An ordinary write failure is reported and does not freeze
editing. If a cancelled close or discard cannot restore protection that
it already lifted, the workspace enters a faulted state and blocks edits
until protection is restored or the work is left safely.

Slots live at `Recovery/project-{RecoveryId}.json` and
`Recovery/setup-{RecoveryId}.json` in the
[local data area](DESKTOP.md#local-data-area). An ID is a lowercase GUID
without separators. Discovery accepts these names and the historical
single slots `recovery.json` and `setup-recovery.json` at the data root.
The legacy files migrate on restore. Discard moves a slot to
`Recovery/Discarded/` under a unique name. A failed discard leaves it
available. A discarded slot does not reappear in discovery.

A project slot uses envelope `recoveryVersion: 1`, UTC `writtenAtUtc`
and optional original path. Its embedded project uses the project codec,
with V11 writes and V1–V11 reads. The restored project is dirty. A matching
user file makes a slot redundant only after a successful full-content
comparison. Attempts are time-bounded. An unreadable or unreachable
original keeps its candidate.

A setup slot writes envelope `recoveryVersion: 6` with UTC timestamp
and confirmed, possibly incomplete inputs in SI. Confirmed sections use
the current project bending representation. A segment without a section
may omit it or retain its installed orientation. Metadata may be incomplete.
Versions 1–4 retain their historical rules and migrate on restore. V1 omits
project information, V1 and V2 describe planar setup, V3 is geometric
installed setup, and V4 carries the historical mechanics discriminator.
V5 has the current structure without contour sections.
Both slot types preserve unresolved material strength types. Setup slots
contain confirmed inputs, without session or transient input buffers.

Successful creation carries forward the draft's ID and publishes the
project slot before removing the setup slot. A valid project slot with the
same ID supersedes the setup slot after interruption. Retain the project
slot until a superseded setup remnant has been removed so the draft cannot
resurface. When restoring a draft that shares an ID with a damaged project
slot, give the draft a new ID. Cancelled or failed creation leaves the draft
recoverable. Normal cleanup or a confirmed discard ends active protection.

Ordinary candidates stay available in the Recovery Center without blocking
application startup. A damaged slot is marked unreadable. If the recovery
area itself cannot be read, startup requires a retry or exit decision.
For variants of one original, the catalog prefers the newest UTC timestamp,
then an identified slot before a legacy slot on a tie, then slot ID order.
Only the preferred candidate can claim the original path. Other variants
restore detached and retain the original path only as recovery provenance.
They require Save As. A successor protects the original path when the
preferred candidate is discarded. A restore that fails before commit
releases the claim and leaves the candidate available. A valid candidate with an
unresolvable original stays available without a path claim. Open and Save
As re-evaluate resolution before arbitration.

## Remembered author

Local settings write V4 with optional `lastAuthor` and read V1–V4.
V1 and V2 have no remembered author. V3 and later also accept the
historical `defaultAuthor` spelling when `lastAuthor` is absent.
A present `lastAuthor` takes precedence even if null. Blank values are
normalized to null.

Only opening the information dialog in a fresh setup before explicit
acceptance suggests the remembered author or, on Windows, the login
name as fallback. Recovery preserves the original fields. Successful
creation with accepted information remembers the author (including
null) and persists it on a best-effort basis. Creating without information
leaves the preference unchanged.
