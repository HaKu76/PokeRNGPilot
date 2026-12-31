param(
    [Parameter(Mandatory)][int]$GameId,
    [Parameter(Mandatory)][ValidatePattern('^IR[ABDE][DJFISO]$')][string]$Code,
    [Parameter(Mandatory)][string]$RunDirectory,
    # Slot 7 reads the opponent in PartyReader's output.
    [ValidateRange(1,7)][int]$PartySlot = 1
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$exe = Join-Path (Resolve-Path -LiteralPath $RunDirectory).Path 'melonDS.exe'
$game = Get-Process -Id $GameId
if ($game.Path -ne $exe -or $game.HasExited) { throw "Lost the isolated test process" }

# Exercise the desktop party decoder. No game data is written.
$assembly = [Reflection.Assembly]::LoadFile("$root\dist\PokeRNGPilot.exe")
$flags = [Reflection.BindingFlags]'NonPublic,Instance,Public'
$ramType = $assembly.GetType('PlatinumRam', $true)
$ram = $ramType.GetConstructors($flags)[0].Invoke(@($game.psobject.BaseObject, $Code))
$bytes = [byte[]]::new(4194304)
if (!$ramType.GetMethod('Snapshot', $flags).Invoke($ram, (,$bytes))) { throw 'Snapshot failed' }
$readerType = $assembly.GetType('PartyReader', $true)
$reader = $readerType.GetConstructors($flags)[0].Invoke((,$Code))
$slots = $readerType.GetMethod('Nds', $flags).Invoke($reader, @($bytes, $false))
$state = [object[]]@($bytes, [uint64]0, [int]0)
if (!$readerType.GetMethod('InitialSeed', $flags).Invoke($reader, $state)) { throw 'Initial Seed unavailable' }
@{
    initial = $state[1].ToString('X16')
    frame = $state[2]
    seed = $slots[0]
    trainer = [uint32]$slots[1]
    party = $slots[$PartySlot + 1]
} | ConvertTo-Json -Compress
