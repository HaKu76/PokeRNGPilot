param([switch]$English,[switch]$AllGba,[string]$Exe='build/Nds/PokeRNGPilot.exe')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$sf=[Reflection.BindingFlags]"Static,NonPublic"
$a.GetType("UI").GetField("English",$sf).SetValue($null,$English.IsPresent)
$t=$a.GetType("Pilot")
$cases=foreach($prefix in 'BPE','AXV','AXP','BPR','BPG'){
 if(!$AllGba -and $prefix -ne 'BPE'){continue}
 foreach($language in 'J','E','D','S','F','I'){
  $limit=if($language -ne 'E' -or $prefix -eq 'BPE'){0}elseif($prefix -like 'AX*'){2}else{1}
  foreach($rev in 0..$limit){"$prefix$language$rev"}
 }
}
foreach($case in $cases){
$romCode=$case.Substring(0,4)
$revision=[int]$case.Substring(4)
$emerald=$romCode.StartsWith('BPE')
$rs=$romCode.StartsWith('AX')
$p=[Activator]::CreateInstance($t)
$t.GetField('romCode',$f).SetValue($p,$romCode)
$t.GetField('romRevision',$f).SetValue($p,$revision)
$library=$a.GetType('Library')
$gameLibrary=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($library)
$library.GetField('pilot',$f).SetValue($gameLibrary,$p)
$rom="fixture.gba"
$codes=[Collections.Generic.Dictionary[string,string]]::new()
$codes.Add($rom,$romCode)
$library.GetField('codes',$f).SetValue($gameLibrary,$codes)
$t.GetField('Home',$f).SetValue($p,$gameLibrary)
$t.GetField('staticPath',$f).SetValue($p,$rom)
$t.GetMethod('BuildStarter' ,$f).Invoke($p,$null)
$w=$t.GetField('starterWindow',$f).GetValue($p)
$w.Opacity=0;$w.ShowInTaskbar=$false;$w.Show()
$grid=$w.Controls|Where-Object {$_ -is [Windows.Forms.ListView]}

try {
 $w.Width=$w.MinimumSize.Width
 $tools=$t.GetField('staticTools',$f).GetValue($p)
 $tools.Opacity=0;$tools.ShowInTaskbar=$false;$tools.Show()
 $paint=$tools.Controls.Find('UsePainting',$true)[0]
 $cat=$w.Controls["Category"]
 $mon=$w.Controls["Species"]
 $seen=@{}
 $offset=$t.GetField("offsetField",$f).GetValue($p)
 foreach($c in 0..($cat.Items.Count-1)){
  $cat.SelectedIndex=$c
  foreach($s in 0..($mon.Items.Count-1)){
   $mon.SelectedIndex=$s
   $file=$t.GetMethod("GuideFile",$sf).Invoke($null,@($romCode,$mon.SelectedItem))
   $id=[IO.Path]::GetFileNameWithoutExtension($file)
   $item=$mon.SelectedItem
   $entry="$($item.Source)-$($item.Species)-$($item.Site)"
   if(!(Test-Path $file) -or $seen[$entry]){throw "Missing or duplicate $file $entry"}
   $seen[$entry]=$true
   if($offset.Text -notmatch '^[1-9][0-9]*$'){throw "Missing offset $id"}
   $expectedTrigger=[int]($id -eq '2-250' -or ($emerald -and $id -in '2-404','2-405'))
   if($w.Controls["Trigger"].SelectedIndex -ne $expectedTrigger){throw "Wrong key $romCode $id"}
   if(!$emerald){
    if($paint -and $paint.Visible){throw "Unexpected painting $case $id"}
    $value=2
    if($rs){
     if($id -in '2-404','2-405'){$value=654}
     if($id -eq '2-407'){$value=404}
     if($id -eq '2-408'){$value=431}
     if($id -match '^2-40[123]$'){$value=56}
     if($id -eq '2-406' -or $id -match '^2-10[01]'){$value=3}
     if($id -like '2-317*'){$value=if($id -eq '2-317'){146}else{143}}
     if($id -match '^1-3'){$value=if($romCode.EndsWith('J')){164}else{166}}
    }else{
     if($id -in '1-106','1-107'){$value=5}
     if($id -in '1-133','2-101','2-101-2','2-144','2-145','2-146'){$value=3}
     if($id -eq '2-97'){$value=85}
     if($id -eq '2-249'){$value=275}
     if($id -eq '2-250'){$value=377}
     if($id -eq '2-410'){$value=500}
    }
    if([int]$offset.Text -ne $value){throw "Wrong offset $case $entry $($offset.Text) expected $value"}
    continue
   }
   $t.GetField("latestGbaReport",$f).SetValue($p,$null)
   $species=[int]($id.Split('-')[1])
   $painting=$t.GetMethod("PaintingAvailable",$f).Invoke($p,@($species))
   if($id -like '3-*'){continue}
   if($id -in '1-277','1-280','1-283','1-385','2-317'){
    if($painting){throw "Unexpected painting $romCode $id"}
    continue
   }
   if(!$painting){throw "Missing painting $romCode $id"}
   if($id -in '1-360','1-388','1-390','1-398'){
    if(!$t.GetProperty("HasPaintingRoute",$f).GetValue($p)){throw "Missing gift route $romCode $id"}
    continue
   }
   $site=1
   if($id -match '^2-(100|101)-([23])$'){$site=[int]$Matches[2]}
   if($id -match '^2-317-(119|120)-([1-5])$'){$site=[int]$Matches[2]+2*[int]($Matches[1] -eq '120')}
   $route=$species*10+$site
   foreach($available in $false,$true){
    $report=if(!$available){"travel 0"}elseif($species -eq 100){"voltorb-ready $site"}else{"travel $route"}
    $t.GetField("latestGbaReport",$f).SetValue($p,[string[]]@($report))
    if($t.GetProperty("HasPaintingRoute",$f).GetValue($p) -ne $available){throw "Wrong route $romCode $id $available"}
   }
  }
 }
 $expected=if($emerald){39}elseif($rs){28}else{32}
 if($seen.Count -ne $expected){throw "$case count $($seen.Count)"}
 "$case $expected targets OK"
}finally{$tools.Dispose();$w.Dispose();$p.Dispose()}
}
