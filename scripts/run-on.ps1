# Which test run is on: the run scripts among the running programs that did not start this one. Dot-source it, then: $on = Get-OtherRun
# Between two starts of the game (a memory restart) a run is still on, though the game is closed: nothing may change its tools then.
function Get-OtherRun([object[]]$Programs = (Get-CimInstance Win32_Process -ErrorAction Stop), [int]$Me = $PID) {
    $all = @{}; $Programs | ForEach-Object { $all[[int]$_.ProcessId] = $_ }
    # the scripts this one was started by (overnight.ps1 calls arm.ps1, and that calls tooling.ps1) are the run itself
    $own = @{}; $id = $Me; while ($id -and $all.ContainsKey($id) -and -not $own.ContainsKey($id)) { $own[$id] = $true; $id = [int]$all[$id].ParentProcessId }
    @($all.Values | Where-Object { $_.Name -match '^(powershell|pwsh)\.exe$' -and $_.CommandLine -notmatch '\s-DryRun\b' -and -not $own.ContainsKey([int]$_.ProcessId) } | ForEach-Object {
        if ($_.CommandLine -match '(?:^|\s)-f(?:ile)?\s+(?:"([^"]+)"|(\S+))') { $f = if ($Matches[1]) { $Matches[1] } else { $Matches[2] }; $f = ($f -split '[\\/]')[-1]; if ($f -in 'series.ps1', 'overnight.ps1', 'autopilot.ps1') { $f } }
    } | Sort-Object -Unique)
}
