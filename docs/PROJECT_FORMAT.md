# Project files and recovery

## File compatibility

A `.spandraft` file is indented UTF-8 JSON with `format` set to
`SpanDraft.Project`, a `formatVersion`, `document`, `presentation` and
optional `info`. V7 is the only write version. The reader accepts V1–V7.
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
the editor's case-insensitive comparison. An annotation can refer once to
each existing entity. Incomplete support layouts and unstable models
remain persistable.

Opening a file leaves it untouched and migration alone leaves the session
clean. Saving writes V7. An older reader may reject any V7 file. The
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

V1–V4 have one distributed-load `intensity`. The reader uses that value
at both ends. V5 and later write both `startIntensity` and `endIntensity`.
V5 also supports spring entries, moment releases, further segments and
position references. Omitting `momentReleases` means there are none. An omitted
`namingState.nextMomentReleaseNumber` starts at 1.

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
[domain model](DOMAIN.md#materials-and-loads). The system name `g` is
reserved case-insensitively. Historical explicit uses of that name remain
readable with self-weight off and must be renamed before enabling it.
`presentation.selfWeightVisible` defaults to true and affects only
presentation. Annotation offsets are relative device-independent units
keyed by the entity ID, including disabled self-weight. These optional
fields remain readable in V2–V6.

## Bending representation

Each segment states exactly one non-null bending representation. An absent
field and an explicit null are the same.

- `bendingAxis` is `y`, `z`, `u` or `v`. It selects planar bending about
  that axis, which must exist in the definition. It is valid for every
  section, including geometric ones, where it is the planar compatibility
  state.
- `installationAngleRadians` installs the complete geometric section about
  x ([installed geometry](COUPLED_BENDING.md#planar-compatibility-and-axis-conversion)).
  The value is finite and canonical in (−π, π], without negative zero. It
  requires a geometric section, currently a parametric one. The reader
  rejects other values instead of normalizing them.

Both fields, neither field and an angle with a manual section are invalid.

V7 requires `document.mechanics`, `legacyPlanar` or `globalBending`. The
segments must satisfy the
[compatibility rule](AUTOMATIC_BENDING_COMPATIBILITY.md) of that contract;
`globalBending` may mix angles and manual axes. V6 introduced the installation
angle and has no contract field: a chain of planar axes reads as legacy planar,
a chain of angles as global bending, and a mixed chain is invalid. V1–V5 always
read as legacy planar, including geometric sections. Reading never converts an
axis into an installation angle. A new contract field or mechanics requires a
new version because older readers ignore unknown fields.

## Project information

When `info` is present, its trimmed `calculationTitle` is required.
`projectTitle` and `reference` are optional. Optional blank fields are
normalized to null. V3 also requires a nonblank
`author` when `info` exists. Starting with V4 the author is optional,
with blanks read as null. V1 and V2 start with no `info`. Newly created
projects have a calculation title. A legacy project with no information
may retain null, including on a current save, until information is supplied.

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
with V7 writes and V1–V7 reads. The restored project is dirty. A matching
user file makes a slot redundant only after a successful full-content
comparison. Attempts are time-bounded. An unreadable or unreachable
original keeps its candidate.

A setup slot writes envelope `recoveryVersion: 4` with UTC timestamp,
`mechanics` and confirmed, possibly incomplete setup inputs in SI. A
confirmed section has the same representation as in a project; a segment
without a section may omit it. Metadata may be incomplete, including the
title. The reader also accepts V1 and V2 as legacy planar setup, V1 without
the project information fields, and V3 as global bending of geometry only. These slots carry no session or transient input
buffers. Both slot types preserve unresolved legacy materials and the full
snapshot. Restoring a setup uses only its stored inputs.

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

Successful new project creation updates the in-memory remembered author,
including null, and persists it on a best-effort basis. A fresh setup
takes a copy when opened. Windows can suggest the login name if there is
no value. Opening, editing or recovering an existing project does not
update or fill its author. Setup recovery preserves its own author input,
including absence.
