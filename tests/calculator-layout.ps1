param([switch]$English)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$a.GetType('UI').GetField('English',[Reflection.BindingFlags]'NonPublic,Static').SetValue($null,$English.IsPresent)
$p=[Activator]::CreateInstance($a.GetType("Pilot"))
$vis=[Windows.Forms.Control].GetMethod("GetState",$f)
$script:count=0
$script:clipped=@{}
function Check-Page($w){
 $cc=@($w.Controls|Where-Object {$vis.Invoke($_,@(2))})
 foreach($item in $cc){
  if(($item -is [Windows.Forms.Label] -or $item -is [Windows.Forms.CheckBox]) -and $item.Text -and !$item.Text.Contains([char]10)){
   $need=$item.GetPreferredSize([Drawing.Size]::Empty)
   if($need.Width+4 -gt $item.Width -or $need.Height -gt $item.Height){
    $script:clipped["$($item.Text)  $($item.Size) requires $need"]=$id
   }
  }
  if($item.Left -lt 0 -or $item.Right -gt $w.ClientSize.Width -or $item.Bottom -gt $w.ClientSize.Height){throw "$id $($item.Text) outside $($item.Bounds)"}
 }
 for($i=0;$i -lt $cc.Count;$i++){for($j=0;$j -lt $i;$j++){
  $b1=$cc[$i];$b2=$cc[$j];$z=[Drawing.Rectangle]::Intersect($b1.Bounds,$b2.Bounds)
  if($z.Width -gt 3 -and $z.Height -gt 3){throw "$id $mode $($b1.Name) $($b1.Text) $($b2.Name) $($b2.Text) $z"}
 }}
 $script:count++
}
function Check-Modes($w){
 try{
  Check-Page $w
  foreach($b in $w.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton'}){
   $b.GetType().GetMethod("OnClick",$f).Invoke($b,@([EventArgs]::Empty))
   Check-Page $w
  }
 }finally{$w.Dispose()}
}
$ctor=$a.GetType('Pilot+FieldWindow').GetConstructors($f)[0]
foreach($id in 'IRBJ','IRAJ','IREJ','IRDJ','ADAJ','APAJ','IPKJ','IPGJ','CPUJ'){
 foreach($mode in 0,1,2){
  $d=$a.GetType('Pilot+DsSession').GetConstructors($f)[0].Invoke(@($null,$id,"$pwd\README.md",[int]$mode))
  Check-Modes ($ctor.Invoke(@($p,($mode -eq 2),$null,$d)))
 }
}
foreach($id in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ'){
 $p.GetType().GetField('romCode',$f).SetValue($p,$id)
 foreach($mode in $true,$false){Check-Modes ($ctor.Invoke(@($p,$mode,$null,$null)))}
 $p.GetType().GetMethod('BuildStarter',$f).Invoke($p,$null)
 $w=$p.GetType().GetField('starterWindow',$f).GetValue($p)
 foreach($width in 590,718,920){
  $w.Width=$width
  foreach($tab in $w.Controls|Where-Object {$_ -is [Windows.Forms.RadioButton]}){
   $tab.Checked=$true
   $category=$w.Controls['Category']
   for($i=0;$i -lt $category.Items.Count;$i++){
    $category.SelectedIndex=$i
    Check-Page $w
   }
  }
 }
 $w.Dispose()
}
foreach($id in 'GC6J','GXXJ'){
 foreach($spot in $false,$true){
  if($spot -and $id -eq 'GC6J'){continue}
  $cube=[Activator]::CreateInstance($a.GetType('Pilot+CubeSession'))
  $cube.GetType().GetField('Code',$f).SetValue($cube,$id)
  $cube.GetType().GetField('Spot',$f).SetValue($cube,$spot)
  Check-Modes ($ctor.Invoke(@($p,$false,$cube,$null)))
 }
}
if($script:clipped.Count){$script:clipped.GetEnumerator()|ForEach-Object {"$($_.Value) $($_.Key)"};throw "Clipped text"}
"$script:count layouts OK"
