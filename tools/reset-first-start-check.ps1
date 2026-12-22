# "Reset to first start (Dev only)" end to end with a WoWBoxer Dev build: a running Dev is told "--reset-first-start", closes,
# opens again with the welcome screen, and settings.json has lost only the first-time flags. Used by CI; about 15 s.
# Locally it uses WoWBoxer Dev's own settings file: saved first, put back at the end. Refuses while a WoWBoxer Dev is open.
# -Normal: the normal app's exe, checked to contain none of it.
param([Parameter(Mandatory)][string]$Exe, [string]$Normal)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path

function Test-HasSwitch([string]$exePath) {
    # .NET keeps string literals as UTF-16 in the dll
    $bytes = [IO.File]::ReadAllBytes((Join-Path (Split-Path $exePath) 'WoWBoxer.Layouts.dll'))
    $latin = [Text.Encoding]::GetEncoding(28591)
    $latin.GetString($bytes).Contains($latin.GetString([Text.Encoding]::Unicode.GetBytes('--reset-first-start')))
}
if (-not (Test-HasSwitch $Exe)) { throw 'The Dev build does not have --reset-first-start.' }
if ($Normal) {
    if (Test-HasSwitch (Resolve-Path $Normal).Path) { throw 'The NORMAL app contains --reset-first-start.' }
    Write-Host 'OK  the normal app does not have it'
}

$mutex = $null
if ([Threading.Mutex]::TryOpenExisting('WoWBoxer.Dev.SingleInstance', [ref]$mutex)) { $mutex.Dispose(); throw 'WoWBoxer Dev is open. Quit it first.' }

Add-Type @"
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public static class ResetWindows {
  delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  public static string Titles(int pid) {
    var list = new List<string>();
    EnumWindows((h, l) => {
      uint p; GetWindowThreadProcessId(h, out p);
      if (p == pid && IsWindowVisible(h)) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (sb.Length > 0) list.Add(sb.ToString()); }
      return true; }, IntPtr.Zero);
    return string.Join("|", list);
  }
}
"@
function Get-Ours { Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe } }
function Wait-Window([string]$pattern, [int]$notPid = 0) {
    $until = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $until) {
        foreach ($p in Get-Ours) { if ($p.Id -ne $notPid -and [ResetWindows]::Titles($p.Id) -match $pattern) { return $p } }
        Start-Sleep -Milliseconds 250
    }
    throw "No window like '$pattern' within 30 s (open: $((Get-Ours | ForEach-Object { [ResetWindows]::Titles($_.Id) }) -join ' / '))."
}

$file = Join-Path $env:APPDATA 'WoWBoxer\Dev\settings.json'
$saved = if (Test-Path $file) { [IO.File]::ReadAllBytes($file) } else { $null }
New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
try {
    # lastSeenVersion is wrong on purpose: What's new opens too, and must not stop the reset
    [IO.File]::WriteAllText($file, '{ "firstRunDone": true, "lastSeenVersion": "0.0.1", "checkForUpdates": false, "appOpenCount": 41, "squadStarted": true, "supporterAckAt": "2026-12-01T00:00:00Z", "supporterAckAtOpen": 40, "accounts": ["ONE", "TWO"], "swapKeys": { "next": "Ctrl+Alt+F9" }, "gameExe": "X:\\kept\\WowClassic.exe" }')
    $first = Start-Process $Exe -ArgumentList '--pause' -PassThru
    Wait-Window '(^|\|)WoWBoxer Dev \d' | Out-Null
    Write-Host 'OK  WoWBoxer Dev is open, no welcome screen'

    Start-Process $Exe -ArgumentList '--reset-first-start'
    $second = Wait-Window 'Welcome to WoWBoxer' $first.Id
    if (-not $first.WaitForExit(5000)) { throw 'The first WoWBoxer Dev is still running.' }
    Write-Host 'OK  it closed and opened again with the welcome screen'

    $s = Get-Content $file -Raw -Encoding utf8 | ConvertFrom-Json
    $left = 'firstRunDone', 'lastSeenVersion', 'appOpenCount', 'squadStarted', 'supporterAckAt', 'supporterAckAtOpen' | Where-Object { $s.PSObject.Properties[$_] }
    if ($left) { throw "Not reset: $($left -join ', ')" }
    if (($s.accounts -join ',') -ne 'ONE,TWO' -or $s.swapKeys.next -ne 'Ctrl+Alt+F9' -or $s.gameExe -notlike 'X:\kept\*') { throw "Something that must be kept is gone: $($s | ConvertTo-Json -Compress)" }
    Write-Host 'OK  first-time flags reset; squad rows, hotkeys and the WoW path kept'
}
finally {
    Get-Ours | Stop-Process -Force
    Start-Sleep -Milliseconds 500
    if ($null -ne $saved) { [IO.File]::WriteAllBytes($file, $saved) } else { Remove-Item $file -ErrorAction SilentlyContinue }
}
