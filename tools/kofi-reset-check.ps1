# The Ko-fi card's reset arrow (Dev only) end to end with a WoWBoxer Dev build in demo mode: acknowledge, Cancel, reset.
# Uses UI Automation, no mouse; demo mode has its own temporary settings, so nothing of the user's is touched. Used by CI.
# -Normal: the normal app's exe, checked to contain none of it.
param([Parameter(Mandatory)][string]$Exe, [string]$Normal)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path

function Test-HasArrow([string]$exePath) {
    # type names and string literals: UTF-8 and UTF-16 in the dll
    $latin = [Text.Encoding]::GetEncoding(28591)
    $dll = $latin.GetString([IO.File]::ReadAllBytes((Join-Path (Split-Path $exePath) 'WoWBoxer.Layouts.dll')))
    $dll.Contains('DevKofiReset') -or $dll.Contains($latin.GetString([Text.Encoding]::Unicode.GetBytes('DevKofiReset')))
}
if (-not (Test-HasArrow $Exe)) { throw 'The Dev build does not have the reset arrow.' }
if ($Normal) {
    if (Test-HasArrow (Resolve-Path $Normal).Path) { throw 'The NORMAL app contains the reset arrow.' }
    Write-Host 'OK  the normal app does not have it'
}

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [Windows.Automation.AutomationElement]
function Find([string]$text, $property = $A::AutomationIdProperty) {
    $mine = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $app.Id
    $want = New-Object Windows.Automation.PropertyCondition $property, $text
    foreach ($w in $A::RootElement.FindAll('Children', $mine)) {
        $e = $w.FindFirst('Subtree', $want)
        if ($e -and -not $e.Current.IsOffscreen) { return $e }
    }
}
function Wait-For([scriptblock]$test, [string]$what) {
    $until = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $until) {
        $r = & $test
        if ($r) { return $r }
        Start-Sleep -Milliseconds 200
    }
    throw "Not within 30 s: $what"
}
function Click([string]$text, $property = $A::AutomationIdProperty) {
    $e = Wait-For { Find $text $property } "'$text' on screen"
    $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Read-Settings { Get-Content $file -Raw -Encoding utf8 | ConvertFrom-Json }

$app = Start-Process $Exe -ArgumentList '--demo', '--support-card' -PassThru
try {
    Wait-For { Find 'SupportCard' } 'the Ko-fi card at start' | Out-Null
    Click 'SupportAcknowledge'
    Wait-For { -not (Find 'SupportCard') } 'the card hidden after "I''ve already supported WoWBoxer"' | Out-Null
    $file = Get-ChildItem (Join-Path ([IO.Path]::GetTempPath()) "WoWBoxer-demo-$($app.Id)") -Recurse -Filter settings.json | Select-Object -First 1 -ExpandProperty FullName
    # the demo squad comes up by itself a moment after the start; wait, or that lands between before and after
    Wait-For { (Read-Settings).squadStarted } 'the demo squad started' | Out-Null
    $before = Read-Settings
    if (-not $before.supporterAckAt) { throw 'The acknowledgement was not saved.' }

    Click 'DevKofiReset'
    Click 'Cancel' $A::NameProperty
    Wait-For { -not (Find 'Show it again' $A::NameProperty) } 'the question closed' | Out-Null
    if ((Find 'SupportCard') -or -not (Read-Settings).supporterAckAt) { throw 'Cancel must change nothing.' }
    Write-Host 'OK  it asks first, and Cancel changes nothing'

    Click 'DevKofiReset'
    Click 'Show it again' $A::NameProperty
    Wait-For { Find 'SupportCard' } 'the card shown again' | Out-Null
    $after = Read-Settings
    if ($after.supporterAckAt -or $after.supporterAckAtOpen -ne 0) { throw 'The acknowledgement is still saved.' }
    $changed = $before.PSObject.Properties.Name | Where-Object { ($before.$_ | ConvertTo-Json -Compress -Depth 9) -ne ($after.$_ | ConvertTo-Json -Compress -Depth 9) }
    $other = $changed | Where-Object { $_ -notin 'supporterAckAt', 'supporterAckAtOpen' }
    if ($other) { throw "Also changed: $($other -join ', ')" }
    Write-Host 'OK  the card is back; only the acknowledgement was cleared'
}
finally {
    $app | Stop-Process -Force -ErrorAction SilentlyContinue
}
