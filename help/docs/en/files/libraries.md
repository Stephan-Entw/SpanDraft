# Back up, share and restore libraries

Use **…** in the relevant library for import, export and the version history. The location is part of the [settings](../settings/units.md#libraries). The section library and your own materials have separate files. A project file contains only the definitions used in that project.

## Keep a separate backup

Save pending edits. Under **Edit → Settings… → Libraries**, open the library folder with the folder icon next to the path. Copy the entire folder to a separate location. It holds both libraries and all earlier versions.

In the **Backups** folder next to the library file, SpanDraft keeps the last ten backups plus one per day for the last 30 days. A local backup cannot protect against loss of the drive.

## Share entries { #share }

**Export as library file…** writes the selected entries or whole groups to a file of their own. If you selected one of your entries in the library, only that one is ticked at first, otherwise all are. Favorites and earlier versions stay with you.

**Import library file…** adds the entries of such a file to your library. A preview first shows what is new and what overlaps with your entries. If a name is already used for different content, you decide: skip, rename or replace the existing entry. Nothing is overwritten without your decision.

## Change the location { #location }

**Edit → Settings… → Libraries** shows the folder of both libraries. Use **Change…** to choose another one. SpanDraft checks it at once and tells you why if it is not suitable. The change takes place with **OK**: SpanDraft copies the libraries there with all earlier versions. The previous folder stays as it is.

If the chosen folder already contains other libraries, SpanDraft compares them with yours. **Use existing** continues with those in that folder. Nothing is merged or overwritten. This is also how you reconnect a folder you moved or one from an earlier installation. When you go back to a previous folder, SpanDraft brings the older state there up to date. The older state stays in the version history.

Use a folder on a network drive or in cloud storage on one computer at a time only. It is not intended for shared use by several people.

## Restore an earlier version

**Restoring replaces the entire selected library**, including entries edited since that version. This affects other windows too. Projects retain their assigned materials and sections.

<ol class="spandraft-steps">
  <li><strong>Finish your edits</strong><br>Save or discard open drafts. Open <b>Version history…</b> in the affected library.</li>
  <li><strong>Choose the source</strong><br>Select a version by date and time. For a separate backup, choose <b>Other file…</b>.</li>
  <li><strong>Replace the library</strong><br>Check the source and destination before confirming. The previous intact version stays in the history.</li>
</ol>

If you need just one section, check whether you still have it [in a project](../sections/manage.md#project). You can save it back to the library from there.

[Missing or unreadable library file](troubleshooting.md) · [Recover unsaved project work](recovery.md)
