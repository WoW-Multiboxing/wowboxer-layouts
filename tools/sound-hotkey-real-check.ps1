<#
  RUN IT, NEVER DOT-SOURCE IT:
    powershell -ExecutionPolicy Bypass -File tools\sound-hotkey-real-check.ps1 -Exe <dev publish>\WoWBoxer.exe [-Normal <normal-flavour build>\WoWBoxer.exe]
  v0.7.3-beta.3 on REAL WoW clients (3 open ones of one install) with WoWBoxer Dev (this branch's dev publish):
  S) Follower volume: the Followers slider (Setup) at 35 % / a fast 0→100 sweep (throttled) / swaps / Reset / the
     Settings slider shows the same value / turning the feature off puts every client's own level and mute back.
     Read from Windows' volume mixer (tools: mixdump, Core Audio read-only).
  L) The Dev layout next to the normal app's: every window's place under each, plus a screenshot of monitor 1 each.
  H) Swap hotkeys between installs: Dev with the normal app's keys finds them held by the running normal app (an older
     version: "Probably used by WoWBoxer …"); the normal app quits → Dev registers them by itself; a new normal-flavour
     build (-Normal) then finds them "Used by WoWBoxer Dev (running)", Take over gets them, Dev shows they were given
     away; that build is killed → Dev gets them back by itself.
  Waits until nobody has touched the PC for -IdleMinutes. The normal WoWBoxer is paused (--pause) for the test and
  started again at the end the way it ran. Saves every WoW window's place, style and "on top", the Dev and normal
  settings, and puts them back (also on failure). Only windows, the volume mixer and WoWBoxer's own windows change;
  nothing is sent to the game (UI Automation talks to WoWBoxer's windows only).
#>
param(
    [Parameter(Mandatory)] [string]$Exe,
    [string]$Normal = '',
    [Parameter(Mandatory)] [string]$MixDump,
    # the new Dev build's Setup: installed at the end when the user had the installed Dev build open (it is closed for the test)
    [string]$DevSetup = '',
    [string]$Out = (Join-Path $env:TEMP 'wowboxer-sound-hotkey-check'),
    [double]$IdleMinutes = 3,
    [double]$MaxWaitMinutes = 480
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public static class SR {
  public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] struct LII { public uint cb; public uint t; }
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LII l);
  public static double IdleSeconds() { var l = new LII(); l.cb = 8; GetLastInputInfo(ref l); return unchecked((uint)Environment.TickCount - l.t) / 1000.0; }
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint p, ref int v, uint f);
  public delegate bool P(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  public static int[] Win(IntPtr h) { RECT r; GetWindowRect(h, out r); return new[] { r.L, r.T, r.R - r.L, r.B - r.T }; }
  public static int[] Vis(IntPtr h) { RECT r; if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r); return new[] { r.L, r.T, r.R - r.L, r.B - r.T }; }
  public static List<IntPtr> Windows(uint pid) { var l = new List<IntPtr>(); EnumWindows((h, x) => { uint p; GetWindowThreadProcessId(h, out p); var sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (p == pid && IsWindowVisible(h) && sb.Length > 0) l.Add(h); return true; }, IntPtr.Zero); return l; }
  public static string Title(IntPtr h) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); return sb.ToString(); }
  public static int Hover() { int v = 0; SystemParametersInfo(0x1000, 0, ref v, 0); return v; }
}
'@
$A = [System.Windows.Automation.AutomationElement]; $Scope = [System.Windows.Automation.TreeScope]
New-Item -ItemType Directory -Force $Out | Out-Null
$results = New-Object System.Collections.Generic.List[string]; $script:fails = 0
function Note($t) { $results.Add($t); Write-Host $t }
function Check($what, [bool]$ok, $detail = '') { if ($ok) { Note "PASS  $what $detail" } else { Note "FAIL  $what $detail"; $script:fails++ } }

# ---------- wait until nobody uses the PC ----------
$deadline = (Get-Date).AddMinutes($MaxWaitMinutes)
while ([SR]::IdleSeconds() -lt $IdleMinutes * 60) {
    if ((Get-Date) -gt $deadline) { Write-Host "Not idle for $IdleMinutes min within $MaxWaitMinutes min - nothing was changed."; exit 99 }
    Start-Sleep 15
}
Note ("INFO  idle for {0:0} s - starting {1}" -f [SR]::IdleSeconds(), (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))
$hoverBefore = [SR]::Hover()

$wow = @(Get-Process | Where-Object { $_.ProcessName -like 'Wow*' -and $_.ProcessName -notlike 'WowVoice*' -and $_.ProcessName -notlike 'WoWBoxer*' -and $_.MainWindowHandle -ne 0 } | Sort-Object StartTime)
if ($wow.Count -ne 3) { throw "Needs exactly 3 open WoW clients (found $($wow.Count))." }
$h = @($wow | ForEach-Object { $_.MainWindowHandle })
$pidOf = @{}; foreach ($w in $wow) { $pidOf[[long]$w.MainWindowHandle] = [uint32]$w.Id }
$saved = @($h | ForEach-Object { @{ H = $_; Rect = [SR]::Win($_); Style = [SR]::GetWindowLong($_, -16); Ex = [SR]::GetWindowLong($_, -20) } })
function Places { foreach ($w in $h) { $v = [SR]::Vis($w); [pscustomobject]@{ H = $w; Pid = $pidOf[[long]$w]; Area = [long]$v[2] * $v[3]; S = "$($v[0]),$($v[1]) $($v[2])x$($v[3])" } } }
function Shot($name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size); $g.Dispose()
    $small = New-Object System.Drawing.Bitmap $bmp, ([int]($b.Width / 2)), ([int]($b.Height / 2)); $bmp.Dispose()
    $small.Save((Join-Path $Out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png); $small.Dispose()
}
# the mixer: pid -> @{ V; M }
function Mixer { $m = @{}; foreach ($part in ((& $MixDump) -split ';')) { $f = $part.Trim() -split ' '; if ($f.Count -eq 3) { $m[[uint32]$f[0]] = @{ V = [double]($f[1] -replace ',', '.'); M = $f[2] -eq 'M' } } }; $m }
function MixText { (& $MixDump) }
$mixBefore = Mixer
Note "INFO  mixer before: $(MixText)"
$normalPlaces = @(Places)
Note "INFO  places before (the user's WoWBoxer): $(($normalPlaces | ForEach-Object { $_.S }) -join ' | ')"
Shot 'L1-before'

# ---------- the normal WoWBoxer: paused for the test (it keeps its swap hotkeys while paused) ----------
$devFolder = "$env:LOCALAPPDATA\WoWBoxer.Dev"
$normalProc = Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path -notlike "$devFolder\*" -and $_.Path -ne (Resolve-Path $Exe).Path } | Select-Object -First 1
$normalExe = $null; $resumeNormal = $false
$normalLog = "$env:LOCALAPPDATA\WoWBoxer\Layouts\logs\app.log"
$startedNormal = $false
if ($normalProc) {
    $normalExe = $normalProc.Path
    $last = Get-Content $normalLog -Tail 400 -ErrorAction SilentlyContinue | Where-Object { $_ -match ' (Started|Stopped): ' } | Select-Object -Last 1
    $resumeNormal = $last -notmatch ' Stopped: '
    if ($resumeNormal) { Start-Process $normalExe -ArgumentList '--pause'; Start-Sleep 3 }
    Note "INFO  normal WoWBoxer open ($($normalProc.MainWindowTitle), $((Get-Item $normalExe).VersionInfo.ProductVersion)); $(if ($resumeNormal) { 'paused for the test' } else { 'already stopped' })"
}
# the installed Dev build shares the Dev settings and the single-instance lock with the test's Dev: closed for the test
$installedDev = Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$devFolder\*" } | Select-Object -First 1
$resumeDev = $false
if ($installedDev) {
    $last = Get-Content "$env:LOCALAPPDATA\WoWBoxer\Dev\logs\app.log" -Tail 400 -ErrorAction SilentlyContinue | Where-Object { $_ -match ' (Started|Stopped): ' } | Select-Object -Last 1
    $resumeDev = $last -notmatch ' Stopped: '
    Note "INFO  installed WoWBoxer Dev open ($((Get-Item $installedDev.Path).VersionInfo.ProductVersion), $(if ($resumeDev) { 'placing' } else { 'stopped' })) - closed for the test"
}
Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$devFolder\*" -or $_.Path -eq (Resolve-Path $Exe).Path } | Stop-Process -Force
Start-Sleep 1
# the normal app (an older version) holds the default swap hotkeys during the test: started stopped, in the tray
if (-not $normalProc) {
    $normalExe = Join-Path $env:LOCALAPPDATA 'WoWBoxer.Layouts\current\WoWBoxer.exe'
    if (Test-Path $normalExe) {
        # its sound following off while it only holds the hotkeys (two WoWBoxers would both write the mixer); put back at the end
        $script:earlyNormalBackup = Join-Path $Out "normal-settings-early-$(Get-Date -Format 'yyyyMMdd-HHmmss').json"
        $ns0 = Join-Path $env:APPDATA 'WoWBoxer\Layouts\settings.json'
        Copy-Item $ns0 $script:earlyNormalBackup
        $j = Get-Content $ns0 -Raw | ConvertFrom-Json; $j.soundFollows = $false; $j | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8 $ns0
        $normalProc = Start-Process $normalExe -ArgumentList '--pause', '--tray' -PassThru; $startedNormal = $true; Start-Sleep 6
        Note "INFO  started the normal WoWBoxer ($((Get-Item $normalExe).VersionInfo.ProductVersion)) stopped, in the tray, to hold the hotkeys"
    } else { $normalExe = $null }
}

$dev = Join-Path $env:APPDATA 'WoWBoxer\Dev'
$devLog = "$env:LOCALAPPDATA\WoWBoxer\Dev\logs\app.log"
$normalSettings = Join-Path $env:APPDATA 'WoWBoxer\Layouts\settings.json'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$backup = Join-Path $Out "devsettings-$stamp"
Copy-Item $dev $backup -Recurse
$normalBackup = Join-Path $Out "normal-settings-$stamp.json"
if ($script:earlyNormalBackup) { Copy-Item $script:earlyNormalBackup $normalBackup } else { Copy-Item $normalSettings $normalBackup }
$proc = $null; $proc2 = $null
function LogFrom($file, $start) { if (Test-Path $file) { @(Get-Content $file -Encoding UTF8 | Select-Object -Skip $start) } else { @() } }
function LineCount($file) { if (Test-Path $file) { @(Get-Content $file -Encoding UTF8).Count } else { 0 } }
function WaitLog($file, $start, $pattern, $seconds) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    while ($t.Elapsed.TotalSeconds -lt $seconds) { $hit = LogFrom $file $start | Where-Object { $_ -match $pattern } | Select-Object -First 1; if ($hit) { return @{ Line = $hit; Ms = $t.ElapsedMilliseconds } }; Start-Sleep -Milliseconds 100 }
    $null
}
function MainOf($p, $titleLike) {
    for ($i = 0; $i -lt 120; $i++) { Start-Sleep -Milliseconds 250; $w = [SR]::Windows([uint32]$p.Id) | Where-Object { [SR]::Title($_) -like $titleLike } | Select-Object -First 1; if ($w) { return $A::FromHandle($w) } }
    throw "window $titleLike did not open"
}
function FindId($root, $id) { $root.FindFirst($Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($A::AutomationIdProperty, $id))) }
function Pat($e, $p) { $o = $null; if ($e -and $e.TryGetCurrentPattern($p, [ref]$o)) { $o } else { throw "no pattern on $($e.Current.AutomationId)" } }
function Tab($root, $name) {
    $cond = New-Object System.Windows.Automation.AndCondition (New-Object System.Windows.Automation.PropertyCondition ($A::NameProperty, $name)), (New-Object System.Windows.Automation.PropertyCondition ($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton))
    (Pat ($root.FindFirst($Scope::Descendants, $cond)) ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select(); Start-Sleep -Milliseconds 800
}
function SetSlider($root, $id, $v) { (Pat (FindId $root $id) ([System.Windows.Automation.RangeValuePattern]::Pattern)).SetValue($v) }
function SliderValue($root, $id) { (Pat (FindId $root $id) ([System.Windows.Automation.RangeValuePattern]::Pattern)).Current.Value }

try {
    # ---------- Dev settings for the test: the normal app's swap keys, sound on at 0 %, the real originals ----------
    $s = Get-Content "$dev\settings.json" -Raw | ConvertFrom-Json
    $cas = [ordered]@{ 'next' = 'Ctrl+Alt+Shift+Right'; 'previous' = 'Ctrl+Alt+Shift+Left'; 'home' = 'Ctrl+Alt+Shift+Backspace' }
    1..10 | ForEach-Object { $cas["client:$_"] = "Ctrl+Alt+Shift+$($_ % 10)" }
    $s.swapKeys = [pscustomobject]$cas
    $s.swapHotkeys = $true; $s.soundFollows = $true; $s.soundFollowerPercent = 0; $s.startPlacingOnOpen = $true
    $s.checkForUpdates = $false; $s.turnHoverOffOnExit = $false; $s.lastTab = 'Setup'
    $s.lastSeenVersion = ((Get-Item $Exe).VersionInfo.ProductVersion -split '\+')[0]
    # no saved levels: Dev takes each client's own level from the mixer as it finds it (two followers may be muted by
    # the user's WoWBoxer - the case of the 2026-11-30 bug: muted must not become the clients' own level)
    $orig = $null
    $s.soundOriginals = [pscustomobject]@{}
    $s | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8 "$dev\settings.json"

    # ---------- H1: Dev starts while the normal app (an older version) holds the keys ----------
    $devStart = LineCount $devLog
    $proc = Start-Process $Exe -ArgumentList '--resume' -PassThru
    $main = MainOf $proc 'WoWBoxer Dev*'
    Start-Sleep 8   # the windows go to their slots, sound follows
    $h1 = WaitLog $devLog $devStart 'Swap hotkeys: 13 not available' 5
    if ($normalProc) { Check 'H1 Dev names the older running WoWBoxer as the likely owner' ($h1 -and $h1.Line -match 'Probably used by WoWBoxer') $(if ($h1) { "[$($h1.Line.Substring(20))]" } else { '' }) }

    # ---------- L: the Dev layout next to the normal app's ----------
    $devPlaces = @(Places)
    Note "INFO  Dev's places:           $(($devPlaces | ForEach-Object { $_.S }) -join ' | ')"
    Shot 'L2-dev-build'
    $nMain = ($normalPlaces | Sort-Object Area -Descending | Select-Object -First 1).S; $dMain = ($devPlaces | Sort-Object Area -Descending | Select-Object -First 1).S
    Note "INFO  L main window: normal app $nMain · Dev $dMain"

    # ---------- S: follower volume ----------
    function Loud { (Places | Sort-Object Area -Descending | Select-Object -First 1).Pid }
    function CheckLevels($what, $percent) {
        Start-Sleep -Milliseconds 900
        $m = Mixer; $loud = Loud; $ok = $true
        foreach ($p in $m.Keys) {
            $o = $mixBefore[$p]; $own = if ($orig) { 1.0 } else { $o.V }
            if ($p -eq $loud) { $ok = $ok -and -not $m[$p].M -and [math]::Abs($m[$p].V - $own) -lt 0.01 }
            elseif ($percent -eq 0) { $ok = $ok -and $m[$p].M }
            else { $ok = $ok -and -not $m[$p].M -and [math]::Abs($m[$p].V - $own * $percent / 100) -lt 0.01 }
        }
        Check $what ($ok -and $m.Count -eq 3) "[main $loud; $(MixText)]"
    }
    CheckLevels 'S1 sound on at 0 %: the main plays at its own level, followers muted' 0
    Check 'S1 the Followers slider is shown under the toggle (Setup)' ($null -ne (FindId $main 'SoundFollowerPercentSetup'))
    SetSlider $main 'SoundFollowerPercentSetup' 35
    CheckLevels 'S2 slider at 35 %: followers at 35 % of their own level, main unchanged' 35
    # a fast sweep 0 -> 100 (21 steps in ~0.6 s) while the mixer is sampled every 10 ms
    $watch = Join-Path $Out "sweep-$stamp.txt"; Remove-Item "$watch*" -ErrorAction SilentlyContinue
    $mw = Start-Process $MixDump -ArgumentList 'watch', '10', $watch -PassThru -WindowStyle Hidden
    Start-Sleep -Milliseconds 400
    $sw = [Diagnostics.Stopwatch]::StartNew()
    foreach ($v in (0..20 | ForEach-Object { $_ * 5 })) { SetSlider $main 'SoundFollowerPercentSetup' $v; Start-Sleep -Milliseconds 30 }
    $sweepMs = $sw.ElapsedMilliseconds
    Start-Sleep -Milliseconds 700
    New-Item "$watch.stop" -ItemType File | Out-Null; $mw.WaitForExit(3000) | Out-Null
    $changes = @(Get-Content $watch).Count - 1
    Check 'S3 sweep applied live but throttled (mixer writes during a 21-step sweep)' ($changes -ge 3 -and $changes -le [math]::Ceiling($sweepMs / 100) + 3) "[$changes changes in $sweepMs ms]"
    CheckLevels 'S3 sweep ends at 100 %: followers at their own level' 100
    SetSlider $main 'SoundFollowerPercentSetup' 35
    CheckLevels 'S3 back to 35 %' 35
    for ($i = 1; $i -le 3; $i++) {
        Start-Process $Exe -ArgumentList '--swap', 'next' -Wait; Start-Sleep 3
        CheckLevels "S4 swap $i`: the new main plays, the others at 35 %" 35
    }
    Tab $main 'SETTINGS'
    Check 'S5 Settings shows the same slider value' ((SliderValue $main 'SoundFollowerPercent') -eq 35) "[$(SliderValue $main 'SoundFollowerPercent')]"
    Tab $main 'SETUP'
    (Pat (FindId $main 'SoundFollowerPercentSetupReset') ([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
    CheckLevels 'S6 Reset: followers muted again' 0
    Start-Sleep 1
    Check 'S6 Reset is remembered (settings 0 %)' ((Get-Content "$dev\settings.json" -Raw | ConvertFrom-Json).soundFollowerPercent -eq 0)
    SetSlider $main 'SoundFollowerPercentSetup' 35; Start-Sleep 1
    (Pat (FindId $main 'SoundToggle') ([System.Windows.Automation.TogglePattern]::Pattern)).Toggle(); Start-Sleep 1.5
    $m = Mixer; $back = $true
    foreach ($p in $m.Keys) { $back = $back -and -not $m[$p].M -and [math]::Abs($m[$p].V - 1.0) -lt 0.01 }
    Check 'S7 sound off: every client has its own level and mute back' $back "[$(MixText)]"
    Start-Sleep 1
    Check 'S7 the slider slid away with the toggle' ($null -eq (FindId $main 'SoundFollowerPercentSetup') -or (FindId $main 'SoundFollowerPercentSetup').Current.IsOffscreen)
    Check 'S7 the last value is remembered (35 %)' ((Get-Content "$dev\settings.json" -Raw | ConvertFrom-Json).soundFollowerPercent -eq 35)

    # ---------- H2..H5: swap hotkeys between installs ----------
    if ($normalProc) {
        $devStart = LineCount $devLog
        Stop-Process $normalProc -Force   # Windows frees its hotkeys; it sends no notice (an older version)
        $h2 = WaitLog $devLog $devStart 'Swap hotkeys: all available again' 8
        Check 'H2 the older WoWBoxer quits: Dev registers the hotkeys by itself' ($null -ne $h2) $(if ($h2) { "[$($h2.Ms) ms]" } else { '' })
    }
    if ($Normal -and (Test-Path $Normal)) {
        # its own settings for the test (put back at the end): no What's New dialog, sound following off
        $ns = Get-Content $normalSettings -Raw | ConvertFrom-Json
        $ns.lastSeenVersion = ((Get-Item $Normal).VersionInfo.ProductVersion -split '\+')[0]; $ns.soundFollows = $false; $ns.swapHotkeys = $true
        $ns | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8 $normalSettings
        $nStart = LineCount $normalLog; $devStart = LineCount $devLog
        $proc2 = Start-Process $Normal -ArgumentList '--pause' -PassThru
        $main2 = MainOf $proc2 'WoWBoxer [0-9]*'
        $h3 = WaitLog $normalLog $nStart 'Swap hotkeys: 13 not available' 10
        Check 'H3 a new normal build names WoWBoxer Dev as the owner' ($h3 -and $h3.Line -match 'Used by WoWBoxer Dev \(running\)') $(if ($h3) { "[$($h3.Line.Substring(20))]" } else { '' })
        Tab $main2 'SETTINGS'
        $take = FindId $main2 'SwapTakeOver'
        Check 'H4 Take over is offered' ($null -ne $take -and -not $take.Current.IsOffscreen)
        $status = (FindId $main2 'SwapStatus').Current.Name
        Note "INFO  normal build's status: $status"
        (Pat $take ([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
        $h4 = WaitLog $normalLog $nStart 'all available again' 5
        Check 'H4 Take over: the new build has every hotkey' ($null -ne $h4) $(if ($h4) { "[$($h4.Ms) ms]" } else { '' })
        $h4b = WaitLog $devLog $devStart 'Swap hotkeys given to WoWBoxer' 3
        Check 'H4 Dev says it gave them away' ($null -ne $h4b) $(if ($h4b) { "[$($h4b.Line.Substring(20))]" } else { '' })
        Tab $main 'SETTINGS'
        Note "INFO  Dev's status: $((FindId $main 'SwapStatus').Current.Name) · button: $((FindId $main 'SwapTakeOver').Current.Name)"
        Tab $main 'SETUP'
        $devStart = LineCount $devLog
        Stop-Process $proc2 -Force; $proc2 = $null
        $h5 = WaitLog $devLog $devStart 'is gone – they work here again' 8
        Check 'H5 the taker is killed: Dev takes them back by itself' ($null -ne $h5) $(if ($h5) { "[$($h5.Ms) ms]" } else { '' })
    }
}
finally {
    # Dev: sound is off already (or turn it off now so the mixer is put back), then close it
    if ($proc -and -not $proc.HasExited) {
        try { $t = Pat (FindId $main 'SoundToggle') ([System.Windows.Automation.TogglePattern]::Pattern); if ($t.Current.ToggleState -eq 'On') { $t.Toggle(); Start-Sleep 1.5 } } catch { }
        Stop-Process $proc -Force
    }
    if ($proc2 -and -not $proc2.HasExited) { Stop-Process $proc2 -Force }
    Start-Sleep 1
    Remove-Item $dev -Recurse -Force; Copy-Item $backup $dev -Recurse
    Copy-Item $normalBackup $normalSettings -Force
    Get-ChildItem "$env:LOCALAPPDATA\WoWBoxer\hotkeys" -Filter *.json -ErrorAction SilentlyContinue | Remove-Item -ErrorAction SilentlyContinue
    foreach ($w in $saved) {
        [SR]::SetWindowLong($w.H, -16, $w.Style) | Out-Null; [SR]::SetWindowLong($w.H, -20, $w.Ex) | Out-Null
        $top = if ($w.Ex -band 8) { [IntPtr](-1) } else { [IntPtr](-2) }
        [SR]::SetWindowPos($w.H, $top, $w.Rect[0], $w.Rect[1], $w.Rect[2], $w.Rect[3], 0x0010 -bor 0x0020 -bor 0x4000) | Out-Null   # NOACTIVATE | FRAMECHANGED | ASYNC
    }
    Start-Sleep 1
    $restored = @($saved | Where-Object { ([SR]::Win($_.H) -join ',') -eq ($_.Rect -join ',') }).Count
    Note "INFO  windows put back: $restored of $($saved.Count)"
    if ($installedDev) {
        if ($DevSetup -and (Test-Path $DevSetup)) {
            $p = Start-Process $DevSetup -ArgumentList '--silent' -PassThru -Wait
            Note "INFO  installed the new WoWBoxer Dev (Setup exit $($p.ExitCode)): $((Get-Item "$devFolder\current\WoWBoxer.exe").VersionInfo.ProductVersion)"
        }
        $argsDev = @('--tray'); if ($resumeDev) { $argsDev += '--resume' }
        Start-Process "$devFolder\current\WoWBoxer.exe" -ArgumentList $argsDev; Start-Sleep 6
        Note "INFO  WoWBoxer Dev started again ($($argsDev -join ' ')); mixer now: $(MixText)"
    }
    if ($startedNormal) {
        Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $normalExe } | Stop-Process -Force
        $normalExe = $null
    }
    if ($normalExe) {
        $args2 = @('--tray'); if ($resumeNormal) { $args2 += '--resume' }
        if (-not (Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $normalExe })) { Start-Process $normalExe -ArgumentList $args2 } else { Start-Process $normalExe -ArgumentList ($(if ($resumeNormal) { '--resume' } else { '--pause' })) }
        Start-Sleep 6
        Note "INFO  normal WoWBoxer started again ($($args2 -join ' ')); mixer now: $(MixText)"
    }
    Note "INFO  hover to activate: before $hoverBefore, now $([SR]::Hover())"
    Note "RESULT $($script:fails) failure(s)"
    $results | Set-Content -Encoding utf8 (Join-Path $Out "result-$stamp.txt")
}
