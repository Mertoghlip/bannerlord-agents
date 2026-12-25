<#
.SYNOPSIS
  Runs a run of the post-submission series (10 facts-only and 10 doctrine C2 runs) from the series' own copy of this repository.

.DESCRIPTION
  The series' tools were frozen on Dec 17, 2026 at module 0.31.4 and war room 0.27.1 (tag series-0.31.4, commit f69cbb6). Since Dec 18 this repository
  goes on (module 0.32.0, the garrison keeper for my own games), so the series runs from a copy of its own: a git worktree of the tag at
  C:\BannerlordArchive\agents-tooling\series-0.31.4, holding the very programs the series' runs so far were played with (copied from this repository's
  builds of f69cbb6, never rebuilt), with its own instructions, order library, setup-agent.ps1, autopilot.ps1 and overnight.ps1.
  The other mods and their settings are frozen too (scripts\modset.py, docs/RUNS.md, "The mods' files"): the game loads them from folders my own game
  uses as well, so two sets of the files that differ are kept, and everything a run reads is compared with a list.
  This script, with the game closed:
    1. stops every war room, dashboard and archive keeper of both copies (this repository's agents.ps1 stops the series copy's too);
    2. with -Instructions, puts the kingdom's folder on that set from the copy's templates (its setup-agent.ps1 -Instructions doctrine|facts);
    3. puts the series' set of mod files in (what I changed while playing goes into my own set first) and compares everything with the list, the
       kingdom's instructions included: one difference, and it names it and does not start (code 3);
    4. runs the copy's overnight.ps1 with the rest: its arm.ps1 and autopilot.ps1 put the copy's module into the game and start the copy's war rooms;
       the comparison goes into the run's folder (modset.json) at the start, and once more, made anew, at the end;
    5. puts my own set back, however it ends: after the run, a pause or a refusal. If the game was left open (a crash the autopilot will not decide
       alone), a program of its own waits for it to be closed and does it then. Only if this window is killed it stays: then arm.ps1 -Arm A does it.
  Before I play my own game, arm.ps1 -Arm A is needed all the same: the frozen module and the C2 agents are still in.
  -Instructions is needed for every start and every resume; a resume with other instructions than the run began with is refused.
  -DryRun stops, starts and changes nothing: it says which files would change and whether the set would be right.
  To play my own game afterwards, this repository's arm.ps1 puts its own module and my own set of mod files back (tooling.ps1 sees a different build installed) and agents.ps1
  start stops the series copy's programs first.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\series.ps1 -Instructions doctrine -Arms C2 -Days 200 -Maps on -DangerPage off

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\series.ps1 -Arms C2 -Days 200 -Maps on -DangerPage off -Resume -ResumeFrom 'TEST KEPT C2 <run> d160' -Instructions doctrine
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
    [switch]$DryRun,
    # for the tests only (tests\modset): another copy of the series' tools, and other folders for modset.py
    [string]$Copy = 'C:\BannerlordArchive\agents-tooling\series-0.31.4',
    [string]$Roots = ''
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot

foreach ($f in 'scripts\overnight.ps1', 'scripts\setup-agent.ps1', 'build\Modules\BannerlordAgents\bin\Win64_Shipping_Client\BannerlordAgents.dll', 'src\BannerlordAgents.WarRoom\bin\Release\net8.0-windows\WarRoom.exe') {
    if (-not (Test-Path (Join-Path $Copy $f))) { Write-Host "The series copy is incomplete: $f is missing in $Copy." -ForegroundColor Red; exit 1 }
}
$head = (& git -C $Copy rev-parse --short HEAD 2>$null)
$version = if ((Get-Content -Raw (Join-Path $Copy 'build\Modules\BannerlordAgents\SubModule.xml')) -match '<Version value="([^"]+)"') { $Matches[1] } else { '?' }
Write-Host "The series copy: $Copy at $head, module $version." -ForegroundColor Cyan
$python = (Get-Command python -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $python) { Write-Host 'Python was not found: the mod files cannot be compared, not starting.' -ForegroundColor Red; exit 1 }
$modset = @('-I', (Join-Path $PSScriptRoot 'modset.py')); $closed = @()
if ($Roots) { $modset += @('--roots', $Roots); $closed = @('--assume-closed') }
if (-not $Instructions) { Write-Host 'Say which instructions the run has: -Instructions doctrine or -Instructions facts (a resume too).' -ForegroundColor Red; exit 1 }
if (@($Arms | Where-Object { $_ -ne 'C2' }).Count) { Write-Host 'The series is arm C2: only the kingdom''s agent calls the kept Claude Code.' -ForegroundColor Red; exit 1 }
$resumed = @(); if ($Resume) { $resumed = @('--resume'); if ($ResumeFrom) { $resumed += @('--resume-from', $ResumeFrom) } }
if ($DryRun) {
    & $python @modset use series --dry-run | Out-Host
    $planned = $LASTEXITCODE
    & $python @modset check series --planned --instructions $Instructions @resumed | Out-Host
    if ($LASTEXITCODE) { $planned = $LASTEXITCODE }
    Write-Host 'Dry run: nothing stopped, changed or started.'
    exit $(if ($planned) { 3 } else { 0 })
}
$open = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(Bannerlord(\.Native)?|Bannerlord\.BLSE\.\w+|TaleWorlds\.MountAndBlade\.Launcher\w*)$' }
if ($open -and -not $Roots) { Write-Host 'The game is open: close it first.' -ForegroundColor Red; exit 2 }

# everything between the two switches; its answer is the exit code, all else goes straight to the screen
function Invoke-Series {
    # a resume is looked at before anything is touched: other instructions than the run began with never reach the kingdom's folder
    if ($Resume) {
        & $python @modset check series --planned --instructions $Instructions @resumed | Out-Host
        if ($LASTEXITCODE -ne 0) { Write-Host 'The run cannot go on like this (see above): nothing touched.' -ForegroundColor Red; return 3 }
    }

    # 1. every agent program of both copies stopped
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\agents.ps1') stop | Out-Host

    # 2. the kingdom's instructions from the copy's own templates
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Copy 'scripts\setup-agent.ps1') -Workspace $Kingdom -Instructions $Instructions | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Host "setup-agent.ps1 failed (code $LASTEXITCODE): not starting." -ForegroundColor Red; return 1 }

    # 3. the series' own mod files, and everything a run reads compared with the list
    $script:switched = $true
    & $python @modset use series --caller $PID @closed | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Host "The series' mod files could not be put in (code $LASTEXITCODE): not starting." -ForegroundColor Red; return 3 }
    $since = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() / 1000
    & $python @modset check series --instructions $Instructions @resumed | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Host 'What the run would load is not what the series was played with (see above): not starting.' -ForegroundColor Red; return 3 }

    # 4. the run, by the copy's own scripts; a program of its own notes the comparison once the run has a folder
    $when = if ($Resume) { 'resume' } else { 'start' }
    $noteArgs = @($modset | ForEach-Object { '"' + $_ + '"' }) + @('note', $when, '--since', [int64][math]::Floor($since), '--checked-since', $since.ToString([Globalization.CultureInfo]::InvariantCulture), '--wait', 3600)
    Start-Process $python -WindowStyle Hidden -ArgumentList ($noteArgs -join ' ') | Out-Null
    $runArgs = @('-Arms') + $Arms + @('-Days', $Days, '-Maps', $Maps, '-DangerPage', $DangerPage)
    if ($Resume) { $runArgs += '-Resume' }
    if ($ResumeFrom) { $runArgs += @('-ResumeFrom', $ResumeFrom) }
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Copy 'scripts\overnight.ps1') @runArgs | Out-Host
    $ended = $LASTEXITCODE
    # what changed under the run, if anything did: written down, no reason to stop now. Only a comparison made after the run counts
    $since = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() / 1000
    & $python @modset check series --instructions $Instructions --module | Out-Host
    & $python @modset note end --checked-since $since.ToString([Globalization.CultureInfo]::InvariantCulture) | Out-Host
    return $ended
}

$script:switched = $false
$code = 1
try { $code = Invoke-Series }
catch { Write-Host "STOPPED: $($_.Exception.Message)" -ForegroundColor Red }
finally {
    # 5. my own set back, so the game started by hand is mine again
    if ($script:switched) {
        & $python @modset use own --caller $PID @closed | Out-Host
        if ($LASTEXITCODE -eq 2) {
            # the autopilot leaves the game open on purpose after a crash it will not decide alone: my own set goes in once it is closed
            Start-Process $python -WindowStyle Hidden -ArgumentList ((@($modset | ForEach-Object { '"' + $_ + '"' }) + @('use', 'own', '--when-closed', 172800)) -join ' ') | Out-Null
            Write-Host 'The game is still open: my own mod files go back in by themselves once it is closed. Do not start the game again before that (modset.py show says which set is in).' -ForegroundColor Yellow
        }
        elseif ($LASTEXITCODE -ne 0) { Write-Host "My own mod files are NOT back (code $LASTEXITCODE): see above, mend it and run  python -I scripts\modset.py use own  before I play." -ForegroundColor Red; if ($code -eq 0) { $code = 5 } }
    }
    Write-Host 'BEFORE MY OWN GAME: arm.ps1 -Arm A. The frozen module 0.31.4 and the agents of arm C2 are still in; only the other mods'' files are mine again.' -ForegroundColor Yellow
}
exit $code
