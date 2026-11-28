# Releasing SpanDraft

GitHub Windows x64 releases are automatic after a successful push CI run on
`main`. Published tags, releases, assets and release notes must remain unchanged.

## Version and release preparation

The central product version is `<Version>` in `Directory.Build.props`.
`release-notes/en.md` and `release-notes/de.md` contain the English and German
user-facing notes with the newest version first and exact headings such as
`## 0.1.1`. The app displays the corresponding file in full. The English file
is the canonical source for GitHub Releases. Versions use `MAJOR.MINOR.PATCH`
without leading zeros or suffixes, and tags use the `v` prefix. Add release
dates after publication.

The final commit on `main` must have this exact subject:

```text
chore: prepare release vX.Y.Z
```

It must change exactly these three files:

- `Directory.Build.props`, setting the effective Desktop version to `X.Y.Z`.
- `release-notes/en.md` and `release-notes/de.md`, each containing exactly one
  non-empty `## X.Y.Z` section for the target version.

Product changes, fixes, dependencies, packaging, workflows and general
documentation belong in earlier commits. If Desktop dependencies changed,
regenerate and commit `THIRD_PARTY_NOTICES.txt` before release preparation using
the command in the README.

**Pushing this final release-preparation commit to `main` is the deliberate
authorization to publish. A successful CI and installer smoke test will publish
automatically, without another approval.**

## Normal release

1. Finish features and fixes. Perform targeted manual product or installer checks
   during development when the change needs them.
2. Create the final three-file `chore: prepare release vX.Y.Z` commit and push `main`.
3. The existing CI runs Product, Validation and Help. Only a successful push run
   on `main` can trigger release processing; PRs and manually started CI cannot
   publish.
4. The Release workflow validates the subject, exact changed-file set, effective
   MSBuild version and matching non-empty notes section in both languages.
   Ordinary commits finish successfully with `is_release=false`. Malformed
   release-preparation subjects fail.
5. On `windows-2025`, the existing packaging script builds the installer once.
   The automated smoke test installs that EXE, checks the installed contents,
   bundled help examples and shortcuts, verifies the project icon, the per-user
   file association and the exact `spandraft://` registration, then opens a
   fixture project through the Windows shell. It verifies startup and the
   expected project title, opens an example through the `spandraft://` shell
   handler in a cold and a warm start, closes the application regularly and
   uninstalls it, checking that its own registrations are removed.
6. Only after that test passes, the EXE is hashed with SHA-256 and transferred as
   an internal Actions artifact. The publish job verifies its exact filename and
   hash before publishing that same EXE.
7. GitHub creates `vX.Y.Z` on the tested commit and publishes `SpanDraft vX.Y.Z`.
   GitHub takes the contents under `## X.Y.Z` in `release-notes/en.md` up to
   the next `## ` heading or EOF. The installer is the only custom asset.
   GitHub generates the usual source archives.

The workflow checks that remote `main` still points to the candidate before
packaging and immediately before publication. Release concurrency cancels older
release runs when another run starts. A final check detects changes during
publication. These checks cannot atomically prevent a simultaneous push between
the last check and GitHub publication; they do not roll back a public release.

No manual package download, VM installation, tag creation, release creation,
asset upload or notes copying is required for a normal release. The workflow
defaults to `contents: read`; only the publish job receives `contents: write`.

## Failures and bugs before publication

A failure before `gh release create` creates neither a tag nor a release.
Inspect the failed Actions job before retrying. A tag left by a partial publish
may be reused only if it points to exactly the same release SHA. An existing
release or a tag on another commit blocks publication; automation never
overwrites or deletes either. A partial failure during publication may leave a
tag or draft release that needs investigation. Do not assume a failed run means
nothing became public.

If a product bug is found before publication:

1. Stop any still-running release attempt and confirm that no release was
   published. A later commit on `main` also makes the old candidate stale.
2. Revert the unpublished release-preparation commit with a normal commit.
3. Commit the fix normally, then create a new final release-preparation commit
   with the same three-file contract. The same version may be reused while it has
   never been publicly released.
4. Push the new final SHA; the complete CI, packaging and smoke-test path repeats.

Do not rewrite history or force-push. After public publication, every bug fix
requires a new patch version. Never change published tags, assets or release notes.

## Optional Windows package and manual checks

The manual **Package Windows** workflow remains available to build or inspect an
installer for an exact release-preparation commit. It validates that commit and
uploads an internal artifact; it creates no tag or GitHub Release and is not a
required step in the normal release path.

For a local build, use Windows with PowerShell 7, .NET 10 SDK, Inno Setup 6 and
Python 3.11+ with `help/requirements.txt` installed (see the
[help build instructions](../help/README.md)). Make `ISCC.exe` available on `PATH`
or in its standard `Program Files (x86)` / `Program Files` installation directory.
The script also searches `%LOCALAPPDATA%\Programs\Inno Setup 6`.
From the repository root:

```powershell
pwsh ./scripts/package-windows.ps1
pwsh ./scripts/smoke-test-windows-installer.ps1 -InstallerPath artifacts/windows/installer/SpanDraft-X.Y.Z-win-x64-setup.exe
```

The packaging script checks notices, builds and validates offline help, publishes
the self-contained `win-x64` application and invokes Inno Setup. The installer
registers the `.spandraft` icon and open command per user; Windows controls the
user's default-app choice.

The installer also registers `spandraft://` per user under
`HKCU\Software\Classes\spandraft`: the default value `URL:SpanDraft Protocol`, an empty
`URL Protocol` value, `DefaultIcon` = `"<app>\SpanDraft.Desktop.exe",0` and
`shell\open\command` = `"<app>\SpanDraft.Desktop.exe" "%1"`, all `REG_SZ`. The
installation owns that registration only while the complete subtree, including
value names and types, is exactly this pattern for its directory. Setup decides
once before it writes anything:

1. If `HKLM\Software\Classes\spandraft` exists in either registry view, nothing is
   written and the per-user registration is left unchanged, even if it is
   SpanDraft's own.
2. If no per-user key exists, the registration is written. The same applies when
   the key holds only what Windows leaves after removing a package that declared
   `spandraft://`: an empty `URL Protocol` value without other values or subkeys,
   which resolves nothing.
3. If the subtree is exactly the pattern for the target or the previous
   installation directory (an update, also with a changed directory), it is
   rewritten for the target directory.
4. Every other state (foreign, incomplete or changed values, other value types,
   additional verbs or values) is left unchanged and noted in the setup log.

Uninstallation removes the registration only if it is still exactly the pattern
for the installed directory, deleting its four values and then the keys left
empty; it never deletes a subtree recursively. An installation aborted while
writing the registry can leave a partial subtree, which then counts as state 4.
The installer never writes `UserChoice`, HKLM or other keys and does not set a
default app. Portable and development builds never register themselves.

The default `Release` scenario of the installer smoke test is the release gate.
The other scenarios are explicit platform integration checks for a disposable
Windows profile without SpanDraft data; each starts from the same preflight and
cleans up only what it created:

```powershell
pwsh ./scripts/smoke-test-windows-installer.ps1 -InstallerPath $setup -Scenario Update -PreviousInstallerPath $olderSetup
pwsh ./scripts/smoke-test-windows-installer.ps1 -InstallerPath $setup -Scenario PathChange
pwsh ./scripts/smoke-test-windows-installer.ps1 -InstallerPath $setup -Scenario RegistryConflicts
pwsh ./scripts/smoke-test-windows-installer.ps1 -InstallerPath $setup -Scenario UriHandover
# elevated, because it writes and removes a test machine handler:
pwsh ./scripts/smoke-test-windows-installer.ps1 -InstallerPath $setup -Scenario MachineHandler
```

`Update` installs an older installer without protocol registration, updates
without uninstalling and reinstalls the same build. `PathChange` reinstalls to
another directory and checks that the registration follows it; Inno Setup keeps
the previous directory, which the test reports before removing its own copy.
`RegistryConflicts` checks six changed registrations against installation and
uninstallation and that the residue of a removed package is replaced by the own
registration, `MachineHandler` the precedence of a machine handler, and
`UriHandover` that the shell hands encoded, dot-segment, query, fragment and
case variants to SpanDraft as the single argument, unchanged except that Windows 11
lowercases the scheme and removes `./` segments; the resulting equivalent link
opens its example. Windows can also write the empty `URL Protocol` residue
back a few seconds after a launched handler was removed or associations changed;
it resolves nothing, and the installer treats it as absent. The app icon identifies SpanDraft itself and is generated
from the SVG masters in `Assets/AppIcon/Source` by `scripts/update-app-icons.cs`.

The app icon generator and its `--check` mode run separately from `./scripts/agent verify`.

```sh
dotnet run --file scripts/update-app-icons.cs
dotnet run --file scripts/update-app-icons.cs -- --check
```

The separate `Assets/ProjectFileIcon/spandraft-project.ico` identifies saved
`.spandraft` documents. On macOS the same generator uses this ICO as the source
for `spandraft-project.icns`, which the macOS app bundle uses for project documents.
Generating or checking the ICNS files requires macOS. On macOS agent
environments, use `./scripts/agent app-icons` or `./scripts/agent app-icons --check`.
The macOS CI job verifies both ICNS files and their inclusion in the development
app bundle, and that the built bundle declares the `spandraft` URL scheme.
LaunchServices registers that declaration; the application never registers
itself. For a native check, use a disposable macOS account whose LaunchServices
database knows only the tested bundle, and confirm with
`NSWorkspace.urlForApplication(toOpen:)` and the started process path that this
bundle handles `spandraft://` before opening example links.

The Windows installer smoke test requires no existing SpanDraft
installation, conflicting shortcuts, file associations or `spandraft://`
registrations (per user or machine, both registry views, including a
`UserChoice`), running application
or active recovery slots (the legacy `recovery.json`/`setup-recovery.json` and the
`project-<id>.json`/`setup-<id>.json` slots in `%LOCALAPPDATA%\SpanDraft\Recovery`;
`Recovery\Discarded` alone does not count). It only looks at the slot file names and
never reads or changes recovery data. It checks the default per-user installation under
`%LOCALAPPDATA%\Programs\SpanDraft`, leaves the optional desktop shortcut disabled
and cleans up its own installation
on failure where possible. User data under `%LOCALAPPDATA%\SpanDraft` is retained.

Manual Windows checks remain useful for visible installer UX, new setup options,
larger OS integration changes or significant visual UI changes. As appropriate,
inspect the wizard, optional desktop shortcut, finish-page launch, Start menu
launch, opening a project from a path containing spaces/non-ASCII characters,
first project and calculation, offline help, reinstall and Windows
Settings uninstall. These are checks of the change, not a ritual for every patch
release. The automated startup check does not evaluate rendering or interactive
GUI behavior; product and calculation logic remains covered by the existing tests.

## Independent Microsoft Store release (MSIX)

The Store route is local, independent of GitHub/Inno Setup. Neither route invokes
or requires the other. There is no Store GitHub Action. Both can use the same
released source commit. The usual way is the [automated Store submission](#automated-store-submission);
the steps below describe the package build it uses and the manual checks.

Submission builds require a clean published tag containing the MSIX tooling.
Use `-Development` for local checks on dirty or untagged checkouts.

### Build from the released source

Use Windows x64 with PowerShell 7, Git, .NET 10, the existing
[offline help prerequisites](../help/README.md) and an installed Windows 10/11 SDK
containing `MakeAppx.exe` and `MakePri.exe`. The script searches PATH and
`Windows Kits/10/bin/<version>/x64`; it installs no tools or certificates. Inno
Setup, SignTool and WACK are not build prerequisites.

From a clean checkout containing the published tag:

```powershell
git switch --detach vX.Y.Z
pwsh ./scripts/package-microsoft-store.ps1
```

The default **Submission** mode requires a clean Git working tree (including
non-ignored untracked files), HEAD exactly equal to `vX.Y.Z`, and the effective
Desktop MSBuild version equal to `Directory.Build.props`. It repeats these checks
before releasing the result and rejects a changed HEAD or version. Fetch missing
published tags explicitly; the script never creates or moves tags.

`Directory.Build.props` remains the sole product version source. Canonical
`X.Y.Z` maps to `X.Y.Z.0`, for example `0.2.0` to `0.2.0.0` and `1.0.0` to
`1.0.0.0`. Each component must fit the MSIX range 0–65535. There is no version
override. Explicit local development builds, including dirty or untagged sources:

```powershell
pwsh ./scripts/package-microsoft-store.ps1 -Development
```

Both modes reuse the existing notices check and offline help build, publish
Release/win-x64 self-contained, create fresh staging, derive the required visual
assets from the existing app and project-file icons, index DPI and unplated
shell variants with MakePri, and run MakeAppx with semantic validation enabled.
The packaging helper then checks the actual package, including hashes of every
staged file. It requires the app/runtime, resource index, notices, license and
offline help. MakeAppx validation alone is not proof that a package installs or runs.

Results are under `artifacts/microsoft-store/submission/` or `development/`:

- `SpanDraft-X.Y.Z.0-x64.msix` (development names end in `-development.msix`).
- The generated `AppxManifest.xml`, SHA-256 sidecar and `build-info.json` recording
  source commit, dirty state, mode, product/package versions and package hash.

A new build clears only its own mode's previous results and working directory.
Copy packages needed for update tests elsewhere first, for example into
`artifacts/microsoft-store/local-tests/`. Development output is not a submission
artifact. A failed build publishes no new final package.

The fixed identity is `S.Antipin.SpanDraft`, publisher
`CN=AC57B091-093F-4A75-87A8-A6DB7BD6BBFF`, publisher display name `S. Antipin`.
The x64 package targets `Windows.Desktop` from `10.0.19041.0`, initially with the
same `MaxVersionTested`. It declares `packagedClassicApp`, `mediumIL` and
`runFullTrust`, following Microsoft's
[packaged desktop configuration](https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-manual-conversion).
Its [file association](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap3-filetypeassociation)
passes one quoted `.spandraft` path to the existing desktop startup code, and its
[`uap3:Protocol`](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap3-protocol)
declaration (`Name="spandraft"`, `Parameters="&quot;%1&quot;"`) passes the full
`spandraft://` URI the same way. The package validator accepts exactly these two
extensions, each with only its `Category`, so no additional attribute can change
the activation target. Windows controls the user's default app choice. There are no MSIX-specific registry writes.
The packaged app keeps all local data in its package-private area, which
`LocalDataArea` determines explicitly from the package identity and the redirection
target Windows reports for the packaged LocalAppData
(`%LOCALAPPDATA%\Packages\<PackageFamilyName>\LocalCache\Local\SpanDraft`), so it
never reads or changes the data of an installer, portable or development build in
`%LOCALAPPDATA%\SpanDraft`, whichever edition was installed or started first. Data is
not migrated between the two areas.

### Separate local test signing and smoke tests

The submission package is **unsigned**. Microsoft signs packages submitted to the
Store; no commercial signing certificate is needed for this route. See Microsoft's
[signing guide](https://learn.microsoft.com/en-us/windows/msix/package/sign-msix-package-guide).
Keep that artifact unchanged and sign a separate copy for local installation.

Use a disposable Windows test account or VM with no existing SpanDraft installation,
running instance or SpanDraft LocalAppData directory. Have a suitable, already
trusted test certificate with private key in `Cert:\CurrentUser\My`. Its subject
must exactly match the manifest Publisher. Certificate provisioning and trust are
separate, deliberate machine setup; these scripts never create, import or trust a
certificate. Never commit private keys, PFX files or secrets.

With `SignTool.exe` from the installed Windows SDK on PATH:

```powershell
$unsigned = 'artifacts/microsoft-store/submission/SpanDraft-X.Y.Z.0-x64.msix'
$signed = 'artifacts/microsoft-store/local-tests/SpanDraft-X.Y.Z.0-x64-test.msix'
New-Item -ItemType Directory -Path (Split-Path $signed) -Force | Out-Null
Copy-Item -LiteralPath $unsigned -Destination $signed
$thumbprint = 'THUMBPRINT_OF_EXISTING_TEST_CERTIFICATE'
signtool sign /fd SHA256 /s My /sha1 $thumbprint $signed
if ($LASTEXITCODE -ne 0) { throw 'Test signing failed.' }
signtool verify /pa /v $signed
if ($LASTEXITCODE -ne 0) { throw 'Test signature verification failed.' }
pwsh ./scripts/smoke-test-microsoft-store.ps1 -PackagePath $signed
```

The smoke test validates the package and trusted signature, installs it with
`Add-AppxPackage`, checks registered identity/version/architecture and that every
payload file is installed unchanged, launches via the registered application ID
and from the package install location, opens an example through the `spandraft://`
shell handler in a cold and a warm start, checks that the URI arrives as the single
unchanged argument, handles an invalid link without opening a workspace and
uninstalls its own test installation, after which `spandraft://` no longer
resolves. Windows leaves an empty `HKCU\Software\Classes\spandraft` key with only
`URL Protocol` and an empty `.spandraft\OpenWithProgids` key behind; the smoke test
removes exactly that residue of its own removal and fails on any other state. It uses the Windows PowerShell Appx module through PowerShell 7
compatibility. It identifies windows only by process, handle, owner and title;
message texts and other UI content are manual checks.

To exercise an update, retain a signed older package and sign the newer package
with the same certificate/identity. Build each from its corresponding source
version; do not add a separate package version or override the central version.
`-PreviousSourceRoot` is the clean checkout the older package was built from; its
own packaging helper validates that package, so an older package is checked
against its own contract rather than the current one:

```powershell
pwsh ./scripts/smoke-test-microsoft-store.ps1 `
  -PreviousPackagePath artifacts/microsoft-store/local-tests/SpanDraft-OLDER-x64-test.msix `
  -PreviousSourceRoot ../SpanDraft-OLDER `
  -PackagePath artifacts/microsoft-store/local-tests/SpanDraft-NEWER-x64-test.msix
```

This installs and launches the older version, writes a unique marker in its
package LocalState, updates to the strictly newer version without uninstalling,
verifies unchanged package family and marker and the newer payload, checks that
the package-private instance metadata holds a valid DataScopeId that survives a
restart, opens `spandraft://` links and uninstalls. With two development builds
this is a development update test; the update of an actual release candidate
from the published version remains part of the manual acceptance below. The
marker checks OS package-data retention; it does not prove real settings/library
behavior.

### Manual Windows and Store acceptance

For interactive checks, install the separate signed test copy with
`Add-AppxPackage -Path <signed-test.msix>` and perform the following on the test
account. The automated smoke test uninstalls its package, so it is a separate run.

- Launch from Start and use **Open with → SpanDraft** for a `.spandraft` file in
  a path containing spaces/non-ASCII characters. Confirm the expected project
  opens. If testing a default association, select it through Windows Settings.
- Open an existing project, modify it, save/save as, close and reopen it. Check
  calculation and offline help.
- Change settings, add material and section library entries, open another project,
  then restart. Verify settings, both libraries and recent projects persist.
- Make unsaved project changes, allow recovery to be written, terminate the test
  process and restart. Verify the recovery notice on the start page and restore
  it from the Recovery Center; repeat for an unfinished setup draft.
- Generate a PDF report, save it outside the package, reopen the PDF and print
  manually. Exercise Windows file dialogs and ordinary user document paths.
- Before an update, create recognizable settings/library entries and saved project
  data; also prepare recovery. Close/terminate as appropriate, install the newer
  signed package without uninstalling the older one, and verify actual settings,
  libraries, recents, projects and recovery survive. Repeat open/save/PDF checks.
- Uninstall through Windows Settings and confirm registration is removed and
  external project/PDF files remain. No data-migration acceptance is required.
- Open the offline help from the application, choose **Open example in
  SpanDraft** in the browser and allow the browser prompt; the example opens in
  the running instance. Trigger `spandraft://beispiel/unbekannt` and
  `spandraft://beispiel/%65infeldtraeger`; the message must read exactly
  `ExampleUnknown` and `ExampleLinkInvalid` of `Strings*.resx`, and no workspace
  window opens.
- With an unsaved changed project open (title marked `*`), open an example link:
  exactly one new window opens, the original window keeps its handle, `*`, the
  changed value and its file on disk, and closing it still asks to save.
- For a release candidate, update from the published version with a non-default
  setting (for example significant digits) and confirm the setting survives and
  `instance.json` stays stable across restarts.
- In a portable build without installation, the help's protocol link opens
  nothing, its file fallback points to the bundled example file, that file
  opens in SpanDraft, and the portable run creates no registry entries.
- Side by side with the Inno installation, Windows alone chooses the
  `spandraft://` handler. Verify isolation in fresh profiles in both
  installation orders: the first distribution stores a non-default setting
  before the second starts for the first time; the second must show defaults,
  create its own DataScopeId and leave the first one's files unchanged; both
  run at the same time as separate primaries with two different
  `\\.\pipe\SpanDraft-<id>` endpoints; values and DataScopeIds persist per
  distribution across restarts; and links sent directly to each distribution
  (`"<exe>" "<uri>"`, `Invoke-CommandInDesktopPackage … -Args "<uri>"`) open in
  that distribution's own primary. A shared primary, shared data or a changed
  file of the other distribution is a stop finding for DEV-85, not a test to
  adjust.

Optionally run the installed Windows App Certification Kit (WACK) against the
test package and review its report. It is an additional local check, never a
build dependency or a substitute for Store certification.

After acceptance, verify the original unsigned submission package against its
SHA-256 sidecar and manually upload **that package** to the matching Partner
Center product. Do not upload the locally signed test copy or a development
package. Review Store certification results and restricted-capability requests;
publication remains a manual Partner Center action.

For Store listing images, the independent
[general native screenshot workflow](../tools/Screenshots/README.md) captures the
current application in German and English for Store and Penpot.

### Automated Store submission

Two separate commands with a manual review in between. Run them on the Windows VM
from the checkout that holds the current tooling.

**1. Prepare locally** (changes nothing in the Store):

```powershell
git fetch --tags
pwsh ./scripts/prepare-microsoft-store-release.ps1 -Tag vX.Y.Z
```

The checkout is never switched. The script creates a temporary worktree of the
tag beside it (`<checkout>-release-vX.Y.Z`), so no development state reaches the
application:

- from the tag: `capture-screenshots.ps1` and `package-microsoft-store.ps1`;
- from the current checkout: hero image, "What's new" export of the tag's
  release notes and assembly. Fixes to this tooling never require a new tag, and
  tags older than it (from `v1.2.0`) work.

The result is `artifacts/store-release/<version>_<UTC timestamp>/` (git-ignored)
with the MSIX, `whats-new/<culture>.txt`, `screenshots/<culture>/` in Store order
(hero image first, then Project, Section, Materials, Report and Start) and
`release.json` (version, tag and tooling commits, package hash, order). The
capture run is kept under `artifacts/screenshots/<version>_<timestamp>/`.

The worktree is removed after success. After a failure it is kept for diagnosis;
remove it with the printed `git worktree remove --force` command before retrying.
`-KeepWorktree` keeps it on success.

Prerequisites: those of both tag scripts (checkout outside the user profile, e.g.
`C:\dev\SpanDraft`; Zensical in this checkout's `help/.venv` or on PATH) plus
Node.js for the hero renderer.

**2. Review** the screenshots, `whats-new` texts and the MSIX in that folder. This
is the only review before certification; Partner Center shows uploaded files only
after the commit.

**3. Submit for certification:**

```powershell
python scripts/submit_microsoft_store_release.py artifacts/store-release/<folder>
```

The script uses the Microsoft Store submission API, in this order:

| Stage | What happens |
| --- | --- |
| Check | Validates the folder, reads the Store state and builds and checks the upload ZIP. Nothing is written if anything is wrong, including a version that is not newer than the published one. |
| Update | Creates a submission (a copy of the last published one) and checks that it equals the published one. Then sets publish mode `Manual`, marks the previous `SpanDraft-*.0-x64.msix` and the old screenshots `PendingDelete`, adds the new ones as `PendingUpload` (as in Microsoft's `AppSubmissionUpdateSample`), replaces "What's new" and uploads the ZIP. |
| Verify | Reads the saved submission back and compares it field by field with the intended change. Any other difference, such as delivery options, mandatory update, licensing, device families, trailers, pricing, availability, descriptions, logos or other packages, stops before the commit. |
| Commit | Submits for certification. Waits until Microsoft has processed the commit. |

The verification ignores only what Partner Center assigns or ignores according to
the API documentation: `id`, `status`, `statusDetails`, `fileUploadUrl`,
`friendlyName`, `pricing.sales`, the read-only `pricing.isAdvancedPricingModel`,
`packageDeliveryOptions.packageRollout.packageRolloutStatus` and
`.fallbackSubmissionId`, the obsolete listing fields `privacyPolicy`,
`supportContact` and `websiteUrl`, the fields of the new package other than
`fileName`, `fileStatus`, `minimumDirectXVersion` and `minimumSystemRam`,
`targetPlatform` of the package being replaced (`PendingDelete`), and `id` plus
an empty `description` of new screenshots. `releaseNotes` and `licenseTerms` are
compared with normalized line breaks and without outer whitespace. The first real
run (1.2.0) showed the last three normalizations. A missing field and `null`
are not treated as equal. If Microsoft normalizes another field, the run stops
before the commit and names the field.

**4. Publish** yourself: after certification, review the submission in Partner
Center and choose **Publish now**. No script publishes.

#### Interruptions and recovery

The script keeps one journal per app on this computer,
`%LOCALAPPDATA%\SpanDraft\store-9NVWB1M86PDZ.json`. It holds the stage, the
submission ID, the copied submission and the hashes of everything uploaded
(package, screenshots in order, "What's new", tag and commit). It never holds
upload URLs or credentials. A lock next to it refuses a second run at the same
time. Finished journals move to `history/` once the submission is published.

After an interruption or error, run the same command again. It reads the Store
and the journal first, whatever folder it is started from:

| Journal | Next run |
| --- | --- |
| Draft created or uploaded, same content | Continues: update, upload, verify, commit. |
| Draft of other content (files changed, other folder) | Stops. `--replace-draft <ID>` deletes it and starts again with this folder. |
| Create requested, answer missing | Only reads, also if no draft is visible: Microsoft may still create it. |
| Commit requested, answer missing | Only reads. Waits up to 20 minutes for the status to change. A commit is never sent twice. |
| Committed | Only reads and reports. |
| Submission gone or status unknown | Only reads and stops. |

When a run only reads and stops, check the actual state in Partner Center first.
Then archive the journal with the token the message names (a submission ID, or
`create`):

```powershell
python scripts/submit_microsoft_store_release.py --clear-state <token>
```

This archives only the local journal. It confirms nothing in the Store. A draft
that still exists then needs `--replace-draft <ID>` again. If a commit stays
unconfirmed and the submission is still a draft, archive the journal and start
over with `--replace-draft <ID>`.

`--replace-draft <ID>` deletes only the pending draft with exactly this ID and
only in `PendingCommit` or `CommitFailed`. Both are checked again right before
deleting. Submissions that are committed, in certification, certified or
published are never deleted. The flag is refused while a request is unclear.

The journal exists only on this computer. A second computer sees only what the
Store shows, not an unclear request. Submit from one computer (the VM) only.

Do not edit an API-created draft in Partner Center before the commit. The API
can then no longer change or commit it. HTTP 409 can have this cause, but
also others (the state of the submission or app, or a Partner Center feature
that the API does not support).

"What's new" is the plain-text section `## X.Y.Z` of `release-notes/en.md` and
`de.md` (`release_notes.py export-store`). Sections over the Store limit of
1500 characters keep their structure with bullets reduced to their bold titles;
if even that is too long, preparation stops before capturing.

One-time API access: in Partner Center, add a Microsoft Entra application with
the **Manager** role (Account settings > User management > Microsoft Entra
applications). The app must already have its first submission completed in
Partner Center, which is the case for SpanDraft.

Store its values as `MS_STORE_TENANT_ID`, `MS_STORE_CLIENT_ID` and
`MS_STORE_CLIENT_SECRET` in the Bitwarden Secrets Manager project `SpanDraft`
(EU server) with a machine account that can read it. On the VM:

- install the `bws` CLI on PATH or in `%LOCALAPPDATA%\Programs\Bitwarden`;
- add a generic Windows credential `BitwardenSecretsManager` (user
  `DevelopmentAutomation`) with the machine account's access token as password.

The upload reads the token from Credential Manager, hands it only to the `bws`
process and keeps the values in memory. `bws` itself keeps an encrypted session
state in `%USERPROFILE%\.config\bws` unless its configuration opts out. If all
three names are set as environment variables, they are used instead.

Test the access without changing anything in the Store:

```powershell
python scripts/submit_microsoft_store_release.py --check-credentials
```
