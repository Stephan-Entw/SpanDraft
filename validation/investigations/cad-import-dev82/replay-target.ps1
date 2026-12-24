param(
    [Parameter(Mandatory)] [string] $Inventor,
    [Parameter(Mandatory)] [string] $Practical,
    [Parameter(Mandatory)] [string] $ArchitectureCaptures,
    [string] $LibreDwgBin
)

$ErrorActionPreference = 'Stop'
$stage = $PSScriptRoot
$work = Join-Path $stage ("bin/target-" + [guid]::NewGuid().ToString('N'))
$probe = Join-Path $stage 'bin/Release/net10.0/CadImportProbe.dll'
$kernel = Join-Path $stage 'kernel/bin/Release/net10.0/KernelProbe.dll'
$convert = if ($LibreDwgBin) { Join-Path $LibreDwgBin 'dxf2dwg.exe' } else { 'dxf2dwg' }
$decode = if ($LibreDwgBin) { Join-Path $LibreDwgBin 'dwgread.exe' } else { 'dwgread' }

function Run-Checked([string] $Executable, [string[]] $Arguments) {
    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Executable exited with code $LASTEXITCODE" }
}

$seed = "$work/seed"
Run-Checked python @("$stage/architecture-control.py", $seed)
Run-Checked python @("$stage/reader-controls.py", "$seed/architecture-rectangle.dxf", "$work/controls", $Inventor, $Practical)
foreach ($case in @('root', 'clip', 'known-clip')) {
    Run-Checked $convert @('--as', 'r2000', '-o', "$work/controls/reader-$case.dwg", "$work/controls/reader-$case.dxf") *> "$work/$case-conversion.log"
    Run-Checked $decode @('-O', 'JSON', '-o', "$work/$case-dwg.json", "$work/controls/reader-$case.dwg") *> "$work/$case-decode.log"
}

$fixtures = Join-Path $stage '../../../tests/SpanDraft.Tests/Fixtures/CadImport'
Copy-Item -LiteralPath "$fixtures/07-oda-transform-2018.dwg" -Destination "$work/controls"
Run-Checked dotnet @('build', "$stage/CadImportProbe.csproj", '-c', 'Release', '-m:1', '-p:UseSharedCompilation=false', '-p:NuGetAudit=false')
Run-Checked dotnet @('build', "$stage/kernel/KernelProbe.csproj", '-c', 'Release', '-m:1', '-p:UseSharedCompilation=false', '-p:NuGetAudit=false')
Run-Checked dotnet @($probe, '--reader-evidence', $Inventor, "$work/inventor-reader")
Run-Checked dotnet @($probe, '--reader-evidence', $Practical, "$work/practical-reader")
Run-Checked dotnet @($probe, '--reader-evidence', "$work/controls", "$work/controls-reader")
Run-Checked dotnet @($kernel, $Inventor, "$work/kernel")
Run-Checked python @("$stage/check-reader.py", $work, $Inventor, $Practical, $ArchitectureCaptures)
Run-Checked python @("$stage/topology-proof.py", $ArchitectureCaptures, "$work/kernel")
Run-Checked python @("$stage/repair-proof.py", $ArchitectureCaptures, $Practical)
Write-Output "Private results: $work"
