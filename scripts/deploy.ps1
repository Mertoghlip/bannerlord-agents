<#
.SYNOPSIS
  Builds Bannerlord Agents and installs it into the game's Modules folder.

.DESCRIPTION
  Refuses to do anything while Bannerlord or its launcher is open: game files are never changed while the
  game is running. The game folder comes from -GameDir, else GamePath.props, else the BANNERLORD_DIR
  environment variable, else Steam's default folder. Only Modules\BannerlordAgents is written; nothing
  else in the game is touched. The module stays switched off in the launcher until you tick it.
  Since Dec 7 this build is the fixed set of tools: it goes in through scripts\tooling.ps1 -Use fixed, which also names its
  war room in settings.txt and writes tooling.txt (autopilot.ps1 puts in the set it is given before a run: fixed unless -Tools frozen).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\deploy.ps1
#>
param(
    [string]$GameDir = '',
    [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$moduleId = 'BannerlordAgents'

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

$game = Find-GameDir
if (-not (Test-Path (Join-Path $game 'bin\Win64_Shipping_Client\TaleWorlds.Library.dll'))) {
    Write-Host "Bannerlord was not found at '$game'. Set it in GamePath.props or pass -GameDir." -ForegroundColor Red
    exit 1
}

# Never touch game files while the game is open. Under BLSE the game itself runs as Bannerlord.BLSE.Launcher.
$open = Get-Process -ErrorAction SilentlyContinue | Where-Object {
    $_.ProcessName -match '^(Bannerlord(\.Native)?|Bannerlord\.BLSE\.\w+|TaleWorlds\.MountAndBlade\.Launcher\w*)$'
}
if ($open) {
    $names = ($open.ProcessName | Sort-Object -Unique) -join ', '
    Write-Host "Bannerlord is open ($names). Close the game first, then run this again." -ForegroundColor Yellow
    exit 2
}

if (-not $NoBuild) {
    # the module, the freeze probe (staged into the module's probe folder) and the smoke test
    dotnet build (Join-Path $repo 'BannerlordAgents.sln') -c Release -nologo -v minimal
    if ($LASTEXITCODE -ne 0) { Write-Host 'Build failed; nothing installed.' -ForegroundColor Red; exit $LASTEXITCODE }
    dotnet build-server shutdown | Out-Null   # leftover build servers hold about 2 GB
    & (Join-Path $repo 'tests\SmokeTest\bin\Release\SmokeTest.exe') | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'The smoke test failed; nothing installed. Run tests\SmokeTest\bin\Release\SmokeTest.exe to see which check.' -ForegroundColor Red
        exit 1
    }
    Write-Host 'Smoke test: all checks passed.' -ForegroundColor Green
    # the war room's memory (docs/MEMORY.md), checked without calling Claude
    & (Join-Path $repo 'src\BannerlordAgents.WarRoom\bin\Release\net8.0-windows\WarRoom.exe') selftest | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Host "The war room's self-test failed; nothing installed. Run WarRoom.exe selftest to see which check." -ForegroundColor Red
        exit 1
    }
    Write-Host "War room self-test: all checks passed." -ForegroundColor Green
    # the dashboard's way-finder, crossing atlas, map picture and log (docs/DASHBOARD.md, docs/ROUTES.md), on made-up data
    & (Join-Path $repo 'src\BannerlordAgents.Dashboard\bin\Release\net8.0-windows\Dashboard.exe') selftest | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Host "The dashboard's self-test failed; nothing installed. Run Dashboard.exe selftest to see which check." -ForegroundColor Red
        exit 1
    }
    Write-Host "Dashboard self-test: all checks passed." -ForegroundColor Green
}

$stage = Join-Path $repo "build\Modules\$moduleId"
if (-not (Test-Path (Join-Path $stage 'SubModule.xml'))) {
    Write-Host "Nothing staged at $stage. Build first." -ForegroundColor Red
    exit 1
}
$dest = Join-Path $game "Modules\$moduleId"

# Dec 7: this build is the fixed set of tools; scripts\tooling.ps1 mirrors it into the game, names its war room in settings.txt
# and notes the set in use (autopilot.ps1 puts in the set it is given before each run: fixed unless -Tools frozen)
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'tooling.ps1') -Use fixed -NoRestart -GameDir $game | ForEach-Object { "  $_" }
if ($LASTEXITCODE -ne 0) { Write-Host "Not installed (see above)." -ForegroundColor Red; exit $LASTEXITCODE }

Write-Host "Installed $moduleId into $dest" -ForegroundColor Green
Write-Host 'It stays off in the launcher until you tick it: below your usual mods for the recorder and the first tests,'
Write-Host 'or in the experiment module list for measured runs (docs/PLAN.md, decision 2).'
