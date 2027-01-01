# ./tests/nds-static-route.ps1 -BuildOnly -RunnerName RouteIv5
# Replay observed Gen 5 gifts and starters through the application's IV hint.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/..").Path
$previousPath = $env:PATH
try {
    $native=python -B "$PSScriptRoot/nds_lab_storage.py" --native
    if($LASTEXITCODE -or !$native){throw 'Missing NDS lab runtime'}
    $env:PATH = "$native;$previousPath"
    $app = [Reflection.Assembly]::LoadFile("$root/build/nds-lab/RouteIv5.exe")
    $method = $app.GetType('Pilot+FieldWindow', $true).GetMethod('MatchingIvFrame5', [Reflection.BindingFlags]'Static,NonPublic')
    $routes = Get-Content -LiteralPath "$root/tests/nds-routes.json" -Encoding utf8 -Raw | ConvertFrom-Json
    $count = 0
    $nonzero = 0
    foreach ($prop in $routes.PSObject.Properties) {
        if ($prop.Name -notmatch '^IR([ABDE])[JODFIS]/static-[01]-([012])-(\d+)-\d+$') { continue }
        $row = $prop.Value
        if ($row.iv_frame -ge 32) { continue }
        $query = [uint32[]]::new(47)
        $query[0] = 5 + 'BAED'.IndexOf($Matches[1])
        $query[2] = $Matches[2]
        $query[3] = $Matches[3]
        $query[4] = [Convert]::ToUInt32($row.initial_seed.Substring(8),16)
        $query[42] = [Convert]::ToUInt32($row.initial_seed.Substring(0,8),16)
        $query[7] = $row.tid + 65536L * $row.sid
        $query[45] = $row.memory_link + 2 * $row.shiny_charm + 1280
        # Exclude practically all spreads and deliberately set a different IV frame.
        $query[8] = 1
        $query[10] = 1
        $query[40] = $row.iv_frame + 1
        $original = $query -join ','
        $values = @($query, [uint32]$row.pid_advances, [Convert]::ToUInt32($row.pid,16), [int]$row.party_ivs)
        $match = $method.Invoke($null,$values)
        if ($match -ne $row.iv_frame) { throw "$($prop.Name) IV mismatch $match / $($row.iv_frame)" }
        if ($match -ne 0) { $nonzero++ }
        $values[2] = [uint32]($values[2] -bxor 1)
        if ($method.Invoke($null,$values) -ne -1) { throw "Wrong PID accepted: $($prop.Name)" }
        if (($query -join ',') -ne $original) { throw "Changed input: $($prop.Name)" }
        $count++
    }
    if (!$count -or !$nonzero) { throw 'Need both starter and nonzero IV evidence' }
    "Verified $count real pickups ($nonzero nonzero IV frames), $count wrong PIDs and unchanged filters"
} finally {
    $env:PATH = $previousPath
}
