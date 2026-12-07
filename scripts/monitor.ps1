<#
  monitor.ps1 - control an external monitor's brightness and volume over DDC/CI 
  Uses Windows' built-in dxva2.dll, the standard Windows monitor-configuration API.

  Examples:
    .\monitor.ps1                     # show current brightness and volume
    .\monitor.ps1 -Brightness 40      # set brightness (0-100)
    .\monitor.ps1 -Volume 20          # set volume (0-100)
    .\monitor.ps1 -Brightness +10     # relative change (also -10)
    .\monitor.ps1 -Mute / -Unmute
#>
param([string]$Brightness, [string]$Volume, [switch]$Mute, [switch]$Unmute)

if (-not ('LgDdc' -as [type])) {
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class LgDdc {
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
  public struct PM { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string d; }
  delegate bool EnumProc(IntPtr m, IntPtr dc, IntPtr r, IntPtr p);
  [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EnumProc cb, IntPtr p);
  [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
  [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PM[] a);
  [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitors(uint n, PM[] a);
  [DllImport("dxva2.dll")] public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte c, out uint t, out uint cur, out uint max);
  [DllImport("dxva2.dll")] public static extern bool SetVCPFeature(IntPtr h, byte c, uint v);
  public static PM[] All() { var l = new List<PM>();
    EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m,dc,r,p) => { uint n;
      if (GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n) && n > 0) { var a = new PM[n]; if (GetPhysicalMonitorsFromHMONITOR(m, n, a)) l.AddRange(a); }
      return true; }, IntPtr.Zero);
    return l.ToArray(); }
}
"@
}

$VCP = @{ Brightness = 0x10; Volume = 0x62; Mute = 0x8D }   # Mute: 1 = muted, 2 = unmuted

function Get-Vcp($h, $code) {
  $t=0; $cur=0; $max=0
  for ($i=0; $i -lt 3; $i++) {
    if ([LgDdc]::GetVCPFeatureAndVCPFeatureReply($h, $code, [ref]$t, [ref]$cur, [ref]$max)) { return @($cur, $max) }
    Start-Sleep -Milliseconds 50 }
  return $null
}
function Set-Vcp($h, $code, $val) {
  for ($i=0; $i -lt 3; $i++) { if ([LgDdc]::SetVCPFeature($h, $code, [uint32]$val)) { return $true }; Start-Sleep -Milliseconds 50 }
  return $false
}
function Resolve-Value($spec, $cur, $max) {
  if ($spec -match '^[+-]\d+$') { $v = $cur + [int]$spec } else { $v = [int]$spec }
  [Math]::Max(0, [Math]::Min($max, $v))
}

$mons = [LgDdc]::All()
foreach ($m in $mons) {
  $b = Get-Vcp $m.h $VCP.Brightness
  if (-not $b) { continue }   # monitor without DDC/CI (e.g. laptop panel)
  if ($Brightness) { $v = Resolve-Value $Brightness $b[0] $b[1]; if (-not (Set-Vcp $m.h $VCP.Brightness $v)) { Write-Warning "Brightness set failed" } }
  if ($Volume)     { $c = Get-Vcp $m.h $VCP.Volume; if ($c) { $v = Resolve-Value $Volume $c[0] $c[1]; if (-not (Set-Vcp $m.h $VCP.Volume $v)) { Write-Warning "Volume set failed" } } }
  if ($Mute)   { [void](Set-Vcp $m.h $VCP.Mute 1) }
  if ($Unmute) { [void](Set-Vcp $m.h $VCP.Mute 2) }
  Start-Sleep -Milliseconds 100
  $b = Get-Vcp $m.h $VCP.Brightness; $vol = Get-Vcp $m.h $VCP.Volume; $mu = Get-Vcp $m.h $VCP.Mute
  "{0}: Brightness {1}/{2}  Volume {3}/{4}  Muted {5}" -f $m.d, $b[0], $b[1], $vol[0], $vol[1], ($(if ($mu) { $mu[0] -eq 1 } else { '?' }))
}
[void][LgDdc]::DestroyPhysicalMonitors([uint32]$mons.Count, $mons)
