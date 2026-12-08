<#
.SYNOPSIS
Runs the Reactor MAUI device tests on Windows (WinUI-backed MAUI) and exits non-zero on any failure.

.DESCRIPTION
The Windows counterpart of run.sh (spec 908, phase 4g). The app is unpackaged (WindowsPackageType None), so it
starts as a plain process. Its report reaches this script two ways: the app's stdout, redirected to
artifacts/device-tests/windows.<segment>.log, and REACTOR_DEVICE_TEST_TAP_FILE, which the runner appends each
TAP line to as it is emitted. A crash (a stowed WinRT exception ends the process) is reported against the fixture
REACTOR_DEVICE_TEST_CURRENT_FILE names, and the app is started again at the next one (REACTOR_DEVICE_TEST_FROM),
so one crash doesn't hide the rest of the suite. A hang (no new fixture for -StallSeconds) is handled the same way. The merged report is artifacts/device-tests/windows.tap.

A WinUI window needs an interactive desktop. Run from a user's session, the app starts here. Run from session 0
(a Dev Box task or a service, running as SYSTEM), the script hands the launch to a scheduled task that runs as
the user who owns explorer.exe, in that user's session, and follows the files it writes; the task is removed
when the run ends. Without a logged-on user there is no desktop to run in and the script stops.

  tests/Reactor.Maui.DeviceTests/run.ps1                     # the default suite
  tests/Reactor.Maui.DeviceTests/run.ps1 -Filter 'Window_|Dialog_'
  tests/Reactor.Maui.DeviceTests/run.ps1 -NoBuild            # reuse the last build

REACTOR_DEVICE_TEST_FILTER and REACTOR_DEVICE_TEST_TIMEOUT are read when -Filter and -TimeoutSeconds aren't given.
#>
[CmdletBinding()]
param(
    [string]$Filter = $env:REACTOR_DEVICE_TEST_FILTER,
    [int]$TimeoutSeconds = $(if ($env:REACTOR_DEVICE_TEST_TIMEOUT) { [int]$env:REACTOR_DEVICE_TEST_TIMEOUT } else { 2700 }),
    [switch]$NoBuild,
    [string]$Configuration = 'Debug',
    # A crash is reported against the fixture that was running and the app restarted after it, this many times.
    [int]$MaxCrashes = 25,
    # A hang (no fixture started for this long) is reported against the fixture that was running, the app ended, and
    # the run resumed after it, like a crash. Above the longest fixture's limit plus its teardown.
    [int]$StallSeconds = 420,
    # Gate mode (spec 908 WR2): the run passes only if exit codes, the done marker and the TAP's cardinality agree, the
    # app's session had animations on and an input desktop, and every skip is in -SkipInventory with an accepted class.
    # Without it (characterization, a filtered dispatch) those checks are warnings.
    [switch]$Gate,
    [string]$SkipInventory = (Join-Path $PSScriptRoot 'windows-skips.tsv'),
    # The report's name: artifacts/device-tests/<ReportName>.tap and its segments' files (a second pass beside the main one).
    [string]$ReportName = 'windows',
    # The app's language for the run (characterization, e.g. W46's ar); REACTOR_APP_LOCALE.
    [string]$AppLocale = $env:REACTOR_APP_LOCALE,
    # Internal: the scheduled task's half, which only launches the app and waits for it.
    [string]$LaunchOnly
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$root = (Resolve-Path (Join-Path $here '..\..')).Path
$tfm = 'net11.0-windows10.0.19041.0'
$out = Join-Path $root 'artifacts\device-tests'
$doneMarker = '# REACTOR-DEVICE-TESTS-DONE'

function Find-App {
    Get-ChildItem (Join-Path $here "bin\$Configuration\$tfm") -Recurse -Filter 'Reactor.Maui.DeviceTests.exe' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
}

# The scheduled task's half: start the app in this (the user's) session, wait, record the exit code.
if ($LaunchOnly) {
    $state = Get-Content $LaunchOnly -Raw | ConvertFrom-Json
    $env:REACTOR_DEVICE_TEST_FILTER = $state.Filter
    $env:REACTOR_DEVICE_TEST_TAP_FILE = $state.TapStream
    $env:REACTOR_DEVICE_TEST_FROM = "$($state.From)"
    $env:REACTOR_DEVICE_TEST_CURRENT_FILE = $state.Current
    if ($state.AppLocale) { $env:REACTOR_APP_LOCALE = $state.AppLocale }
    $p = Start-Process -FilePath $state.App -PassThru -RedirectStandardOutput $state.Log -RedirectStandardError $state.ErrorLog
    # Holding the handle keeps the exit code readable after the process ends.
    $null = $p.Handle
    Set-Content -Path $state.Pid -Value $p.Id
    # Waits for the exit, watching the fixture the runner names: unchanged for StallSeconds is a hang (a blocked UI
    # thread stops the app's own fixture timeout too).
    $deadline = (Get-Date).AddSeconds($state.TimeoutSeconds)
    $seen = $null; $since = Get-Date
    while (-not $p.WaitForExit(5000)) {
        $now = if (Test-Path $state.Current) { Get-Content $state.Current -Raw } else { $null }
        if ($now -ne $seen) { $seen = $now; $since = Get-Date }
        if ((Get-Date) -gt $deadline) {
            Add-Content -Path $state.Log -Value "# run.ps1: stopped after the $($state.TimeoutSeconds) s limit"
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
            Set-Content -Path $state.Exit -Value 'timeout'
            return
        }
        if ($seen -and ((Get-Date) - $since).TotalSeconds -gt $state.StallSeconds) {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
            Set-Content -Path $state.Exit -Value 'hang'
            return
        }
    }
    Set-Content -Path $state.Exit -Value $p.ExitCode
    return
}

New-Item -ItemType Directory -Force $out | Out-Null
# As SYSTEM (session 0, a Dev Box task), nothing privileged lives in the repository: $out inherits what its parents grant
# and may carry an older run's grant (PR #29 R1). The run's state and outputs go to a SYSTEM-owned folder with an
# explicit ACL, checked before every write; only the finished report is copied out to $out for the workflow.
$system = (Get-Process -Id $PID).SessionId -eq 0
. (Join-Path $here 'PrivateDir.ps1')
if ($system) {
    foreach ($folder in $out, (Split-Path $out)) {
        if ((Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing to run as SYSTEM: $folder is a link." }
    }
    $owner = Get-Process explorer -IncludeUserName -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $owner) { throw 'No user is logged on (no explorer.exe): a WinUI window has no desktop to run in. Sign in once (RDP) and run again.' }
    $privRoot = Join-Path $env:ProgramData 'ReactorDeviceTests'
    if (-not (Test-PrivateDirectory $privRoot)) { $null = New-PrivateDirectory $privRoot }
    $priv = New-PrivateDirectory (Join-Path $privRoot "$ReportName-$(Get-Date -Format yyyyMMdd-HHmmss)-$PID")
    Write-Host "SYSTEM mode: the run's state and outputs are in $priv"
}
else {
    $priv = $out
}
if (-not $NoBuild) {
    & dotnet build (Join-Path $here 'Reactor.Maui.DeviceTests.csproj') -f $tfm -c $Configuration -nologo -v:m
    if ($LASTEXITCODE -ne 0) { throw "The build failed ($LASTEXITCODE)." }
}
$app = Find-App
if (-not $app) { throw "No Reactor.Maui.DeviceTests.exe under bin\$Configuration\$tfm; build first." }

$tap = Join-Path $priv "$ReportName.tap"
Remove-Item (Join-Path $out "$ReportName.*") -Force -ErrorAction SilentlyContinue

# Launches the app once, from fixture $From on, and waits for it; returns its exit code ('timeout' or 'none').
function Invoke-Segment([int]$From, [int]$Segment, [int]$Seconds) {
    # As SYSTEM (session 0), the user's launch writes only to a drop folder of its own (beside the private folder, with
    # the user's modify right only there); the drop's files are copied into the private folder afterwards.
    $dir = if ($system) { New-PrivateDirectory (Join-Path $privRoot "$(Split-Path $priv -Leaf).drop.$Segment") -Writer $owner.UserName } else { $out }
    $names = [ordered]@{ TapStream = "$ReportName.$Segment.stream.tap"; Current = "$ReportName.$Segment.current"; Log = "$ReportName.$Segment.log"
        ErrorLog = "$ReportName.$Segment.stderr.log"; Exit = "$ReportName.$Segment.exit"; Pid = "$ReportName.$Segment.pid" }
    $state = [ordered]@{ App = $app; Filter = $Filter; From = $From; TimeoutSeconds = $Seconds; StallSeconds = $StallSeconds; AppLocale = $AppLocale }
    foreach ($key in $names.Keys) { $state[$key] = Join-Path $dir $names[$key] }
    # The launch state is the launch's to read: in the drop as SYSTEM (never read back here), in $out otherwise.
    $statePath = Join-Path $dir "$ReportName.$Segment.launch.json"
    $state | ConvertTo-Json | Set-Content -Path $statePath
    if (-not $system) {
        & $PSCommandPath -LaunchOnly $statePath
    }
    else {
        # Session 0 has no desktop: launch through a scheduled task in the logged-on user's session ($owner, above).
        $launchedAfter = Get-Date
        $taskName = 'ReactorMauiDeviceTests'
        Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
        $action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -LaunchOnly `"$statePath`""
        $principal = New-ScheduledTaskPrincipal -UserId $owner.UserName -LogonType Interactive -RunLevel Limited
        $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Seconds ($Seconds + 300)) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
        Register-ScheduledTask -TaskName $taskName -Action $action -Principal $principal -Settings $settings -Force | Out-Null
        try {
            Start-ScheduledTask -TaskName $taskName
            $deadline = (Get-Date).AddSeconds($Seconds + 120)
            while (-not (Test-Path $state.Exit)) {
                if ((Get-Date) -gt $deadline) { Write-Warning 'The launch task never reported an exit.'; break }
                Start-Sleep -Seconds 2
            }
        }
        finally {
            # The PID file is the user's: only the app this run launched is ended (its path, the user's session, started
            # after the launch), never another process a planted PID names.
            if (Test-Path $state.Pid) {
                $target = Get-Process -Id ([int](Get-Content $state.Pid -TotalCount 1)) -ErrorAction SilentlyContinue
                if ($target -and $target.Path -eq $state.App -and $target.SessionId -eq $owner.SessionId -and $target.StartTime -ge $launchedAfter) {
                    Stop-Process -Id $target.Id -Force -ErrorAction SilentlyContinue
                }
            }
            Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
        }
        # The drop's files, copied into the private folder under this script's names; a link the user planted isn't followed.
        Assert-PrivateDirectory $priv
        foreach ($key in $names.Keys) {
            $item = Get-Item -LiteralPath $state[$key] -Force -ErrorAction SilentlyContinue
            if ($item -and -not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $priv $names[$key]) -Force }
        }
        # The fixtures' saved captures (Snapshot.SaveForInspection) too.
        Get-ChildItem -LiteralPath $dir -Filter '*.bmp' -File -Force -ErrorAction SilentlyContinue |
            Where-Object { -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } | Copy-Item -Destination $priv -Force
        Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
        $exitFile = Join-Path $priv $names.Exit
        return $(if (Test-Path $exitFile) { "$(Get-Content $exitFile -Raw)".Trim() } else { 'none' })
    }
    if (Test-Path $state.Exit) { "$(Get-Content $state.Exit -Raw)".Trim() } else { 'none' }
}

# A crash ends the app, not the run: the fixture that was running is reported as failed with the exit code,
# and the app is started again at the next one (at most -MaxCrashes times).
$tapPattern = '^((not )?ok \d+|#|1\.\.\d+)'
$merged = [System.Collections.Generic.List[string]]::new()
$from = 1; $segment = 0; $crashes = 0; $exit = 'none'; $finished = $false; $markerExit = ''
$runDeadline = (Get-Date).AddSeconds($TimeoutSeconds)
while ($true) {
    $remaining = [int]($runDeadline - (Get-Date)).TotalSeconds
    if ($remaining -le 30) { $exit = 'timeout'; break }
    $exit = Invoke-Segment -From $from -Segment $segment -Seconds $remaining
    # The console log has the fixtures' notes too; the streamed file only the runner's lines, but survives a lost console.
    $stream = Join-Path $priv "$ReportName.$segment.stream.tap"
    $console = Join-Path $priv "$ReportName.$segment.log"
    $results = { param($f) @(Get-Content $f -ErrorAction SilentlyContinue | Where-Object { $_ -match '^(not )?ok \d+' }).Count }
    $source = if ((Test-Path $console) -and (& $results $console) -ge (& $results $stream)) { $console } else { $stream }
    $lines = @(Get-Content $source -ErrorAction SilentlyContinue)
    foreach ($line in $lines) {
        if ($line -notmatch $tapPattern) { continue }
        # One plan and one header; each segment's own summary and done line are recomputed below.
        if ($segment -gt 0 -and ($line -match '^1\.\.\d+' -or $line -like '# Reactor MAUI device tests on*')) { continue }
        if ($line -like '# passed *' -or $line.StartsWith($doneMarker)) { continue }
        $merged.Add($line)
    }
    $markers = @($lines | Where-Object { $_.StartsWith($doneMarker) })
    if ($markers.Count -ge 1) {
        $finished = $markers.Count -eq 1
        $markerExit = ($markers[-1] -replace '^.*exit=', '').Trim()
        break
    }
    $current = Join-Path $priv "$ReportName.$segment.current"
    if ($exit -eq 'timeout' -or -not (Test-Path $current)) { break }
    $number, $name = (Get-Content $current -Raw).Trim() -split "`t", 2
    $merged.Add("not ok $number - $name")
    if ($exit -eq 'hang') {
        $merged.Add("#   no fixture finished for $StallSeconds s while this one ran: a hang (the app was ended); the run resumes at the next fixture")
    }
    else {
        $code = if ($exit -match '^-?\d+$') { '0x{0:X8}' -f [int]$exit } else { $exit }
        $merged.Add("#   the app exited ($code) while this fixture ran: a crash; the run resumes at the next fixture")
    }
    $crashes++
    if ($crashes -gt $MaxCrashes) { $merged.Add("# run.ps1: more than $MaxCrashes crashes; stopped"); break }
    $from = [int]$number + 1; $segment++
}

. (Join-Path $PSScriptRoot 'RunGate.ps1')
$verdict = Get-RunVerdict -Lines $merged.ToArray() -Finished $finished -MarkerExit $markerExit -ProcessExit "$exit" -Crashes $crashes `
    -Inventory (Read-SkipInventory $SkipInventory) -Gate:$Gate
$passed = @($merged | Where-Object { $_ -match '^ok \d+' -and $_ -notmatch '# SKIP' }).Count
$skipped = @($merged | Where-Object { $_ -match '^ok \d+ .*# SKIP' }).Count
$failed = @($merged | Where-Object { $_ -match '^not ok \d+' }).Count
# The skip inventory of this run, for the report (spec 908 WR2).
if ($system) { Assert-PrivateDirectory $priv }
$merged | Where-Object { $_ -match '^ok (\d+) - (.+?) # SKIP (.*)$' } | ForEach-Object { "$($Matches[1])`t$($Matches[2])`t$($Matches[3])" } |
    Set-Content -Path (Join-Path $priv "$ReportName.skips.tsv")
$merged.Add("# passed $passed, skipped $skipped, failed $failed, crashes and hangs $crashes")
foreach ($w in $verdict.Warnings) { $merged.Add("# warning: $w") }
foreach ($p in $verdict.Problems) { $merged.Add("# problem: $p") }
if ($finished) { $merged.Add("$doneMarker exit=$(if (@($verdict.Problems).Count -eq 0) { 0 } else { 1 })") }
if ($system) { Assert-PrivateDirectory $priv }
$merged | Set-Content -Path $tap
if ($system) {
    # The finished report, copied out for the workflow: plain files only, over nothing that is a link.
    foreach ($folder in $out, (Split-Path $out)) {
        if ((Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing to copy the report as SYSTEM: $folder is a link." }
    }
    Get-ChildItem -LiteralPath $priv -File -Force | Where-Object { -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } | ForEach-Object {
        $target = Join-Path $out $_.Name
        if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force }
        Copy-Item -LiteralPath $_.FullName -Destination $target
    }
}
Get-Content $tap
if ($exit -eq 'timeout') { Write-Error "Device tests on Windows were stopped after the $TimeoutSeconds s limit (REACTOR_DEVICE_TEST_TIMEOUT), before they finished." -ErrorAction Continue }
if (@($verdict.Problems).Count -gt 0) {
    Write-Error "Device tests failed on Windows$(if ($Gate) { ' (gate)' }): $(@($verdict.Problems) -join '; ')" -ErrorAction Continue
    exit 1
}
exit 0
