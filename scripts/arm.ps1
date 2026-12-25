<#
.SYNOPSIS
  Sets the agents up for one of the test runs' arms (docs/RUNS.md), and says what to do in the game.

.DESCRIPTION
  Every agent stays listed in the bridge's settings; an arm only switches their modes, in each folder's agent.txt, which the
  bridge reads at every load (so no restart is needed: load TEST START after this; as of Dec 2026 the test start is
  TEST START DGG MERGE for A and B, and TEST START DGG MERGE PLAYERLESS for the C arms):
    A   you against the agents:                 the rival realms live, your lieutenant live, the kingdom's agent off
    B   you against the game's AI:              the rival realms shadow (they answer, give no order), lieutenant live, kingdom off
    C1  an agent ruling your kingdom vs agents: the rival realms live, the kingdom's agent live, lieutenant off
    C2  an agent ruling your kingdom vs AI:     the rival realms shadow, the kingdom's agent live, lieutenant off
    C0  the control, every realm by the game's AI: the rival realms shadow, the kingdom's agent off (shadow with
        -KingdomWatches), lieutenant off; you switched to a wanderer as in C1 and C2
  The rival realms are the Misty Mountain Orcs, Dol Guldur and (since Dec 14, my A games only) Rhun: -Rhun on puts Rhun's agent in
  with the others (live in A and C1, else as the others), off keeps it off whatever the arm (the default, as in every run before Dec 14).
  Gundabad's folder was made but never switched on (Gundabad was folded into Dol Guldur on Nov 16).
  The arm also sets settings.txt's fallen_join (module 0.29.3: a fallen evil realm's houses join the nearest evil realm): on in A and B,
  my games; off in the C arms, so the playerless runs compare with those before it; -FallenJoin on|off overrides.
  The arm also puts in a set of tools (scripts\tooling.ps1): -Tools fixed, this repository's build (every arm since Dec 10, the
  default), or -Tools frozen, the Dec 5 tools of the 200-day series (module 0.28.1, war room 0.23.5), to repeat one of its runs.
  From Dec 7 to Dec 9 the C arms always took the frozen set and A and B the fixed one.
  The arm also puts in a set of the other mods' files (scripts\modset.py): my own in A and B, my games; the C arms keep what is in (a series run
  gets the series' set from series.ps1); -ModSet own|series|keep overrides.
  -RivalsOff switches the rivals' agents fully off in B, C2 and C0 instead of shadow (Oct 23: they stay on
  so long as usage is fine).
  Each change is logged in %LOCALAPPDATA%\BannerlordAgents\runs\arms.log, and the run itself records every agent's mode.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\arm.ps1 -Arm A
#>
param(
    [Parameter(Mandatory = $true)][ValidateSet('A', 'B', 'C1', 'C2', 'C0', 'show')][string]$Arm,
    [switch]$RivalsOff,
    [switch]$KingdomWatches,
    # Dec 10: the set of tools (scripts\tooling.ps1): fixed (this repository's build, every arm since the freeze was lifted) or frozen (the series' Dec 5 tools)
    [ValidateSet('fixed', 'frozen')][string]$Tools = 'fixed',
    # Dec 13 (war room 0.25.0, docs/MAPS.md): the maps for every realm agent: on (the pictures: maps_pages, map_tool and decision_maps), off, or keep as they are
    [ValidateSet('on', 'off', 'keep')][string]$Maps = 'keep',
    # Dec 13: the danger page in words (danger_page), apart from the pictures: on, off, or keep
    [ValidateSet('on', 'off', 'keep')][string]$DangerPage = 'keep',
    # Dec 16 (war room 0.27.1): the ground of the human player's field battles (human_battlefields): map when the game runs with battlefields made from the
    # campaign map (my own games, started with the generated battlefields), game for the game's own battlefields, or keep; a war room reads it when it starts
    [ValidateSet('map', 'game', 'keep')][string]$Battlefields = 'keep',
    # Dec 14: Rhun's agent (on: switched with the other rivals; off: off whatever the arm)
    [ValidateSet('on', 'off')][string]$Rhun = 'off',
    # Dec 14 (module 0.29.3): settings.txt fallen_join; arm: on in A and B, off in the C arms
    [ValidateSet('on', 'off', 'arm')][string]$FallenJoin = 'arm',
    # Dec 25: the set of the other mods' files (scripts\modset.py); arm: my own in A and B, kept as it is in the C arms
    [ValidateSet('own', 'series', 'keep', 'arm')][string]$ModSet = 'arm',
    # for the tests only (tests\modset): other folders for modset.py
    [string]$Roots = '',
    [string]$Orcs = 'C:\Users\karab\Projects\orc-war-council',
    [string]$DolGuldur = 'C:\Users\karab\Projects\dolguldur-war-council',
    [string]$RhunFolder = 'C:\Users\karab\Projects\rhun-war-council',
    [string]$Lieutenant = 'C:\Users\karab\Projects\lieutenant',
    [string]$Kingdom = 'C:\Users\karab\Projects\kingdom-war-council'
)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding $false

function Get-Mode([string]$folder) {
    $f = Join-Path $folder 'agent.txt'
    if (-not (Test-Path $f)) { return '(no agent.txt)' }
    foreach ($l in [System.IO.File]::ReadAllLines($f, $utf8)) { if ($l -match '^\s*mode\s*=\s*(\S+)') { return $Matches[1] } }
    return '(not set)'
}

function Set-Mode([string]$folder, [string]$mode) {
    $f = Join-Path $folder 'agent.txt'
    if (-not (Test-Path $f)) { throw "No agent.txt in $folder" }
    $text = [System.IO.File]::ReadAllText($f, $utf8)
    $new = [regex]::Replace($text, '(?m)^(\s*mode\s*=\s*)\S+', '${1}' + $mode)
    if ($new -ne $text) { [System.IO.File]::WriteAllText($f, $new, $utf8) }
}

$folders = [ordered]@{ 'Misty Mountain Orcs' = $Orcs; 'Dol Guldur' = $DolGuldur; 'Rhun' = $RhunFolder; 'your lieutenant' = $Lieutenant; 'the kingdom''s agent' = $Kingdom }
if ($Arm -eq 'show') {
    foreach ($k in $folders.Keys) { "{0,-22} {1}" -f $k, (Get-Mode $folders[$k]) }
    exit 0
}

# Dec 25: nothing of a run that did not call this is touched, not even while the game is closed for a memory restart
. (Join-Path $PSScriptRoot 'run-on.ps1')
$on = @(Get-OtherRun)
if ($on.Count) { Write-Host "Arm $Arm not set: a test run is on ($($on -join ', ')). Pause it first." -ForegroundColor Red; exit 2 }

# Dec 25: the other mods' files and settings, frozen for the series and my own for my games: put in and compared before anything else is changed
$mods = if ($ModSet -ne 'arm') { $ModSet } elseif ($Arm -in 'A', 'B') { 'own' } else { 'keep' }
if ($mods -ne 'keep') {
    $python = (Get-Command python -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if (-not $python) { Write-Host "Arm $Arm not set: Python was not found, and the $mods set of mod files needs it." -ForegroundColor Red; exit 1 }
    $tool = @('-I', (Join-Path $PSScriptRoot 'modset.py')); $closed = @()   # not $modset: PowerShell takes it for -ModSet
    if ($Roots) { $tool += @('--roots', $Roots); $closed = @('--assume-closed') }
    foreach ($job in 'use', 'check') {
        $jobArgs = @($job, $mods); if ($job -eq 'use') { $jobArgs += $closed }
        & $python @tool @jobArgs | ForEach-Object { "  mods: $_" }
        if ($LASTEXITCODE -ne 0) { Write-Host "Arm $Arm not set: the $mods set of mod files is not in (see above)." -ForegroundColor Red; exit $LASTEXITCODE }
    }
}

# The arm puts in the tools (scripts\tooling.ps1). Dec 7 to Dec 9 the playerless arms kept the frozen set (module 0.28.1, war room
# 0.23.5) so the 200-day series compared; since Dec 10 every arm takes the fixed build unless -Tools frozen. The war rooms are left
# stopped if the set changed: start them after this (scripts\agents.ps1 start), since they read warroom.txt, which this changes
# below, only when they start.
$toolSet = $Tools
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'tooling.ps1') -Use $toolSet -NoRestart | ForEach-Object { "  tools: $_" }
if ($LASTEXITCODE -ne 0) { Write-Host "Arm $Arm not set: the $toolSet tools could not be put in (see above)." -ForegroundColor Red; exit $LASTEXITCODE }

$rival = if ($Arm -in 'A', 'C1') { 'live' } elseif ($RivalsOff) { 'off' } else { 'shadow' }
$modes = [ordered]@{
    'Misty Mountain Orcs' = $rival
    'Dol Guldur'          = $rival
    'Rhun'                = $(if ($Rhun -eq 'on') { $rival } else { 'off' })
    'your lieutenant'     = $(if ($Arm -in 'A', 'B') { 'live' } else { 'off' })
    'the kingdom''s agent' = $(if ($Arm -in 'C1', 'C2') { 'live' } elseif ($Arm -eq 'C0' -and $KingdomWatches) { 'shadow' } else { 'off' })
}
# Nov 24 (war room 0.20.2): in the C arms nobody plays in person, so the realms' agents get the instructions for a game with no human player
# (warroom.txt's human_player = none); in A and B he plays (human_player = on, written only where the line is already there)
function Set-HumanPlayer([string]$folder, [bool]$plays) {
    $f = Join-Path $folder 'warroom.txt'
    if (-not (Test-Path $f)) { return }
    $text = [System.IO.File]::ReadAllText($f, $utf8)
    $value = if ($plays) { 'on' } else { 'none' }
    if ($text -match '(?m)^\s*human_player\s*=') { $new = [regex]::Replace($text, '(?m)^(\s*human_player\s*=\s*)\S+', '${1}' + $value) }
    elseif ($plays) { return }
    else { $new = $text.TrimEnd() + "`r`n# nobody plays in person in the C arms (arm.ps1, war room 0.20.2)`r`nhuman_player = none`r`n" }
    if ($new -ne $text) { [System.IO.File]::WriteAllText($f, $new, $utf8) }
}
$humanPlays = $Arm -in 'A', 'B'
foreach ($k in 'Misty Mountain Orcs', 'Dol Guldur', 'Rhun', 'the kingdom''s agent') { Set-HumanPlayer $folders[$k] $humanPlays }

# Dec 13 (war room 0.25.0, docs/MAPS.md): the maps and the danger page, set in each realm agent's warroom.txt (the war rooms read it when they start)
function Set-WarRoomKey([string]$folder, [string]$key, [string]$value) {
    $f = Join-Path $folder 'warroom.txt'
    if (-not (Test-Path $f)) { return }
    $text = [System.IO.File]::ReadAllText($f, $utf8)
    if ($text -match "(?m)^\s*$key\s*=") { $new = [regex]::Replace($text, "(?m)^(\s*$key\s*=\s*)\S+", '${1}' + $value) }
    else { $new = $text.TrimEnd() + "`r`n$key = $value`r`n" }
    if ($new -ne $text) { [System.IO.File]::WriteAllText($f, $new, $utf8) }
}
function Get-WarRoomKey([string]$folder, [string]$key) {
    $f = Join-Path $folder 'warroom.txt'
    if (-not (Test-Path $f)) { return 'off' }
    foreach ($l in [System.IO.File]::ReadAllLines($f, $utf8)) { if ($l -match "^\s*$key\s*=\s*(\S+)") { return $Matches[1] } }
    return 'off'
}
foreach ($k in 'Misty Mountain Orcs', 'Dol Guldur', 'Rhun', 'the kingdom''s agent') {
    if ($Maps -ne 'keep') { foreach ($key in 'maps_pages', 'map_tool', 'decision_maps') { Set-WarRoomKey $folders[$k] $key $Maps }; Set-WarRoomKey $folders[$k] 'maps_placebo' 'off' }
    if ($DangerPage -ne 'keep') { Set-WarRoomKey $folders[$k] 'danger_page' $DangerPage }
    if ($Battlefields -ne 'keep') { Set-WarRoomKey $folders[$k] 'human_battlefields' $Battlefields }
}
# Dec 14 (module 0.29.3): the fallen houses' rule in the bridge's settings (read when the game starts)
$fallen = if ($FallenJoin -ne 'arm') { $FallenJoin } elseif ($Arm -in 'A', 'B') { 'on' } else { 'off' }
$settingsFile = Join-Path $env:LOCALAPPDATA 'BannerlordAgents\settings.txt'
if (Test-Path $settingsFile) {
    $st = [System.IO.File]::ReadAllText($settingsFile, $utf8)
    if ($st -match '(?m)^\s*fallen_join\s*=') { $nst = [regex]::Replace($st, '(?m)^(\s*fallen_join\s*=\s*)\S+', '${1}' + $fallen) }
    else { $nst = $st.TrimEnd() + "`r`n# 0.29.3: a fallen evil realm's houses join the evil realm with a castle or town nearest their home (arm.ps1: on for A and B, off for the C arms)`r`nfallen_join = $fallen`r`n" }
    # the run's rival realms (run_rivals, read when a run is readied; the arm a run is named by needs every rival's ruler alike): Rhun with the others only when its agent is in
    $rivals = if ($Rhun -eq 'on') { 'mistymountainorcs; dolguldur; khuzait' } else { 'mistymountainorcs; dolguldur' }
    if ($nst -match '(?m)^\s*run_rivals\s*=') { $nst = [regex]::Replace($nst, '(?m)^(\s*run_rivals\s*=\s*)[^\r\n]*', '${1}' + $rivals) }
    if ($nst -ne $st) { [System.IO.File]::WriteAllText($settingsFile, $nst, $utf8) }
}
$mapsNow = Get-WarRoomKey $folders['the kingdom''s agent'] 'maps_pages'
$dangerNow = Get-WarRoomKey $folders['the kingdom''s agent'] 'danger_page'
$fieldsNow = Get-WarRoomKey $folders['Dol Guldur'] 'human_battlefields'
if ($fieldsNow -eq 'off') { $fieldsNow = 'game' }

$log = Join-Path $env:LOCALAPPDATA 'BannerlordAgents\runs\arms.log'
New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
$lines = @()
foreach ($k in $modes.Keys) {
    $was = Get-Mode $folders[$k]
    Set-Mode $folders[$k] $modes[$k]
    $lines += ("{0}: {1} -> {2}" -f $k, $was, $modes[$k])
}
[System.IO.File]::AppendAllText($log, (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + "  arm $Arm" + $(if ($RivalsOff) { ' (rivals off)' } else { '' }) + ": " + ($lines -join '; ') + "; maps $mapsNow, danger page $dangerNow, fallen houses join $fallen, his battlefields $fieldsNow`r`n", $utf8)
Write-Host "Arm $Arm set:" -ForegroundColor Green
$lines | ForEach-Object { "  $_" }
"  maps (pictures): $mapsNow; danger page: $dangerNow; a fallen evil realm's houses join the nearest evil realm: $fallen"
"  the realms' agents: " + $(if ($humanPlays) { 'a human player in the game' } else { 'no human player in the game (human_player = none)' })
if ($humanPlays) { "  the human player's field battles: " + $(if ($fieldsNow -eq 'map') { "on ground made from the campaign map (the agents are told so)" } else { "on the game's own battlefields" }) }
Write-Host ''
Write-Host 'In the game:' -ForegroundColor Cyan
"  1. Load TEST START. The message log says 'Test run ready'; the run begins on the first in-game hour the clock runs."
switch ($Arm) {
    { $_ -in 'A', 'B' } {
        "  2. Play as you always do. Enter opens your lieutenant. Type agents.run note <text> in the console (Alt + ~) for anything worth remembering."
    }
    { $_ -in 'C1', 'C2', 'C0' } {
        "  2. Before the clock runs, in the console (Alt + ~): agents.run playerless shows the wanderer you would become,"
        "     agents.run playerless go makes the switch (releases the lords holding Party AI Controls orders, 100,000 denars, 100 grain)."
        "  3. In the town menu choose to wait there."
        "  4. agents.run check should say $Arm, with the kingdom commanded by " + $(if ($Arm -eq 'C0') { "the game's AI" } else { "its agent" }) + ". Then set the clock running and leave it."
    }
}
"  At day 60 the game pauses itself and offers a save named 'TEST END <arm> <run>'."
