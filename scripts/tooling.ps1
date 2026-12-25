<#
.SYNOPSIS
  Switches between the frozen tools (the 200-day series') and the fixed tools (this repository's build), or says which set is in.

.DESCRIPTION
  Since Dec 7, 2026 two sets of tools live side by side:
    frozen  module 0.28.1 and war room 0.23.5, kept as built in C:\BannerlordArchive\agents-tooling\frozen-0.28.1
            (source: git tag frozen-0.28.1). Every playerless test run (arms C0, C1 and C2) used it from Dec 7 to Dec 9, so the
            200-day series stayed comparable (docs/KNOWN-FAULTS.md, "The freeze"); now only to repeat one of its runs.
    fixed   this repository's build, with the faults in docs/KNOWN-FAULTS.md fixed. Games with a player (arms A and B) from Dec 6,
            and every arm since the freeze was lifted on Dec 10.
  -Use copies that set's module into the game's Modules folder, names its war room in settings.txt (war_room, which the game
  starts at a load when a war room is missing), and writes the choice to tooling.txt in the records folder. scripts\agents.ps1
  reads tooling.txt to start the matching war rooms, dashboard and archive keeper.
  It refuses while the game is open, and while a test run is on that did not call it. When the set changes it stops the running war rooms first and starts them again with the
  new set afterwards (unless -NoRestart).
  arm.ps1 calls it and autopilot.ps1 makes sure of the set before a run (both -Tools fixed by default since Dec 10, -Tools frozen
  to repeat a series run; from Dec 7 to Dec 9 the C arms always took the frozen set).
  Never run scripts\setup-agent.ps1 on the kingdom's folder while the frozen set is in use: it would install the fixed
  set's instructions and order texts there.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\tooling.ps1 -Use fixed

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\tooling.ps1
#>
param(
    [ValidateSet('frozen', 'fixed', 'show')][string]$Use = 'show',
    [switch]$NoRestart,
    [string]$GameDir = ''
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$utf8 = New-Object System.Text.UTF8Encoding $false
$records = Join-Path $env:LOCALAPPDATA 'BannerlordAgents'
$toolingFile = Join-Path $records 'tooling.txt'
$settingsFile = Join-Path $records 'settings.txt'
$unfinished = Join-Path $records 'tooling-unfinished.txt'   # there while a copy into the game is under way, and after one that failed
$frozenDir = 'C:\BannerlordArchive\agents-tooling\frozen-0.28.1'

$sets = @{
    frozen = @{
        module    = Join-Path $frozenDir 'module-BannerlordAgents'
        warroom   = Join-Path $frozenDir 'warroom\WarRoom.exe'
        dashboard = Join-Path $frozenDir 'dashboard\Dashboard.exe'
        runs      = Join-Path $frozenDir 'runs\Runs.exe'
        what      = 'the frozen tools (module 0.28.1, war room 0.23.5) of the 200-day series'
    }
    fixed  = @{
        module    = Join-Path $repo 'build\Modules\BannerlordAgents'
        warroom   = Join-Path $repo 'src\BannerlordAgents.WarRoom\bin\Release\net8.0-windows\WarRoom.exe'
        dashboard = Join-Path $repo 'src\BannerlordAgents.Dashboard\bin\Release\net8.0-windows\Dashboard.exe'
        runs      = Join-Path $repo 'src\BannerlordAgents.Runs\bin\Release\net8.0\Runs.exe'
        what      = 'the fixed tools (this repository''s build)'
    }
}

function Find-GameDir {
    if ($GameDir) { return $GameDir }
    $props = Join-Path $repo 'GamePath.props'
    if (Test-Path $props) {
        $x = [xml](Get-Content -Raw $props)
        $d = $x.Project.PropertyGroup.BannerlordDir
        if ($d) { return [string]$d }
    }
    if ($env:BANNERLORD_DIR) { return $env:BANNERLORD_DIR }
    return 'C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord'
}

function Module-Version([string]$folder) {
    $f = Join-Path $folder 'SubModule.xml'
    if (-not (Test-Path $f)) { return '(none)' }
    $t = [System.IO.File]::ReadAllText($f, $utf8)
    if ($t -match '<Version value="([^"]+)"') { return $Matches[1] }
    return '(no version)'
}

# the module's own dll and, where there is one, the battle room's: the room can be rebuilt alone
function Dll-Hash([string]$folder) {
    $f = Join-Path $folder 'bin\Win64_Shipping_Client\BannerlordAgents.dll'
    if (-not (Test-Path $f)) { return '' }
    $room = Join-Path $folder 'BattleRoom\BattleRoom.dll'
    return (Get-FileHash -Algorithm SHA256 $f).Hash + $(if (Test-Path $room) { '+' + (Get-FileHash -Algorithm SHA256 $room).Hash })
}

function Get-Setting([string]$key) {
    if (-not (Test-Path $settingsFile)) { return '' }
    foreach ($l in [System.IO.File]::ReadAllLines($settingsFile, $utf8)) { if ($l -match ('^\s*' + [regex]::Escape($key) + '\s*=\s*(.*)$')) { return $Matches[1].Trim() } }
    return ''
}

function Set-Setting([string]$key, [string]$value) {
    $lines = [System.Collections.Generic.List[string]]::new([string[]][System.IO.File]::ReadAllLines($settingsFile, $utf8))
    $done = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match ('^\s*' + [regex]::Escape($key) + '\s*=')) { $lines[$i] = "$key = $value"; $done = $true }
    }
    if (-not $done) { $lines.Add("$key = $value") }
    [System.IO.File]::WriteAllLines($settingsFile, $lines, $utf8)
}

function Current-Set {
    if (Test-Path $toolingFile) {
        foreach ($l in [System.IO.File]::ReadAllLines($toolingFile, $utf8)) { if ($l -match '^\s*tooling\s*=\s*(frozen|fixed)\b') { return $Matches[1] } }
    }
    return ''
}

$game = Find-GameDir
$dest = Join-Path $game 'Modules\BannerlordAgents'
$installedHash = Dll-Hash $dest
$named = Current-Set
$fits = @($sets.Keys | Where-Object { $installedHash -and (Dll-Hash $sets[$_].module) -eq $installedHash })

if ($Use -eq 'show') {
    Write-Host ("In use:      {0}" -f $(if ($named) { $sets[$named].what } else { '(tooling.txt not written yet)' }))
    Write-Host ("Installed:   module {0}, {1}" -f (Module-Version $dest), $(if ($fits.Count) { 'the ' + ($fits -join ' and ') + ' set''s build' } else { 'a build of neither set' }))
    Write-Host ("War room:    {0}" -f (Get-Setting 'war_room'))
    foreach ($k in 'frozen', 'fixed') { Write-Host ("{0,-12} module {1} at {2}" -f ($k + ':'), (Module-Version $sets[$k].module), $sets[$k].module) }
    if (Test-Path $unfinished) { Write-Host "The last copy into the game did not finish: run this with -Use $(if ($named) { $named } else { 'fixed' })." -ForegroundColor Yellow }
    if ($named -and $fits -notcontains $named) { Write-Host "The installed module is not the $named set's build: run this with -Use $named." -ForegroundColor Yellow }
    exit 0
}

$set = $sets[$Use]
foreach ($k in 'module', 'warroom') {
    $p = if ($k -eq 'module') { Join-Path $set.module 'SubModule.xml' } else { $set.warroom }
    if (-not (Test-Path $p)) { Write-Host "The $Use set is incomplete: $p is missing$(if ($Use -eq 'fixed') { ' (build first: dotnet build -c Release, or scripts\deploy.ps1)' })." -ForegroundColor Red; exit 1 }
}

if ($named -eq $Use -and $fits -contains $Use -and (Get-Setting 'war_room') -eq $set.warroom -and -not (Test-Path $unfinished)) {
    Write-Host "Already in use: $($set.what)." -ForegroundColor Green
    exit 0
}

# Never while a run that did not call this is on: during its memory restarts the game is closed, and the run would go on with the other tools
. (Join-Path $PSScriptRoot 'run-on.ps1')
$on = @(Get-OtherRun)
if ($on.Count) { Write-Host "A test run is on ($($on -join ', ')): the tools stay as they are." -ForegroundColor Red; exit 2 }

# Never touch game files while the game is open. Under BLSE the game itself runs as Bannerlord.BLSE.Launcher or .Standalone.
$open = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(Bannerlord(\.Native)?|Bannerlord\.BLSE\.\w+|TaleWorlds\.MountAndBlade\.Launcher\w*)$' }
if ($open) {
    Write-Host "Bannerlord is open ($((($open.ProcessName | Sort-Object -Unique) -join ', '))). Close the game first, then switch to the $Use tools." -ForegroundColor Yellow
    exit 2
}

# the war rooms of the other set lock nothing here, but they would answer with the other set's rules: stop them all first
$agents = Join-Path $PSScriptRoot 'agents.ps1'
$running = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -in 'WarRoom.exe', 'Dashboard.exe' -or ($_.Name -eq 'Runs.exe' -and $_.CommandLine -match 'archive\s+--follow') })
if ($running.Count) { & powershell -NoProfile -ExecutionPolicy Bypass -File $agents stop | ForEach-Object { "  $_" } }

# the battle agent's own program lies in the module's folder: one still open there would lock its files (one started from elsewhere is left alone)
$rooms = @(Get-Process BattleRoom -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith("$dest\", [StringComparison]::OrdinalIgnoreCase) })
if ($rooms.Count) { $rooms | Stop-Process -Force -ErrorAction SilentlyContinue; $rooms | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue; Write-Host "Ended $($rooms.Count) battle room(s) still open in the module's folder." }

# two short tries for a file held open (robocopy's own default is a million, 30 seconds apart), then its error is shown
[System.IO.File]::WriteAllText($unfinished, "$Use since $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')`r`n", $utf8)
$said = @(robocopy $set.module $dest /MIR /R:2 /W:2 /NFL /NDL /NJH /NJS /NP)
if ($LASTEXITCODE -ge 8) {
    Write-Host "Copy failed (robocopy code $LASTEXITCODE): the module in the game is not whole. Run this again once the file is free." -ForegroundColor Red
    $said | Where-Object { $_ -match '\S' -and $_ -notmatch '^\s*Waiting ' } | ForEach-Object { ($_ -replace '^\d{4}/\d\d/\d\d \d\d:\d\d:\d\d ', '').Trim() } | Select-Object -Unique -First 12 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
    exit 1
}
$global:LASTEXITCODE = 0
Remove-Item $unfinished
Set-Setting 'war_room' $set.warroom
[System.IO.File]::WriteAllText($toolingFile, "# which set of tools is in the game (scripts\tooling.ps1): frozen for playerless test runs, fixed for games with a player`r`ntooling = $Use`r`nsince = $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')`r`n", $utf8)
$log = Join-Path $records 'runs\arms.log'
New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
[System.IO.File]::AppendAllText($log, (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + "  tooling: $(if ($named) { $named } else { '?' }) -> $Use (module $(Module-Version $dest))`r`n", $utf8)
Write-Host "Now in use: $($set.what); module $(Module-Version $dest) installed." -ForegroundColor Green

if ($running.Count -and -not $NoRestart) { & powershell -NoProfile -ExecutionPolicy Bypass -File $agents start | ForEach-Object { "  $_" } }
