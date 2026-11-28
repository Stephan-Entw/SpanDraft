param(
    [Parameter(Mandatory)]
    [string] $PackagePath,
    [string] $PreviousPackagePath,
    [string] $PreviousSourceRoot
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or $PSVersionTable.PSVersion.Major -lt 7) { throw 'The MSIX smoke test requires Windows and PowerShell 7.' }
if ([string]::IsNullOrEmpty($PreviousPackagePath) -ne [string]::IsNullOrEmpty($PreviousSourceRoot)) {
    throw 'An update test needs both -PreviousPackagePath and -PreviousSourceRoot (the clean source of that package).'
}
Import-Module Appx -UseWindowsPowerShell -ErrorAction Stop
$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'smoke-test-windows-common.ps1')
$helper = Join-Path $repoRoot 'tools/MicrosoftStore/SpanDraft.MicrosoftStore.csproj'
$exampleUri = 'spandraft://beispiel/kragarm'
$invalidUri = 'spandraft://beispiel/%65infeldtraeger'
$exampleTitles = @(Get-ExampleTitles -RepoRoot $repoRoot -ResourceName 'ExampleCantilever')
$startTitle = @(Get-ResourceString -RepoRoot $repoRoot -Name 'ApplicationTitle')[0]

function Build-PackageHelper {
    param([string] $Project)
    dotnet build $Project --configuration Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "Packaging helper build failed (exit code $LASTEXITCODE): $Project" }
}

# Each package is checked by the packaging helper of the source it was built from, so an older package keeps its own contract.
function Read-TestPackage {
    param([string] $Path, [string] $Helper)
    $file = Get-Item -LiteralPath $Path
    if ($file.PSIsContainer -or $file.Length -eq 0) { throw "Expected a non-empty MSIX: $Path" }
    $output = dotnet run --project $Helper --configuration Release --no-build -- verify $file.FullName
    if ($LASTEXITCODE -ne 0) { throw "MSIX validation failed: $Path" }
    $info = ($output -join "`n") | ConvertFrom-Json
    $signature = Get-AuthenticodeSignature -LiteralPath $file.FullName
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -cne $info.Publisher) {
        throw "A valid, already trusted local test signature matching the manifest Publisher is required: $Path. See docs/RELEASING.md."
    }
    return [pscustomobject]@{ Path = $file.FullName; Info = $info }
}

function Read-PreviousPackage {
    param([string] $Path, [string] $SourceRoot)
    $root = (Resolve-Path -LiteralPath $SourceRoot).Path
    $status = git -C $root status --porcelain=v1 --untracked-files=all
    if ($LASTEXITCODE -ne 0 -or $status) { throw "The previous package source must be a clean Git working tree: $root" }
    [xml] $properties = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
    $version = $properties.SelectSingleNode('//Version').InnerText
    $previousHelper = Join-Path $root 'tools/MicrosoftStore/SpanDraft.MicrosoftStore.csproj'
    Build-PackageHelper -Project $previousHelper
    $package = Read-TestPackage -Path $Path -Helper $previousHelper
    if ($package.Info.Version -cne "$version.0") { throw "The previous package $($package.Info.Version) was not built from $root ($version)." }
    return $package
}

Build-PackageHelper -Project $helper
$current = Read-TestPackage -Path $PackagePath -Helper $helper
$previous = if ($PreviousPackagePath) { Read-PreviousPackage -Path $PreviousPackagePath -SourceRoot $PreviousSourceRoot } else { $null }
if ($previous -and ($previous.Info.Name -cne $current.Info.Name -or $previous.Info.Publisher -cne $current.Info.Publisher -or
        $previous.Info.Architecture -cne $current.Info.Architecture -or [version]$previous.Info.Version -ge [version]$current.Info.Version)) {
    throw 'Update test requires the same Identity/Publisher/architecture and a strictly newer package version.'
}
$identity = $current.Info.Name
if (Get-AppxPackage -Name $identity) { throw 'Refusing to replace an existing SpanDraft MSIX. Use a disposable test account or VM.' }
if ((Get-SpanDraftProcesses).Count -ne 0) { throw 'Refusing to run while SpanDraft is already running.' }
foreach ($path in @('Programs/SpanDraft', 'SpanDraft')) {
    if (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA $path)) { throw "Existing SpanDraft installation or user data found: $path. Use a disposable test account or VM." }
}
foreach ($hive in @([Microsoft.Win32.RegistryHive]::CurrentUser, [Microsoft.Win32.RegistryHive]::LocalMachine)) {
    foreach ($view in @([Microsoft.Win32.RegistryView]::Registry32, [Microsoft.Win32.RegistryView]::Registry64)) {
        $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey($hive, $view)
        try {
            foreach ($subkey in @('Software\Microsoft\Windows\CurrentVersion\Uninstall\SpanDraft_is1', 'Software\Classes\.spandraft', $ProtocolKey, $UrlUserChoiceKey)) {
                $key = $registry.OpenSubKey($subkey)
                if ($key) { $key.Dispose(); throw "Existing SpanDraft installation or spandraft:// registration found: $hive/$subkey. Use a disposable test account or VM." }
            }
        } finally { $registry.Dispose() }
    }
}
if (-not (Test-NoResolution -Kind Protocol -Name 'spandraft')) { throw 'Another spandraft:// handler resolves in this profile. Use a disposable test account or VM.' }

function Get-TestInstallation {
    param($Expected)
    $installed = Get-AppxPackage -Name $identity
    if (-not $installed -or @($installed).Count -ne 1 -or $installed.Publisher -cne $Expected.Info.Publisher -or
        $installed.Version.ToString() -cne $Expected.Info.Version -or $installed.Architecture.ToString() -ine 'X64') {
        throw 'Installed package Identity, version or architecture does not match the tested MSIX.'
    }
    Assert-InstalledPayload -Installed $installed -PackagePath $Expected.Path
    return $installed
}

# Every payload file of this package is installed unchanged; only the package footprint files are excluded.
function Assert-InstalledPayload {
    param($Installed, [string] $PackagePath)
    $footprint = @('AppxManifest.xml', 'AppxBlockMap.xml', 'AppxSignature.p7x', '[Content_Types].xml')
    $archive = [IO.Compression.ZipFile]::OpenRead($PackagePath)
    try {
        $count = 0
        foreach ($entry in $archive.Entries) {
            if ($entry.FullName.EndsWith('/')) { continue }
            $path = [Uri]::UnescapeDataString($entry.FullName.Replace('\', '/'))
            if ($footprint -ccontains $path -or $path.StartsWith('AppxMetadata/', [StringComparison]::Ordinal)) { continue }
            $file = Join-Path $Installed.InstallLocation $path
            if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing installed payload file: $path" }
            $stream = $entry.Open()
            try { $expected = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) } finally { $stream.Dispose() }
            if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -cne $expected) { throw "Installed payload differs from the package: $path" }
            $count++
        }
        if ($count -eq 0) { throw 'The package contains no payload.' }
    } finally {
        $archive.Dispose()
    }
}

# The package-private app data the packaged application created itself (AppData virtualization).
function Get-PackageDataScopeId {
    param($Installed)
    $metadata = Join-Path $env:LOCALAPPDATA "Packages/$($Installed.PackageFamilyName)/LocalCache/Local/SpanDraft/instance.json"
    if (-not (Test-Path -LiteralPath $metadata -PathType Leaf)) { throw "The packaged application created no instance metadata at $metadata." }
    $id = (Get-Content -LiteralPath $metadata -Raw | ConvertFrom-Json).DataScopeId
    if ($id -cnotmatch '\A[0-9a-f]{32}\z') { throw "Invalid DataScopeId in ${metadata}: '$id'" }
    return $id
}

$script:application = $null
function Start-TestApplication {
    param($Installed)
    $executable = Join-Path $Installed.InstallLocation 'SpanDraft.Desktop.exe'
    $started = [DateTime]::Now.AddSeconds(-1)
    Start-Process -FilePath explorer.exe -ArgumentList "shell:AppsFolder\$($Installed.PackageFamilyName)!$($current.Info.ApplicationId)" | Out-Null
    $process = Wait-Until -Description 'a fresh SpanDraft process from the registered package location' {
        $candidates = @(Get-SpanDraftProcesses)
        if ($candidates.Count -eq 1 -and $candidates[0].Path -ieq $executable -and $candidates[0].StartTime -ge $started) { $candidates[0] }
    }
    $null = $process.Handle
    $script:application = $process
    $null = Wait-Until -Description 'the start window' { (Get-WorkspaceWindows -ProcessId $process.Id | Where-Object Title -ceq $startTitle) }
}

function Test-UriActivation {
    param($Installed)
    $executable = Join-Path $Installed.InstallLocation 'SpanDraft.Desktop.exe'
    $primary = Start-UriPrimary -Uri $exampleUri -Executable $executable
    $script:application = $primary.Process
    $null = Wait-ExampleWindow -Primary $primary -Titles $exampleTitles
    Invoke-WarmUri -Primary $primary -Uri $exampleUri -Titles $exampleTitles
    Close-ProcessGracefully -Process $primary.Process
}

$installationAttempted = $false
$ownedPackageFamily = $null
try {
    $first = if ($previous) { $previous } else { $current }
    $installationAttempted = $true
    Add-AppxPackage -Path $first.Path -ErrorAction Stop
    $installed = Get-TestInstallation -Expected $first
    $ownedPackageFamily = $installed.PackageFamilyName
    Start-TestApplication -Installed $installed
    Close-ProcessGracefully -Process $script:application
    if ($previous) {
        # The older package declares no protocol; its own contract proved that, the OS resolution must agree.
        if (-not (Test-NoResolution -Kind Protocol -Name 'spandraft')) { throw 'The previous package unexpectedly resolves spandraft://.' }
        $stateDirectory = Join-Path $env:LOCALAPPDATA "Packages/$ownedPackageFamily/LocalState"
        New-Item -ItemType Directory -Path $stateDirectory -Force | Out-Null
        $marker = Join-Path $stateDirectory "DEV-23-smoke-$([Guid]::NewGuid().ToString('N')).txt"
        $markerValue = [Guid]::NewGuid().ToString('N')
        Set-Content -LiteralPath $marker -Value $markerValue -Encoding utf8
        Add-AppxPackage -Path $current.Path -ErrorAction Stop
        $installed = Get-TestInstallation -Expected $current
        if ($installed.PackageFamilyName -cne $ownedPackageFamily -or (Get-Content -LiteralPath $marker -Raw).Trim() -cne $markerValue) {
            throw 'Package family or smoke-test package data changed during update.'
        }
        Start-TestApplication -Installed $installed
        Close-ProcessGracefully -Process $script:application
        $dataScopeId = Get-PackageDataScopeId -Installed $installed
        Start-TestApplication -Installed $installed
        Close-ProcessGracefully -Process $script:application
        if ((Get-PackageDataScopeId -Installed $installed) -cne $dataScopeId) { throw 'The DataScopeId changed across a restart after the update.' }
        Remove-Item -LiteralPath $marker
    }
    Test-UriActivation -Installed $installed
    if (-not $previous) {
        $executable = Join-Path $installed.InstallLocation 'SpanDraft.Desktop.exe'
        $primary = Start-UriPrimary -Uri $invalidUri -Executable $executable
        $script:application = $primary.Process
        Close-RequestMessage -Primary $primary -StartTitle $startTitle
        Close-ProcessGracefully -Process $primary.Process
    }
    Remove-AppxPackage -Package $installed.PackageFullName -ErrorAction Stop
    if (Get-AppxPackage -Name $identity) { throw 'Package registration remains after uninstallation.' }
    if (-not (Test-NoResolution -Kind Protocol -Name 'spandraft')) { throw 'spandraft:// still resolves after uninstallation.' }
    $installationAttempted = $false
    Remove-PackageResidue
    Write-Host 'MSIX smoke test passed: package contract and signature, installation and payload, registered launch, spandraft:// cold and warm start with unchanged arguments, invalid-link handling, optional update with package data and DataScopeId, uninstallation.'
    Write-Host 'Help links, message texts, unsaved projects, file association, settings across a real update and Store/installer coexistence still require the manual checks in docs/RELEASING.md.'
} finally {
    try { Stop-ProcessForCleanup -Process $script:application } finally {
        if ($installationAttempted) {
            $remaining = Get-AppxPackage -Name $identity
            if ($remaining -and $remaining.Publisher -ceq $current.Info.Publisher -and
                ($null -eq $ownedPackageFamily -or $remaining.PackageFamilyName -ceq $ownedPackageFamily)) {
                Remove-AppxPackage -Package $remaining.PackageFullName -ErrorAction Stop
            }
            Remove-PackageResidue -Cleanup
        }
    }
}
