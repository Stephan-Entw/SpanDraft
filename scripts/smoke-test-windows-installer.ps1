param(
    [Parameter(Mandatory)]
    [string] $InstallerPath,
    # Release is the compact release gate; the other scenarios are explicit platform integration checks (docs/RELEASING.md).
    [ValidateSet('Release', 'Update', 'PathChange', 'RegistryConflicts', 'MachineHandler', 'UriHandover')]
    [string] $Scenario = 'Release',
    [string] $PreviousInstallerPath
)

$ErrorActionPreference = 'Stop'

if (-not $IsWindows) { throw 'The installer smoke test requires Windows and PowerShell 7.' }
if (($Scenario -eq 'Update') -eq [string]::IsNullOrEmpty($PreviousInstallerPath)) {
    throw '-PreviousInstallerPath is required for, and only valid with, -Scenario Update.'
}
$elevated = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ($Scenario -eq 'MachineHandler' -and -not $elevated) { throw 'The MachineHandler scenario writes a test handler to HKLM and needs an elevated PowerShell.' }
$installer = Get-Item -LiteralPath $InstallerPath
if ($installer.PSIsContainer -or $installer.Length -eq 0) { throw 'Expected a non-empty installer file.' }
$previousInstaller = if ($PreviousInstallerPath) { Get-Item -LiteralPath $PreviousInstallerPath } else { $null }
if ($previousInstaller -and ($previousInstaller.PSIsContainer -or $previousInstaller.Length -eq 0)) { throw 'Expected a non-empty previous installer file.' }

$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'smoke-test-windows-common.ps1')
$installDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs/SpanDraft'
$alternateDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) "Programs/SpanDraft smoke $([Guid]::NewGuid().ToString('N'))"
$sourceIcon = Join-Path $repoRoot 'src/SpanDraft.Desktop/Assets/ProjectFileIcon/spandraft-project.ico'
$fixture = Get-Item -LiteralPath (Join-Path $repoRoot 'tests/SpanDraft.Tests/Fixtures/V1/rectangle.spandraft')
$testDirectory = Join-Path ([IO.Path]::GetTempPath()) "SpanDraft smoke $([Guid]::NewGuid().ToString('N'))"
$projectPath = Join-Path $testDirectory 'Shell opened project.spandraft'
$associationKeys = @(
    'Registry::HKEY_CURRENT_USER\Software\Classes\.spandraft'
    'Registry::HKEY_CURRENT_USER\Software\Classes\SpanDraft.Project'
)
$startMenuShortcut = Join-Path ([Environment]::GetFolderPath('Programs', 'DoNotVerify')) 'SpanDraft.lnk'
$desktopShortcuts = @(
    (Join-Path ([Environment]::GetFolderPath('DesktopDirectory', 'DoNotVerify')) 'SpanDraft.lnk')
    (Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory', 'DoNotVerify')) 'SpanDraft.lnk')
)
$exampleUri = 'spandraft://beispiel/kragarm'
$exampleTitles = @(Get-ExampleTitles -RepoRoot $repoRoot -ResourceName 'ExampleCantilever')
$startTitle = @(Get-ResourceString -RepoRoot $repoRoot -Name 'ApplicationTitle')[0]
$foreignExecutable = 'C:\SpanDraft smoke foreign handler\Other.exe'

foreach ($path in @($installDirectory, $alternateDirectory, $startMenuShortcut) + $desktopShortcuts) {
    if (Test-Path -LiteralPath $path) { throw "Refusing to touch an existing installation or shortcut: $path" }
}
if ((Get-SpanDraftProcesses).Count -ne 0) { throw 'Refusing to run while SpanDraft is already running.' }
# Active recovery slots are the two legacy files next to the data and project-/setup-<id>.json directly in Recovery\.
# Only file names are inspected: the smoke test never reads, moves or deletes recovery data. Recovery\Discarded alone is no active slot.
$dataDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SpanDraft'
$recoveryDirectory = Join-Path $dataDirectory 'Recovery'
$activeRecovery = @(
    foreach ($name in @('recovery.json', 'setup-recovery.json')) {
        $path = Join-Path $dataDirectory $name
        if (Test-Path -LiteralPath $path) { $path }
    }
    if (Test-Path -LiteralPath $recoveryDirectory -PathType Container) {
        Get-ChildItem -LiteralPath $recoveryDirectory -File |
            Where-Object { $_.Name -cmatch '^(project|setup)-[0-9a-f]{32}\.json$' } |
            ForEach-Object FullName
    }
)
if ($activeRecovery.Count -gt 0) { throw "Refusing to touch existing recovery data: $($activeRecovery -join ', ')" }
# Inno can reuse a previously registered custom directory instead of its default.
foreach ($hive in @([Microsoft.Win32.RegistryHive]::CurrentUser, [Microsoft.Win32.RegistryHive]::LocalMachine)) {
    foreach ($view in @([Microsoft.Win32.RegistryView]::Registry32, [Microsoft.Win32.RegistryView]::Registry64)) {
        $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey($hive, $view)
        try {
            foreach ($subkey in @(
                'Software\Microsoft\Windows\CurrentVersion\Uninstall\SpanDraft_is1'
                'Software\Classes\.spandraft'
                'Software\Classes\SpanDraft.Project'
                'Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.spandraft\UserChoice'
                $ProtocolKey
                $UrlUserChoiceKey
            )) {
                $key = $registry.OpenSubKey($subkey)
                if ($key) {
                    $key.Dispose()
                    throw "Refusing to touch an existing installation, file association or spandraft:// registration: $hive/$subkey"
                }
            }
        } finally {
            $registry.Dispose()
        }
    }
}
$dataDirectoryExisted = Test-Path -LiteralPath $dataDirectory
if ($Scenario -ne 'Release') {
    if ($dataDirectoryExisted) { throw "Integration scenarios need a disposable profile without SpanDraft data: $dataDirectory" }
    if (-not (Test-NoResolution -Kind Protocol -Name 'spandraft')) { throw 'Another spandraft:// handler resolves in this profile. Use a disposable profile.' }
}

function Get-Executable { param([string] $Directory) Join-Path $Directory 'SpanDraft.Desktop.exe' }

function Assert-AssociationValue {
    param([string] $Path, [string] $Expected)
    $key = Get-Item -LiteralPath $Path
    try {
        $actual = $key.GetValue('')
        if ($actual -cne $Expected) { throw "Unexpected association value at ${Path}: '$actual'; expected '$Expected'." }
    } finally {
        $key.Dispose()
    }
}

$script:application = $null
$script:installCount = 0
$script:installedDirectories = [Collections.Generic.List[string]]::new()
$script:ownedRegistryFakes = [Collections.Generic.List[object]]::new()
$script:ownedDirectories = [Collections.Generic.List[string]]::new()

function Install-TestApplication {
    param([IO.FileInfo] $Setup, [string] $Directory = $installDirectory)
    $script:installCount++
    $log = Join-Path $testDirectory "setup-$($script:installCount).log"
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/LOG=`"$log`"")
    if ($Directory -ne $installDirectory) { $arguments += "/DIR=`"$Directory`"" }
    if (-not $script:installedDirectories.Contains($Directory)) { $script:installedDirectories.Add($Directory) }
    # Not $setup: PowerShell names are case-insensitive, so that would assign to the typed parameter $Setup.
    $run = Start-Process -FilePath $Setup.FullName -ArgumentList $arguments -PassThru -Wait
    if ($run.ExitCode -ne 0) { throw "Installation failed (exit code $($run.ExitCode)); see $log." }
}

function Uninstall-TestApplication {
    param([string] $Directory = $installDirectory, [switch] $ExpectProtocolRemoved)
    $log = Join-Path $testDirectory "uninstall-$([Guid]::NewGuid().ToString('N')).log"
    $process = Start-Process -FilePath (Join-Path $Directory 'unins000.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$log`"" -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Uninstallation failed (exit code $($process.ExitCode)); see $log." }
    $null = $script:installedDirectories.Remove($Directory)
    # Inno's temporary uninstaller can finish removing files after its launcher exits. The own registration counts as removed
    # once the key was seen absent: Windows can write the empty residue back afterwards (Test-NoUserHandler).
    $progress = @{ ProtocolGone = -not $ExpectProtocolRemoved; Remaining = @() }
    try {
        $null = Wait-Until -Seconds 20 -Description 'installed files, shortcut and own registrations to be removed' {
            $progress.Remaining = @(@((Get-Executable $Directory), (Join-Path $Directory 'spandraft-project.ico'), $startMenuShortcut) + $associationKeys |
                Where-Object { Test-Path -LiteralPath $_ })
            if (-not $progress.ProtocolGone -and @(Get-ProtocolSnapshot).Count -eq 0) { $progress.ProtocolGone = $true }
            $progress.Remaining.Count -eq 0 -and $progress.ProtocolGone
        }
    } catch {
        throw "$($_.Exception.Message) Remaining: $(if ($progress.Remaining) { $progress.Remaining -join ', ' } else { 'none' }); own registration seen removed: $($progress.ProtocolGone); spandraft now: $(@(Get-ProtocolSnapshot) -join ' ; ')"
    }
}

# No per-user handler: the key is absent or holds only the empty residue Windows writes back (see Get-PackageResidueSnapshot).
function Test-NoUserHandler {
    $snapshot = @(Get-ProtocolSnapshot)
    $snapshot.Count -eq 0 -or ($snapshot -join "`n") -ceq (@(Get-PackageResidueSnapshot -Kind Protocol) -join "`n")
}

function Assert-InstalledFiles {
    param([string] $Directory)
    foreach ($relativePath in @('SpanDraft.Desktop.exe', 'spandraft-project.ico', 'THIRD_PARTY_NOTICES.txt', 'LICENSE', 'Help/de/index.html', 'Help/en/index.html', 'unins000.exe')) {
        $path = Join-Path $Directory $relativePath
        if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -eq 0) {
            throw "Missing or empty installed file: $path"
        }
    }
    $copies = [Collections.Generic.List[object]]::new()
    $copies.Add([pscustomobject]@{ Installed = (Join-Path $Directory 'LICENSE'); Source = (Join-Path $repoRoot 'LICENSE'); Message = 'The installed license differs from the repository LICENSE.' })
    $copies.Add([pscustomobject]@{ Installed = (Join-Path $Directory 'spandraft-project.ico'); Source = $sourceIcon; Message = 'The installed project icon differs from the checked-in ICO.' })
    # The examples the offline help links as spandraft://beispiel/<id> and offers as file fallback.
    $examples = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'help/assets') -Filter '*.spandraft' -Recurse -File)
    if ($examples.Count -ne 6) { throw "Expected the six bundled help examples in help/assets, found $($examples.Count)." }
    foreach ($example in $examples) {
        $relative = [IO.Path]::GetRelativePath((Join-Path $repoRoot 'help/assets'), $example.FullName)
        $copies.Add([pscustomobject]@{ Installed = (Join-Path $Directory "Help/assets/$relative"); Source = $example.FullName; Message = "Missing or changed bundled example: $relative" })
    }
    foreach ($copy in $copies) {
        if (-not (Test-Path -LiteralPath $copy.Installed -PathType Leaf) -or
            (Get-FileHash -LiteralPath $copy.Installed).Hash -cne (Get-FileHash -LiteralPath $copy.Source).Hash) { throw $copy.Message }
    }
}

function Assert-FileAssociation {
    param([string] $Directory)
    Assert-AssociationValue -Path $associationKeys[0] -Expected 'SpanDraft.Project'
    Assert-AssociationValue -Path $associationKeys[1] -Expected 'SpanDraft Project'
    Assert-AssociationValue -Path "$($associationKeys[1])\DefaultIcon" -Expected "`"$(Join-Path $Directory 'spandraft-project.ico')`",0"
    Assert-AssociationValue -Path "$($associationKeys[1])\shell\open\command" -Expected "`"$(Get-Executable $Directory)`" `"%1`""
}

function Get-ProtocolSnapshot { Get-RegistrySnapshot -Hive CurrentUser -Path $ProtocolKey }

function Assert-OwnedProtocol {
    param([string] $Directory)
    Assert-RegistrySnapshot -Expected @(Get-OwnedProtocolSnapshot -Directory $Directory) -Actual @(Get-ProtocolSnapshot) -Description "the own spandraft:// registration for $Directory"
}

function Test-ProjectShellOpen {
    param([string] $Directory)
    Copy-Item -LiteralPath $fixture.FullName -Destination $projectPath -Force
    $start = [System.Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $projectPath
    $start.WorkingDirectory = $testDirectory
    $start.UseShellExecute = $true
    $start.Verb = 'open'
    $script:application = [System.Diagnostics.Process]::Start($start)
    if ($null -eq $script:application) { throw 'The Windows shell did not return a SpanDraft process.' }
    $null = $script:application.Handle
    if ($script:application.WaitForExit(5000)) {
        throw "The installed application exited during startup (exit code $($script:application.ExitCode))."
    }
    $expectedTitle = "$([IO.Path]::GetFileName($projectPath)) — $startTitle"
    $null = Wait-Until -Description "the shell-opened project window '$expectedTitle'" {
        $script:application.Refresh()
        if ($script:application.HasExited) { throw 'SpanDraft exited before loading the shell-opened project.' }
        $script:application.MainWindowTitle -ceq $expectedTitle
    }
    if ($script:application.MainModule.FileName -ine (Get-Executable $Directory)) {
        throw "Shell-open started '$($script:application.MainModule.FileName)' instead of the installed application."
    }
    Close-ProcessGracefully -Process $script:application
}

function Test-UriActivation {
    param([string] $Directory)
    $primary = Start-UriPrimary -Uri $exampleUri -Executable (Get-Executable $Directory)
    $script:application = $primary.Process
    $null = Wait-ExampleWindow -Primary $primary -Titles $exampleTitles
    Invoke-WarmUri -Primary $primary -Uri $exampleUri -Titles $exampleTitles
    Close-ProcessGracefully -Process $primary.Process
}

function Get-RawProtocolResolution {
    $value = $null
    $result = [SpanDraftSmoke.Native]::QueryAssociation([uint32] (0x400 -bor 0x20 -bor 0x1000), [uint32] 1, 'spandraft', [ref] $value)
    '0x{0:X8}|{1}' -f $result, $value
}

# A registration this test writes itself; it is removed again only while it is still exactly what the test wrote.
function New-OwnedRegistryFake {
    param([Microsoft.Win32.RegistryHive] $Hive, [scriptblock] $Write)
    $base = [Microsoft.Win32.RegistryKey]::OpenBaseKey($Hive, [Microsoft.Win32.RegistryView]::Registry64)
    try {
        $root = $base.CreateSubKey($ProtocolKey)
        try { & $Write $root } finally { $root.Dispose() }
    } finally {
        $base.Dispose()
    }
    $fake = [pscustomobject]@{ Hive = $Hive; Snapshot = @(Get-RegistrySnapshot -Hive $Hive -Path $ProtocolKey) }
    $script:ownedRegistryFakes.Add($fake)
    $fake
}

function Remove-OwnedRegistryFake {
    param($Fake)
    $actual = @(Get-RegistrySnapshot -Hive $Fake.Hive -Path $ProtocolKey)
    if (($actual -join "`n") -cne ($Fake.Snapshot -join "`n")) {
        throw "The test-owned $($Fake.Hive) spandraft:// registration changed; it is left in place."
    }
    $base = [Microsoft.Win32.RegistryKey]::OpenBaseKey($Fake.Hive, [Microsoft.Win32.RegistryView]::Registry64)
    try { $base.DeleteSubKeyTree($ProtocolKey) } finally { $base.Dispose() }
    $null = $script:ownedRegistryFakes.Remove($Fake)
}

function Write-ProtocolTree {
    param([Microsoft.Win32.RegistryKey] $Root, [string] $Description, [string] $Executable, [switch] $WithIcon)
    $Root.SetValue('', $Description, [Microsoft.Win32.RegistryValueKind]::String)
    $Root.SetValue('URL Protocol', '', [Microsoft.Win32.RegistryValueKind]::String)
    if ($WithIcon) {
        $icon = $Root.CreateSubKey('DefaultIcon')
        try { $icon.SetValue('', "`"$Executable`",0", [Microsoft.Win32.RegistryValueKind]::String) } finally { $icon.Dispose() }
    }
    $command = $Root.CreateSubKey('shell\open\command')
    try { $command.SetValue('', "`"$Executable`" `"%1`"", [Microsoft.Win32.RegistryValueKind]::String) } finally { $command.Dispose() }
}

# Each variant breaks exactly one condition of the installer's ownership contract for the default installation directory.
$conflictVariants = [ordered]@{
    'foreign command' = { param($root) Write-ProtocolTree -Root $root -Description 'URL:SpanDraft Protocol' -Executable (Get-Executable $installDirectory) -WithIcon
        $command = $root.OpenSubKey('shell\open\command', $true); try { $command.SetValue('', "`"$foreignExecutable`" `"%1`"", 'String') } finally { $command.Dispose() } }
    'incomplete' = { param($root) Write-ProtocolTree -Root $root -Description 'URL:SpanDraft Protocol' -Executable (Get-Executable $installDirectory) -WithIcon
        $command = $root.OpenSubKey('shell\open\command', $true); try { $command.DeleteValue('') } finally { $command.Dispose() } }
    'additional verb' = { param($root) Write-ProtocolTree -Root $root -Description 'URL:SpanDraft Protocol' -Executable (Get-Executable $installDirectory) -WithIcon
        $verb = $root.CreateSubKey('shell\edit\command'); try { $verb.SetValue('', "`"$foreignExecutable`" `"%1`"", 'String') } finally { $verb.Dispose() } }
    'additional value' = { param($root) Write-ProtocolTree -Root $root -Description 'URL:SpanDraft Protocol' -Executable (Get-Executable $installDirectory) -WithIcon
        $root.SetValue('EditFlags', 2, [Microsoft.Win32.RegistryValueKind]::DWord) }
    'expandable command' = { param($root) Write-ProtocolTree -Root $root -Description 'URL:SpanDraft Protocol' -Executable (Get-Executable $installDirectory) -WithIcon
        $command = $root.OpenSubKey('shell\open\command', $true)
        try { $command.SetValue('', "`"$(Get-Executable $installDirectory)`" `"%1`"", [Microsoft.Win32.RegistryValueKind]::ExpandString) } finally { $command.Dispose() } }
    'foreign icon' = { param($root) Write-ProtocolTree -Root $root -Description 'URL:SpanDraft Protocol' -Executable (Get-Executable $installDirectory) -WithIcon
        $icon = $root.OpenSubKey('DefaultIcon', $true); try { $icon.SetValue('', "`"$foreignExecutable`",0", 'String') } finally { $icon.Dispose() } }
}

$uriHandoverCases = @(
    # Observed on Windows 11: the shell lowercases the scheme and passes everything after it unchanged.
    @{ Uri = 'SpanDraft://Beispiel/kragarm'; Argument = 'spandraft://Beispiel/kragarm'; Opens = 'ExampleCantilever' }
    @{ Uri = 'spandraft://beispiel/unbekannt'; Opens = $false }
    @{ Uri = 'spandraft://beispiel/%65infeldtraeger'; Opens = $false }
    # Observed on Windows 11: the shell removes the dot segment, so the equivalent valid link arrives and opens the example.
    @{ Uri = 'spandraft://beispiel/./einfeldtraeger'; Argument = 'spandraft://beispiel/einfeldtraeger'; Opens = 'ExampleSimplySupportedBeam' }
    @{ Uri = 'spandraft://beispiel/einfeldtraeger/'; Opens = $false }
    @{ Uri = 'spandraft://beispiel/einfeldtraeger?x=1'; Opens = $false }
    @{ Uri = 'spandraft://beispiel/einfeldtraeger#top'; Opens = $false }
)

$succeeded = $false
try {
    $null = New-Item -ItemType Directory -Path $testDirectory
    switch ($Scenario) {
        'Release' {
            Install-TestApplication -Setup $installer
            Assert-InstalledFiles -Directory $installDirectory
            Assert-FileAssociation -Directory $installDirectory
            Assert-OwnedProtocol -Directory $installDirectory
            if (-not (Test-Path -LiteralPath $startMenuShortcut -PathType Leaf)) { throw 'The Start menu shortcut is missing.' }
            foreach ($path in $desktopShortcuts) {
                if (Test-Path -LiteralPath $path) { throw "Silent installation unexpectedly created a desktop shortcut: $path" }
            }
            Test-ProjectShellOpen -Directory $installDirectory
            Test-UriActivation -Directory $installDirectory
            Uninstall-TestApplication -ExpectProtocolRemoved
        }
        'Update' {
            Install-TestApplication -Setup $previousInstaller
            # Windows can write the empty residue back on the association change of this installation; it is no handler.
            if (-not (Test-NoUserHandler)) { throw 'The previous installer already registers spandraft://; it cannot prove the update path.' }
            if (@(Get-ProtocolSnapshot).Count -ne 0) { Write-Host 'Observation: Windows wrote the empty spandraft residue during the previous installation.' }
            Install-TestApplication -Setup $installer
            Assert-InstalledFiles -Directory $installDirectory
            Assert-FileAssociation -Directory $installDirectory
            Assert-OwnedProtocol -Directory $installDirectory
            Test-UriActivation -Directory $installDirectory
            Install-TestApplication -Setup $installer
            Assert-OwnedProtocol -Directory $installDirectory
            Uninstall-TestApplication -ExpectProtocolRemoved
        }
        'PathChange' {
            Install-TestApplication -Setup $installer
            $script:ownedDirectories.Add($installDirectory)
            Assert-OwnedProtocol -Directory $installDirectory
            Install-TestApplication -Setup $installer -Directory $alternateDirectory
            $script:ownedDirectories.Add($alternateDirectory)
            Assert-OwnedProtocol -Directory $alternateDirectory
            Assert-FileAssociation -Directory $alternateDirectory
            Test-UriActivation -Directory $alternateDirectory
            # Inno Setup installs into the new directory and does not move or remove the previous one.
            if (Test-Path -LiteralPath (Get-Executable $installDirectory)) {
                Write-Host "Observation: the previous installation directory remains after installing elsewhere: $installDirectory"
            }
            $null = $script:installedDirectories.Remove($installDirectory)
            Uninstall-TestApplication -Directory $alternateDirectory -ExpectProtocolRemoved
        }
        'RegistryConflicts' {
            foreach ($variant in $conflictVariants.GetEnumerator()) {
                $fake = New-OwnedRegistryFake -Hive CurrentUser -Write $variant.Value
                $resolution = Get-RawProtocolResolution
                Install-TestApplication -Setup $installer
                Assert-RegistrySnapshot -Expected $fake.Snapshot -Actual @(Get-ProtocolSnapshot) -Description "'$($variant.Key)' after installation"
                if ((Get-RawProtocolResolution) -cne $resolution) { throw "The spandraft:// resolution changed for '$($variant.Key)' after installation." }
                Uninstall-TestApplication
                Assert-RegistrySnapshot -Expected $fake.Snapshot -Actual @(Get-ProtocolSnapshot) -Description "'$($variant.Key)' after uninstallation"
                Remove-OwnedRegistryFake -Fake $fake
                Write-Host "Registry conflict '$($variant.Key)' left unchanged by installation and uninstallation."
            }
            # The residue of a removed package is no handler: the installer registers over it and removes it with its own registration.
            $residue = New-OwnedRegistryFake -Hive CurrentUser -Write { param($root) $root.SetValue('URL Protocol', '', [Microsoft.Win32.RegistryValueKind]::String) }
            Assert-RegistrySnapshot -Expected @(Get-PackageResidueSnapshot -Kind Protocol) -Actual $residue.Snapshot -Description 'the package residue fake'
            Install-TestApplication -Setup $installer
            $null = $script:ownedRegistryFakes.Remove($residue)
            Assert-OwnedProtocol -Directory $installDirectory
            if ((Get-Association -Kind Protocol -Name 'spandraft' -Property Command).Value -cne "`"$(Get-Executable $installDirectory)`" `"%1`"") {
                throw 'spandraft:// does not resolve to the installation registered over the package residue.'
            }
            Uninstall-TestApplication -ExpectProtocolRemoved
            Write-Host 'The residue of a removed package was replaced by the own registration and removed with it.'
        }
        'MachineHandler' {
            $writeMachineHandler = { param($root) Write-ProtocolTree -Root $root -Description 'URL:Machine handler' -Executable $foreignExecutable }
            $machine = New-OwnedRegistryFake -Hive LocalMachine -Write $writeMachineHandler
            if ((Get-Association -Kind Protocol -Name 'spandraft' -Property Command).Value -cne "`"$foreignExecutable`" `"%1`"") {
                throw 'The test machine handler does not resolve; the scenario cannot prove precedence.'
            }
            Install-TestApplication -Setup $installer
            if (-not (Test-NoUserHandler)) { throw 'The installer created a per-user registration although a machine handler exists.' }
            Assert-RegistrySnapshot -Expected $machine.Snapshot -Actual @(Get-RegistrySnapshot -Hive LocalMachine -Path $ProtocolKey) -Description 'the machine handler'
            Uninstall-TestApplication
            if (-not (Test-NoUserHandler)) { throw 'A per-user registration appeared during uninstallation.' }
            Remove-OwnedRegistryFake -Fake $machine

            Install-TestApplication -Setup $installer
            Assert-OwnedProtocol -Directory $installDirectory
            $machine = New-OwnedRegistryFake -Hive LocalMachine -Write $writeMachineHandler
            Install-TestApplication -Setup $installer
            Assert-OwnedProtocol -Directory $installDirectory
            Assert-RegistrySnapshot -Expected $machine.Snapshot -Actual @(Get-RegistrySnapshot -Hive LocalMachine -Path $ProtocolKey) -Description 'the machine handler'
            Uninstall-TestApplication -ExpectProtocolRemoved
            Assert-RegistrySnapshot -Expected $machine.Snapshot -Actual @(Get-RegistrySnapshot -Hive LocalMachine -Path $ProtocolKey) -Description 'the machine handler'
            Remove-OwnedRegistryFake -Fake $machine
        }
        'UriHandover' {
            Install-TestApplication -Setup $installer
            Assert-OwnedProtocol -Directory $installDirectory
            # Every case runs even after a failure, so one run reports what the shell hands over for all of them.
            $results = foreach ($case in $uriHandoverCases) {
                $argument = if ($case.Argument) { $case.Argument } else { $case.Uri }
                $outcome = @(try {
                    $primary = Start-UriPrimary -Uri $case.Uri -Argument $argument -Executable (Get-Executable $installDirectory)
                    $script:application = $primary.Process
                    if ($case.Opens) { $null = Wait-ExampleWindow -Primary $primary -Titles @(Get-ExampleTitles -RepoRoot $repoRoot -ResourceName $case.Opens) }
                    else { Close-RequestMessage -Primary $primary -StartTitle $startTitle }
                    Close-ProcessGracefully -Process $primary.Process
                    'passed'
                } catch {
                    $message = $_.Exception.Message
                    foreach ($process in @(Get-SpanDraftProcesses)) { Stop-ProcessForCleanup -Process $process }
                    "FAILED: $message"
                })[-1]
                '{0,-45} {1}' -f $case.Uri, $outcome
            }
            $results | ForEach-Object { Write-Host $_ }
            if (@($results | Where-Object { $_ -match ' FAILED: ' }).Count -ne 0) { throw 'At least one URI hand-over case failed; see the table above.' }
            Uninstall-TestApplication -ExpectProtocolRemoved
        }
    }
    $succeeded = $true
    Write-Host "Installer smoke test passed ($Scenario)."
} finally {
    try {
        Stop-ProcessForCleanup -Process $script:application
    } catch {
        Write-Warning "Smoke-test process cleanup failed: $($_.Exception.Message)"
    }
    foreach ($directory in @($script:installedDirectories)) {
        if (Test-Path -LiteralPath (Join-Path $directory 'unins000.exe') -PathType Leaf) {
            try { Uninstall-TestApplication -Directory $directory } catch { Write-Warning "Smoke-test installation cleanup failed: $($_.Exception.Message)" }
        }
    }
    foreach ($fake in @($script:ownedRegistryFakes)) {
        try { Remove-OwnedRegistryFake -Fake $fake } catch { Write-Warning $_.Exception.Message }
    }
    foreach ($directory in @($script:ownedDirectories)) {
        if (Test-Path -LiteralPath $directory) { Remove-Item -LiteralPath $directory -Recurse -Force }
    }
    if (-not $dataDirectoryExisted -and (Test-Path -LiteralPath $dataDirectory) -and (Get-SpanDraftProcesses).Count -eq 0) {
        Remove-Item -LiteralPath $dataDirectory -Recurse -Force
    }
    if (-not $succeeded) {
        foreach ($log in @(Get-ChildItem -LiteralPath $testDirectory -Filter '*.log' -File -ErrorAction SilentlyContinue)) {
            Write-Host "---- $($log.Name) (last 40 lines)"
            Get-Content -LiteralPath $log.FullName -Tail 40 | Write-Host
        }
    }
    if (Test-Path -LiteralPath $testDirectory) { Remove-Item -LiteralPath $testDirectory -Recurse -Force }
}
