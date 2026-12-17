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

The material files use `formatVersion: 1`. The section library is written
as `formatVersion: 2` and still reads version 1 (see
[Section library format](#section-library-format)). Each file has a required
`entries` array, which may be empty. The libraries have separate codecs and
versions from project files. They use indented UTF-8 JSON, stable string enum values and canonical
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

## Section library format

Version 2 adds own groups, favorites and the kind of the name to the version 1 entries:

```json
{
  "format": "SpanDraft.SectionLibrary",
  "formatVersion": 2,
  "groups": [{ "name": "Wellen" }],
  "entries": [
    {
      "name": "Welle W2",
      "section": { "type": "circle", "diameter": 0.03 },
      "group": "Wellen",
      "favorite": true,
      "isAutomaticName": false
    }
  ]
}
```

The section objects are the version 1 objects, with the original parameters
and manual values only; derived properties are never stored. `groups` is
required and ordered. `group` is optional, `favorite` and `isAutomaticName` are
optional booleans, written for every entry. `isAutomaticName` tells whether the
name was generated from the definition (`true`) or chosen by the user (`false`);
the name stays the unique key either way (see [Naming kind](#naming-kind)).

| Input | Reading |
| --- | --- |
| Valid version 1 file | No own groups, no favorites |
| `group` missing or null | Shape group |
| `favorite` missing | `false`; an explicit `null` or a non-boolean rejects the file |
| `isAutomaticName` missing (version 1 and older version 2 files) | `false`: the name counts as chosen; it is never classified by its text; an explicit `null` or a non-boolean rejects the file |
| Well-formed `group` that names no group | Shape group |
| `group` in another letter case | Normalized to the stored group name |
| `group` that is not a valid name (blank, untrimmed, not text) | File rejected |
| `groups` missing or not an array in version 2 | File rejected |
| Invalid, duplicate or reserved group name | File rejected |
| Unknown `formatVersion` | File rejected |
| Unknown extra JSON fields | Accepted |

**Migration.** Loading a version 1 file never changes it. The first
successful change that alters the library writes version 2 through the usual
atomic write; an operation that leaves the library as it is writes nothing.
A failed write leaves the version 1 file, the published snapshot and the
revision untouched. A corrupt, unsupported or inaccessible file is never
overwritten. **Version 2 files cannot be read by earlier versions of
SpanDraft**: there is no backward-compatible writing mode (see the release
notes).

### Groups and favorites

- Shape groups are derived from the section shape and never stored. Own
  groups are a flat, ordered list; an entry belongs to at most one of them or
  to its shape group. Favorite status and group are independent.
- Entry names are unique in the library and group names in the group list,
  both by `StringComparer.OrdinalIgnoreCase`, independent of the UI language.
  Names are nonblank and trimmed.
- A group name may not equal a shape group, the favorites or project
  snapshot group, or the planned custom group, in German or English, or a
  former label of the manual shape. The list is fixed in code
  (`SectionLibraryGroupNames`), so a file means the same on every machine.
- Empty groups are kept. Groups have no persistent identifier.
- Every stored group reference uses the canonical group name. The model
  enforces this, not only the codec.
- Behavior of metadata: editing geometry, renaming and changing the shape keep
  group and favorite. A duplicate takes the group but not the favorite. A new
  section and a project snapshot saved to the library start in their shape
  group without favorite. Deleting a group returns its members to their shape
  groups and keeps their favorites.

### Identity and equality

Three comparisons are kept apart. Name keys compare case-insensitively.
Definition equality is `ProjectState.SectionContentEquals` alone, without
name, library metadata or installation angle, and without tolerance. Entry
equality compares the exact name, the complete definition, the exact group
name, the favorite flag and the kind of the name, so a change of letter case alone is a change
and so is a change of the kind alone. Definition equality never depends on the kind.
Entries have no identity beyond that: deleting and re-creating an identical
entry gives the same state. Group objects are immutable instances that are
kept across unchanged snapshots; a deleted and later re-created group of the
same name is a different instance.

### Naming kind

An entry is named in exactly one of two ways. The kind travels with the entry through every operation; the project model keeps its
existing representation of it (`SectionDisplayName` null = generated, otherwise chosen), so project format 10 and library format 2 are
unchanged.

| Kind | Library entry | Project segment |
| --- | --- | --- |
| Generated | `isAutomaticName: true`, name = the generated name at the time it was stored | `SectionDisplayName` null, generated with the current display settings |
| Chosen | `isAutomaticName: false` | `SectionDisplayName` = the chosen name |

- **The stored name is the key and stays.** Opening an automatically named entry keeps its stored name while the definition equals the
  stored one (`SectionDefinitionInitialState.StoredAutomaticName`). Language, units and number format never rename an entry, and
  undoing a change of the definition returns to the stored key. A real change of the definition, a form change, or the explicit
  "Automatischen Namen verwenden" generates the name afresh; only then does the new name replace the key on saving.
- **Changes of kind.** Only a text change of the name makes it chosen; opening and confirming the field unchanged does not. History
  restores name and kind together. Group, favorite and group operations keep name and kind. `RenameAsync` makes a different name
  chosen; `ReplaceAsync` and `ReplaceDefinitionAsync` keep the kind of an unchanged name unless the caller states it.
- **Taking over.** A generated entry becomes an unnamed project section (generated with the current settings), a chosen entry carries
  its name. A project snapshot saved to the library, and a duplicate, keep their kind. A duplicate collides with its source by name;
  nothing is suffixed or merged, the user chooses another name or changes the definition.
- **Same name, same definition, other kind.** Saving a project section to the library never changes an existing entry. It reports that
  the existing entry is named the other way and must be edited on purpose.

### Transactions and conflicts

Every mutation of the section library runs in one transaction on a private
working copy: take the write lock, check the expected state, apply the whole
operation, validate the model, write atomically, freeze and publish the copy
with the next revision, release the lock and raise `Changed` once. Conflicts,
validation errors and failed writes discard the copy. An operation whose result
equals the published state commits without a write, a revision or an event; the
conflict check always comes first, so a stale expectation is never an unchanged
operation.

The assignment of a section to a group is decided only by the typed target
(shape group, existing group or new group); a group is created in the same
transaction as the assignment. Expectations are objects, not the revision, so
independent changes to different entries do not block each other and nothing
is merged silently:

| Operation | Expected state |
| --- | --- |
| Change, rename, favorite, delete, assign | The entry as the caller saw it |
| Assign to or duplicate into a group | The same group instance |
| Rename a group | The same group instance |
| Delete a group | The same instance and the same set of member names; geometry and favorite changes of members do not block |
| Move a group | The same order of group instances |

A new group conflicts with any group of the same name, including one created
concurrently.

### Published snapshots

The service publishes frozen libraries only: the entry and group lists are
read-only views and the mutating members are internal to the service and
codec. A library created on its own, for the codec or tests, can still be
built. Published snapshots never change; changes are made on a copy that
shares the immutable entries and groups. A library change never alters a
project's section, its installation or any result.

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

## Section library page (editing and selection)

The section library page hosts three things at once: the list, the detail pane and, during an edit session, the integrated editor.
The editor is part of the page (`SectionLibraryViewModel.Editor` and `Session`); it never replaces the page. There is no other
section editor.

- **Layout.** Three columns: list, input mask and detail pane. The detail pane is the reusable `SectionDetailView` over the same
  `SectionLibraryViewModel`, with the same flat `SurfaceSubtle` background in every mode. The mask starts with the form selector
  (profile icon, label, chevron), followed directly by the dimensions, validation and compatibility hints and, only for a library
  entry, "Bibliotheksgruppe" (automatic by shape, own groups, new group). The name is not an input of the mask: it is the header
  of the detail pane. In an edit session the pencil beside it starts the name edit (`EditNameCommand`). While the name is typed,
  "Automatischen Namen verwenden" (always offered) takes the place of the pencil and an apply button the place of the favorite star.
  Field, reset and apply form one name area: Tab and Shift+Tab move between them and the mouse focuses them without ending the edit
  (`SectionDetailView` asks the focus manager for the new owner). Enter in the field or the apply button confirm
  (`CommitNameCommand`, an empty name keeps the edit open with its message and the focus in the field); reset and cancel end the edit
  too. Where the edit was ended on purpose from inside the area the focus returns to the pencil; focus that left the area for another
  control stays there and follows the commit semantics of the editor. Escape cancels only the name edit, wherever the focus is and in
  library and project alike; an open dropdown, popup or dialog takes it first, and without a name edit the context decides (project
  definition: cancel, library: back). A named (individual) section shows its technical designation in a second line. The drawing sits on a
  framed canvas (`CanvasBackground`, `Border`, `RadiusXS`) that has no height of its own; `FitDrawing` fits the inner canvas
  and keeps the drawing between 182 and 220 pt high, so compact shapes do not grow with the pane width.
  Actions by context: library display has star, delete (left), duplicate and edit; the library editor has pencil, star and
  cancel/save at the bottom; the project editor has the pencil and "In Bibliothek speichern" (no star) at the bottom, while cancel
  and "use for section" stay in the window header. A custom section is a compact single column with the same header and action
  bar and no drawing.
- **Project definition.** The segment card and "New section" in the picker open this page for one segment. The setup keeps owning the
  editor (`ProjectSetupViewModel.Definition`, mode `ProjectDefinition`); the page shows it through `SectionDefinitionViewModel.Host`.
  The primary button applies the definition to the segment, saving to the library is an extra action, and selecting a listed section
  takes its values over. A refused takeover leaves the list selection unchanged. The sketch is unrotated and the editor has no angle
  controls; see [installation orientation](#installation-orientation).
- **Session.** One session at a time. While it is open, "New", duplicate, delete, favorite, group moves, drag and drop and sort changes
  are locked; search, group filter and navigation stay available. Leaving (close, selection change, new, back) goes through
  `TryLeaveEditAsync`, which asks for confirmation once and only when the draft really differs from its starting state.
  An external library change never replaces the draft. Saving selects the saved entry; an error or conflict keeps the editor open.
- **Search and filter during a session.** The row of the open draft is the one exception: it stays listed and selected in its
  block, which cannot be collapsed until the session ends. A new or duplicated draft stays at the end of the block it started
  in; an edited entry keeps the block it was selected in, even if an external change removes it from the library. All other
  rows, the hit count and the entry count follow search and group filter and the stored library.
- **Selection and filters.** Saving clears the search text and the group filter only if they would hide the saved entry. Ending
  without a save restores the previous representation, including a project snapshot or a favorite, if the filters still list
  it; otherwise nothing is selected. A selection without a listed row is cleared and does not return later. Moving an entry
  into another group resets no filter.
- **Change of entry.** The first request decides: while the question is open, further ones are ignored, and after it only a
  currently listed row is selected. In a project definition, the second representation of the selected entry (favorite and
  group row) only moves the focus and does not take the values over again. Enter in the search field acts on a hit, never on
  the draft row.
- **Draft state.** One `SectionDefinitionViewModel` serves both modes and keeps one draft per form. The custom name, group target
  and favorite belong to the whole entry; automatic names, dimensions and axis choices belong to their form, and nothing is copied
  between forms. Explicitly taking over a listed definition may set the name. A form switch and a template or preset takeover are one
  history step each.
- **History.** Undo and redo move in order through confirmed values, form, axis configuration, name, group target and favorite.
  Typed text is not a step of its own. It stays with its field of the same form across history steps and form switches, except in a
  form that the step replaces by a template or preset. A confirmation records one step: the state before the confirmed fields
  were typed. Name editing has no global history while the name field is active.
- **Confirmation.** Several typed dimensions of the active form are validated and confirmed together as one set, on apply, Enter or
  leaving a field. An invalid set confirms nothing. Typed text in an inactive form or a hidden manual axis field does not block.
- **Save paths.** New or duplicate: `AddAsync(name, section, target, isFavorite, isAutomaticName)`. Full edit: `ReplaceAsync(original, name, section, target, isFavorite, isAutomaticName)`.
  `SaveSectionAsync` keeps its signature for older callers.
- **Error display.** Validity is immediate; a visible error appears after a 500 ms typing pause or when the field is left
  (`SectionDefinitionViewModel.ErrorRevealDelay`, injectable `TimeProvider`). A shown error stays while the text is invalid and
  disappears as soon as it is valid. A form switch, history step, template takeover or cancel discards a scheduled reveal. A name
  already used by another library entry blocks saving at once. Its message follows the same rule: after the typing pause while a
  value or the name is typed, and at once after every finished action (confirmed value, form change, name confirmed or reset, history
  step, a duplicate that opens with its source's name); it disappears as soon as the name is free.
- **Preview.** While values are invalid the sketch and values show the last valid state of the active form, never that of another
  form. The automatic name (and the technical designation of a chosen name) describes that same state, never the invalid text. A form that was never valid shows its template or partial sketch without values; manual values have no sketch.
- **Selection mode.** Opened for a segment: "Im Projekt" lists project snapshots (never in the management mode), marked "aktuelle
  Definition". A library entry says "Abweichende Definition" when a snapshot has the same stored name (ordinal, case-sensitive) and
  another definition; a label generated for an unnamed snapshot is display only and never counts. Snapshots have no star, menu or
  actions; library entries keep star and menu. Adoption checks that the shown entry is still the published instance.
- **Picker dropdown.** Im Projekt / Favoriten / Meine Querschnitte, each entry once. A library entry is hidden when any project
  snapshot has the same stored name (ordinal, case-sensitive) and exactly the same definition. A snapshot without a stored name hides
  no entry: its generated label is display only. A library entry with the same stored name and another definition stays and says
  "Abweichende Definition". The values are two lines (I, W) of one axis: y, otherwise the first of z, u, v.

### Installation orientation

The installation is set on the segment card. When the editor applies a geometric section to a segment with coupled bending, it derives
the installation with the same rules as the section picker (`InstallationSelection.Compatible`):

- the opened form keeps its exact installation while that stays compatible with the other segments;
- another form starts from the standard orientation;
- an incompatible standard or opened orientation is replaced by a deterministic compatible one, and the editor announces that before
  applying;
- without a compatible orientation, or with manual values next to a coupled section, applying is blocked with its reason.

The other segments are never rotated. Saving the definition to the library does not depend on this and stores no installation.
