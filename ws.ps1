param(
  [Parameter(Mandatory = $true)][string]$Action,
  [string]$Id = "01",
  [switch]$SkipHermes,
  [switch]$DryRun
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$logDir = Join-Path $root "logs"
if (-not (Test-Path $logDir)) { New-Item -ItemType Directory -Path $logDir | Out-Null }
$log = Join-Path $logDir "ws.log"

function Say([string]$m) {
  ("{0:yyyy-MM-dd HH:mm:ss} {1}" -f (Get-Date), $m) | Add-Content -Path $log -Encoding UTF8
}

$brave = "C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe"
$hermesExe = "C:\Users\Admin\AppData\Local\hermes\hermes-agent\apps\desktop\release\win-unpacked\Hermes.exe"
$voxUrl = "https://100.107.90.117:8080/"
$voxProfile = Join-Path $root "vox-brave-profile"

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class W32 {
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
}
"@

$cuaExe = "C:\Users\Admin\AppData\Local\Programs\Cua\cua-driver\bin\cua-driver.exe"
$reg = Get-Content (Join-Path $root "registry.json") -Raw | ConvertFrom-Json

function Ensure-Cua {
  # The cua-driver daemon can die (e.g. when Explorer restarts): list_windows then hangs
  # or times out, and every placement fails. Bring it back before using it.
  if (-not (Get-Process cua-driver -ErrorAction SilentlyContinue)) {
    Start-Process -FilePath $cuaExe -ArgumentList "serve" -WindowStyle Hidden
    Start-Sleep -Seconds 3
    Say "cua-driver daemon restarted"
  }
}

function Invoke-Cua([string[]]$cargs) {
  $prev = $ErrorActionPreference
  $ErrorActionPreference = "Continue"
  try { $out = & $cuaExe @cargs 2>&1 | Out-String } catch { $out = "ERR " + $_.Exception.Message } finally { $ErrorActionPreference = $prev }
  $out
}

$script:cuaChecked = $false
function Get-Win {
  if (-not $script:cuaChecked) { $script:cuaChecked = $true; Ensure-Cua }
  $raw = Invoke-Cua @("call", "list_windows")
  $i = $raw.IndexOf("{")
  if ($i -lt 0) { return @() }
  try { ($raw.Substring($i) | ConvertFrom-Json).windows } catch { @() }
}

function Find-Win([string]$app) {
  $wins = Get-Win
  switch ($app) {
    "voxaris"  { $wins | Where-Object { $_.app_name -eq "brave.exe" -and $_.title -match "Voxaris" } | Select-Object -First 1 }
    "brave"    { $wins | Where-Object { $_.app_name -eq "brave.exe" -and $_.title -notmatch "Voxaris" } | Select-Object -First 1 }
    "hermes"   { $wins | Where-Object { $_.app_name -eq "Hermes.exe" } | Select-Object -First 1 }
    "whatsapp" { $wins | Where-Object { $_.app_name -like "WhatsApp*" } | Select-Object -First 1 }
  }
}

function Start-Target([string]$app, $s) {
  switch ($app) {
    "voxaris" {
      $args = @(
        "--user-data-dir=$voxProfile",
        "--no-first-run",
        "--no-default-browser-check",
        "--ignore-certificate-errors",
        "--use-fake-ui-for-media-stream",
        "--app=$voxUrl",
        "--window-position=$([int]$s.x),$([int]$s.y)",
        "--window-size=$([int]$s.w),$([int]$s.h)"
      )
      Start-Process -FilePath $brave -ArgumentList $args | Out-Null
    }
    "brave" {
      Start-Process -FilePath $brave -ArgumentList @("--restore-last-session") | Out-Null
    }
    "hermes" {
      Start-Process -FilePath $hermesExe | Out-Null
    }
    "whatsapp" {
      Start-Process -FilePath "explorer.exe" -ArgumentList "shell:AppsFolder\5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App" | Out-Null
    }
  }
  Say "launched $app"
}

function Place($win, $s) {
  $payload = (@{
      pid       = [int]$win.pid
      window_id = [int]$win.window_id
      x         = [int]$s.x
      y         = [int]$s.y
      width     = [int]$s.w
      height    = [int]$s.h
    } | ConvertTo-Json -Compress)
  $prev = $ErrorActionPreference
  $ErrorActionPreference = "Continue"
  try { $out = ($payload | & $cuaExe call set_window_frame 2>&1 | Out-String) } catch { $out = "ERR " + $_.Exception.Message } finally { $ErrorActionPreference = $prev }
  if ($out -match "maximized") {
    # ShowWindow(SW_RESTORE) does nothing on Electron windows here; SC_RESTORE does.
    [W32]::SendMessage([IntPtr][int64]$win.window_id, 0x0112, [IntPtr]0xF120, [IntPtr]::Zero) | Out-Null
    [W32]::ShowWindow([IntPtr][int64]$win.window_id, 9) | Out-Null
    Start-Sleep -Milliseconds 700
    $prev = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try { $out = ($payload | & $cuaExe call set_window_frame 2>&1 | Out-String) } catch { $out = "ERR " + $_.Exception.Message } finally { $ErrorActionPreference = $prev }
  }
  $ok = $out -match '"effect":\s*"confirmed"'
  if (-not $ok) {
    $snippet = ($out -replace "\s+", " ").Trim()
    if ($snippet.Length -gt 200) { $snippet = $snippet.Substring(0, 200) }
    Say ("frame failed raw: " + $snippet)
  }
  Say ("frame {0} pid={1} -> {2}" -f $win.app_name, $win.pid, $ok)
  if ($ok) {
    [W32]::ShowWindow([IntPtr][int64]$win.window_id, 3) | Out-Null
    Start-Sleep -Milliseconds 300
    Say ("maximize {0} pid={1}" -f $win.app_name, $win.pid)
  }
  $ok
}


function Close-All {
  Say "empty: closing everything"
  $skip = @("explorer.exe", "StreamDeck.exe", "TextInputHost.exe", "SearchHost.exe", "StartMenuExperienceHost.exe", "ShellExperienceHost.exe", "LockApp.exe")
  if ($SkipHermes) { $skip += "Hermes.exe"; Say "skip-hermes (test mode)" }
  $chain = @()
  $cur = $PID
  for ($k = 0; $k -lt 10; $k++) {
    $p = Get-CimInstance Win32_Process -Filter "ProcessId=$cur" -EA 0
    if (-not $p) { break }
    $chain += [int]$p.ProcessId
    $cur = [int]$p.ParentProcessId
    if ($cur -le 4) { break }
  }
  $targets = Get-Win | Where-Object {
    $_.app_name -and ($skip -notcontains $_.app_name) -and ($_.app_name -notmatch "Cua") -and ($_.bounds.width -gt 200) -and ($_.title -ne "") -and
    ($chain -notcontains [int]$_.pid) -and
    -not ($_.app_name -eq "WindowsTerminal.exe" -and $_.title -match "powershell|pwsh|cmd\.exe")
  }
  if ($DryRun) { Say ("dry run targets: " + (($targets | ForEach-Object { $_.app_name + " [" + $_.title + "]" }) -join " ; ")); return }
  foreach ($t in $targets) {
    [W32]::PostMessage([IntPtr][int64]$t.window_id, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Say ("close " + $t.app_name + " [" + $t.title + "]")
  }
  Start-Sleep -Milliseconds 1800

  Add-Type -AssemblyName UIAutomationClient
  Add-Type -AssemblyName UIAutomationTypes
  for ($i = 0; $i -lt 12; $i++) {
    $remaining = @(Get-Win | Where-Object { $_.app_name -eq "brave.exe" })
    if ($remaining.Count -eq 0) { break }
    foreach ($w in $remaining) {
      try {
        $el = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr][int64]$w.window_id)
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, "Close all")
        $btn = $el.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($btn) {
          $inv = $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
          $inv.Invoke()
          Say "pressed Close all"
        }
      } catch { Say ("uia " + $_.Exception.Message) }
    }
    Start-Sleep -Milliseconds 900
  }
  Start-Sleep -Milliseconds 600
  $stubborn = @(Get-Win | Where-Object {
    $_.app_name -and ($skip -notcontains $_.app_name) -and ($_.app_name -notmatch "Cua") -and ($_.bounds.width -gt 200) -and ($_.title -ne "") -and
    ($chain -notcontains [int]$_.pid) -and
    -not ($_.app_name -eq "WindowsTerminal.exe" -and $_.title -match "powershell|pwsh|cmd\.exe")
  })
  foreach ($w in $stubborn) {
    if ($w.app_name -eq "brave.exe") { Say ("brave still open: " + $w.title); continue }
    try { Stop-Process -Id ([int]$w.pid) -Force -ErrorAction SilentlyContinue; Say ("forced " + $w.app_name + " pid " + $w.pid) } catch { Say ("force failed " + $w.app_name) }
  }
  Start-Sleep -Milliseconds 900
  $left = @(Get-Win | Where-Object {
    $_.app_name -and ($skip -notcontains $_.app_name) -and ($_.app_name -notmatch "Cua") -and ($_.bounds.width -gt 200) -and ($_.title -ne "") -and
    ($chain -notcontains [int]$_.pid) -and
    -not ($_.app_name -eq "WindowsTerminal.exe" -and $_.title -match "powershell|pwsh|cmd\.exe")
  })
  Say ("empty done, windows left=" + $left.Count)
}

function Open-Workspace($w) {
  Say "open $($w.id) $($w.name)"
  foreach ($slot in @("S1", "S2", "S3", "S4")) {
    $app = $w.slots.$slot
    if (-not $app) { continue }
    $s = $reg.screens.$slot
    $win = Find-Win $app
    if (-not $win) {
      Start-Target $app $s
      $deadline = (Get-Date).AddSeconds(25)
      while (-not $win -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 700
        $win = Find-Win $app
      }
    }
    if ($win) {
      if ($win.minimized) {
        # A minimized window refuses set_window_frame: restore it first (SC_RESTORE works where ShowWindow alone may not).
        [W32]::SendMessage([IntPtr][int64]$win.window_id, 0x0112, [IntPtr]0xF120, [IntPtr]::Zero) | Out-Null
        [W32]::ShowWindow([IntPtr][int64]$win.window_id, 9) | Out-Null
        Start-Sleep -Milliseconds 500
        Say ("restored minimized " + $win.app_name)
      }
      $placed = Place $win $s
      Say ("placed {0} on {1} at {2},{3} {4}x{5} [{6}] {7}" -f $app, $slot, [int]$s.x, [int]$s.y, [int]$s.w, [int]$s.h, $win.title, $placed)
    } else {
      Say "FAILED to find window for $app on $slot"
    }
  }
  Say "done $($w.id)"
}

switch ($Action) {
  "list" {
    $reg.workspaces | ForEach-Object { "{0}  {1}  {2}" -f $_.id, $_.name, (($_.slots.PSObject.Properties | ForEach-Object { $_.Name + "=" + $_.Value }) -join " ") }
  }
  "open" {
    $ws = $reg.workspaces | Where-Object { $_.id -eq $Id } | Select-Object -First 1
    if (-not $ws) { Say "unknown workspace $Id"; exit 1 }
    if ($ws.closeAll) {
      try { Close-All } catch { Say ("ERROR " + $_.Exception.Message) }
    } else {
      try { Open-Workspace $ws } catch { Say ("ERROR " + $_.Exception.Message) }
    }
  }
  default { Say "unknown action $Action"; exit 1 }
}
