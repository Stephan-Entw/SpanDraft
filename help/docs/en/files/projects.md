# Open and save projects

A `.spandraft` file contains the model, project information and label positions. It stores copies of materials and sections, so you can open the project without the original libraries. To use a changed library entry, assign it to the segment again.

## Open a project { #open }

Each project has its own window. Opening a file that is already open brings its window to the front. A new project can use an existing start window. If the file path has [recovery data](recovery.md), SpanDraft opens the recovery list first.

**Recently used** lists files you opened or saved. If a file moved, use **File → Open…** at the new location. **Remove from list** removes only the shortcut.

On Windows, both the Store and GitHub installations support opening files by double-click and following example links from this manual. If SpanDraft is running, a second launch forwards the request to the running instance.

## Save a project { #save }

The first **Save** (<kbd>Ctrl</kbd>+<kbd>S</kbd>) prompts for a file name. **Save As…** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd>) writes the current project to another file and associates the window with that file. If another window or operation is using the destination, choose another path or switch to the window using the file.

## Close or exit { #close }

**Close Project** returns to the start page or closes the window if a start window already exists. When you close a project or window, or exit SpanDraft, each project with unsaved changes prompts you for a decision. **Don’t Save** also discards its recovery data. **Cancel** keeps your work open. After an unexpected shutdown, [Recovery](recovery.md) offers the saved recovery copies.

## If you cannot open or save a file { #messages }

- **File from a newer version.** Update SpanDraft through the [Microsoft Store](https://apps.microsoft.com/detail/9NVWB1M86PDZ) or install a newer [GitHub release](https://github.com/Stephan-Entw/SpanDraft/releases).
- **File operation failed.** Check that the path is accessible and the file is available locally. When saving, check write permissions and free space. Wait for any file operation in progress to finish.
- **Missing strength type.** Older project files may contain a custom material without a strength type. [Set Re or Rp0.2](../materials/properties.md#type) before saving or creating a report.
- **Running instance does not respond or refuses the request.** Retry in the running instance. If it remains unresponsive, use Task Manager to end it if necessary and restart SpanDraft.
- **Cannot locate the application data folder at startup.** SpanDraft stops to protect settings, libraries and recovery data from access by another installation. Reinstall SpanDraft.
