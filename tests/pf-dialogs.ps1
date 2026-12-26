param([switch]$English)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$a.GetType('UI').GetField('English',[Reflection.BindingFlags]'NonPublic,Static').SetValue($null,$English.IsPresent)
$p=[Activator]::CreateInstance($a.GetType("Pilot"))
$ctor=$a.GetType('Pilot+FieldWindow').GetConstructors($f)[0]
foreach($case in 'ChainSid','Radar','Grotto','Jirachi'){
 $id=if($case -eq 'ChainSid'){'ADAJ'}else{'IREJ'}
 $session=$a.GetType('Pilot+DsSession').GetConstructors($f)[0].Invoke(@($null,$id,"$pwd/README.md",1))
 $w=$ctor.Invoke(@($p,$false,$null,$session))
 $timer=New-Object Windows.Forms.Timer
 $timer.Interval=100
 $script:failure=$null
 $timer.Add_Tick({
  $timer.Stop()
  $dlg=[Windows.Forms.Form]::ActiveForm
  if(!$dlg -or $dlg.GetType().Name -ne 'PfDialog'){$dlg=[Windows.Forms.Application]::OpenForms|Where-Object {$_.GetType().Name -eq 'PfDialog'}|Select-Object -First 1}
  try{
   $dlg.ClientSize=New-Object Drawing.Size(650,500)
   $bar=$dlg.Controls|Where-Object {$_ -is [Windows.Forms.FlowLayoutPanel]}
   $list=$dlg.Controls|Where-Object {$_ -is [Windows.Forms.ListView]}
   if($list.Height -lt 75){throw "Short result $case $($list.Height)"}
   foreach($b in $bar.Controls){if(!$bar.ClientRectangle.Contains($b.Bounds)){throw "Outside $case"}}
   if($case -ne 'Jirachi'){
    $buttons=@()
    foreach($box in $bar.Controls){foreach($c in $box.Controls){
     if($c -is [Windows.Forms.Button]){$buttons+=$c}
     if($c -is [Windows.Forms.TextBox] -and !$c.ReadOnly){$c.Text='0'}
    }}
    $buttons[0].PerformClick()
    if(!$list.Items.Count){throw "No results $case"}
   }
  }catch{$script:failure=$_}finally{if($dlg){$dlg.Close()}}
 })
 $method=if($case -eq 'ChainSid'){'ChainSid'}elseif($case -eq 'Jirachi'){'Jirachi'}else{'BwTool'}
 $values=@()
 if($method -eq 'BwTool'){$values+=($case -eq 'Radar')}
 if($method -eq 'Jirachi'){$values+=[uint32]2438723583}
 $timer.Start()
 try{$w.GetType().GetMethod($method,$f).Invoke($w,$values)}finally{$timer.Dispose();$w.Dispose()}
 if($script:failure){throw $script:failure}
 "$case OK"
}
$p.Dispose()
