# Missing or locked library

**Are only a few entries missing?** Clear the search and reset the filters. Check the source too. Entries under **In project** may exist only in the project file. You can copy [sections](../sections/manage.md#project) and [materials](../materials/manage.md#project) back from there.

**Are both libraries suddenly empty?** Check the location under **Edit → Settings… → Libraries** before adding entries. After a folder change, your previous files remain in the old folder.

## The library folder is unavailable { #folder }

1. Compare the path in the message with the actual location. Reconnect the drive or restore the network connection. For cloud storage, wait until the files are available locally.
2. Choose **Try again**. While the selected folder is unavailable, SpanDraft leaves it alone. You can keep working on projects.
3. If you moved the folder, choose **Choose folder …** and select the folder containing the library files. Check the preview. If SpanDraft would start with empty libraries, cancel and check the path.

If SpanDraft rejects the [new location](../settings/units.md#libraries), choose an existing folder outside the current library folder that you can write to. Check the available space. If the drive cannot lock files safely, use a local folder.

## A library file is missing or damaged

Check the date and entry count in the notice below the page heading. SpanDraft prefers the latest confirmed intact version. **Restore** replaces the affected library. Choose **More versions…** to compare other versions first.

- **Only an unconfirmed version is available.** It may be incomplete. Compare it with your separate backup. If you choose **Restore this state**, check your most recent changes afterwards.
- **Saved versions cannot be read.** Check access to the **Backups** subfolder and choose **Try again**. An incomplete list does not mean that backups have been lost.
- **No intact version is available.** First check whether you can [restore a separate backup](libraries.md#history). If the file is missing, the library may appear empty without a notice. For a damaged file, SpanDraft may offer **Continue with an empty library…** once it has checked every version and found none intact. This starts a new collection. The damaged file stays in the history.

## Changes cannot be saved

| Message or symptom | What to do |
| --- | --- |
| The file changed outside this window. | Choose **Reload**. Your draft stays open. Compare it with the reloaded entry before saving. |
| Access or backup failed. | Keep the draft open. Check write permissions and free space in the library folder and **Backups**. Wait for any save in progress to finish and try again. |
| The file is unrecognized or from a newer release. | Check the library type and location. Open newer files with a compatible release of SpanDraft. You can view the version history but cannot replace the protected file. |
| The library changed during import. | Nothing was imported. Review the [import preview](exchange.md#import) again, especially the replacements. |

## Section groups are missing

Choose **Review…** to see which profiles belong to the missing groups. Repair adds those groups at the end of the list and preserves the assignments. The previous version remains in the history.
