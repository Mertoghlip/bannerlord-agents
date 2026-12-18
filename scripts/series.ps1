<#
.SYNOPSIS
  Runs a run of the post-submission series (10 facts-only and 10 doctrine C2 runs) from the series' own copy of this repository.

.DESCRIPTION
  The series' tools were frozen on Dec 17, 2026 at module 0.31.4 and war room 0.27.1 (tag series-0.31.4, commit f69cbb6). Since Dec 18 this repository
  goes on (module 0.32.0, the garrison keeper for my own games), so the series runs from a copy of its own: a git worktree of the tag at
  C:\BannerlordArchive\agents-tooling\series-0.31.4, holding the very programs the series' runs so far were played with (copied from this repository's
  builds of f69cbb6, never rebuilt), with its own instructions, order library, setup-agent.ps1, autopilot.ps1 and overnight.ps1.
  This script, with the game closed:
    1. stops every war room, dashboard and archive keeper of both copies (this repository's agents.ps1 stops the series copy's too);
    2. with -Instructions, puts the kingdom's folder on that set from the copy's templates (its setup-agent.ps1 -Instructions doctrine|facts);
    3. runs the copy's overnight.ps1 with the rest: its arm.ps1 and autopilot.ps1 put the copy's module into the game and start the copy's war rooms.
  To play my own game afterwards, this repository's arm.ps1 puts its own module back (tooling.ps1 sees a different build installed) and agents.ps1
  start stops the series copy's programs first.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\series.ps1 -Instructions doctrine -Arms C2 -Days 200 -Maps on -DangerPage off

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\series.ps1 -Arms C2 -Days 200 -Maps on -DangerPage off -Resume -ResumeFrom 'TEST KEPT C2 <run> d160'
#>
param(
    [ValidateSet('', 'doctrine', 'facts')][string]$Instructions = '',
    [string[]]$Arms = @('C2'),
    [int]$Days = 200,
    [switch]$Resume,
    [string]$ResumeFrom = '',
    [ValidateSet('on', 'off', 'keep')][string]$Maps = 'on',
    [ValidateSet('on', 'off', 'keep')][string]$DangerPage = 'off',
    [string]$Kingdom = 'C:\Users\karab\Projects\kingdom-war-council',
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$copy = 'C:\BannerlordArchive\agents-tooling\series-0.31.4'

foreach ($f in 'scripts\overnight.ps1', 'scripts\setup-agent.ps1', 'build\Modules\BannerlordAgents\bin\Win64_Shipping_Client\BannerlordAgents.dll', 'src\BannerlordAgents.WarRoom\bin\Release\net8.0-windows\WarRoom.exe') {
    if (-not (Test-Path (Join-Path $copy $f))) { Write-Host "The series copy is incomplete: $f is missing in $copy." -ForegroundColor Red; exit 1 }
}
$head = (& git -C $copy rev-parse --short HEAD 2>$null)
$version = if ((Get-Content -Raw (Join-Path $copy 'build\Modules\BannerlordAgents\SubModule.xml')) -match '<Version value="([^"]+)"') { $Matches[1] } else { '?' }
Write-Host "The series copy: $copy at $head, module $version." -ForegroundColor Cyan
if ($DryRun) { Write-Host 'Dry run: nothing stopped or started.'; exit 0 }
$open = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(Bannerlord(\.Native)?|Bannerlord\.BLSE\.\w+|TaleWorlds\.MountAndBlade\.Launcher\w*)$' }
if ($open) { Write-Host 'The game is open: close it first.' -ForegroundColor Red; exit 2 }

# 1. every agent program of both copies stopped
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\agents.ps1') stop | Out-Host

# 2. the kingdom's instructions from the copy's own templates
if ($Instructions) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $copy 'scripts\setup-agent.ps1') -Workspace $Kingdom -Instructions $Instructions | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Host "setup-agent.ps1 failed (code $LASTEXITCODE): not starting." -ForegroundColor Red; exit 1 }
}

# 3. the run, by the copy's own scripts
$runArgs = @('-Arms') + $Arms + @('-Days', $Days, '-Maps', $Maps, '-DangerPage', $DangerPage)
if ($Resume) { $runArgs += '-Resume' }
if ($ResumeFrom) { $runArgs += @('-ResumeFrom', $ResumeFrom) }
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $copy 'scripts\overnight.ps1') @runArgs
exit $LASTEXITCODE
