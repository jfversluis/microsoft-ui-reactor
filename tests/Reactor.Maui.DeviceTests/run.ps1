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

A WinUI window needs an interactive desktop. Run from a user's session, the whole run happens here. Run from session 0
(a Dev Box task or a service, running as SYSTEM), the script touches no path the user can write (PR #29 R1): it only
registers and starts a scheduled task that runs this same script as the user who owns explorer.exe (Limited), in that
user's session; that task builds, launches, streams, resumes, merges, judges and writes the report to $out. SYSTEM waits
for the task through the Task Scheduler, takes the run's verdict from the task's result (LastTaskResult), and on a
timeout stops the task and ends the process tree whose identity the Task Scheduler gives (never a PID from a file).
It then shows the report the task wrote (a read for the operator). Without a logged-on user there is no desktop to run
in and the script stops. -SystemDryRun lists what SYSTEM mode does, without doing it.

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
    # Internal: the launch's half, which only launches the app and waits for it.
    [string]$LaunchOnly,
    # Internal: the run SYSTEM hands to the user's session, with SYSTEM's parameters (base64 JSON).
    [string]$InUserSession,
    # Lists SYSTEM mode's operations without performing them (RunGate.Tests checks that list).
    [switch]$SystemDryRun
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$root = (Resolve-Path (Join-Path $here '..\..')).Path
$tfm = 'net11.0-windows10.0.19041.0'
$out = Join-Path $root 'artifacts\device-tests'
$doneMarker = '# REACTOR-DEVICE-TESTS-DONE'
# The run handed over from SYSTEM: its parameters, as SYSTEM was given them.
if ($InUserSession) {
    $forwarded = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($InUserSession)) | ConvertFrom-Json
    $Filter = $forwarded.Filter; $TimeoutSeconds = [int]$forwarded.TimeoutSeconds; $NoBuild = [bool]$forwarded.NoBuild
    $Configuration = $forwarded.Configuration; $MaxCrashes = [int]$forwarded.MaxCrashes; $StallSeconds = [int]$forwarded.StallSeconds
    $Gate = [bool]$forwarded.Gate; $SkipInventory = $forwarded.SkipInventory; $ReportName = $forwarded.ReportName; $AppLocale = $forwarded.AppLocale
}

<#
Everything SYSTEM does (PR #29 R1): register and start the user's task, wait on the Task Scheduler, stop the task and its
process tree on a timeout, unregister the task, and read the report. SYSTEM creates and writes no file, folder or ACL;
RunGate.Tests asserts that statically over this function's body. -DryRun only lists the steps.
#>
function Invoke-SystemMode([switch]$DryRun) {
    $taskName = 'ReactorMauiDeviceTests'
    $limit = $TimeoutSeconds + 1800
    if ($DryRun) {
        return @(
            "find the logged-on user (explorer.exe's owner)",
            "register the task $taskName as that user (Limited), running this script with -InUserSession",
            'start the task',
            'wait on the Task Scheduler (state, LastRunTime, LastTaskResult)',
            "on a timeout ($limit s): read the running instance's process from the Task Scheduler, stop the task, end that process tree (the user's session, started after the launch)",
            'unregister the task',
            "read $(Join-Path $out "$ReportName.tap") for the operator",
            "exit with the task's result")
    }
    $owner = Get-Process explorer -IncludeUserName -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $owner) { Write-Error 'No user is logged on (no explorer.exe): a WinUI window has no desktop to run in. Sign in once (RDP) and run again.' -ErrorAction Continue; return 2 }
    $forward = [ordered]@{ Filter = $Filter; TimeoutSeconds = $TimeoutSeconds; NoBuild = [bool]$NoBuild; Configuration = $Configuration; MaxCrashes = $MaxCrashes
        StallSeconds = $StallSeconds; Gate = [bool]$Gate; SkipInventory = $SkipInventory; ReportName = $ReportName; AppLocale = $AppLocale }
    $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($forward | ConvertTo-Json -Compress)))
    # The same PowerShell as this one, so the user's run is the run a user would start.
    $engine = (Get-Process -Id $PID).Path
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    $action = New-ScheduledTaskAction -Execute $engine -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -InUserSession $encoded" -WorkingDirectory $root
    $principal = New-ScheduledTaskPrincipal -UserId $owner.UserName -LogonType Interactive -RunLevel Limited
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Seconds $limit) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew
    $null = Register-ScheduledTask -TaskName $taskName -Action $action -Principal $principal -Settings $settings -Force
    $result = $null
    try {
        $launched = Get-Date
        Start-ScheduledTask -TaskName $taskName
        $deadline = $launched.AddSeconds($limit + 60)
        $startBy = $launched.AddSeconds(120)
        while ($true) {
            Start-Sleep -Seconds 5
            $task = Get-ScheduledTask -TaskName $taskName
            $info = Get-ScheduledTaskInfo -TaskName $taskName
            $ran = $info.LastRunTime -ge $launched.AddSeconds(-2)
            if ($task.State -ne 'Running' -and $ran) { $result = [int]$info.LastTaskResult; break }
            if ($task.State -ne 'Running' -and -not $ran -and (Get-Date) -gt $startBy) { Write-Error "The user's task never started." -ErrorAction Continue; break }
            if ((Get-Date) -gt $deadline) {
                Write-Error "The user's run didn't finish within $limit s: stopping it." -ErrorAction Continue
                # The running instance's process as the Task Scheduler knows it, and its descendants, each in the user's
                # session and started after the launch; collected before the stop, which ends only the root.
                $service = New-Object -ComObject Schedule.Service
                $service.Connect()
                $roots = @($service.GetFolder('\').GetTask($taskName).GetInstances(0) | ForEach-Object { [int]$_.EnginePID })
                $all = @(Get-CimInstance Win32_Process)
                $tree = [Collections.Generic.List[int]]::new()
                $pending = [Collections.Generic.Queue[int]]::new()
                foreach ($rootId in $roots) { $pending.Enqueue($rootId) }
                while ($pending.Count -gt 0) {
                    $id = $pending.Dequeue()
                    $process = $all | Where-Object { $_.ProcessId -eq $id } | Select-Object -First 1
                    if (-not $process -or $process.SessionId -ne $owner.SessionId -or $process.CreationDate -lt $launched -or $tree.Contains($id)) { continue }
                    $tree.Add($id)
                    foreach ($child in @($all | Where-Object { $_.ParentProcessId -eq $id })) { $pending.Enqueue([int]$child.ProcessId) }
                }
                Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
                foreach ($id in $tree) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
                $result = 'timeout'
                break
            }
        }
    }
    finally {
        Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    }
    # The report the user's run wrote, shown to the operator: read only.
    $report = Join-Path $out "$ReportName.tap"
    if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report }
    "# run.ps1 (SYSTEM): the user's run ended with $(if ($null -eq $result) { 'no result' } else { $result })"
    if ($result -is [int]) { return $result }
    return 1
}

if ($SystemDryRun) { Invoke-SystemMode -DryRun; exit 0 }
if (-not $LaunchOnly -and -not $InUserSession -and (Get-Process -Id $PID).SessionId -eq 0) { exit (Invoke-SystemMode) }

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
if (-not $NoBuild) {
    & dotnet build (Join-Path $here 'Reactor.Maui.DeviceTests.csproj') -f $tfm -c $Configuration -nologo -v:m
    if ($LASTEXITCODE -ne 0) { throw "The build failed ($LASTEXITCODE)." }
}
$app = Find-App
if (-not $app) { throw "No Reactor.Maui.DeviceTests.exe under bin\$Configuration\$tfm; build first." }

$tap = Join-Path $out "$ReportName.tap"
Remove-Item (Join-Path $out "$ReportName.*") -Force -ErrorAction SilentlyContinue

# Launches the app once, from fixture $From on, and waits for it; returns its exit code ('timeout' or 'none').
function Invoke-Segment([int]$From, [int]$Segment, [int]$Seconds) {
    $dir = $out
    $names = [ordered]@{ TapStream = "$ReportName.$Segment.stream.tap"; Current = "$ReportName.$Segment.current"; Log = "$ReportName.$Segment.log"
        ErrorLog = "$ReportName.$Segment.stderr.log"; Exit = "$ReportName.$Segment.exit"; Pid = "$ReportName.$Segment.pid" }
    $state = [ordered]@{ App = $app; Filter = $Filter; From = $From; TimeoutSeconds = $Seconds; StallSeconds = $StallSeconds; AppLocale = $AppLocale }
    foreach ($key in $names.Keys) { $state[$key] = Join-Path $dir $names[$key] }
    $statePath = Join-Path $dir "$ReportName.$Segment.launch.json"
    $state | ConvertTo-Json | Set-Content -Path $statePath
    & $PSCommandPath -LaunchOnly $statePath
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
    $stream = Join-Path $out "$ReportName.$segment.stream.tap"
    $console = Join-Path $out "$ReportName.$segment.log"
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
    $current = Join-Path $out "$ReportName.$segment.current"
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
$merged | Where-Object { $_ -match '^ok (\d+) - (.+?) # SKIP (.*)$' } | ForEach-Object { "$($Matches[1])`t$($Matches[2])`t$($Matches[3])" } |
    Set-Content -Path (Join-Path $out "$ReportName.skips.tsv")
$merged.Add("# passed $passed, skipped $skipped, failed $failed, crashes and hangs $crashes")
foreach ($w in $verdict.Warnings) { $merged.Add("# warning: $w") }
foreach ($p in $verdict.Problems) { $merged.Add("# problem: $p") }
if ($finished) { $merged.Add("$doneMarker exit=$(if (@($verdict.Problems).Count -eq 0) { 0 } else { 1 })") }
$merged | Set-Content -Path $tap
Get-Content $tap
if ($exit -eq 'timeout') { Write-Error "Device tests on Windows were stopped after the $TimeoutSeconds s limit (REACTOR_DEVICE_TEST_TIMEOUT), before they finished." -ErrorAction Continue }
if (@($verdict.Problems).Count -gt 0) {
    Write-Error "Device tests failed on Windows$(if ($Gate) { ' (gate)' }): $(@($verdict.Problems) -join '; ')" -ErrorAction Continue
    exit 1
}
exit 0
