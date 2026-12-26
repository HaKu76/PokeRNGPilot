param([switch]$English)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd/build/Nds;$pwd/dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$a.GetType("UI").GetField("English",[Reflection.BindingFlags]"NonPublic,Static").SetValue($null,$English.IsPresent)
$p=[Activator]::CreateInstance($a.GetType('Pilot'))
function FieldValue($name){$w.GetType().GetField($name,$f).GetValue($w)}
function CalculateRows(){ $w.GetType().GetMethod("Generate",$f).Invoke($w,@()) }
function Check-FilterLayout {
 $panel=FieldValue filter
 $original=$panel.Font
 $buttons=$panel.GetType().GetField("modes",$f).GetValue($panel)
 foreach($scale in 1,1.25,1.5){
  $font=[Drawing.Font]::new($original.FontFamily,[single]($original.Size*$scale))
  $panel.Font=$font
  $panel.PerformLayout()
  foreach($b in $buttons){
   if($b.Width -lt $b.GetPreferredSize([Drawing.Size]::Empty).Width -or $b.Right+5 -gt $panel.Editor.Left){throw "$id $scale clipped $($b.Text)"}
  }
  if($panel.Editor.Width -lt 75){throw "$id editor too narrow"}
  $panel.Font=$original
  $font.Dispose()
 }
}
foreach($id in 'BPEJ','BPRE','BPGJ'){
 $p.GetType().GetField('romCode',$f).SetValue($p,$id)
 $w=$a.GetType('Pilot+Calculator').GetConstructors($f)[0].Invoke(@($p))
 $w.Width=390
 Check-FilterLayout
 $filter=FieldValue filter
 $filter.Set(0,"0`r`n1`r`n2`r`n3`r`n00000")
 CalculateRows
 $g=FieldValue grid
 if($g.RowCount -ne 400000){throw "$id count $($g.RowCount)"}
 $r=FieldValue rows
 foreach($i in 0..3){if(($r[300000*$i+1] -band 65535) -ne $i){throw "bad TID"}}
 $filter.Set(2,"0/$($r[1] -shr 16)`r`n1/$($r[300001] -shr 16)")
 CalculateRows
 if($g.RowCount -lt 2){throw "TID/SID"}
 $pairs=FieldValue rows
 for($i=0;$i -lt $g.RowCount;$i++){if($pairs[3*$i+1] -notin @($r[1],$r[300001])){throw 'cross pair'}}
 foreach($mode in 1,3,4){
  $key=@{1="$($r[1] -shr 16)";3=$r[1].ToString("X8");4="$($r[2])"}
  $filter.Set($mode,$key[$mode])
  CalculateRows
  if(!$g.RowCount -or (FieldValue rows)[1] -ne $r[1]){throw "mode $mode"}
 }
 $filter.Set(0,'0 1 2 3')
 CalculateRows
 if($g.RowCount){throw 'spaces accepted'}
 $filter.Set(0,'65536')
 CalculateRows
 if($g.RowCount){throw "range"}
 $w.Dispose()
 Write-Output "$id OK"
}
foreach($id in 'AXVJ','AXPE','GC6J','GXXE'){
 $w=$a.GetType('Pilot+PairWindow').GetConstructors($f)[0].Invoke(@($p,$id,'test',$null,$null))
 Check-FilterLayout
 (FieldValue filter).Set(0,"0`r`n1`r`n2`r`n3")
 (FieldValue count).Value=100000
 $w.GetType().GetMethod("Generate",$f).Invoke($w,@($false))
 $g=FieldValue grid
 $r=FieldValue rows
 if(!$g.RowCount){throw "$id empty"}
 for($i=0;$i -lt $g.RowCount;$i++){if(($r[3*$i+1] -band 65535) -gt 3){throw "unexpected TID"}}
 $w.Dispose()
 Write-Output "$id OK"
}
$w=$a.GetType('Pilot+DsIds').GetConstructors($f)[0].Invoke(@($null,'IRAJ',$p.Icon,$null,$null,$null))
(FieldValue initial).Checked=$true
(FieldValue seed).Text='12345678'
(FieldValue count).Value=100
$m=$w.GetType().GetMethod('FindIds',$f)
$m.Invoke($w,@())
$g=FieldValue grid
$keys=@($g.Items[0].SubItems[1].Text,$g.Items[1].SubItems[1].Text)
(FieldValue ft).Checked=$true
(FieldValue tid).Text=$keys -join "`r`n"
$m.Invoke($w,@())
if($g.Items.Count -lt 2){throw 'NDS filter'}
foreach($item in $g.Items){if($keys -notcontains $item.SubItems[1].Text){throw 'NDS TID mismatch'}}
$w.Dispose()
Write-Output 'IRAJ OK'
