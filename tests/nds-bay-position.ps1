# Build RouteBay with tests/nds-static-route.ps1 -BuildOnly -RunnerName RouteBay.
# Exercise the actual reader against an isolated byte array, never emulator RAM.
$ErrorActionPreference='Stop'
[Environment]::CurrentDirectory=$PWD.Path
$assembly=[Reflection.Assembly]::LoadFile((Resolve-Path build/nds-lab/RouteBay.exe).Path)
$type=$assembly.GetType('PartyReader',$true)
$flags=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$read=$type.GetMethod('FieldPosition5',$flags)
$profiles=@(Get-Content assets/ironmon/nds.txt | Where-Object {$_ -match '^IR[DE][JODFIS] '})
if($profiles.Count -ne 12){throw 'Unexpected B2/W2 profiles'}
foreach($profile in $profiles){
 $parts=$profile.Split(' ')
 $code=$parts[0]
 $reader=[Activator]::CreateInstance($type,$flags,$null,@($code),$null)
 $team=[int]$parts[2]-0x2000000
 $ram=[byte[]]::new($team+0x22000)
 $actor=$team+130232
 $ram[$actor+8]=255
 [BitConverter]::GetBytes([uint32]::MaxValue).CopyTo($ram,$actor+44)
 function Test-BayPosition($expected,$model,$map=240,$face=0,$x=777,$y=309,$level=40){
  [BitConverter]::GetBytes([uint16]$map).CopyTo($ram,$team+0x6fc)
  $ram[$actor+12]=$model
  $ram[$actor+24]=$face
  [BitConverter]::GetBytes([uint16]$x).CopyTo($ram,$actor+60)
  [BitConverter]::GetBytes([uint16]$y).CopyTo($ram,$actor+64)
  $found=$read.Invoke($reader,@($ram,593,$level))
  if($found -ne $expected){throw "$code model $model map $map face $face tile $x/$y level $level"}
 }
 foreach($model in 233,242){
  Test-BayPosition 1 $model
  Test-BayPosition 0 $model -map 515
  Test-BayPosition 0 $model -face 1 -y 307
  Test-BayPosition 0 $model -x 778
  Test-BayPosition 0 $model -level 39
 }
 Test-BayPosition 0 231
 Test-BayPosition 0 240
}
Write-Output '12 bay profiles verified'
