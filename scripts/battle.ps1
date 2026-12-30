<#
.SYNOPSIS
  Switches the battle agent (docs/BATTLE-AGENT.md): what happens in the next battle I fight.

  scripts\battle.ps1 trial    no agent: a fixed list of orders for the enemy, with a line on the screen for each (the first fight with a new build)
  scripts\battle.ps1 agent    the agent commands the enemy in field battles
  scripts\battle.ps1 sieges   the same, in sieges too
  scripts\battle.ps1 siege-trial   the trial without an agent, in sieges too (the first siege with a new build)
  scripts\battle.ps1 off      nothing of it runs, my lieutenant's part neither

  My lieutenant on my own side, whatever the enemy's agent does; each step holds the ones before it:
  scripts\battle.ps1 my-marks    spots marked on the field by a key; no Claude, and nobody is moved
  scripts\battle.ps1 my-talk     it answers me and shows, and orders nothing
  scripts\battle.ps1 my-orders   it gives my men the orders I ask for, in the field and in sieges
  scripts\battle.ps1 my-off      it stays out

  scripts\battle.ps1          shows what is set, and what the last battles left
  scripts\battle.ps1 review   the last battle that is over, to be read: what the enemy's agent was told, asked and ordered; not what it and its realm's agent say to each other. With -All that too
  scripts\battle.ps1 my-review   the same for my lieutenant

  An ordinary PowerShell window refuses scripts. This works in every one, from the repository's folder:
  powershell -ExecutionPolicy Bypass -File scripts\battle.ps1 trial

  It only writes battle.txt in %LOCALAPPDATA%\BannerlordAgents\battle; the game reads it as each battle opens, so nothing has to be restarted. Other lines of the file stay as they are.
#>
param([ValidateSet('trial', 'agent', 'sieges', 'siege-trial', 'off', 'my-marks', 'my-talk', 'my-orders', 'my-off', 'review', 'my-review', 'show')][string]$Do = 'show', [switch]$All)

$ErrorActionPreference = 'Stop'
$folder = Join-Path $env:LOCALAPPDATA 'BannerlordAgents\battle'
$file = Join-Path $folder 'battle.txt'
$utf8 = New-Object System.Text.UTF8Encoding $false

function Set-Line([string]$key, [string]$value) {
    $lines = New-Object System.Collections.Generic.List[string]
    if (Test-Path $file) { $lines.AddRange([string[]][System.IO.File]::ReadAllLines($file, $utf8)) }
    $done = $false
    for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match "^\s*$key\s*=") { $lines[$i] = "$key = $value"; $done = $true } }
    if (-not $done) { $lines.Add("$key = $value") }
    [System.IO.File]::WriteAllLines($file, $lines, $utf8)
}

if ($Do -in 'review', 'my-review') {
    $exe = @((Join-Path $PSScriptRoot '..\build\Modules\BannerlordAgents\BattleRoom\BattleRoom.exe'), 'C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord\Modules\BannerlordAgents\BattleRoom\BattleRoom.exe') | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $exe) { Write-Host 'The battle room''s program is missing.'; exit 1 }
    $page = if ($Do -eq 'review' -and $All) { & $exe review --all } elseif ($Do -eq 'review') { & $exe review } else { & $exe review --for lieutenant }
    if ($LASTEXITCODE -ne 0) { Write-Host $page; exit 1 }
    Write-Host $page
    Start-Process $page
    exit 0
}
if ($Do -like 'my-*') {
    New-Item -ItemType Directory -Force $folder | Out-Null
    Set-Line 'battle_lieutenant' $Do.Substring(3)
}
elseif ($Do -ne 'show') {
    New-Item -ItemType Directory -Force $folder | Out-Null
    if ($Do -eq 'off') { Set-Line 'battle_lieutenant' 'off' }
    Set-Line 'battle_agent' $(if ($Do -eq 'off') { 'off' } else { 'on' })
    if ($Do -ne 'off') {
        Set-Line 'battle_trial' $(if ($Do -in 'trial', 'siege-trial') { 'on' } else { 'off' })
        Set-Line 'battle_sieges' $(if ($Do -in 'sieges', 'siege-trial') { 'on' } else { 'off' })
        Set-Line 'battle_any_enemy' 'on'
    }
}

if (-not (Test-Path $file)) { Write-Host 'The battle agent and my lieutenant are off (no battle.txt yet).'; exit 0 }
$now = @{}
foreach ($l in [System.IO.File]::ReadAllLines($file, $utf8)) { if ($l -match '^\s*(battle_\w+)\s*=\s*(.*?)\s*$') { $now[$Matches[1]] = $Matches[2] } }
$what = if ($now['battle_agent'] -ne 'on') { 'off: the enemy fights under the game''s AI as always' }
    elseif ($now['battle_trial'] -eq 'on') { 'the trial, without an agent: a fixed list of orders in the next battle' + $(if ($now['battle_sieges'] -eq 'on') { ', in a siege too' } else { '; it stays out of sieges' }) }
    elseif ($now['battle_sieges'] -eq 'on') { 'the agent commands the enemy, in sieges too' }
    else { 'the agent commands the enemy in field battles' }
Write-Host "Next battle: $what" -ForegroundColor Green
$mine = switch ($now['battle_lieutenant']) {
    'marks' { 'marks spots on the field by a key (Ctrl+B); it moves nobody' }
    'talk' { 'answers me (Enter) and shows; it moves nobody' }
    'orders' { 'gives my men the orders I ask for (Enter), in field battles' }
    default { 'off' }
}
Write-Host "My lieutenant: $mine" -ForegroundColor Green
Get-ChildItem $folder -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^\d{8}-\d{6}$' } | Sort-Object Name -Descending | Select-Object -First 5 | ForEach-Object {
    $wakes = @(Get-ChildItem $_.FullName -Filter 'wake-*.json').Count; $answers = @(Get-ChildItem $_.FullName -Filter 'answer-*.json').Count
    Write-Host ("  {0}: {1} wakes, {2} answers{3}" -f $_.Name, $wakes, $answers, $(if (Test-Path (Join-Path $_.FullName 'over.json')) { '' } else { ', no end noted' }))
}
