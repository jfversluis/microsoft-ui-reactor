# Turns Windows' "Animation effects" on (SPI_SETCLIENTAREAANIMATION) and reports the setting read back.
# The hosted image has it off, which WinUI's UISettings.AnimationsEnabled and so MAUI's ticker read: every tween would
# land at once and animation fixtures and benchmarks would measure reduced motion (spec 908 W1.6, W12). The runner is
# ephemeral, so the setting isn't restored. With -Require, a setting still off after the write fails the step (WR2).
param([switch]$Require)

Add-Type -Namespace Win32 -Name Spi -MemberDefinition @'
[DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);
[DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint param, System.IntPtr value, uint winIni);
'@
$on = $false; [void][Win32.Spi]::SystemParametersInfo(0x1042, 0, [ref]$on, 0); "animation effects before: $on"
if (-not [Win32.Spi]::SystemParametersInfo(0x1043, 0, [System.IntPtr]1, 3)) { "::warning::SystemParametersInfo(SPI_SETCLIENTAREAANIMATION) failed" }
$on = $false; [void][Win32.Spi]::SystemParametersInfo(0x1042, 0, [ref]$on, 0); "animation effects after: $on"
if (-not $on -and $Require) { "::error::animation effects are still off; the run's prerequisite isn't met"; exit 1 }
exit 0
