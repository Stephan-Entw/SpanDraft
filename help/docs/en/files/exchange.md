# Export and import libraries

To share a few profiles with a colleague or transfer your own materials to another computer, export the entries to a library file (`.json`). On the other computer, choose which entries to import.

Use separate files for sections and your own materials. Exports omit favorites and version history. For a [complete backup](libraries.md), copy the library folder.

<figure class="spandraft-dialog"><img src="../assets/screenshots/bibliotheksmenue.png" alt="Section library menu with import, export, reload and version history commands"></figure>

Open **…** next to **Close** in the upper right. In the section library you can also [import several drawings](../sections/cad-import.md#import) from this menu.

## Export entries

<ol class="spandraft-steps">
  <li><strong>Open the library</strong><br>In the section or material library, choose <b>… → Export as library file …</b>. If you selected one of your own entries, only that entry is checked initially. Otherwise all your entries are checked.</li>
  <li><strong>Check the selection</strong><br>Select individual entries or entire groups. Check the total. The built-in materials are excluded.</li>
  <li><strong>Save the file</strong><br>Choose <b>Export …</b> and give the file a distinct name such as <b>Frame profiles.json</b>. SpanDraft prevents you from overwriting the active libraries and their backups.</li>
</ol>

**To export only search results**, clear the selection before searching. Search for the sections or materials you want and choose **Select all results**. Searching hides other entries but leaves them selected if they were already checked.

## Import entries { #import }

Open the matching library and choose **… → Import library file …**. Open the JSON file. The preview compares each entry with your library. Your library stays unchanged until you choose **Import**.

| Status | What to do |
| --- | --- |
| **New** | SpanDraft suggests **Add**. Choose **Skip** to leave the entry out. |
| **Already there** | Both name and content match. SpanDraft skips the entry. |
| **Name exists, content differs** | **Rename** keeps both versions. **Replace existing** uses the incoming definition under the existing name. **Skip** keeps only your current definition. |
| **Same content as …** | Decide whether you need the same definition under a second name. |
| **Name occurs more than once in the import** | Give the additional entry an unused name or skip it. |
| **Invalid, cannot be imported** | You can only skip this entry. You can still import the others. |

**Example:** Your “Frame” section has a wall thickness of 3 mm. The file contains a “Frame” section with a 4 mm wall. Choose **Rename** and enter “Frame 4 mm” under **New name** to keep both available.

For several conflicts, use **All conflicts** to apply a common action, then review the individual rows. If the file includes custom section groups, use **Take over groups** to decide whether to keep those assignments.

Resolve all open rows and check the number of replacements before choosing **Import**. Sections and materials already assigned in projects retain their values.

## Import or export is disabled

Finish editing the current entry before importing. SpanDraft must be able to save the library to import entries. To export, the library must be readable and contain at least one entry of your own.

[Import multiple DXF or DWG drawings](../sections/cad-import.md#import) · [Missing or locked library](troubleshooting.md)
