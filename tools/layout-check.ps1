<#
.SYNOPSIS
  Layout hotkeys in the real app, demo mode: switches through the hotkey path and through the picker and checks they
  give the same placement, one status line per switch, the cycle order, the newest of quick presses, swap starting fresh.
  Also the window rules note under the layout cards: when it shows, and that "Use defaults" is one undo step.
  And the note under the hover switch: closed until the next start, hidden for good, shown again from Settings.
  And "Hide the Windows taskbar" (a made-up taskbar): full height and back, not while stopped, off when shown in Windows.

.DESCRIPTION
  Runs the app with "--screenshots FOLDER --layout-check" (made-up monitors and squad; nothing real on the PC is read or
  changed, the window stays off-screen and never takes focus, no hotkey is registered). Writes layout-check.json and
  settings-advanced.png (Settings › Advanced at full height), setup-rules-*.png and settings-rules.png to -Out. Fails when a check fails.

.EXAMPLE
  ./tools/layout-check.ps1 -Exe src/WoWBoxer.Layouts.App/bin/Release/net10.0-windows/WoWBoxer.exe -Out out/layout-check
#>
param(
    [Parameter(Mandatory)][string]$Exe,
    [string]$Out = (Join-Path ([IO.Path]::GetTempPath()) 'wowboxer-layout-check')
)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path
if (Test-Path $Out) { Remove-Item -Recurse -Force $Out }
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$p = Start-Process $Exe -ArgumentList '--screenshots', "`"$Out`"", '--layout-check' -PassThru
if (-not $p.WaitForExit(180000)) { $p.Kill(); throw 'The layout check did not finish within 3 minutes.' }
$file = Join-Path $Out 'layout-check.json'
if (-not (Test-Path $file)) {
    $err = Join-Path $Out 'error.txt'
    throw "No layout-check.json (exit $($p.ExitCode)). $(if (Test-Path $err) { Get-Content $err -Raw })"
}
$result = Get-Content $file -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($r in $result.results) { '{0,-5} {1,-22} {2}' -f $(if ($r.pass) { 'ok' } else { 'FAIL' }), $r.name, $r.detail }
if (-not $result.ok) { throw 'Layout hotkey check failed.' }
'Layout hotkey check: all passed.'
