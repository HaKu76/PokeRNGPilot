param([string]$Exe = (Join-Path $PSScriptRoot '..\dist\PokeRNGPilot.exe'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Exe).Path))
$library = $assembly.GetType('Library', $true)
$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public'
# Skip the form constructor, ROM scan, and all emulator/storage setup.
$instance = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($library)
$canRestart = $library.GetMethod('CanRestartDs', $flags)
$getRunning = $library.GetMethod('GetRunningDs', $flags)
$start = $library.GetMethod('StartPlannedDs', $flags)
$current = $library.GetProperty('Current', $flags)
$running = $library.GetProperty('RunningPt', $flags)

function Set-LibraryField($name, $value) {
    $library.GetField($name, $flags).SetValue($instance, $value)
}

function Assert-Restart($child, $path, $expected, $case) {
    if ($canRestart.Invoke($instance, @($child, $path)) -ne $expected) {
        throw "CanRestartDs failed for $case (expected $expected)"
    }
}

function Assert-RunningDs($path, $expected, $case) {
    $result = $getRunning.Invoke($instance, @($path))
    if (![object]::ReferenceEquals($expected, $result)) {
        throw "GetRunningDs failed for $case"
    }
}

function Assert-Session($path, $clock, $expected, $case) {
    # Only exercise the live-session branch. Never enter the actual launch path.
    if (!$running.GetValue($instance)) { throw 'Missing process surrogate' }
    if ($null -eq $clock) { Assert-RunningDs $path $expected $case }
    $result = $start.Invoke($instance, @($path, $clock, 0))
    if (![object]::ReferenceEquals($expected, $result)) {
        throw "StartPlannedDs failed for $case"
    }
}

$folder = Join-Path ([IO.Path]::GetTempPath()) ('nds-restart-' + [guid]::NewGuid().ToString('N'))
$codes = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
$variants = [Collections.Generic.List[string]]::new()
# Separate Process objects even for the same PID must not share ownership.
$owner = [Diagnostics.Process]::GetCurrentProcess()
$other = [Diagnostics.Process]::GetCurrentProcess()
[void][IO.Directory]::CreateDirectory($folder)
try {
    foreach ($code in 'IRAJ', 'IRBJ', 'IRAE', 'IPGJ', 'BPEJ') {
        $path = Join-Path $folder ($code + '.rom')
        $variants.Add($path)
        $codes.Add($path, $code)
        [IO.File]::WriteAllText($path, $code)
    }
    Set-LibraryField codes $codes
    Set-LibraryField variants $variants
    foreach ($index in 0, 3) {
        $rom = $variants[$index]
        $code = $codes[$rom]
        Set-LibraryField active $rom
        Set-LibraryField ptGame $rom
        Set-LibraryField ptCode $code
        Set-LibraryField nds $null
        Assert-RunningDs $rom $null "$code without a process"
        Set-LibraryField nds $owner
        foreach ($selected in $index, 1, 2, 4, -1) {
            Set-LibraryField sessions ($selected -eq -1)
            Set-LibraryField variantIndex $selected
            $before = $current.GetValue($instance)
            $case = "$code with " + $(if ($selected -lt 0) { 'Sessions open' } else { $codes[$before] + ' selected' })
            Assert-Restart $owner $rom $true $case
            Assert-Session $rom $null $owner $case
            Assert-Session $rom ([datetime]'2026-01-01') $null "timed relaunch while running, $case"
            Assert-Session $variants[1] $null $null "another ROM, $case"
            Assert-Session $variants[2] $null $null "another version, $case"
            Assert-Session $variants[1] ([datetime]'2026-01-01') $null "another timed session, $case"
            if ($current.GetValue($instance) -cne $before) { throw "Changed selection for $case" }
        }
        Set-LibraryField sessions $false
        Set-LibraryField variantIndex $index
        Assert-Restart $other $rom $false 'different process object'
        Assert-Restart $null $rom $false 'missing process'
        Assert-Restart $owner $variants[1] $false 'different game'
        Assert-Restart $owner $variants[2] $false 'different version'
        $codes[$rom] = 'IRAE'
        Assert-Restart $owner $rom $false 'registered code changed'
        Assert-Session $rom $null $null 'registered code changed'
        [void]$codes.Remove($rom)
        Assert-Restart $owner $rom $false 'unregistered ROM'
        Assert-Session $rom $null $null 'unregistered ROM'
        $codes.Add($rom, $code)
        [IO.File]::Delete($rom)
        Assert-Restart $owner $rom $false 'missing ROM file'
        Assert-Session $rom $null $null 'missing ROM file'
    }
    Set-LibraryField active $variants[4]
    Set-LibraryField ptGame $variants[4]
    Set-LibraryField ptCode 'BPEJ'
    Set-LibraryField variantIndex 4
    Assert-Restart $owner $variants[4] $false 'non-NDS game'
    Assert-Session $variants[4] $null $null 'non-NDS game'
    'NDS restart ownership and library selection OK'
} finally {
    $other.Dispose()
    $owner.Dispose()
    foreach ($path in $variants) { [IO.File]::Delete($path) }
    [IO.Directory]::Delete($folder)
}
