<#
.SYNOPSIS
Runs the Reactor MAUI device tests on Windows (WinUI-backed MAUI) and exits non-zero on any failure.

.DESCRIPTION
The Windows counterpart of run.sh (spec 908, phase 4g). The app is unpackaged (WindowsPackageType None), so it
starts as a plain process. Its TAP report reaches this script two ways: the app's stdout, redirected to
artifacts/device-tests/windows.log, and REACTOR_DEVICE_TEST_TAP_FILE, which the runner appends each line to
as it is emitted, so a crash keeps the report so far. The TAP lines are written to
artifacts/device-tests/windows.tap.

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
    $p = Start-Process -FilePath $state.App -PassThru -RedirectStandardOutput $state.Log -RedirectStandardError $state.ErrorLog
    # Holding the handle keeps the exit code readable after the process ends.
    $null = $p.Handle
    Set-Content -Path $state.Pid -Value $p.Id
    if (-not $p.WaitForExit($state.TimeoutSeconds * 1000)) {
        Add-Content -Path $state.Log -Value "# run.ps1: stopped after the $($state.TimeoutSeconds) s limit"
        Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        Set-Content -Path $state.Exit -Value 'timeout'
    }
    else {
        Set-Content -Path $state.Exit -Value $p.ExitCode
    }
    return
}

New-Item -ItemType Directory -Force $out | Out-Null
if (-not $NoBuild) {
    & dotnet build (Join-Path $here 'Reactor.Maui.DeviceTests.csproj') -f $tfm -c $Configuration -nologo -v:m
    if ($LASTEXITCODE -ne 0) { throw "The build failed ($LASTEXITCODE)." }
}
$app = Find-App
if (-not $app) { throw "No Reactor.Maui.DeviceTests.exe under bin\$Configuration\$tfm; build first." }

$log = Join-Path $out 'windows.log'
$errorLog = Join-Path $out 'windows.stderr.log'
$tapStream = Join-Path $out 'windows.stream.tap'
$tap = Join-Path $out 'windows.tap'
$exitFile = Join-Path $out 'windows.exit'
$pidFile = Join-Path $out 'windows.pid'
# A stale report must not count.
Remove-Item $log, $errorLog, $tapStream, $tap, $exitFile, $pidFile -Force -ErrorAction SilentlyContinue

$state = [ordered]@{
    App = $app; Filter = $Filter; TapStream = $tapStream; Log = $log; ErrorLog = $errorLog
    Exit = $exitFile; Pid = $pidFile; TimeoutSeconds = $TimeoutSeconds
}
$statePath = Join-Path $out 'windows.launch.json'
$state | ConvertTo-Json | Set-Content -Path $statePath

$session = (Get-Process -Id $PID).SessionId
if ($session -ne 0) {
    & $PSCommandPath -LaunchOnly $statePath
}
else {
    # Session 0 has no desktop: launch through a scheduled task in the logged-on user's session.
    $owner = Get-Process explorer -IncludeUserName -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $owner) { throw 'No user is logged on (no explorer.exe): a WinUI window has no desktop to run in. Sign in once (RDP) and run again.' }
    # The user writes the reports; the folder may have been created by SYSTEM.
    & icacls $out /grant "$($owner.UserName):(OI)(CI)M" | Out-Null
    $taskName = 'ReactorMauiDeviceTests'
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    $action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -LaunchOnly `"$statePath`""
    $principal = New-ScheduledTaskPrincipal -UserId $owner.UserName -LogonType Interactive -RunLevel Limited
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Seconds ($TimeoutSeconds + 300)) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName $taskName -Action $action -Principal $principal -Settings $settings -Force | Out-Null
    try {
        Start-ScheduledTask -TaskName $taskName
        $deadline = (Get-Date).AddSeconds($TimeoutSeconds + 120)
        while (-not (Test-Path $exitFile)) {
            if ((Get-Date) -gt $deadline) { Write-Warning 'The launch task never reported an exit.'; break }
            Start-Sleep -Seconds 2
        }
    }
    finally {
        if (Test-Path $pidFile) { Stop-Process -Id ([int](Get-Content $pidFile)) -Force -ErrorAction SilentlyContinue }
        Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    }
}

# The TAP lines: the streamed file when the app wrote one, else the console log.
$source = if (Test-Path $tapStream) { $tapStream } else { $log }
$lines = if (Test-Path $source) { Get-Content $source } else { @() }
$lines | Where-Object { $_ -match '^((not )?ok \d+|#|1\.\.\d+)' } | Set-Content -Path $tap
Get-Content $tap
$exit = if (Test-Path $exitFile) { "$(Get-Content $exitFile -Raw)".Trim() } else { 'none' }
$done = @(Get-Content $tap | Where-Object { $_.StartsWith($doneMarker) })
if ($exit -eq 'timeout') { Write-Error "Device tests on Windows were stopped after the $TimeoutSeconds s limit (REACTOR_DEVICE_TEST_TIMEOUT), before they finished." -ErrorAction Continue }
# Exactly one run's report, and it passed.
if ($done.Count -ne 1 -or $done[0] -ne "$doneMarker exit=0") {
    Write-Error "Device tests failed or did not finish on Windows (app exit: $exit)." -ErrorAction Continue
    exit 1
}
exit 0
