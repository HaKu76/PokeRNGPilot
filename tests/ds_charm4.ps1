param([string]$Exe = "$PSScriptRoot\..\build\Release\PokeRNGPilot.exe")
$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$ids = $assembly.GetType('Pilot+DsIds', $true)
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$match = $ids.GetMethod('CharmMatch',$flags)
$bases = $ids.GetField('charmBase',$flags).GetValue($null)
if (($bases -join ',') -ne '0,50,75,150,200') { throw 'Unexpected Cute Charm gender buffers' }
# Compare the TSV shortcut against the Gen 4 per-PID shiny condition.
foreach ($start in $bases) {
    foreach ($xor in (0..255 + 256 + 65535)) {
        $tid = 59476
        $pair = [uint32](($tid -bxor $xor) * 65536L + $tid)
        $any = $false
        foreach ($nature in 0..24) {
            $expected = (($start + $nature) -bxor $xor) -lt 8
            if ($match.Invoke($null,@($pair,[int]$start,[int]$nature)) -ne $expected) {
                throw "Mismatch at buffer $start, nature $nature, XOR $xor"
            }
            $any = $any -or $expected
        }
        if ($match.Invoke($null,@($pair,[int]$start,-1)) -ne $any) { throw "Any nature mismatch at $start / $xor" }
    }
}
'Cute Charm group checks passed'
