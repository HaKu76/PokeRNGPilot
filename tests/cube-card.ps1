param(
 [Parameter(Mandatory=$true)][string]$Gci,
 [Parameter(Mandatory=$true)][uint16]$Tid,
 [Parameter(Mandatory=$true)][uint16]$Sid,
 [string]$Game='GC6J',
 [string]$Exe='build/Nds/PokeRNGPilot.exe'
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$reader=$a.GetType('Pilot+FieldWindow').GetMethod('CardTrainer',$flags)
$bytes=[IO.File]::ReadAllBytes((Resolve-Path $Gci).Path)
$expected=[uint32]$Sid*65536+$Tid
if($reader.Invoke($null,@($bytes,$Game)) -ne $expected){throw 'Incorrect TID/SID'}
if($null -ne $reader.Invoke($null,@($bytes,'XXXX'))){throw 'Wrong game accepted'}
# Corrupt only in-memory copies, including all three rotating save slots.
foreach($offset in @(12,164,122879)){
 $copy=$bytes.Clone()
 for($slot=0;$slot -lt 3;$slot++){
  $i=0x6040+$slot*0x1e000+$offset
  $copy[$i]=$copy[$i] -bxor 1
 }
 if($null -ne $reader.Invoke($null,@($copy,$Game))){throw "Corrupt GCI accepted at $offset"}
}
'Colosseum GCI OK'
