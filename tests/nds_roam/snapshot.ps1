param(
    [Parameter(Mandatory)][int]$GameId,
    [Parameter(Mandatory)][ValidatePattern('^IR[AB][JODFIS]$')][string]$Code,
    [Parameter(Mandatory)][string]$RunDirectory
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$directory = (Resolve-Path -LiteralPath $RunDirectory).Path
if ((Split-Path -Parent $directory) -ne "$root\build\nds-lab\black-roam" -or
    (Split-Path -Leaf $directory) -notlike "$Code-*") { throw 'Not a Route 7 test directory' }
$game = Get-Process -Id $GameId
if ($game.Path -ne "$directory\melonDS.exe" -or $game.HasExited) { throw 'Lost the test instance' }

$assembly = [Reflection.Assembly]::LoadFile("$root\dist\PokeRNGPilot.exe")
$flags = [Reflection.BindingFlags]'NonPublic,Instance,Public'
$type = $assembly.GetType('PlatinumRam', $true)
$ram = $type.GetConstructors($flags)[0].Invoke(@($game.psobject.BaseObject, $Code))
$bytes = [byte[]]::new(4194304)
if (!$type.GetMethod('Snapshot', $flags).Invoke($ram, (,$bytes))) { throw 'Snapshot failed' }
$type = $assembly.GetType('PartyReader', $true)
$reader = $type.GetConstructors($flags)[0].Invoke((,$Code))
$slots = $type.GetMethod('Nds', $flags).Invoke($reader, @($bytes,$false))
$state = [object[]]@($bytes, [uint64]0, [int]0)
if (!$type.GetMethod('InitialSeed', $flags).Invoke($reader, $state)) { $state[2] = -1 }
$profile = Get-Content "$root\assets\ironmon\nds.txt" | Where-Object { $_.StartsWith("$Code ") }
$team = [int]($profile.Split(' ')[2]) - 0x2000000
$slot = if ($Code.StartsWith('IRB')) { $team+0x8d10 } else { $team+0x8cfc }
@{
    initial = $state[1].ToString('X16')
    frame = $state[2]
    seed = $slots[0]
    trainer = [uint32]$slots[1]
    team = @(2..7 | ForEach-Object { ($slots[$_] -split ' ')[0] })
    roam = @($type.GetMethod('NdsPanel', $flags).Invoke($reader, @($bytes,$slots)) | Where-Object { $_ -like 'roam*' })
    event = [BitConverter]::ToUInt16($bytes,$team+0x7478)
    spot = [BitConverter]::ToUInt16($bytes,$team+0x1af58)
    raw = [BitConverter]::ToString($bytes,$slot,20)
    other = [BitConverter]::ToString($bytes,2*$team+0x8d10+0x8cfc-$slot,20)
    slot = ($slot+0x2000000).ToString('X8')
} | ConvertTo-Json -Compress
