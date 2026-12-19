param([Parameter(Mandatory = $true)][string]$Action)

$ErrorActionPreference = "Stop"

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class KB {
  [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
"@

function Send-Keys([byte[]]$keys) {
  foreach ($k in $keys) { [KB]::keybd_event($k, 0, 0, [UIntPtr]::Zero) }
  [array]::Reverse($keys)
  foreach ($k in $keys) { [KB]::keybd_event($k, 0, 2, [UIntPtr]::Zero) }
}

switch ($Action) {
  "screenshot"  { Start-Process "ms-screenclip:" }
  "desktop"     { (New-Object -ComObject Shell.Application).ToggleDesktop() }
  "snap-max"    { Send-Keys @(0x5B, 0x26) }
  "snap-left"   { Send-Keys @(0x5B, 0x25) }
  "snap-right"  { Send-Keys @(0x5B, 0x27) }
  "snap-down"   { Send-Keys @(0x5B, 0x28) }
  "media-prev"  { Send-Keys @(0xB1) }
  "media-play"  { Send-Keys @(0xB3) }
  "media-next"  { Send-Keys @(0xB0) }
  default       { exit 1 }
}
