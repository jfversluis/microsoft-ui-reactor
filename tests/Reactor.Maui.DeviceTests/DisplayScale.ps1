# Spec 908 Q-2: puts the hosted runner's display above 100% scaling before the app starts, for the position-unit
# characterization (W49). The runner's 1024x768 display allows no scale above 100%, so the largest mode the display adapter
# offers is set first, then the scale through the per-user logical DPI override (what Settings' scale list writes).
# Diagnostic only: it logs every step and exits 0 even when the display can't be scaled (the app's W49 row then reads the
# DPI it got).
param([int]$Percent = 150)

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class ReactorDisplay
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettings(ref DEVMODE dm, int flags);
    [DllImport("user32.dll")] public static extern bool SystemParametersInfo(int action, int param, ref int value, int flags);
    [DllImport("user32.dll")] public static extern bool SystemParametersInfo(int action, int param, IntPtr value, int flags);
}
"@

$scales = 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500
$dm = New-Object ReactorDisplay+DEVMODE
$dm.dmSize = [Runtime.InteropServices.Marshal]::SizeOf([type][ReactorDisplay+DEVMODE])
$modes = @()
for ($i = 0; [ReactorDisplay]::EnumDisplaySettings($null, $i, [ref]$dm); $i++) { $modes += "$($dm.dmPelsWidth)x$($dm.dmPelsHeight)@$($dm.dmBitsPerPel)" }
"display modes: $(($modes | Select-Object -Unique) -join ' ')"
[void][ReactorDisplay]::EnumDisplaySettings($null, -1, [ref]$dm)
"current: $($dm.dmPelsWidth)x$($dm.dmPelsHeight)"
$best = $null
for ($i = 0; [ReactorDisplay]::EnumDisplaySettings($null, $i, [ref]$dm); $i++) {
    if ($dm.dmBitsPerPel -ge 32 -and ($null -eq $best -or $dm.dmPelsWidth * $dm.dmPelsHeight -gt $best.dmPelsWidth * $best.dmPelsHeight)) { $best = $dm }
}
if ($best) {
    $best.dmFields = 0x80000 -bor 0x100000  # DM_PELSWIDTH | DM_PELSHEIGHT
    $result = [ReactorDisplay]::ChangeDisplaySettings([ref]$best, 0)
    "ChangeDisplaySettings to $($best.dmPelsWidth)x$($best.dmPelsHeight): $result"
}
$current = 0
$got = [ReactorDisplay]::SystemParametersInfo(0x009E, 0, [ref]$current, 0)  # SPI_GETLOGICALDPIOVERRIDE (relative index)
"logical DPI override before: read $got, relative index $current"
$target = [array]::IndexOf($scales, $Percent)
if ($target -lt 0) { "no such scale: $Percent"; exit 0 }
# The override is relative to the recommended scale, which is 100% on these displays.
$set = [ReactorDisplay]::SystemParametersInfo(0x009F, $target, [IntPtr]::Zero, 1)  # SPI_SETLOGICALDPIOVERRIDE
[void][ReactorDisplay]::SystemParametersInfo(0x009E, 0, [ref]$current, 0)
"logical DPI override set to +$target ($Percent%): $set; read back $current"
Start-Sleep -Seconds 2
exit 0
