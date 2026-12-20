# Recover a project

SpanDraft keeps unsaved project changes and confirmed inputs from new project drafts in its application data folder. These copies let you resume after a crash, power failure or other unexpected shutdown. Saving or deliberately discarding the work releases the corresponding recovery copy.

When recovery data is available, open **Review…** on the start page or **File → Recovery…**.

<figure class="spandraft-dialog"><img src="../assets/screenshots/hinweis-wiederherstellung.png" alt="Start page notice for recoverable work."></figure>

## Which version will open?

The recovery list identifies the project, type of copy and time of the backup.

<figure class="spandraft-window text-width"><img src="../assets/screenshots/wiederherstellung.png" alt="Recovery list showing an unsaved project."></figure>

- **Unsaved project** opens at the recovered state and stays unsaved until you choose **Save**. If SpanDraft reserved the original path for this copy, it remains associated with that file.
- **Older version of the same file** is an earlier recovery copy for this path. It opens without an associated file. Choose a destination when saving.
- **New project draft** opens **New Project** with the recovered inputs. Choose **Create** to turn the draft into a project.
- **Unreadable recovery file** cannot be opened. **Discard unreadable** removes these copies.

**Restore all** opens the recoverable copies in separate windows. **Discard** permanently removes the selected copy. Leave the entry in the list if you want to decide later.

## When recovery is unavailable { #messages }

| Situation | What to do |
| --- | --- |
| The project warns that work is unprotected and editing is locked. | Choose **Save recovery data again** or save the project. |
| SpanDraft cannot update recovery data but keeps the project in its window. | Save the project from that window. |
| SpanDraft cannot read the recovery area. | Choose **Try again**. If it fails again, check access and free space in your user profile. |
| Recovery of an entry could not finish. | Try again. If the failure occurred before opening, the copy stays in the list. |

[Restore a library](libraries.md)
