<#
.SYNOPSIS
Spec 908 WH1: hot reload with a real edit on Windows. Runs the MAUI sample's probe under `dotnet watch`, waits until its
state has counted to 3 (the positive control), edits the probe's rendered literal, and requires the app to log the edited
render with the state kept (count 3, no restart). Restores the source and ends the app either way. Exit 0 on a pass.
#>
param(
    [int]$StartSeconds = 1200,
    [int]$ReloadSeconds = 180
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $root 'samples\maui\Reactor.Maui.Sample\Reactor.Maui.Sample.csproj'
$source = Join-Path $root 'samples\maui\Reactor.Maui.Sample\HotReloadProbe.cs'
$out = Join-Path $root 'artifacts\hotreload'
New-Item -ItemType Directory -Force $out | Out-Null
$log = Join-Path $out 'probe.log'
$watchLog = Join-Path $out 'watch.log'
Remove-Item $log, $watchLog, "$watchLog.err" -ErrorAction SilentlyContinue
$env:REACTOR_HOTRELOAD_PROBE = $log
$env:DOTNET_WATCH_RESTART_ON_RUDE_EDIT = '0'
$original = [IO.File]::ReadAllText($source)
$edited = $original.Replace('"probe v1 count', '"probe v2 count')
if ($edited -eq $original) { throw 'the probe literal to edit was not found' }

# dotnet watch takes the framework itself (--framework): given only to `run`, its own workspace evaluated the project's
# first framework and found "no managed code changes" in an edit to the running Windows app.
# The WinUI app builds for x64 (an AnyCPU WinUI app doesn't); dotnet watch takes -p for its project, so the platform
# goes in as MSBuild's environment property. (The sample is self-contained on Windows in its project: a clean runner
# has no Windows App Runtime installed.)
$env:Platform = 'x64'
# The self-contained app builds for win-x64; the same runtime identifier for watch's own design-time build, so its
# baseline is the running app's build (without it watch reported "No managed code changes to apply" for a real edit).
$env:RuntimeIdentifier = 'win-x64'
$watch = Start-Process dotnet -PassThru -NoNewWindow -RedirectStandardOutput $watchLog -RedirectStandardError "$watchLog.err" `
    -ArgumentList @('watch', '--non-interactive', '--verbose', '--project', $project, '--framework', 'net11.0-windows10.0.19041.0')

function Wait-Log([string]$text, [int]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        if ((Test-Path $log) -and (Select-String -Path $log -SimpleMatch -Quiet -Pattern $text)) { return $true }
        if ($watch.HasExited) { return $false }
        Start-Sleep -Seconds 2
    }
    return $false
}

$verdict = 'FAIL'
try {
    if (-not (Wait-Log 'render probe v1 count 3' $StartSeconds)) { throw 'the probe never rendered "v1 count 3" under dotnet watch (positive control)' }
    Start-Sleep -Seconds 3
    $before = @(Get-Content $log).Count
    [IO.File]::WriteAllText($source, $edited)
    "edited $source at $(Get-Date -Format o)"
    if (-not (Wait-Log 'render probe v2 count 3' $ReloadSeconds)) { throw 'the edit never re-rendered with the state kept ("v2 count 3")' }
    $after = @(Get-Content $log | Select-Object -Skip $before)
    if ($after | Where-Object { $_ -match 'count [012]$' }) { throw "the app restarted: the state was lost after the edit ($($after -join '; '))" }
    $verdict = 'PASS'
}
finally {
    [IO.File]::WriteAllText($source, $original)
    if (-not $watch.HasExited) { & taskkill /T /F /PID $watch.Id 2>&1 | Out-Null }
    Get-Process -Name 'Reactor.Maui.Sample' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    '--- probe log'
    if (Test-Path $log) { Get-Content $log }
    if ($verdict -ne 'PASS') {
        '--- application errors'
        Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 2; StartTime = (Get-Date).AddHours(-1) } -MaxEvents 10 -ErrorAction SilentlyContinue |
            ForEach-Object { "$($_.TimeCreated) $($_.ProviderName) ($($_.Id)): $((($_.Message -split "`n") | Where-Object { $_.Trim() } | Select-Object -First 8) -join ' | ')" }
    }
    '--- dotnet watch (tail)'
    if (Test-Path $watchLog) { Get-Content $watchLog -Tail 60 }
    if (Test-Path "$watchLog.err") { Get-Content "$watchLog.err" -Tail 120 }
    "WH1 $verdict"
}
if ($verdict -ne 'PASS') { exit 1 }
