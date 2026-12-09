<#
.SYNOPSIS
The Windows device run's verdict (spec 908 WR2), separate from run.ps1 so it can be tested without an app.

.DESCRIPTION
Get-RunVerdict takes the merged TAP lines (before run.ps1's recomputed summary), how the last segment ended and the
skip inventory, and returns the problems that make the run fail and the warnings that don't. In gate mode every
condition holds or the run fails: one plan; every fixture 1..N reported exactly once; the last segment printed exactly
one done marker whose exit agrees with the process's exit code; no failure, crash or hang; the in-session
prerequisites (animations on, an input desktop) effective; and every skip listed in the inventory with an accepted
class and its reason. Outside gate mode (characterization, a filtered dispatch) only the first rule set that run.ps1
always applied counts (a finished report with no failure); the rest are warnings.
#>

function Read-SkipInventory([string]$Path) {
    $inventory = @{}
    if (-not $Path -or -not (Test-Path $Path)) { return $inventory }
    foreach ($line in Get-Content $Path) {
        if ($line -match '^\s*(#|$)') { continue }
        $name, $class, $reason = $line -split "`t", 3
        $inventory[$name] = [pscustomobject]@{ Class = $class; Reason = $reason }
    }
    return $inventory
}

function Get-RunVerdict {
    param(
        [string[]]$Lines,
        [bool]$Finished,
        [string]$MarkerExit,
        [string]$ProcessExit,
        [int]$Crashes,
        [hashtable]$Inventory = @{},
        [string[]]$AcceptedSkipClasses = @('not-applicable', 'deferred-4g-2', 'deferred-4g-3'),
        [switch]$Gate
    )
    $gateProblems = [System.Collections.Generic.List[string]]::new()
    $always = [System.Collections.Generic.List[string]]::new()

    $plans = @($Lines | Where-Object { $_ -match '^1\.\.(\d+)$' })
    $planned = if ($plans.Count -eq 1) { [int]($plans[0] -replace '^1\.\.', '') } else { -1 }
    if ($plans.Count -ne 1) { $gateProblems.Add("expected one TAP plan, found $($plans.Count)") }
    elseif ($planned -le 0) { $gateProblems.Add('the plan names no fixture') }

    $results = foreach ($line in $Lines) {
        if ($line -match '^(not ok|ok) (\d+) - (.+?)(?: # (.*))?$') {
            [pscustomobject]@{ Ok = $Matches[1] -eq 'ok'; Number = [int]$Matches[2]; Name = $Matches[3]; Note = $Matches[4] }
        }
    }
    $results = @($results)
    $failed = @($results | Where-Object { -not $_.Ok }).Count
    if (-not $Finished) { $always.Add('the run did not finish (no done marker in the last segment)') }
    if ($failed -gt 0) { $always.Add("$failed fixture(s) failed") }

    if ($planned -gt 0) {
        $numbers = @($results | ForEach-Object Number)
        $duplicates = @($numbers | Group-Object | Where-Object Count -gt 1 | ForEach-Object Name)
        $missing = @(1..$planned | Where-Object { $numbers -notcontains $_ })
        $extra = @($numbers | Where-Object { $_ -lt 1 -or $_ -gt $planned })
        if ($duplicates.Count -gt 0) { $gateProblems.Add("fixtures reported more than once: $($duplicates -join ', ')") }
        if ($missing.Count -gt 0) { $gateProblems.Add("$($missing.Count) of $planned fixtures never reported (first: $((@($missing | Select-Object -First 5)) -join ', '))") }
        if ($extra.Count -gt 0) { $gateProblems.Add("results outside the plan: $($extra -join ', ')") }
    }
    if ($Finished) {
        if ($MarkerExit -notin @('0', '1')) { $gateProblems.Add("the done marker's exit is '$MarkerExit'") }
        elseif ($ProcessExit -ne $MarkerExit) { $gateProblems.Add("the done marker says exit=$MarkerExit but the app exited with '$ProcessExit'") }
        # Agreement isn't success: a run passes only when both say 0 (exit=1 from both, with every line ok, fails).
        if ($MarkerExit -ne '0' -or $ProcessExit -ne '0') { $always.Add("the app didn't report success (marker exit=$MarkerExit, process exit $ProcessExit)") }
    }
    if ($Crashes -gt 0) { $gateProblems.Add("$Crashes crash(es) or hang(s)") }

    $prerequisites = @($Lines | Where-Object { $_ -like '# windows prerequisites:*' })
    if ($prerequisites.Count -eq 0) { $gateProblems.Add('no prerequisites line: the app never reported its session') }
    foreach ($p in $prerequisites) {
        if ($p -notmatch 'animations True') { $gateProblems.Add("animations are off in the app's session ($p)") }
        if ($p -notmatch 'input desktop open') { $gateProblems.Add("no input desktop in the app's session ($p)") }
        if ($p -notmatch 'foreground True') { $gateProblems.Add("the test window wasn't in front in the app's session ($p)") }
    }

    foreach ($skip in @($results | Where-Object { $_.Ok -and $_.Note -like 'SKIP*' })) {
        $reason = $skip.Note.Substring(4).Trim()
        $entry = $Inventory[$skip.Name]
        if (-not $entry) { $gateProblems.Add("unlisted skip: $($skip.Number) $($skip.Name) ($reason)") }
        elseif ($AcceptedSkipClasses -notcontains $entry.Class) { $gateProblems.Add("skip of class $($entry.Class): $($skip.Name)") }
        elseif (-not $reason.Contains($entry.Reason)) { $gateProblems.Add("skip with another reason than listed: $($skip.Name) ($reason)") }
    }

    if ($Gate) { [pscustomobject]@{ Problems = @($always) + @($gateProblems); Warnings = @() } }
    else { [pscustomobject]@{ Problems = @($always); Warnings = @($gateProblems) } }
}

<#
.SYNOPSIS
Whether a workflow run is a gate (spec 908 WR2, revision 2), and which fixtures it runs. Every automatic run (a pull
request, a push to any branch) is a gate unless it is the characterization suite; only a manual dispatch may run
diagnostically, and only when it doesn't ask for the gate. An unknown event or suite is a gate (fail closed).
#>
function Get-RunMode {
    param([string]$EventName, [string]$Suite, [string]$GateInput, [string]$FilterInput)
    $characterization = 'Characterize_Win|Characterize_Desk_I1|Characterize_Desk_I5|Characterize_Desk_I6|Characterize_Desk_I8|Characterize_Desk_I9'
    $gate = if ($Suite -eq 'characterization') { $false }
        elseif ($EventName -eq 'workflow_dispatch') { $GateInput -eq 'true' }
        else { $true }
    $filter = switch ($Suite) {
        'characterization' { $characterization }
        'selected' { if ($EventName -eq 'workflow_dispatch') { $FilterInput } else { '' } }
        default { '' }
    }
    [pscustomobject]@{ Gate = $gate; Filter = $filter }
}
