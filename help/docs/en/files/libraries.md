# Back up and restore libraries

If you deleted one entry, check whether you can copy the [section](../sections/manage.md#project) or [material](../materials/manage.md#project) back from a project before restoring the entire library. Projects keep their own copies.

## Back up both libraries { #location }

SpanDraft stores your sections and your own materials in separate files in the same folder. A project file contains only the definitions that project uses.

1. Save pending changes to both libraries. Make sure no one saves further changes during the backup.
2. Open **Edit → Settings… → Libraries**. Select the folder icon next to **Location**.
3. Copy the entire folder, including **Backups**, to another drive. Give the copy a distinct name that includes the date.

For each library, SpanDraft keeps the last ten saved versions plus one per day for the last 30 days. These copies are on the same drive as the libraries. If the drive fails, you need the separate backup.

## Recover individual entries { #share }

In the affected library, choose **… → Import library file …** and open the matching file from your backup. In the preview, add only the entries you need and skip the rest. This preserves changes you made after the backup.

[Export entries and resolve import conflicts](exchange.md)

## Restore one library { #history }

**Restoring replaces the entire selected library in all windows.** The other library and the definitions stored in projects stay unchanged.

<figure class="spandraft-dialog"><img src="../assets/screenshots/versionsverlauf.png" alt="Section library version history with the second of four versions selected"></figure>

In this example, the selected version from 9:15 AM contains nine sections. The current version has eight. **Time** and **Event** show when and how each version was created. **Content** gives the entry count. **Status** identifies the current version and flags potential problems.

<ol class="spandraft-steps">
  <li><strong>Open the version history</strong><br>Save or discard open drafts. In the affected library, choose <b>… → Version history…</b>.</li>
  <li><strong>Select a version</strong><br>Compare the date and time, operation, entry count and status. For a separate backup, choose <b>Other file…</b> and open the file for the matching library.</li>
  <li><strong>Confirm the restore</strong><br>Check which library you are replacing and which version you selected. Afterwards, check your most recent edits. The previous intact version remains in the history.</li>
</ol>

## Transfer both libraries to another computer

Copy the backup folder to the new computer. [Select the copy as your library folder](../settings/units.md#libraries). Before confirming, check which files SpanDraft will use or update. Keep the original backup separate.

[Missing or locked library](troubleshooting.md) · [Recover unsaved project work](recovery.md)
