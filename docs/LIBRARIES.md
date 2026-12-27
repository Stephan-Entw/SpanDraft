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
as `formatVersion: 3` and still reads versions 1 and 2 (see
[Section library format](#section-library-format)). Each file has a required
`entries` array, which may be empty. The libraries have separate codecs and
versions from project files. They use indented UTF-8 JSON, with each
element of a contour on one line without white space, stable string enum values and canonical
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
Contour presets store the finished geometry. The geometry kernel recomputes
derived properties. Writes normalize
legacy section objects to canonical parametric or manual definitions.

## Section library format

Version 2 adds own groups, favorites and the kind of the name to the version 1 entries. Version 3 has the same structure and adds the section type
`contour`, whose geometry is described with the
[project format](PROJECT_FORMAT.md#contour-sections):

```json
{
  "format": "SpanDraft.SectionLibrary",
  "formatVersion": 3,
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

The other section objects are the version 1 objects, with the original parameters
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
| Well-formed `group` that names no group | Read in the shape group and reported for review; changes are blocked until the user confirmed the repair (see [Review of missing groups](#review-of-missing-groups)) |
| `group` in another letter case | Normalized to the stored group name |
| `group` that is not a valid name (blank, untrimmed, not text) | File rejected |
| `groups` missing or not an array from version 2 | File rejected |
| Section type `contour` in version 1 or 2 | File rejected |
| Invalid or duplicate group name | File rejected |
| Reserved group name | Accepted: the reservation is an input rule only |
| Unknown `formatVersion` | File rejected |
| Unknown extra JSON fields | Accepted |

**Migration.** Loading a version 1 or 2 file never changes it. The first
successful change that alters the library writes version 3 through the usual
atomic write; an operation that leaves the library as it is writes nothing.
A failed write leaves the earlier file, the published snapshot and the
revision untouched. A damaged, foreign, newer or inaccessible file is never
overwritten by a change; only an explicit restore or (for a damaged file) an
empty start replaces it, after keeping it as a version (see
[Library files](#library-files)). **Version 3 files cannot be read by earlier versions of
SpanDraft**, up to 2.0: there is no backward-compatible writing mode (see the release
notes).

### Groups and favorites

- Shape groups are derived from the section shape and never stored. Own
  groups are a flat, ordered list; an entry belongs to at most one of them or
  to its shape group. Favorite status and group are independent.
- Entry names are unique in the library and group names in the group list,
  both by `StringComparer.OrdinalIgnoreCase`, independent of the UI language.
  Names are nonblank and trimmed.
- A name the user enters for a new or renamed group may not equal a shape
  group, the favorites or project snapshot group, or the planned custom group,
  in German or English, or a former label of the manual shape
  (`SectionLibraryGroupNames`). The list may grow with new shapes, labels or
  languages. It is an input rule only: reading never depends on it, so a file
  means the same on every machine and in every version, and a stored group
  keeps its name when the list grows.
- The display is separate from the reservation. An own group whose name
  equals a standard label that the current UI shows in the same place (a shape
  group, favorites, the project group, all groups or the automatic group
  choice) is marked as an own group in the list, the group filter, the group
  choice, the move menu, the detail pane and the delete question. Other names,
  reserved ones in another language included, are shown unchanged. The marking
  never changes the stored name and adds no warning.
- Empty groups are kept. Groups have no persistent identifier.
- Every stored group reference uses the canonical group name. The model
  enforces this, not only the codec.
- Behavior of metadata: editing geometry, renaming and changing the shape keep
  group and favorite. A duplicate takes the group but not the favorite. A new
  section and a project snapshot saved to the library start in their shape
  group without favorite. Deleting a group returns its members to their shape
  groups and keeps their favorites.

### Review of missing groups

A section that refers to a group the group list of the file lacks is never
resolved silently. Loading reads the section in its shape group, reports each
missing group with its sections and spellings, and blocks every change of the
library; the file stays untouched. The library page shows the finding with
**Review…**. The review dialog previews the repair: each missing group is
restored at the end of the group list, in the order of its first reference and
in the spelling of that reference, and its sections join it, so no assignment
is lost. Only a confirmed repair writes the file; the unchanged file is kept as
a version first (see [Library files](#library-files)). A review that no longer
matches the library, after a reload or another change, is refused. A restored
group may carry a reserved name; it is stored data, not input.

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

Both services publish frozen libraries only: the entry and group lists are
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
successful write. A failed write leaves the previous snapshot in place.
There is no automatic reset, repair or partial import on load.

### Library files

The material and section library share one file mechanism (`LibraryFile`,
`LibraryVersions`, `LibraryHost`, `LibraryMaintenance`, `LibraryFolder`);
their codecs and models stay separate. No library or project file format
changed for it. The design target is 1,000 entries per library and 100,000
contour elements; the time of a save does not depend on the number of versions.

**Classification.** A file that cannot be used is classified, because each
class has its own way out:

| Class | Meaning | Ways out |
| --- | --- | --- |
| Damaged | Text that is no JSON, or the expected `format` with a missing, invalid or unknown older version or invalid values | Restore the offered version; without an intact version continue with an empty library |
| Foreign format | Well-formed JSON without the expected `format` (another SpanDraft file, the other library, the built-in catalog) | Open the folder; never replaced |
| Newer version | The expected `format` in a higher version | Update SpanDraft; never replaced |
| Access | The file cannot be read (permissions, locks, I/O) | Retry (reload) |

A library in one of these classes can neither be used nor changed until one
of its ways out succeeds. The built-in catalog and the copies stored in
projects are never affected.

**Versions.** Every saved state of a library is kept as a version in
`Backups/<library name>/` next to the library file, including the first save;
an existing library is versioned before its first change. A version is the
complete library file on its own, compressed with GZip; versions of SpanDraft
2.0.0 are uncompressed copies and stay as they are. Both forms share one
numbering, and a restore gives back every byte. The name
`<sequence>_<yyyyMMddTHHmmssfffZ>_<checksum>_<reason>.json.gz` (`.json`
without compression) holds a sequence number, the UTC time, the first 16 hexadecimal digits of the SHA-256 checksum
of the uncompressed content
and the reason (`existing`, `saved`, `repaired`, `restored`, `empty`,
`damaged`). The sequence number orders the versions, also when the clock stands
still or was set back; it is the highest number in the folder plus one, taken
under the writer lock. A version written before the library file was replaced
carries `.pending` before the extension until the replacement is confirmed.
Completed versions are never renamed or changed. Only an immediately repeated
identical state gets no version of its own; a restore always gets one.

**Writes.** The new content is serialized, checked and compressed first, and the
compressed form is unpacked and compared. Every write (change, repair, restore,
empty start) then runs completely
under the exclusive writer lock of the file (`.name.lock`, released by the
operating system when the process ends, also after a crash), so another
SpanDraft process can never come in between:

1. The file must hold exactly the bytes the library read or wrote last, and
   the source of a restore the bytes that were checked; otherwise nothing is
   written. A newer or foreign file is refused for every kind of write.
2. An interrupted write is completed: the newest version, if it is pending and
   holds the library file, is confirmed.
   No version older than the newest is read.
3. The current file is kept as a version unless the newest version holds it
   already; a damaged file is kept with the reason `damaged`.
4. The new content is kept as a pending version, read back and compared.
5. The library file is replaced atomically. This is the moment the state
   changes. A failure up to here leaves the previous file; a pending version
   whose replacement failed is removed only if the file still holds its
   previous content.
6. The folder is synchronized and the pending version is confirmed by renaming
   it. A failure here never undoes the replacement
   and never removes its version: the next write confirms a remaining pending
   version.

A state is never saved without its version: if the folder of versions cannot
be listed or a version cannot be written (no space, no access), the write is
refused and the library stays as it was. Synchronizing the folder narrows what
a power failure can lose; it is no guarantee. A program crash leaves either
the previous or the new file, and from step 4 on the published state is a
complete version. A file changed by someone else refuses the write and marks
the library outdated: it stays readable, refuses changes and offers
**Reload**. Programs that do not take the lock are detected when they changed
the file before the comparison.

**Unconfirmed saves.** A pending version that is not the newest one holding
the library file was never confirmed as published (for example, the process
ended before the replacement). It is kept as a restorable, unconfirmed save
and never removed because it differs from the file.

**Checking versions.** Each version is read and checked completely: its
checksum, its format and its content. It is intact, needs a review (readable,
with findings such as missing section groups), damaged, of a foreign format,
of a newer version, altered (its checksum no longer matches) or inaccessible.
A folder that cannot be listed is told apart from a folder without versions.
Every check reads the file and compares its checksum. Only the check of format
and content is reused while the program runs, for content with the same complete
SHA-256; after a start every version is checked again. With a UI, files are
read, checked and written in the background, and the new state is published on
the UI thread.

**Cleanup.** Of the confirmed intact versions the ten
newest and the newest of each of the last 30 local calendar days are kept;
days after today (a clock set back) are kept as well. The days count from the
last saved state, so a program start alone removes nothing a save would have
kept. Only versions that were
checked completely count. Pending versions, damaged originals, versions that
need a review, invalid versions and files that do not match the naming scheme
are neither counted nor removed. When any version cannot be read, or two carry
the same number, nothing is
removed. No version is removed to make space.

The cleanup is no part of a save. It runs in the background two seconds after
the last one, and after a start for a session that ended before its cleanup.
The program never waits for it at the end; more versions than the
retention keeps are allowed in the meantime. A run

1. ends after listing the folder when even a completely intact set would lose
   no version (`LibraryVersionRetention.MayRemove`);
2. requires an intact library file without open findings and checks every
   version, without the writer lock;
3. takes the writer lock and an exclusive hold on the versions, compares the
   library file and every version byte for byte with what was checked, and only
   then deletes.

The library folder must still be the noted one and carry its identifier: that is
checked at the start, before and after taking the lock, and right before every
removal. Otherwise the run ends and removes nothing more.

A save in the same process, any difference in step 3 or a running restore ends
the run without a further removal; it is repeated later. A restore holds the
versions shared (`.name.restore`) from the opening of the version history or the
restore of an offered version until its end, across processes; the operating
system releases the hold when a process ends. The writer lock stays free while
the user decides.

**Reload.** **Reload** reads the file as it is now and publishes it, also after
a failure or an outdated write. Open editor drafts are not part of the library:
they stay as they are, and their saves are checked against the reloaded state.
Loading never writes, not even a version.

**Damaged or missing file.** Final versions are checked from the newest on until
the first intact one, which is offered; older ones stay unchecked. Pending
versions are checked only when no final version is intact. A damaged file offers the newest confirmed intact
version, else the newest unconfirmed intact save, for a direct restore without
a question. Only when every version could be checked and none is intact, the
page offers to continue with an empty library after a short question; the
damaged file is kept as a version. Versions that cannot be listed or read are
reported as such, and nothing that replaces the file is offered until they
can. A missing file is an empty library; when an intact version exists, the
page offers its restore without writing anything by itself.

**Version history and other files.** The version history appears from the names of
the versions and then checks their contents in the background, the selected
version first. It holds no contents; a version can be chosen after its complete
check and is read and compared again for the restore. It lists every version
with its time, reason, number of entries and status; versions that cannot be
restored, and the version that equals the current file, are dimmed. Restoring
a version over a readable library asks shortly first; the replaced state stays
a version. **Other file…** restores a file from outside after validating it
completely and showing how many entries it holds and whether it needs a
review; an invalid, foreign, newer or missing file, or the library file itself,
is refused with its reason. A restore writes the version or file verbatim, so
its format version stays as kept. It is refused for a newer or foreign library
file, when the library cannot be read (it could not be kept first), and when
the library or the source changed since they were shown. A restored state with
missing groups is reviewed like any other file.

**Reused checks.** `ContourReuse` keeps contours that were read and checked while
the program runs, so a change of a name, group, favorite or order calculates no
geometry. The key is the SHA-256 of the exact JSON text of the geometry: there
is no tolerance and no similar geometry is reused. It is limited, never stored and
can be dropped at any time. JSON structure, names, groups and library rules are
checked every time. Entries are read on several cores above a size limit, with the
order, values and first reported error of reading on one.

### Import and export

An export writes the chosen entries, or everything, as a complete library file in
the current format. An entry the user selected on the page is chosen alone at first;
one the page selected by itself does not count. A search in the dialog changes only
what is listed: its boxes act on the results, and hidden entries keep their state. Sections take their groups along; favorites and versions are
personal and stay out. An export never replaces a file that SpanDraft manages itself
(`ManagedLibraryFiles`): in every folder of libraries both library files, their
versions, locks and holds and the notes about the folder, and in the local data area
every file. A folder of libraries is the one in use, the shared one, the data area
and any folder with one of the notes, also when it is reached through a link or
another spelling. Historical materials without a strength type are exported unchanged.

An import adds entries of another library file, or the sections of several
drawings, after a preview (`LibraryImportPlan`). Restoring replaces the library
and is a separate action.

| Relation | Default |
| --- | --- |
| New name | Add |
| Same name, same content | Skip |
| Same name, other content | The user decides: skip, rename or replace |
| New name, content of another entry | Add, shown as a possible duplicate |
| Name repeated within the import | The user decides, except for the same content |
| Drawing without a known unit | The user decides |
| Invalid entry | Skip, with the reason; it keeps no other entry out |

A replaced entry keeps its favorite flag and, unless the import brings a group,
its group. Groups are taken over on request: an existing name is used, a missing
one created. A confirmed import is one change with one write, version, revision
and notification. It checks every expectation first; if the library changed
during the preview, nothing is written and the preview is shown again with the
current conflicts. A drawing is taken over by itself only when the CAD import
finds exactly one complete, verified profile.

### Library folder

`LibraryFolder` decides where both libraries and their versions are. On Windows
the shared folder is `%USERPROFILE%\SpanDraft\Libraries`: Store and installer
editions reach it alike, no uninstall removes it, and it is outside of
`AppData` (redirected for packages) and `Documents` (often synchronized). Other
systems and isolated data directories keep the libraries in the local data area.

- **Earlier libraries** in the data area of each edition are copied once to the
  active folder, including a folder chosen by another edition. The originals
  stay untouched. When the main files match, missing versions are copied if
  every version at the destination also exists at the source with the same
  name and bytes. If the libraries or histories conflict, the destination is
  kept and the user is told once where the earlier files are. After a
  failed copy the edition goes on with its own files and tries again at the next
  start or reload. This fallback ends for every running instance as soon as one of
  them copied the libraries, which is noted under the same writer locks, or the
  folder was changed: a later write to the data area is refused like any write to a
  previous folder. A copy that waited for the writer locks while another instance
  finished does nothing more.
- **The folder in use**, which a change starts from, is the data area as long as
  that fallback holds, also beside a noted folder; otherwise it is the noted or
  the shared one. So the examination, the comparison, the agreement and the copy
  concern the libraries the user works with. A change that ends a fallback notes it
  like the one-time copy (`libraries-moved.json`), so that no later start copies
  those libraries again. If that note cannot be written, the change is taken back
  and the fallback stays; if not even the previous folder note can be put back,
  the change stands and the next start writes the missing note.
- **Another folder** is noted in `library-location.json` in the shared folder. The
  chosen folder carries the same identifier in `library-folder.json`. The change
  holds the writer locks of both folders, copies what the target lacks, compares
  every file and then replaces the note, which is the moment of the change. The
  previous folder stays complete. A failure before the note removes only what was
  copied and puts a replaced state back.
- **A library in the target** is used and never merged or overwritten, with one
  exception: an earlier state of the same library is brought up to date
  (`LibraryFolderStep.Update`), because going back to a previous folder must not
  hide newer entries. It is an earlier state only if its latest version is, with the
  same name and bytes, a version of the library in use that has gone on since; a
  library without versions is compared by content. So its content stays a version.
  The one-time copy of earlier libraries never does this. If other entries would take
  the place of the user's (`LibraryFolderPreview.Differences`), the user compares
  number and date and agrees first; a later state of the same library needs no question.
- **The agreement** belongs to the examined state: the steps for both libraries, the
  folder in use and, wherever entries would no longer be shown, the exact content of both
  sides (`LibraryFolderPreview.HasSameEffect`). The change examines all of it again after it
  holds the writer locks of the note and of both folders. Anything that needs another
  decision ends it with `LibraryFolderChangedException` before a file is written; the user
  chooses the folder again and sees the current state. A library that only went on and is
  copied, or that takes the place of none, needs no new decision.
- **A wish that is fulfilled already.** The change asks which folder is in use after
  it holds the lock of the note. If that is the wanted one by now, with its
  identifier, nothing is copied or written. A missing or other identifier is never
  such a success. One folder under two spellings, also through a link, counts as one:
  it is locked once, and choosing it is refused as the folder in use.
- **Every write** checks under the lock that the folder is still the noted one and
  still carries its identifier, so an instance that does not know of a change writes
  nothing to the old folder. The cleanup of old versions checks the same.
- **An unreachable folder**, one without the right identifier or an unreadable note
  is an access failure and never an empty library; nothing is created there. The
  page offers a retry and the choice of a folder, which also attaches a moved one.
- **Suitability** is tried as soon as a folder is chosen, and each problem has its own
  message (`LibraryFolderProblem`): it is missing or not writable, lacks atomic
  replacement, renaming without overwriting, listing or exclusive holds, has too little
  space (where the location tells it; Windows does not for a share by its network name),
  or holds a library that is foreign, newer or damaged. A damaged one is accepted only if
  there is no library in use whose place it would take, so that its versions can be
  restored. A folder that vanished after the choice is not created again. Network and synchronized
  folders that pass are accepted with the advice to use them on one computer at a
  time. Shared use by several people is not supported.

**Page.** Both library pages show the state of the file in a notice band below
the page header, with only the ways out of that state, and keep **Reload**,
**Version history…**, **Import library file…** and **Export as library file…** in
the file menu of the page header in every state. The folder holds both libraries and
is therefore a setting (`LibraryLocationViewModel`): a chosen folder stays pending and
applies with **OK** like every other setting, after it was examined again. The order is
examination, preferences, folder, so that everything that can refuse does so before the
folder changes. The page offers a choice of its own only while the folder cannot be reached.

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
