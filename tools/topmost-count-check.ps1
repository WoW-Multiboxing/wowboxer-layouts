# RUN IT, NEVER DOT-SOURCE IT:  powershell -ExecutionPolicy Bypass -File tools\topmost-count-check.ps1
#   (or: tools\topmost-check.ps1 -CountCycle)
# Clients not in use (#help 2026-12-02): Overlays with 3 clients, then the client count 3 → 1 → 2 → 3, picked in the app's
# own "Clients" row (UI Automation). After each step, for every window: WS_EX_TOPMOST must match its slot (a client
# without a slot is never on top), a client without a slot must be behind the main window (z-order) – or minimised in the
# second pass ("Clients not in use: Minimize") – and Your squad must list it as "Not in use".
# Uses the WoWBoxer Dev build (its own settings; the normal app's are never touched) and three FAKE WoW clients
# (tools\fakewow in a scratch "World of Warcraft\_classic_era_" folder in %TEMP%). Nothing is sent to any window.
# Safety: stops if a real WoW client or the normal WoWBoxer is running. Restores the Dev settings afterwards.
param(
    [string]$Exe = (Join-Path $env:LOCALAPPDATA 'WoWBoxer.Dev\current\WoWBoxer.exe'),
    [string]$Wbx = (Join-Path $PSScriptRoot '..\src\WoWBoxer.Layouts.Cli\bin\Release\net10.0-windows\wbx.exe'),
    [int[]]$Counts = @(3, 1, 2, 3),
    [switch]$MinimizeOnly
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Exe)) { throw "WoWBoxer Dev not found ($Exe). Install it: tools\dev-build.ps1 -Install" }
if (-not (Test-Path $Wbx)) { throw "wbx not found ($Wbx). Build first: dotnet build -c Release" }

$S = Join-Path $env:TEMP 'wowboxer-countcheck'
$fakeExe = "$S\World of Warcraft\_classic_era_\WowClassic.exe"
New-Item -ItemType Directory -Force (Split-Path $fakeExe) | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/out:$fakeExe" "$PSScriptRoot\fakewow\FakeWow.cs"
if ($LASTEXITCODE -ne 0) { throw 'Could not build the fake WoW client.' }

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class CC {
  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
  [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
  public static bool Top(IntPtr h) { return (GetWindowLong(h, -20) & 8) != 0; }
  // position in the z-order, 0 = the topmost window on the desktop
  public static int Z(IntPtr h) { int i = 0; for (IntPtr w = GetTopWindow(IntPtr.Zero); w != IntPtr.Zero; w = GetWindow(w, 2), i++) if (w == h) return i; return -1; }
}
'@
$A = [System.Windows.Automation.AutomationElement]; $Scope = [System.Windows.Automation.TreeScope]
function Pattern($e, $p) { $o = $null; if ($e -and $e.TryGetCurrentPattern($p, [ref]$o)) { $o } else { $null } }
function DevWindow { @($A::RootElement.FindAll($Scope::Children, [System.Windows.Automation.Condition]::TrueCondition)) | Where-Object { $_.Current.Name -like 'WoWBoxer Dev*' } | Select-Object -First 1 }
function ById($id) { $w = DevWindow; if ($w) { $w.FindFirst($Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($A::AutomationIdProperty, $id))) } }
function AllById($id) { $w = DevWindow; if ($w) { @($w.FindAll($Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition ($A::AutomationIdProperty, $id)))) } else { @() } }
function PickCount($n) {
    $list = ById 'ClientCount'
    $item = $list.FindFirst($Scope::Children, (New-Object System.Windows.Automation.PropertyCondition ($A::NameProperty, "$n")))
    (Pattern $item ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()
    Start-Sleep -Seconds 4
}

$results = New-Object System.Collections.Generic.List[string]; $script:fails = 0
function Check($what, [bool]$ok) { if ($ok) { $results.Add("PASS  $what") } else { $results.Add("FAIL  $what"); $script:fails++ } }

$realWow = @(Get-Process Wow, WowClassic, WowT, WowB -ErrorAction SilentlyContinue | Where-Object { $_.Path -notlike "$S*" })
if ($realWow.Count -gt 0) { throw "A real WoW client is running ($($realWow[0].Path)). Close it first – the test must not touch it." }
$normal = @(Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -notlike "$env:LOCALAPPDATA\WoWBoxer.Dev\*" })
if ($normal.Count -gt 0) { throw 'The normal WoWBoxer is open. It would place the fake windows too – quit it (tray › Quit) first.' }

$devRoaming = Join-Path $env:APPDATA 'WoWBoxer\Dev'
$backup = "$S\dev-backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
$fakes = @()
function DevApp { @(Get-Process WoWBoxer -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$env:LOCALAPPDATA\WoWBoxer.Dev\*" -or $_.Path -eq $Exe }) }
function StopDev { DevApp | ForEach-Object { Stop-Process $_ -Force }; Start-Sleep -Milliseconds 800 }

function StartDev($minimize) {
    StopDev
    Remove-Item $devRoaming -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force "$devRoaming\profiles" | Out-Null
    $o = & $Wbx layout --preset overlay --clients 3 --json | Out-String | ConvertFrom-Json
    $o.name = 'Count test overlay'
    $o | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8 "$devRoaming\profiles\Count test overlay.json"
    $version = ((Get-Item $Exe).VersionInfo.ProductVersion -split '\+')[0]
    @{
        firstRunDone = $true; lastSeenVersion = $version; lastProfile = 'Count test overlay'; checkForUpdates = $false
        startPlacingOnOpen = $true; renameWindows = $false; autoFitActionBar = $false; gameExe = $fakeExe
        turnHoverOffOnExit = $false; restoreHoverOnExit = $false; showSlotOnNewWindows = $false; minimizeNotInUse = [bool]$minimize
    } | ConvertTo-Json | Set-Content -Encoding utf8 "$devRoaming\settings.json"
    Start-Process $Exe -ArgumentList '--resume' | Out-Null
    for ($i = 0; $i -lt 30 -and -not (DevWindow); $i++) { Start-Sleep -Milliseconds 500 }
    Start-Sleep -Seconds 6
}

try {
    StopDev
    if (Test-Path $devRoaming) { Copy-Item $devRoaming $backup -Recurse }
    for ($i = 1; $i -le 3; $i++) {   # oldest first = clients 1, 2, 3
        $fakes += Start-Process $fakeExe -ArgumentList (200 + 60 * $i), (150 + 40 * $i), 700, 500, "`"Fake $i`"" -PassThru
        Start-Sleep -Milliseconds 700
    }
    $h = @($fakes | ForEach-Object { $_.Refresh(); $_.MainWindowHandle })

    $passes = @(@{ Name = 'behind the main'; Minimize = $false }, @{ Name = 'minimise'; Minimize = $true })
    if ($MinimizeOnly) { $passes = @($passes[1]) }
    foreach ($pass in $passes) {
        StartDev $pass.Minimize
        foreach ($n in $Counts) {
            PickCount $n
            $label = "$($pass.Name) / count $n"
            $dev = DevApp | Select-Object -First 1
            $sel = @((ById 'ClientCount').FindAll($Scope::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { (Pattern $_ ([System.Windows.Automation.SelectionItemPattern]::Pattern)).Current.IsSelected } | ForEach-Object { $_.Current.Name }) -join ','
            $results.Add("INFO  $label`: Dev window minimised=$([CC]::IsIconic($dev.MainWindowHandle)) foreground=$([CC]::GetForegroundWindow() -eq $dev.MainWindowHandle) selected count=$sel")
            $state = @(0..2 | ForEach-Object { "$($_ + 1):" + $(if ([CC]::Top($h[$_])) { 'top' } else { 'normal' }) + $(if ([CC]::IsIconic($h[$_])) { ',min' } else { '' }) + ",z$([CC]::Z($h[$_]))" }) -join ' '
            for ($k = 1; $k -le 3; $k++) {
                $w = $h[$k - 1]
                if ($k -le $n) {
                    # Overlays: window 1 = main (never on top), the followers float on top
                    Check "$label`: client $k in use, on top = $($k -gt 1)  [$state]" (([CC]::Top($w)) -eq ($k -gt 1) -and -not [CC]::IsIconic($w))
                } else {
                    Check "$label`: client $k not in use – never on top  [$state]" (-not [CC]::Top($w))
                    if ($pass.Minimize) { Check "$label`: client $k not in use – minimised" ([CC]::IsIconic($w)) }
                    else { Check "$label`: client $k not in use – behind the main window" ([CC]::Z($w) -gt [CC]::Z($h[0]) -and -not [CC]::IsIconic($w)) }
                }
            }
            $rows = AllById 'NotInUseRow'
            Check "$label`: Your squad shows $(3 - $n) 'Not in use' row(s) (found $($rows.Count))" ($rows.Count -eq (3 - $n))
            $note = ById 'NotInUseNote'
            Check "$label`: map note $(if ($n -lt 3) { 'shown' } else { 'hidden' })" ($(if ($n -lt 3) { $note -and $note.Current.Name -like "$(3 - $n) client*not in use*" } else { -not $note }))
        }
    }
} finally {
    StopDev
    $fakes | ForEach-Object { if (-not $_.HasExited) { Stop-Process $_ -Force -ErrorAction SilentlyContinue } }
    Remove-Item $devRoaming -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path $backup) { Copy-Item $backup $devRoaming -Recurse; Remove-Item $backup -Recurse -Force }
}
$results | ForEach-Object { Write-Host $_ }
Write-Host ("{0} checks failed" -f $script:fails)
exit $script:fails
