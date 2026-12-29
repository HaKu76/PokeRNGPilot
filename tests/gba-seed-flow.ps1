param([switch]$English)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$env:PATH="$pwd/build/Nds;$pwd/dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$a.GetType("UI").GetField("English",[Reflection.BindingFlags]"NonPublic,Static").SetValue($null,$English.IsPresent)
$t=$a.GetType("Pilot")
foreach($code in 'BPGJ','BPRJ','AXVJ','AXPJ','BPEJ'){
$p=[Activator]::CreateInstance($t)
function Read-Prop($name){$t.GetField($name,$f).GetValue($p)}
function Set-Prop($name,$value){$t.GetField($name,$f).SetValue($p,$value)}
Set-Prop native ([Diagnostics.Process]::GetCurrentProcess())
Set-Prop loaded $true

 Set-Prop romCode $code
 $t.GetMethod("OpenStarter",$f).Invoke($p,@())
 $w=Read-Prop staticTools
 $form=Read-Prop starterWindow
 $w.Opacity=$form.Opacity=0
 $rail=$w.Controls|Where-Object {$_.GetType().Name -eq 'StepRail'}
 $tabs=@($form.Controls|Where-Object {$_ -is [Windows.Forms.RadioButton]})
 if($tabs.Count -ne 2){throw "tabs $($tabs.Count)"}
 $gen=$tabs|Where-Object {$_.Text -in "生成器","Generator"}
 $search=$tabs|Where-Object {$_ -ne $gen}
 $gen.Checked=$true
 function Check-Step($expected){if($rail.AccessibleName -notlike "$expected *"){throw "$code expected $expected got $($rail.AccessibleName)"}}
 Check-Step '1/3'
 (Read-Prop guideStep).Invoke(1)
 Check-Step '2/3'
 $search.Checked=$true
 if($code -eq 'BPEJ'){Check-Step '1/3'}else{Check-Step '1/4'}
 $gen.Checked=$true
 Check-Step '1/3'
 (Read-Prop guideStep).Invoke(2)
 Check-Step '3/3'
 $form.Dispose()
 $w.Dispose()
 $type=$a.GetType('Pilot+FieldWindow')
 $wild=$type.GetConstructors($f)[0].Invoke(@($p,$false,$null,$null))
 $rail=$type.GetField('rail',$f).GetValue($wild)
 Check-Step '1/3'
 $buttons=@($wild.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton'}|Sort-Object Left)
 if($buttons.Count -ne 2){throw "missing wild tabs"}
 $click=[Windows.Forms.Button].GetMethod('OnClick',$f)
 $click.Invoke($buttons[1],@([EventArgs]::Empty))
 Check-Step '1/4'
 if($code -eq 'BPEJ'){
  $paint=$type.GetField('wildPainting',$f).GetValue($wild)
  if(!$paint.Checked){throw 'Wild painting should default on'}
  $paint.Checked=$false
  Check-Step '1/3'
  $paint.Checked=$true
  Check-Step '1/4'
 }
 $click.Invoke($buttons[0],@([EventArgs]::Empty))
 Check-Step '1/3'
 $type.GetField('Steps',$f).GetValue($wild).Dispose()
 $wild.Dispose()
 $p.Dispose()
 Write-Output "$code OK"
}
