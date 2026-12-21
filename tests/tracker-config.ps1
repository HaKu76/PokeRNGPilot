$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$pilot=$a.GetType('Pilot')
$flags=[Reflection.BindingFlags]'Static,NonPublic,Public'
$tmp=Join-Path $env:TEMP ([guid]::NewGuid().ToString())
New-Item -Type Directory "$tmp/user/config" | Out-Null
$pilot.GetField('root',$flags).SetValue($null,$tmp)
$ini="$tmp/user/config/qt-config.ini"
Set-Content -Encoding Ascii $ini @('[UI]','Shortcuts\Main%20Window\Capture%20Screenshot\KeySeq\default=true','Shortcuts\Main%20Window\Capture%20Screenshot\KeySeq=Ctrl+P','[Core]','unchanged=1')
foreach($key in 'F12','F9'){
 if($key -ne 'F12'){Set-Content -Encoding Ascii "$tmp/screenshot.txt" $key}
 $pilot.GetMethod('ApplyAzaharScreenshot',$flags).Invoke($null,@("$tmp"))
 $pilot.GetMethod('ApplyDolphinKeyboard',$flags).Invoke($null,@("$tmp/gc",$true))
 $lines=Get-Content $ini
 if($lines -notcontains "Shortcuts\Main%20Window\Capture%20Screenshot\KeySeq=$key" -or $lines -notcontains 'Shortcuts\Main%20Window\Capture%20Screenshot\KeySeq\default=false' -or $lines[-1] -ne 'unchanged=1'){throw 'Azahar'}
 if((Get-Content "$tmp/gc/Config/Hotkeys.ini") -notcontains ('General/Take Screenshot = '+[char]96+$key+[char]96)){throw 'Dolphin'}
}
'Shortcuts OK'
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
foreach($code in 'BPEJ','IRBJ','GC6J','EKJJ','BNDJ'){
 $p=[Activator]::CreateInstance($t,@($code))
 try{
  $t.GetField('recordRoot',$f).SetValue($p,"$tmp/$code")
  $defense=$t.GetMethod('DefenseMultiplier',$f)
  if($defense.Invoke($p,@(4,26,2.0)) -ne 0 -or $defense.Invoke($p,@(14,47,2.0)) -ne 1){throw 'ability'}
  $switch=$t.GetMethod('SwitchLog',$f)
  $switch.Invoke($p,@('one'))
  $mon=New-Object long[] 30
  $mon[0]=1;$mon[1]=123;$mon[2]=5;$mon[12]=1;$mon[29]=123
  foreach($i in 1,2){$t.GetMethod('Observe',$f).Invoke($p,@($mon.PSObject.BaseObject,$true))}
  $switch.Invoke($p,@('two'))
  $records=$t.GetField('records',$f).GetValue($p)
  if($records.Count -ne 0){throw 'isolation'}
  $switch.Invoke($p,@('one'))
  if($records.Count -ne 1 -or @(Get-Content "$tmp/$code/one.tsv").Count -ne 1){throw 'restore'}
  if(!$t.GetMethod('IsShiny',$f).Invoke($p,(,$records['1-0000007B']))){throw 'shiny'}
  "$code OK"
 }finally{$p.Dispose()}
}
