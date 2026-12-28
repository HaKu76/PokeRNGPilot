$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$assembly = [Reflection.Assembly]::LoadFile((Resolve-Path "$PSScriptRoot/../build/Nds/PokeRNGPilot.exe").Path)
$type = $assembly.GetType('Pilot+FocusGroup', $true)
$group = [Activator]::CreateInstance($type, $true)
$needsSync = $type.GetMethod('NeedsSync', [Reflection.BindingFlags]'Instance,NonPublic')
function Assert-WindowGroup([IntPtr]$game, [IntPtr]$current, [IntPtr[]]$members, [bool]$expected) {
    $actual = $needsSync.Invoke($group, @($game, $current, $members))
    if ($actual -ne $expected) { throw "Unexpected sync for game $game, foreground $current, tools $members" }
}
Assert-WindowGroup 1 1 @(0,0) $true
Assert-WindowGroup 1 1 @(2,0) $true
Assert-WindowGroup 1 1 @(2,3) $true
Assert-WindowGroup 1 1 @(2,3) $false
Assert-WindowGroup 1 2 @(2,3) $true
Assert-WindowGroup 1 3 @(2,3) $true
Assert-WindowGroup 1 1 @(2,3) $true
Assert-WindowGroup 1 9 @(2,3) $false
Assert-WindowGroup 1 1 @(2,3) $true
Assert-WindowGroup 1 1 @(4,3) $true
Assert-WindowGroup 1 1 @(4,0) $true
Assert-WindowGroup 1 0 @(4,0) $false
Assert-WindowGroup 1 4 @(4,0) $true
Assert-WindowGroup 5 4 @(4,0) $true
Assert-WindowGroup 0 4 @(4,0) $false
'Window group transitions OK'
