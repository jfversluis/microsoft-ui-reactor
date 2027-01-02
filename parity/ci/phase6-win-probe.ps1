# Phase 6 characterization (spec 910 P6-4, P6-6, P6-7; scratch, never merged): what Windows lets us measure from
# outside an app — launch timing, memory, frame statistics — on a harness-built original.
param([string]$Exe, [string]$FirstId, [string]$Out, [int]$Runs = 6, [string]$ScrollId = '')
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class W {
  [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, int d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  public static int Cloaked(IntPtr h) { int v; DwmGetWindowAttribute(h, 14, out v, 4); return v; }
}
"@
New-Item -ItemType Directory -Force $Out | Out-Null
$lines = @()
for ($r = 1; $r -le $Runs; $r++) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $p = Start-Process $Exe -PassThru
  $tHandle = $tVisible = $tUncloaked = $tId = -1
  while ($sw.ElapsedMilliseconds -lt 60000) {
    $p.Refresh(); $h = $p.MainWindowHandle
    if ($h -ne [IntPtr]::Zero) {
      if ($tHandle -lt 0) { $tHandle = $sw.ElapsedMilliseconds }
      if ($tVisible -lt 0 -and [W]::IsWindowVisible($h)) { $tVisible = $sw.ElapsedMilliseconds }
      if ($tUncloaked -lt 0 -and [W]::IsWindowVisible($h) -and [W]::Cloaked($h) -eq 0) { $tUncloaked = $sw.ElapsedMilliseconds }
      if ($tId -lt 0) {
        $root = [Windows.Automation.AutomationElement]::FromHandle($h)
        $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, $FirstId)
        if ($root.FindFirst([Windows.Automation.TreeScope]::Descendants, $c)) { $tId = $sw.ElapsedMilliseconds; break }
      }
    }
    Start-Sleep -Milliseconds 10
  }
  $startToCreate = ((Get-Process -Id $p.Id).StartTime - (Get-Date).AddMilliseconds(-$sw.ElapsedMilliseconds)).TotalMilliseconds
  Start-Sleep 3; $p.Refresh()
  $lines += "run $r handle $tHandle visible $tVisible uncloaked $tUncloaked firstId $tId ms; private $([math]::Round($p.PrivateMemorySize64/1MB,1)) MB ws $([math]::Round($p.WorkingSet64/1MB,1)) MB; cpu $([math]::Round($p.TotalProcessorTime.TotalMilliseconds)) ms"
  if ($r -eq $Runs) {
    # PresentMon: frames of this process while idle, then while scrolling with the wheel over the content
    $pm = "$env:RUNNER_TEMP\PresentMon.exe"
    if (-not (Test-Path $pm)) { Invoke-WebRequest https://github.com/GameTechDev/PresentMon/releases/download/v2.3.0/PresentMon-2.3.0-x64.exe -OutFile $pm }
    [W]::ShowWindow($p.MainWindowHandle, 3) | Out-Null; Start-Sleep 1
    & $pm --process_id $p.Id --timed 4 --terminate_after_timed --stop_existing_session --no_console_stats --output_file "$Out\pm-idle.csv" 2>&1 | Out-File "$Out\pm-idle.log"
    $cpu0 = $p.TotalProcessorTime
    $job = Start-Job -ScriptBlock { param($pm, $id, $o) & $pm --process_id $id --timed 6 --terminate_after_timed --stop_existing_session --no_console_stats --output_file "$o\pm-scroll.csv" 2>&1 | Out-File "$o\pm-scroll.log" } -ArgumentList $pm, $p.Id, $Out
    Start-Sleep 1
    $root = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle); $rect = $root.Current.BoundingRectangle
    [W]::SetCursorPos([int]($rect.X + $rect.Width/2), [int]($rect.Y + $rect.Height*0.6)) | Out-Null
    for ($i = 0; $i -lt 20; $i++) { [W]::mouse_event(0x0800, 0, 0, -240, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
    for ($i = 0; $i -lt 20; $i++) { [W]::mouse_event(0x0800, 0, 0, 240, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
    Wait-Job $job -Timeout 30 | Out-Null; $p.Refresh()
    $lines += "scroll cpu $([math]::Round(($p.TotalProcessorTime - $cpu0).TotalMilliseconds)) ms over 40 wheel steps"
    foreach ($f in 'pm-idle.csv','pm-scroll.csv') { if (Test-Path "$Out\$f") { $rows = (Import-Csv "$Out\$f"); $lines += "$f rows $($rows.Count) apps [$(($rows | Select-Object -ExpandProperty Application -Unique) -join ',')] presentModes [$(($rows | Select-Object -ExpandProperty PresentMode -Unique) -join ',')]" } else { $lines += "$f missing: $(Get-Content "$Out\$($f -replace '.csv','.log')" -Raw)" } }
  }
  Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue; Start-Sleep 2
}
$lines | Tee-Object "$Out\summary.txt"
