# Desktop architecture and interaction

The application host owns process lifetime, activation and workspace
coordination. Settings, recent projects, the [libraries](LIBRARIES.md),
project path ownership and the recovery catalog are shared within the
Primary. Each workspace owns its window, at most one project session, setup
and editor drafts, undo/redo, analysis results, report output and recovery
context. A setup view can edit an existing session without replacing it.

There is at most one reusable Start workspace. New, Open, example activation
and recovery can reuse an available Start workspace or open a separate
window. Existing work stays in its own workspace. Duplicate opens activate
the already open project. Application-wide dialogs such as Settings, About
and What's New have one instance per kind. Asking again activates the
existing dialog with its current owner. A modal dialog blocks only that
owner, so other workspaces stay usable. Project-specific dialogs belong
to their workspace.

On macOS the menu lives in the system menu bar and the window shows no menu
row. The system menu is mirrored from the window's in-window menu, which
remains the only definition of commands, states and gestures. Settings,
About and Quit move to the application menu, and a Window menu lists the
open workspaces. Entries are disabled while the shell is blocked. Undo and
Redo act on a focused editable input instead of the model. Only a real
desktop session uses the system menu; tests and tools keep the in-window
menu.

On Windows the menu lives in the title bar, one 38 px row with the
application icon, the same in-window menu, the centered document name and
the caption buttons that Avalonia draws for the extended client area. The
rest of the row moves the window. The recovery notice and the editor
overlay start below it; the overlay disables the menu but not the window
controls. Only a real desktop session uses this title bar, including the
screenshot tool; tests keep the menu row. Linux keeps the system title bar
and the menu row.

## Editing a project

Creation keeps the segment cards over Start. Editing an existing beam
uses the docked editor.
The underlying editor stays mounted with input disabled. The dock uses
the model panel's row template with the draft as its source. Segment IDs
identify the edit target across insertions and library visits.
Length fields retain their
buffers across navigation. The proposed chain uses current inputs and
exact SI values. Each binary64 boundary must be finite and strictly
greater than the preceding boundary. An unknown length makes downstream
ranges and the total unknown. Apply validates the complete chain against
the [position contract](DOMAIN.md#segments-and-position-references).
Conflicts identify affected objects and block the change.

The material list shows project snapshots first. The user's and built-in
materials share collapsible category groups; a collapsed group shows its
count. A search keeps every group with a match open without changing the
stored state, which lasts as long as the view. A material that is not visible
is never selected, and a group header is never a selection.

Material editing and File → Project information share an in-window form.
The form disables the owning workspace and its menu. The page it was
opened from stays visible behind it: the material list, or the segment
cards when a card opens the form. Opening it from a card does not change
the setup page; the setup tracks the open form itself, so input buffers
survive. The section editor uses a full page. Returning to a segment restores
the invoking field and the scroll offset.

Accepting project information during
setup changes the draft. In the main editor it commits a metadata revision
without analysis. Applying an edited setup commits its mechanics and
information together. Cancelling leaves the revision and redo history
intact. See [optional fields](PROJECT_FORMAT.md#project-information).

Creating a report first asks for the same four fields in a sheet over the
editor. All four are optional.
Confirming commits one metadata revision if anything changed and opens the
report preview; cancelling leaves the project unchanged.

The [libraries](LIBRARIES.md#entry-identity-and-project-snapshots) can
temporarily cover Start, the beam editor or segment setup. The owner
retains its recovery context. The visible page owns keyboard history.
A covered Start window is unavailable for routing open requests.

## Installed geometry

New projects use global bending. The type of each section decides its
representation: geometric sections have a segment-specific angle in degrees
with global y/z properties, manual sections a tabulated axis. The section
selection allows only choices that are
[compatible](DOMAIN.md#segment-bending) with the other segments.
Selecting a section of the same profile form retains the segment's exact
installation if it is compatible. Otherwise, and for a different profile form,
the section starts at zero degrees, or aligned with the first principal axis if
manual sections preclude that.
Section presets contain the original
geometry. The section dialog shows a dimensioned unrotated definition and,
for geometric profiles with relevant orientation, a separate undimensioned
installed preview with fixed global axes through the centroid. Segment cards
offer the orientations that look different. The
[symmetry of the shape](#rotational-symmetry) decides that, never its kind,
so an imported profile gets the same choice as the form it has the shape of. Round
bars and concentric round tubes omit the orientation controls; squares retain them.
The cards retain the exact stored installation, show it by the orientation that
looks the same, and preview custom angles inline. Creation embeds the same
segment editor in each card that the model panel uses for the selected segment.
Shapes that a quarter turn keeps offer a diagonal preset. Sections with principal
axes U and V expose them, except where a quarter turn keeps the shape and other
orientations are allowed: there only rounded coordinates give these axes a direction.
A custom angle remains exact until explicitly changed. The angle slider offers whole
degrees and the exact principal axis presets; the input field accepts any angle.
Manual profiles expose only their tabulated axes.
All orientation changes belong to the segment draft and apply with it.

Compatibility is evaluated against the other confirmed segments, including
partial setup. An incompatible manual choice cannot be confirmed beside coupled
geometry. With manual sections present, anisotropic shapes are restricted to
their decoupled orientations; no other angle can be applied. Isotropic canonical
tensors allow free rotation. Existing compatible
orientations are preserved, including exact installation parts, when no angle
edit was made. A complete angle-slider interaction is one local history edit;
confirmation applies the section atomically. Replacement, undo and redo evaluate
the prospective chain rather than retaining stale compatibility flags.

Opening a historical planar project automatically migrates its geometric
sections to the global model using the
[planar conversion rule](COUPLED_BENDING.md#planar-compatibility-and-axis-conversion).
Manual sections retain their selected tabulated axis. The planar reference
path is internal.

After a successful [global bending analysis](ANALYSIS.md), the result selector
offers vertical (x–z), lateral (x–y) and resultant diagrams. Vertical is the
default. Switching changes the diagram and probe presentation without solving
again, dirtying the project or adding history. The internal planar analysis
keeps the vertical view.

A shear or moment diagram uses a compact message without extremum labels when
the corresponding resultant certificate has a zero upper bound, or when all
coefficient intervals of the selected directional field are exactly zero in
every event piece. Otherwise the ordinary diagram and marker rules apply even
if the nominal field vanishes.

The overview is independent of the selected diagram. It shows the nominal
global resultant maxima for deflection and moment together with the stress
and safety factor of the safety-governing segment. For multiple segments,
the indicators identify that segment and the initially collapsed list shows
the others in beam order. If all segments are stress-free, the indicators
omit the designation and the list includes every segment. Reactions and
moment-release results start expanded. Each group retains its expansion
state in the view across recalculations and display changes. A proved stress-free
segment shows zero stress and infinite safety factor. With sufficient local
relative accuracy the rows show nominal stress and the conservative factor.
With insufficient local accuracy the rows show the certified stress upper
limit (≤) and safety lower limit (≥), rounded outward. A saturated or subnormal finite
factor also appears as a lower limit. The limit rows have localized tooltips.
See [ENGINEERING.md](ENGINEERING.md) for the numerical and display rules.
Reactions are grouped by station with signed Rx/Ry/Rz and My/Mz, distinguishing
absent from present zero. The moment table is conditional on modeled moment
reaction capability. No shared station reaction is allocated to individual
coincident supports.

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

### Contour sections

A finished contour is a geometric section like a parametric shape and never a
custom one. It is drawn, compared, installed, calculated and reported from
its `ContourSectionDefinition` alone, without the CAD import. `SectionForms`
is the one classification of definitions by form. A contour has its own group,
filter and icon, but it is not a form that can be chosen for input. The editor
states the form, keeps the geometry as part of the draft and of its history,
and does not offer the generated designation, which states the outer
dimensions, as a name.

The drawing of a contour shows its width and height, never thicknesses or radii: a
free contour does not define them. They are measured between the outermost points of
the outer contour and are results, so rounding is not marked with ≈.

Library, editor, CAD import and report share one dimensioned drawing. The height
stands on the left with the flange or leg thickness between it and the profile, the
width below with the web thickness of a channel or the wall of a rectangular tube
between it and the profile. Captions of outer dimensions stand above their line,
beside the profile where the extension lines leave no room. The radius of an open
section and the web of I and T sections are dimensioned inside the profile, clear of
the axes. Only a parametric T section carries its width above the flange. The report
draws the principal axes of an angle alone, the application both axis pairs.

Two contours are the same definition only if their stored elements are equal:
order, points, arc centres, directions and the point that fixes the radius of
each arc. There is no tolerance and no search for similar shapes, so the same
profile drawn elsewhere is another definition. Another contour starts at 0°.
Choosing the same definition again, renaming it or importing its geometry again
keeps the installation if it is compatible.

Next to a manual section only decoupled installations are possible, so a
geometric section may have to be installed differently than expected, which is
as before or at 0° for a new one. Such an adjustment is never silent. The quick
choice, the library selection and the editor announce it with both angles before
the choice, and the segment card states it until the section is turned or
replaced.

### Importing a CAD section

The import is a page of the project window. It returns a finished contour and
the file name as a proposed name, and changes neither project nor library.
It covers the page that asked for a section. That page stays mounted, so
applying or cancelling leads back to exactly its state and focus. The file is
chosen first; cancelling that choice changes nothing. The name of the open file
stands at the right end of the status bar.

The window has one menu, and it shows what the open page offers. While the
import is open its entries take the place of those for projects, libraries and
editor panels: another drawing, undo and redo of the drawing, reset, selection,
zoom and the diagnosis. Quit, settings and help stay. The usual keys act on the
open page.

Cancelling or opening another drawing asks only if corrections or a changed
orientation would be lost. Closing the window and quitting ask the common
question about unsaved drafts, which then names the drawing. A system shutdown
never asks.

The quick choice of a segment offers the import beside a new section and the
library. The imported section opens in the project section editor, and the
segment changes only when that editor is confirmed. The library stays unchanged.

"New cross-section" in the library starts a draft with the imported section.
It counts as unsaved work, because nothing else holds the section. "Import
geometry again" in the editor replaces the geometry of a contour as one step
of the draft history. Name, group, favorite flag and installation stay, the
latter if it is compatible.

### PDF report

After a successful analysis with confirmed material strength types, the PDF
report freezes the current analysis and display settings. It shows the three vertical x–z diagrams regardless of
the selected editor tab, nominal resultant maxima with their witness
positions, and a paginated table with each segment's stress and safety factor
as shown in the overview. The report lists signed reaction components and
shows installed A, Iy, Iz and Iyz, with a dimensioned definition sketch and
an additional installed orientation sketch where orientation matters. Manual
sections retain their selected I and W and have no fictitious drawing. The
three report diagram areas remain even for exact zero fields; they do not
use the editor's compact zero message. The segment table can span pages with
repeated headings; section details do not repeat its stress/safety pairs.
Localized model notes explain the vertical-only diagrams, resultant indicators,
manual idealization and applicable boundary assumptions and marked limits.
Preview, export and Windows printing use the same
snapshot without solving again or modifying the project.

Optional object notes appear beneath their model-input rows for supports,
springs, point forces, point moments, distributed loads and moment releases.
They use the full table width and continue across columns or pages when needed.
Each new report preview includes complete notes by default, independently of
the tooltip preview limit. The preview option selects the same variant for
preview, PDF export and Windows printing. Switching variants preserves the
frozen report snapshot and does not modify the project or recalculate it.
Object notes use IBM Plex Sans and available system fonts. Characters that
cannot be displayed are represented by their Unicode code points, and the
preview shows a non-blocking notice when replacements occur. The stored note
remains unchanged.

## Self-weight and reserved names

Self-weight is one global persistent entity: its ID, activation,
visibility and annotation offset belong to the whole beam. Each segment
contributes one calculated distributed load. Its display name follows the
current segment order: `g` for one segment, `g1`, `g2`, … for several. The
model panel, canvas, flyout and PDF report use the same names. The flyout
is global: it lists the intensity, area and density of each segment, and
its visibility and delete actions apply to the entire beam.

User entities may not use `g`, `G` or a lowercase `g` followed only by
digits (`g0`, `g1`, `g01`, …); `G1`, `G2`, … remain available.

## Entity identifiers and notes

Every support, spring, point force, point moment, distributed load and
moment release has a mandatory identifier of one to three characters
after trimming, counted as .NET string length. Identifiers are unique
under the case-insensitive comparison and respect the self-weight
reservation. Longer input is rejected, never truncated. Automatic names
(`A`…`ZZZ`, `F1`, `M1`, `q1`, `G1`, …) and their monotonic counters are
unchanged; once a sequence would exceed three characters, the user types a
free identifier. Derived names such as self-weight loads, combined
supports, segments, materials and sections are not limited.

Each of these entities can carry one optional plain-text note owned by the
entity record. Null, empty and whitespace-only notes are the same absent
note; other text is kept with its paragraphs, with line breaks normalized
to LF. Notes are not unique and have no length limit beyond general file
limits. A note never enters the mechanical model: adding, changing or
removing a note, like renaming, is a metadata-only change with an Undo
entry and no analysis. Self-weight loads have no notes.

Project files and recovery snapshots decode historical identifiers
unchanged, including reserved and longer names. Before such a document
becomes an editable session, a dialog owned by the opening workspace lists
each affected entity once with its reason and asks for new identifiers,
prefilled with automatic names that neither consume naming counters nor
collide. A complete previous identifier longer than three characters is
kept losslessly in the entity's note, appended as a separate paragraph to
an existing note; a short reserved name such as `g1` is only replaced. The
complete mapping is validated and applied as one change. Cancelling leaves
the current workspace, the file and the recovery data unchanged. A saved
result reopens without the dialog. Bundled examples must already meet the
current rules; an example that needs resolution is reported as invalid.

A normally opened project with resolved names keeps its file path, is dirty
until saved, has no Undo entry for the resolution, and is scheduled for
recovery at once. A recovery restore resolves names in the Recovery Center
before a target workspace is acquired; the restore keeps its claim, path
ownership and detached semantics and rewrites the adopted slot only after
the restore is committed.

The support, point-load, distributed-load and moment-release flyouts end
with an optional multiline note field directly above their actions. It
starts empty for a new entity and with the stored note for an existing
one, spans the form without widening the flyout, wraps and scrolls only
vertically. Enter adds a line break inside the note and confirms the draft
in every other field; Escape cancels and discards the edited note. The note
is part of the draft: drags, freezes and reference changes keep it, and it
is committed normalized together with all other changes as one Undo entry.
A note-only change never updates the mechanical preview or runs an
analysis.

Notes are shown only on demand, never as rows or labels of their own. The
model panel and the drawing share one passive tooltip presentation: the
full identifier, then the note, at most 300 DIP wide, wrapping inside long
words and keeping paragraphs. It previews at most 12 rendered note lines
and ends in an explicit ellipsis when more follows; the stored note is never
shortened and is always complete in the entity's flyout. A model-panel row
has a tooltip when its identifier is clipped or it has a note; assistive
technology receives the note as the row's help text. Hovering exactly one
entity label in the drawing shows the same tooltip, resolved by entity ID
from the committed document. Only a hover opens it. It exists only while the
editor is neutral and idle, with no probe, gesture, placement, flyout or
selection open, and it ends when the pointer leaves or presses, the window
is deactivated (also while drafts are preserved), the editor becomes busy
or frozen, the drawing is resized, the identifier or note changes, the
entity disappears, or a new scene no longer places that label alone under
the pointer.

The overview tables distinguish each column's natural width from its
minimum content width, the width with every permitted line break; technical
values break only where `TechnicalLineBreaks` allows. Gaps and the minimum
widths of value and text columns are reserved first, then a name receives
its measured width, and a wrapping column wraps before a name is shortened.
Any name, including a valid short identifier, is shortened only when it
does not fit beside those minimum widths. When even the minimum widths do
not fit, all columns share the row in proportion to their needs, gaps
narrower than the row close, and every cell that cannot be shown complete
ends in an explicit ellipsis with its complete value in its tooltip; the
cells return to their own style once the row is wide enough.

## Local data area

The exclusive instance lock (`instance.lock`) and stable instance metadata
(`instance.json`) live in the same local data area as settings, recent
projects, libraries and recovery. One process is elected Primary per area.
Only it uses application data. A Secondary uses the instance metadata and
lock for election and delivery. The operating system releases the lock on
process exit. The Primary creates a missing scope ID atomically under the
lock.

Unpackaged builds use `<LocalApplicationData>/SpanDraft`. On Windows this
includes installer, portable and development builds. Windows MSIX uses
`%LOCALAPPDATA%\Packages\<PackageFamilyName>\LocalCache\Local\SpanDraft`.
The app checks the package family and the redirection target reported by
Windows explicitly. An invalid or unavailable target stops startup. This
keeps MSIX data and Primary separate from unpackaged builds regardless of
installation order or Windows virtualization. Each area retains its own
settings and recovery across restarts. There is no cross-area migration
except for the personal libraries, which belong to the user and have a
[folder of their own](LIBRARIES.md#library-folder).

## Project identity and ownership

Project identity is a canonical path interpreted using the containing
directory's case and name-equivalence rules. Resolve links to existing
files and resolve the real directory for a prospective save target.
Applicable normalization includes canonical Unicode aliases on APFS.
A dangling link or unresolvable directory fails explicitly. Hard links
are outside the identity guarantee.

Within one Primary, a path is free, protected by pending recovery,
reserved for an in-flight open or save, or owned by an open session.
The application arbitrates these states before work starts. Concurrent
opens share the outcome and never create duplicate sessions. Opening
a path owned by a closing workspace or reserved by a save waits for
the outcome and arbitrates again. An open that meets pending recovery
offers the relevant candidate.

Save As reserves a free destination before writing. The previous path
stays owned until the new save commits. A destination owned by another
workspace, reserved or protected by recovery is rejected. Saving to the
session's own identity is a normal save. The target file is replaced
atomically before ownership and the savepoint change. If writing fails,
release the destination and attempt to restore the prior association of
any recovery prepared for that target. A write already underway can finish
after its window is disposed, without transferring ownership.
The [project format](PROJECT_FORMAT.md) defines file contents and recovery
compatibility.

A savepoint identifies a specific revision. Undo can return to that
revision. A new branch with identical content is still unsaved. Saving
advances the savepoint and preserves undo history.

## Activation and help examples

Startup establishes the broker immediately after election and before
settings and UI initialization. Command-line and platform activation feed
the same request flow for activate, open project and open URI.
The same-user broker derives its endpoint from the stable data scope ID.
Delivery checks the scope and protocol version independently of project
file versions.
`Accepted` means the Primary has queued the request and owns its outcome.
`Retry` during startup or quit leaves the request with the Secondary.
It checks election again and can take the request as its own startup
request if it becomes Primary. An unpublished endpoint or instance
record during bootstrap is transient.
A persistently unreachable lock holder or a rejected or incompatible
request ends visibly, without forcing a second Primary.

A queued open stays pending while routing is temporarily blocked.
Application quit pauses acceptance and manages existing requests as part
of shutdown. The Primary owns presenting failures for accepted requests.
[RELEASING.md](RELEASING.md#platform-registration-and-portable-builds)
defines how distributions register file and URI handlers.

The internal route `spandraft://beispiel/<id>` accepts a known bundled
example ID. The route prefix is case-insensitive and the ID is exact.
An unrecognized ID made of ASCII letters, digits or hyphens gets an
unknown-ID error. Extra path components, escapes, a query or a fragment
are invalid. Neither error opens a workspace. A valid example is read
and validated before a target is chosen. It opens as a clean editable
copy with no project-file ownership or recent-project entry. Saving it
requires Save As. The bundled source is never the save target. A downloaded
example file opened as a normal project uses ordinary file ownership.

## Settings and workspace interaction

Application settings patches apply to the latest shared state and retain
fields outside the patch. Before persisting a change, the application
reserves all affected workspaces together and validates the proposed settings
against their current state. It rejects the change if any reservation or
validation fails. An explicit change becomes visible after persistence
succeeds. Numeric presentation updates all workspaces. Interface
language and regional culture are established separately at startup and
stay fixed for the life of the process. Damaged settings can be used with
runtime defaults. An incidental write cannot replace the file. An explicit
replacement first attempts to retain a diagnostic copy.

The sketch is the primary editor and exact numeric entry is available
for geometry and loads. Keep confirmed project state, partial input,
drag previews and derived results separate. The shared commit boundary
decides when to reanalyze. Metadata and presentation changes can belong
to undo history without changing the calculation, and results always
describe confirmed input. [PROJECT_FORMAT.md](PROJECT_FORMAT.md#recovery)
defines the recovery scopes for Create and Edit Setup.

A schematic layout remaps coordinates for readability. Drawing, axes
and hit testing share the same reversible map, which is frozen during
a drag. Grouped load symbols retain the individual editable loads.
Label positions are offsets from automatic anchors, so layout changes
keep labels attached to their objects.

A section form has its own uncommitted inputs, axis, preview and name.
Only the confirmed form enters the snapshot. A new distributed-load
draft lets the end intensity follow the start until edited independently.
For segment-relative positions, changing the reference preserves the
global position and recomputes the displayed offset. The
[domain rules](DOMAIN.md#segments-and-position-references) define what
happens on placement, drag and segment changes.

Opening a report freezes the confirmed project, results and presentation.
Preview, PDF and Windows print use that snapshot while editor inputs
stay separate. [ENGINEERING.md](ENGINEERING.md#number-presentation)
defines numeric presentation.

## Closing, quitting and system shutdown

Close Project, window close and application quit share one workspace close
transaction. Reserve the workspace and path before deciding, prepare
recovery before committing, and restore routing and ownership on
cancellation or failure. A successful save during the decision remains
committed. Close Project returns to Start unless another workspace owns
the Start slot, in which case it closes the window. User close of the last
window also arbitrates application exit and pending requests.

Before deciding whether to save the committed project, ask about all
changed setup and template drafts together. Compare content, including
unconfirmed edits, against the original state. Treat populated restored
creation drafts as unsaved input. Discard takes effect on successful
close only. Cancellation and failed save or recovery preparation keep
the live editors and buffers. Crash recovery covers confirmed creation
values or the committed project. It excludes transient editor buffers.

A busy workspace or a noninterruptible dialog can prevent user quit and
is surfaced to the user. A quit reserves the application, attempts a
recovery checkpoint before prompting and closes workspaces sequentially,
active first, then by registration order. A cancellation or failure stops
the sequence. Previously closed workspaces stay closed. Accepted pending
requests require a discard decision before shutdown commits, and a
cancelled quit resumes routing undecided requests.

System shutdown supersedes user quit. It immediately stops new mutations
and acceptance. It neither prompts nor discards recovery protection.
It starts best-effort checkpoints for eligible workspaces without waiting
for disk I/O. The platform controls when the process exits. Use the
platform window-closing reason to distinguish a macOS user quit from
Windows logoff and operating-system shutdown. Late continuations cannot
publish new decisions for a disposed workspace.

## Icon resources

SVGs in `Assets/Icons/Toolbar`, `Fluent` and `Own` are the design sources.
Run `./scripts/agent icons` to regenerate the native resources and
`./scripts/agent icons --check` to verify them. Toolbar icons use the pinned
SvgToXaml converter; Fluent and Own paths are copied directly.

Monochrome SVGs must contain one `path` in an SVG root with positive unitless
`width` and `height` and a matching `viewBox="0 0 width height"`. The path
must have `d` and an opaque `#RRGGBB` fill. The root may specify `fill="none"`;
`fill-rule` may be `nonzero` or `evenodd` on the root or path, and the path may
include `clip-rule` with either value. No clipping is performed. Other elements
or attributes, including transforms, strokes, styles and opacity, are rejected.
