# Material and section libraries

Desktop owns the material and section libraries. The built-in material
catalog is a read-only embedded JSON resource. User materials and user
section presets have separate files. The built-in and user material
namespaces are independent and can contain the same name.

## Entry identity and project snapshots

Start and Edit open libraries in management mode. Opening a library
from a segment picker also enables selection for that segment. A library
write never updates a project copy. Applying a selection is a separate
action. The original segment retains its installation when compatible.
An incompatible geometric preset can be configured explicitly before
applying it. Cancelling leaves the segment unchanged.

A picker or library captures definitions from the calling workspace.
An open draft takes precedence over its committed document. Entries group
exactly equal definitions across segments and retain the segment IDs for
usage labels. A section's custom name participates in this comparison.
Its installation and the segment's chosen axis do not. The picker derives
the ranges of second moments and section moduli from the definition axes,
including both sides of each section modulus. Display rounding has no
role in grouping. Material source and category filters intersect with
the search, which includes alternative standards.

The selected material row controls the detail pane. The current definition
marker follows the target segment until the user applies a selection.
Selecting an existing definition returns to the target segment. The
pencil on that segment edits its local copy. Canceling creation from a
selection library returns to the selection. The segment dialog commits the draft as a unit. Editing a
user entry, duplicating it or saving a project definition targets the
shared library. Management mode has no target segment, even when the
calling workspace supplies project definitions.

New definitions in a picker or selection library start locally. Writing them to a library
requires an explicit action. Local creation works even if the user
library is unavailable. Each candidate must meet the applicable bending
or material requirements. Missing lengths or unrelated position conflicts
do not block a definition change.

An entry has no persistent technical ID. Its trimmed, nonblank name is
unique within its library using ordinal case-insensitive comparison.
Renaming an entry changes its key. Replacement preserves its list position.
The project takes an independent snapshot. A section preset can also supply
the initial section display name. Its selected manual bending axis or geometric installation belongs to
the project, not the original section geometry stored in the preset. See the [project format](PROJECT_FORMAT.md#project-snapshots)
for snapshot persistence and the [domain model](DOMAIN.md#cross-section-definitions-and-axis-selection)
for section and axis properties.

A material duplicate compares the complete normalized snapshot, including
note translations, case-sensitive text, ordered alternative standards and
exact SI values. The duplicate check is separate from the library's name
key. A same-name entry with different content requires explicit replacement
or a different name. Direct selection into a project keeps all note
translations. Copying a note into the user material library as editable
text uses the visible translation as its default. In the project editor,
leaving the visible text unchanged preserves the translations. Editing it
creates user text with one language and clearing it removes the note.
Confirmed library edits are independent of the project draft and survive
its cancellation.

## File contracts

User files are relative to the [local data area](DESKTOP.md#local-data-area).

| Source | File | `format` |
| --- | --- | --- |
| User materials | `material-library.json` | `SpanDraft.MaterialLibrary` |
| User section presets | `section-library.json` | `SpanDraft.SectionLibrary` |
| Built-in materials | Embedded catalog | `SpanDraft.MaterialCatalog` |

Each file uses `formatVersion: 1` and a required `entries` array, which may
be empty. The libraries have separate codecs and versions from project
files. They use indented UTF-8 JSON, stable string enum values and canonical
SI numbers. Unknown extra fields are accepted. Missing or null optional
material values remain unknown. Required fields, finite values, unique
properties and entry names, supported formats, versions and types, and valid
domain objects are checked. A bad entry rejects the complete file with
`LibraryFormatException`.

A note has a nonblank `default` and optional `translations`. Older records
with no note remain valid. Material strength type `re` or `rp02` is required
in the built-in catalog and for a new or replaced user entry. A historical
missing or null type remains unresolved. A full library write may carry
an unchanged unresolved entry forward when it matches the existing file.
Editing an unresolved entry requires choosing the type.

Parametric presets store the shape and original dimensions, including
independent radii. Manual presets store the supplied table values.
The geometry kernel recomputes derived properties. Writes normalize
legacy section objects to canonical parametric or manual definitions.

## Shared updates and failures

One service per library owns the shared snapshot within a Primary. Windows
may edit the same library independently. The service checks each mutation
against the current contents, including the expected original entry on
replace or remove and any new or renamed key. Missing or changed originals
and occupied target names report conflicts. A fresh read after a conflict
can be used to retry. Unrelated edits can coexist. A candidate is written
atomically before it is published to the other windows.

A missing user file loads as an empty library and is created on first
successful write. A corrupt, unsupported or inaccessible file remains
unmodified. The affected service reports its error and rejects mutations
until a successful reload. The store revalidates an existing target
before a write, even from a newly created service. A failed write leaves
the previous snapshot in place. There is no automatic reset or partial
import of a corrupt file.

Built-in entries are curated SpanDraft reference values checked against
public technical information. The catalog carries individual verified
properties and does not import third-party tables or prose. Synthetic
fixtures belong in tests.
