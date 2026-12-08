<#
.SYNOPSIS
Tests for RunGate.ps1's verdict (spec 908 WR2): every fail-open path the review named fails the gate, and a complete,
passing run passes it (the positive control). Run with pwsh or Windows PowerShell; exits non-zero on a failure.
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'RunGate.ps1')

$failures = 0
function Expect([string]$Name, $Verdict, [string]$Problem) {
    $problems = @($Verdict.Problems)
    $ok = if ($Problem) { @($problems | Where-Object { $_ -like "*$Problem*" }).Count -gt 0 } else { $problems.Count -eq 0 }
    if ($ok) { "ok - $Name" }
    else { $script:failures++; "not ok - ${Name}: problems [$($problems -join ' | ')]" }
}

$prereq = '# windows prerequisites: animations True; input desktop open; foreground True'
$clean = @('# Reactor MAUI device tests on WinUI', '1..3', $prereq, 'ok 1 - A # 5 ms', 'ok 2 - B # SKIP the iPad', 'ok 3 - C # 7 ms')
$inventory = @{ 'B' = [pscustomobject]@{ Class = 'not-applicable'; Reason = 'the iPad' } }
$base = @{ Finished = $true; MarkerExit = '0'; ProcessExit = '0'; Crashes = 0; Inventory = $inventory; Gate = $true }

Expect 'a complete passing run passes the gate (positive control)' (Get-RunVerdict -Lines $clean @base) $null
Expect 'the done marker with a non-zero app exit fails' (Get-RunVerdict -Lines $clean @base -ProcessExit '-1073741189') 'the app exited'
Expect 'a timeout exit fails' (Get-RunVerdict -Lines $clean @base -ProcessExit 'timeout') 'the app exited'
Expect 'no done marker fails' (Get-RunVerdict -Lines $clean @base -Finished $false) 'did not finish'
Expect 'a missing result fails' (Get-RunVerdict -Lines ($clean | Where-Object { $_ -notlike 'ok 3 *' }) @base) 'never reported'
Expect 'a duplicated result fails' (Get-RunVerdict -Lines ($clean + 'ok 3 - C # 7 ms') @base) 'more than once'
Expect 'a result outside the plan fails' (Get-RunVerdict -Lines ($clean + 'ok 4 - D') @base) 'outside the plan'
Expect 'two plans fail' (Get-RunVerdict -Lines ($clean + '1..3') @base) 'one TAP plan'
Expect 'a failure fails' (Get-RunVerdict -Lines (($clean -replace '^ok 3 ', 'not ok 3 ')) @base) 'failed'
Expect 'a crash fails' (Get-RunVerdict -Lines $clean @base -Crashes 1) 'crash'
Expect 'animations off fails' (Get-RunVerdict -Lines ($clean -replace 'animations True', 'animations False') @base) 'animations are off'
Expect 'no input desktop fails' (Get-RunVerdict -Lines ($clean -replace 'input desktop open', 'input desktop unavailable') @base) 'no input desktop'
Expect 'no prerequisites line fails' (Get-RunVerdict -Lines ($clean | Where-Object { $_ -ne $prereq }) @base) 'no prerequisites line'
Expect 'an unlisted skip fails' (Get-RunVerdict -Lines ($clean -replace '^ok 3 - C # 7 ms', 'ok 3 - C # SKIP no driver') @base) 'unlisted skip'
Expect 'a listed skip with another reason fails' (Get-RunVerdict -Lines ($clean -replace 'SKIP the iPad', 'SKIP animations are off') @base) 'another reason'
$pending = @{ 'B' = [pscustomobject]@{ Class = 'pending-4g-1'; Reason = 'the iPad' } }
Expect 'a pending-4g-1 skip fails the gate' (Get-RunVerdict -Lines $clean @base -Inventory $pending) 'class pending-4g-1'
$locale = @{ 'B' = [pscustomobject]@{ Class = 'locale-pass'; Reason = 'the iPad' } }
Expect 'a locale-pass skip fails the gate (the locale pass was removed, W46)' (Get-RunVerdict -Lines $clean @base -Inventory $locale) 'class locale-pass'
Expect 'an empty plan (1..0) fails' (Get-RunVerdict -Lines ($clean -replace '^1\.\.3$', '1..0') @base) 'names no fixture'
Expect "a done marker's exit other than 0 or 1 fails" (Get-RunVerdict -Lines $clean @base -MarkerExit '2' -ProcessExit '2') "done marker's exit"
Expect 'the window not in front fails' (Get-RunVerdict -Lines ($clean -replace 'foreground True', 'foreground False') @base) "wasn't in front"
$diagnostic = Get-RunVerdict -Lines ($clean -replace 'animations True', 'animations False') -Finished $true -MarkerExit '0' -ProcessExit '0' -Crashes 0 -Inventory $inventory
Expect 'outside gate mode a prerequisite is a warning, not a failure' $diagnostic $null
if (@($diagnostic.Warnings | Where-Object { $_ -like '*animations are off*' }).Count -ne 1) { $failures++; 'not ok - the warning is kept outside gate mode' } else { 'ok - the warning is kept outside gate mode' }

$failedExit = @{ Finished = $true; MarkerExit = '1'; ProcessExit = '1'; Crashes = 0; Inventory = $inventory }
Expect 'a complete passing TAP with marker and app both exiting 1 fails the gate' (Get-RunVerdict -Lines $clean @failedExit -Gate) "didn't report success"
Expect 'the same fails outside gate mode too' (Get-RunVerdict -Lines $clean @failedExit) "didn't report success"

# Which runs are gates (revision 2): every automatic run but the characterization; a dispatch only when asked.
function ExpectMode([string]$Name, [string]$EventName, [string]$Suite, [string]$GateInput, [bool]$Gate) {
    $mode = Get-RunMode -EventName $EventName -Suite $Suite -GateInput $GateInput -FilterInput 'X'
    if ($mode.Gate -eq $Gate) { "ok - $Name" } else { $script:failures++; "not ok - ${Name}: gate $($mode.Gate)" }
}
ExpectMode 'a pull request (default suite) is a gate' 'pull_request' 'default' '' $true
ExpectMode 'a pull request on the old matrix (selected, no gate input) is still a gate' 'pull_request' 'selected' '' $true
ExpectMode 'a push to main is a gate' 'push' 'default' '' $true
ExpectMode 'a push to main on the old matrix (selected) is still a gate' 'push' 'selected' '' $true
ExpectMode "a push's characterization is diagnostic" 'push' 'characterization' '' $false
ExpectMode 'a dispatch without the gate input is diagnostic' 'workflow_dispatch' 'selected' 'false' $false
ExpectMode 'a dispatch asking for the gate is a gate' 'workflow_dispatch' 'selected' 'true' $true
ExpectMode 'an unknown event is a gate' 'merge_group' 'selected' '' $true
$prFilter = (Get-RunMode -EventName 'pull_request' -Suite 'selected' -GateInput '' -FilterInput 'Counter').Filter
if ($prFilter -eq '') { 'ok - an automatic run ignores a filter (the whole default suite)' } else { $failures++; "not ok - an automatic run's filter is '$prFilter'" }

# PR #29 R1: SYSTEM mode touches no path the user can write. Statically, over run.ps1's Invoke-SystemMode: only the
# commands below (the Task Scheduler, process lookups and the timeout's stop, reads), no redirection, no file-writing
# .NET call, New-Object only for the Task Scheduler. The checker's positive control: a body that writes is caught.
$allowedCommands = @('Get-Process', 'Write-Error', 'ConvertTo-Json', 'Unregister-ScheduledTask', 'New-ScheduledTaskAction', 'New-ScheduledTaskPrincipal',
    'New-ScheduledTaskSettingsSet', 'New-TimeSpan', 'Register-ScheduledTask', 'Get-Date', 'Start-ScheduledTask', 'Start-Sleep', 'Get-ScheduledTask',
    'Get-ScheduledTaskInfo', 'New-Object', 'ForEach-Object', 'Get-CimInstance', 'Where-Object', 'Select-Object', 'Stop-ScheduledTask', 'Stop-Process',
    'Join-Path', 'Test-Path', 'Get-Content')
$deniedMembers = @('WriteAllText', 'WriteAllLines', 'WriteAllBytes', 'AppendAllText', 'AppendAllLines', 'Create', 'CreateDirectory', 'CreateText', 'Delete',
    'Copy', 'Move', 'Replace', 'SetAccessControl', 'Open', 'OpenWrite', 'Start')
function Get-SystemWrites([System.Management.Automation.Language.Ast]$Body) {
    $found = [Collections.Generic.List[string]]::new()
    foreach ($command in $Body.FindAll({ param($a) $a -is [System.Management.Automation.Language.CommandAst] }, $true)) {
        $name = $command.GetCommandName()
        if (-not $name -or $allowedCommands -notcontains $name) { $found.Add("command $($command.Extent.Text)") }
        elseif ($name -eq 'New-Object' -and $command.Extent.Text -notmatch 'Schedule\.Service') { $found.Add("object $($command.Extent.Text)") }
    }
    foreach ($redirection in $Body.FindAll({ param($a) $a -is [System.Management.Automation.Language.FileRedirectionAst] }, $true)) { $found.Add("redirection $($redirection.Extent.Text)") }
    foreach ($call in $Body.FindAll({ param($a) $a -is [System.Management.Automation.Language.InvokeMemberExpressionAst] }, $true)) {
        if ($deniedMembers -contains "$($call.Member.Value)") { $found.Add("call $($call.Extent.Text)") }
    }
    , $found
}
$runAst = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'run.ps1'), [ref]$null, [ref]$null)
$systemMode = $runAst.Find({ param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $a.Name -eq 'Invoke-SystemMode' }, $true)
if (-not $systemMode) { $failures++; 'not ok - run.ps1 has no Invoke-SystemMode' }
else {
    $writes = Get-SystemWrites $systemMode.Body
    if ($writes.Count -eq 0) { 'ok - SYSTEM mode writes nothing outside the task registration (static)' }
    else { $failures++; "not ok - SYSTEM mode writes: $($writes -join ' | ')" }
}
$planted = [System.Management.Automation.Language.Parser]::ParseInput('function F { Set-Content x y; "a" > b; [IO.File]::WriteAllText("c", "d"); New-Object IO.StreamWriter e; icacls f /grant g }', [ref]$null, [ref]$null)
$caught = Get-SystemWrites $planted
if ($caught.Count -eq 5) { 'ok - the checker catches a planted write of each kind (positive control)' }
else { $failures++; "not ok - the checker caught $($caught.Count) of 5: $($caught -join ' | ')" }
# The dispatch: SYSTEM mode's entry runs Invoke-SystemMode before anything else writes (the first write is after it).
$entry = $runAst.Find({ param($a) $a -is [System.Management.Automation.Language.IfStatementAst] -and $a.Extent.Text -match 'exit \(Invoke-SystemMode\)' }, $true)
$firstWrite = $runAst.Find({ param($a) $a -is [System.Management.Automation.Language.CommandAst] -and @('New-Item', 'Set-Content', 'Remove-Item', 'dotnet') -contains $a.GetCommandName() -and -not ($a.Extent.StartOffset -ge $systemMode.Extent.StartOffset -and $a.Extent.EndOffset -le $systemMode.Extent.EndOffset) -and $a.Extent.Text -notmatch '\$state\.(Pid|Exit|Log)' }, $true)
if ($entry -and $firstWrite -and $entry.Extent.StartOffset -lt $firstWrite.Extent.StartOffset) { 'ok - SYSTEM mode is dispatched before the runner''s first write' }
else { $failures++; "not ok - SYSTEM mode's dispatch ($($entry.Extent.StartLineNumber)) isn't before the first write ($($firstWrite.Extent.Text))" }
$dry = @(& (Join-Path $PSScriptRoot 'run.ps1') -SystemDryRun)
if (($dry -join "`n") -match 'register the task' -and ($dry -join "`n") -notmatch 'copy|write|create|acl') { "ok - the dry run lists SYSTEM's $($dry.Count) steps, none of them a write" }
else { $failures++; "not ok - the dry run: $($dry -join ' | ')" }

if ($failures -gt 0) { "$failures failure(s)"; exit 1 }
'all passed'
