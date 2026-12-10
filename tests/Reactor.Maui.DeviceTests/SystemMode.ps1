<#
.SYNOPSIS
run.ps1's SYSTEM mode (spec 908 WR1, PR #29 R1): what a run started in session 0 does. SYSTEM touches no path the user
can write. It registers and starts a scheduled task that runs run.ps1 itself as the logged-on user (Limited), in that
user's session; the task does the whole run and writes the report. SYSTEM waits on the Task Scheduler, takes the
verdict from the task's result (LastTaskResult), on a timeout stops the task and ends the process tree the Task
Scheduler names (never a PID from a file), unregisters the task, and prints the report's path and the result; it reads
no file the user controls (PR #29 S2).

Invoke-SystemMode's success stream is exactly one integer, the exit code (PR #29 S1); everything else goes to the host.
RunGate.Tests runs it against stubbed Task Scheduler cmdlets (a passing, a failing, an 0x8xxxxxxx and a timed-out task)
and checks its body statically for writes.
#>

# LastTaskResult as the unsigned 32-bit HRESULT or exit code it is (the API may hand back a negative Int32).
function ConvertFrom-TaskResult($Raw) {
    if ($null -eq $Raw) { return $null }
    [int64]$Raw -band 0xFFFFFFFFL
}

function Format-TaskResult($Value) {
    if ($null -eq $Value) { 'no result' } else { '0x{0:X8} ({0})' -f [int64]$Value }
}

function Invoke-SystemMode {
    param(
        [System.Collections.IDictionary]$Forward,
        [string]$Script,
        [string]$Root,
        [string]$Report,
        [int]$LimitSeconds,
        [switch]$DryRun,
        [int]$PollSeconds = 5,
        [int]$StartWithinSeconds = 120,
        [int]$GraceSeconds = 60
    )
    $taskName = 'ReactorMauiDeviceTests'
    if ($DryRun) {
        foreach ($step in @(
            "find the logged-on user (explorer.exe's owner)",
            "register the task $taskName as that user (Limited), running run.ps1 with -InUserSession",
            'start the task',
            'wait on the Task Scheduler (state, LastRunTime, LastTaskResult)',
            "on a timeout ($LimitSeconds s): read the running instance's process from the Task Scheduler, stop the task, end that process tree (the user's session, started after the launch)",
            'unregister the task',
            "print the report's path ($Report) and the task's result",
            "exit with 0 for a task result of 0, else 1")) { Write-Host $step }
        return 0
    }
    $owner = Get-Process explorer -IncludeUserName -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $owner) { Write-Host 'No user is logged on (no explorer.exe): a WinUI window has no desktop to run in. Sign in once (RDP) and run again.'; return 2 }
    $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($Forward | ConvertTo-Json -Compress)))
    # The same PowerShell as this one, so the user's run is the run a user would start.
    $engine = (Get-Process -Id $PID).Path
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    $action = New-ScheduledTaskAction -Execute $engine -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$Script`" -InUserSession $encoded" -WorkingDirectory $Root
    $principal = New-ScheduledTaskPrincipal -UserId $owner.UserName -LogonType Interactive -RunLevel Limited
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Seconds $LimitSeconds) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew
    $null = Register-ScheduledTask -TaskName $taskName -Action $action -Principal $principal -Settings $settings -Force
    $result = $null
    $timedOut = $false
    try {
        $launched = Get-Date
        $null = Start-ScheduledTask -TaskName $taskName
        $deadline = $launched.AddSeconds($LimitSeconds + $GraceSeconds)
        $startBy = $launched.AddSeconds($StartWithinSeconds)
        while ($true) {
            Start-Sleep -Seconds $PollSeconds
            $task = Get-ScheduledTask -TaskName $taskName
            $info = Get-ScheduledTaskInfo -TaskName $taskName
            $ran = $info.LastRunTime -ge $launched.AddSeconds(-2)
            if ($task.State -ne 'Running' -and $ran) { $result = ConvertFrom-TaskResult $info.LastTaskResult; break }
            if ($task.State -ne 'Running' -and -not $ran -and (Get-Date) -gt $startBy) { Write-Host "The user's task never started."; break }
            if ((Get-Date) -gt $deadline) {
                Write-Host "The user's run didn't finish within $LimitSeconds s: stopping it."
                # The running instance's process as the Task Scheduler knows it, and its descendants, each in the user's
                # session and started after the launch; collected before the stop, which ends only the root.
                $service = New-Object -ComObject Schedule.Service
                $null = $service.Connect()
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
                $null = Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
                foreach ($id in $tree) { $null = Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
                $timedOut = $true
                break
            }
        }
    }
    finally {
        $null = Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    }
    # The report is the user's file: its path, not its content (PR #29 S2).
    Write-Host "# run.ps1 (SYSTEM): the report is $Report"
    Write-Host "# run.ps1 (SYSTEM): the user's run ended with $(if ($timedOut) { 'a timeout' } else { Format-TaskResult $result })"
    if (-not $timedOut -and $result -eq 0) { return 0 }
    return 1
}
