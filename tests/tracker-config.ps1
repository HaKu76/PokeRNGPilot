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
$lib=$a.GetType('Library')
$hostPanel=New-Object Windows.Forms.Panel
$wildButton=New-Object Windows.Forms.Button
$eggButton=New-Object Windows.Forms.Button
try{
 $hostPanel.Controls.AddRange([Windows.Forms.Control[]]@($wildButton,$eggButton))
 foreach($mode in 'GBA','NDS','XD','Other','GBA'){
  $hostPanel.Visible=$false
  $lib.GetMethod('ConfigureFieldActions',$flags).Invoke($null,@($wildButton.PSObject.BaseObject,$eggButton.PSObject.BaseObject,($mode -eq 'GBA'),($mode -eq 'NDS'),($mode -eq 'XD')))
  $hostPanel.Visible=$true
  if($wildButton.Visible -ne ($mode -ne 'Other') -or $eggButton.Visible -ne ($mode -in 'GBA','NDS')){throw "Startup buttons $mode"}
  if($eggButton.Visible -and $eggButton.Top-$wildButton.Top -ne 45){throw "Field rows $mode"}
 }
}finally{$hostPanel.Dispose()}
'Library startup OK'
foreach($code in 'BPEJ','BPRE','IRBJ','CPUJ'){
 $platform=if($code.StartsWith('B')){'GBA'}else{'NDS'}
 foreach($kind in 'saves','states','screenshots'){
  $folder=$lib.GetMethod('GameFolder',$flags).Invoke($null,@($kind,$code))
  if($folder -ne (Join-Path ([AppDomain]::CurrentDomain.BaseDirectory) "$kind\$platform")){throw "Storage $code $folder"}
 }
}
$battery=$lib.GetMethod('Battery',$flags)
foreach($code in 'BPEJ','IRBJ'){
 $platform=if($code -eq 'BPEJ'){'GBA'}else{'NDS'}
 $path=$battery.Invoke($null,@("roms\demo.rev1.rom",$code))
 if($path -ne (Join-Path ([AppDomain]::CurrentDomain.BaseDirectory) "saves\$platform\demo.rev1.sav")){throw "Battery $path"}
}
'Storage paths OK'
foreach($gc in $true,$false){
 $source="$tmp/shots-$gc"
 $dest="$tmp/archived-$gc"
 $name=if($gc){'GC6J01_2026-12-21_12-00-00.png'}else{'Game_21.12.26_12.00.00.7.png'}
 New-Item -ItemType Directory $source,$dest | Out-Null
 $watch=$lib.GetMethod('WatchShots',$flags).Invoke($null,@($source,$dest,'GC6J',$gc))
 try{
  $image=New-Object Drawing.Bitmap 4,4
  try{
   $image.Save("$source/other.png",[Drawing.Imaging.ImageFormat]::Png)
   $image.Save("$source/$name",[Drawing.Imaging.ImageFormat]::Png)
  }finally{$image.Dispose()}
  for($i=0;$i -lt 50 -and !(Test-Path "$dest/$name");$i++){Start-Sleep -Milliseconds 100}
  if((Test-Path "$dest/other.png") -or !(Test-Path "$dest/$name") -or (Get-FileHash "$dest/$name").Hash -ne (Get-FileHash "$source/$name").Hash){throw "Screenshot archive $gc"}
 }finally{$watch.Dispose()}
}
'Screenshot archive OK'
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
foreach($code in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ','GC6J','GXXJ','ADAJ','APAJ','CPUJ','IPKJ','IPGJ','IRBJ','IRAJ','IREJ','IRDJ','EKJJ','EK2J','ECRJ','ECLJ','BNDJ','BNEJ','A2AJ','A2BJ'){
 $p=[Activator]::CreateInstance($t,@($code))
 try{
  $t.GetField('recordRoot',$f).SetValue($p,"$tmp/$code")
  if($code -match '^(AX|BP)'){
   $read=$t.GetMethod('ReadCounters',$f)
   $counts=$t.GetField('gameCounters',$f)
   $read.Invoke($p,@('stats 1 2 3 4 5 6 7 8 9 10 11 12'))
   $reset=$t.GetMethod('ResetSteps',$f)
   $steps=$t.GetProperty('Steps',$f)
   $reset.Invoke($p,@())
   if($steps.GetValue($p) -ne 0){throw 'step reset'}
   $reset.Invoke($p,@())
   if($steps.GetValue($p) -ne 2){throw 'step total'}
   if($counts.GetValue($p)[11] -ne 12){throw 'game counters'}
   $t.GetMethod('ShowCounters',$f).Invoke($p,@())
   $view=$t.GetField('counterPanel',$f).GetValue($p)
   $read.Invoke($p,@('stats 2 3'))
   if($null -ne $counts.GetValue($p)){throw 'stale counters'}
   $view.Dispose()
  }
  $header=$t.GetMethod('LearnHeader',$f)
  $header.Invoke($p,@(1,1))
  if($t.GetField('upcoming',$f).GetValue($p) -le 1){throw "No next move $code"}
  $header.Invoke($p,@(1,100))
  if($t.GetField('upcoming',$f).GetValue($p) -ne 0){throw "Max level moves $code"}
  $exp=$t.GetMethod('Experience',$f)
  $caseMon=New-Object long[] 32
  $caseMon[0]=1;$caseMon[2]=5;$caseMon[31]=135
  $values=@($caseMon.PSObject.BaseObject,[long]0)
  if($exp.Invoke($p,$values) -ne 0 -or $values[1] -ne 44){throw "EXP $code"}
  $caseMon[31]=157
  if($exp.Invoke($p,$values) -ne 50){throw "EXP half $code"}
  $caseMon[2]=100;$caseMon[31]=1059860
  if($exp.Invoke($p,$values) -ne 100 -or $values[1] -ne 0){throw "EXP max $code"}
  $power=$t.GetMethod('MovePower',$f)
  $sample=New-Object long[] 31
  $sample[0]=1;$sample[4]=48;$sample[10]=1;$sample[13]=1;$sample[30]=255
  foreach($case in @(@(175,'200'),@(179,'200'),@(284,'3'),@(323,'3'),@(216,'102'),@(218,'1'),@(376,'200'))){
   if($power.Invoke($p,@($case[0],$sample.PSObject.BaseObject,0,'0')) -ne $case[1]){throw "move $case"}
  }
  if($code -match '^(AX|BP|ADA|APA|CPU|IPK|IPG|IR.)'){
   $conditionReader=$t.GetMethod('Status',$f)
   $statusMon=New-Object long[] 33
   $statusMon[10]=10
   $rawCodes=if($code.StartsWith('IR')){0,1,2,3,4,5}else{0,64,7,32,16,128}
   foreach($statusIndex in 0..5){
    $statusMon[32]=$rawCodes[$statusIndex]
    if($conditionReader.Invoke($p,(,$statusMon.PSObject.BaseObject)) -ne $statusIndex){throw "status $code $statusIndex"}
   }
   $statusMon[10]=0
   if($conditionReader.Invoke($p,(,$statusMon.PSObject.BaseObject)) -ne 6){throw "faint $code"}
  }
  $sample[3]=1073741823
  $expected=if($code -match '^(EK|EC|BN|A2)'){'60'}else{'70'}
  if($power.Invoke($p,@(237,$sample.PSObject.BaseObject,0,'0')) -ne $expected){throw "hidden power $code"}
  $weight=$t.GetMethod('WeightPower',$flags)
  foreach($case in @(@(67,0,99,'20'),@(447,0,100,'40'),@(447,0,2000,'120'),@(484,500,100,'120'),@(535,499,100,'100'))){
   if($weight.Invoke($null,@($case[0],$case[1],$case[2])) -ne $case[3]){throw "weight $case"}
  }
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
  $change=$t.GetMethod('ChangeMark',$f)
  $change.Invoke($p,@(1,0))
  $change.Invoke($p,@(1,5))
  $t.GetMethod('ToggleBookmark',$f).Invoke($p,@(1))
  $switch.Invoke($p,@('two'))
  $t.GetMethod('ReadRecords',$f).Invoke($p,@("$tmp/$code/one.tsv",$true))
  $switch.Invoke($p,@('one'))
  if(!$t.GetField('bookmarks',$f).GetValue($p).Contains(1)){throw 'bookmark missing'}
  $marks=$t.GetField('marks',$f).GetValue($p)
  if($marks[1][0] -ne '+' -or $marks[1][5] -ne '+'){throw 'marks missing'}
  $t.GetMethod('ShowRankings',$f).Invoke($p,$null)
  $ranking=$t.GetField('optionsPanel',$f).GetValue($p)
  $ranking.Size=New-Object Drawing.Size 328,234
  $arrows=@($ranking.Controls|Where-Object Text -eq ([string][char]0x203a)|Sort-Object Top)
  $rankLink=$ranking.Controls|Where-Object Text -like '#*'
  foreach($category in 0..5){
   if($rankLink.Text -notlike '#1 *'){throw "ranking reset $code"}
   $arrows[1].PerformClick()
   if($rankLink.Text -notlike '#2 *'){throw "ranking next $code"}
   $bmp=New-Object Drawing.Bitmap 328,234
   try{$ranking.DrawToBitmap($bmp,(New-Object Drawing.Rectangle 0,0,328,234))}finally{$bmp.Dispose()}
   $arrows[0].PerformClick()
  }
  $rankLink.PerformClick()
  $t.GetField('dexPanel',$f).GetValue($p).Dispose()
  $ranking.Dispose()
  $t.GetMethod('ShowScores',$f).Invoke($p,$null)
  $score=$t.GetField('optionsPanel',$f).GetValue($p)
  $grid=$score.Controls|Where-Object {$_ -is [Windows.Forms.DataGridView]}
  if($grid.Rows.Count -ne 1 -or $grid.Columns.Count -ne 6){throw 'score sheet'}
  $score.Dispose()
  $correct=$t.GetMethod('CorrectMark',$flags)
  foreach($sample in @(@([char]'+',1,37,45,$true),@([char]'+',1,74,44,$false),@([char]'+',1,55,60,$true),@([char]'+',4,47,45,$true),@([char]'=',2,0,141,$false))){
   if($correct.Invoke($null,$sample[0..3]) -ne $sample[4]){throw 'incorrect marking grade'}
  }
  $open=$t.GetMethod('OpenDex',$f)
  foreach($kind in 'P','M','A'){
   foreach($id in 0,1){
    $open.Invoke($p,@($kind,$id))
    $hostPanel=$t.GetField('dexPanel',$f).GetValue($p)
    if($hostPanel.Controls.Count -lt 5){throw 'dex navigation missing'}
    if($kind -eq 'P' -and $id -eq 1){
     $toggle=$hostPanel.Controls.Find('StatRankToggle',$true)[0]
     $cell=$hostPanel.Controls.Find('StatCell0',$true)[0]
     $original=$cell.Text
     $toggle.PerformClick()
     if($cell.Text -notmatch '#[1-9]'){throw "Rank toggle $code"}
     $toggle.PerformClick()
     if($original -ne $cell.Text){throw "Restore stats $code"}
    }
    $hostPanel.Dispose()
   }
  }
  $book=$t.GetField('book',$f).GetValue($p)
  $dex=$book.GetType().GetField('pokemon',$f).GetValue($book)
  $slots=$book.GetType().GetField('slot',$f).GetValue($book)
  if($code -in 'BPEJ','ADAJ','IPKJ','IRBJ'){
   $import=$t.GetMethod('LoadBaseStats',$f)
   $file="$tmp/$code.log"
   $gameName=if($code -eq 'IRBJ'){'Black'}elseif($code -eq 'ADAJ'){'Diamond'}elseif($code -eq 'IPKJ'){'HeartGold'}else{'Emerald'}
   $lines=@('--Pokemon Base Stats & Types--','NUM|NAME|TYPE|HP|ATK|DEF|SPA|SPD|SPE')
   $abilityCols=if($code -eq 'IRBJ'){'SpeedBoost|Static|Drizzle|None'}else{'Speed Boost|-------|Leftovers'}
   $lines+=foreach($n in $dex.Keys){"$n|test$n|FIRE / ICE|12|15|16|23|25|31|$abilityCols"}
   $sample="$tmp/$code-wild.log"
   $mapping=New-Object 'Collections.Generic.Dictionary[string,int]'
   $mapping.Add('TEST1',1)
   $readWild=$t.GetMethod('ReadWildSets',$f)
   $sets=switch($code){
    'IRBJ' {@('18 - Pinwheel Forest Grass/Cave (Spring)','21 - Pinwheel Forest Grass/Cave (Spring)','19 - Pinwheel Forest Shaking Spots (Winter)','20 - Pinwheel Forest Grass/Cave (Spring)')}
    'ADAJ' {@('379 - Route 204 Grass/Cave','380 - Route 204 Grass/Cave','382 - Route 204 Old Rod')}
    'IPKJ' {@('22 - Sprout Tower Grass/Cave','23 - Sprout Tower Grass/Cave')}
    default {@('1 - Route 119 Grass/Cave')}
   }
   $fixture=@('--Wild Pokemon--')
   foreach($set in $sets){$fixture+="Set #$set (rate=20)";$fixture+=@('test1 Lv10')*12}
   Set-Content -Encoding Ascii $sample $fixture
   $pages=$readWild.Invoke($p,@($sample,$mapping.PSObject.BaseObject))
   $titles=@(foreach($page in $pages){$page.GetType().GetField('title',$f).GetValue($page)})
   if($code -eq 'ADAJ' -and ($titles -join '|') -ne 'Route 204|Route 204  #380|Route 204'){throw 'duplicate area'}
   if($code -eq 'IPKJ' -and ($titles -join '|') -ne 'Sprout Tower 1F|Sprout Tower 2F'){throw 'tower floors'}
   if($code -eq 'IRBJ'){
    if($titles[0] -notlike 'Pinwheel Exterior*' -or $titles[1] -notlike 'Pinwheel Interior*' -or $titles[0] -eq $titles[2] -or $titles[3] -notlike '*#20'){throw 'season grouping'}
    if($pages[2].GetType().GetField('entries',$f).GetValue($pages[2])[0][6] -ne '100'){throw 'shaking spot weights'}
   }
   $routesBefore=$t.GetField('routes',$f).GetValue($p).Count
   $lines+=@('--Wild Pokemon--','Set #1 - Test Lake Fishing (rate=20)')
   $slotsInSet=if($code -eq 'BPEJ'){10}else{5}
   if($code -in 'ADAJ','IPKJ'){$lines[-1]='Set #1 - Test Lake Old Rod (rate=20)'}
   $lines+=@('test1 Lvs 2-5','test2 Lv6','test1 Lv8','test3 Lv7','test4 Lv10')
   if($slotsInSet -eq 10){$lines+=@('test1 Lv20','test1 Lv25','test2 Lv30','test3 Lv30','test4 Lv40')}
   $lines+=@('--Trainers Pokemon--','#59 (Old => Test Leader) - test1 @ Leftovers Lv12, test4 Lv18','#9999 (Other) - Special Form Lv5')
   $lines+=@('--Randomized Evolutions--','test1 -> test4, test5 and test6','test7 -> test4')
   $lines+=@('--Pokemon Movesets--','001 Test -> Other','Learned upon evolution: Pound','Level 1: Test Punch','Level 10 : Double Slap','Egg Moves:','Level 12: Pound','--Move Data--','NUM|NAME|TYPE|POWER|ACC|PP','2|Test Punch|WATER|85|95|15')
   $lines+="Randomization of Pokemon $gameName completed."
   Set-Content -Encoding Ascii $file $lines
   $import.Invoke($p,@($file))
   $statField=$t.GetField('stats',$f)
   if($statField.GetValue($p)[0].Split()[1] -ne '122'){throw "Imported BST $code"}
   $moveField=$t.GetField('info',$f)
   if($moveField.GetValue($p)[1] -ne 'WATER 85 15 95'){throw "Move stats $code"}
   $learn=$t.GetMethod('LearnHeader',$f)
   $learn.Invoke($p,@(1,5))
   if($t.GetField('upcoming',$f).GetValue($p) -ne 10){throw "Move levels $code"}
   $expectedTraits=if($code -eq 'IRBJ'){'1 122 9 14 3 9'}else{'1 122 9 14 3 3'}
   if($statField.GetValue($p)[0] -ne $expectedTraits){throw "Imported traits $code"}
   $expectedAbilities=if($code -eq 'IRBJ'){'3,9,2'}else{'3,,'}
   $loaded=$t.GetField('book',$f).GetValue($p)
   if($loaded.GetType().GetField('pokemon',$f).GetValue($loaded)[1][6] -ne $expectedAbilities){throw "Ability slots $code"}
   $open.Invoke($p,@('P',1))
   $t.GetField('dexPanel',$f).GetValue($p).Dispose()
   $trainerPages=$t.GetField('routes',$f).GetValue($p)
   $wildPage=$trainerPages[$routesBefore]
   $encounters=$wildPage.GetType().GetField('entries',$f).GetValue($wildPage)
   $expectedRate=if($code -eq 'BPEJ'){70}elseif($code -eq 'ADAJ'){65}else{55}
   if([int]$encounters[0][6] -ne $expectedRate){throw "Wild rate $code"}
   if($code -eq 'BPEJ'){
    if($encounters[5][2] -ne 'Super Rod' -or $encounters[5][6] -ne '80' -or $encounters[5][5] -ne '25'){throw 'Rod split'}
   }elseif($encounters[0][4] -ne '2' -or $encounters[0][5] -ne '8'){throw 'Merged levels'}
   $open.Invoke($p,@('R',[int]($routesBefore+1)))
   $t.GetField('dexPanel',$f).GetValue($p).Dispose()
   if($trainerPages.Count -ne $routesBefore+3){throw 'trainer index'}
   foreach($routeNo in ($routesBefore+2),($routesBefore+3)){
    $open.Invoke($p,@('R',[int]$routeNo))
    $page=$t.GetField('dexPanel',$f).GetValue($p)
    $body=$page.Controls|Where-Object {$_ -is [Windows.Forms.Panel]}|Select-Object -First 1
    if($routeNo -eq $routesBefore+2){
     if(!($body.Controls|Where-Object Text -like '*Leftovers*')){throw 'trainer item'}
     $member=$body.Controls|Where-Object Text -like 'Lv.12 *'
     $member.PerformClick()
     if(!$page.Controls.Find('StatRankToggle',$true).Count){throw 'trainer jump'}
    }elseif(!($body.Controls|Where-Object Text -like '*Special Form*')){throw 'unknown form'}
    $page.Dispose()
   }
   $parents=$loaded.GetType().GetField('parents',$f).GetValue($loaded)
   $children=$loaded.GetType().GetField('children',$f).GetValue($loaded)
   if(($parents[4] -join ',') -ne '1,7' -or ($children[1] -join ',') -ne '4,5,6' -or $parents.ContainsKey(2)){throw "Evolution graph $code"}
   if($loaded.GetType().GetField('text',$f).GetValue($loaded).ContainsKey('E2')){throw 'stale evolution method'}
   Set-Content -Encoding Ascii $file ($lines -replace 'test7 -> test4','test7 -> MissingName')
   try{$import.Invoke($p,@($file));throw 'invalid evolution accepted'}catch {if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}}
   if($t.GetField('book',$f).GetValue($p) -ne $loaded){throw 'invalid evolution replaced book'}
   $learnset=$loaded.GetType().GetField('pokemon',$f).GetValue($loaded)[1][5]
   if($learnset -ne '0:1,1:2,10:3'){throw "Move aliases or egg moves $code"}
   Set-Content -Encoding Ascii $file ($lines -replace 'Double Slap','UnknownMove')
   try{$import.Invoke($p,@($file));throw 'unknown move accepted'}catch {if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}}
   if($moveField.GetValue($p)[1] -ne 'WATER 85 15 95'){throw 'failed import changed move'}
   Set-Content -Encoding Ascii $file ($lines -replace 'Speed ?Boost','UnknownSkill')
   try{$import.Invoke($p,@($file));throw 'unknown ability accepted'}catch {if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}}
   $lines[-1]='Randomization of Pokemon White completed.'
   Set-Content -Encoding Ascii $file $lines
   try{$import.Invoke($p,@($file));throw 'wrong game accepted'}catch {if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}}
   Set-Content -Encoding Ascii $file $lines[0..3]
   try{$import.Invoke($p,@($file));throw 'partial import accepted'}catch {if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}}
   $customBook=$t.GetField('book',$f).GetValue($p)
   if($customBook.GetType().GetField('pokemon',$f).GetValue($customBook)[1][4] -ne '12 15 16 23 25 31'){throw 'dex stat order'}
   if($statField.GetValue($p)[0].Split()[1] -ne '122'){throw 'failed import changed stats'}
   $import.Invoke($p,(,$null))
   if($trainerPages.Count -ne $routesBefore){throw 'trainer restore'}
   $restored=$t.GetField('book',$f).GetValue($p)
   if($restored.GetType().GetField('parents',$f).GetValue($restored)[2][0] -ne 1){throw 'restore evolution'}
   if($restored.GetType().GetField('text',$f).GetValue($restored)['E2'] -ne $book.GetType().GetField('text',$f).GetValue($book)['E2']){throw 'restore condition'}
   if($moveField.GetValue($p)[1] -ne 'FIGHTING 50 25 100'){throw "Restore move $code"}
   if($statField.GetValue($p)[0].Split()[1] -ne '318'){throw 'restore BST'}
  }
  $rankMethod=$book.GetType().GetMethod('StatRanks',$f)
  $ranks=$rankMethod.Invoke($book,@(1))
  foreach($i in 0..5){
   $value=[int]$dex[1][4].Split()[$i]
   $expected=1
   foreach($entry in $dex.Values){if([int]$entry[4].Split()[$i] -gt $value){$expected++}}
   if($ranks[$i] -ne $expected){throw "Rank $code $i"}
  }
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
  if($code -match '^(AX|BP)'){
   $p.Width=328
   $left='1 123 5 0 20 10 10 10 10 10 20 0 1 10 0 0 0 0 0 0'
   $right=$left.Replace('123','456')
   $layout=if($code -match '^BP[RG]'){89}else{17}
   $walking=[string[]]@('','42',$left,'-','-','-','-','-','-','-1 0',"layout $layout")
   $p.UpdateTeam($walking,$null)
   $t.GetField('footerPage',$f).SetValue($p,2)
   if($t.GetMethod('Hit',$f).Invoke($p,@(120,220)) -ne 56){throw "Route link $code"}
   $fr=$code -match '^BP[RG]'
   $size=if($fr){96}elseif($code -eq 'BPEJ'){108}else{87}
   $bits=New-Object byte[] $size
   $walking[10]=if($fr){'layout 5'}else{'layout 3'}
   $walking=[string[]]($walking+('trainers '+('00'*$size)))
   $p.UpdateTeam($walking,$null)
   $summary=$t.GetField('routeSummary',$f)
   if($summary.GetValue($p) -notmatch ' 0/'){throw "empty flags $code"}
   if($fr){$bits[40]=64}else{$bits[82]=1}
   $walking[11]='trainers '+[BitConverter]::ToString($bits).Replace('-','')
   $p.UpdateTeam($walking,$null)
   if($summary.GetValue($p) -notmatch ' 1/'){throw "trainer victory $code"}
   $walking[10]=if($fr){'layout 114'}else{'layout 69'}
   if($fr){$bits[21]=4}else{$bits[25]=4}
   $walking[11]='trainers '+[BitConverter]::ToString($bits).Replace('-','')
   $p.UpdateTeam($walking,$null)
   $ix=$t.GetField('currentRoute',$f).GetValue($p)
   $here=$routes[$ix-1]
   $expected=if($fr){'1/12'}else{'1/9'}
   $localCount=if($fr){'0/7'}elseif($code -eq 'BPEJ'){'0/5'}else{'1/8'}
   if($t.GetMethod('AreaProgress',$f).Invoke($p,@($here)) -ne $expected){throw "area count $code"}
   if($t.GetMethod('TrainerProgress',$f).Invoke($p,@($here)) -ne $localCount){throw "floor count $code"}
   $open.Invoke($p,@('R',[int]$ix))
   $t.GetField('dexPanel',$f).GetValue($p).Dispose()
   $walking[11]='trainers FZ'
   $p.UpdateTeam($walking,$null)
   if($null -ne $t.GetField('trainerBits',$f).GetValue($p)){throw "invalid flags $code"}
   $walking[10]='layout 0'
   $p.UpdateTeam($walking,$null)
   if($t.GetField('currentRoute',$f).GetValue($p) -ne 0){throw 'stale route'}
   $staged=$left+' 0 0 5 0 0 0 0 0 0 123 255 210 12 0 5 7 4 6 11'
   $battle=[string[]]@('','42',$staged,'-','-','-','-','-',$staged,'0 0')
   $p.UpdateTeam($battle,$null)
   $hit=$t.GetMethod('Hit',$f)
   if($hit.Invoke($p,@(238,52)) -ne 60 -or $hit.Invoke($p,@(238,107)) -ne 64 -or $hit.Invoke($p,@(240,221)) -ne 29){throw "battle stages $code"}
   $wild=[string[]]($battle+@('balls 0 2 5 30 0 4 0 0 0 12 0 1',('battle 123 1 20 25 6 0 12 3 4 4 0 0 1 0 01'+('00'*48))))
   $p.UpdateTeam($wild,$null)
   if($hit.Invoke($p,@(200,219)) -ne 70 -or !$t.GetField('alreadyCaught',$f).GetValue($p)){throw "catch link $code"}
   $clickCatch=$t.GetMethod('OnMouseDown',$f)
   foreach($point in @(@(200,219),@(200,60))){
    $evt=New-Object Windows.Forms.MouseEventArgs ([Windows.Forms.MouseButtons]::Left),1,$point[0],$point[1],0
    $clickCatch.Invoke($p,@($evt.PSObject.BaseObject))
   }
   if($t.GetField('hpAdjust',$f).GetValue($p) -ne -10 -or $t.GetField('catchState',$f).GetValue($p)[2] -ne 20){throw "HP preview $code"}
   $p.UpdateTeam($battle,$null)
   if($t.GetField('page',$f).GetValue($p).ToString() -ne 'Home'){throw "catch exit $code"}
   $battle[2]=$battle[8]=$staged.Replace('12 0 5 7','13 0 5 7')
   $p.UpdateTeam($battle,$null)
   if($t.GetProperty('StageView',$f).GetValue($p)){throw "invalid stages $code"}
   $rows=[string[]]@('','42',$left,$right,'-','-','-','-',$left,'0 0',"double 1 $right")
   $p.UpdateTeam($rows,$null)
   $slots=$t.GetField('slots',$f).GetValue($p)
   if($slots[7][1] -ne 456 -or $t.GetField('partner',$f).GetValue($p) -ne 1){throw 'double positions'}
   $hit=$t.GetMethod('Hit',$f)
   if($hit.Invoke($p,@(208,10)) -ne 6 -or $hit.Invoke($p,@(250,10)) -ne 49){throw 'foe tabs'}
   $t.GetField('pick',$f).SetValue($p,7)
   $p.UpdateTeam([string[]]$rows[0..9],$null)
   if($null -ne $slots[7] -or $t.GetField('pick',$f).GetValue($p) -ne 6){throw 'double to single'}
  }
  if($code -match '^(ADA|APA|CPU|IPK|IPG|IR.)'){
   $readerType=$a.GetType('PartyReader')
   $reader=[Activator]::CreateInstance($readerType,$f,$null,@($code),$null)
   $profile=$readerType.GetField('profiles',$f).GetValue($reader)[$code]
   $ram=New-Object byte[] 4194304
   $four=$profile[0] -ne 0
   $bw=$code -match '^IR[AB]'
   $hg=$code -match '^IP'
   if($four){
    [BitConverter]::GetBytes(0x02010000).CopyTo($ram,($profile[0]-0x2000000))
    $partyAt=0x10000+$profile[1];$enemyAt=0x10000+$profile[2]
    $step=236
    $delta=if($hg){0x5d0}else{0x5b0}
    $stageDelta=if($hg){0x523c}elseif($code -eq 'CPUJ'){0x488c}else{0x47f0}
   }else{
    $partyAt=$profile[1]-0x2000000;$enemyAt=$profile[2]-0x2000000
    $step=220
    $delta=if($bw){0xac0}else{0x560}
    $stageDelta=if($bw){0x1a1c}else{0x14c8}
   }
   $ownAt=$enemyAt-$delta
   $ram[$partyAt-4]=2
   $words=$readerType.GetMethod('Words',$flags)
   foreach($j in 0,1,2){
    $raw=New-Object byte[] $step
    $raw[136]=if($four){16}else{4};$raw[0]=21+$j;$raw[6]=1;$raw[8]=1;$raw[140]=5;$raw[142]=12;$raw[144]=20
    if($j -eq 1){
     $raw[59]=128
     $letter=if($four){3}else{0x3042}
     [BitConverter]::GetBytes([uint16]$letter).CopyTo($raw,72)
     [BitConverter]::GetBytes([uint16](32769+$letter)).CopyTo($raw,6)
    }
    $words.Invoke($null,@($raw.PSObject.BaseObject,8,128,[uint32][BitConverter]::ToUInt16($raw,6)))
    $words.Invoke($null,@($raw.PSObject.BaseObject,136,20,[uint32](21+$j)))
    if($j -lt 2){$raw.CopyTo($ram,($partyAt+$step*$j));$raw.CopyTo($ram,($ownAt+$step*$j))}
    else{$raw.CopyTo($ram,$enemyAt)}
   }
   $rootAt=$enemyAt-$stageDelta
   foreach($side in 0,1){
    if($four){
     $at=$rootAt+192*$side
     ([byte[]](6,12,0,4,5,7,6,11)).CopyTo($ram,$at)
     $ram[$at+0x50]=22+$side
    }else{
     $live=0x300000+512*$side
     $source=if($side){$enemyAt}else{$ownAt+$step}
     [BitConverter]::GetBytes((0x2000000+$live)).CopyTo($ram,($rootAt+28*$side))
     [BitConverter]::GetBytes((0x2000000+$source)).CopyTo($ram,$live)
     $ram[$live+14]=20;$ram[$live+16]=9;$ram[$live+24]=5
     $at=$live+0xfc
     ([byte[]](12,0,5,7,4,6,11)).CopyTo($ram,$at)
    }
   }
   $panelRead=$readerType.GetMethod('NdsPanel',$f)
   $plain=$readerType.GetMethod('Nds',$f).Invoke($reader,@($ram.PSObject.BaseObject,$false))
   $liveRows=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))
   if($liveRows[9] -notmatch '^1 ' -or $liveRows[3] -notmatch ' 12 0 5 7 4 6 11 (16|4)$' -or $liveRows[8].Split().Count -ne 40 -or $plain[3].Split().Count -ne 32){throw "NDS active slots $code"}
   $p.UpdateTeam($liveRows,$null)
   $counts=$t.GetField('encounterStats',$f).GetValue($p)[1]
   $individuals=$counts.GetType().GetField('individuals',$f).GetValue($counts)
   $before=$individuals.Count
   $p.UpdateTeam($liveRows,$null)
   if(!$before -or $before -ne $individuals.Count){throw "Encounter count $code"}
   $t.GetMethod('ShowEncounterStats',$f).Invoke($p,$null)
   $chart=$t.GetField('optionsPanel',$f).GetValue($p)
   $nextGroup=$chart.Controls | Where-Object Text -eq ([string][char]0x203a)
   if(!$nextGroup){throw "Missing chart navigation"}
   foreach($i in 1..5){$nextGroup.PerformClick()}
   $chart.Dispose()
   if($t.GetField('nicknames',$f).GetValue($p)[1] -ne [string][char]0x3042){throw "nickname $code"}
   $activeMon=[long[]]$liveRows[3].Split()
   if($power.Invoke($p,@(263,$activeMon.PSObject.BaseObject,0,'70')) -ne '140'){throw "burn facade $code"}
   if($power.Invoke($p,@(506,$activeMon.PSObject.BaseObject,0,'50')) -ne '100'){throw "burn hex $code"}
   if($power.Invoke($p,@(500,$activeMon.PSObject.BaseObject,0,'0')) -ne '260' -or $power.Invoke($p,@(386,$activeMon.PSObject.BaseObject,0,'0')) -ne '200'){throw "stage power $code"}
   # A second foe with a distinct PID and one positive stage.
   $raw[0]=24
   $words.Invoke($null,@($raw.PSObject.BaseObject,136,20,[uint32]23))
   $words.Invoke($null,@($raw.PSObject.BaseObject,136,20,[uint32]24))
   $raw.CopyTo($ram,($enemyAt+$step))
   if($four){
    foreach($pos in 2,3){
     $addr=$rootAt+192*$pos
     ([byte[]](6,7,6,6,6,6,6,6)).CopyTo($ram,$addr)
     $ram[$addr+0x50]=if($pos -eq 2){21}else{24}
    }
   }else{
    $modeAt=if($bw){$enemyAt+0x3b0a4}else{$enemyAt+0x3c530}
    $ram[$modeAt]=1
    foreach($pos in 2,3){
     $addr=0x300000+$pos*512
     $source=if($pos -eq 2){$ownAt}else{$enemyAt+$step}
     [BitConverter]::GetBytes((0x2000000+$addr)).CopyTo($ram,($rootAt+4+28*($pos-2)))
     [BitConverter]::GetBytes((0x2000000+$source)).CopyTo($ram,$addr)
     $ram[$addr+14]=20;$ram[$addr+16]=9;$ram[$addr+24]=5
     ([byte[]](7,6,6,6,6,6,6)).CopyTo($ram,($addr+0xfc))
    }
   }
   $pairRows=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))
   if($pairRows[10] -notmatch '^double 0 1 24 '){throw "double slot snapshot $code"}
   $p.UpdateTeam($pairRows,$null)
   $t.GetField('pick',$f).SetValue($p,1)
   if($power.Invoke($p,@(386,$activeMon.PSObject.BaseObject,0,'0')) -ne '200/80'){throw "double punishment $code"}
   if(!$four){
    $ram[$partyAt-4]=3
    $ram[$modeAt]=2
    foreach($pos in 4,5){
     $words.Invoke($null,@($raw.PSObject.BaseObject,136,20,[uint32]$raw[0]))
     $raw[0]=21+$pos
     $words.Invoke($null,@($raw.PSObject.BaseObject,136,20,[uint32]$raw[0]))
     $addr=0x300000+$pos*512
     $source=if($pos -eq 4){$ownAt+2*$step}else{$enemyAt+2*$step}
     $raw.CopyTo($ram,$source)
     if($pos -eq 4){$raw.CopyTo($ram,($partyAt+2*$step))}
     [BitConverter]::GetBytes((0x2000000+$addr)).CopyTo($ram,($rootAt+8+28*($pos-4)))
     [BitConverter]::GetBytes((0x2000000+$source)).CopyTo($ram,$addr)
     $ram[$addr+14]=20;$ram[$addr+16]=7;$ram[$addr+24]=5
     ([byte[]](9,6,6,6,6,6,6)).CopyTo($ram,($addr+0xfc))
    }
    $trio=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$null))
    if($trio[11] -notmatch '^triple 2 1 26 '){throw "triple slot snapshot $code"}
    $p.UpdateTeam($trio,$null)
    $t.GetField('pick',$f).SetValue($p,1)
    if($power.Invoke($p,@(386,$activeMon.PSObject.BaseObject,0,'0')) -ne '200/80/120'){throw "triple punishment $code"}
    $p.Width=328
    $hit=$t.GetMethod('Hit',$f)
    if($hit.Invoke($p,@(208,10)) -ne 6 -or $hit.Invoke($p,@(230,10)) -ne 49 -or $hit.Invoke($p,@(258,10)) -ne 57){throw "triple tabs $code"}
    $t.GetField('pick',$f).SetValue($p,8)
    $p.UpdateTeam($pairRows,$null)
    if($t.GetField('pick',$f).GetValue($p) -ne 6 -or $t.GetField('thirdPartner',$f).GetValue($p) -ne -1){throw "triple to double $code"}
   }
   $ram[$at+2]=13
   if($panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))[8].Split().Count -ne 33){throw "invalid NDS stages $code"}
  }
  if($code -in 'IPKJ','IPGJ'){
   $readerType=$a.GetType('PartyReader')
   $reader=[Activator]::CreateInstance($readerType,$f,$null,@($code),$null)
   $ram=New-Object byte[] 4194304
   [BitConverter]::GetBytes([int]0x02001000).CopyTo($ram,(34672044-0x2000000))
   $party=4096+53384
   $ram[$party-4]=1;$ram[$party-26]=85;$ram[$party-21]=170
   $snapshot=$readerType.GetMethod('Nds',$f).Invoke($reader,@($ram.PSObject.BaseObject,$false))
   if($snapshot[9] -ne '-1 43605'){throw 'HGSS badge bytes'}
   $snapshot[2]='1 123 5 0 20 10 10 10 10 10 20 0 1 10 0 0 0 0 0 0'
   $p.UpdateTeam($snapshot,$null)
   $p.Width=328
   if($t.GetField('shortcuts',$f).GetValue($p).Length -ne 10){throw 'shortcut count'}
   foreach($region in 0..3){
    $t.GetField('badgeRegion',$f).SetValue($p,$region)
    foreach($layout in 0..5){
     $t.GetField('badgeLayout',$f).SetValue($p,$layout)
     $rect=$t.GetMethod('BadgeBody',$f).Invoke($p,(,$null))
     $x=$rect.X+[int](190*$rect.Width/328)
     $y=$rect.Y+[int](10*$rect.Height/181)
     if($t.GetMethod('Hit',$f).Invoke($p,@($x,$y)) -ne 52){throw "Badge hit $layout"}
     $img=New-Object Drawing.Bitmap 328,234
     try{$p.DrawToBitmap($img,(New-Object Drawing.Rectangle 0,0,328,234))}finally{$img.Dispose()}
    }
   }
  }
  "$code OK"
 }finally{$p.Dispose()}
}
