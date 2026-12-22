param([string]$Exe="build/Nds/PokeRNGPilot.exe")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$t=$a.GetType("Pilot")
$p=[Activator]::CreateInstance($t)
function Set-PilotField($name,$value){$t.GetField($name,$f).SetValue($p,$value)}
Set-PilotField loaded $true
Set-PilotField nativeAdvances ([uint32]888)
Set-PilotField emeraldOrigin ([uint32]0x766d)
$data=$t.GetField('data',$f).GetValue($p)
$data[0]=[Convert]::ToUInt32("F20A6E45",16)
$data[1]=123
foreach($family in 'AXV','AXP','BPE','BPR','BPG'){
 foreach($lang in 'J','E','D','F','I','S'){
  $id=$family+$lang
  Set-PilotField romCode $id
  $t.GetMethod('BuildStarter',$f).Invoke($p,$null)
  $w=$t.GetField('starterWindow',$f).GetValue($p)
  try{
   $w.Controls['ReadSeed'].Checked=$true
   $first=$w.Controls['InitialAdvances']
   if($w.Controls['Seed'].Text -ne '0000766D' -or $first.Value -ne 888){throw "$id wrong seed or advances"}
   $first.Value=321
   $t.GetField('refreshSeed',$f).GetValue($p).Invoke()
   if($first.Value -ne 321){throw "$id manual advance overwritten"}
  }finally{$w.Dispose()}
 }
}
$p.Dispose()
"30 GBA generator seed checks OK"
