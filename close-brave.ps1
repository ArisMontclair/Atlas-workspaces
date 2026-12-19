$ErrorActionPreference = "Continue"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$log = Join-Path $root "logs\close-brave.log"

Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;
public static class WinClose2 {
  public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr w, IntPtr l);
  public static List<string> Close(uint[] pids){
     var res = new List<string>();
     EnumWindows((h,l) => {
        uint pid; GetWindowThreadProcessId(h, out pid);
        if(Array.IndexOf(pids, pid)>=0 && IsWindowVisible(h)){
           var sb = new StringBuilder(256); GetWindowText(h, sb, 256);
           if(sb.Length>0){ PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); res.Add(pid + " | " + sb.ToString()); }
        }
        return true;
     }, IntPtr.Zero);
     return res;
  }
}
"@

$pids = @(Get-Process brave -EA 0 | ForEach-Object { [uint32]$_.Id })
if ($pids.Count -eq 0) { "no brave" | Set-Content $log -Encoding UTF8; exit 0 }

$r = [WinClose2]::Close($pids)
$lines = @("sent WM_CLOSE to: " + ($r -join " ; "))
for ($i = 0; $i -lt 25; $i++) {
  Start-Sleep -Milliseconds 700
  if (@(Get-Process brave -EA 0).Count -eq 0) { break }
}
$lines += ("brave left=" + @(Get-Process brave -EA 0).Count)
$lines | Set-Content $log -Encoding UTF8
