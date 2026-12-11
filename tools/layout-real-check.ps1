# RUN IT, NEVER DOT-SOURCE IT:  powershell -ExecutionPolicy Bypass -File tools\layout-real-check.ps1 [-Exe <WoWBoxer Dev exe>]
# Layout hotkeys, end to end, with the WoWBoxer Dev build (its own settings – the normal app's are never touched), three
# FAKE WoW clients (tools\fakewow) and the REAL keys (SendInput, pressed by this test script only – the app never does).
#
#  1. Layout hotkeys OFF (the default): Ctrl+Alt+Shift+F2 moves nothing (the key is not registered).
#  2. ON, Layout 1–3 = three saved layouts (Main + side, Overlays, Grid): each F-key gives exactly the places and
#     "on top" that starting that layout in the app gives; Up / Down go through the slots in order and wrap.
#  3. The active window (a fake client) stays active, and none of the main keys (F1–F3, Up, Down) reach it.
#  4. No conflict with the swap hotkeys: both on, Ctrl+Alt+Shift+Right still swaps after a layout switch, both sets are
#     listed in the Dev's hotkey file, and a layout switch starts the swap fresh.
#
# Safety: stops if a real WoW client or the normal WoWBoxer is running, or the PC was used in the last 2 minutes (it
# presses keys). Restores the Dev settings and the hover setting afterwards, also on failure.
param(
    [string]$Exe = (Join-Path $env:LOCALAPPDATA 'WoWBoxer.Dev\current\WoWBoxer.exe'),
    [string]$Wbx = (Join-Path $PSScriptRoot '..\src\WoWBoxer.Layouts.Cli\bin\Release\net10.0-windows\wbx.exe'),
    [int]$IdleSeconds = 120
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Exe)) { throw "WoWBoxer Dev not found ($Exe). Install it: tools\dev-build.ps1 -Install" }
if (-not (Test-Path $Wbx)) { throw "wbx not found ($Wbx). Build first: dotnet build -c Release" }

$S = Join-Path $env:TEMP 'wowboxer-layoutcheck'
$fakeExe = "$S\World of Warcraft\_classic_era_\WowClassic.exe"
New-Item -ItemType Directory -Force (Split-Path $fakeExe) | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/out:$fakeExe" "$PSScriptRoot\fakewow\FakeWow.cs"
if ($LASTEXITCODE -ne 0) { throw 'Could not build the fake WoW client.' }

Add-Type @'
using System; using System.Runtime.InteropServices;
public static class LK {
  public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
  public static bool Activate(IntPtr h) {
    uint me = GetCurrentThreadId(), fg = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
    bool att = fg != 0 && fg != me && AttachThreadInput(me, fg, true);
    try { BringWindowToTop(h); return SetForegroundWindow(h); } finally { if (att) AttachThreadInput(me, fg, false); }
  }
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LII l);
  [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint p, ref int v, uint f);
  [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint p, IntPtr v, uint f);
  [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int size);
  struct LII { public uint cb; public uint t; }
  [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public KEYBDINPUT k; [FieldOffset(0)] public MOUSEINPUT m; }
  [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public UNION u; }
  public static string Rect(IntPtr h) { RECT r; if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r); return r.L + "," + r.T + " " + (r.R - r.L) + "x" + (r.B - r.T); }
  public static bool Top(IntPtr h) { return (GetWindowLong(h, -20) & 8) != 0; }
  public static uint IdleSeconds() { var l = new LII(); l.cb = (uint)Marshal.SizeOf(l); GetLastInputInfo(ref l); return ((uint)Environment.TickCount - l.t) / 1000; }
  public static int[] Hover() { int a = 0, t = 0, z = 0; SystemParametersInfo(0x1000, 0, ref a, 0); SystemParametersInfo(0x2002, 0, ref t, 0); SystemParametersInfo(0x100C, 0, ref z, 0); return new[] { a, t, z }; }
  public static void SetHover(int[] v) { SystemParametersInfo(0x1001, 0, (IntPtr)v[0], 3); SystemParametersInfo(0x2003, 0, (IntPtr)v[1], 3); SystemParametersInfo(0x100D, 0, (IntPtr)v[2], 3); }
  // the test presses a key combination like a user would (the app under test never does this)
  public static void Press(ushort[] mods, ushort key) {
    var list = new System.Collections.Generic.List<INPUT>();
    foreach (var m in mods) list.Add(K(m, 0));
    list.Add(K(key, 0)); list.Add(K(key, 2));
    for (int i = mods.Length - 1; i >= 0; i--) list.Add(K(mods[i], 2));
    SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
  }
  static INPUT K(ushort vk, uint flags) { var i = new INPUT(); i.type = 1; i.u.k.vk = vk; i.u.k.flags = flags | ((vk >= 0x21 && vk <= 0x2E) ? 1u : 0u); return i; }
}
'@

$results = New-Object System.Collections.Generic.List[string]; $script:fails = 0
function Check($what, [bool]$ok, $detail = '') { $results.Add($(if ($ok) { "PASS  $what" } else { $script:fails++; "FAIL  $what" }) + $(if ($detail) { "  [$detail]" } else { '' })) }

# ---- safety ----
$realWow = @(Get-Process Wow, WowClassic, WowT, WowB -ErrorAction SilentlyContinue | Where-Object { $_.Path -notlike "$S*" })
if ($realWow.Count -gt 0) { throw "A real WoW client is running ($($realWow[0].Path)). Close it first – the test must not touch it." }
$normal = @(Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -notlike "$env:LOCALAPPDATA\WoWBoxer.Dev\*" -and $_.Path -ne $Exe })
if ($normal.Count -gt 0) { throw 'The normal WoWBoxer is open. It would place the fake windows too – quit it (tray › Quit) first.' }
if ([LK]::IdleSeconds() -lt $IdleSeconds) { throw "The PC was used $([LK]::IdleSeconds()) s ago; this test presses keys – run it when nobody uses the PC for $IdleSeconds s." }

$devRoaming = Join-Path $env:APPDATA 'WoWBoxer\Dev'
$backup = "$S\dev-backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
$hoverBefore = [LK]::Hover()
$fakes = @()
$names = @('LH side', 'LH overlay', 'LH grid')
function DevApp { @(Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$env:LOCALAPPDATA\WoWBoxer.Dev\*" -or $_.Path -eq $Exe }) }
function StopDev { DevApp | ForEach-Object { Stop-Process $_ -Force }; Start-Sleep -Milliseconds 800 }
function Send($a) { Start-Process $Exe -ArgumentList $a -Wait; Start-Sleep -Milliseconds 900 }
function Places { @($h | ForEach-Object { "$([LK]::Rect($_))$(if ([LK]::Top($_)) { ' top' })" }) -join ' | ' }
function WriteSettings([bool]$layoutKeys) {
    $version = ((Get-Item $Exe).VersionInfo.ProductVersion -split '\+')[0]
    @{
        firstRunDone = $true; lastSeenVersion = $version; lastProfile = $names[0]; checkForUpdates = $false
        startPlacingOnOpen = $true; renameWindows = $false; autoFitActionBar = $false; gameExe = $fakeExe
        turnHoverOffOnExit = $false; restoreHoverOnExit = $false; swapHotkeys = $true; layoutHotkeys = $layoutKeys
        layoutSlots = @{ '1' = "saved:$($names[0])"; '2' = "saved:$($names[1])"; '3' = "saved:$($names[2])" }
        squadStarted = $true; supporterAckAt = (Get-Date).ToUniversalTime().ToString('o'); supporterAckAtOpen = 0
    } | ConvertTo-Json -Depth 5 | Set-Content -Encoding utf8 "$devRoaming\settings.json"
}
function StartDev { Start-Process $Exe -ArgumentList '--tray', '--resume' | Out-Null; Start-Sleep 7 }
function Log($i) { if (Test-Path "$S\keys-$i.log") { @(Get-Content "$S\keys-$i.log") } else { @() } }

$mods = [uint16[]](0x11, 0x12, 0x10)   # Ctrl, Alt, Shift
try {
    StopDev
    if (Test-Path $devRoaming) { Copy-Item $devRoaming $backup -Recurse }
    Remove-Item $devRoaming -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force "$devRoaming\profiles" | Out-Null
    foreach ($p in @(@{ Name = $names[0]; Preset = 'side' }, @{ Name = $names[1]; Preset = 'overlay' }, @{ Name = $names[2]; Preset = 'grid' })) {
        $o = (& $Wbx layout --preset $p.Preset --clients 3 --json | Out-String) | ConvertFrom-Json
        $o.name = $p.Name
        $o | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8 "$devRoaming\profiles\$($p.Name).json"
    }
    for ($i = 1; $i -le 3; $i++) {
        Remove-Item "$S\keys-$i.log" -ErrorAction SilentlyContinue
        $fakes += Start-Process $fakeExe -ArgumentList (200 + 60 * $i), (150 + 40 * $i), 700, 500, "`"Fake $i`"", "`"$S\keys-$i.log`"" -PassThru
        Start-Sleep -Milliseconds 700
    }
    $h = @($fakes | ForEach-Object { $_.Refresh(); $_.MainWindowHandle })
    [LK]::SetHover(@(0, $hoverBefore[1], $hoverBefore[2]))   # hover off: the mouse must not pick the active window

    # ---- the places each layout gives when it is started in the app (the reference) ----
    WriteSettings $false
    StartDev
    $ref = @{}
    foreach ($n in $names) { Send @('--start', "`"$n`""); Start-Sleep 2; $ref[$n] = Places }
    Check 'three layouts give three different placements' (($ref.Values | Select-Object -Unique).Count -eq 3) ($ref.Values -join ' || ')

    # ---- 1. off: nothing happens ----
    Send @('--start', "`"$($names[0])`""); Start-Sleep 2
    [void][LK]::Activate($h[1]); Start-Sleep -Milliseconds 400
    [LK]::Press($mods, 0x71); Start-Sleep 2   # F2
    Check 'OFF: Ctrl+Alt+Shift+F2 moves nothing' ((Places) -eq $ref[$names[0]]) (Places)
    $hk = Get-ChildItem "$env:LOCALAPPDATA\WoWBoxer\hotkeys\$((DevApp)[0].Id).json" -ErrorAction SilentlyContinue | Get-Content -Raw
    Check 'OFF: no layout hotkey registered' ($hk -notmatch 'F1|F2|Up|Down') "$hk"
    StopDev
    foreach ($i in 1..3) { Remove-Item "$S\keys-$i.log" -ErrorAction SilentlyContinue }

    # ---- 2. on ----
    WriteSettings $true
    StartDev
    Send @('--start', "`"$($names[0])`""); Start-Sleep 2
    $hk = Get-ChildItem "$env:LOCALAPPDATA\WoWBoxer\hotkeys\$((DevApp)[0].Id).json" -ErrorAction SilentlyContinue | Get-Content -Raw
    Check 'ON: layout and swap hotkeys both registered' (($hk -match 'F1') -and ($hk -match 'F10') -and ($hk -match 'Right') -and ($hk -match 'Backspace')) ($hk -replace '\s+', ' ')
    $before = [LK]::GetForegroundWindow()
    [void][LK]::Activate($h[1]); Start-Sleep -Milliseconds 400
    Check 'fake 2 is the active window for the key test' ([LK]::GetForegroundWindow() -eq $h[1])
    $fkeys = @{ 1 = 0x70; 2 = 0x71; 3 = 0x72 }
    foreach ($slot in 2, 3, 1, 2) {
        [LK]::Press($mods, [uint16]$fkeys[$slot]); Start-Sleep 2
        Check "ON: Ctrl+Alt+Shift+F$slot = starting '$($names[$slot - 1])' in the app" ((Places) -eq $ref[$names[$slot - 1]]) (Places)
    }
    # Up = next, Down = previous (from Layout 2)
    foreach ($step in @(@{ K = 0x26; Want = 3; W = 'Up (next) 2 -> 3' }, @{ K = 0x26; Want = 1; W = 'Up (next) wraps 3 -> 1' }, @{ K = 0x28; Want = 3; W = 'Down (previous) wraps 1 -> 3' }, @{ K = 0x28; Want = 2; W = 'Down (previous) 3 -> 2' })) {
        [LK]::Press($mods, [uint16]$step.K); Start-Sleep 2
        Check "ON: Ctrl+Alt+Shift+$($step.W)" ((Places) -eq $ref[$names[$step.Want - 1]]) (Places)
    }
    # ---- 4. swap after a layout switch, then a layout switch puts the swap away ----
    $placeBefore = Places
    [LK]::Press($mods, 0x27); Start-Sleep 2   # Right: next client into the main slot
    Check 'swap hotkey still works after layout switches (Ctrl+Alt+Shift+Right)' ((Places) -ne $placeBefore) (Places)
    [LK]::Press($mods, 0x71); Start-Sleep 2   # F2 again: the same layout, fresh (no swap)
    Check 'a layout switch starts the swap fresh (F2 after a swap = Overlays home)' ((Places) -eq $ref[$names[1]]) (Places)
    # ---- 3. focus and keys ----
    Check 'the active window stayed fake 2 the whole time' ([LK]::GetForegroundWindow() -eq $h[1])
    $log = Log 2
    $leaked = @($log | Where-Object { $_ -match ' (70|71|72|26|28|27)$' })
    Check 'the active fake got none of the main keys' ($leaked.Count -eq 0) "its log: $(@($log | Sort-Object -Unique) -join ', ')"
    if ($before -ne [IntPtr]::Zero) { [void][LK]::Activate($before) }
} finally {
    [LK]::SetHover($hoverBefore)
    StopDev
    $fakes | ForEach-Object { if (-not $_.HasExited) { Stop-Process $_ -Force -ErrorAction SilentlyContinue } }
    Remove-Item $devRoaming -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path $backup) { Copy-Item $backup $devRoaming -Recurse; Remove-Item $backup -Recurse -Force }
    $after = [LK]::Hover()
    $results.Add($(if (($after -join ',') -eq ($hoverBefore -join ',')) { "OK    hover setting back as it was ($($after -join ','))" } else { "WARN  hover setting differs: before $($hoverBefore -join ','), now $($after -join ',')" }))
}
$results | ForEach-Object { Write-Host $_ }
Write-Host ("{0} checks failed" -f $script:fails)
exit $script:fails
