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
function Check-DexApply($w,$wanted,$expectedCount,$choice){
 $type=$w.GetType()
 $party=$type.GetField('cubeParty',$f).GetValue($w)
 if(!$party){$party=$p.GetType().GetField('team',$f).GetValue($p)}
 $panel=$party.GetType()
 $panel.GetMethod('OpenDex',$f).Invoke($party,@('P',[int]$wanted))
 $hostPanel=$panel.GetField('dexPanel',$f).GetValue($party)
 try{
  [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($hostPanel.Controls.Find('SpeciesEncounters',$true)[0],@([EventArgs]::Empty))
  $actions=$hostPanel.Controls.Find('DexApply',$true)
  if($actions.Count -lt $expectedCount -or ($expectedCount -eq 0 -and $actions.Count)){throw "Dex actions $id $wanted $($actions.Count)"}
  if(!$expectedCount){return}
  $click=[Windows.Forms.Control].GetMethod('OnClick',$f)
  $type.GetField('Working',$f).SetValue($w,$true)
  try{$click.Invoke($actions[$choice],@([EventArgs]::Empty))}finally{$type.GetField('Working',$f).SetValue($w,$false)}
  if($hostPanel.IsDisposed){throw "Dex changed during automation $id"}
  $click.Invoke($actions[$choice],@([EventArgs]::Empty))
  if(!$hostPanel.IsDisposed){throw "Dex action failed $id $wanted"}
  $index=$type.GetField('species',$f).GetValue($w).SelectedIndex
  if($index -lt 0 -or $type.GetField('dex',$f).GetValue($w)[$index] -ne $wanted){throw "Dex species $id $wanted"}
  if($wanted -eq 273 -and $type.GetField('templates',$f).GetValue($w)[$index] -ne 13+$choice){throw "Seedot template $choice"}
 }finally{$hostPanel.Dispose()}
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
  $window=$ctor.Invoke(@($p,($mode -eq 2),$null,$d))
  if($mode -eq 1){
   $panel=$a.GetType('Pilot+TeamPanel')
   $staticFlags=[Reflection.BindingFlags]'Static,Public,NonPublic'
   $lookup=$panel.GetMethod('LookupNds',$staticFlags)
   $group=$id.Substring(0,3)
   $conditions=@{}
   $seenMethods=@{}
   $rows=$panel.GetMethod('WildRows',$staticFlags).Invoke($null,@($group))
   foreach($line in $rows){
    if($line[0] -ne 'W'){continue}
    $parts=$line[2].Split(':')
    $key=$parts[0]+'-'+$parts[2]
    if($seenMethods.ContainsKey($key)){continue}
    $seenMethods[$key]=1
    $wanted=[int]$line[3]
    foreach($result in $lookup.Invoke($null,@($group,$wanted,1))){
     $v=$result.Tag
     if($v[0] -ne [int]$parts[0] -or $v[3] -ne [int]$parts[2] -or $v[1] -ne [int]$line[1]){continue}
     if(!$window.GetType().GetMethod('ApplyLookup',$f).Invoke($window,(,$v))){throw "Apply $id $key"}
     $q=$window.GetType().GetMethod('DsQuery',$f).Invoke($window,@())
     if($q[2] -ne $v[0] -or $q[11] -ne $v[2] -or $q[13] -ne $v[3]){throw "Conditions $id $key"}
     $conditions[$key]=1
     Check-Page $window
     break
    }
   }
   if(!$conditions.Count -or $conditions.Count -ne $seenMethods.Count){throw "Missing lookup method $id"}
   Check-DexApply $window $wanted 1 0
   Write-Host "$id lookup settings $($conditions.Count)"
  }
  Check-Modes $window
 }
}
foreach($id in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ'){
 $p.GetType().GetField('romCode',$f).SetValue($p,$id)
 foreach($mode in $true,$false){
  $window=$ctor.Invoke(@($p,$mode,$null,$null))
  if(!$mode){
   $team=[Activator]::CreateInstance($a.GetType('Pilot+TeamPanel'),@($id))
   $p.GetType().GetField('team',$f).SetValue($p,$team)
   $p.GetType().GetField('field',$f).SetValue($p,$window)
   $steps=$window.GetType().GetField('Steps',$f).GetValue($window)
   $p.GetType().GetMethod('FollowTracker',$f).Invoke($p,@($steps))
   $team.GetType().GetMethod('ReadRoutes',$f).Invoke($team,@())
   $mapped=0
   $selectGba=$window.GetType().GetMethod('GbaSelection',$f)
   foreach($area in $team.GetType().GetField('routes',$f).GetValue($team)){
    foreach($row in $area.GetType().GetField('entries',$f).GetValue($area)){
     if($row[0] -ne 'W' -or $row.Length -lt 8){continue}
     $v=$selectGba.Invoke($window,(,$row))
     if(!$v -or $v[4] -ne [int]$row[3]){throw "GBA route $id $row"}
     $mapped++
    }
   }
   if($mapped -lt 600){throw "GBA coverage $id $mapped"}
   Write-Host "$id mapped $mapped"
   if($id -in 'BPEJ','AXVJ','AXPJ'){
    foreach($choice in 0..2){
     Check-DexApply $window 349 3 $choice
     if(!$window.GetType().GetField('feebas',$f).GetValue($window).Checked){throw "Fishing tile $id"}
    }
   }else{Check-DexApply $window 19 1 0}
   $p.GetType().GetField('team',$f).SetValue($p,$null)
   $p.GetType().GetField('field',$f).SetValue($p,$null)
  }
  Check-Modes $window
 }
 $p.GetType().GetMethod('BuildStarter',$f).Invoke($p,$null)
 $w=$p.GetType().GetField('starterWindow',$f).GetValue($p)
 $staticHost=$p.GetType().GetField('staticTools',$f).GetValue($p)
 $team=[Activator]::CreateInstance($a.GetType('Pilot+TeamPanel'),@($id))
 $p.GetType().GetField('team',$f).SetValue($p,$team)
 $p.GetType().GetMethod('FollowTracker',$f).Invoke($p,@($staticHost))
 $panel=$team.GetType()
 $panel.GetMethod('ReadRoutes',$f).Invoke($team,@())
 $seen=@{}
 $mappedStatic=0
 $excluded=@{AXVJ=261;AXPJ=261;BPEJ=263;BPRJ=105;BPGJ=105}[$id]
 foreach($route in $panel.GetField('routes',$f).GetValue($team)){
  foreach($record in $route.GetType().GetField('entries',$f).GetValue($route)){
   if($record[0] -ne 'W' -or $record[2] -ne 'Static' -or $seen[$record[3]]){continue}
   $seen[$record[3]]=1
   $panel.GetMethod('OpenDex',$f).Invoke($team,@('P',[int]$record[3]))
   $hostPanel=$panel.GetField('dexPanel',$f).GetValue($team)
   try{
    $click=[Windows.Forms.Control].GetMethod('OnClick',$f)
    $click.Invoke($hostPanel.Controls.Find('SpeciesEncounters',$true)[0],@([EventArgs]::Empty))
    $actions=$hostPanel.Controls.Find('DexApply',$true)
    if([int]$record[3] -eq $excluded){
     if($actions.Count){throw "Unexpected static template $id $record"}
     continue
    }
    # Snorlax has separate encounter rows on Routes 12 and 16.
    $expectedActions=if($record[3] -eq "143"){2}else{1}
    if($actions.Count -ne $expectedActions){throw "Missing or ambiguous static template $id $record"}
    $busyField=$p.GetType().GetField('starterActive',$f)
    $busyField.SetValue($p,$true)
    try{$click.Invoke($actions[0],@([EventArgs]::Empty))}finally{$busyField.SetValue($p,$false)}
    if($hostPanel.IsDisposed){throw "Static busy $id"}
    $click.Invoke($actions[0],@([EventArgs]::Empty))
    $chosen=$w.Controls['Species'].SelectedItem
    $national=(Get-Content assets/ironmon/species.txt)[$chosen.Species-1].Split()[0]
    if(!$hostPanel.IsDisposed -or $national -ne $record[3] -or $chosen.Source -ne 2 -or !$chosen.Name.EndsWith('Lv.'+$record[4])){throw "Static mismatch $id $record"}
    $mappedStatic++
   }finally{$hostPanel.Dispose()}
  }
 }
 Write-Host "$id static $mappedStatic"
 if(!$seen["$excluded"] -or $mappedStatic -ne @{AXVJ=6;AXPJ=6;BPEJ=12;BPRJ=9;BPGJ=9}[$id]){throw "Static coverage $id"}
 $p.GetType().GetField('team',$f).SetValue($p,$null)
 $team.Dispose()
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
foreach($id in 'GC6J','GC6E','GXXJ'){
 foreach($spot in $false,$true){
  if($spot -and $id -in 'GC6J','GC6E'){continue}
  $cube=[Activator]::CreateInstance($a.GetType('Pilot+CubeSession'))
  $cube.GetType().GetField('Code',$f).SetValue($cube,$id)
  $cube.GetType().GetField('Spot',$f).SetValue($cube,$spot)
  $window=$ctor.Invoke(@($p,$false,$cube,$null))
  $type=$window.GetType()
  if(!$spot){
   $category=$type.GetField('terrain',$f).GetValue($window)
   $species=$type.GetField('species',$f).GetValue($window)
   if($type.GetField("count",$f).GetValue($window).Value -ne 1000000){throw "GC range $id"}
   $counts=if($id -eq 'GC6J'){@(48,1,8,20,19,2,8,3)}elseif($id -eq 'GC6E'){@(48,1,8,20,19,2,8)}else{@(21,1,69)}
   foreach($i in (0..($counts.Count-1))+@(0)){
    $category.SelectedIndex=$i
    if($id -in 'GC6J','GC6E'){
     $dexIds=$type.GetField('dex',$f).GetValue($window)
     $expected=@{3='156,185,190,192,198,205,206,207,214,215,217,221,225,227,234,235,237,241,244,245';4='153,156,159,162,164,166,168,176,180,188,195,200,210,211,218,243,307,329,333';5='193,223';6='213,226,229,248,296,357,359,376';7='175,179,212'}
     if($dexIds -contains 156){
      $species.SelectedIndex=[array]::IndexOf([int[]]$dexIds,156)
      $roomStarter=$type.GetField('returnStarter',$f)
      $detect=$type.GetMethod('StarterForRoom',[Reflection.BindingFlags]'Static,NonPublic')
      $previous=0
      foreach($sample in @('69 159','- 159','914 159','132 156','- 156','3 0','69 159','15 0')){
       $room,$expectedStarter=$sample.Split(' ')
       $previous=$detect.Invoke($null,@([string[]]@("location $room"),$previous))
       if($previous -ne [int]$expectedStarter){throw "GC menu room $sample"}
      }
      foreach($sample in @('68 1 -1','69 0 0','132 1 -1','914 1 -1','3 0 0')){
       $room,$flag,$expectedStarter=$sample.Split(' ')
       $snapshot=[string[]]@("0 0 0 GC6J 0 0 0 0 0 0 0 0 0 0 0 0 0 $flag","location $room")
       $previous=$detect.Invoke($null,@($snapshot,$previous))
       if($previous -ne [int]$expectedStarter){throw "GC progress $sample"}
      }
      $roomStarter.SetValue($window,156)
      if(!$type.GetProperty('StillQuilava',$f).GetValue($window)){throw "GC rematch $i"}
      $roomStarter.SetValue($window,0)
      if($i -ne 3 -and $type.GetProperty('StillQuilava',$f).GetValue($window)){throw "GC story $i"}
     }
     if($i -ge 3){
      if($i -eq 3 -and (@($dexIds | Where-Object {$_ -notin 179,175,212}) -join ',') -ne '156,206,185,237,244,245,207,215,221,234,190,198,205,192,225,214,227,241,235,217'){throw 'GC story order'}
      if((@($dexIds | Sort-Object) -join ',') -ne $expected[$i]){throw "GC group $i"}
      for($j=0;$j -lt $dexIds.Count;$j++){
       $species.SelectedIndex=$j
       $type.GetMethod("LayoutSteps",$f).Invoke($window,@())
       if($dexIds[$j] -in 217,235){
        $range=$type.GetField('count',$f).GetValue($window)
        if($range.Maximum -ne 10000000 -or ($dexIds[$j] -eq 217 -and $range.Value -ne 2000000)){throw "GC hideout range $i $j"}
        if($type.GetProperty('HideoutWalk',$f).GetValue($window) -ne ($i -eq 3)){throw "GC hideout route $i $j"}
       }
       if($i -eq 7 -and $type.GetField("count",$f).GetValue($window).Maximum -ne 10000000){throw "GC e-Reader range"}
       if($i -in 3,7){
        $hint=$type.GetField('guide',$f).GetValue($window).Text
        if($hint -notmatch 'Highlight Pok\u00e9mon|\u5149\u6807'){throw "GC menu hint $j"}
       }
       $picture=$type.GetField('scent',$f).GetValue($window).Image
       if($picture -and $picture.Width/$picture.Height -gt 1.4){throw "GC widescreen guide $i $j"}
       if(!$type.GetField("scent",$f).GetValue($window).Image){throw "GC guide $i $j"}
       $native=$type.GetProperty('CubeCategory' ,$f).GetValue($window)
       if($native -ne [int]($dexIds[$j] -in 175,179,198,207,212,214,217,296)){throw "GC template $i $j"}
      }
     }
    }
    if($species.Items.Count -ne $counts[$i] -or ($species.Items -match '#[0-9]')){throw "GC species list $id $i"}
    if($i -eq 1 -and $type.GetField('dex',$f).GetValue($window)[0] -ne 385){throw "Channel $id"}
   }
   if($id -in 'GC6J','GC6E' -and $type.GetField('nextBird',$f).GetValue($window).Parent -ne $type.GetField('Steps',$f).GetValue($window)){throw 'Swablu automation panel'}
  }
  $factory=$type.GetMethod('CreateLookup',[Reflection.BindingFlags]'Static,NonPublic')
  $form=$factory.Invoke($null,@($window,$id.Substring(0,3),$window))
  try{
   $picker=$form.Controls['LookupSpecies']
   $resultList=$form.Controls['LookupResults']
   $null=$resultList.Handle
   $set=if($spot){@(27,207,328,187,231,283,41,304,194)}elseif($id -in 'GC6J','GC6E'){@(197,196,296,250)}else{@(133,149,363,273,152)}
   foreach($wanted in $set){
    $picker.SelectedIndex=$wanted-1
    [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($form.AcceptButton,@([EventArgs]::Empty))
    if(!$form.Controls['LookupApply'].Enabled){throw "GC action disabled $id $wanted"}
    $n=if($wanted -eq 273){3}else{1}
    if($resultList.Items.Count -ne $n){throw "GC lookup $id $wanted count $($resultList.Items.Count)"}
    foreach($result in $resultList.Items){
     $v=$result.Tag
     if(!$v -or !$type.GetMethod('ApplyLookup',$f).Invoke($window,(,$v))){throw "GC select $id $wanted"}
     $index=$type.GetField('species',$f).GetValue($window).SelectedIndex
     if($type.GetField('dex',$f).GetValue($window)[$index] -ne $wanted){throw "GC species $wanted"}
     if(!$spot -and $type.GetField('templates',$f).GetValue($window)[$index] -ne $v[1]){throw "GC template $wanted"}
     Check-Page $window
    }
   }
   if($id -eq 'GXXJ'){
    $picker.SelectedIndex=if($spot){148}else{26}
    [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($form.AcceptButton,@([EventArgs]::Empty))
    if($form.Controls['LookupApply'].Enabled -or !$resultList.Items.Count -or $resultList.Items[0].Tag){throw "GC wrong mode"}
   }
   $noTemplate=if($id -in 'GC6J','GC6E'){@(311)}else{@(239,307,213,246)}
   foreach($wanted in $noTemplate){
    $picker.SelectedIndex=$wanted-1
    [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($form.AcceptButton,@([EventArgs]::Empty))
    if($form.Controls['LookupApply'].Enabled -or !$resultList.Items.Count -or ($English -and $form.Controls['LookupApply'].Text -ne 'Reference only')){throw "GC unsupported $id $wanted"}
   }
   $picker.SelectedIndex=$set[0]-1
   [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($form.AcceptButton,@([EventArgs]::Empty))
   [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($form.Controls['LookupApply'],@([EventArgs]::Empty))
   $index=$type.GetField('species',$f).GetValue($window).SelectedIndex
   if($type.GetField('dex',$f).GetValue($window)[$index] -ne $set[0]){throw "GC action $id"}
  }finally{$form.Dispose()}
  if($spot){Check-DexApply $window 194 1 0;Check-DexApply $window 149 0 0}
  elseif($id -in 'GC6J','GC6E'){Check-DexApply $window 296 1 0;Check-DexApply $window 311 0 0}
  else{foreach($choice in 0..2){Check-DexApply $window 273 3 $choice}}
  Check-Modes $window
 }
}
if($script:clipped.Count){$script:clipped.GetEnumerator()|ForEach-Object {"$($_.Value) $($_.Key)"};throw "Clipped text"}
"$script:count layouts OK"
