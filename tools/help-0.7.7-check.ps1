# RUN IT, NEVER DOT-SOURCE IT:  powershell -ExecutionPolicy Bypass -File tools\help-0.7.7-check.ps1 [-Exe <WoWBoxer Dev exe>]
# The v0.7.7 fixes with the WoWBoxer Dev build (its own settings – the normal app's are never touched) and three FAKE WoW
# clients (tools\fakewow). Presses no keys and no mouse buttons; this script maximises and restores the fake windows.
#  1. A follower on top that the user maximises stays maximised and on top; restored, it is back in its slot, on top.
#  2. A follower the "game" resizes to full size is still taken off "on top" (the v0.7.6 guard).
#  3. A swap of the others leaves a maximised window alone; a swap that moves it restores it.
#  4. A second start shows the WoWBoxer that runs in the tray; a hanging one is said in plain words.
#  5. A start-up crash shows a message, writes the log and leaves no process behind.
# Safety: stops if a real WoW client or the normal WoWBoxer is running. Restores the Dev settings and the hover setting.
param([string]$Exe = (Join-Path $env:LOCALAPPDATA 'WoWBoxer.Dev\current\WoWBoxer.exe'))
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Exe)) { throw "WoWBoxer Dev not found ($Exe). Install it: tools\dev-build.ps1 -Install" }
$S = Join-Path $env:TEMP 'wowboxer-help077'
$fakeExe = "$S\World of Warcraft\_classic_era_\WowClassic.exe"
New-Item -ItemType Directory -Force (Split-Path $fakeExe) | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/out:$fakeExe" "$PSScriptRoot\fakewow\FakeWow.cs"
if ($LASTEXITCODE -ne 0) { throw 'Could not build the fake WoW client.' }
Add-Type @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public static class MK {
  public struct RECT { public int L, T, R, B; }
  delegate bool EP(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EP f, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EP f, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int c);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int t, uint f);
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr p);
  [DllImport("ntdll.dll")] public static extern int NtResumeProcess(IntPtr p);
  [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint p, ref int v, uint f);
  [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint p, IntPtr v, uint f);
  public static int[] Hover() { int a = 0, t = 0, z = 0; SystemParametersInfo(0x1000, 0, ref a, 0); SystemParametersInfo(0x2002, 0, ref t, 0); SystemParametersInfo(0x100C, 0, ref z, 0); return new[] { a, t, z }; }
  public static void SetHover(int[] v) { SystemParametersInfo(0x1001, 0, (IntPtr)v[0], 3); SystemParametersInfo(0x2003, 0, (IntPtr)v[1], 3); SystemParametersInfo(0x100D, 0, (IntPtr)v[2], 3); }
  public static string Rect(IntPtr h) { RECT r; if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r); return r.L + "," + r.T + " " + (r.R - r.L) + "x" + (r.B - r.T); }
  public static bool Top(IntPtr h) { return (GetWindowLong(h, -20) & 8) != 0; }
  public static void Move(IntPtr h, int x, int y, int w, int t) { SetWindowPos(h, IntPtr.Zero, x, y, w, t, 0x14); }
  static string Title(IntPtr h) { var s = new StringBuilder(2000); GetWindowText(h, s, 2000); return s.ToString(); }
  // "title: text of its labels" for every visible window of a process
  public static List<string> Windows(int pid) {
    var list = new List<string>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p);
      if (p == pid && IsWindowVisible(h) && Title(h).Length > 0) { var t = Title(h) + ": "; EnumChildWindows(h, (c, m) => { t += Title(c) + " "; return true; }, IntPtr.Zero); list.Add(t); }
      return true; }, IntPtr.Zero);
    return list;
  }
  public static void CloseAll(int pid) { EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); return true; }, IntPtr.Zero); }
}
'@
$results = New-Object System.Collections.Generic.List[string]; $script:fails = 0
function Check($what, [bool]$ok, $detail = '') { $results.Add($(if ($ok) { "PASS  $what" } else { $script:fails++; "FAIL  $what" }) + $(if ($detail) { "  [$detail]" } else { '' })) }
if (Get-Process Wow, WowClassic, WowT, WowB -ErrorAction SilentlyContinue | Where-Object { $_.Path -notlike "$S*" }) { throw 'A real WoW client is running. Close it first – the test must not touch it.' }
if (Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -notlike "$env:LOCALAPPDATA\WoWBoxer.Dev\*" -and $_.Path -ne $Exe }) { throw 'The normal WoWBoxer is open. It would place the fake windows too – quit it (tray › Quit) first.' }

$devRoaming = Join-Path $env:APPDATA 'WoWBoxer\Dev'
$log = Join-Path $env:LOCALAPPDATA 'WoWBoxer\Dev\logs\app.log'
$backup = "$S\dev-backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
$hoverBefore = [MK]::Hover()
$fakes = @()
function DevApp { @(Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$env:LOCALAPPDATA\WoWBoxer.Dev\*" -or $_.Path -eq $Exe }) }
function StopDev { DevApp | ForEach-Object { Stop-Process $_ -Force -ErrorAction SilentlyContinue }; Start-Sleep -Milliseconds 800 }
function State($w) { "$([MK]::Rect($w))$(if ([MK]::Top($w)) { ' top' })$(if ([MK]::IsZoomed($w)) { ' max' })" }
function Settings($extra) {
    $version = ((Get-Item $Exe).VersionInfo.ProductVersion -split '\+')[0]
    $o = @{ firstRunDone = $true; lastSeenVersion = $version; checkForUpdates = $false; startPlacingOnOpen = $true; renameWindows = $false
        autoFitActionBar = $false; gameExe = $fakeExe; turnHoverOffOnExit = $false; swapHotkeys = $true; showSlotOnNewWindows = $false
        squadStarted = $true; supporterAckAt = (Get-Date).ToUniversalTime().ToString('o') }
    foreach ($k in $extra.Keys) { $o[$k] = $extra[$k] }
    New-Item -ItemType Directory -Force "$devRoaming\profiles" | Out-Null
    $o | ConvertTo-Json -Depth 5 | Set-Content -Encoding utf8 "$devRoaming\settings.json"
}
$wbx = Join-Path $PSScriptRoot '..\src\WoWBoxer.Layouts.Cli\bin\Release\net10.0-windows\wbx.exe'
try {
    StopDev
    if (Test-Path $devRoaming) { Copy-Item $devRoaming $backup -Recurse; Remove-Item $devRoaming -Recurse -Force }
    Settings @{ lastProfile = 'HC overlay' }
    $o = (& $wbx layout --preset overlay --clients 3 --json | Out-String) | ConvertFrom-Json
    $o.name = 'HC overlay'
    $o | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8 "$devRoaming\profiles\HC overlay.json"
    for ($i = 1; $i -le 3; $i++) { $fakes += Start-Process $fakeExe -ArgumentList (200 + 60 * $i), (150 + 40 * $i), 700, 500, "`"Fake $i`"" -PassThru; Start-Sleep -Milliseconds 700 }
    $h = @($fakes | ForEach-Object { $_.Refresh(); $_.MainWindowHandle })
    Start-Process $Exe -ArgumentList '--tray', '--resume'
    Start-Sleep 38   # past the first 30 s
    $home1 = State $h[0]; $home2 = State $h[1]; $home3 = State $h[2]
    Check 'the followers are in their slots, on top' ($home2 -match 'top$' -and $home3 -match 'top$' -and $home1 -notmatch 'top') "$home1 | $home2 | $home3"

    # 1
    [void][MK]::ShowWindowAsync($h[2], 3); Start-Sleep 5
    Check '1 maximised by the user: left maximised, on top' ((State $h[2]) -match 'top max$') (State $h[2])
    Start-Process $Exe -ArgumentList '--swap', '2' -Wait; Start-Sleep 4
    Check '3 a swap of the others leaves it maximised' ((State $h[2]) -match 'max$' -and (State $h[1]) -eq $home1) "$(State $h[1]) | $(State $h[2])"
    Start-Process $Exe -ArgumentList '--swap', 'home' -Wait; Start-Sleep 4
    [void][MK]::ShowWindowAsync($h[2], 9); Start-Sleep 4
    Check '1 restored: back in its slot, on top' ((State $h[2]) -eq $home3) (State $h[2])
    [void][MK]::ShowWindowAsync($h[2], 3); Start-Sleep 3
    Start-Process $Exe -ArgumentList '--swap', '3' -Wait; Start-Sleep 4
    Check '3 a swap that moves it restores it into the main slot' ((State $h[2]) -eq $home1) (State $h[2])
    Start-Process $Exe -ArgumentList '--swap', 'home' -Wait; Start-Sleep 7
    Check 'home again' ("$(State $h[0]) | $(State $h[1]) | $(State $h[2])" -eq "$home1 | $home2 | $home3") "$(State $h[0]) | $(State $h[1]) | $(State $h[2])"
    # 2
    [MK]::Move($h[1], 0, 0, 1900, 1000); Start-Sleep 3
    Check '2 resized by the game (not maximised): taken off on top' (-not [MK]::Top($h[1])) (State $h[1])

    # 4
    $app = (DevApp)[0]
    Check '4 WoWBoxer runs hidden in the tray' ([MK]::Windows($app.Id).Count -eq 0) ([MK]::Windows($app.Id) -join ' / ')
    $second = Start-Process $Exe -PassThru; $null = $second.Handle
    $gone = $second.WaitForExit(9000); Start-Sleep 1
    Check '4 a second start shows its window and ends' ($gone -and @([MK]::Windows($app.Id) -match '^WoWBoxer Dev').Count -gt 0) ([MK]::Windows($app.Id) -join ' / ')
    [void][MK]::NtSuspendProcess($app.Handle)
    $second = Start-Process $Exe -PassThru; $null = $second.Handle
    for ($i = 0; $i -lt 30 -and -not $second.HasExited; $i++) { Start-Sleep 1; $w = [MK]::Windows($second.Id) -join ' / '; if ($w) { break } }   # it waits 10 s for an answer
    Check '4 a hanging copy is said in plain words' ($w -match 'does not answer') $w
    [void][MK]::NtResumeProcess($app.Handle)
    [MK]::CloseAll($second.Id); Check '4 ... and the second start ends' ($second.WaitForExit(5000))
    StopDev

    # 5: a settings file that breaks the start
    Settings @{ accounts = $null; swapKeys = $null; layoutKeys = $null }
    $before = if (Test-Path $log) { (Get-Item $log).Length } else { 0 }
    $crash = Start-Process $Exe -PassThru; $null = $crash.Handle
    Start-Sleep 8
    $w = [MK]::Windows($crash.Id) -join ' / '
    Check '5 a start-up crash shows a plain message' ($w -match 'could not start') $w
    [MK]::CloseAll($crash.Id); $gone = $crash.WaitForExit(5000)
    Check '5 ... leaves no process behind' ($gone -and (DevApp).Count -eq 0) "exit code $(if ($gone) { $crash.ExitCode })"
    $tail = if ((Get-Item $log).Length -gt $before) { Get-Content $log -Tail 40 | Out-String } else { '' }
    Check '5 ... and writes the log, without the user name' ($tail -match 'could not start' -and $tail -notmatch [regex]::Escape($env:USERPROFILE))
} finally {
    StopDev
    [MK]::SetHover($hoverBefore)
    $fakes | ForEach-Object { if (-not $_.HasExited) { Stop-Process $_ -Force -ErrorAction SilentlyContinue } }
    Remove-Item $devRoaming -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path $backup) { Copy-Item $backup $devRoaming -Recurse; Remove-Item $backup -Recurse -Force }
}
$results | ForEach-Object { Write-Host $_ }
Write-Host ("{0} checks failed" -f $script:fails)
exit $script:fails
