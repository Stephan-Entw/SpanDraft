# Native helpers shared by the Windows installer and MSIX smoke tests. Dot-source only; requires Windows and PowerShell 7.

if (-not ('SpanDraftSmoke.Native' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace SpanDraftSmoke
{
    public sealed class Window
    {
        public long Handle { get; set; }
        public long Owner { get; set; }
        public string Title { get; set; }
    }

    public static class Native
    {
        private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLengthW(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int count);
        [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryStringW(uint flags, uint kind, string association, string extra, StringBuilder output, ref uint length);

        private const int SFalse = 1;
        private const int EPointer = unchecked((int)0x80004003);

        /// <summary>Visible top-level windows of one process with their owner window (GW_OWNER, 0 if none) and title.</summary>
        public static List<Window> VisibleWindows(int processId)
        {
            var windows = new List<Window>();
            EnumWindows((window, _) =>
            {
                if (GetWindowThreadProcessId(window, out uint owner) != 0 && owner == (uint)processId && IsWindowVisible(window))
                {
                    var title = new StringBuilder(GetWindowTextLengthW(window) + 1);
                    GetWindowTextW(window, title, title.Capacity);
                    windows.Add(new Window { Handle = window.ToInt64(), Owner = GetWindow(window, 4).ToInt64(), Title = title.ToString() });
                }
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        public static bool PostClose(long window) => PostMessageW(new IntPtr(window), 0x0010, IntPtr.Zero, IntPtr.Zero);

        /// <summary>The Windows shell's own command-line splitting.</summary>
        public static string[] SplitCommandLine(string commandLine)
        {
            IntPtr arguments = CommandLineToArgvW(commandLine, out int count);
            if (arguments == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try
            {
                var result = new string[count];
                for (int i = 0; i < count; i++) result[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(arguments, i * IntPtr.Size));
                return result;
            }
            finally { LocalFree(arguments); }
        }

        /// <summary>
        /// The documented two-step AssocQueryString contract: NULL output yields S_FALSE and the required length; with
        /// ASSOCF_NOTRUNCATE a buffer that became too small yields E_POINTER and the new length. Any other HRESULT is
        /// returned unchanged for the caller to classify.
        /// </summary>
        public static int QueryAssociation(uint flags, uint kind, string association, out string value)
        {
            value = null;
            uint length = 0;
            int result = AssocQueryStringW(flags, kind, association, null, null, ref length);
            if (result != SFalse) return result;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var output = new StringBuilder(checked((int)length));
                result = AssocQueryStringW(flags, kind, association, null, output, ref length);
                if (result == 0) { value = output.ToString(); return 0; }
                if (result != EPointer) return result;
            }
            return result;
        }
    }
}
'@
}

$script:SpanDraftProcessName = 'SpanDraft.Desktop'
$script:ProtocolKey = 'Software\Classes\spandraft'
$script:UrlUserChoiceKey = 'Software\Microsoft\Windows\Shell\Associations\UrlAssociations\spandraft\UserChoice'

# AssocQueryString failure codes that mean "this query resolves nothing" in the controlled test profile. Microsoft documents
# no such codes; only values recorded by the native probe in docs/RELEASING.md belong here. Every other code is a query error.
$script:AbsentAssociationResults = @(
    -2147023741 # 0x80070483 HRESULT_FROM_WIN32(ERROR_NO_ASSOCIATION)
    -2147024894 # 0x80070002 HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND): the AppId of a classic handler, and spandraft:// after a package removal left only its residue
)

function Wait-Until {
    param(
        [Parameter(Mandatory)] [scriptblock] $Condition,
        [Parameter(Mandatory)] [string] $Description,
        [int] $Seconds = 30
    )
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    while ($true) {
        $result = & $Condition
        if ($result) { return $result }
        if ([DateTime]::UtcNow -ge $deadline) { throw "Timed out after $Seconds s waiting for $Description." }
        Start-Sleep -Milliseconds 200
    }
}

function Get-SpanDraftProcesses {
    @(Get-Process -Name $script:SpanDraftProcessName -ErrorAction SilentlyContinue)
}

function Get-ProcessWindows {
    param([Parameter(Mandatory)] [int] $ProcessId)
    @([SpanDraftSmoke.Native]::VisibleWindows($ProcessId))
}

function Get-ProcessArguments {
    param([Parameter(Mandatory)] [int] $ProcessId)
    $commandLine = (Get-CimInstance Win32_Process -Filter "ProcessId = $ProcessId").CommandLine
    if ([string]::IsNullOrEmpty($commandLine)) { throw "Cannot read the command line of process $ProcessId." }
    [SpanDraftSmoke.Native]::SplitCommandLine($commandLine)
}

function Invoke-ShellUri {
    param([Parameter(Mandatory)] [string] $Uri)
    $start = [Diagnostics.ProcessStartInfo]::new($Uri)
    $start.UseShellExecute = $true
    $process = [Diagnostics.Process]::Start($start)
    if ($process) { $process.Dispose() }
}

function Get-ResourceString {
    param([Parameter(Mandatory)] [string] $RepoRoot, [Parameter(Mandatory)] [string] $Name)
    foreach ($file in @('Strings.resx', 'Strings.de.resx')) {
        [xml] $resources = Get-Content -LiteralPath (Join-Path $RepoRoot "src/SpanDraft.Desktop/Resources/$file") -Raw -Encoding utf8
        $value = @($resources.root.data | Where-Object { $_.name -ceq $Name })
        if ($value.Count -ne 1) { throw "Expected one $Name resource in $file." }
        $value[0].value
    }
}

# A template session is clean, so its window shows "<example name> — <application title>" in either UI language.
function Get-ExampleTitles {
    param([Parameter(Mandatory)] [string] $RepoRoot, [Parameter(Mandatory)] [string] $ResourceName)
    $names = @(Get-ResourceString -RepoRoot $RepoRoot -Name $ResourceName)
    $application = @(Get-ResourceString -RepoRoot $RepoRoot -Name 'ApplicationTitle')
    for ($i = 0; $i -lt $names.Count; $i++) { "$($names[$i]) — $($application[$i])" }
}

function Assert-UriArguments {
    param([Parameter(Mandatory)] [Diagnostics.Process] $Process, [Parameter(Mandatory)] [string] $Uri)
    $arguments = @(Get-ProcessArguments -ProcessId $Process.Id)
    if ($arguments.Count -ne 2 -or $arguments[1] -cne $Uri -or
        [IO.Path]::GetFullPath($arguments[0]) -ine [IO.Path]::GetFullPath($Process.Path)) {
        throw "The URI did not arrive as the single unchanged argument. Expected '$Uri'; command line arguments: $(($arguments | ForEach-Object { "'$_'" }) -join ', ')"
    }
}

# Cold start through the Windows shell handler: the one new process is the primary, started from the expected executable.
# $Argument is what the shell is expected to pass; it equals $Uri unless a caller documents an observed OS normalization.
function Start-UriPrimary {
    param([Parameter(Mandatory)] [string] $Uri, [Parameter(Mandatory)] [string] $Executable, [string] $Argument = $Uri)
    if ((Get-SpanDraftProcesses).Count -ne 0) { throw 'A URI cold start requires that no SpanDraft process runs.' }
    $started = [DateTime]::Now.AddSeconds(-1)
    Invoke-ShellUri -Uri $Uri
    $process = Wait-Until -Description "a SpanDraft process started from $Executable" {
        $candidates = @(Get-SpanDraftProcesses)
        if ($candidates.Count -eq 1 -and $candidates[0].Path -ieq $Executable -and $candidates[0].StartTime -ge $started) { $candidates[0] }
    }
    $null = $process.Handle # keeps the exit code readable after the process ends
    try { Assert-UriArguments -Process $process -Uri $Argument } catch { Stop-ProcessForCleanup -Process $process; throw }
    [pscustomobject]@{ Process = $process; Id = $process.Id; StartTime = $process.StartTime }
}

function Assert-PrimaryAlive {
    param([Parameter(Mandatory)] $Primary)
    $Primary.Process.Refresh()
    if ($Primary.Process.HasExited -or $Primary.Process.StartTime -ne $Primary.StartTime) {
        throw "The primary SpanDraft process (PID $($Primary.Id)) is no longer the same running process."
    }
}

# Workspace windows are unowned top-level windows; modal dialogs are owned by the window that shows them.
function Get-WorkspaceWindows {
    param([Parameter(Mandatory)] [int] $ProcessId)
    @(Get-ProcessWindows -ProcessId $ProcessId | Where-Object { $_.Owner -eq 0 })
}

function Wait-ExampleWindow {
    param([Parameter(Mandatory)] $Primary, [Parameter(Mandatory)] [string[]] $Titles, [object[]] $Before = @())
    $added = Wait-Until -Description "exactly one new workspace window titled $($Titles -join ' or ')" {
        Assert-PrimaryAlive -Primary $Primary
        $new = @(Get-WorkspaceWindows -ProcessId $Primary.Id | Where-Object { $_.Handle -notin $Before.Handle })
        if ($new.Count -eq 1 -and $Titles -ccontains $new[0].Title) { $new[0] }
    }
    $current = @(Get-ProcessWindows -ProcessId $Primary.Id)
    foreach ($window in $Before) {
        if (-not ($current | Where-Object { $_.Handle -eq $window.Handle -and $_.Title -ceq $window.Title })) {
            throw "Existing window $($window.Handle) ('$($window.Title)') changed or disappeared."
        }
    }
    if ($current.Count -ne $Before.Count + 1) { throw "Expected $($Before.Count + 1) windows, found $($current.Count)." }
    $added
}

# Warm start: a short-lived secondary forwards the URI to the unchanged primary and exits.
function Invoke-WarmUri {
    param([Parameter(Mandatory)] $Primary, [Parameter(Mandatory)] [string] $Uri, [Parameter(Mandatory)] [string[]] $Titles)
    $before = @(Get-ProcessWindows -ProcessId $Primary.Id)
    Invoke-ShellUri -Uri $Uri
    $null = Wait-ExampleWindow -Primary $Primary -Titles $Titles -Before $before
    $null = Wait-Until -Description 'every forwarding SpanDraft process to exit' {
        -not (Get-SpanDraftProcesses | Where-Object { $_.Id -ne $Primary.Id })
    }
    Assert-PrimaryAlive -Primary $Primary
}

# A request decided without a workspace: the start window stays the only workspace window and shows one owned message
# window. Which message it is, is checked interactively; this proves the regular handling and closing path only.
function Close-RequestMessage {
    param([Parameter(Mandatory)] $Primary, [Parameter(Mandatory)] [string] $StartTitle)
    $windows = Wait-Until -Description 'the start window with one owned message window' {
        Assert-PrimaryAlive -Primary $Primary
        $all = @(Get-ProcessWindows -ProcessId $Primary.Id)
        $workspaces = @($all | Where-Object { $_.Owner -eq 0 })
        $owned = @($all | Where-Object { $_.Owner -ne 0 })
        if ($all.Count -eq 2 -and $workspaces.Count -eq 1 -and $workspaces[0].Title -ceq $StartTitle -and
            $owned.Count -eq 1 -and $owned[0].Owner -eq $workspaces[0].Handle) { $all }
    }
    $start = @($windows | Where-Object { $_.Owner -eq 0 })[0]
    $message = @($windows | Where-Object { $_.Owner -ne 0 })[0]
    if (-not [SpanDraftSmoke.Native]::PostClose($message.Handle)) { throw 'Cannot close the request message window.' }
    $null = Wait-Until -Description 'the message window to close and leave the start window' {
        $all = @(Get-ProcessWindows -ProcessId $Primary.Id)
        $all.Count -eq 1 -and $all[0].Handle -eq $start.Handle -and $all[0].Title -ceq $StartTitle
    }
}

function Close-ProcessGracefully {
    param([Parameter(Mandatory)] [Diagnostics.Process] $Process, [int] $Seconds = 15)
    if ($Process.HasExited) { throw "SpanDraft (PID $($Process.Id)) exited before it was closed." }
    $windows = @(Get-ProcessWindows -ProcessId $Process.Id)
    if ($windows.Count -eq 0) { throw "SpanDraft (PID $($Process.Id)) has no window to close." }
    foreach ($window in $windows) { $null = [SpanDraftSmoke.Native]::PostClose($window.Handle) }
    if (-not $Process.WaitForExit($Seconds * 1000)) { throw "SpanDraft (PID $($Process.Id)) did not exit after its windows were closed." }
    if ($Process.ExitCode -ne 0) { throw "SpanDraft (PID $($Process.Id)) exited with code $($Process.ExitCode)." }
}

# Cleanup after an already reported failure only; never part of a passing path.
function Stop-ProcessForCleanup {
    param([Diagnostics.Process] $Process)
    if ($null -eq $Process -or $Process.HasExited) { return }
    Write-Warning "Cleanup: terminating SpanDraft (PID $($Process.Id))."
    $Process.Kill()
    if (-not $Process.WaitForExit(5000)) { throw "Cleanup could not terminate SpanDraft (PID $($Process.Id))." }
}

# The OS resolution of one association property in the controlled test profile (see $AbsentAssociationResults).
function Get-Association {
    param(
        [Parameter(Mandatory)] [ValidateSet('Protocol', 'Extension')] [string] $Kind,
        [Parameter(Mandatory)] [string] $Name,
        [Parameter(Mandatory)] [ValidateSet('Command', 'AppId')] [string] $Property
    )
    $flags = 0x00000400 -bor 0x00000020 # ASSOCF_INIT_IGNOREUNKNOWN | ASSOCF_NOTRUNCATE
    if ($Kind -eq 'Protocol') { $flags = $flags -bor 0x00001000 } # ASSOCF_IS_PROTOCOL
    $assocString = if ($Property -eq 'Command') { 1 } else { 21 } # ASSOCSTR_COMMAND, ASSOCSTR_APPID
    $value = $null
    $result = [SpanDraftSmoke.Native]::QueryAssociation([uint32] $flags, [uint32] $assocString, $Name, [ref] $value)
    if ($result -eq 0) { return [pscustomobject]@{ Absent = $false; Value = $value; HResult = 0 } }
    if ($script:AbsentAssociationResults -contains $result) { return [pscustomobject]@{ Absent = $true; Value = $null; HResult = $result } }
    throw ('AssocQueryString for {0} ({1}) failed with HRESULT 0x{2:X8}; this is a query error, not a missing association.' -f $Name, $Property, $result)
}

function Test-NoResolution {
    param([Parameter(Mandatory)] [ValidateSet('Protocol', 'Extension')] [string] $Kind, [Parameter(Mandatory)] [string] $Name)
    (Get-Association -Kind $Kind -Name $Name -Property Command).Absent -and (Get-Association -Kind $Kind -Name $Name -Property AppId).Absent
}

function Format-RegistryValue {
    param([Microsoft.Win32.RegistryKey] $Key, [string] $Name)
    $kind = $Key.GetValueKind($Name)
    $data = $Key.GetValue($Name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    $text = switch ($kind) {
        'Binary' { [Convert]::ToHexString([byte[]] $data) }
        'MultiString' { ($data | ConvertTo-Json -Compress -AsArray) }
        default { [string] $data }
    }
    "$kind|$text"
}

function Add-RegistryKeySnapshot {
    param([Microsoft.Win32.RegistryKey] $Base, [string] $Path, [string] $Prefix, [Collections.Generic.List[string]] $Lines)
    $key = $Base.OpenSubKey($Path)
    if (-not $key) { return }
    try {
        $Lines.Add("$Prefix|$Path")
        $names = [string[]] $key.GetValueNames()
        [Array]::Sort($names, [StringComparer]::Ordinal)
        foreach ($name in $names) { $Lines.Add("$Prefix|$Path|$name|$(Format-RegistryValue -Key $key -Name $name)") }
        $subkeys = [string[]] $key.GetSubKeyNames()
        [Array]::Sort($subkeys, [StringComparer]::Ordinal)
        foreach ($subkey in $subkeys) { Add-RegistryKeySnapshot -Base $Base -Path "$Path\$subkey" -Prefix $Prefix -Lines $Lines }
    } finally {
        $key.Dispose()
    }
}

# Complete subtree in both registry views: key paths, value names, value kinds and unexpanded raw data.
function Get-RegistrySnapshot {
    param([Parameter(Mandatory)] [Microsoft.Win32.RegistryHive] $Hive, [Parameter(Mandatory)] [string] $Path)
    $lines = [Collections.Generic.List[string]]::new()
    foreach ($view in @([Microsoft.Win32.RegistryView]::Registry32, [Microsoft.Win32.RegistryView]::Registry64)) {
        $base = [Microsoft.Win32.RegistryKey]::OpenBaseKey($Hive, $view)
        try { Add-RegistryKeySnapshot -Base $base -Path $Path -Prefix "$Hive/$view" -Lines $lines } finally { $base.Dispose() }
    }
    $lines.ToArray()
}

function Assert-RegistrySnapshot {
    param([Parameter(Mandatory)] [AllowEmptyCollection()] [string[]] $Expected, [Parameter(Mandatory)] [AllowEmptyCollection()] [string[]] $Actual, [Parameter(Mandatory)] [string] $Description)
    if (($Expected -join "`n") -cne ($Actual -join "`n")) {
        throw "Registry state differs for ${Description}.`nExpected:`n$($Expected -join "`n")`nActual:`n$($Actual -join "`n")"
    }
}

# The exact per-user spandraft:// registration the installer owns for installation directory $Directory, in both views.
function Get-OwnedProtocolSnapshot {
    param([Parameter(Mandatory)] [string] $Directory)
    $executable = Join-Path $Directory 'SpanDraft.Desktop.exe'
    $key = $script:ProtocolKey
    foreach ($view in @('Registry32', 'Registry64')) {
        $prefix = "CurrentUser/$view"
        "$prefix|$key"
        "$prefix|$key||String|URL:SpanDraft Protocol"
        "$prefix|$key|URL Protocol|String|"
        "$prefix|$key\DefaultIcon"
        "$prefix|$key\DefaultIcon||String|`"$executable`",0"
        "$prefix|$key\shell"
        "$prefix|$key\shell\open"
        "$prefix|$key\shell\open\command"
        "$prefix|$key\shell\open\command||String|`"$executable`" `"%1`""
    }
}

# What Windows leaves for the current user after removing a package that declared spandraft:// and .spandraft, and what it can
# write back after a launched spandraft:// handler was removed (native probe in docs/RELEASING.md): no command and no AppId, so
# nothing resolves. The installer treats the protocol residue as absent.
function Get-PackageResidueSnapshot {
    param([Parameter(Mandatory)] [ValidateSet('Protocol', 'Extension')] [string] $Kind)
    foreach ($view in @('Registry32', 'Registry64')) {
        $prefix = "CurrentUser/$view"
        if ($Kind -eq 'Protocol') { "$prefix|$script:ProtocolKey"; "$prefix|$script:ProtocolKey|URL Protocol|String|" }
        else { "$prefix|Software\Classes\.spandraft"; "$prefix|Software\Classes\.spandraft\OpenWithProgids" }
    }
}

# Removes the residue of a package removal the calling test performed itself, and only while it is exactly that residue.
function Remove-PackageResidue {
    param([switch] $Cleanup)
    foreach ($entry in @(@{ Kind = 'Protocol'; Path = $script:ProtocolKey }, @{ Kind = 'Extension'; Path = 'Software\Classes\.spandraft' })) {
        $actual = @(Get-RegistrySnapshot -Hive CurrentUser -Path $entry.Path)
        if ($actual.Count -eq 0) { continue }
        if (($actual -join "`n") -cne (@(Get-PackageResidueSnapshot -Kind $entry.Kind) -join "`n")) {
            $message = "Unexpected registration after the package removal at HKCU\$($entry.Path); it is left in place:`n$($actual -join "`n")"
            if ($Cleanup) { Write-Warning $message; continue }
            throw $message
        }
        $base = [Microsoft.Win32.RegistryKey]::OpenBaseKey('CurrentUser', 'Registry64')
        try { $base.DeleteSubKeyTree($entry.Path) } finally { $base.Dispose() }
        Write-Host "Removed the residue Windows left at HKCU\$($entry.Path) after the package removal."
    }
}
