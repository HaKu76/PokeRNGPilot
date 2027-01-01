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
$egg = $PartySlot -eq 6 -and $env:PRP_LAB_EGG -eq '1' -and (Split-Path $RunDirectory -Leaf) -like 'bw2-bridge-*'
if ($PartySlot -in 4,5 -and (Split-Path $RunDirectory -Leaf) -like 'bw2-office-*' -and (Test-Path -LiteralPath (Join-Path $RunDirectory 'egg-probe'))) { $egg = $true }
$slots = $readerType.GetMethod('Nds', $flags).Invoke($reader, @($bytes, $egg))
$state = [object[]]@($bytes, [uint64]0, [int]0)
if (!$readerType.GetMethod('InitialSeed', $flags).Invoke($reader, $state)) { throw 'Initial Seed unavailable' }
$observed=@{
    initial = $state[1].ToString('X16')
    frame = $state[2]
    seed = $slots[0]
    trainer = [uint32]$slots[1]
    party = $slots[$PartySlot + 1]
}
if ($Code -match '^IR[ED]' -and (Split-Path $RunDirectory -Leaf) -match '^bw2-(road|museum|office)-' -and (Test-Path -LiteralPath "$RunDirectory/position-probe")) {
    $profile = (Get-Content "$root/assets/ironmon/nds.txt" | Where-Object { $_.StartsWith("$Code ") }) -split ' '
    $team = [int]$profile[2] - 0x2000000
    $observed.map = [BitConverter]::ToUInt16($bytes, $team+0x6fc)
    $observed.actor = @(
        # On large routes the live player record can follow a longer actor list.
        for ($at=0x1d000; $at -lt 0x27000; $at+=4) {
            if ([BitConverter]::ToUInt16($bytes,$team+$at+8) -eq 255 -and [BitConverter]::ToUInt32($bytes,$team+$at+44) -eq [uint32]::MaxValue) {
                "$at " + ((8,10,12,14,24,60,62,64 | ForEach-Object { [BitConverter]::ToUInt16($bytes,$team+$at+$_) }) -join ' ')
            }
        }
    )
}
$observed | ConvertTo-Json -Compress
