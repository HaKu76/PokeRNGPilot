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
foreach($code in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ','GC6J','GXXJ','ADAJ','APAJ','CPUJ','IPKJ','IPGJ','IRBJ','IRAJ','IREJ','IRDJ','EKJJ','EK2J','ECRJ','ECLJ','BNDJ','BNEJ','A2AJ','A2BJ'){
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
  $open=$t.GetMethod('OpenDex',$f)
  foreach($kind in 'P','M','A'){
   foreach($id in 0,1){
    $open.Invoke($p,@($kind,$id))
    $hostPanel=$t.GetField('dexPanel',$f).GetValue($p)
    if($hostPanel.Controls.Count -lt 5){throw 'dex navigation missing'}
    $hostPanel.Dispose()
   }
  }
  $book=$t.GetField('book',$f).GetValue($p)
  $dex=$book.GetType().GetField('pokemon',$f).GetValue($book)
  $slots=$book.GetType().GetField('slot',$f).GetValue($book)
  foreach($num in $dex.Keys){
   if(!$slots.ContainsKey($num) -or !$dex[$num][5]){throw "$code missing dex entry $num"}
  }
  if($code -match '^(AXV|AXP|BPE|BPR|BPG|ADA|APA|CPU|IPK|IPG|IRB|IRA|IRE|IRD)'){
   $routes=$t.GetField('routes',$f).GetValue($p)
   if(!$routes.Count){throw "$code missing routes"}
   foreach($id in 0,1,$routes.Count){
    $open.Invoke($p,@('R',[int]$id))
    $t.GetField('dexPanel',$f).GetValue($p).Dispose()
   }
  }
  $show=$t.GetMethod('ShowOptions',$f)
  $click=[Windows.Forms.Control].GetMethod('OnClick',$f)
  foreach($tab in 0,1,2,3){
   $show.Invoke($p,@([int]$tab))
   $pane=$t.GetField('optionsPanel',$f).GetValue($p)
   if(!$pane -or $pane.Controls.Count -ne 7){throw "$code options layout"}
   $t.GetField('iconSet',$f).SetValue($p,5)
   $click.Invoke($pane.Controls[1],@([EventArgs]::Empty))
   if($t.GetField('iconSet',$f).GetValue($p) -ne 0){throw 'Cancel did not restore settings'}
  }
  $show.Invoke($p,@(0))
  $pane=$t.GetField('optionsPanel',$f).GetValue($p)
  $t.GetField('iconSet',$f).SetValue($p,5)
  $click.Invoke($pane.Controls[2],@([EventArgs]::Empty))
  $other=[Activator]::CreateInstance($t,@($code))
  try{
   if($t.GetField('iconSet',$f).GetValue($other) -ne 5){throw 'settings missing'}
  }finally{$other.Dispose()}
  $image=New-Object Drawing.Bitmap(64,64)
  $graphics=[Drawing.Graphics]::FromImage($image)
  try{
   foreach($style in 1,2,3,4,5,6){
    $t.GetField('iconSet',$f).SetValue($p,[int]$style)
    if(!$t.GetMethod('DrawPortrait',$f).Invoke($p,@($graphics,1,0,0,40,$true))){throw "portrait $style"}
   }
   if($code -eq 'A2AJ' -and $t.GetMethod('DrawPortrait',$f).Invoke($p,@($graphics,807,0,0,40,$false))){throw 'unexpected portrait'}
  }finally{$graphics.Dispose();$image.Dispose()}
  "$code OK"
 }finally{$p.Dispose()}
}
