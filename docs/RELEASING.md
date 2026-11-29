# Building and releasing SpanDraft

## GitHub release

The product version is `<Version>` in `Directory.Build.props`. Use
`MAJOR.MINOR.PATCH` without leading zeros or a suffix, and prefix tags with
`v`. Maintain one nonempty `## X.Y.Z` section per version in
[English](../release-notes/en.md) and [German](../release-notes/de.md), newest
first. The app displays the localized file and GitHub uses the English
section. Add release dates after publication.

Finish product, dependency and packaging work before the release-preparation
commit. Regenerate [third-party notices](#generated-release-inputs) when
Desktop dependencies or bundled font notices change. The final commit on
`main` must be titled exactly `chore: prepare release vX.Y.Z` and change
exactly `Directory.Build.props` and the two release notes files. The
effective Desktop MSBuild version and both notes headings must match the
subject.

Pushing that commit to `main` authorizes automatic publication. The
[CI quality gate](TESTING.md#ci-and-platform-acceptance) must succeed on
that push. The [Release workflow](../.github/workflows/release.yml) ignores
ordinary commits and rejects malformed release preparation. It then checks
out the release commit and builds and runs the complete Numerics module
fresh with at least 984 executed cases. This run uses no cache and never
relies on the CI Numerics marker or an earlier run
([TESTING.md](TESTING.md#ci-and-platform-acceptance)). Only after it
succeeds does packaging build the Windows x64 installer, once. Its release
smoke test installs that EXE and
checks the asset, file and URI activation, startup, orderly close and
uninstall. The publish job checks the installer name and SHA-256 and
publishes that same EXE as the only custom asset, with the tag on the
tested commit. Pull-request and manual CI runs do not publish.

The workflow checks remote `main` before packaging and before publishing,
cancels older release runs and checks again after publication. That cannot
make a simultaneous push and publication atomic. After a failure, inspect
GitHub for a public release, draft or partial tag before retrying. Reuse a
tag only if it points to the identical release commit. If a bug is found
before publication, stop the run, confirm it did not publish, revert the
release-preparation commit with a normal commit, fix the issue and prepare
the release again. A published tag, asset or notes section is immutable.
A fix to a published release uses a new patch version.

## Windows installer

The manual [Package Windows workflow](../.github/workflows/package-windows.yml)
validates an exact release-preparation SHA and uploads an internal artifact.
For a local build use Windows, PowerShell 7, .NET 10 SDK, Inno Setup 6 and the
[offline help prerequisites](../help/README.md). Put `ISCC.exe` on PATH or
install it in a standard system or local-user Inno Setup directory.

```powershell
pwsh ./scripts/package-windows.ps1
pwsh ./scripts/smoke-test-windows-installer.ps1 -InstallerPath artifacts/windows/installer/SpanDraft-X.Y.Z-win-x64-setup.exe
```

The script validates notices and offline help and packages a self-contained
`win-x64` publish. Test in a disposable Windows profile without an existing
SpanDraft installation or process, conflicting shortcuts, file or protocol
associations including `UserChoice`, or active recovery slots. Discarded
slots alone are allowed. The smoke test checks the standard per-user install
and cleans up its own installation while retaining user data.

The default `Release` scenario is the release gate. For changes to
installation and activation, use the applicable additional scenarios on
the same disposable profile. `MachineHandler` needs elevation to set up
its temporary machine registration.

| Scenario | What it exercises |
| --- | --- |
| `Update -PreviousInstallerPath <older-setup>` | Upgrade from an installer without protocol registration, then reinstall. |
| `PathChange` | Change the installation path and check that the registration follows. |
| `RegistryConflicts` | Preserve foreign or altered registrations and replace inert Store residue. |
| `UriHandover` | Inspect shell delivery of URI spelling variants and open the example for an equivalent normalized URI. |
| `MachineHandler` | Preserve a machine-level handler and leave the user key unchanged. |

Manual acceptance is targeted to the changed boundary, such as visible
installer behavior, file and browser integration, print or other native
interaction. The automated smoke test uses the package that would be
released. [TESTING.md](TESTING.md) defines the test strategy.

## Platform registration and portable builds

Windows controls which registered app handles `.spandraft` and `spandraft://`.
The Inno installer registers the file association per user. Its URI key
is `HKCU\Software\Classes\spandraft` with string values
`URL:SpanDraft Protocol`, empty `URL Protocol`,
`DefaultIcon = "<app>\SpanDraft.Desktop.exe",0` and
`shell\open\command = "<app>\SpanDraft.Desktop.exe" "%1"`.

A machine key in either registry view takes precedence and suppresses
registration. Otherwise Inno writes the key when it is absent, contains
only the inert empty `URL Protocol` value left by Windows, or exactly
matches the owned tree for the current or previous installation path.
Any other state, including a partially written key, stays intact and
is logged. Uninstall removes only its exact registration and then the
empty keys. It does not recursively delete the tree or set `UserChoice`.
Windows can recreate the inert residue after a handler has been removed.
Windows shell normalization can lowercase the scheme and remove `./`
segments before the app receives the URI.

MSIX declares its file association and URI scheme in
[AppxManifest.xml](../packaging/MicrosoftStore/AppxManifest.xml). Each shell
activation passes one quoted document path or URI to the desktop startup
entry point. The package validator requires those two extensions with
their expected declarations. MSIX makes no app-authored registry writes.
See [DESKTOP.md](DESKTOP.md#local-data-area) for runtime data isolation.

The macOS development bundle declares its document association and URL
scheme in [Info.plist](../src/SpanDraft.Desktop/Platforms/macOS/Info.plist).
LaunchServices registers the bundle. A targeted native check uses a
disposable account and verifies the resolved handler and started bundle
before opening an example link.

Portable and unpackaged development executables do not register a
handler. Without a registered handler, use the offline help's bundled
file fallback and open the example as a normal project. An explicit URI
argument still uses normal [application routing](DESKTOP.md#activation-and-help-examples).
An installed handler on the same system can receive a browser link
opened from a portable build's help.

## Generated release inputs

Regenerate and verify third-party notices after dependency or bundled
font notice changes. The committed file ships alongside the application.

```sh
dotnet run --file scripts/generate-third-party-notices.cs
dotnet run --file scripts/generate-third-party-notices.cs -- --check
```

The app icon comes from the SVG masters in `Assets/AppIcon/Source`. A
separate project document ICO supplies the macOS project document ICNS.
Generate or check the application and document icons on macOS with
`./scripts/agent app-icons` or `./scripts/agent app-icons --check`.
The macOS CI job verifies the generated resources and development bundle.

## Microsoft Store package

Store packaging and publication are separate from the GitHub workflow.
Use Windows x64 with PowerShell 7, Git, .NET 10 SDK, the
[offline help prerequisites](../help/README.md) and a Windows SDK with
`MakeAppx.exe` and `MakePri.exe`. The packaging script locates the SDK
tools on PATH or in the standard x64 SDK directories. Submission mode
requires a clean checkout including untracked files, HEAD at the published
tag, and the effective Desktop version matching the product version.
The script rechecks these requirements before accepting its result.

```powershell
git switch --detach vX.Y.Z
pwsh ./scripts/package-microsoft-store.ps1
```

Use `-Development` for dirty or untagged local builds. Both modes validate
notices and offline help, publish a self-contained x64 app, index shell
assets and validate the actual package contents against the staged inputs.
The checked-in manifest defines the fixed Store identity, publisher,
Windows minimum version and full-trust desktop capabilities. Product
version `X.Y.Z` maps to `X.Y.Z.0` with components in the MSIX range
0–65535. There is no independent package version.

The results in `artifacts/microsoft-store/submission/` or `development/`
include the MSIX, generated manifest, SHA-256 sidecar and `build-info.json`.
A build replaces only its own mode's previous output. Save packages needed
for update tests in another directory. The submission MSIX is unsigned
and is signed by Microsoft for distribution.

## Store signing and acceptance

Sign a separate copy for local testing. Use a disposable account or VM
without an existing installation, process or SpanDraft app data. The
already trusted test certificate must have a private key in
`Cert:\CurrentUser\My` and a subject matching the manifest Publisher.
The scripts do not create, import or trust certificates.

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

The smoke test validates signing, installs, checks the registered identity
and payload, exercises cold and warm URI activation and removes its test
installation. It only removes its own inert Windows registration residue
and reports conflicting state. For an update, pass `-PreviousPackagePath`
and `-PreviousSourceRoot` along with the newer `-PackagePath`. Use the
same signing certificate and package identity with a strictly newer version. The
older checkout validates the older artifact. This verifies OS package-data
continuity and instance metadata across update and restart.

Use signed test copies for targeted native checks. For a release candidate,
test updating from the published version, preserving real settings,
library entries, recents, recovery and project files. Check file activation
with spaces and non-ASCII characters and opening help examples beside an
edited project. Invalid and unknown example routes surface separate
messages and leave workspace count unchanged. Test report preview, PDF,
printing and other native integration where affected.

When changing distribution integration, check Store and Inno side by side
in fresh profiles, with each distribution installed and started first in turn.
Save a non-default setting in the first distribution before starting the
second for the first time. With no existing data of its own, the second must
use default settings, start as its own Primary, and leave the first
distribution's files untouched. Each retains its settings and instance ID
across restarts and uses a separate broker endpoint. Windows chooses the
browser handler. Direct URI launches of each edition reach its
own Primary. Confirm that uninstall leaves external project and PDF files
and that a portable run with no installed handler uses the file fallback
without writing registry entries. Submit the original unsigned submission
package, checked against its SHA-256, for certification.

## Automated Store submission

Run the tooling on the Windows release VM. Preparation requires the
packaging prerequisites, the [native capture prerequisites](../tools/Screenshots/README.md)
and Node.js for the hero image.

```powershell
git fetch --tags
pwsh ./scripts/prepare-microsoft-store-release.ps1 -Tag vX.Y.Z
```

Preparation does not contact the Store. It builds the application and
captures localized screenshots in a separate worktree from the tag. The
current checkout produces the hero, exports the tag's release notes and
assembles the submission folder. On success the worktree is removed
unless `-KeepWorktree` is set. On failure it is retained for inspection.
Follow the command printed by the tool to remove that worktree before retry.

Review the MSIX, localized screenshots in Store order and `whats-new` text
under `artifacts/store-release/<version>_<UTC timestamp>/`. The
`release.json` manifest records the version, source and tooling commits,
package hash and screenshot order. The export keeps the tag's English and
German release notes. Text beyond the Store's 1,500-character limit uses
bullet titles only. Preparation stops if that still exceeds the limit.

```powershell
python scripts/submit_microsoft_store_release.py artifacts/store-release/<folder>
```

The command validates local contents and Store state before writing.
It requires a version newer than published, clones the published
submission, sets manual publication, replaces only the intended package,
localized screenshots and release notes, and verifies the saved state
before committing for certification. The comparison checks all other
submission fields after documented API normalization. A mismatch stops
before commit. Review certification in Partner Center and use **Publish
now** there.

### Submission journal

Use one release VM. The per-app journal
`%LOCALAPPDATA%\SpanDraft\store-9NVWB1M86PDZ.json` records operation state,
submission ID and uploaded content hashes. A lock prevents concurrent
runs on that computer. The journal stores no credentials or upload URLs.

After interruption, rerun the same command. A matching known draft can
continue. An unclear create or commit only reads and reports Store
state. A commit is never sent twice. If the tool stops in read-only
mode, check Partner Center first. Then use the token printed by the tool
to archive the journal:

```powershell
python scripts/submit_microsoft_store_release.py --clear-state <token>
```

When a known draft needs replacement, `--replace-draft <ID>` deletes
only the matching draft still in `PendingCommit` or `CommitFailed`, then
starts again. An unclear request blocks replacement. Do not edit an
API-created draft in Partner Center before the API commit.

### API credentials

The Partner Center product must have completed its first submission.
Grant a Microsoft Entra application the Partner Center **Manager** role.
Store `MS_STORE_TENANT_ID`, `MS_STORE_CLIENT_ID` and
`MS_STORE_CLIENT_SECRET` in the SpanDraft Bitwarden Secrets Manager
project (EU). Allow the VM's machine account to read them. Install
`bws` on PATH or in `%LOCALAPPDATA%\Programs\Bitwarden` and configure its
access token as the password of the generic Windows credential
`BitwardenSecretsManager`, user `DevelopmentAutomation`. Setting all
three environment variables overrides credential retrieval.

```powershell
python scripts/submit_microsoft_store_release.py --check-credentials
```
