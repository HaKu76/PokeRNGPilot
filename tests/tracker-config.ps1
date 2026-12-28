function CheckWeatherAccuracy($panel,$pokemon,$sky,$moveIds){
 $method=$panel.GetType().GetMethod('MoveAccuracy',[Reflection.BindingFlags]'NonPublic,Instance')
 foreach($id in $moveIds){
  $expected=if($id -eq 59){
   if($sky -eq 14 -and $code -notmatch '^(AX|BP)'){'-'}else{'70'}
  }elseif($sky -eq 10){'-'}elseif($sky -eq 9){'50'}else{'70'}
  $actual=$method.Invoke($panel,@($id,$pokemon,'70'))
  if($actual -ne $expected){throw "Weather accuracy $code sky=$sky move=$id expected=$expected actual=$actual"}
 }
}
function Test-LiveRouteIndex([string[]]$valid,[string[]]$missing){
 $lang=$a.GetType('UI').GetField('English',[Reflection.BindingFlags]'NonPublic,Static')
 $originalLanguage=$lang.GetValue($null)
 try{
  foreach($en in $false,$true){
   $lang.SetValue($null,$en)
   Test-RouteIndexLanguage $valid $missing
  }
 }finally{$lang.SetValue($null,$originalLanguage)}
}
function Test-RouteIndexLanguage([string[]]$valid,[string[]]$missing){
 $p.UpdateTeam($valid,$null)
 $t.GetMethod('OpenDex',$f).Invoke($p,@('R',0))
 $hostIndex=$t.GetField('dexPanel',$f).GetValue($p)
 try{
  $idx=$hostIndex.Controls.Find('DexIndex',$true)[0]
  $first=$idx.Items[0]
  $idx.SelectedIndex=12
  $idx.TopIndex=10
  $anchor=$idx.Items[$idx.TopIndex]
  $manual=$idx.SelectedItem
  $p.UpdateTeam($missing,$null)
  if($idx.Items[0] -eq $first -or $manual -ne $idx.SelectedItem -or $anchor -ne $idx.Items[$idx.TopIndex]){throw "Old map or lost selection $code"}
  $p.UpdateTeam($valid,$null)
  if($idx.Items[0] -ne $first -or $manual -ne $idx.SelectedItem){throw "Route restored $code"}
  $query=$idx.Parent.Controls | Where-Object {$_ -is [Windows.Forms.TextBox]}
  $query.Text='no-such-route-123'
  $p.UpdateTeam($missing,$null)
  if($idx.Items.Count -or $query.Text -ne 'no-such-route-123'){throw "Lost route filter $code"}
 }finally{$hostIndex.Dispose()}
 $p.UpdateTeam($valid,$null)
}
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$pilot=$a.GetType('Pilot')
$flags=[Reflection.BindingFlags]'Static,NonPublic,Public'
# Synthetic PK6/PK7 slots with shuffled CDAB blocks.
$partyType=$a.GetType('PartyReader')
foreach($generation in 6,7){
 foreach($handler in 0,1,2){
  $raw=New-Object byte[] 254
  $key=[uint32](16 -shl 13)
  [BitConverter]::GetBytes($key).CopyTo($raw,0)
  $raw[120]=1;$raw[141]=25 -bor ($handler -shl 1);$raw[232]=4
  $raw[35]=$handler
  $raw[50]=37
  $raw[90]=242
  $raw[236]=5
  $raw[242]=20
  $sum=0
  for($pos=8;$pos -lt 232;$pos+=2){$sum+=[BitConverter]::ToUInt16($raw,$pos)}
  [BitConverter]::GetBytes([uint16]($sum -band 65535)).CopyTo($raw,6)
  $words=$partyType.GetMethod('Words',$flags)
  $words.Invoke($null,@($raw.PSObject.BaseObject,8,224,$key))
  $words.Invoke($null,@($raw.PSObject.BaseObject,232,22,$key))
  $row=$partyType.GetMethod('Member',$flags).Invoke($null,@($raw.PSObject.BaseObject,0,$generation,$false))
  $params=[object[]]@($raw.PSObject.BaseObject,0,$generation,$false,0)
  $decoded=$partyType.GetMethod('MemberWithGender',$flags).Invoke($null,$params)
  if($decoded -ne $row -or $params[4] -ne @(0,254,255)[$handler]){throw "PK$generation gender"}
  if($handler -eq 1){
   $ctrFixture=New-Object byte[] 382
   [Array]::Copy($raw,0,$ctrFixture,16,232)
   [Array]::Copy($raw,232,$ctrFixture,360,22)
   # A valid replacement with the same species and EC, but a different PID.
   $replacement=$ctrFixture.Clone()
   $replacement[152]=$replacement[152] -bxor 1
   [BitConverter]::GetBytes([uint16](($sum+1) -band 65535)).CopyTo($replacement,22)
   $replacementArgs=[object[]]@($replacement,$generation,0)
   $changedRow=$partyType.GetMethod('CtrSlot',$flags).Invoke($null,$replacementArgs)
   if($changedRow -notmatch '^1 1 '){throw "Replacement fixture $generation"}
   $bench=$ctrFixture.Clone()
   $bench[136]=$bench[136] -bxor 3
   [BitConverter]::GetBytes([uint16](($sum+1) -band 65535)).CopyTo($bench,22)
   $versions=if($generation -eq 6){'EKJ','EK2','ECR','ECL'}else{'BND','BNE','A2A','A2B'}
   foreach($ver in $versions){
    $group=@('EK','EC','BN','A2').IndexOf($ver.Substring(0,2))
    $layout=$partyType.GetField('ctrBattles',$flags).GetValue($null)[$group]
    $stageRead=$partyType.GetMethod('CtrBattleRow',$flags)
    $statusBytes=New-Object byte[] 80
    ([byte[]](7,8,9,5,4,6,6)).CopyTo($statusBytes,16)
    $known=$row.Split();$known[12]='33';$known[13]='35'
    $statusBytes[36]=8;$statusBytes[37]=35
    $known=$known -join ' '
    $sampleLive=$stageRead.Invoke($null,@($known,$statusBytes.PSObject.BaseObject)).Split()
    if($sampleLive.Count -ne 41 -or $sampleLive[13] -ne '8' -or $sampleLive[34] -ne '9'){throw "CTR live PP $ver"}
    $statusBytes[36]=36
    if($stageRead.Invoke($null,@($known,$statusBytes.PSObject.BaseObject)) -ne $known){throw "CTR invalid PP $ver"}
    $statusBytes[36]=0;$statusBytes[16]=13
    if($stageRead.Invoke($null,@($known,$statusBytes.PSObject.BaseObject)) -ne $known){throw "CTR invalid stage $ver"}
    $getFoe=$partyType.GetMethod('CtrOpponent',$flags)
    foreach($mode in 'survivor','bothAlive','bothDown','revived','hpMismatch','levelChanged','maxChanged','wild','trainer','later','overlap','switch','sameSpecies','badRecheck','invalid','idle','pp','brokenRoster','duplicateRoster'){
     $repeated=$mode -in 'survivor','bothAlive','bothDown','revived','hpMismatch','levelChanged','maxChanged'
     $reads=[int[]]@(0,0,0)
     $ownBase=@((142625392),(142622504),(0x8cf727c-6000000+812440),(0x8cf727c-6000000+809556),(0x34195e10-30000000+5705168),(0x33f7fa44-30000000+7995384),(0x33f7fa44-30000000+7008668),(0x33f7fa44-30000000+7110648))
     $kind=if($repeated -or $mode -in 'trainer','later'){1}else{0}
     $ownAddress=$ownBase[2*$group+$kind]
     $stride=if($generation -eq 6){580}else{816}
     $rpc=[Func[int,int,byte[]]]{
      param($address,$size)
      $block=New-Object byte[] ($size+16)
      if($address -eq $layout[2]){
       $reads[0]++
       if($mode -ne 'idle'){$block[16]=1}
       if($mode -eq 'switch' -and $reads[0] -gt 1){$block[16]=2}
      }elseif($size -eq 11){
       $delta=if($generation -eq 6){266}else{496}
       if(($address+$delta-$layout[3+$kind])%$stride){throw "CTR vitals address $ver"}
       $block[16]=40;$block[18]=31;$block[24]=26;$block[26]=12
       $firstPP=$layout[4]+$stride*@(2,12)[$generation-6]
       if($repeated -and ($address+$delta) -ge $firstPP){
        $block[16]=20;$block[26]=5
        $block[18]=if(($address+$delta) -eq $firstPP){0}else{8}
        if($mode -eq 'hpMismatch'){$block[18]=9}
        if(($address+$delta) -gt $firstPP){
         $reads[2]++
         if($reads[2] -eq 2 -and $mode -eq 'levelChanged'){$block[26]=6}
         if($reads[2] -eq 2 -and $mode -eq 'maxChanged'){$block[16]=21}
        }
       }
      }elseif($size -eq 366 -and $address -eq $ownAddress){
       $block=$bench
      }elseif($size -eq 366 -and $address -eq ($ownAddress+484)){
       $block=$ctrFixture.Clone()
       if($mode -eq 'brokenRoster'){$block[22]=$block[22] -bxor 1}
       if($mode -eq 'duplicateRoster'){$block=$bench}
      }elseif($size -in 68,81){
       $before=if($generation -eq 6){24}else{26}
       $block[16]=17;$block[17]=9
       if($generation -eq 7){$block[96]=26}
       $index=16+$before-20
       if($address -in @(($layout[3+$kind]-$before),($layout[3+$kind]+$stride-$before))){
        $block[$index]=if($address -eq ($layout[3+$kind]-$before)){8}else{9}
       }else{
        $slot=if($repeated -or $mode -eq 'later'){1}else{0}
        $gap=if($generation -eq 6){580*(2+$slot)}else{816*(12+$slot)}
        if($address -ne $layout[3+$kind]+$gap-$before){throw "CTR stage address $ver $mode"}
        ([byte[]](7,8,9,5,4,6,6)).CopyTo($block,$index)
       }
      }elseif($size -eq 1){
       if($mode -eq 'pp'){$block[16]=65}
      }elseif($repeated -and $address -eq $layout[1]){
       $reads[1]++
       $block=$replacement.Clone()
       if($mode -eq 'bothAlive' -or ($mode -eq 'revived' -and $reads[1] -ge 3)){$block[368]=$block[368] -bxor 8}
      }elseif($repeated -and $address -eq ($layout[1]+484)){
       $block=$ctrFixture.Clone()
       if($mode -ne 'bothDown'){$block[368]=$block[368] -bxor 8}
      }elseif($repeated){
       return ,$block
      }elseif($mode -eq 'later' -and $address -eq $layout[1]){
       $block=$bench
      }elseif($mode -eq 'later' -and $address -eq ($layout[1]+484)){
       $block=$ctrFixture
      }elseif(($address -eq $layout[0] -and $mode -notin 'trainer','later') -or ($address -eq $layout[1] -and $mode -in 'trainer','overlap')){
       $block=$ctrFixture.Clone()
       $reads[1]++
       if($mode -eq 'sameSpecies' -and $reads[1] -gt 1){$block=$replacement}
       if($mode -eq 'invalid' -or ($mode -eq 'badRecheck' -and $reads[1] -gt 1)){$block[22]=$block[22] -bxor 1}
      }
      return ,$block
     }
     $allies=[string[]]@('','',$row,($row -replace '^1 ','2 '),'-','-','-','-')
     $stale=$row.Split()
     $stale[20]='234';$stale[32]='0';$stale[13]='7'
     $allies[2]=$stale -join ' '
     $beforeBattle=$allies[2]
     $call=[object[]]@($ver,$rpc,$allies.PSObject.BaseObject,0,[uint32]0,$false)
     $foe=$getFoe.Invoke($null,$call)
     if($call[5] -ne ($mode -eq "wild")){throw "CTR wild validation $ver $mode"}
     if($foe -ne '-' -and $call[4] -ne [BitConverter]::ToUInt32($ctrFixture,16)){throw "Opponent EC $ver $mode"}
     if($mode -in 'brokenRoster','duplicateRoster'){
      if($foe -eq '-' -or $allies[2] -ne $beforeBattle -or $allies[3] -ne ($row -replace '^1 ','2 ')){throw "CTR partial roster $ver $mode"}
      continue
     }
     if($mode -eq 'survivor'){
      if($foe -notmatch '^1 0 5 ' -or $foe.Split()[10] -ne 8 -or $call[3] -ne 254 -or $reads[1] -ne 3){throw "CTR sole survivor $ver $foe"}
     }elseif($mode -in 'wild','trainer','later'){
      $updated=$allies[2].Split()
      if($updated[20] -ne $row.Split()[20] -or $updated[39] -ne '4' -or $updated[13] -ne '0'){throw "CTR battle item, status and PP $ver $mode"}
      if($allies[2].Split()[32] -ne '9' -or $allies[3].Split()[32] -ne '8' -or $allies[2].Split()[10] -ne '31'){throw "CTR reversed party $ver $mode"}
      $expected=$row.Split()
      $expected[2]='12';$expected[4]='40';$expected[10]='31'
      $expected=($expected[0..31] -join ' ')+' 7 8 9 5 4 6 6 '+($expected[32..33] -join ' ')+' 17 9 26'
      if($foe -ne $expected -or $call[3] -ne 254){throw "CTR opponent $ver $mode"}
     }elseif($foe -ne '-' -or $call[3] -ne 255 -or $allies[2] -ne $beforeBattle){throw "Invalid opponent $ver $mode"}
    }
   }
  }
  if($row -notmatch ' 4 3$'){throw "PK$generation status and form"}
  if(($row -split ' ')[30] -ne @(242,37,-1)[$handler]){throw "PK$generation friendship $handler $row"}
 }
}
$plan=$a.GetType("CapturePanel").GetMethod("Plan",$flags)
$historyList=New-Object Windows.Forms.ListView
try{
 foreach($distance in 2,3){
  $entry=$historyList.Items.Add("T1")
  $entry.Name="1";$entry.Tag=$distance
  [void]$entry.SubItems.Add("+$distance")
  [void]$entry.SubItems.Add("Menu$distance")
 }
 $map="01"+("0"*254)
 $stepsTaken=$plan.Invoke($null,@($map,$historyList.Items.PSObject.BaseObject))
 if($stepsTaken -notmatch "Menu2" -or $stepsTaken -notmatch "Menu3"){throw "capture route $stepsTaken"}
 if($plan.Invoke($null,@(("0"*1024),$historyList.Items.PSObject.BaseObject))){throw "impossible route"}
}finally{$historyList.Dispose()}
$monitor=[Activator]::CreateInstance($a.GetType("CaptureAdvances"))
foreach($five in $false,$true){
 $monitor.Reset()
 $first=if($five){[Convert]::ToUInt64("BB004D4B698851DC",16)}else{[Convert]::ToUInt64("FC11235C",16)}
 $after=if($five){[Convert]::ToUInt64("0DD1A8AB1F98DC2E",16)}else{[uint64]0x413A769F}
 $distance=if($five){2}else{1}
 if($monitor.Observe("one",1,$first,$five) -ne -1){throw "first observation"}
 if($monitor.Observe("one",2,$after,$five) -ne $distance){throw "capture delta"}
 if($monitor.Observe("one",2,$after,$five) -ne $distance){throw "idle poll"}
 if($monitor.Observe("one",3,$after,$five) -ne 0){throw "zero advance"}
 if($monitor.Observe("one",1,$first,$five) -ne -1){throw "rewind"}
 if($monitor.Observe("two",1,$after,$five) -ne -1){throw "new opponent"}
}
$stability=[Activator]::CreateInstance($a.GetType("CaptureStability"))
$monitor.Reset()
$seen=@()
foreach($pair in "4 914A71B0","4 914A71B0","gap","4 914A71B0","4 914A71B0","5 510962C0","5 7D95EC33","5 7D95EC33","gap","6 222EB7D0","6 C4C60403","6 C4C60403","7 369E1B3C","7 BA0640FF","7 BA0640FF"){
 if($pair -eq "gap"){$stability.Interrupt();continue}
 $turn,$hex=$pair.Split(" ")
 $state=[Convert]::ToUInt64($hex,16)
 if($stability.Ready("pelipper",$turn,$state)){$seen+=$monitor.Observe("pelipper",$turn,$state,$false)}
}
if(($seen -join ",") -ne "-1,-1,17,16,12"){throw "Platinum transition $seen"}
$history=[Activator]::CreateInstance($a.GetType("CaptureHistory"))
$fixture=[string[]]@("","","1 21 5 0 20 0 0 0 0 0 10 0 33 20 0 0 0 0 0 0","-","-","-","-","-","2 22 5 0 20 0 0 0 0 0 20 0 44 30 0 0 0 0 0 0","0 0")
$fixture[9]="0 0 1 17 2 20"
$itemLabel=[Func[long,string]]{param($n) "Item$n"}
$moveLabel=[Func[int,string]]{param($n) "Move$n"}
if($history.Compare("foe",1,1,-1,$fixture,$moveLabel,$itemLabel) -ne ""){throw "history baseline"}
if($null -ne $history.Compare("foe",1,1,-1,$fixture,$moveLabel,$itemLabel)){throw "idle duplicate"}
$fixture[2]=$fixture[2].Replace("33 20","33 19").Replace("10 0 33","15 0 33")
$fixture[8]=$fixture[8].Replace("44 30","44 28")
$fixture[9]="1 0 1 17 1 20"
$desc=$history.Compare("foe",2,2,1,$fixture,$moveLabel,$itemLabel)
foreach($token in "Item17","Move33","Move44","HP+5","1$([char]0x2192)2"){if(!$desc.Contains($token)){throw "history $desc"}}
if($history.Compare("new",2,2,-1,$fixture,$moveLabel,$itemLabel) -ne ""){throw "new battle"}
$forward=$pilot.GetMethod('ForwardSeeds',$flags)
$sample=$forward.Invoke($null,@([uint32]0,[uint32]37902,[Convert]::ChangeType(1,$forward.GetParameters()[2].ParameterType)))
if(($sample|Select-Object -First 1).ToString('X8') -ne '8FA59FB6'){throw 'Emerald initial seed and advances'}
$tmp=Join-Path $env:TEMP ([guid]::NewGuid().ToString())
New-Item -Type Directory "$tmp/user/config" | Out-Null
$pilot.GetField('root',$flags).SetValue($null,$tmp)
$captureFile=Join-Path $tmp "capture/test.tsv"
$captureType=$a.GetType("CapturePanel")
$debugMode=$a.GetType("Program").GetField("DebugMode",$flags)
$originalMode=$debugMode.GetValue($null)
$privateInstance=[Reflection.BindingFlags]'Instance,NonPublic'
try{
 $debugMode.SetValue($null,$false)
 $stub=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($captureType)
 $captureType.GetMethod("LogCapture",$privateInstance).Invoke($stub,@("open","",0,"","",$null))
 if($captureType.GetField("captureLog",$privateInstance).GetValue($stub)){throw "Release capture logging"}
}finally{$debugMode.SetValue($null,$originalMode)}
$append=$a.GetType("CapturePanel").GetMethod("AppendCapture",$flags)
foreach($eventName in "start","change"){
 $cols=[string[]]@($eventName,"279 42","3","FC11235C","413A769F","1",("test"+[char]9+"value"+[char]10+"line"),"Poke","X0","12","4","","HP","Poke:X0:12")
 $append.Invoke($null,@($captureFile.PSObject.BaseObject,$cols.PSObject.BaseObject))
}
$log=Get-Content $captureFile
if($log.Count -ne 3 -or $log[2].Split([char]9).Count -ne 15 -or $log[2] -notmatch "test value line"){throw "capture debug log"}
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
$cf=New-Object Drawing.Font 'Microsoft YaHei UI',10
$cd=$lib.GetMethod('CreditsDialog',$flags).Invoke($null,@($cf.PSObject.BaseObject))
try{
 $cl=$cd.Controls.Find('sources',$true)[0]
 $urls=@($cl.Controls.Find('project',$true)|ForEach-Object {$_.Tag})
 if($cl.Controls.Find('contributor',$true).Count -ne 7 -or $cd.Controls.Find('filter',$true).Count){throw 'Credits roster'}
 $yuName=[string][char]0x4f59+[char]0x88d5
 $members=@($cl.Controls.Find('contributor',$true)|Where-Object {$_.Text -eq $yuName})
 if($members.Count -ne 1){throw 'Special thanks contributor missing or repeated'}
 $reason=$cl.Controls[$cl.Controls.IndexOf($members[0])+2]
 if($reason.Text -notmatch 'AI Token' -or $reason.Text -notmatch 'Colosseum|\u5706\u5f62\u7ade\u6280\u573a' -or $reason.PreferredWidth -gt 630){throw "Special thanks layout $($reason.Text)"}
 $expected=[regex]::Matches([IO.File]::ReadAllText("$PWD/CREDITS.md"),'https://github\.com/[a-zA-Z0-9_.-]+/[a-zA-Z0-9_.-]+')|ForEach-Object {$_.Value}|Sort-Object -Unique
 if($expected.Count -lt 34 -or ($expected|Where-Object {$_ -notin $urls}) -or ($urls|Sort-Object -Unique).Count -ne $urls.Count){throw "Missing or duplicate project"}
 if($env:PRP_PREVIEW_DIR){
  $cd.ShowInTaskbar=$false
  $cd.Opacity=0
  $cd.Show()
  $cb=New-Object Drawing.Bitmap $cd.Width,$cd.Height
  try{$cd.DrawToBitmap($cb,(New-Object Drawing.Rectangle 0,0,$cd.Width,$cd.Height));$cb.Save("$env:PRP_PREVIEW_DIR/credits.png")}finally{$cb.Dispose()}
 }
 "Credits OK $($expected.Count) repos, $($urls.Count) links"
}finally{$cd.Dispose();$cf.Dispose()}
$exhibit=$lib.GetMethod('DrawExhibitBase',$flags)
foreach($layoutCase in @(@('GC6','Colosseum'),@('BPE','BPEJ'),@('CPU','CPUJ'))){
 $coverFile=Get-ChildItem assets/covers -Filter ('*'+$layoutCase[1]+'.jpg')|Select-Object -First 1
 $coverSample=[Drawing.Image]::FromFile($coverFile.FullName)
 $banner=New-Object Drawing.Bitmap 654,268
 $canvas=[Drawing.Graphics]::FromImage($banner)
 try{
  $accent=$lib.GetMethod('GameColor',$flags).Invoke($null,@($layoutCase[0]))
  $bounds=$exhibit.Invoke($null,@($canvas,(New-Object Drawing.Rectangle 0,0,654,268).PSObject.BaseObject,$coverSample,$accent))
  if($bounds.Left -lt 270 -or $bounds.Right -gt 637 -or $bounds.Height -gt 232 -or [Math]::Abs($bounds.Width-$bounds.Height*$coverSample.Width/$coverSample.Height) -gt 1){throw "Cover bounds $bounds"}
  if($banner.GetPixel(200,130).R -ne 25 -or $banner.GetPixel(0,0).A -ne 0){throw 'Banner control area'}
  foreach($ratio in 1,1.25,1.5,2){
   $scaled=New-Object Drawing.Bitmap ([int](654*$ratio)),([int](268*$ratio))
   $dc=[Drawing.Graphics]::FromImage($scaled)
   try{
    $dc.ScaleTransform($ratio,$ratio)
    $null=$exhibit.Invoke($null,@($dc,(New-Object Drawing.Rectangle 0,0,654,268).PSObject.BaseObject,$coverSample,$accent))
    foreach($column in 239..241){
     $pixel=$scaled.GetPixel([int]($column*$ratio),[int](130*$ratio))
     if([Math]::Abs($pixel.R-25)+[Math]::Abs($pixel.G-37)+[Math]::Abs($pixel.B-54) -gt 4){throw "Banner seam $ratio $pixel"}
    }
   }finally{$dc.Dispose();$scaled.Dispose()}
  }
  if($env:PRP_PREVIEW_DIR){$banner.Save((Join-Path $env:PRP_PREVIEW_DIR ('banner-'+$layoutCase[0]+'.png')))}
 }finally{$canvas.Dispose();$banner.Dispose();$coverSample.Dispose()}
}
$foilDraw=$lib.GetMethod('DrawCoverFoil',$flags)
foreach($size in @(@(363,232),@(260,232),@(180,232))){
 $canvas=New-Object Drawing.Bitmap ($size[0]+8),($size[1]+8)
 $surface=[Drawing.Graphics]::FromImage($canvas)
 try{
  $rect=New-Object Drawing.Rectangle 4,4,$size[0],$size[1]
  foreach($amount in 0,1){
   $surface.Clear([Drawing.Color]::Transparent)
   $foilDraw.Invoke($null,@($surface,$rect,[single]0.6,[single]-0.3,[single]$amount))
   $regions=0
   for($x=0;$x -lt $canvas.Width;$x+=2){
    for($y=0;$y -lt $canvas.Height;$y+=2){
     if(!$canvas.GetPixel($x,$y).A){continue}
     if(!$amount -or !$rect.Contains($x,$y)){throw 'Foil leaked outside cover or visible at rest'}
     $regions=$regions -bor (1 -shl ([int]($x -gt $canvas.Width/2)+2*[int]($y -gt $canvas.Height/2)))
    }
   }
   if($amount -and $regions -ne 15){throw 'Missing cover quadrant'}
  }
 }finally{$surface.Dispose();$canvas.Dispose()}
}
'Cover foil OK'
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
$env:PATH="$PWD\build\Nds;"+$env:PATH
function Test-ExtraSteps($version,$rows,$reports){
 $panel=[Activator]::CreateInstance($t,@($version))
 try{
  $panel.Size=New-Object Drawing.Size 328,234
  $t.GetField('pedometer',$f).SetValue($panel,$true)
  $t.GetField('rotation',$f).SetValue($panel,0)
  $visible=$t.GetProperty('StepView',$f)
  $value=$t.GetProperty('Steps',$f)
  $reset=$t.GetMethod('ResetSteps',$f)
  $field=[string[]]$rows.Clone()
  $field[8]='-'
  $panel.UpdateTeam([string[]]($field+$reports),$null)
  if(!$visible.GetValue($panel) -or $value.GetValue($panel) -ne 100){throw "Missing steps $version"}
  $reset.Invoke($panel,@())
  if($value.GetValue($panel) -ne 0){throw "Reset steps $version"}
  $panel.UpdateTeam($field,$null)
  if($visible.GetValue($panel)){throw "Stale steps $version"}
  $panel.UpdateTeam([string[]]($field+$reports),$null)
  $reset.Invoke($panel,@())
  if($value.GetValue($panel) -ne 100){throw "Restore steps $version"}
  $reset.Invoke($panel,@())
  $panel.UpdateTeam([string[]]($field+($reports -replace ' 100 ',' 107 ')),$null)
  if($value.GetValue($panel) -ne 7){throw "Delta steps $version"}
  $panel.UpdateTeam([string[]]($field+($reports -replace ' 100 ',' 51 ')),$null)
  if($value.GetValue($panel) -ne 51){throw "Rewind steps $version"}
 }finally{$panel.Dispose()}
}
function Test-StatsPages($p,$t,$f,$code){
 $t.GetMethod('ShowCounters',$f).Invoke($p,@())
 $statsView=$t.GetField('counterPanel',$f).GetValue($p)
 $statsBitmap=New-Object Drawing.Bitmap $statsView.Width,$statsView.Height
 try{
  $statsView.DrawToBitmap($statsBitmap,$statsView.ClientRectangle)
  $overview=$statsBitmap.Clone()
  $page=$statsView.Controls.Find("counter2",$true)[0]
  $caption=$page.ForeColor
  $click=[Windows.Forms.Button].GetMethod('OnClick',$f)
  $click.Invoke($page,@([EventArgs]::Empty))
  if($page.ForeColor -eq $caption){throw "Stats page $code"}
  $statsView.DrawToBitmap($statsBitmap,$statsView.ClientRectangle)
  $different=$false
  for($y=30;$y -lt $statsBitmap.Height -and !$different;$y++){
   for($x=0;$x -lt $statsBitmap.Width;$x++){
    if($overview.GetPixel($x,$y) -ne $statsBitmap.GetPixel($x,$y)){$different=$true;break}
   }
  }
  if(!$different){throw "Stats page content $code"}
  $more4=$statsView.Controls.Find("moreStats4",$true)
  if($more4.Count){
   $click.Invoke($more4[0],@([EventArgs]::Empty))
   $list4=$statsView.Controls.Find("recordDetails4",$true)[0]
   $expectedCount=if($code -eq 'CPUJ'){38}else{23}
   if($list4.Items.Count -ne $expectedCount -or $list4.Bottom -gt $more4[0].Top){throw "Record details $code"}
   $statsView.DrawToBitmap($statsBitmap,$statsView.ClientRectangle)
   if($env:PRP_PREVIEW_DIR){$statsBitmap.Save("$env:PRP_PREVIEW_DIR/details4-$code.png")}
   $fields4=$t.GetProperty('StatFields',$f).GetValue($p,$null)
   $fieldName4=$fields4[0].GetType().GetField('name',$f)
   $target4=$fieldName4.GetValue($fields4[$list4.Items[5]])
   foreach($letter in $target4.ToLowerInvariant().ToCharArray()){
    $event4=[Windows.Forms.KeyPressEventArgs]::new($letter)
    [Windows.Forms.Control].GetMethod('OnKeyPress',$f).Invoke($list4,@($event4))
   }
   if($list4.SelectedIndex -lt 0 -or $fieldName4.GetValue($fields4[$list4.SelectedItem]) -ne $target4){throw "Record keyboard lookup $code"}
   $t.GetMethod('RecordHint',$f).Invoke($p,@(0))
   $tip4=$t.GetField('tip',$f).GetValue($p)
   $hint4=$tip4.GetToolTip($list4)
   $detail4=$t.GetField('details5',$f).GetValue($p)
   $detail4[0]++
   $t.GetMethod('RefreshRecordList5',$f).Invoke($p,@())
   if(!$hint4 -or $tip4.GetToolTip($list4) -eq $hint4){throw "Stale counter tooltip $code"}
   $detail4[0]--
  }
  $click.Invoke($statsView.Controls.Find("counter0",$true)[0],@([EventArgs]::Empty))
  if($page.ForeColor -ne $caption){throw "Stats overview $code"}
 }finally{if($overview){$overview.Dispose()};$statsBitmap.Dispose();$statsView.Dispose()}
}
$ef=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$hpPanel=[Activator]::CreateInstance($t,@('BPEJ'))
try{
 $hpSlots=$t.GetField('slots',$f).GetValue($hpPanel)
 $hpSlots[6]=[long[]]@(25,123,5,0,0,0,0,0,0,0,30)
 $recordHp=$t.GetMethod('RecordHp',$f)
 $recent=$t.GetField('hpHistory',$f).GetValue($hpPanel)
 $recordHp.Invoke($hpPanel,@())
 $hpSlots[6][10]=21
 $recordHp.Invoke($hpPanel,@())
 $hpSlots[6][1]=124
 $hpSlots[6][10]=50
 $recordHp.Invoke($hpPanel,@())
 if($recent.Count -ne 1 -or $recent[0] -notmatch '-9 HP'){throw 'HP substitution'}
 1..15 | ForEach-Object {$hpSlots[6][10]++;$recordHp.Invoke($hpPanel,@())}
 if($recent.Count -ne 12 -or $recent[0] -notmatch '\+1 HP'){throw 'HP history'}
 $hpSlots[6]=$null
 $recordHp.Invoke($hpPanel,@())
 $hpSlots[6]=[long[]]@(25,124,5,0,0,0,0,0,0,0,30)
 $recordHp.Invoke($hpPanel,@())
 if($recent.Count){throw 'HP battle reset'}
}finally{$hpPanel.Dispose()}
if($a.GetType('Pilot+TeamPanel+TrackerExtension')){throw 'Lua extensions still loaded'}
foreach($sampleCode in 'BPEJ','CPUJ','IREJ','EKJJ','A2AJ'){
 $previewPanel=[Activator]::CreateInstance($t,@($sampleCode))
 try{
  $previewPanel.Size=New-Object Drawing.Size 328,234
  $t.GetField('displayGender',$f).SetValue($previewPanel,$true)
  $sampleRows=[string[]]@('10 0 0 0 0 0 0 0','','1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10','-','-','-','-','-','-','-1 0')
  $previewPanel.UpdateTeam($sampleRows,$null)
  if($sampleCode -in 'EKJJ','A2AJ'){
   $liveRows=$sampleRows.Clone()
   foreach($change in @(@(0,2,66,534),@(1,15,181,634),@(2,2,70,634),@(0,2,66,534))){
    $liveRows[8]=($liveRows[2] -replace '^1 ','6 ')+" 0 0 0 0 0 0 0 0 0 0 0 0 7 8 9 5 4 6 6 0 $($change[0]) 9 $($change[1]) $($change[2])"
    $previewPanel.UpdateTeam($liveRows,$null)
    $shown=$t.GetField('slots',$f).GetValue($previewPanel)[6]
    $metaCtr=$t.GetMethod('MemberData',$f).Invoke($previewPanel,(,$shown.PSObject.BaseObject))
    if($metaCtr[1] -ne $change[3] -or $metaCtr[3] -ne $change[1] -or $shown[11] -ne $change[2]){throw "CTR form change $sampleCode $change"}
    $keyCtr=$t.GetMethod('LearnKey',$f).Invoke($previewPanel,(,$shown.PSObject.BaseObject))
    if($keyCtr -ne @(6,32961,32962)[$change[0]]){throw "CTR form moves $sampleCode $change"}
   }
   $liveRows[8]=$liveRows[2]+' 0 0 0 0 0 0 0 0 0 0 0 0 7 8 9 5 4 6 6 0 0 17 9 26'
   $previewPanel.UpdateTeam($liveRows,$null)
   $t.GetField('pick',$f).SetValue($previewPanel,6)
   $stageVisible=$t.GetProperty('StageView',$f)
   if(!$stageVisible.GetValue($previewPanel)){throw "CTR stage UI $sampleCode"}
   $activeCtr=$t.GetProperty('ViewedMember',$f).GetValue($previewPanel)
   $liveTypes=$t.GetMethod('MemberData',$f).Invoke($previewPanel,(,$activeCtr.PSObject.BaseObject))
   if($activeCtr.Length -ne 41 -or $activeCtr[11] -ne 26 -or $liveTypes[2] -ne 17 -or $liveTypes[3] -ne 9){throw "CTR type override $sampleCode"}
   $ctrMatch=$t.GetMethod('LiveMatchup',$f)
   $ctrArgs=@(4,0,$activeCtr.PSObject.BaseObject,$liveTypes.PSObject.BaseObject)
   $abilityOption=$t.GetField('includeAbility',$f)
   $priorAbility=$abilityOption.GetValue($previewPanel)
   $abilityOption.SetValue($previewPanel,$true)
   if($ctrMatch.Invoke($previewPanel,$ctrArgs) -ne 0){throw "CTR Levitate $sampleCode"}
   $ctrArgs[1]=104
   if($ctrMatch.Invoke($previewPanel,$ctrArgs) -ne 2){throw "CTR Mold Breaker $sampleCode"}
   $abilityOption.SetValue($previewPanel,$false)
   $ctrArgs[1]=0
   if($ctrMatch.Invoke($previewPanel,$ctrArgs) -ne 2){throw "CTR type only $sampleCode"}
   $abilityOption.SetValue($previewPanel,$priorAbility)
   $attackCtr=$t.GetMethod('AttackMatchup',$f)
   $abilityOption.SetValue($previewPanel,$true)
   foreach($example in @(@(573,14,0,10,10,2),@(573,14,0,10,2,4),@(573,14,0,2,10,4),@(573,14,25,10,10,2),@(560,1,0,11,11,2),@(560,1,0,7,7,0),@(560,1,0,5,5,1),@(560,1,25,5,5,0),@(58,14,0,10,10,0.5))){
    if($attackCtr.Invoke($previewPanel,@($example[0],$example[1],0,$example[2],$example[3],$example[4])) -ne $example[5]){throw "CTR move matchup $sampleCode $example"}
   }
   $abilityOption.SetValue($previewPanel,$priorAbility)
   $liveAttack=$t.GetMethod('MoveFactor',$f)
   $tempTarget=$activeCtr.Clone()
   foreach($sample in @(@(89,541,65,9,9,0),@(89,541,103,9,9,2),@(89,278,26,2,9,1),@(89,278,26,9,9,2),@(614,541,26,9,9,2),@(614,0,65,9,2,1),@(614,0,65,2,11,1),@(89,0,65,9,2,0))){
    $tempTarget[20]=$sample[1];$tempTarget[11]=$sample[2]
    if($liveAttack.Invoke($previewPanel,@($sample[0],4,104,$tempTarget.PSObject.BaseObject,[int[]]@(0,0,$sample[3],$sample[4]))) -ne $sample[5]){throw "CTR grounding $sampleCode $sample"}
   }
   $loggedCtr=$t.GetField('records',$f).GetValue($previewPanel)
   if($loggedCtr['1-0000007B-00000000-00000000'][11] -ne 0){throw "CTR temporary ability logged $sampleCode"}
   $battleImage=[Drawing.Bitmap]::new($previewPanel.Width,$previewPanel.Height)
   try{
    foreach($kind in 'Home','Battle'){
     $view=$t.GetField('page',$f)
     $view.SetValue($previewPanel,[Enum]::Parse($view.FieldType,$kind))
     $previewPanel.DrawToBitmap($battleImage,$previewPanel.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$battleImage.Save("$env:PRP_PREVIEW_DIR/ctr-$kind-$sampleCode.png")}
    }
   }finally{$battleImage.Dispose()}
   $view.SetValue($previewPanel,[Enum]::Parse($view.FieldType,'Home'))
   $previewPanel.UpdateTeam($sampleRows,$null)
   if($stageVisible.GetValue($previewPanel)){throw "Stale CTR stage $sampleCode"}
  }
  $histPanel=[Activator]::CreateInstance($t,@($sampleCode))
  try{
   $histPanel.Size=$previewPanel.Size
   $histRows=$sampleRows.Clone()
   $histRows[8]=$histRows[2].Replace('1 123 ','4 222 ')
   $histPanel.UpdateTeam($histRows,$null)
   $histRows[2]=$histRows[2].Replace('1 10 45 10 52 10 242 10','2 10 3 10 4 10 242 10')
   $histPanel.UpdateTeam($histRows,$null)
   $hv=$t.GetField('page',$f)
   $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'History'))
   $t.GetField('pick',$f).SetValue($histPanel,0)
   if($sampleCode -in 'CPUJ','IREJ'){
    $pickHist=$t.GetField('pick',$f)
    $pickHist.SetValue($histPanel,6)
    $switchHist=$t.GetMethod('OnMouseDown',$f)
    $buttonHist=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,205,44,0)
    $switchHist.Invoke($histPanel,@($buttonHist))
    if(!$t.GetField('speciesHistory',$f).GetValue($histPanel)){throw "History group $sampleCode"}
    $speciesRows=$t.GetMethod('HistoryRows',$f).Invoke($histPanel,@())
    $foeSample=$t.GetProperty('ViewedMember',$f).GetValue($histPanel).Clone()
    $foeSample[2]=100
    if($speciesRows.Count -ne 4){throw "History moves $sampleCode"}
    $tmpHistory=[IO.Path]::GetTempFileName()
    $probeHistory=[Activator]::CreateInstance($t,@($sampleCode))
    try{
     $fileFieldHist=$t.GetField('recordFile',$f)
     $fileFieldHist.SetValue($probeHistory,$tmpHistory)
     $writeHist=$t.GetMethod('LogMember',$f)
     $usedHist=$t.GetField('foeMoves',$f)
     $snapHist=$foeSample.Clone()
     $snapHist[2]=5
     $snapHist[13]=35;$snapHist[15]=40;$snapHist[17]=25;$snapHist[19]=15
     $writeHist.Invoke($probeHistory,@($snapHist.PSObject.BaseObject,$true))
     if($usedHist.GetValue($probeHistory).Count){throw "Full PP recorded $sampleCode"}
     $snapHist[13]=34;$snapHist[15]=-1;$snapHist[17]=26
     $writeHist.Invoke($probeHistory,@($snapHist.PSObject.BaseObject,$true))
     $speciesId=[long]$snapHist[0]
     $seenHist=$usedHist.GetValue($probeHistory)[$speciesId]
     if($seenHist.Count -ne 1 -or $seenHist[0].id -ne 1){throw "Spent PP detection $sampleCode"}
     $snapHist[15]=39;$snapHist[17]=24;$snapHist[19]=0
     $writeHist.Invoke($probeHistory,@($snapHist.PSObject.BaseObject,$true))
     $snapHist[12]=33;$snapHist[13]=1;$snapHist[2]=9
     $snapHist[15]=40;$snapHist[17]=25;$snapHist[19]=15
     $writeHist.Invoke($probeHistory,@($snapHist.PSObject.BaseObject,$true))
     if(($seenHist.id -join ',') -ne '33,1,45,52'){throw "Fifth tracked move $sampleCode"}
     $t.GetMethod('SwitchLog',$f).Invoke($probeHistory,@($null))
     $fileFieldHist.SetValue($probeHistory,$tmpHistory)
     $t.GetMethod('ReadRecords',$f).Invoke($probeHistory,@($tmpHistory,$false))
     $replayed=$usedHist.GetValue($probeHistory)[$speciesId]
     if(($replayed.id -join ',') -ne '33,1,45,52' -or $replayed[0].lastLevel -ne 9){throw "Move replay $sampleCode"}
    }finally{$probeHistory.Dispose();[IO.File]::Delete($tmpHistory)}
    $candidate=$speciesRows[0]
    $candidate.SeenAt(2)
    $checkStar=$t.GetMethod('MoveMayBeReplaced',$f)
    if($checkStar.Invoke($histPanel,@($speciesRows,0,$foeSample.PSObject.BaseObject))){throw "Current move starred $sampleCode"}
    $foeSample[12]=0
    if(!$checkStar.Invoke($histPanel,@($speciesRows,0,$foeSample.PSObject.BaseObject))){throw "Missing history star $sampleCode"}
    # Equal observation levels share a rank. Two moves learned on one level
    # must each count towards displacing earlier entries (MoveUtils.getStars).
    $rankRows=[Activator]::CreateInstance($speciesRows.GetType())
    foreach($ageRow in $speciesRows){$rankRows.Add($ageRow.Snapshot())}
    foreach($ageRow in $rankRows){$ageRow.lastLevel=8}
    $rankRows[0].lastLevel=5
    $rankMon=$foeSample.Clone()
    for($mi=12;$mi -le 18;$mi+=2){$rankMon[$mi]=0}
    $levelsForRank=$t.GetField('moveLevels',$f).GetValue($histPanel)
    $realLevels=$levelsForRank.ToArray()
    try{
     $levelsForRank.Clear()
     $levelsForRank.Add(8)
     $levelsForRank.Add(9)
     foreach($indexForRank in 1,2,3){
      if($checkStar.Invoke($histPanel,@($rankRows,$indexForRank,$rankMon.PSObject.BaseObject))){throw "Premature replacement $sampleCode"}
     }
     $levelsForRank.Add(9)
     foreach($indexForRank in 1,2,3){
      if(!$checkStar.Invoke($histPanel,@($rankRows,$indexForRank,$rankMon.PSObject.BaseObject))){throw "Tied replacement $sampleCode"}
     }
    }finally{$levelsForRank.Clear();$levelsForRank.AddRange($realLevels)}
    $liveHistory=$t.GetProperty('ViewedMember',$f).GetValue($histPanel)
    $priorLevel=$liveHistory[2]
    $priorMove=$liveHistory[12]
    $historyShot=[Drawing.Bitmap]::new($histPanel.Width,$histPanel.Height)
    try{
     $liveHistory[2]=100
     $liveHistory[12]=0
     $histPanel.DrawToBitmap($historyShot,$histPanel.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$historyShot.Save("$env:PRP_PREVIEW_DIR/species-history-$sampleCode.png")}
    }finally{$historyShot.Dispose();$liveHistory[2]=$priorLevel;$liveHistory[12]=$priorMove}
    $trackPref=$t.GetField('trackedFoeMoves',$f)
    $ppPref=$t.GetField('actualPP',$f)
    $priorPP=$ppPref.GetValue($histPanel)
    $priorTrack=$trackPref.GetValue($histPanel)
    $shownMove=$t.GetMethod('ScreenMove',$f)
    $shownPP=$t.GetMethod('ScreenPP',$f)
    $screenShot=[Drawing.Bitmap]::new($histPanel.Width,$histPanel.Height)
    $backupMon=$liveHistory.Clone()
    try{
     $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'Home'))
     $trackPref.SetValue($histPanel,$true)
     $ppPref.SetValue($histPanel,$true)
     $liveHistory[2]=100
     $liveHistory[12]=45;$liveHistory[13]=7;$liveHistory[14]=33
     if($shownMove.Invoke($histPanel,@(0)) -ne 1 -or $shownMove.Invoke($histPanel,@(1)) -ne 45){throw "Tracked order $sampleCode"}
     if($shownPP.Invoke($histPanel,@($liveHistory.PSObject.BaseObject,0,'35')) -ne '35' -or $shownPP.Invoke($histPanel,@($liveHistory.PSObject.BaseObject,1,'40')) -ne '7'){throw "Tracked PP $sampleCode"}
     $histPanel.DrawToBitmap($screenShot,$histPanel.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$screenShot.Save("$env:PRP_PREVIEW_DIR/tracked-$sampleCode.png")}
     if($t.GetMethod('MoveHoverText',$f).Invoke($histPanel,@(10)) -notmatch '\*'){throw "Missing tracked hover $sampleCode"}
     $pinFlag=$t.GetField('allowPin',$f)
     $oldPinFlag=$pinFlag.GetValue($histPanel)
     $pinFlag.SetValue($histPanel,$true)
     $toggleSnapshot=$t.GetMethod('TogglePin',$f)
     $historyMethod=$t.GetMethod('HistoryRows',$f)
     $groupFlag=$t.GetField('speciesHistory',$f)
     $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'History'))
     $speciesLink=$t.GetMethod('HistoryLink',$f)
     for($slotIndex=0;$slotIndex -lt 4;$slotIndex++){
      if($speciesLink.Invoke($histPanel,@($slotIndex)) -ne $shownMove.Invoke($histPanel,@($slotIndex))){throw "Species history order $sampleCode $slotIndex"}
     }
     $groupFlag.SetValue($histPanel,$false)
     $individualLive=$historyMethod.Invoke($histPanel,@())
     $individualSize=$individualLive.Count
     $groupFlag.SetValue($histPanel,$true)
     $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'Home'))
     $toggleSnapshot.Invoke($histPanel,@(6))
     $savedList=$speciesRows.ToArray()
     $savedLevel=$speciesRows[0].lastLevel
     try{
      $speciesRows[0].lastLevel=100
      $speciesRows.Clear()
      $speciesRows.Add($savedList[1])
      $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'History'))
      $lockedRows=$historyMethod.Invoke($histPanel,@())
      for($slotIndex=0;$slotIndex -lt 4;$slotIndex++){
       if($speciesLink.Invoke($histPanel,@($slotIndex)) -ne $savedList[$slotIndex].id){throw "Locked history order $sampleCode $slotIndex"}
      }
      if($speciesLink.Invoke($histPanel,@(4)) -ne 0){throw "Empty history row $sampleCode"}
      if($lockedRows.Count -ne 4 -or $lockedRows[0].lastLevel -ne $savedLevel){throw "Frozen species history $sampleCode"}
      $groupFlag.SetValue($histPanel,$false)
      $individualLive.Add($savedList[0])
      try{
       if(!$individualSize -or $historyMethod.Invoke($histPanel,@()).Count -ne $individualSize){throw "Frozen individual history $sampleCode"}
      }finally{$individualLive.RemoveAt($individualSize)}
      $groupFlag.SetValue($histPanel,$true)
      $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'Home'))
      $lockedMember=$t.GetProperty('ViewedMember',$f).GetValue($histPanel)
      if($shownMove.Invoke($histPanel,@(0)) -ne 1 -or $shownMove.Invoke($histPanel,@(1)) -ne 45){throw "Locked move order $sampleCode"}
      if($shownPP.Invoke($histPanel,@($lockedMember.PSObject.BaseObject,1,'40')) -ne '7'){throw "Locked PP $sampleCode"}
      if($t.GetMethod('MoveHoverText',$f).Invoke($histPanel,@(10)) -notmatch '\*'){throw "Locked move age $sampleCode"}
      $histPanel.DrawToBitmap($screenShot,$histPanel.ClientRectangle)
      $toggleSnapshot.Invoke($histPanel,@(6))
      if($shownMove.Invoke($histPanel,@(0)) -ne 45 -or $t.GetField('pinnedMoves',$f).GetValue($histPanel)){throw "Unlock move history $sampleCode"}
     }finally{
      $pinFlag.SetValue($histPanel,$oldPinFlag)
      $speciesRows.Clear()
      $savedList[0].lastLevel=$savedLevel
      $speciesRows.AddRange($savedList)
     }
     # The species log may contain Hidden Power learned by a different individual.
     $hiddenRecord=[Activator]::CreateInstance($speciesRows[0].GetType(),@(237,'Hidden Power'))
     $hiddenRecord.SeenAt(12)
     $oldHidden=$t.GetField('hideValues',$f).GetValue($histPanel)
     $hiddenElement=$t.GetMethod('MoveType',$f)
     $hiddenDamage=$t.GetMethod('MovePower',$f)
     try{
      $t.GetField('hideValues',$f).SetValue($histPanel,$false)
      $pinFlag.SetValue($histPanel,$true)
      $speciesRows.Clear()
      $speciesRows.Add($hiddenRecord)
      foreach($locked in $false,$true){
       if($locked){$toggleSnapshot.Invoke($histPanel,@(6));$speciesRows.Clear()}
       $memberHP=$t.GetProperty('ViewedMember',$f).GetValue($histPanel).PSObject.BaseObject
       if($shownMove.Invoke($histPanel,@(0)) -ne 237 -or
          $hiddenElement.Invoke($histPanel,@(237,$memberHP)) -ne -1 -or
          $hiddenDamage.Invoke($histPanel,@(237,$memberHP,0,'1')) -ne 'VAR'){throw "Tracked Hidden Power $sampleCode $locked"}
       $histPanel.DrawToBitmap($screenShot,$histPanel.ClientRectangle)
      }
      $trackPref.SetValue($histPanel,$false)
      if($hiddenElement.Invoke($histPanel,@(237,$memberHP)) -lt 0 -or
         $hiddenDamage.Invoke($histPanel,@(237,$memberHP,0,'1')) -eq 'VAR'){throw "Direct Hidden Power $sampleCode"}
     }finally{
      if($t.GetField('pinnedFoe',$f).GetValue($histPanel)){$toggleSnapshot.Invoke($histPanel,@(6))}
      $trackPref.SetValue($histPanel,$true)
      $pinFlag.SetValue($histPanel,$oldPinFlag)
      $t.GetField('hideValues',$f).SetValue($histPanel,$oldHidden)
      $speciesRows.Clear();$speciesRows.AddRange($savedList)
     }
     $liveHistory[0]=7
     if($shownMove.Invoke($histPanel,@(0)) -ne 0 -or $t.GetMethod('HitBody',$f).Invoke($histPanel,@(60,157)) -eq 10){throw "Untracked slot selectable $sampleCode"}
     $histPanel.DrawToBitmap($screenShot,$histPanel.ClientRectangle)
     $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'Coverage'))
     $trackedTypes=$t.GetField('customTypes',$f).GetValue($histPanel)
     $t.GetMethod('CurrentCoverage',$f).Invoke($histPanel,@())
     if($trackedTypes.Count){throw "Coverage exposed untracked foe $sampleCode"}
     $refreshTracked=$t.GetMethod('RefreshOptions',$f)
     $trackPref.SetValue($histPanel,$false)
     $refreshTracked.Invoke($histPanel,@())
     if(!$trackedTypes.Contains(0)){throw "Coverage missing live moves $sampleCode"}
     $trackPref.SetValue($histPanel,$true)
     $refreshTracked.Invoke($histPanel,@())
     if($trackedTypes.Count){throw "Coverage stale after restoring tracking $sampleCode"}
     $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'Home'))
     $liveHistory[0]=$backupMon[0]
     $ppPref.SetValue($histPanel,$false)
     if($shownPP.Invoke($histPanel,@($liveHistory.PSObject.BaseObject,1,'40')) -ne '40'){throw "Hidden tracked PP $sampleCode"}
     $trackPref.SetValue($histPanel,$false)
     if($shownMove.Invoke($histPanel,@(0)) -ne 45){throw "Live order $sampleCode"}
    }finally{
     $screenShot.Dispose()
     $backupMon.CopyTo($liveHistory,0)
     $trackPref.SetValue($histPanel,$priorTrack)
     $ppPref.SetValue($histPanel,$priorPP)
     $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'History'))
    }
    $candidate.SeenAt(1)
    if($checkStar.Invoke($histPanel,@($speciesRows,0,$foeSample.PSObject.BaseObject))){throw "Level one star $sampleCode"}
    $switchHist.Invoke($histPanel,@($buttonHist))
    $pickHist.SetValue($histPanel,0)
   }
   $link=$t.GetMethod('HistoryLink',$f)
   $hh=$t.GetMethod('HitBody',$f)
   $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'Home'))
   $t.GetMethod('OnMouseDown',$f).Invoke($histPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,15,140,0)))
   if($hv.GetValue($histPanel).ToString() -ne 'History'){throw "History shortcut $sampleCode"}
   $t.GetMethod('BackPanel',$f).Invoke($histPanel,@())
   if($hv.GetValue($histPanel).ToString() -ne 'Home'){throw "History return $sampleCode"}
   if($sampleCode -eq 'BPEJ'){
    if($hh.Invoke($histPanel,@(15,140)) -ne 26 -or $hh.Invoke($histPanel,@(68,140)) -ne 51){throw 'GBA move header targets'}
    $headerEdge=$t.GetMethod('MoveHistoryEdge',[Reflection.BindingFlags]'NonPublic,Static')
    $englishHeader=$a.GetType('UI').GetField('English',[Reflection.BindingFlags]'NonPublic,Static').GetValue($null)
    $edgeHeader=$headerEdge.Invoke($null,@($englishHeader))
    if($hh.Invoke($histPanel,@(($edgeHeader-1),140)) -ne 26 -or $hh.Invoke($histPanel,@($edgeHeader,140)) -ne 51){throw "Move header boundary $edgeHeader"}
    $historyClick=$t.GetMethod('OnMouseDown',$f)
    $historyClick.Invoke($histPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,15,140,0)))
    if($hv.GetValue($histPanel).ToString() -ne 'History'){throw 'GBA move header navigation'}
    $historyList=$t.GetMethod('HistoryRows',$f).Invoke($histPanel,@())
    $beforeCount=$historyList.Count
    $observed=[long[]]$t.GetProperty('ViewedMember',$f).GetValue($histPanel).Clone()
    $observed[2]=100
    $t.GetMethod('Observe',$f).Invoke($histPanel,@($observed.PSObject.BaseObject,$false))
    if($historyList.Count -ne $beforeCount -or $historyList[$beforeCount-1].text -notmatch '100 '){throw 'Move observation range'}
    $otherMoveMon=$observed.Clone()
    $otherMoveMon[1]+=12345
    $otherMoveMon[2]=1
    $otherMoveMon[12]=85
    $t.GetMethod('Observe',$f).Invoke($histPanel,@($otherMoveMon.PSObject.BaseObject,$false))
    if($historyList.Count -ne $beforeCount -or $historyList[$beforeCount-1].text -match '^Lv\.1\D'){throw 'Distinct PID move history'}
    $t.GetMethod('BackPanel',$f).Invoke($histPanel,@())
    $opponent=$histRows.Clone()
    $opponent[8]=($opponent[8] -replace '^4 ','19 ')+' 0'
    $histPanel.UpdateTeam($opponent,$null)
    $t.GetField('pick',$f).SetValue($histPanel,6)
    $rattata=$t.GetProperty('ViewedMember',$f).GetValue($histPanel)
    $alt=$t.GetMethod('AlternateAbility',$f)
    if($alt.Invoke($histPanel,(,$rattata.PSObject.BaseObject)) -ne 62 -or $hh.Invoke($histPanel,@(90,85)) -ne 88 -or $hh.Invoke($histPanel,@(90,99)) -ne 47){throw 'GBA upper and lower abilities'}
    $rattata[11]=1
    if($alt.Invoke($histPanel,(,$rattata.PSObject.BaseObject)) -ne 50){throw 'GBA reverse ability'}
    $rattata[20]=1
    if($hh.Invoke($histPanel,@(90,85)) -ne 87){throw 'GBA item priority'}
    $histPanel.UpdateTeam($histRows,$null)
    $t.GetField('pick',$f).SetValue($histPanel,0)
   }
   $statsToggle=$t.GetField('statsOpen',$f)
   $statsToggle.SetValue($histPanel,$true)
   $copyStat=$t.GetMethod('StatCopyText',$f)
   $member=$t.GetProperty('ViewedMember',$f).GetValue($histPanel)
   $oldIV=$member[3]
   $member[3]=31+30*32+29*1024+28*32768+31*1048576+30*33554432
   if($hh.Invoke($histPanel,@(20,222)) -ne 58 -or $hh.Invoke($histPanel,@(205,222)) -ne 59 -or $hh.Invoke($histPanel,@(90,169)) -ne 59 -or $hh.Invoke($histPanel,@(205,142)) -ne 14){throw "IV hit $sampleCode"}
   if($copyStat.Invoke($histPanel,@(58)) -ne '0000007B' -or $copyStat.Invoke($histPanel,@(59)) -ne '31/30/29/31/30/28'){throw "PID IV copy $sampleCode"}
   if($t.GetMethod('IvSummary',$flags).Invoke($null,@([long]$member[3])) -ne '2V  2U'){throw "IV summary $sampleCode"}
   $hoverField=$t.GetField('hover',$f)
   $statTip=$t.GetField('tip',$f).GetValue($histPanel)
   $refreshStat=$t.GetMethod('RefreshStatHover',$f)
   $hoverField.SetValue($histPanel,59)
   $refreshStat.Invoke($histPanel,@())
   if(!$statTip.GetToolTip($histPanel).Contains('31/30/29/31/30/28')){throw "IV tooltip $sampleCode"}
   $member[3]=0
   $refreshStat.Invoke($histPanel,@())
   if(!$statTip.GetToolTip($histPanel).Contains('0/0/0/0/0/0')){throw "stale IV tooltip $sampleCode"}
   $member[3]=$oldIV
   $statsToggle.SetValue($histPanel,$false)
   $refreshStat.Invoke($histPanel,@())
   if($statTip.GetToolTip($histPanel) -or $hoverField.GetValue($histPanel) -ne -1){throw "hidden IV tooltip $sampleCode"}
   if($copyStat.Invoke($histPanel,@(58))){throw 'Inactive copy'}
   $itemDisplay=$t.GetField('showItem',$f)
   $wasShown=$itemDisplay.GetValue($histPanel)
   $itemSlots=$t.GetField('slots',$f).GetValue($histPanel)
   $itemIndex=$t.GetField('pick',$f).GetValue($histPanel)
   $itemSlots[$itemIndex]=[long[]]($member+@(1))
   $itemDisplay.SetValue($histPanel,$true)
   if($hh.Invoke($histPanel,@(70,90)) -ne 87 -or $hh.Invoke($histPanel,@(70,95)) -ne 47 -or !$copyStat.Invoke($histPanel,@(87))){throw "Held item target $sampleCode"}
   $hoverField.SetValue($histPanel,87)
   $itemSlots[$itemIndex][20]=159
   $refreshStat.Invoke($histPanel,@())
   $itemText=$statTip.GetToolTip($histPanel)
   if($itemText.Contains('Confuses') -ne ($sampleCode -in 'CPUJ','IREJ')){throw "Held description $sampleCode $itemText"}
   if($copyStat.Invoke($histPanel,@(87)) -ne $t.GetMethod('Item',$f).Invoke($histPanel,@([long]159))){throw "Held copy $sampleCode"}
   if($sampleCode -in 'CPUJ','IREJ'){
    if(($itemText -split '\r?\n' | Where-Object {$_.Length -gt 52})){throw "Held wrap $sampleCode"}
    $itemSlots[$itemIndex][20]=116
    $refreshStat.Invoke($histPanel,@())
    $changed=$statTip.GetToolTip($histPanel)
    if($changed.Contains('Confuses') -or $changed.Contains('Genesect') -ne ($sampleCode -eq 'IREJ')){throw "Stale held description $sampleCode $changed"}
   }
   $itemDisplay.SetValue($histPanel,$false)
   $refreshStat.Invoke($histPanel,@())
   if($statTip.GetToolTip($histPanel)){throw "Hidden held description $sampleCode"}
   if($hh.Invoke($histPanel,@(70,90)) -eq 87 -or $copyStat.Invoke($histPanel,@(87))){throw "Hidden item $sampleCode"}
   $itemSlots[$itemIndex]=$member
   $itemDisplay.SetValue($histPanel,$wasShown)
   $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'History'))
   $wheel={param($hostPanel,$amount)
    $t.GetMethod('OnMouseWheel',$f).Invoke($hostPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,100,110,$amount)))
   }
   $offset=$t.GetField('scroll',$f)
   foreach($kind in 'Seen','History'){
    $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,$kind))
    $entries=$t.GetMethod('HistoryRows',$f).Invoke($histPanel,@())
    $originalCount=$entries.Count
    if(!$originalCount){throw "Missing $kind fixture $sampleCode"}
    $loopHistory=$kind -eq 'History' -and $sampleCode -match '^(AX|BP)'
    $pageSize=if($loopHistory){7}else{6}
    while($entries.Count -le $pageSize){$entries.Add($entries[0])}
    if($hh.Invoke($histPanel,@(30,190)) -ne $(if($loopHistory){156}else{155})){throw "Last visible row $kind $sampleCode"}
    & $wheel $histPanel -120
    if($offset.GetValue($histPanel) -ne $pageSize){throw "Second $kind page $sampleCode"}
    if($kind -eq 'History' -and $t.GetProperty('NdsRows',$f).GetValue($histPanel)){
     $t.GetMethod('OnMouseMove',$f).Invoke($histPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,30,68,0)))
     $historyGrid=$t.GetField('moveGrid',$f).GetValue($histPanel)
     if(!$historyGrid.GetToolTip($histPanel)){throw "History move grid $sampleCode"}
     & $wheel $histPanel 120
     if($historyGrid.GetToolTip($histPanel)){throw "Stale history grid $sampleCode"}
     & $wheel $histPanel -120
    }
    & $wheel $histPanel -120
    if($loopHistory){
     if($offset.GetValue($histPanel) -ne 0 -or $hh.Invoke($histPanel,@(20,210)) -ne 41){throw "History wrap $sampleCode"}
     & $wheel $histPanel 120
     if($offset.GetValue($histPanel) -ne 7){throw "History reverse wrap $sampleCode"}
    }elseif($offset.GetValue($histPanel) -ne 6 -or $hh.Invoke($histPanel,@(290,210)) -ne -1){throw "Last $kind page $sampleCode"}
    & $wheel $histPanel 120
    if($offset.GetValue($histPanel) -ne 0 -or (!$loopHistory -and $hh.Invoke($histPanel,@(20,210)) -ne -1)){throw "First $kind page $sampleCode"}
    $entries.RemoveRange($originalCount,($entries.Count-$originalCount))
   }
   $pageSize=$t.GetProperty('HistorySize',$f).GetValue($histPanel)
   if($pageSize -eq 7){$entries.Insert(1,$entries[0])}
   $historyY=if($pageSize -eq 7){90}else{68}
   if($pageSize -eq 7){
    if($hh.Invoke($histPanel,@(30,68)) -ne 51 -or $hh.Invoke($histPanel,@(($histPanel.Width-90),42)) -ne 45){throw "History levels or lookup $sampleCode"}
    $historyBitmap=New-Object Drawing.Bitmap $histPanel.Width,234
    try{$histPanel.DrawToBitmap($historyBitmap,$histPanel.ClientRectangle)}finally{$historyBitmap.Dispose()}
    if(!$t.GetField('moveLevels',$f).GetValue($histPanel).Count){throw "History missing levels $sampleCode"}
   }
   if($link.Invoke($histPanel,@(0)) -ne 4 -or $hh.Invoke($histPanel,@(30,$historyY)) -ne 150){throw "History lookup $sampleCode"}
   if($sampleCode -in 'BPEJ','CPUJ','IREJ'){
    $t.GetMethod('ShowOptions',$f).Invoke($histPanel,@(3))
    $opts=$t.GetField('optionsPanel',$f).GetValue($histPanel)
    $nextBtn=$opts.Controls.Find('padButton7',$true)[0]
    $nextBtn.SelectedIndex=9
    if($nextBtn.SelectedIndex -ne 8 -or !$opts.Controls.Find('padConflict',$true)[0].Text){throw "Pad conflict $sampleCode"}
    $nextBtn.SelectedIndex=0
    $savedPad=$t.GetMethod('ExportOptions',$f).Invoke($histPanel,@())
    $opts.Controls.Find('resetPad',$true)[0].PerformClick()
    if($nextBtn.SelectedIndex -ne 8){throw "Pad reset $sampleCode"}
    $opts.Dispose()
    $t.GetMethod('LoadOptions',$f).Invoke($histPanel,(,$savedPad))
    $flag=if($sampleCode -eq 'BPEJ'){'gbaPad'}else{'ndsPad'}
    $t.GetField($flag,$f).SetValue($histPanel,$true)
    foreach($key in 0,8,0,1){$t.GetMethod('HandlePad',$f).Invoke($histPanel,@($key))}
    if($t.GetField('scroll',$f).GetValue($histPanel) -ne $pageSize){throw "Pad paging $sampleCode"}
   }else{$t.GetField('scroll',$f).SetValue($histPanel,$pageSize)}
   if($link.Invoke($histPanel,@(0)) -ne 1 -or $hh.Invoke($histPanel,@(30,112)) -ne -1){throw "History page $sampleCode"}
   if($pageSize -eq 7){$entries.RemoveAt(1)}
   $known=$t.GetMethod('KnowsMove',[Reflection.BindingFlags]'Static,NonPublic')
   $hm=$t.GetField('slots',$f).GetValue($histPanel)[0]
   if($known.Invoke($null,@($hm.PSObject.BaseObject,1)) -or !$known.Invoke($null,@($hm.PSObject.BaseObject,242))){throw "History move replacement $sampleCode"}
   $t.GetField('scroll',$f).SetValue($histPanel,0)
   foreach($section in 'History','Seen'){
    $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,$section))
    $historyY=if($section -eq 'History' -and $pageSize -eq 7){90}else{68}
    $expectedLink=if($section -eq 'Seen' -and $sampleCode -eq 'BPEJ'){19}else{4}
    if($link.Invoke($histPanel,@(0)) -ne $expectedLink){throw "History link $section $sampleCode"}
    if($hh.Invoke($histPanel,@(($histPanel.Width-35),44)) -ne 16){throw "History back $section $sampleCode"}
    $t.GetMethod('OnMouseDown',$f).Invoke($histPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,30,$historyY,0)))
    $opened=$t.GetField('dexPanel',$f).GetValue($histPanel)
    if(!$opened -or $opened.IsDisposed){throw "History click $section $sampleCode"}
    $opened.Dispose()
   }
   if($sampleCode -eq 'BPEJ'){
    $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'Home'))
    $t.GetField('gbaPad',$f).SetValue($histPanel,$true)
    $histRows[9]='0 0'
    $hstat=$t.GetField('padStat',$f)
    $hmarks=$t.GetField('marks',$f).GetValue($histPanel)
    foreach($batch in @('1 1 0','9 1 0 2 8 3 0 4 512 5 0 6 256 9 0','159 9 0','161 159 0 160 256 161 0','3 3 512')){
     $n=$batch.Split(' ')[0]
     $histRows[0]="$n 0 0 0 0 0 0 0"
     $histPanel.UpdateTeam([string[]]($histRows+@('pal-keys 0',"pal-history $batch")),$null)
     if($n -eq '9' -and $hstat.GetValue($histPanel) -ne 0){throw 'GBA pad missed short press'}
     if($n -in '159','161','3' -and $hstat.GetValue($histPanel) -ne -1){throw "GBA pad expiry $n"}
     if($n -ne '1' -and $hmarks[4][0] -ne '+'){throw "GBA mark repeated $n"}
    }
    $quick=$t.GetMethod('HandlePad',$f)
    $panelField=$t.GetField('dexPanel',$f)
    if(!$panelField.GetValue($histPanel)){throw 'GBA expired mark should open wild dex'}
    $quick.Invoke($histPanel,@(513)) # Next page was remapped to A
    if($panelField.GetValue($histPanel)){throw 'GBA pad back'}
    $stepPad=$t.GetMethod('AdvanceGbaPad',$f)
    $visiblePad=$t.GetProperty('PadHighlightVisible',$f)
    foreach($padKey in 0,512,0,512){$stepPad.Invoke($histPanel,@($padKey,1))}
    if($hstat.GetValue($histPanel) -ne 1){throw 'GBA select attack'}
    $stepPad.Invoke($histPanel,@(0,30))
    if($visiblePad.GetValue($histPanel) -or $hstat.GetValue($histPanel) -ne 1){throw 'GBA blink'}
    $stepPad.Invoke($histPanel,@(0,120))
    if($hstat.GetValue($histPanel) -ne -1){throw 'GBA timeout'}
    $stepPad.Invoke($histPanel,@(512,1))
    if(!$visiblePad.GetValue($histPanel) -or $hstat.GetValue($histPanel) -ne 1){throw 'GBA resume attack'}
    $t.GetMethod('ClearPadStat',$f).Invoke($histPanel,@())
    $quick.Invoke($histPanel,@(0))
    $t.GetMethod('OpenDex',$f).Invoke($histPanel,@('P',0))
    $dexHost=$panelField.GetValue($histPanel)
    $cards=$dexHost.Controls.Find('PokemonGrid',$true)[0]
    $start=$cards.Controls[0].Tag
    $quick.Invoke($histPanel,@(0))
    $quick.Invoke($histPanel,@(1))
    $selectedRow=$cards.Controls[0].Tag
    if($selectedRow -le $start){throw 'Dex pad paging'}
    $query=$dexHost.Controls.Find('DexQuery',$true)[0]
    [Windows.Forms.Control].GetMethod('OnKeyDown',$f).Invoke($query,@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Enter)))
    if(!$cards.IsDisposed){throw 'Dex index navigation'}
    $quick.Invoke($histPanel,@(513))
    $restored=$dexHost.Controls.Find('PokemonGrid',$true)[0]
    if($restored.Controls[0].Tag -ne $selectedRow){throw 'Dex grid position'}
    $t.GetMethod('ProcessCmdKey',$f).Invoke($histPanel,@((New-Object Windows.Forms.Message).PSObject.BaseObject,[Windows.Forms.Keys]::Escape))|Out-Null
    if(!$dexHost.IsDisposed){throw 'Dex keyboard back'}
    if($t.GetField('pick',$f).GetValue($histPanel) -ne 6){throw 'GBA lost selection'}
   }
   if($sampleCode -in 'CPUJ','IREJ'){
    $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,'Home'))
    $pinEnabled=$t.GetField('allowPin',$f)
    $pinEnabled.SetValue($histPanel,$true)
    $viewed=$t.GetProperty('ViewedMember',$f)
    $rightFoe=$histRows[8].Replace('4 222 ','7 333 ')
    $doubleRows=[string[]]($histRows+@("double -1 $rightFoe"))
    $doubleRows[9]='0 0'
    $histPanel.UpdateTeam($doubleRows,$null)
    $pinX=$histPanel.Width-132
    $pinClick=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$pinX,73,0)
    $pinDown=$t.GetMethod('OnMouseDown',$f)
    $pinHit=$t.GetMethod('Hit',$f)
    $pinPick=$t.GetField('pick',$f)
    $pinPick.SetValue($histPanel,0)
    if($pinHit.Invoke($histPanel,@($pinX,73)) -eq 69){throw "Pin on ally $sampleCode"}
    $pinPick.SetValue($histPanel,7)
    $pinEnabled.SetValue($histPanel,$false)
    if($pinHit.Invoke($histPanel,@($pinX,73)) -eq 69){throw "Pin disabled $sampleCode"}
    $pinEnabled.SetValue($histPanel,$true)
    foreach($locked in $false,$true){
     if($pinHit.Invoke($histPanel,@($pinX,73)) -ne 69 -or $pinHit.Invoke($histPanel,@($pinX,61)) -ne 53){throw "Pin bounds $sampleCode"}
     if(($null -ne $t.GetField('pinnedFoe',$f).GetValue($histPanel)) -ne $locked -or $viewed.GetValue($histPanel)[1] -ne 333){throw "Pin target $sampleCode"}
     if($env:PRP_PREVIEW_DIR){
      $pinBmp=[Drawing.Bitmap]::new($histPanel.Width,$histPanel.Height)
      try{$histPanel.DrawToBitmap($pinBmp,$histPanel.ClientRectangle);$pinBmp.Save("$env:PRP_PREVIEW_DIR/pin-$sampleCode-$locked.png")}finally{$pinBmp.Dispose()}
     }
     $pinDown.Invoke($histPanel,@($pinClick))
    }
    if($pinPick.GetValue($histPanel) -ne 7){throw "Pin release slot $sampleCode"}
    $rightClick=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,255,12,0)
    $t.GetMethod('OnMouseDown',$f).Invoke($histPanel,@($rightClick))
    if($viewed.GetValue($histPanel,$null)[1] -ne 333){throw "Pin right foe $sampleCode"}
    $histRows[8]=$histRows[8].Replace('4 222 ','25 444 ')
    $histPanel.UpdateTeam($histRows,$null)
    $live=$t.GetField('slots',$f).GetValue($histPanel)
    if($viewed.GetValue($histPanel,$null)[1] -ne 333 -or $live[6][1] -ne 444){throw "Pin live isolation $sampleCode"}
    $t.GetField('ndsPad',$f).SetValue($histPanel,$true)
    $padMark=$t.GetMethod('HandlePad',$f)
    foreach($button in 0,512,0,512,0,256,256,0){$padMark.Invoke($histPanel,@($button))}
    $pinMarks=$t.GetField('marks',$f).GetValue($histPanel)
    if($pinMarks[7][1] -ne '+'){throw "NDS locked stat mark $sampleCode"}
    foreach($stat in 0..5){
     $markX=$histPanel.Width-90
     $markY=42+$stat*14
     $cycle=if($stat -eq 1){@(8722,61,0,43)}else{@(43,8722,61,0)}
     foreach($symbol in $cycle){
      $pinDown.Invoke($histPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$markX,$markY,0)))
      $observed=if($pinMarks[7]){[int]$pinMarks[7][$stat]}else{0}
      if($observed -ne $symbol){throw "NDS prediction $sampleCode $stat $symbol $observed"}
     }
    }
    $histPanel.UpdateTeam($sampleRows,$null)
    if($viewed.GetValue($histPanel,$null)[1] -ne 333 -or $live[6]){throw "Pin after battle $sampleCode"}
    $bitmap=New-Object Drawing.Bitmap 328,234
    try{$histPanel.DrawToBitmap($bitmap,$histPanel.ClientRectangle)}finally{$bitmap.Dispose()}
    $t.GetMethod('ProcessCmdKey',$f).Invoke($histPanel,@((New-Object Windows.Forms.Message).PSObject.BaseObject,[Windows.Forms.Keys]::L))|Out-Null
    if($viewed.GetValue($histPanel,$null)[1] -ne 123){throw "Unpin after battle $sampleCode"}
    $histPanel.UpdateTeam($doubleRows,$null)
    $samePidRows=$doubleRows.Clone()
    $samePidRows[-1]="double -1 "+$rightFoe.Replace('7 333 ','25 333 ')
    $pinAction=$t.GetMethod('TogglePin',$f)
    $pinAction.Invoke($histPanel,@(7))
    $followPin=$t.GetField('followEnemy',$f)
    $followBefore=$followPin.GetValue($histPanel)
    $followPin.SetValue($histPanel,$true)
    $selectPin=$t.GetMethod('SelectBattler',$f)
    $selectPin.Invoke($histPanel,@(0,$true))
    $pinDetail=$t.GetField('detail',$f)
    $pinDetail.SetValue($histPanel,0)
    $switchRows=$histRows.Clone()
    $switchRows[3]=$switchRows[2].Replace('1 123 5 ','1 321 9 ')
    $switchRows[9]='1 0'
    $histPanel.UpdateTeam($switchRows,$null)
    if($viewed.GetValue($histPanel)[1] -ne 321 -or $pinDetail.GetValue($histPanel) -ne -1){throw "Pinned ally switch $sampleCode"}
    $pinDetail.SetValue($histPanel,0)
    $switchRows[3]=$switchRows[3].Replace('2 10 3 10','1 10 3 10')
    $switchRows[8]='-'
    $switchRows[9]='-1 0'
    $histPanel.UpdateTeam($switchRows,$null)
    if($pinDetail.GetValue($histPanel) -ne -1){throw "Pinned ally move change $sampleCode"}
    $accPin=$t.GetMethod('MoveAccuracy',$f).Invoke($histPanel,@(12,$viewed.GetValue($histPanel).PSObject.BaseObject,'30'))
    if($accPin -ne '34'){throw "Pinned OHKO $sampleCode $accPin"}
    $followPin.SetValue($histPanel,$followBefore)
    $selectPin.Invoke($histPanel,@(6,$true))
    $histPanel.UpdateTeam($doubleRows,$null)
    if($viewed.GetValue($histPanel)[1] -ne 333){throw "Lost snapshot on switch $sampleCode"}
    $hoverTab=$t.GetMethod('OnMouseMove',$f)
    $hoverTab.Invoke($histPanel,(,[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,230,10,0)))
    $tabTip=$t.GetField('tip',$f).GetValue($histPanel)
    $lockedHint=$tabTip.GetToolTip($histPanel)
    if($lockedHint -notmatch 'Lv[.]'){throw "Missing pinned caption $sampleCode"}
    $histPanel.UpdateTeam($samePidRows,$null)
    if($lockedHint -ne $tabTip.GetToolTip($histPanel)){throw "Pinned caption changed $sampleCode"}
    $pinAction.Invoke($histPanel,@(6))
    $pickField=$t.GetField('pick',$f)
    if($pickField.GetValue($histPanel) -ne 6){throw "Reused PID on unpin $sampleCode"}
    if($lockedHint -eq $tabTip.GetToolTip($histPanel)){throw "Stale pinned caption $sampleCode"}
    $hoverTab.Invoke($histPanel,(,[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,255,10,0)))
    $liveHint=$tabTip.GetToolTip($histPanel)
    if($liveHint -notmatch 'Lv[.]'){throw "Missing right tab caption $sampleCode"}
    $histPanel.UpdateTeam($doubleRows,$null)
    if($liveHint -eq $tabTip.GetToolTip($histPanel)){throw "Stale right tab caption $sampleCode"}
    $histPanel.UpdateTeam($samePidRows,$null)
    $t.GetMethod('OnMouseLeave',$f).Invoke($histPanel,(,[EventArgs]::Empty))
    $t.GetField('followEnemy',$f).SetValue($histPanel,$true)
    $histPanel.UpdateTeam($doubleRows,$null)
    if($pickField.GetValue($histPanel) -ne 7){throw "Same PID species change $sampleCode"}
    $changedIV=$doubleRows.Clone()
    $fields=$rightFoe.Split(' ')
    $fields[3]=[string]([int]$fields[3] -bxor 1)
    $changedIV[-1]='double -1 '+($fields -join ' ')
    $pickField.SetValue($histPanel,0)
    $histPanel.UpdateTeam($changedIV,$null)
    if($pickField.GetValue($histPanel) -ne 7){throw "Same PID IV change $sampleCode"}
    $pickField.SetValue($histPanel,0)
    $fields[10]='1'
    $changedIV[-1]='double -1 '+($fields -join ' ')
    $histPanel.UpdateTeam($changedIV,$null)
    if($pickField.GetValue($histPanel) -ne 0){throw "HP change switched target $sampleCode"}
    $t.GetMethod('TogglePin',$f).Invoke($histPanel,@(6))
    $t.GetField('recordRoot',$f).SetValue($histPanel,"$tmp/pin-$sampleCode")
    $t.GetMethod('SwitchLog',$f).Invoke($histPanel,@('other'))
    if($t.GetField('pinnedFoe',$f).GetValue($histPanel)){throw "Pin trainer isolation $sampleCode"}
   }
  }finally{$histPanel.Dispose()}
  if($sampleCode -in 'CPUJ','ADAJ','IREJ'){
   $hideBody=$t.GetProperty('HidePartyBody',$f)
   $firstOption=$t.GetField('showFirstFight',$f)
   if($hideBody.GetValue($previewPanel,$null)){throw 'First battle hidden by default'}
   $firstOption.SetValue($previewPanel,$false)
   if($hideBody.GetValue($previewPanel,$null) -ne ($sampleCode -eq 'CPUJ')){throw 'First battle version gate'}
   if($sampleCode -eq 'CPUJ'){
    $fightRows=$sampleRows.Clone()
    $fightRows[8]=$fightRows[2]
    $fightRows[9]='0 0'
    $previewPanel.UpdateTeam($fightRows,$null)
    $pickField=$t.GetField('pick',$f)
    $pickField.SetValue($previewPanel,6)
    if($hideBody.GetValue($previewPanel,$null) -or $t.GetMethod('TargetSlot',$f).Invoke($previewPanel,@(0)) -ne -1){throw 'Platinum opponent visibility'}
    $pickField.SetValue($previewPanel,0)
    if(!$hideBody.GetValue($previewPanel,$null)){throw 'Platinum first fight'}
    $previewPanel.UpdateTeam($sampleRows,$null)
    if($hideBody.GetValue($previewPanel,$null)){throw 'Platinum first fight end'}
   }
   $firstOption.SetValue($previewPanel,$true)
  }
  if($sampleCode -in 'EKJJ','A2AJ'){
   $wormRows=$sampleRows.Clone()
   $wormRows[2]=$wormRows[2] -replace '^1 ','265 '
   $wormRows[2]+=' 0 0 0 0 0 0 0 0 0 0 0 0 0 0'
   $wormRows[8]=$wormRows[2]
   $branchCtr=$t.GetMethod('PersonalBranch',$f)
   foreach($ec in 'ec 262144 0 0 0 0 0 327680','ec 327680 0 0 0 0 0 262144','ec invalid',''){
    $packet=[string[]]($wormRows+@($ec))
    $previewPanel.UpdateTeam($packet,$null)
    foreach($pos in 0,6){
     $worm=$t.GetField('slots',$f).GetValue($previewPanel)[$pos]
     $expectedBranch=if($ec.Length -lt 12){0}elseif(($ec.StartsWith('ec 262144')) -eq ($pos -eq 0)){266}else{268}
     if($branchCtr.Invoke($previewPanel,@(265,$worm.PSObject.BaseObject)) -ne $expectedBranch){throw "EC branch $sampleCode $pos $ec"}
     $t.GetField('pick',$f).SetValue($previewPanel,$pos)
     $hintCtr=$t.GetMethod('LevelTooltip',$f).Invoke($previewPanel,@())
     if($hintCtr.Contains([char]0x203a) -ne ($expectedBranch -gt 0)){throw "EC tooltip $sampleCode $pos $ec"}
    }
   }
   $t.GetField('pick',$f).SetValue($previewPanel,0)
   foreach($sex in 254,0,255){
    $packet=$sampleRows
    if($sex -ne 255){$packet+="genders $sex 255 255 255 255 255"}
    $previewPanel.UpdateTeam([string[]]$packet,$null)
    $first=$t.GetField('slots',$f).GetValue($previewPanel)[0]
    if($t.GetMethod('MonGender',$f).Invoke($previewPanel,(,$first)) -ne $sex){throw "Gender refresh $sampleCode $sex"}
   }
  }
  $bitmap=New-Object Drawing.Bitmap 328,234
  try{
   # Sample category pixels in the native 181px body. Spaced layouts are checked below.
   $t.GetField('badgeSpacer',$f).SetValue($previewPanel,$false)
   $previewPanel.DrawToBitmap($bitmap,$previewPanel.ClientRectangle)
   $white=[Drawing.Color]::White.ToArgb()
   if($bitmap.GetPixel(9,155).ToArgb() -ne $white -or $bitmap.GetPixel(9,171).ToArgb() -eq $white -or $bitmap.GetPixel(11,187).ToArgb() -ne $white){throw "Move icon rendering $sampleCode"}
   if(($bitmap.GetPixel(9,203).ToArgb() -eq $white) -ne ($sampleCode -ne 'BPEJ')){throw "Crunch category $sampleCode"}
   $t.GetField('showCategory',$f).SetValue($previewPanel,$false)
   if($env:PRP_PREVIEW_DIR){$bitmap.Save((Join-Path $env:PRP_PREVIEW_DIR "categories-$sampleCode.png"))}
   $previewPanel.DrawToBitmap($bitmap,$previewPanel.ClientRectangle)
   if($bitmap.GetPixel(9,155).ToArgb() -eq $white){throw "Hidden icon $sampleCode"}
   if($sampleCode -in 'CPUJ','IREJ'){
    $auto=$t.GetField('autoPartyTheme',$f)
    $base=$t.GetMethod('ThemeCode',$f).Invoke($previewPanel,@())
    $auto.SetValue($previewPanel,$true)
    $previewPanel.DrawToBitmap($bitmap,$previewPanel.ClientRectangle)
    if($bitmap.GetPixel(0,100).ToArgb() -ne 0xffbe434c -or $bitmap.GetPixel(7,159).ToArgb() -ne 0xff2dc3c1){throw "Lead theme $sampleCode"}
    if($env:PRP_PREVIEW_DIR){$bitmap.Save((Join-Path $env:PRP_PREVIEW_DIR "lead-$sampleCode.png"))}
    $sampleRows[2]='479 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10'+(' 0'*13)+' 1'
    $previewPanel.UpdateTeam($sampleRows,$null)
    $previewPanel.DrawToBitmap($bitmap,$previewPanel.ClientRectangle)
    if($bitmap.GetPixel(0,100).ToArgb() -ne 0xffa9322e){throw "Rotom form theme $sampleCode"}
    $auto.SetValue($previewPanel,$false)
    $previewPanel.DrawToBitmap($bitmap,$previewPanel.ClientRectangle)
    if($bitmap.GetPixel(0,100).ToArgb() -ne $previewPanel.BackColor.ToArgb() -or $t.GetMethod('ThemeCode',$f).Invoke($previewPanel,@()) -ne $base){throw "Restore custom colors $sampleCode"}
   }
  }finally{$bitmap.Dispose()}
 }finally{$previewPanel.Dispose()}
}

$viewerType=$t.GetNestedType('LeadViewer',[Reflection.BindingFlags]'NonPublic')
$viewer=[Activator]::CreateInstance($viewerType,$true)
$sampleIcon=New-Object Drawing.Bitmap 28,32
$samplePath=Join-Path $tmp 'sample.gif'
try{
 $sampleIcon.SetPixel(0,0,[Drawing.Color]::Blue)
 $sampleIcon.Save($samplePath,[Drawing.Imaging.ImageFormat]::Gif)
 $viewer.Display($tmp,'sample','One')
 $pic=$viewerType.GetField('picture',$ef).GetValue($viewer)
 if(!$pic.Image -or $pic.Left -ne 111 -or $pic.Bottom -ne 210){throw "Lead image position $($pic.Bounds)"}
 [IO.File]::Delete($samplePath)
 $viewer.Display($tmp,'missing','Two')
 if($pic.Image -or $viewer.Text -ne 'Two'){throw 'Stale lead image'}
 [IO.File]::WriteAllText($samplePath,'not a gif file')
 $viewer.Display($tmp,'sample','Three')
 if($pic.Image -or $viewerType.GetField('bytes',$ef).GetValue($viewer)){throw 'Invalid lead image'}
 # 1x1 GIF89a loop, red then blue. Exercise the actual picture box paint path.
 $gifHeader=[byte[]](71,73,70,56,57,97,1,0,1,0,128,0,0,255,0,0,0,0,255,33,255,11)
 $loop=[Text.Encoding]::ASCII.GetBytes('NETSCAPE2.0')+@(3,1,0,0,0)
 $frameHeader=@(33,249,4,0,10,0,0,0,44,0,0,0,0,1,0,1,0,0,2,2)
 [IO.File]::WriteAllBytes($samplePath,[byte[]]($gifHeader+$loop+$frameHeader+@(68,1,0)+$frameHeader+@(76,1,0,59)))
 $missingLabel=$viewerType.GetField('missing',$ef).GetValue($viewer)
 [Windows.Forms.Control].GetMethod('OnClick',$ef).Invoke($missingLabel,@([EventArgs]::Empty))
 if(!$pic.Image -or ![Drawing.ImageAnimator]::CanAnimate($pic.Image)){throw 'Reload animated GIF'}
 $viewer.Location=New-Object Drawing.Point -30000,-30000
 $viewer.Show()
 $sampleFrame=New-Object Drawing.Bitmap 1,1
 try{
  $seenRed=$seenBlue=$false
  $wait=[Diagnostics.Stopwatch]::StartNew()
  while($wait.ElapsedMilliseconds -lt 2500){
   [Windows.Forms.Application]::DoEvents()
   $pic.DrawToBitmap($sampleFrame,$pic.ClientRectangle)
   $color=$sampleFrame.GetPixel(0,0)
   if($color.R -gt 220){$seenRed=$true}
   if($color.B -gt 220){$seenBlue=$true}
   if($seenRed -and $seenBlue){break}
   Start-Sleep -Milliseconds 15
  }
  if(!$seenRed -or !$seenBlue){throw "GIF playback $seenRed $seenBlue $color"}
  $viewer.Hide()
  $viewer.Display($tmp,'missing','Four')
  if($pic.Image -or $viewerType.GetField('bytes',$ef).GetValue($viewer)){throw 'Playback after switch'}
 }finally{$sampleFrame.Dispose()}
}finally{$sampleIcon.Dispose();$viewer.Dispose()}
if(!$pic.IsDisposed){throw 'Lead image lifetime'}
& {
$counterLanguage=$a.GetType('UI').GetField('English',[Reflection.BindingFlags]'NonPublic,Static')
$previousLanguage=$counterLanguage.GetValue($null)
try{
 foreach($english in $false,$true){
  $counterLanguage.SetValue($null,$english)
  foreach($sampleCode in 'BPEJ','GC6J','CPUJ','ADAJ','IPKJ','IREJ','ECLJ','BNDJ'){
   $panel=[Activator]::CreateInstance($t,@($sampleCode))
   try{
    $t.GetField('recordRoot',$f).SetValue($panel,"$tmp/header-$sampleCode")
    $t.GetMethod('ShowCounters',$f).Invoke($panel,@())
    $view=$t.GetField('counterPanel',$f).GetValue($panel)
    foreach($width in 300,328,440){
     $panel.Size=[Drawing.Size]::new($width,234)
     $view.PerformLayout()
     $first=$view.Controls.Find('counter0',$true)[0]
     $strip=$first.Parent
     $strip.PerformLayout()
     foreach($tab in $strip.Controls){
      $wanted=[Windows.Forms.TextRenderer]::MeasureText($tab.Text,$tab.Font,[Drawing.Size]::Empty,([Windows.Forms.TextFormatFlags]::NoPadding -bor [Windows.Forms.TextFormatFlags]::SingleLine))
      if($tab.Width -lt $wanted.Width+6 -or $tab.Right -gt $strip.ClientSize.Width){throw "Statistics header $sampleCode $english $width $($tab.Text) $($tab.Width) $($wanted.Width)"}
     }
    }
   }finally{$panel.Dispose()}
  }
 }
}finally{$counterLanguage.SetValue($null,$previousLanguage)}
}
foreach($scopeCode in 'ADAJ','APAJ','CPUJ','IPKJ','IPGJ','IRBJ','IRAJ','IREJ','IRDJ'){
 $scopePanel=[Activator]::CreateInstance($t,@($scopeCode))
 try{
  $scopeCount=if($scopeCode.StartsWith('IR')){8}else{6}
  foreach($i in 0..($scopeCount-1)){
   $t.GetMethod('AddEffect',$f).Invoke($scopePanel,@($i,"Slot $i    effect"))
  }
  $scopePopup=$t.GetMethod('ScopeMenu',$f).Invoke($scopePanel,@())
  try{
   if($scopePopup.Items.Count -ne $scopeCount+1){throw $scopeCode}
   $scopeSlots=$t.GetField('slots',$f).GetValue($scopePanel)
   $scopeSlots[0]=[long[]]::new(34)
   $scopeSlots[0][0]=1
   $scopeView=$t.GetField('page',$f)
   $scopeView.SetValue($scopePanel,[Enum]::Parse($scopeView.FieldType,'Battle'))
   $t.GetField('fieldPage',$f).SetValue($scopePanel,1)
   foreach($narrow in 300,355){
    $scopePanel.Width=$narrow
    $scopeHit=$t.GetMethod('Hit',$f)
    foreach($posIndex in 0..($scopeCount-1)){
     $r=$t.GetMethod('ScopeBox',$f).Invoke($scopePanel,@($posIndex))
     if($posIndex -in 2,3,6,7){
      $prevIndex=if($posIndex -gt 5){$posIndex-4}else{$posIndex-2}
      $prevRect=$t.GetMethod('ScopeBox',$f).Invoke($scopePanel,@($prevIndex))
      if($prevRect.Right -gt $r.Left){throw "Battler order $scopeCode $posIndex $narrow"}
     }
     foreach($xCoord in $r.Left,($r.Right-1)){
      if($scopeHit.Invoke($scopePanel,@($xCoord,218)) -ne (981+$posIndex)){throw "Scope edges $scopeCode $posIndex $narrow"}
     }
    }
    if($scopeHit.Invoke($scopePanel,@([int]($narrow/2),218)) -ne 980){throw "Scope center $scopeCode $narrow"}
   }
   $scopeIndices=foreach($item in $scopePopup.Items){
    if(!$item.Checked){$item.PerformClick();$t.GetMethod('FieldEffectAt',$f).Invoke($scopePanel,@(70))}
   }
   if(($scopeIndices|Sort-Object -Unique).Count -ne $scopeCount){throw "$scopeCode $scopeIndices"}

  }finally{$scopePopup.Dispose()}
 }finally{$scopePanel.Dispose()}
}
foreach($code in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ','GC6J','GXXJ','ADAJ','APAJ','CPUJ','IPKJ','IPGJ','IRBJ','IRAJ','IREJ','IRDJ','EKJJ','EK2J','ECRJ','ECLJ','BNDJ','BNEJ','A2AJ','A2BJ'){
 $p=[Activator]::CreateInstance($t,@($code))
 try{
  $t.GetField('recordRoot',$f).SetValue($p,"$tmp/$code")
  $openStats=$t.GetMethod('ShowCounters',$f)
  $statsPanel=$t.GetField('counterPanel',$f)
  $statsIndex=$t.GetField('counterTab',$f)
  $statsTabs=$t.GetField('counterTabs',$f)
  $keyStats=$t.GetMethod('ProcessCmdKey',$f)
  $openStats.Invoke($p,@())
  $nTabs=$statsTabs.GetValue($p).Count
  if($nTabs -lt 2){throw "Missing statistics tabs $code"}
  $keyArgs=@((New-Object Windows.Forms.Message).PSObject.BaseObject,[Windows.Forms.Keys]'Control,Shift,Tab')
  if(!$keyStats.Invoke($p,$keyArgs) -or $statsIndex.GetValue($p) -ne ($nTabs-1)){throw "Statistics reverse $code"}
  $keyArgs[1]=[Windows.Forms.Keys]'Control,Tab'
  if(!$keyStats.Invoke($p,$keyArgs) -or $statsIndex.GetValue($p) -ne 0){throw "Statistics wrap $code"}
  $keyArgs[1]=[Windows.Forms.Keys]::Escape
  if(!$keyStats.Invoke($p,$keyArgs) -or $statsPanel.GetValue($p) -or $statsTabs.GetValue($p).Count){throw "Statistics escape $code"}
  $openStats.Invoke($p,@())
  if($statsTabs.GetValue($p).Count -ne $nTabs){throw "Statistics duplicated $code"}
  $padEnabled=$t.GetField($(if($code -match '^(AX|BP)'){'gbaPad'}else{'ndsPad'}),$f)
  $wasEnabled=$padEnabled.GetValue($p)
  $padEnabled.SetValue($p,$true)
  $statsPad=$t.GetMethod('HandlePad',$f)
  $statsPad.Invoke($p,@(0))
  $statsPad.Invoke($p,@(256))
  if($statsIndex.GetValue($p) -ne 1){throw "Statistics pad $code"}
  $statsPad.Invoke($p,@(768))
  $statsPad.Invoke($p,@(0))
  $padEnabled.SetValue($p,$wasEnabled)
  $t.GetField("previousPad",$f).SetValue($p,-1)
  if($statsPanel.GetValue($p)){throw "Statistics pad exit $code"}
  $openStats.Invoke($p,@())
  $stepStats=$t.GetField('stepCounterPage',$f).GetValue($p)
  $statsWindow=$statsPanel.GetValue($p)
  if($code -match '^(AD|AP|CP|IP)'){
   $stepStats.Invoke(1)
   $stepStats.Invoke(1)
   $fourNext=$statsWindow.Controls['moreStats4']
   if($fourNext.Text -notlike '*2/2*'){throw "Statistics first page $code"}
   $stepStats.Invoke(1)
   if($fourNext.Text -notlike '*1/2*'){throw "Statistics records $code"}
   $stepStats.Invoke(1)
   if($statsIndex.GetValue($p) -ne 3){throw "Statistics trainer $code"}
   $stepStats.Invoke(-1)
   if($fourNext.Text -notlike '*1/2*'){throw "Statistics reverse records $code"}
   $stepStats.Invoke(-1)
   if($fourNext.Text -notlike '*2/2*'){throw "Statistics reverse first $code"}
  }
  if($code -match '^IR[ED]'){
   $stepStats.Invoke(-1)
   $pwtButton=$statsWindow.Controls['pwtSection']
   $typeCaption=$pwtButton.Text
   $stepStats.Invoke(-1)
   if($statsIndex.GetValue($p) -ne 3 -or $typeCaption -eq $pwtButton.Text){throw "Statistics tournaments $code"}
   $stepStats.Invoke(1)
   if($typeCaption -ne $pwtButton.Text){throw "Statistics types $code"}
  }
  $statsWindow.Dispose()
  if($code -match '^(AX|BP)'){
   $probe3=[Activator]::CreateInstance($t,@($code))
   try{
    $t.GetField('recordRoot',$f).SetValue($probe3,"$tmp/$code/probe3")
    $t.GetField('trackedFoeMoves',$f).SetValue($probe3,$true)
    $moves3=$t.GetMethod('ScreenMove',$f)
    $seen3=$t.GetField('foeMoves',$f).GetValue($probe3)
    $battle3=[string[]]@('','42','1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10','-','-','-','-','-','4 456 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10','0 0')
    $probe3.UpdateTeam($battle3,$null)
    $t.GetField('pick',$f).SetValue($probe3,6)
    if($moves3.Invoke($probe3,@(0)) -ne 0){throw "GBA initial PP $code"}
    $probePage=$t.GetField('page',$f)
    $probePage.SetValue($probe3,[Enum]::Parse($probePage.FieldType,'Coverage'))
    $probeTypes=$t.GetField('customTypes',$f).GetValue($probe3)
    $t.GetMethod('CurrentCoverage',$f).Invoke($probe3,@())
    if($probeTypes.Count){throw "GBA unobserved coverage $code"}
    foreach($wrong in 'used3 7 456 1','used3 6 457 1','used3 6 456 165','used3 6 456 999','used3 6 456 55'){
     $probe3.UpdateTeam([string[]]($battle3+@($wrong)),$null)
     if($moves3.Invoke($probe3,@(0)) -ne 0){throw "GBA wrong action $code $wrong"}
    }
    $probe3.UpdateTeam([string[]]($battle3+@('used3 6 456 1')),$null)
    if($moves3.Invoke($probe3,@(0)) -ne 1){throw "GBA reported move $code"}
    if($probeTypes.Count -ne 1 -or !$probeTypes.Contains(0)){throw "GBA first observed coverage $code"}
    $probePage.SetValue($probe3,[Enum]::Parse($probePage.FieldType,'Home'))
    foreach($move3 in 1,45,52,242){
     $battle3[8]=$battle3[8].Replace(" $move3 10"," $move3 9")
     $probe3.UpdateTeam($battle3,$null)
     if($move3 -eq 52){
      $probePage.SetValue($probe3,[Enum]::Parse($probePage.FieldType,'History'))
      $link3=$t.GetMethod('HistoryLink',$f)
      for($mi=0;$mi -lt 3;$mi++){
       if($link3.Invoke($probe3,@($mi)) -ne $moves3.Invoke($probe3,@($mi))){throw "GBA history order $code $mi"}
      }
      $probePage.SetValue($probe3,[Enum]::Parse($probePage.FieldType,'Home'))
     }
     if($move3 -ne 242 -and $moves3.Invoke($probe3,@(0)) -ne $move3){throw "GBA move order $code $move3"}
    }
    if($moves3.Invoke($probe3,@(0)) -ne 1 -or ($seen3[[long]4].id -join ',') -ne '242,52,45,1'){throw "GBA all four moves $code"}
    $battle3[8]='-'
    $probe3.UpdateTeam($battle3,$null)
    if($t.GetField('usedThisFight',$f).GetValue($probe3).Count){throw "GBA previous fight $code"}
    $add3=$t.GetMethod('TrackSpeciesMoves',$f)
    $species3=[long[]]::new(20)
    $species3[0]=4;$species3[2]=9
    foreach($m3 in 33,165,1){
     $species3[12]=$m3
     $add3.Invoke($probe3,@($species3.PSObject.BaseObject,1))
    }
    if(($seen3[[long]4].id -join ',') -ne '1,33,242,52,45' -or $seen3[[long]4][0].lastLevel -ne 9){throw "GBA species promotion $code"}

    # Weather Ball's type, category, STAB and coverage must follow the same setting as its power.
    $probe3.Size=[Drawing.Size]::new(300,234)
    $probePick=$t.GetField('pick',$f)
    $probeSlots=$t.GetField('slots',$f).GetValue($probe3)
    $probePower=$t.GetMethod('MovePower',$f)
    $probeType=$t.GetMethod('MoveType',$f)
    $probeClass=$t.GetMethod('DamageClass',$f)
    $probeStab=$t.GetMethod('SameTypeBonus',$f)
    $probeHover=$t.GetMethod('MoveHoverText',$f)
    $probeCoverage=$t.GetMethod('CurrentCoverage',$f)
    $probeBasePower=$t.GetMethod('ListedBasePower',$f)
    if($probeBasePower.Invoke($probe3,@(67,'1')) -ne 'WT' -or $probeBasePower.Invoke($probe3,@(237,'1')) -ne 'VAR'){throw "GBA move reference power $code"}
    $t.GetField('followEnemy',$f).SetValue($probe3,$false)
    $t.GetField('hideValues',$f).SetValue($probe3,$false)
    $t.GetField('variablePower',$f).SetValue($probe3,$true)
    $battle3[2]='7 123 5 0 20 10 10 10 10 10 20 0 311 10 67 10 237 10 0 0'
    $probe3.UpdateTeam($battle3,$null)
    $probePick.SetValue($probe3,0)
    if($probePower.Invoke($probe3,@(67,$probeSlots[0].PSObject.BaseObject,1,'1')) -ne 'WT'){throw "GBA Low Kick outside battle $code"}
    $battle3[8]='19 77 5 0 20 10 10 10 10 10 20 0 237 14 0 0 0 0 0 0'
    $probe3.UpdateTeam([string[]]($battle3+@('used3 6 77 237','field-status 5 4 0 0')),$null)
    if($probePower.Invoke($probe3,@(67,$probeSlots[0].PSObject.BaseObject,1,'1')) -ne '20'){throw "GBA Low Kick in battle $code"}
    foreach($dynamic3 in $true,$false,$true){
     $t.GetField('variablePower',$f).SetValue($probe3,$dynamic3)
     $probeWater=if($dynamic3){10}else{0}
     $probeExpected=if($dynamic3){'100'}else{'50'}
     $probeUser=$probeSlots[0].PSObject.BaseObject
     if($probeType.Invoke($probe3,@(311,$probeUser)) -ne $probeWater -or
        $probeClass.Invoke($probe3,@(311,$probeWater)) -ne (1+[int]$dynamic3) -or
        $probePower.Invoke($probe3,@(311,$probeUser,0,'50')) -ne $probeExpected -or
        $probeStab.Invoke($probe3,@(311,$probeUser)) -ne $dynamic3 -or
        ($probeHover.Invoke($probe3,@(10)) -match 'STAB|\u672C\u7CFB\u52A0\u6210') -ne $dynamic3){throw "GBA Weather Ball $code $dynamic3"}
     $probePage.SetValue($probe3,[Enum]::Parse($probePage.FieldType,'Coverage'))
     $probeCoverage.Invoke($probe3,@())
     if(!$probeTypes.Contains($probeWater) -or $probeTypes.Contains(10-$probeWater)){throw "GBA Weather Ball coverage $code $dynamic3"}
     $probePage.SetValue($probe3,[Enum]::Parse($probePage.FieldType,'Home'))
    }

    # An observed Hidden Power also appears on a second foe of the same species, even if it never learned it.
    $probeDetail=$t.GetField('detail',$f)
    $t.GetField('moveIcons',$f).SetValue($probe3,$true)
    $t.GetField('showEffect',$f).SetValue($probe3,$true)
    $t.GetField('showCategory',$f).SetValue($probe3,$true)
    foreach($pid3 in 77,78,79){
     if($pid3 -ne 77){
      $battle3[8]='-'
      $probe3.UpdateTeam($battle3,$null)
      $move3=if($pid3 -eq 78){33}else{237}
      $battle3[8]="19 $pid3 5 1073741823 20 10 10 10 10 10 20 0 $move3 15 0 0 0 0 0 0"
      $probe3.UpdateTeam($battle3,$null)
     }
     $probePick.SetValue($probe3,6)
     $t.GetField('trackedFoeMoves',$f).SetValue($probe3,($pid3 -ne 79))
     $probeFoe=$probeSlots[6].PSObject.BaseObject
     if($moves3.Invoke($probe3,@(0)) -ne 237){throw "GBA Hidden Power record $code $pid3"}
     if($pid3 -eq 79){
      if($probeType.Invoke($probe3,@(237,$probeFoe)) -ne 16 -or $probePower.Invoke($probe3,@(237,$probeFoe,0,'1')) -ne '70'){throw "GBA direct Hidden Power $code"}
      continue
     }
     if($probeType.Invoke($probe3,@(237,$probeFoe)) -ne -1 -or $probeClass.Invoke($probe3,@(237,18)) -ne 0 -or
        $probePower.Invoke($probe3,@(237,$probeFoe,0,'1')) -ne 'VAR' -or
        $probeStab.Invoke($probe3,@(237,$probeFoe)) -or $probeHover.Invoke($probe3,@(10)) -match 'STAB|\u672C\u7CFB\u52A0\u6210'){throw "GBA tracked Hidden Power $code $pid3"}
     $probePage.SetValue($probe3,[Enum]::Parse($probePage.FieldType,'Coverage'))
     $probeCoverage.Invoke($probe3,@())
     if($probeTypes.Count){throw "GBA tracked Hidden Power coverage $code $pid3"}
     $probePage.SetValue($probe3,[Enum]::Parse($probePage.FieldType,'Home'))
     $probeShot=[Drawing.Bitmap]::new($probe3.Width,$probe3.Height)
     try{
      foreach($row3 in -1,0){
       $probeDetail.SetValue($probe3,$row3)
       $probe3.DrawToBitmap($probeShot,$probe3.ClientRectangle)
      }
     }finally{$probeShot.Dispose();$probeDetail.SetValue($probe3,-1)}
    }
   }finally{$probe3.Dispose()}
  }
  if($code -in 'BPEJ','CPUJ','IREJ'){
   $repeatPanel=[Activator]::CreateInstance($t,@($code))
   try{
    $testRoot="$tmp/$code/repeated"
    $t.GetField('recordRoot',$f).SetValue($repeatPanel,$testRoot)
    $switchRepeat=$t.GetMethod('SwitchLog',$f)
    $logRepeat=$t.GetMethod('LogMember',$f)
    $seenRepeat=$t.GetField('foeMoves',$f).GetValue($repeatPanel)
    $switchRepeat.Invoke($repeatPanel,@('one'))
    $again=if($code -eq 'BPEJ'){1}else{4}
    foreach($idRepeat in 1,2,3,4,5,$again,$again){
     $snapRepeat=[long[]]@(1,123,7,0,20,10,10,10,10,10,20,0,$idRepeat,1,0,0,0,0,0,0)
     $t.GetField('reportedGbaMove',$f).SetValue($repeatPanel,$idRepeat)
     $logRepeat.Invoke($repeatPanel,@($snapRepeat.PSObject.BaseObject,$true))
    }
    $expectedOrder=if($code -eq 'BPEJ'){'1,5,4,3,2'}else{'4,5,1,2'}
    $exportRepeat="$testRoot/one.tsv"
    $repeatRows=[IO.File]::ReadAllLines($exportRepeat)
    if(($seenRepeat[[long]1].id -join ',') -ne $expectedOrder -or @($repeatRows -match "^U\s").Count -ne 1){throw "Repeated move $code $($seenRepeat[[long]1].id) $repeatRows"}
    $switchRepeat.Invoke($repeatPanel,@('two'))
    if($seenRepeat.Count){throw "Cross profile moves $code"}
    $readRepeat=$t.GetMethod('ReadRecords',$f)
    foreach($round in 1,2){$readRepeat.Invoke($repeatPanel,@($exportRepeat,$true))}
    if([IO.File]::ReadAllLines("$testRoot/two.tsv").Count -ne $repeatRows.Count){throw "Duplicate move import $code"}
    foreach($profile in 'one','two'){
     $switchRepeat.Invoke($repeatPanel,@($profile))
     if(($seenRepeat[[long]1].id -join ',') -ne $expectedOrder){throw "Replay order $code $profile"}
    }
   }finally{$repeatPanel.Dispose()}
  }
  $checkTeamGear={
   param($panel,$hostPanel,[string[]]$dataRows,$roster,[string]$positionLine)
   $rows=[string[]](@($dataRows|Where-Object {$_ -notmatch '^(trainer-active|trainer-gear|foe-slots) '})+@($positionLine))
   $slotCode=1
   $speciesTable=$t.GetField('stats',$f).GetValue($panel)
   while(!$speciesTable[$slotCode-1].StartsWith("$($roster[1]) ")){$slotCode++}
   $itemName=$t.GetMethod('Item',$f).Invoke($panel,@([long]25))
   foreach($stepGear in 1,0,1,2){
    $ppNow=if($stepGear -eq 0){0}else{1}
    $heldNow=if($stepGear -eq 0){0}else{25}
    $moveNow=if($stepGear -eq 2){0}else{$roster[5]}
    $rows[8]="$slotCode 456 $($roster[2]) 0 40 12 12 12 12 12 40 0 $moveNow $ppNow 0 0 0 0 0 0 $heldNow"
    $panel.UpdateTeam($rows,$null)
    $heldLabel=$hostPanel.Controls.Find('TeamItem',$true)[0].Text
    $moveLabel=$hostPanel.Controls.Find('TeamMove0',$true)[0].Text
    if(($heldLabel -eq $itemName) -ne ($heldNow -gt 0) -or $moveLabel.Contains("PP $ppNow/") -ne ($stepGear -ne 2)){throw "Trainer gear $code $stepGear $heldLabel $moveLabel"}
   }
   $otherMove=if($roster[5] -eq 1){2}else{1}
   foreach($countNow in 4,1,4){
    $movesNow=if($countNow -eq 4){'1 5 2 4 3 3 4 2'}else{'1 5 0 0 0 0 0 0'}
    $rows[8]="$slotCode 456 $($roster[2]) 0 40 12 12 12 12 12 40 0 $movesNow 25"
    $panel.UpdateTeam($rows,$null)
    for($pos=0;$pos -lt 4;$pos++){
     $buttonsNow=$hostPanel.Controls.Find("TeamMove$pos",$true)
     if($pos -ge $countNow){
      if($buttonsNow.Count){throw "Stale move $code $pos"}
     }elseif($buttonsNow.Count -ne 1 -or $buttonsNow[0].Tag -ne ($pos+1) -or !$buttonsNow[0].Text.Contains("PP $(5-$pos)/")){
      throw "Trainer move slot $code $pos"
     }
    }
   }
   foreach($changed in $otherMove,99999,0){
    $rows[8]="$slotCode 456 $($roster[2]) 0 40 12 12 12 12 12 40 0 $changed 3 0 0 0 0 0 0 25"
    $panel.UpdateTeam($rows,$null)
    $actionNow=$hostPanel.Controls.Find('TeamMove0',$true)[0]
    $expectedId=if($changed -eq $otherMove){$changed}else{$roster[5]}
    if($actionNow.Tag -ne $expectedId -or $actionNow.Text.Contains('PP 3/') -ne ($changed -eq $otherMove)){throw "Changed move $code $changed $actionNow"}
   }
   if($positionLine -like 'trainer-active *'){
    foreach($skill in 1,2,0){
     $rows[8]="$slotCode 456 $($roster[2]) 0 40 12 12 12 12 12 40 $skill $moveNow $ppNow 0 0 0 0 0 0 $heldNow"
     $panel.UpdateTeam($rows,$null)
     $link=$hostPanel.Controls.Find('TeamAbility0',$true)[0]
     if(!$link -or ($skill -and $link.Tag -ne $skill) -or $link.Text.EndsWith('?') -ne ($skill -eq 0)){throw "Trainer ability $code $skill $link"}
    }
   }
   $teamFields=($rows|Where-Object {$_ -like 'trainer-party *'}).Split()
   $gearLine="trainer-gear $($teamFields[1])"+(' 0 0 0 0 0 0 0 0 0'*(($teamFields.Length-3)/2))
   $partsGear=$gearLine.Split()
   $partsGear[11]=[string]$roster[5]
   $rows[8]='-'
   foreach($n in 7,0,7,-1){
    $partsGear[12]=[string]$n
    $partsGear[19]=if($n -gt 0){'25'}else{'0'}
    $gearNow=if($n -lt 0){$gearLine+' 1'}else{$partsGear -join ' '}
    $panel.UpdateTeam([string[]]($rows+@($gearNow)),$null)
    $heldLabel=$hostPanel.Controls.Find('TeamItem',$true)[0].Text
    $moveLabel=$hostPanel.Controls.Find('TeamMove0',$true)[0].Text
    if($n -lt 0){
     if($moveLabel -match 'PP [0-9]+/'){throw "Stale trainer bench $code"}
    }elseif(($heldLabel -eq $itemName) -ne ($n -gt 0) -or !$moveLabel.Contains("PP $n/")){throw "Trainer bench $code $n $heldLabel $moveLabel"}
   }
  }
  $checkAffected={
   param([int]$row,[int]$effect,[int]$target)
   $pageInfo=$t.GetField('page',$f)
   $fieldInfo=$t.GetField('fieldPage',$f)
   $oldPage=$pageInfo.GetValue($p)
   $oldField=$fieldInfo.GetValue($p)
   $oldWidth=$p.Width
   $testHit=$t.GetMethod('Hit',$f)
   try{
    $pageInfo.SetValue($p,[Enum]::Parse($pageInfo.FieldType,'Battle'))
    $fieldInfo.SetValue($p,1)
    foreach($testWidth in 300,355){
     $p.Width=$testWidth
     $mid=[int][Math]::Floor($p.Width/2)
     $y=70+$row*23
     if($testHit.Invoke($p,@(($mid-1),$y)) -ne (1000+$effect) -or
        $testHit.Invoke($p,@($mid,$y)) -ne (1000+$target)){throw "Affected move links $code $row $testWidth"}
     $image=[Drawing.Bitmap]::new($p.Width,$p.Height)
     try{
      $p.DrawToBitmap($image,$p.ClientRectangle)
      if($env:PRP_PREVIEW_DIR -and $effect -eq 227){$image.Save("$env:PRP_PREVIEW_DIR/affected-$code-$testWidth.png")}
     }finally{$image.Dispose()}
    }
   }finally{
    $pageInfo.SetValue($p,$oldPage)
    $fieldInfo.SetValue($p,$oldField)
    $p.Width=$oldWidth
   }
  }
  $checkWildLog={
   param([string[]]$sample,[string[]]$trainerSample,[string]$areaTag)
   $testPanel=[Activator]::CreateInstance($t,@($code))
   try{
    $t.GetField('recordRoot',$f).SetValue($testPanel,"$tmp/wild-$code")
    $observed=$t.GetField('wildLog',$f).GetValue($testPanel)
    if($areaTag.StartsWith('location')){
     if(!($trainerSample -match '^trainer-party 1 ')){throw "NDS trainer snapshot $code $trainerSample"}
     $t.GetMethod('ReadRoutes',$f).Invoke($testPanel,@())
     $teamsHere=$t.GetField('trainerTeams',$f).GetValue($testPanel)
     $branchPanel=[Activator]::CreateInstance($t,@($code))
     try{
      $t.GetField('recordRoot',$f).SetValue($branchPanel,"$tmp/branches-$code")
      $branchPanel.Size=[Drawing.Size]::new(300,234)
      $branchPanel.CreateControl()
      $branchRoutes=$t.GetField('routes',$f).GetValue($testPanel)
      $branchRoute=0
      foreach($testRoute in $branchRoutes){
       $branchRoute++
       $branchEntries=$testRoute.GetType().GetField('entries',$f).GetValue($testRoute)
       if($branchEntries.Count -and $branchEntries[0][0] -eq 'D' -and !$branchEntries[0][3] -and $branchEntries[0][11] -eq '1'){break}
      }
      $branchId=[int]$branchEntries[1][2]
      $branchHint="trainer-party $branchId 0"
      foreach($unit in $teamsHere[$branchId]){$branchHint+=" $($unit[1]) $($unit[2])"}
      $withoutParty=@($trainerSample|Where-Object {$_ -notmatch '^trainer-(party|stats|active|gear) '})
      $trackedBranch=$t.GetField('observedBranch',$f)
      $branchPanel.UpdateTeam([string[]]($withoutParty+@($branchHint+' 1 1')),[uint32]123)
      if($trackedBranch.GetValue($branchPanel)){throw "Invalid roster selected a branch $code"}
      $branchPanel.UpdateTeam([string[]]($withoutParty+@($branchHint)),[uint32]123)
      if($trackedBranch.GetValue($branchPanel) -ne '2'){throw "Branch recognition $code $branchHint"}
      $t.GetMethod('OpenDex',$f).Invoke($branchPanel,@('R',[int]$branchRoute))
      $branchHost=$t.GetField('dexPanel',$f).GetValue($branchPanel)
      $shownCards=$branchHost.Controls.Find('RivalTeam',$true)
      if($shownCards.Length*3 -ne $branchEntries.Count -or $shownCards[0].Tag -ne $branchId){throw "Detected roster $code"}
      $clickBranch=[Windows.Forms.Control].GetMethod('OnClick',$f)
      $clickBranch.Invoke($branchHost.Controls.Find('AllBranches',$true)[0],@([EventArgs]::Empty))
      if($branchHost.Controls.Find('RivalTeam',$true).Length -ne $branchEntries.Count){throw "All branches $code"}
      $clickBranch.Invoke($branchHost.Controls.Find('DetectedBranch',$true)[0],@([EventArgs]::Empty))
      $branchPanel.UpdateTeam([string[]]$withoutParty,[uint32]123)
      $t.GetMethod('WriteMarks',$f).Invoke($branchPanel,@())
      $branchPanel.UpdateTeam([string[]]$withoutParty,[uint32]456)
      if($trackedBranch.GetValue($branchPanel) -or $branchHost.Controls.Find('DetectedBranch',$true).Length){throw "Branch leaked $code"}
      $branchPanel.UpdateTeam([string[]]$withoutParty,[uint32]123)
      if($trackedBranch.GetValue($branchPanel) -ne '2' -or !$branchHost.Controls.Find('DetectedBranch',$true).Length){throw "Branch reload $code"}
      $branchHost.Dispose()
      $openBranch=$t.GetMethod('OpenDex',$f)
      if($code -match '^IR[AB]'){
       $openBranch.Invoke($branchPanel,@('M',0))
       $bh=$t.GetField('dexPanel',$f).GetValue($branchPanel)
       $clickBranch.Invoke($bh.Controls.Find('GymRewards',$true)[0],@([EventArgs]::Empty))
       if(!$bh.Controls.Find('GymLeader13',$true).Length -or $bh.Controls.Find('GymLeader11',$true).Length){throw "Gym branch filter $code"}
       $clickBranch.Invoke($bh.Controls.Find('AllBranches',$true)[0],@([EventArgs]::Empty))
       if(!$bh.Controls.Find('GymLeader11',$true).Length){throw "Gym all $code"}
       $bh.Dispose()
      }
      $dexBook=$t.GetField('book',$f).GetValue($branchPanel)
      $dataBook=$dexBook.GetType().GetField('pokemon',$f).GetValue($dexBook)
      $targetMon=$teamsHere[$branchId][0]
      foreach($lookup in 'M','A'){
       $matchId=if($lookup -eq 'M'){$targetMon[5]}else{[int]($dataBook[$targetMon[1]][6].Split(',')[0])}
       $openBranch.Invoke($branchPanel,@($lookup,[int]$matchId))
       $bh=$t.GetField('dexPanel',$f).GetValue($branchPanel)
       $hits=$bh.Controls.Find('TrainerMatches',$true)[0]
       $hits.Parent.ScrollControlIntoView($hits)
       $scrollBefore=$hits.Parent.AutoScrollPosition.Y
       $clickBranch.Invoke($bh.Controls.Find('AllBranches',$true)[0],@([EventArgs]::Empty))
       $hits=$bh.Controls.Find('TrainerMatches',$true)[0]
       if($hits.Parent.AutoScrollPosition.Y -ne $scrollBefore){throw "Trainer reverse scroll $code $lookup"}
       $hit=@($hits.Items | Where-Object {$_ -like "*#$branchId *"})[0]
       if(!$hit){throw "Trainer reverse $code $lookup $matchId $branchId"}
       $hits.SelectedItem=$hit
       $pos=$hits.SelectedIndex
       $keyPress=[Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Enter)
       [Windows.Forms.Control].GetMethod('OnKeyDown',$f).Invoke($hits,@($keyPress))
       if($bh.Controls.Find('TrainerName',$true)[0].Text -notlike "*#$branchId"){throw "Trainer reverse jump $code $lookup"}
       $t.GetField('dexBack',$f).GetValue($branchPanel).Invoke()
       if($bh.Controls.Find('TrainerMatches',$true)[0].SelectedIndex -ne $pos){throw "Trainer reverse return $code $lookup"}
       $bh.Dispose()
      }
     }finally{$branchPanel.Dispose()}
     $teamId=@($teamsHere.Keys|Where-Object {$teamsHere[$_].Count -ge 2})[0]
     $partyHint="trainer-party $teamId 0"
     foreach($unit in $teamsHere[$teamId]){$partyHint+=" $($unit[1]) $($unit[2])"}
     $baseRows=[string[]]@($trainerSample|Where-Object {$_ -notmatch '^trainer-(party|stats|active|gear) '})
     $testPanel.UpdateTeam([string[]]($baseRows+@($partyHint)),$null)
     $t.GetField('pick',$f).SetValue($testPanel,6)
     if($t.GetMethod('Hit',$f).Invoke($testPanel,@(15,119)) -ne 78){throw "NDS trainer opener $code $partyHint"}
     $tap=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,31,119,0)
     $t.GetMethod('OnMouseDown',$f).Invoke($testPanel,@($tap))
     $detail=$t.GetField('dexPanel',$f).GetValue($testPanel)
     if(!$detail -or !$detail.Controls.Find('TeamSpecies',$true).Length){throw "NDS trainer detail $code"}
     $previousBall=$null
     foreach($bitsNow in 0,2,0){
      $updated=$partyHint.Replace("trainer-party $teamId 0 ","trainer-party $teamId $bitsNow ")
      $testPanel.UpdateTeam([string[]]($baseRows+@($updated)),$null)
      $firstBall=$detail.Controls.Find('Member0',$true)[0]
      $secondBall=$detail.Controls.Find('Member1',$true)[0]
      if($previousBall -and !$previousBall.IsDisposed){throw "Trainer refresh $code"}
      if($firstBall.BackColor -eq $secondBall.BackColor -or $secondBall.BackColor -ne [Drawing.Color]::FromArgb(63,66,78)){throw "Selected trainer slot $code"}
      if($t.GetMethod('Fallen',$f).Invoke($testPanel,@([int]$teamId,1)) -ne [bool]$bitsNow){throw "Trainer HP $code"}
      $previousBall=$secondBall
     }
     $readStats="trainer-stats $teamId"+(" 121 92 75 133 96 104"*$teamsHere[$teamId].Count)
     foreach($statsCase in @($readStats,$readStats.Replace(' 104',' 0'),$readStats,$readStats+' 1')){
      $testPanel.UpdateTeam([string[]]($baseRows+@($partyHint,$statsCase)),$null)
      $actualSpeed=$detail.Controls.Find('Estimate5',$true)[0].Text
      if($actualSpeed.EndsWith("`n104") -ne ($statsCase -eq $readStats)){throw "Trainer stats $code $actualSpeed"}
     }
     & $checkTeamGear $testPanel $detail ($baseRows+@($partyHint)) $teamsHere[$teamId][1] 'trainer-active 1 -1 -1'
     $detail.Dispose()
     $testPanel.UpdateTeam([string[]]($baseRows+@($partyHint+' 1 1')),$null)
     if($t.GetField('opposingTrainer',$f).GetValue($testPanel)){throw "NDS stale trainer $code"}
    }
    foreach($rowsToUse in @($trainerSample,$sample)){
     $snapshot=[string[]](@($rowsToUse|Where-Object {$_ -notmatch '^(location|layout) '})+@($areaTag))
     $snapshot[1]='125'
     $testPanel.UpdateTeam($snapshot,$null)

     if([object]::ReferenceEquals($rowsToUse,$trainerSample) -and $observed.Count){throw "Trainer logged $code"}
    }
    if(!$observed.Count){throw "Wild log missing $code $areaTag $snapshot"}
    $expectedCount=$observed.Count
    $snapshot[0]='777'
    $testPanel.UpdateTeam($snapshot,$null)
    $hint=$t.GetMethod('RouteHint',$f).Invoke($testPanel,@(0))
    if($observed.Count -ne $expectedCount -or !$hint.Contains(([string][char]215+'1'))){throw "Wild duplicate $code $hint"}
    $fn=$t.GetMethod('SwitchLog',$f)
    $fn.Invoke($testPanel,@('00000033'))
    if($observed.Count){throw "Wild cross-save $code"}
    $fn.Invoke($testPanel,@('0000007D'))
    if($observed.Count -ne $expectedCount){throw "Wild reload $code"}
    $t.GetMethod('WriteMarks',$f).Invoke($testPanel,@())
    $exportRows=@($t.GetMethod('EntriesWithMarks',$f).Invoke($testPanel,@())|Where-Object {$_ -match '^W\s'})
    if($exportRows.Count -ne $expectedCount){throw "Wild export $code"}
    $importFile="$tmp/wild-$code/import.tsv"
    [IO.File]::WriteAllLines($importFile,[string[]]($exportRows+$exportRows+@("W"+[char]9+"bogus")))
    $fn.Invoke($testPanel,@('00000033'))
    $t.GetMethod('ReadRecords',$f).Invoke($testPanel,@($importFile,$true))
    if($observed.Count -ne $expectedCount){throw "Wild merge $code"}
    $fn.Invoke($testPanel,@('00000034'))
    $snapshot[1]='-'
    $testPanel.UpdateTeam($snapshot,$null)
    if($observed.Count){throw "Unidentified wild $code"}
    $map=[int]$exportRows[0].Split([char]9)[2]
    $fakePid=100
    foreach($pair in @(@(1,9),@(2,4),@(1,5),@(1,6),@(1,5))){
     $fakePid++
     $t.GetMethod('AddWild',$f).Invoke($testPanel,@($map,$pair[0],$pair[1],[uint32]$fakePid,[uint32]1,$true))
    }
    $hint=$t.GetMethod('RouteHint',$f).Invoke($testPanel,@(0))
    if(!$hint.Contains("Lv.5$([char]0x2013)6, 9    $([char]215)4") -or !$hint.Contains('Lv.4') -or $hint.IndexOf('Lv.4') -gt $hint.IndexOf('Lv.5')){throw "Wild levels $code $hint"}
    $toggle=$t.GetMethod('SwitchRoutePreview',$f)
    $table=$toggle.Invoke($testPanel,@())
    if($t.GetField('routePreviews',$f).GetValue($testPanel).Count -gt 1 -and $table -eq $hint){throw "Wild table $code"}
    if($toggle.Invoke($testPanel,@()) -ne $hint){throw "Wild return $code"}
    if($t.GetProperty('NdsRows',$f).GetValue($testPanel)){
     $setRoute=$t.GetMethod('SetRouteHint',$f)
     $setRoute.Invoke($testPanel,@($hint))
     $grid=$t.GetField('routeGrid',$f).GetValue($testPanel)
     $size=$t.GetMethod('RouteGridSize',$f).Invoke($testPanel,@())
     $bmpWild=[Drawing.Bitmap]::new($size.Width,$size.Height)
     $gWild=[Drawing.Graphics]::FromImage($bmpWild)
     try{
      $t.GetMethod('DrawRouteGrid',$f).Invoke($testPanel,@($gWild))
      if($env:PRP_PREVIEW_DIR){$bmpWild.Save("$env:PRP_PREVIEW_DIR/observed-$code.png")}
     }finally{$gWild.Dispose();$bmpWild.Dispose()}
     $setRoute.Invoke($testPanel,@($table))
     if($grid.GetToolTip($testPanel) -ne $table){throw "Encounter grid refresh $code"}
    }
    $areas=$t.GetField('routes',$f).GetValue($testPanel)
    $localArea=$areas[$t.GetField('currentRoute',$f).GetValue($testPanel)-1]
    $rowsHere=$localArea.GetType().GetField('entries',$f).GetValue($localArea)
    $originalRow=$rowsHere|Where-Object {$_[0] -eq 'W'}|Select-Object -First 1
    if(!$originalRow){
     foreach($candidateArea in $areas){
      $originalRow=$candidateArea.GetType().GetField('entries',$f).GetValue($candidateArea)|Where-Object {$_[0] -eq 'W'}|Select-Object -First 1
      if($originalRow){break}
     }
    }
    if(!$originalRow){throw "Missing wild fixture $code"}
    $rowsHere.Clear()
    foreach($number in @(1,1,3)){
     $copyRow=$originalRow.Clone()
     $copyRow[3]=[string]$number
     $rowsHere.Add($copyRow)
    }
    $t.GetField('previewRoute',$f).SetValue($testPanel,0)
    $heading=$t.GetMethod('RouteHint',$f).Invoke($testPanel,@(0))
    $marked=$toggle.Invoke($testPanel,@())
    $names=$t.GetField('species',$f).GetValue($testPanel)
    if($t.GetProperty('GbaTracker',$f).GetValue($testPanel)){
     if(!$marked.Contains('  0/2') -or $marked.Contains([string][char]0x2713)){throw "Legacy method leak $code $marked"}
     $store=$t.GetMethod('StoreWild',$f)
     $store.Invoke($testPanel,@($map,1,5,[uint32]987654,[uint32]1,$true,[string]$originalRow[2]))
     $heading=$t.GetMethod('RouteHint',$f).Invoke($testPanel,@(0))
     $marked=$toggle.Invoke($testPanel,@())
     if(!$marked.Contains('  1/2')){throw "Method progress $code $marked"}
    }
    if(!$heading.Contains('    1/2') -or !$marked.Contains("$([char]0x2713) $($names[0])") -or $marked.Contains("$([char]0x2713) $($names[2])")){throw "Wild coverage $code $heading $marked"}
   }finally{$testPanel.Dispose()}
  }
  $gen=$t.GetField('generation',$f).GetValue($p)
  if($gen -le 5){
   $gender=$t.GetMethod('MonGender',$f)
   foreach($pair in @(@(1,30,254),@(1,31,0),@(29,255,254),@(32,0,0),@(81,127,255))){
    $mon=[long[]]@($pair[0],$pair[1])
    if($gender.Invoke($p,(,$mon)) -ne $pair[2]){throw "Gender threshold $code $pair"}
   }
   $class=$t.GetMethod('DamageClass',$f)
   $beforeSplit=if($gen -eq 3){1}else{2}
   if($class.Invoke($p,@(237,1)) -ne $beforeSplit -or $class.Invoke($p,@(237,9)) -ne 2 -or $class.Invoke($p,@(45,0)) -ne 0 -or $class.Invoke($p,@(242,16)) -ne (3-$beforeSplit)){throw "Damage category $code"}
  }
  if($code -match '^(EK|EC|BN|A2)'){
   $set=@('EK','EC','BN','A2').IndexOf($code.Substring(0,2))
   $mapReader=$partyType.GetMethod('CtrMap6',$flags)
   $mapCalls=[int[]]@(0,0,0)
   $mapValue=@(264,44,-1,-1)[$set]
   $mapRpc=[Func[int,int,byte[]]]{
    param($address,$size)
    $mapCalls[0]++;$mapCalls[1]=$address;$mapCalls[2]=$size
    $packet=New-Object byte[] 20
    [BitConverter]::GetBytes([int]$mapValue).CopyTo($packet,16)
    return ,$packet
   }
   $mapArgs=@($code.Substring(0,3),$mapRpc)
   if($mapReader.Invoke($null,$mapArgs) -ne $mapValue){throw "CTR location packet $code"}
   if($gen -eq 7){
    if($mapCalls[0]){throw "Unexpected Gen 7 location read $code"}
   }else{
    if($mapCalls[0] -ne 1 -or $mapCalls[1] -ne @(0x081828ec,0x08187bd4)[$set] -or $mapCalls[2] -ne 4){throw "CTR location address $code"}
    $short=[Func[int,int,byte[]]]{param($addr,$size) return ,(New-Object byte[] 19)}
    if($mapReader.Invoke($null,@($code.Substring(0,3),$short)) -ne -1){throw "CTR short map read $code"}
    $mapValue=0
    if($mapReader.Invoke($null,$mapArgs) -ne 0){throw "CTR first field $code"}
    foreach($mapValue in @(360,536)[$set],65536,-1){
     if($mapReader.Invoke($null,$mapArgs) -ne -1){throw "CTR invalid map $code"}
    }
    $ctrMapPanel=[Activator]::CreateInstance($t,@($code))
    try{
     $t.GetField('recordRoot',$f).SetValue($ctrMapPanel,"$tmp/ctr-map-$code")
     $ctrMapPanel.Size=[Drawing.Size]::new(300,235)
     $ctrMapPanel.CreateControl()
     $baseRows=[string[]]@('','125','1 124 5 0 20 10 10 10 10 10 20 65 1 15 0 0 0 0 0 0','-','-','-','-','-','-','-1 -1')
     $rIndex=$t.GetField('currentRoute',$f)
     $areas=$t.GetField('routes',$f).GetValue($ctrMapPanel)
     $observations=$t.GetField('wildLog',$f).GetValue($ctrMapPanel)
     $knownMaps=if($set -eq 0){@{264='609'}}else{@{44='465';210='695'}}
     foreach($mapNumber in $knownMaps.Keys){
      $mapTag="location $mapNumber"
      $ctrMapPanel.UpdateTeam([string[]]($baseRows+@($mapTag)),[uint32]125)
      $indexHere=$rIndex.GetValue($ctrMapPanel)
      if($indexHere -le 0 -or !$t.GetProperty('RouteView',$f).GetValue($ctrMapPanel)){throw "CTR route footer $code $mapNumber $indexHere"}
      $here=$areas[$indexHere-1]
      if($here.GetType().GetField('wildLocation',$f).GetValue($here) -ne $knownMaps[$mapNumber]){throw "CTR wrong route $code $mapNumber"}
      $hintHere=$t.GetMethod('RouteHint',$f).Invoke($ctrMapPanel,@(0))
      $t.GetMethod('SetRouteHint',$f).Invoke($ctrMapPanel,@($hintHere))
      $gridHere=$t.GetField('routeGrid',$f).GetValue($ctrMapPanel)
      if(!$hintHere -or !$gridHere -or $gridHere.GetToolTip($ctrMapPanel) -ne $hintHere){throw "CTR route hint $code $mapNumber"}
      $sizeHere=$t.GetMethod('RouteGridSize',$f).Invoke($ctrMapPanel,@())
      $imgHere=[Drawing.Bitmap]::new($sizeHere.Width,$sizeHere.Height)
      $canvasHere=[Drawing.Graphics]::FromImage($imgHere)
      try{
       $t.GetMethod('DrawRouteGrid',$f).Invoke($ctrMapPanel,@($canvasHere))
       if($env:PRP_PREVIEW_DIR){$imgHere.Save("$env:PRP_PREVIEW_DIR/ctr-location-$code-$mapNumber.png")}
      }finally{$canvasHere.Dispose();$imgHere.Dispose()}
     }
     $battleRows=[string[]]$baseRows.Clone()
     $battleRows[8]='1 567 5 0 20 10 10 10 10 10 20 65 1 15 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 125 80 0 6 6 6 6 6 6 6 0 0 11 3 65'
     $ctrMapPanel.UpdateTeam([string[]]($battleRows+@($mapTag)),[uint32]125)
     if($observations.Count){throw "Trainer logged as wild $code"}
     $ctrMapPanel.UpdateTeam([string[]]($battleRows+@($mapTag,'wild-encounter')),[uint32]125)
     if($observations.Count -ne 1){throw "CTR missing sighting $code"}
     foreach($unknown in 'location 65536','location -1',('location '+@(360,536)[$set]),''){
      $ctrMapPanel.UpdateTeam([string[]]($baseRows+@($mapTag)),[uint32]125)
      $ctrMapPanel.UpdateTeam([string[]]($baseRows+@($unknown)),[uint32]125)
      if($rIndex.GetValue($ctrMapPanel) -or $t.GetProperty('RouteView',$f).GetValue($ctrMapPanel)){throw "Stale location $code $unknown"}
     }
    }finally{$ctrMapPanel.Dispose()}
   }
   $addrList=@(0x8ce2814,0x8cfbd88,0x34197648,0x33f8127c)[$set],@(0x8c6a6ac,0x8c71dc0,0x330d8fc0,0x33015210)[$set],@(0x8c79c3c,0x8c81340,0x330d67d0,0x33012818)[$set],@(0x8c82ba0,0x8c8b36c,0x33124d58,0x33061168)[$set],@(0x8c67ecc,0x8c6f5e0,0x330d647c,0x330124a8)[$set]
   $bagBase=@(0x8c67564,0x8c6ec70,0x330d5934,0x33011934)[$set]
   $bagBytes=@(0x640,0x640,0x6b8,0x6ac)[$set]
   $bagData=New-Object byte[] $bagBytes
   $stoneReader=[Func[int,int,byte[]]]{
    param($address,$size)
    $pos=$address-$bagBase
    if($pos -lt 0 -or $pos+$size -gt $bagBytes -or $size -gt 512){throw "CTR item bounds $code"}
    $response=New-Object byte[] ($size+16)
    [Array]::Copy($bagData,$pos,$response,16,$size)
    return ,$response
   }
   $stoneMethod=$partyType.GetMethod('CtrStones',$flags)
   $stoneArgs=@($code.Substring(0,3),$stoneReader)
   $bagIds=@(80,81,82,83,84,85,107,108,109,849)
   for($si=0;$si -lt 10;$si++){
    $pos=if($si -eq 9){$bagBytes-4}else{$si*160}
    $entry=if($set -lt 2){$bagIds[$si]+65536}else{$bagIds[$si]+1024+0x40000000}
    [BitConverter]::GetBytes([int]$entry).CopyTo($bagData,$pos)
   }
   $bits=$stoneMethod.Invoke($null,$stoneArgs)
   if($bits -ne $(if($set -lt 2){511}else{1023})){throw "CTR stones $code $bits"}
   $stoneSample=$partyType.GetMethod('Empty',$flags).Invoke($null,@())
   $p.UpdateTeam([string[]]($stoneSample+@("stones $bits")),$null)
   foreach($itemId in $bagIds){
    $itemName=$t.GetMethod('Item',$f).Invoke($p,@([long]$itemId))
    if($t.GetMethod('StoneAvailable',$f).Invoke($p,@($itemName)) -ne ($itemId -ne 849 -or $set -ge 2)){throw "CTR item $code $itemName"}
   }
   foreach($qty in 1,1000){
    $itemId=if($qty -eq 1){80}else{81}
    [BitConverter]::GetBytes([int]($itemId+$qty*$(if($set -lt 2){65536}else{1024}))).CopyTo($bagData,160)
    if($stoneMethod.Invoke($null,$stoneArgs)){throw "CTR invalid item $code $qty"}
   }
   $p.UpdateTeam($stoneSample,$null)
   if($t.GetField('stoneMask',$f).GetValue($p)){throw "CTR stale item $code"}
   $brokenCtr=-1
   $readCtr=[Func[int,int,byte[]]]{
    param($address,$size)
    $block=New-Object byte[] ($size+16)
    if($set -lt 2 -and $address -eq @(0x8c6a6a0,0x8c6ddd4)[$set] -and $size -eq 2){
     $block[16]=133;$block[17]=240
     return ,$block
    }
    if($set -ge 2 -and $address -eq @(0x3313d5c4,0x330799d4)[$set-2] -and $size -eq 768){
     $start7=16+@(0,168)[$set-2]
     $record7=@(100,4,0,61,30,31,20,3,6,7,8,9,17,10,7,21,11,10,0,90,12)
     foreach($index7 in 0..20){$block[$start7+4*$index7]=$record7[$index7]}
     foreach($index7 in 21..37){$block[$start7+4*$index7]=$index7}
     if($badRecord -eq 8){$block[$start7+4*29+3]=255}
     $block[$start7+152]=54
     $block[$start7+41*4]=87
     if($badRecord -eq 9){$block[$start7+70*4+3]=255}
     [BitConverter]::GetBytes([uint16]4567).CopyTo($block,($start7+596))
     if($badRecord -eq 1){$block[$start7+152]=55}
     if($badRecord -eq 2){$block[$start7+12]=1}
     if($badRecord -eq 3){$block[$start7+28]=21}
     if($badRecord -eq 4){$block[$start7+60]=1}
     if($badRecord -eq 5){$block[16+152+84]=54}
     if($badRecord -eq 6){return ,([byte[]]::new(339))}
     return ,$block
    }
    if($set -lt 2 -and $address -eq ($addrList[3]-252) -and $size -eq 600){
     [BitConverter]::GetBytes([uint16]7).CopyTo($block,580)
     foreach($i in 0..62){$block[16+4*$i]=100+$i}
     if($badRecord -eq 4){$block[267]=255}
     if($badRecord -eq 3){$block[119]=255}
     if($badRecord -eq 9){$block[16+4*@(79,37)[$set]+3]=255}
     $block[268]=44
     if($badRecord -eq 1){$block[268]=45}
     if($badRecord -eq 2){$block[19]=255}
     return ,$block
    }
    if($brokenCtr -eq 5 -and $address -eq $addrList[4]){
     $packed=if($set -lt 2){25+65536*1000}else{25+1024*1000}
     [BitConverter]::GetBytes([int]$packed).CopyTo($block,16)
     return ,$block
    }
    if($brokenCtr -eq $addrList.IndexOf($address)){$block[19]=255;return ,$block}
    switch($addrList.IndexOf($address)){
     0 {$block[16]=1;$block[18]=5}
     1 {$block[16]=77;$block[$size+12]=14}
     2 {$block[16]=123}
     3 {$block[16]=44;if($size -eq 8){$block[20]=98;if($badRecord -eq 7){$block[20]=44}}}
     4 {$block[16]=25;if($set -ge 2){$block[17]=8;$block[19]=128}else{$block[18]=2}}
     default {throw "CTR address $address"}
    }
    return ,$block
   }
   $hid=New-Object byte[] 280
   $clockMethod=$partyType.GetMethod('CtrClock',$flags)
   foreach($base in 16,184){
    [BitConverter]::GetBytes([long]268111856).CopyTo($hid,$base)
    [BitConverter]::GetBytes([long]258945640).CopyTo($hid,($base+8))
    $hid[$base+16]=4
   }
   $hid[44]=1
   $hid[120]=1
   $hid[252]=1
   if($clockMethod.Invoke($null,@(,$hid.PSObject.BaseObject)) -ne 'hid 61 4097'){throw "HID timing $code"}
   foreach($pos in 32,200,44,120,252,198){
    $invalid=$hid.Clone()
    $invalid[$pos]=255
    if($clockMethod.Invoke($null,@(,$invalid.PSObject.BaseObject)) -ne ''){throw "HID stale $code $pos"}
   }
   $badRecord=0
   $ctrRows=$partyType.GetMethod('Empty',$flags).Invoke($null,@())
   $line=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$ctrRows.PSObject.BaseObject,$readCtr))
   $want=if($set -lt 2){'stats 3900 77 14 44 101 100 104 105 106 107 109 110 108 111 125 127 112 113 114 115 116 117 118 119 120 121 122 123 124 126 128 129 130 131 134 135 132 133 159 160 161 162'}else{'stats 3900 77 14 44 98 4 100 61 30 31 20 6 7 3 8 90 12 9 17 10 7 21 11 10 21 22 23 29 27 28 24 33 34 35 25 26 30 31 32 36 37 54'}
   $baseStats=$want
   $extraCount=if($set -lt 2){133}else{132}
   $extraData=$line.Split(' ')[43..(42+$extraCount)]
   if($extraData[-1] -ne @(0,7,0,4567)[$set] -or $extraData.Count -ne $extraCount){throw "CTR 16-bit records $code"}
   if($set -ge 2 -and $extraData[4] -ne 87){throw "CTR Z-Moves $code"}
   $want+=' '+($extraData -join ' ')
   $badRecord=9
   $filtered=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$ctrRows.PSObject.BaseObject,$readCtr))
   $badRecord=0
   $expectedFiltered=if($set -eq 3){$baseStats}else{$want}
   if($filtered -ne $expectedFiltered){throw "CTR version-specific record validation $code"}
   $badgeMask=if($set -lt 2){133}else{-1}
   $progressMask=if($set -lt 2){133}else{0}
   $amount=if($set -lt 2){200}else{120}
   if($line -ne $want -or $ctrRows[1] -ne '123' -or $ctrRows[9] -ne "-1 $progressMask 1 25 2 $amount"){throw "CTR stats $code $line"}
   foreach($brokenCtr in 0,1,3,4,5){
    $partial=$partyType.GetMethod('Empty',$flags).Invoke($null,@())
    $status=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$partial.PSObject.BaseObject,$readCtr))
    if($brokenCtr -eq 5){
     if($status -ne $want -or $partial[9] -ne "-1 $progressMask"){throw "CTR invalid bag $code"}
    }elseif($brokenCtr -eq 4){
     if($status -ne $want -or $partial[9] -ne "-1 $progressMask 0"){throw "CTR empty bag $code"}
    }elseif($null -ne $status -or $partial[9] -ne $ctrRows[9] -or $partial[1] -ne '123'){throw "CTR partial $code $brokenCtr"}
   }
   $brokenCtr=-1
   $ctrRows[2]='1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10'
   $p.UpdateTeam([string[]]($ctrRows+@($line)),$null)
   if($t.GetField("mask",$f).GetValue($p) -ne $badgeMask){throw "CTR badges $code"}
   if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne $baseStats){throw "CTR stats view $code"}
   if($set -lt 2){
    $badRecord=4
    $base7=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$ctrRows.PSObject.BaseObject,$readCtr))
    if($base7 -ne ($want.Split(' ')[0..24] -join ' ')){throw "CTR6 extended fallback $code"}
    $badRecord=3
    $partialStats=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$ctrRows.PSObject.BaseObject,$readCtr))
    if($partialStats -ne 'stats 3900 77 14 44 101 100 104 105 106 107 109 110'){throw "CTR extended fallback $code"}
    foreach($badRecord in 1,2){
     $fallback=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$ctrRows.PSObject.BaseObject,$readCtr))
     if($fallback -ne 'stats 3900 77 14 44'){throw "CTR fallback $code $badRecord"}
    }
    $badRecord=0
   }
   if($set -ge 2){
    $badRecord=8
    $base7=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$ctrRows.PSObject.BaseObject,$readCtr))
    if($base7 -ne (($want.Split(' '))[0..24] -join ' ')){throw "CTR7 extended fallback $code"}
    foreach($badRecord in 1..6){
     $fallback=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$ctrRows.PSObject.BaseObject,$readCtr))
     if($fallback -ne 'stats 3900 77 14 44 98'){throw "CTR7 fallback $code $badRecord"}
    }
    $badRecord=7
    $fallback=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$ctrRows.PSObject.BaseObject,$readCtr))
    if($fallback -ne 'stats 3900 77 14 44 44'){throw "CTR7 unspent $code"}
    $badRecord=0
   }
   Test-ExtraSteps $code $ctrRows @($line)
   if($gen -in 6,7){
    $t.GetMethod('ShowCounters',$f).Invoke($p,@())
    $sv=$t.GetField('counterPanel',$f).GetValue($p)
    $bmp=New-Object Drawing.Bitmap $sv.Width,$sv.Height
    try{
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "records-$code.png"))}
     $more6=$sv.Controls['moreStats'+$gen]
     $click6=[Windows.Forms.Control].GetMethod('OnClick',$f)
     $moreLabel=$more6.Text
     $recordsTab=if($set -eq 1){'counter3'}else{'counter2'}
     $click6.Invoke($sv.Controls.Find($recordsTab,$true)[0],@([EventArgs]::Empty))
     $listCtr=$sv.Controls.Find("recordDetails$gen",$true)[0]
     if($listCtr.Items.Count -ne @(107,72,120,132)[$set] -or $more6.Visible){throw "CTR details $code $($listCtr.Items.Count)"}
     $shownIds=@($listCtr.Items|ForEach-Object {$t.GetProperty('StatFields',$f).GetValue($p)[$_].GetType().GetField('id',$f).GetValue($t.GetProperty('StatFields',$f).GetValue($p)[$_])})
     if(($shownIds -contains 123 -and $set -eq 1) -or ($shownIds -contains 179 -and $set -eq 0) -or ($shownIds -contains 188 -and $set -eq 2)){throw "CTR version fields $code"}
     $listCtr.TopIndex=6
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save("$env:PRP_PREVIEW_DIR/details-$code.png")}
     $p.UpdateTeam([string[]]($ctrRows+@($baseStats)),$null)
     if($listCtr.Items.Count -ne 1){throw "Stale CTR details $code"}
     $p.UpdateTeam([string[]]($ctrRows+@($line)),$null)
     $click6.Invoke($sv.Controls.Find('counter0',$true)[0],@([EventArgs]::Empty))
     $click6.Invoke($more6,@([EventArgs]::Empty))
     if($moreLabel -eq $more6.Text){throw "CTR counters toggle $code"}
     $p.UpdateTeam([string[]]($ctrRows+@($base7)),$null)
     if($more6.Text -match '/4'){throw "Stale extra pages $code"}
     $p.UpdateTeam([string[]]($ctrRows+@($line)),$null)
     if($more6.Text -notmatch '2/4'){throw "Missing restored pages $code"}
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "more-$code.png"))}
     if($gen -in 6,7){
      foreach($page7 in 2..4){
       if($more6.Text -notlike "*/4*" -or $more6.Text -notlike "*$page7/4*"){throw "CTR7 next $code $page7"}
       $click6.Invoke($more6,@([EventArgs]::Empty))
       $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
       if($env:PRP_PREVIEW_DIR){$bmp.Save("$env:PRP_PREVIEW_DIR/extra-$code-$page7.png")}
      }
      $p.UpdateTeam([string[]]($ctrRows+@($base7)),$null)
      $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
      $click6.Invoke($more6,@([EventArgs]::Empty))
      if($more6.Text -ne $moreLabel){throw "CTR7 overview $code"}
      $p.UpdateTeam([string[]]($ctrRows+@($line)),$null)
      $click6.Invoke($more6,@([EventArgs]::Empty))
     }
     $click6.Invoke($sv.Controls.Find('counter1',$true)[0],@([EventArgs]::Empty))
     if($more6.Visible){throw "CTR daycare overlap $code"}
     $click6.Invoke($sv.Controls.Find('counter0',$true)[0],@([EventArgs]::Empty))
     if($more6.Text -ne $moreLabel){throw "CTR counters reset $code"}
    }finally{$bmp.Dispose();$sv.Dispose()}
   }
   $readCare=[Func[int,int,byte[]]]{
    param($address,$size)
    $offset=$address-@(0x8c7ff44,0x8c88178,0x3313ec00,0x3307b010)[$set]
    if($offset -ne 0 -and !($offset -eq 496 -and $set -eq 1)){throw "Unexpected daycare $address"}
    $block=New-Object byte[] ($size+16)
    if($set -lt 2){
     $block[16]=1;$block[20]=31;[Array]::Copy($ctrFixture,16,$block,24,232)
     if($offset){$block[256]=1;$block[260]=42;$block[496]=1}
    }else{$block[249]=1;$block[488]=1;[Array]::Copy($ctrFixture,16,$block,250,232)}
    return ,$block
   }
   $careLine=$partyType.GetMethod('CtrCare',$flags).Invoke($null,@($code.Substring(0,3),$readCare))
   $careWant=if($set -eq 0){'care 1 31 0 0 0 1 0'}elseif($set -eq 1){'care 1 31 0 0 0 1 0 1 31 1 42 1 1 0'}else{'care 0 0 1 0 1 0 1'}
   if($careLine -ne $careWant){throw "CTR daycare $code $careLine"}
   $p.UpdateTeam([string[]]($ctrRows+@($line,$careLine)),$null)
   $t.GetMethod('ShowCounters',$f).Invoke($p,@())
   $sv=$t.GetField('counterPanel',$f).GetValue($p)
   $bmp=New-Object Drawing.Bitmap $sv.Width,$sv.Height
   try{
    $tabNumber=if($set -eq 1){2}else{1}
    $careTab=$sv.Controls.Find("counter$tabNumber",$true)[0]
    $careTab.GetType().GetMethod('OnClick',$f).Invoke($careTab,@([EventArgs]::Empty))
    $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "care-$code.png"))}
    $p.UpdateTeam([string[]]($ctrRows+@($line,'care 2 0 0 0 1 0 0')),$null)
    if($t.GetField('daycareData',$f).GetValue($p) -or !$t.GetField('gameCounters',$f).GetValue($p)){throw "Invalid care fallback $code"}
   }finally{$bmp.Dispose();$sv.Dispose()}
   $profileLog=$t.GetField('recordFile',$f)
   $profileRecords=$t.GetField('records',$f).GetValue($p)
   $firstLog="$tmp/$code/0000007B.tsv"
   if(!(Test-Path -LiteralPath $firstLog)){throw "Missing trainer log $code"}
   $ctrRows[1]='4294967295'
   $ctrRows[2]=$ctrRows[2].Replace('1 123 ','4 456 ')
   $p.UpdateTeam($ctrRows,$null)
   if(($profileRecords.Keys -like '1-0000007B-*') -or !(Test-Path -LiteralPath "$tmp/$code/FFFFFFFF.tsv")){throw "Trainer separation $code"}
   $ctrRows[1]=''
   $ctrRows[2]=$ctrRows[2].Replace('4 456 ','7 789 ')
   $p.UpdateTeam($ctrRows,$null)
   if($profileLog.GetValue($p) -or (Test-Path -LiteralPath "$tmp/$code/console.tsv") -or @(Get-Content "$tmp/$code/FFFFFFFF.tsv").Count -ne 1){throw "Unknown trainer leaked $code"}
   $ctrRows[1]='123'
   $ctrRows[2]='-'
   $p.UpdateTeam($ctrRows,$null)
   if(!($profileRecords.Keys -like '1-0000007B-*') -or $profileRecords.Count -ne 1){throw "Trainer reload $code"}
   $p.UpdateTeam([string[]]@('partial'),$null)
  }
  if($code -in 'GC6J','GXXJ'){
   $shadowHint=$t.GetMethod('ShadowHint',$f)
   $shadowRow=[long[]]::new(35)
   $shadowRow[32]=12
   $shadowRow[33]=1
   $shadowRow[34]=900
   $shadowText=$shadowHint.Invoke($p,(,$shadowRow))
   if($shadowText -notmatch 'Shadow ID 12' -or $shadowText -notmatch 'Shadow EXP 900'){throw "Shadow EXP $code"}
   $shadowRow[33]=2
   if($shadowHint.Invoke($p,(,$shadowRow)) -notmatch 'Purified'){throw "Shadow state $code"}
   $gcReport=if($code -eq 'GC6J'){'stats 321 99 500'}else{'stats 321 99'}
   $gcRows=[string[]]@('10 0 0 0 0 0 0 0','','1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10','-','-','-','-','-','-','-1 -1 2 13 4 20 139 11 10',$gcReport)
   $p.UpdateTeam($gcRows,$null)
   if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne $gcReport -or $t.GetField('bag',$f).GetValue($p)[2] -ne 2){throw "Cube stats and bag $code"}
   $gcRows[10]=$gcReport+' 3723'
   $p.UpdateTeam($gcRows,$null)
   if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne $gcRows[10]){throw "Cube time $code"}
   $t.GetMethod('ShowCounters',$f).Invoke($p,@())
   $clockView=$t.GetField('counterPanel',$f).GetValue($p)
   $clockBitmap=New-Object Drawing.Bitmap $clockView.Width,$clockView.Height
   try{
    $clockView.DrawToBitmap($clockBitmap,$clockView.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$clockBitmap.Save((Join-Path $env:PRP_PREVIEW_DIR "clock-$code.png"))}
   }finally{$clockBitmap.Dispose();$clockView.Dispose()}
   $gcRows[10]=$gcReport
   $p.UpdateTeam($gcRows,$null)
   if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne $gcReport){throw "Stale Cube time $code"}
   $gcMask=$t.GetField('stoneMask',$f)
   $frameCheck=$t.Assembly.GetTypes() | Where-Object {$_.Name -eq 'PartyReader'} | Select-Object -First 1
   $frameCheck=$frameCheck.GetMethod('CubeFrame',[Reflection.BindingFlags]'Static,NonPublic')
   foreach($sections in @(@('care 25 10 12 810'),@($gcReport,'care 25 10 12 810'))){
    $standalone=[string[]]($gcRows[0..9]+$sections)
    if(!$frameCheck.Invoke($null,(,$standalone))){throw "Independent Cube daycare $code"}
    $p.UpdateTeam($standalone,$null)
    if(($t.GetField('daycareData',$f).GetValue($p) -join ' ') -ne '25 10 12 810'){throw "Standalone daycare $code"}
    $duplicate=[string[]]($standalone+@('care 0 0 0 0'))
    if($frameCheck.Invoke($null,(,$duplicate))){throw "Duplicate Cube daycare $code"}
   }
   $roster=[string[]]($gcRows+@("cube-roster -|$($gcRows[2])|-|-|$($gcRows[2] -replace '^\d+ ','25 ')"))
   if(!$frameCheck.Invoke($null,(,$roster))){throw "Cube roster $code"}
   $p.UpdateTeam($roster,$null)
   $cycle=$t.GetMethod('CycleCubeEnemy',$f)
   $live=$t.GetField('slots',$f)
   $cycle.Invoke($p,@(1))
   if($live.GetValue($p)[6][0] -ne 25 -or $roster[8] -ne '-'){throw "Cube sixth slot $code"}
   $cycle.Invoke($p,@(-1))
   if($t.GetField('cubeSlot',$f).GetValue($p) -ne 2){throw "Cube reverse $code"}
   $oldWidth=$p.Width
   $oldPid=$t.GetField('showPid',$f).GetValue($p)
   $targetDex=if($code -eq 'GC6J'){176}else{27}
   $six=[string[]]$roster.Clone()
   $six[8]=$gcRows[2] -replace '^1 ',"$targetDex "
   $six[-1]='cube-roster '+((2,3,4,5,25 | ForEach-Object {$gcRows[2] -replace '^1 ',"$_ "}) -join '|')
   $p.UpdateTeam($six,$null)
   $t.GetMethod('SelectBattler',$f).Invoke($p,@(6,$true))
   $clickRoster=$t.GetMethod('OnMouseDown',$f)
   foreach($w in 300,328,355){
    $p.Width=$w
    $t.GetField('showPid',$f).SetValue($p,($w -ne 328))
    $span=$t.GetProperty('CubeSpan',$f).GetValue($p)
    foreach($pos in 5,0){
     $x=8+$pos*$span
     if($t.GetMethod('Hit',$f).Invoke($p,@($x,120)) -ne (600+$pos)){throw "Roster hit $code $w"}
     $clickRoster.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$x,120,0)))
     if($t.GetField('cubeSlot',$f).GetValue($p) -ne $pos){throw "Roster click $code $w"}
    }
    $lens=$t.GetMethod('CubeLookup',$f).Invoke($p,@())
    if($lens.IsEmpty -or $lens.Right -gt ($w-122)){throw "Roster lookup $code $w"}
    if($env:PRP_PREVIEW_DIR){
     $shot=[Drawing.Bitmap]::new($p.Width,$p.Height)
     try{$p.DrawToBitmap($shot,$p.ClientRectangle);$shot.Save("$env:PRP_PREVIEW_DIR/roster-$code-$w.png")}finally{$shot.Dispose()}
    }
   }
   $clickRoster.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,($lens.Left+8),120,0)))
   $lookupPanel=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$lookupPanel){throw "Roster dex $code"}
   $lookupPanel.Dispose()
   $p.Width=$oldWidth
   $t.GetField('showPid',$f).SetValue($p,$oldPid)
   $t.GetMethod('SelectBattler',$f).Invoke($p,@(0,$true))
   $p.UpdateTeam($gcRows,$null)
   if($live.GetValue($p)[6] -or $t.GetField('cubeSource',$f).GetValue($p)){throw "Cube stale opponent $code"}
   $cubeCare=$t.GetField('daycareData',$f)
   foreach($payload in '25 10 12 810','0 0 0 0','25 13 12 810','25 1 12 -1','0 1 1 1'){
    $snapshot=[string[]]($gcRows+@('stones 0',"care $payload"))
    if(!$frameCheck.Invoke($null,(,$snapshot))){throw "Cube care frame $code"}
    $p.UpdateTeam($snapshot,$null)
    $careResult=$cubeCare.GetValue($p)
    if($payload -in '25 10 12 810','0 0 0 0'){
     if(($careResult -join ' ') -ne $payload){throw "Cube daycare $code $payload"}
     $t.GetMethod('ShowCounters',$f).Invoke($p,@())
     $careView=$t.GetField('counterPanel',$f).GetValue($p)
     $careBitmap=New-Object Drawing.Bitmap $careView.Width,$careView.Height
     try{
      [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($careView.Controls.Find('counter1',$true)[0],@([EventArgs]::Empty))
      $careView.DrawToBitmap($careBitmap,$careView.ClientRectangle)
      if($env:PRP_PREVIEW_DIR){$careBitmap.Save((Join-Path $env:PRP_PREVIEW_DIR "care-$code-$($careResult[0]).png"))}
     }finally{$careBitmap.Dispose();$careView.Dispose()}
    }elseif($careResult){throw "Bad Cube care $code $payload"}
   }
   $p.UpdateTeam($gcRows,$null)
   if($cubeCare.GetValue($p)){throw "Stale Cube care $code"}
   foreach($bits in 32,64,128,192,0,256,64){
    $snapshot=[string[]]($gcRows+@("stones $bits"))
    if(!$frameCheck.Invoke($null,(,$snapshot))){throw "Cube frame $code"}
    $p.UpdateTeam($snapshot,$null)
    $xd=$code -eq 'GXXJ'
    if($gcMask.GetValue($p) -ne $(if($bits -le 63 -or $xd -and $bits -le 255){$bits}else{0})){throw "Cube stones $code $bits"}
    $eevee=New-Object long[] 31
    $eevee[0]=133;$eevee[2]=10;$eevee[30]=220
    $branch=$t.GetMethod('PersonalBranch',$f).Invoke($p,@(133,$eevee.PSObject.BaseObject))
    if($branch -ne $(if($xd -and $bits -eq 64){196}elseif($xd -and $bits -eq 128){197}else{0})){throw "Cube shard $code $bits $branch"}
    if($branch){
     foreach($value in 219,220){
      $eevee[30]=$value
      $ea=[object[]]@(133,$eevee.PSObject.BaseObject,$false)
      $null=$t.GetMethod('EvolutionBadge',$f).Invoke($p,$ea)
      if($ea[2] -ne ($value -eq 220)){throw "XD shard friendship $bits $value"}
     }
    }
   }
   $p.UpdateTeam($gcRows,$null)
   if($gcMask.GetValue($p)){throw "Cube stale stones $code"}
   $gcRows[9]='-1 -1'
   $p.UpdateTeam([string[]]$gcRows[0..9],$null)
   if($t.GetField('gameCounters',$f).GetValue($p) -or $t.GetField('bag',$f).GetValue($p)){throw "Cube stale $code"}
  }
  if($code -match '^(AX|BP)'){
   $blocked=$t.GetMethod('BlockedByType',[Reflection.BindingFlags]'NonPublic,Static')
   $immunities=@{73=@(11);77=@(3,8);92=@(3,8);139=@(3,8);86=@(4);137=@(7);261=@(9);45=@();28=@();109=@()}
   foreach($id in $immunities.Keys){
    foreach($typeId in 0..16){
     $expectedBlock=$immunities[$id] -contains $typeId
     if($blocked.Invoke($null,@($id,0,$typeId)) -ne $expectedBlock -or $blocked.Invoke($null,@($id,$typeId,0)) -ne $expectedBlock){throw "Status matchup $code $id $typeId"}
    }
   }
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
   $t.GetMethod('ReadCare',$f).Invoke($p,@('care 1 123 1 456 1 277 411'))
   if(($t.GetField('daycareData',$f).GetValue($p) -join ',') -ne '1,123,1,456,1,252,358'){throw "GBA care mapping $code"}
   $tab=$view.Controls.Find('counter1',$true)[0]
   $tab.GetType().GetMethod('OnClick',$f).Invoke($tab,@([EventArgs]::Empty))
   $bmp=New-Object Drawing.Bitmap $view.Width,$view.Height
   try{
    $view.DrawToBitmap($bmp,$view.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "care-$code.png"))}
    $tr3=$t.GetMethod("ReadTrainer4",$f)
    $tr3.Invoke($p,@("trainer3 45296 123456 8 386 2 31"))
    $tr3data=$t.GetField("trainer4",$f)
    if($tr3data.GetValue($p)[5] -ne 31){throw "GBA trainer $code"}
    $overview3=$view.Controls.Find("counter0",$true)[0]
    $overview3.GetType().GetMethod("OnClick",$f).Invoke($overview3,@([EventArgs]::Empty))
    $view.DrawToBitmap($bmp,$view.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$bmp.Save("$env:PRP_PREVIEW_DIR/overview3-$code.png")}
    $statsMove=$view.GetType().GetMethod("OnMouseMove",$f)
    $statsPoint=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,15,34,0)
    $statsMove.Invoke($view,@($statsPoint))
    $statsTip=$t.GetField("tip",$f).GetValue($p)
    if($statsTip.GetToolTip($view) -notlike '*12:34:56*31'){throw "GBA overview time and heals $code"}
    $tr3tab=$view.Controls.Find("counter3",$true)[0]
    $tr3tab.GetType().GetMethod("OnClick",$f).Invoke($tr3tab,@([EventArgs]::Empty))
    $view.DrawToBitmap($bmp,$view.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$bmp.Save("$env:PRP_PREVIEW_DIR/trainer3-$code.png")}
    $raw3=if($code -match '^AX'){0..49}else{0..51}
    $raw3[1]=0x12C2238
    $countsReader=$t.GetMethod("ReadCounts3",$f)
    $countsReader.Invoke($p,@("counts3 "+($raw3 -join " ")))
    $more3=$view.Controls.Find("counter2",$true)[0]
    $more3.GetType().GetMethod("OnClick",$f).Invoke($more3,@([EventArgs]::Empty))
    $list3=$view.Controls.Find("recordDetails3",$true)[0]
    $total3=if($code -match '^AX'){35}elseif($code -match '^BPE'){38}else{21}
    $numbers=$t.GetField('details5',$f).GetValue($p)
    if($list3.Items.Count -ne $total3 -or $numbers[0] -ne 1082096 -or $numbers[1] -ne 10){throw "GBA record fields $code $numbers"}
    $view.DrawToBitmap($bmp,$view.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$bmp.Save("$env:PRP_PREVIEW_DIR/details3-$code.png")}
    $raw3[1]=0x13c00
    $countsReader.Invoke($p,@("counts3 "+($raw3 -join " ")))
    if($t.GetField('details5',$f).GetValue($p)[0] -ne -1){throw "GBA invalid clock $code"}
    $countsReader.Invoke($p,@("counts3 1"))
    if($list3.Items.Count -ne 1){throw "GBA stale records $code"}
    $tr3.Invoke($p,@("trainer3 45296 123456 8 387 2 31"))
    if($tr3data.GetValue($p)){throw "Stale GBA trainer $code"}
    $overview3.GetType().GetMethod("OnClick",$f).Invoke($overview3,@([EventArgs]::Empty))
    $view.DrawToBitmap($bmp,$view.ClientRectangle)
    $statsMove.Invoke($view,@($statsPoint))
    if($statsTip.GetToolTip($view) -like '*12:34:56*'){throw "Stale GBA overview $code"}
   }finally{$bmp.Dispose()}
   $read.Invoke($p,@('stats 2 3'))
   if($null -ne $counts.GetValue($p)){throw 'stale counters'}
   $view.Dispose()
  }
  if($code -match '^(ADA|APA|CPU|IPK|IPG|IR.)'){
   $ndsForms=$t.GetField('formStats',$f).GetValue($p)
   $formCount=if($code -match '^A'){5}elseif($code -match '^IR[ED]'){24}elseif($code -match '^IR'){18}else{12}
   if($ndsForms.Count -ne $formCount){throw "Form count $code"}
   $rotom=New-Object long[] 34
   $rotom[0]=479;$rotom[33]=1
   $metadata=$t.GetMethod('MemberData',$f)
   $heat=$metadata.Invoke($p,(,$rotom.PSObject.BaseObject))
   $expectedType=if($code -match '^IR'){9}else{7}
   $expectedTotal=if($code -match '^A'){440}else{520}
   if($heat[1] -ne $expectedTotal -or $heat[2] -ne 12 -or $heat[3] -ne $expectedType){throw "Rotom type $code"}
   $rotom[33]=31
   if($metadata.Invoke($p,(,$rotom.PSObject.BaseObject))[1] -ne 440){throw "Unknown form $code"}
  }
  if($code -match '^(EK|EC|BN|A2)'){
   $ctrForms=$t.GetField('formStats',$f).GetValue($p)
   $ctrMeta=$t.GetMethod('MemberData',$f)
   if($ctrForms.Count -ne $(if($code -match '^A2'){124}elseif($gen -eq 7){119}elseif($code -match '^EK'){60}else{83})){throw "CTR form roster $code"}
   $xy=$code -match '^EK'
   foreach($dexMega in 380,381,382,383,384,719){
    if($ctrForms.ContainsKey([int]($dexMega*32+1)) -eq $xy){throw "Version-specific transformation $code $dexMega"}
   }
   if($ctrForms[32961][3] -ne 15 -or $ctrForms[32962][3] -ne 2){throw "Charizard X/Y $code"}
   if($ctrForms[2081][1] -ne $(if($gen -eq 6){590}else{600})){throw "Mega Alakazam $code"}
   if($ctrForms[21793][7] -ne 150 -or $ctrForms[21793][8] -ne 50){throw "Blade stats $code"}
   if($ctrForms.ContainsKey(23041) -eq $xy){throw "Hoopa version $code"}
   if($ctrForms.ContainsKey(25603) -ne ($code -match '^A2')){throw "Ultra Necrozma version $code"}
   if($gen -eq 7 -and ($ctrForms[23873][1] -ne 620 -or $ctrForms[22980][6] -ne 216)){throw "School/Complete stats $code"}
   $ctrLevels=$t.GetField('formLevels',$f).GetValue($p)
   if($ctrLevels.Count -ne $ctrForms.Count){throw "CTR learnsets $code"}
   if($gen -eq 7 -and $ctrLevels[1185] -notmatch '1:181(,|$)'){throw "Alolan Vulpix Powder Snow $code"}
   foreach($formKey in $ctrForms.Keys){
    foreach($length in 34,41){
     $memberCtr=New-Object long[] $length
     $memberCtr[0]=($formKey -band 32767) -shr 5
     $memberCtr[$length-1]=$formKey -band 31
     $actualCtr=$ctrMeta.Invoke($p,(,$memberCtr.PSObject.BaseObject))
     $titleCtr=$t.GetMethod('BattleName',$f).Invoke($p,@($memberCtr.PSObject.BaseObject,[int]$memberCtr[0]))
     if(!$titleCtr.EndsWith($t.GetField('formNames',$f).GetValue($p)[$formKey])){throw "Form title $code $formKey"}
     if(($actualCtr -join ',') -ne ($ctrForms[$formKey] -join ',')){throw "CTR form $code $formKey $length"}
     if($memberCtr[0] -eq 479 -and ($actualCtr[1] -ne 520 -or $actualCtr[3] -ne @(0,9,10,14,2,11)[$memberCtr[$length-1]])){throw "Rotom $code $formKey"}
    }
   }
  }
  $coverageSlots=$t.GetField('slots',$f).GetValue($p)
  $coverageSlots[0]=[long[]](1,1,5,0,20,10,10,10,10,10,20,0,85,10,0,0,0,0,0,0)
  $touch=$t.GetMethod('OnMouseDown',$f)
  $pressPanel={param($x,$y) $touch.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$x,$y,0)))}
  & $pressPanel ($p.Width-40) 15
  $navView=$t.GetField('page',$f)
  $noTeamPanel=[Activator]::CreateInstance($t,@($code))
  try{
   $noTeamPanel.Size=New-Object Drawing.Size 300,234
   $emptyPress={param($x,$y) $touch.Invoke($noTeamPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$x,$y,0)))}
   & $emptyPress 260 15
   if($navView.GetValue($noTeamPanel).ToString() -ne 'Extras'){throw "Settings before party $code"}
   $emptyHit=$t.GetMethod('Hit',$f)
   foreach($idx in 0..11){
    $r=$t.GetMethod('ExtraBounds',$f).Invoke($noTeamPanel,@($idx))
    $expectedExtra=if($idx -eq 11){16}elseif($t.GetMethod('ExtraEnabled',$f).Invoke($noTeamPanel,@($idx))){200+$idx}else{-1}
    if($emptyHit.Invoke($noTeamPanel,@($r.Left,$r.Top)) -ne $expectedExtra -or $emptyHit.Invoke($noTeamPanel,@(($r.Right-1),($r.Bottom-1))) -ne $expectedExtra){throw "Settings hit $idx $code"}
   }
   & $emptyPress 230 211
   if($navView.GetValue($noTeamPanel).ToString() -ne 'Home'){throw "Settings exit without party $code"}
   if($code -match '^(AX|BP)'){
    $stars=$t.GetField('bookmarks',$f).GetValue($noTeamPanel)
    $stars.Clear()
    if($emptyHit.Invoke($noTeamPanel,@(45,58)) -ne -1){throw "Invisible favorite $code"}
    foreach($n in 1,25,277,4){[void]$stars.Add($n)}
    foreach($width in 300,328,355){
     $noTeamPanel.Width=$width
     foreach($idx in 0..2){
      $fav=$t.GetMethod('FavoriteBounds',$f).Invoke($noTeamPanel,@($idx))
      if($emptyHit.Invoke($noTeamPanel,@($fav.Left,$fav.Top)) -ne 241+$idx -or
         $emptyHit.Invoke($noTeamPanel,@($fav.Right,$fav.Top)) -ne -1){throw "Startup portrait $idx $code"}
     }
    }
    & $emptyPress ($fav.Left+5) 58
    $starDex=$t.GetField('dexPanel',$f).GetValue($noTeamPanel)
    if($starDex.Controls.Find('DexTitle',$true)[0].Text -notmatch '#252'){throw "Hoenn slot lookup $code"}
    $t.GetField('dexBack',$f).GetValue($noTeamPanel).Invoke()
    $noTeamPanel.UpdateTeam([string[]]@('','','1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10','-','-','-','-','-','-','0 -1'),$null)
    if($emptyHit.Invoke($noTeamPanel,@(45,58)) -eq 241 -or !$t.GetField('slots',$f).GetValue($noTeamPanel)[0]){throw "Startup to team $code"}
   }
   if($code -match '^(AX|BP)'){
    $t.GetField('recordRoot',$f).SetValue($noTeamPanel,"$tmp/shortcuts-$code")
    $noTeamPanel.UpdateTeam([string[]]@('','','1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10 0 17 0 0 0 0 0 0 0 0 0','-','-','-','-','-','-','0 -1 1 13 2 20','bag 13 2'),$null)
    $portrait=$t.GetProperty('ViewedMember',$f).GetValue($noTeamPanel)
    if(!$portrait){throw "Shortcut sample $code"}
    foreach($width in 300,360){
     $noTeamPanel.Width=$width
     $split=$width-122
     if($emptyHit.Invoke($noTeamPanel,@(($split-10),42)) -ne 18 -or $emptyHit.Invoke($noTeamPanel,@(($split-21),42)) -ne 46){throw "Gear hit $code"}
     foreach($virus in 0,17){
      $portrait[21]=$virus
      $lens=$split-11
      if($virus){$lens-=58}
      if($emptyHit.Invoke($noTeamPanel,@($lens,122)) -ne 17 -or $emptyHit.Invoke($noTeamPanel,@(16,122)) -ne 7){throw "Route and bag hit $code $width $virus"}
     }
    }
    if($env:PRP_PREVIEW_DIR){
     $shot=[Drawing.Bitmap]::new(360,234)
     try{$noTeamPanel.DrawToBitmap($shot,$noTeamPanel.ClientRectangle);$shot.Save("$env:PRP_PREVIEW_DIR/shortcuts-$code.png")}finally{$shot.Dispose()}
    }
    & $emptyPress ($split-10) 42
    if($navView.GetValue($noTeamPanel).ToString() -ne 'Menu'){throw "Gear menu $code"}
    & $emptyPress ($width-40) 15
    & $emptyPress $lens 122
    if(!$t.GetField('dexPanel',$f).GetValue($noTeamPanel)){throw "Road shortcut $code"}
    $t.GetField('dexBack',$f).GetValue($noTeamPanel).Invoke()
    $t.GetField('mask',$f).SetValue($noTeamPanel,7)
    $t.GetField('badgeStyle',$f).SetValue($noTeamPanel,0)
    $t.GetField('currentRoute',$f).SetValue($noTeamPanel,1)
    foreach($placement in 0..3){
     $t.GetField('badgeLayout',$f).SetValue($noTeamPanel,$placement)
     $body=$t.GetMethod('BadgeBody',$f).Invoke($noTeamPanel,(,$null))
     $gx=$body.Left+[int](($split-10)*$body.Width/$width)
     $gy=$body.Top+[int](9*$body.Height/181)
     $rx=$body.Left+[int]($lens*$body.Width/$width)
     $ry=$body.Top+[int](89*$body.Height/181)
     if($emptyHit.Invoke($noTeamPanel,@($gx,$gy)) -ne 18 -or $emptyHit.Invoke($noTeamPanel,@($rx,$ry)) -ne 17){throw "Badge shortcuts $code $placement"}
    }
    & $emptyPress $rx $ry
    $routePopup=$t.GetField('dexPanel',$f).GetValue($noTeamPanel)
    if(!$routePopup -or !$routePopup.Controls.Find('DexTitle',$true).Count){throw "Current route shortcut $code"}
    $routePopup.Dispose()
   }
  }finally{$noTeamPanel.Dispose()}
  & $pressPanel ($p.Width-32) 212
  if($navView.GetValue($p).ToString() -ne 'Extras'){throw "Settings menu entry $code"}
  & $pressPanel 35 52
  $appearanceOverlay=$t.GetField('optionsPanel',$f).GetValue($p)
  if(!$appearanceOverlay){throw "Appearance entry $code"}
  $appearanceOverlay.Dispose()
  if($navView.GetValue($p).ToString() -ne 'Extras'){throw "Appearance back $code"}
  & $pressPanel ($p.Width-32) 212
  if($navView.GetValue($p).ToString() -ne 'Menu'){throw "Settings back to menu $code"}
  & $pressPanel 24 83
  if($navView.GetValue($p).ToString() -ne 'Defense'){throw "Defense from menu $code"}
  $toggleField=$t.GetField('includeAbility',$f)
  $oldDefense=$toggleField.GetValue($p)
  if($t.GetMethod('Hit',$f).Invoke($p,@(70,217)) -ne 239){throw "Defense switch hit $code"}
  & $pressPanel 70 217
  if($toggleField.GetValue($p) -eq $oldDefense -or $navView.GetValue($p).ToString() -ne 'Defense'){throw "Defense toggle $code"}
  & $pressPanel 70 217
  $t.GetMethod('ProcessCmdKey',$f).Invoke($p,@((New-Object Windows.Forms.Message).PSObject.BaseObject,[Windows.Forms.Keys]::Escape))|Out-Null
  if($navView.GetValue($p).ToString() -ne 'Menu'){throw "Escape to menu $code"}
  & $pressPanel ($p.Width-40) 15
  & $pressPanel 21 89
  if($navView.GetValue($p).ToString() -ne 'Defense'){throw "Defense from home $code"}
  & $pressPanel 110 75
  & $pressPanel 15 43
  & $pressPanel 2 217
  if($navView.GetValue($p).ToString() -ne 'Defense' -or $toggleField.GetValue($p) -ne $oldDefense){throw "Defense body click $code"}
  & $pressPanel ($p.Width-30) 43
  if($navView.GetValue($p).ToString() -ne 'Home'){throw "Defense back to home $code"}
  & $pressPanel ($p.Width-40) 15
  & $pressPanel 24 83
  $touch.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,110,75,0)))
  if($navView.GetValue($p).ToString() -ne 'Menu'){throw "Right click to menu $code"}
  & $pressPanel 24 83
  & $pressPanel 16 16
  & $pressPanel ($p.Width-70) 95
  if(!$t.GetField('statsOpen',$f).GetValue($p)){throw "Stats after party selection $code"}
  & $pressPanel 85 145
  if($navView.GetValue($p).ToString() -ne 'Home' -or $t.GetField('statsOpen',$f).GetValue($p)){throw "Stale menu after party selection $code"}
  & $pressPanel ($p.Width-40) 15
  & $pressPanel 30 110
  if($navView.GetValue($p).ToString() -ne 'Party'){throw "Party entry $code"}
  $partyGba=$t.GetProperty('GbaTracker',$f).GetValue($p,$null)
  $previousSlot=$coverageSlots[1]
  $coverageSlots[1]=$null
  $barX=if($partyGba){10}else{$p.Width-60}
  $barY=if($partyGba){104}else{73}
  $barPic=[Drawing.Bitmap]::new($p.Width,$p.Height)
  try{
   foreach($sample in @(@(19,'FF6161'),@(20,'FFE464'),@(49,'FFE464'),@(50,'7CF65A'))){
    $coverageSlots[0][4]=100
    $coverageSlots[0][10]=$sample[0]
    $p.DrawToBitmap($barPic,$p.ClientRectangle)
    $expectedInk=$t.GetMethod('PanelColor',$f).Invoke($p,@($sample[1]))
    if($barPic.GetPixel($barX,$barY).ToArgb() -ne $expectedInk.ToArgb()){throw "Party HP $code $sample"}
   }
   $coverageSlots[0][4]=0
   $p.DrawToBitmap($barPic,$p.ClientRectangle)
  }finally{
   $barPic.Dispose()
   $coverageSlots[0][4]=$coverageSlots[0][10]=20
  }
  $savedWidth=$p.Width
  foreach($partyWidth in 300,328,355){
   $p.Width=$partyWidth
   $gaps=@(@(10,43),@(4,74),@(($partyWidth-5),74))
   if($partyGba){
    $gapCard=$t.GetMethod('PartyCard',$f).Invoke($p,@(1))
    $gaps+=@(@(($gapCard.Left-1),74),@(($gapCard.Left+5),74),@(15,$gapCard.Bottom))
   }else{
    $gaps+=@(@(10,60),@(15,88),@(15,100),@(15,229))
   }
   foreach($gap in $gaps){
    if($t.GetMethod('Hit',$f).Invoke($p,$gap) -ne -1){throw "Party gap $code $partyWidth $gap"}
    & $pressPanel $gap[0] $gap[1]
    if($navView.GetValue($p).ToString() -ne 'Party'){throw "Party blank click $code $partyWidth $gap"}
   }
  }
  $p.Width=$savedWidth
  $coverageSlots[1]=$previousSlot
  if($code -match '^(AX|BP)'){
   $coverageSlots[1]=$coverageSlots[0].Clone()
   $coverageSlots[1][0]=25
   foreach($cardWidth in 300,355,328){
    $p.Width=$cardWidth
    $secondCard=$t.GetMethod('PartyCard',$f).Invoke($p,@(1))
    $x2=$secondCard.Left
    $y2=$secondCard.Top
    foreach($area in @(@(9,22,221),@(42,22,227),@(20,75,233),@(8,8,31))){
     $hitId=$t.GetMethod('Hit',$f).Invoke($p,@(($x2+$area[0]),($y2+$area[1])))
     if($hitId -ne $area[2]){throw "Party card $code $cardWidth $hitId"}
    }
    & $pressPanel ($x2+42) ($y2+22)
    if($navView.GetValue($p).ToString() -ne 'Defense' -or $t.GetField('pick',$f).GetValue($p) -ne 1){throw "Party defense $code"}
    & $pressPanel ($p.Width-30) 45
    if($navView.GetValue($p).ToString() -ne 'Party' -or $t.GetField('pick',$f).GetValue($p) -ne 0){throw "Return to party $code"}
   }
   foreach($cardY in 23,75){
    & $pressPanel ($x2+9) ($y2+$cardY)
    $cardDex=$t.GetField('dexPanel',$f).GetValue($p)
    if(!$cardDex){throw "Party dex link $code $cardY"}
    $cardDex.Dispose()
   }
   $p.Width=$savedWidth
   $coverageSlots[1]=$previousSlot
   & $pressPanel ($p.Width-30) 43
   if($navView.GetValue($p).ToString() -ne 'Menu'){throw "Party return to menu $code"}
  }
  else{
   $oldFirst=$coverageSlots[0]
   $coverageSlots[0]=$oldFirst.Clone()
   $coverageSlots[0][10]=0
   $coverageSlots[0][12]=1
   $coverageSlots[0][13]=0
   foreach($rowWidth in 300,328,355){
    $p.Width=$rowWidth
    if($t.GetMethod('Hit',$f).Invoke($p,@(15,74)) -ne 220 -or $t.GetMethod('Hit',$f).Invoke($p,@(60,74)) -ne 30){throw "Party list hit $code"}
    $rowText=$t.GetMethod('PartyCaption',$f).Invoke($p,@(30))
    if(!$rowText.Contains('HP 0/') -or !$rowText.Contains('PP 0')){throw "Party values $code $rowText"}
    $rowPic=New-Object Drawing.Bitmap $rowWidth,$p.Height
    try{$p.DrawToBitmap($rowPic,$p.ClientRectangle)}finally{$rowPic.Dispose()}
   }
   & $pressPanel 15 74
   $rowDex=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$rowDex){throw "Party list dex $code"}
   $rowDex.Dispose()
   $coverageSlots[0]=$oldFirst
   $p.Width=$savedWidth
   & $pressPanel ($p.Width-30) 43
   if($navView.GetValue($p).ToString() -ne 'Menu'){throw "Party list back $code"}
  }
  & $pressPanel 215 88
  if($t.GetField('page',$f).GetValue($p).ToString() -ne 'Coverage'){throw "Coverage entry $code"}
  if(!$t.GetField('coverageList',$f).GetValue($p)){& $pressPanel 12 42}
  $groups=$t.GetField('coverageGroups',$f).GetValue($p)
  if($gen -eq 7){
   $ctrCoverage=$t.GetField('coverageData',$f).GetValue($p)
   if(!$ctrCoverage.ContainsKey(24775) -or $ctrCoverage.ContainsKey(24776)){throw "Duplicate Minior core $code"}
   if($ctrCoverage[609][0] -ne 609 -or $ctrCoverage[33377][0] -ne 19 -or $ctrCoverage[33377][2] -ne 16){throw "Rattata coverage key $code"}
   $evoRule=$t.GetMethod('EvolutionRule',$f)
   foreach($regionalChild in 26,103,105){
    $branchLabel=$evoRule.Invoke($p,@($regionalChild,'regional',$null))
    if($branchLabel -notmatch 'Alolan Form' -or ($branchLabel.Contains('Ultra Space') -ne ($code -match '^A2'))){throw "Alola location $code $regionalChild $branchLabel"}
    if($code -match '^A2' -and $regionalChild -eq 105 -and !$branchLabel.EndsWith('Lv.28')){throw "Ultra Space Marowak $code"}
   }
   foreach($child in 20,28,38,53){
    $originalMon=New-Object long[] 34
    $originalMon[0]=$child-1
    $regular=$evoRule.Invoke($p,@($child,'regional',$originalMon.PSObject.BaseObject))
    if(!$regular -or $regular -eq 'regional'){throw "Ordinary rule $code $child"}
    $originalMon[33]=1
    if($evoRule.Invoke($p,@($child,'regional',$originalMon.PSObject.BaseObject)) -ne 'regional'){throw "Regional rule $code $child"}
   }
   if($ctrForms[1217][2] -ne 14 -or $ctrForms[1217][3] -ne 17){throw "Ninetales typing $code"}
  }
  if($gen -ge 5 -and !$groups[3].Contains((479*32+4))){throw "Fan Rotom coverage $code"}
  if(!$groups[0].Contains(292) -or !$groups[0].Contains(74) -or !$groups[5].Contains(130)){throw "Electric coverage $code"}
  if($gen -ge 5){
   & $pressPanel 180 121
   $p.CreateControl()
   $rotomRow=$groups[3].IndexOf(15332)
   $pageSize=$t.GetProperty('RowCount',$f).GetValue($p)
   $rotomStart=$rotomRow-($rotomRow%$pageSize)
   for($j=0;$j -lt $rotomStart;$j+=$pageSize){& $pressPanel 290 220}
   $cell=$rotomRow-$rotomStart
   if($gen -eq 5){& $pressPanel 20 (155+20*$cell)}
   else{& $pressPanel (20+54*($cell%6)) (155+31*[math]::Floor($cell/6))}
   $rotomDex=$t.GetField('dexPanel',$f).GetValue($p)
   $rotomDex.Controls.Find('FormDefense15332',$true)[0].PerformClick()
   $fanGround=$rotomDex.Controls.Find('DefenseType4',$true)[0]
   if(!$fanGround -or $fanGround.Tag -ne 0){throw "Fan Rotom Ground immunity $code"}
   $t.GetField('dexBack',$f).GetValue($p).Invoke()
   $rotomEntry=$rotomDex.Controls.Find('FormIcon15332',$true)[0]
   if(!$rotomEntry -or $rotomEntry.Top -lt 0 -or $rotomEntry.Bottom -gt $rotomEntry.Parent.ClientSize.Height){throw "Coverage form focus $code $rotomRow $($rotomEntry.Bounds) $($p.IsHandleCreated)"}
   $t.GetField('dexBack',$f).GetValue($p).Invoke()
   if($t.GetField('coverageStart',$f).GetValue($p) -ne $rotomStart){throw "Coverage form return $code"}
   & $pressPanel 20 121
  }
  if($gen -in 4,5){
   $cycle=$t.GetMethod('CycleBattler',$f)
   $sel=$t.GetField('pick',$f)
   $mode=$t.GetField('doublesMode',$f)
   $savedSlots=$coverageSlots.Clone()
   $savedPick=$sel.GetValue($p)
   $savedMode=$mode.GetValue($p)
   $coverageSlots[6]=$null
   $coverageSlots[1]=$coverageSlots[2]=$coverageSlots[0]
   $mode.SetValue($p,$true)
   $sel.SetValue($p,1)
   $cycle.Invoke($p,@(1))
   if($sel.GetValue($p) -ne 0){throw "Double wrap $code"}
   $cycle.Invoke($p,@(-1))
   if($sel.GetValue($p) -ne 1){throw "Double reverse $code"}
   $mode.SetValue($p,$false)
   $cycle.Invoke($p,@(1))
   if($sel.GetValue($p) -ne 2){throw "Party cycle $code"}
   $coverageSlots[6]=$coverageSlots[7]=$coverageSlots[0]
   $coverageSlots[8]=$null
   $sel.SetValue($p,7)
   $cycle.Invoke($p,@(1))
   if($sel.GetValue($p) -ne 6){throw "Foe cycle $code"}
   # The view shortcut and CHANGE_VIEW visit both sides, unlike the wheel.
   $savedViewState=@{}
   foreach($field in 'page','lead','partner','thirdPartner','ndsPad','previousPad'){
    $savedViewState[$field]=$t.GetField($field,$f).GetValue($p)
   }
   $navView.SetValue($p,[Enum]::Parse($navView.FieldType,'Home'))
   $t.GetField('lead',$f).SetValue($p,0)
   $t.GetField('partner',$f).SetValue($p,-1)
   $t.GetField('thirdPartner',$f).SetValue($p,-1)
   $t.GetField('ndsPad',$f).SetValue($p,$true)
   $viewButton=$t.GetMethod('PadMask',$f).Invoke($p,@(0))
   $viewKey=$t.GetField('shortcuts',$f).GetValue($p)[10]
   $viewPad=$t.GetMethod('HandlePad',$f)
   $viewKeyboard=$t.GetMethod('ProcessCmdKey',$f)
   foreach($keyboard in $true,$false){
    $sel.SetValue($p,0)
    $coverageSlots[6]=$coverageSlots[0]
    $coverageSlots[7]=$null
    foreach($target in 6,0,7,0){
     if($target -eq 7){$coverageSlots[6]=$null;$coverageSlots[7]=$coverageSlots[0]}
     if($keyboard){
      $keyArgs=@((New-Object Windows.Forms.Message).PSObject.BaseObject,$viewKey)
      if(!$viewKeyboard.Invoke($p,$keyArgs)){throw "Unbound view key $code"}
     }else{
      $viewPad.Invoke($p,@(0))
      $viewPad.Invoke($p,@($viewButton))
     }
     if($sel.GetValue($p) -ne $target){throw "Switch sides $code keyboard=$keyboard target=$target"}
    }
   }
   foreach($field in $savedViewState.Keys){$t.GetField($field,$f).SetValue($p,$savedViewState[$field])}
   $savedSlots.CopyTo($coverageSlots,0)
   $sel.SetValue($p,$savedPick)
   $mode.SetValue($p,$savedMode)
  }
  $sync=$t.GetMethod('SyncCoverage',$f)
  $savedMoves=@($coverageSlots[0][12],$coverageSlots[0][14],$coverageSlots[0][16],$coverageSlots[0][18])
  $typesSelected=$t.GetField('customTypes',$f).GetValue($p)
  if($code -match '^(AX|BP)'){
   $gbaList=$t.GetField('coverageList',$f)
   $gbaGroup=$t.GetField('coverageGroup',$f)
   & $pressPanel ($p.Width-20) 42
   if($navView.GetValue($p).ToString() -ne 'Coverage' -or $gbaList.GetValue($p)){throw "Coverage nested back $code"}
   $coverageSlots[0][12]=52
   $sync.Invoke($p,@($false))
   & $pressPanel 12 42
   $activeGroup=$gbaGroup.GetValue($p)
   if($groups[0].Count -or !$gbaList.GetValue($p) -or !$groups[$activeGroup].Count){throw "Coverage first nonempty group $code"}
   & $pressPanel 20 121
   $sync.Invoke($p,@($false))
   if($gbaGroup.GetValue($p) -ne 0){throw "Coverage explicit empty selection $code"}
   & $pressPanel 20 67
   & $pressPanel ($p.Width-20) 42
   if(!$typesSelected.Contains(0) -or !$typesSelected.Contains(9) -or $gbaList.GetValue($p)){throw "Coverage preserve manual types $code"}
   & $pressPanel ($p.Width-20) 42
   if($navView.GetValue($p).ToString() -ne 'Menu'){throw "Coverage menu back $code"}
   $coverageSlots[0][12]=$savedMoves[0]
   & $pressPanel 215 88
   & $pressPanel 12 42
  }
  foreach($id in 12,32,49,68,69,82,90,101,117,149,162,165,243,283,329,248,251,353){
   foreach($slot in 12,14,16,18){$coverageSlots[0][$slot]=$id}
   $sync.Invoke($p,@($false))
   $expected=[int]($gen -ge 5 -and $id -in 248,251,353)
   if($typesSelected.Count -ne $expected){throw "Coverage multiplier $code move $id"}
  }
  for($i=0;$i -lt 4;$i++){$coverageSlots[0][12+2*$i]=$savedMoves[$i]}
  $sync.Invoke($p,@($false))
  if($gen -ge 6){
   & $pressPanel ($p.Width/2-30) 220
   if($typesSelected.Count -or !$t.GetField('manualCoverage',$f).GetValue($p)){throw "Coverage clear $code"}
   & $pressPanel 100 42
   if(!$typesSelected.Count){throw "Coverage restore $code"}
  }
  if($gen -ge 6){
   foreach($pair in @(@(58,2,3),@(573,4,5),@(58,2,3))){
    $coverageSlots[0][12]=$pair[0]
    $sync.Invoke($p,@($false))
    if(!$groups[$pair[1]].Contains(129) -or !$groups[$pair[2]].Contains(130)){throw "Ice coverage refresh $code $pair"}
   }
   $coverageSlots[0][12]=560
   $sync.Invoke($p,@($false))
   if(!$groups[3].Contains(74) -or !$groups[0].Contains(92)){throw "Flying Press coverage $code"}
   if($gen -eq 7){
    foreach($moveId in 713,714,722,723,724,725){
     $coverageSlots[0][12]=$moveId
     $sync.Invoke($p,@($false))
     if($groups[0].Contains(292)){throw "Ability bypass $code $moveId"}
    }
   }
  }
  if($gen -ge 4){
   $plainMon=$coverageSlots[0]
   $coverageSlots[0]=[long[]]($plainMon+@(298))
   $coverageSlots[0][12]=449
   $sync.Invoke($p,@($false))
   if(!$groups[2].Contains(74)){throw "Flame Plate coverage $code"}
   $coverageSlots[0][20]=299
   $sync.Invoke($p,@($false))
   if(!$groups[5].Contains(74)){throw "Splash Plate coverage $code"}
   $coverageSlots[0]=$plainMon
  }
  $coverageSlots[0][12]=1
  $sync.Invoke($p,@($false))
  if(!$groups[0].Contains(92) -or !$groups[2].Contains(74)){throw "Coverage move refresh $code"}
  if($code -match '^(AD|AP|CP|IP|IR|EK|EC|BN|A2)'){
   $coverageSlots[0][11]=113
   $sync.Invoke($p,@($false))
   if(!$groups[3].Contains(92) -or !$groups[0].Contains(292)){throw "Coverage Scrappy $code"}
   $coverageSlots[0][11]=104
   $coverageSlots[0][12]=85
   $sync.Invoke($p,@($false))
   if(!$groups[3].Contains(292)){throw "Coverage Mold Breaker $code"}
  }
  $coverageSlots[0][11]=0
  $coverageSlots[0][12]=85
  $sync.Invoke($p,@($false))
  & $pressPanel 20 67
  $sync.Invoke($p,@($false))
  if($groups[0].Contains(74) -or !$groups[0].Contains(292)){throw "Dual coverage $code"}
  & $pressPanel ($p.Width-100) 42
  if(($groups|ForEach-Object {$_}) -contains 1 -or !(($groups|ForEach-Object {$_}) -contains 3)){throw "Final only $code"}
  & $pressPanel 180 121
  if($groups[3].Count -lt 13){throw "Coverage neutral list $code"}
  & $pressPanel 290 220
  $sync.Invoke($p,@($false))
  $ndsRows=$code -match '^(AD|AP|CP|IP|IR)'
  $offset=if($ndsRows){3}else{12}
  if($t.GetField('coverageStart',$f).GetValue($p) -ne $offset){throw "Coverage next $code"}
  $p.CreateControl()
  $t.GetMethod('OpenDex',$f).Invoke($p,@('P',1))
  $navDex=$t.GetField('dexPanel',$f).GetValue($p)
  $portraitBox=$navDex.Controls.Find('DexPortrait',$true)[0]
  foreach($part in 'DexType0','DexType1','DexCatchStats'){
   $caption=$navDex.Controls.Find($part,$true)[0]
   if(!$caption -or $caption.Bounds.IntersectsWith($portraitBox.Bounds) -or
      $caption.Right -gt $caption.Parent.ClientSize.Width -or $caption.PreferredWidth -gt $caption.Width){
    throw "Dex portrait layout $part $code"
   }
  }
  $goBack=$t.GetField('dexBack',$f).GetValue($p)
  $navDex.Controls.Find('DexDefenses',$true)[0].PerformClick()
  foreach($entry in @{9=2;10=0.5;11=0.25}.GetEnumerator()){
   $badge=$navDex.Controls.Find("DefenseType$($entry.Key)",$true)[0]
   if(!$badge -or $badge.Tag -ne $entry.Value -or $badge.Right -gt $badge.Parent.ClientSize.Width){throw "Dex defenses $code $($entry.Key)"}
  }
  if($navDex.Controls.Find('DefenseType4',$true).Count){throw "Neutral Ground $code"}
  if($env:PRP_PREVIEW_DIR -and $code -in 'BPEJ','IRBJ'){
   $previewDefense=New-Object Drawing.Bitmap $navDex.Width,$navDex.Height
   try{$navDex.DrawToBitmap($previewDefense,$navDex.ClientRectangle);$previewDefense.Save("$env:PRP_PREVIEW_DIR/defenses-$code.png")}finally{$previewDefense.Dispose()}
  }
  $goBack.Invoke()
  if(!$navDex.Controls.Find('DexPortrait',$true).Count){throw "Defense return $code"}
  $navDex.Controls['DexTabM'].PerformClick()
  $navDex.Controls.Find('DexQuery',$true)[0].Text='0'
  $oldList=$navDex.Controls.Find('DexIndex',$true)[0]
  $oldList.SelectedIndex=17
  $oldList.TopIndex=14
  $oldItem=$oldList.SelectedItem
  $oldTop=$oldList.TopIndex
  $navDex.Controls['DexTabA'].PerformClick()
  $navDex.Controls.Find('DexQuery',$true)[0].Text='001'
  $navDex.Controls['DexTabM'].PerformClick()
  $navDex.Controls['DexTabM'].PerformClick()
  $navDex.Controls.Find('DexQuery',$true)[0].Text='002'
  $goBack.Invoke()
  if($navDex.Controls.Find('DexQuery',$true)[0].Text -ne '001'){throw "Dex ability tab $code"}
  $goBack.Invoke()
  $restoredList=$navDex.Controls.Find('DexIndex',$true)[0]
  if($navDex.Controls.Find('DexQuery',$true)[0].Text -ne '0' -or $restoredList.SelectedItem -ne $oldItem -or
     $restoredList.TopIndex -ne $oldTop){throw "Dex move tab $code"}
  $navPress=[Windows.Forms.Control].GetMethod('OnClick',$f)
  $navDex.Controls.Find('DexQuery',$true)[0].Text='2'
  $moveIds=@($restoredList.Tag)
  $restoredList.SelectedIndex=0
  [Windows.Forms.Control].GetMethod('OnKeyDown',$f).Invoke($restoredList,@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Enter)))
  foreach($navStep in @(@('DexPrevious',-1),@('DexNext',0),@('DexNext',1))){
   $expectedId=$moveIds[$navStep[1]]
   $navPress.Invoke($navDex.Controls.Find($navStep[0],$true)[0],@([EventArgs]::Empty))
   if(!$navDex.Controls.Find('DexTitle',$true)[0].Text.StartsWith(('#{0:D3}' -f $expectedId))){throw "Filtered move navigation $code $navStep"}
  }
  $goBack.Invoke()
  if($navDex.Controls.Find('DexQuery',$true)[0].Text -ne '2'){throw "Filtered move return $code"}
  $goBack.Invoke()
  if($navDex.IsDisposed -or $navDex.Controls.Find('DexIndex',$true).Count){throw "Dex original detail $code"}
  $goBack.Invoke()
  if(!$navDex.IsDisposed){throw "Dex exit $code"}
  if($t.GetProperty('HasRouteLocation',$f).GetValue($p)){
   $locationField=$t.GetField('currentRoute',$f)
   $beforeLocation=$locationField.GetValue($p)
   try{
    $locationField.SetValue($p,1)
    $t.GetMethod('OpenDex',$f).Invoke($p,@('R',0))
    $locationHost=$t.GetField('dexPanel',$f).GetValue($p)
    $locations=$locationHost.Controls.Find('DexIndex',$true)[0]
    $locations.SelectedIndex=16
    $locations.TopIndex=13
    $selectedPlace=$locations.SelectedItem
    $firstPlace=$locations.Items[$locations.TopIndex]
    [Windows.Forms.Control].GetMethod('OnKeyDown',$f).Invoke($locations,@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Enter)))
    if($locationHost.Controls.Find('DexIndex',$true).Count){throw "Route detail entry $code"}
    $locationField.SetValue($p,25)
    $t.GetField('dexBack',$f).GetValue($p).Invoke()
    $locations=$locationHost.Controls.Find('DexIndex',$true)[0]
    if($locations.SelectedIndex -ne 17 -or $locations.SelectedItem -ne $selectedPlace -or
       $locations.Items[$locations.TopIndex] -ne $firstPlace){throw "Route changed under detail $code"}
    $locationField.SetValue($p,1)
    $t.GetField('refreshRouteIndex',$f).GetValue($p).Invoke()
    if($locations.SelectedIndex -ne 16 -or $locations.SelectedItem -ne $selectedPlace -or
       $locations.Items[$locations.TopIndex] -ne $firstPlace){throw "Route changed in list $code"}
   }finally{
    $locationField.SetValue($p,$beforeLocation)
    if($locationHost){$locationHost.Dispose()}
   }
  }
  $abilityNotes=$t.GetMethod('EmeraldNote',$f)
  $noteIds=@(foreach($abilityId in 1..77){if($abilityNotes.Invoke($p,@([int]$abilityId))){$abilityId}})
  if($code -eq 'BPEJ'){
   if(($noteIds -join ',') -ne '1,8,9,14,21,22,28,31,40,42,46,49,51,52,53,55,56,60,68,71,72,73'){throw "Emerald ability data $noteIds"}
   $note=$abilityNotes.Invoke($p,@(28))
   if($note -notmatch '50%' -or !$t.GetMethod('DexHint',$f).Invoke($p,@('A',28,'')).Contains($note)){throw 'Synchronize hint'}
   $t.GetMethod('OpenDex',$f).Invoke($p,@('A',28))
   $abilityHost=$t.GetField('dexPanel',$f).GetValue($p)
   if(!($abilityHost.Controls|ForEach-Object {$_.Controls}|Where-Object {$_.Text -eq $note})){throw 'Synchronize detail'}
   $abilityHost.Dispose()
  }elseif($noteIds.Count){throw "Unexpected Emerald note $code"}
  $coverageBack={
   param($y,$expectedStart)
   & $pressPanel 20 $y
   $details=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$details -or $details.IsDisposed){throw "Coverage dex entry $code"}
   $t.GetField('dexBack',$f).GetValue($p).Invoke()
   if(!$details.IsDisposed -or $t.GetField('coverageStart',$f).GetValue($p) -ne $expectedStart -or
      $t.GetField('coverageGroup',$f).GetValue($p) -ne 3 -or !$t.GetField('finalOnly',$f).GetValue($p) -or
      !$t.GetField('manualCoverage',$f).GetValue($p)){throw "Coverage dex return $code"}
  }
  & $coverageBack 155 $offset
  $screen=New-Object Drawing.Bitmap 328,234
  try{
   $p.DrawToBitmap($screen,$p.ClientRectangle)
   if($env:PRP_PREVIEW_DIR){$screen.Save((Join-Path $env:PRP_PREVIEW_DIR "coverage-$code.png"))}
   $statsMap=$t.GetField('coverageData',$f).GetValue($p)
   $lastBst=9999
   foreach($id in $groups[3]){
    if($statsMap[$id][1] -gt $lastBst){throw "Coverage sort $code"}
    $lastBst=$statsMap[$id][1]
   }
   if(!$t.GetMethod('CoverageTip',$f).Invoke($p,@(140)).Contains([string]$statsMap[$groups[3][$offset]][1])){throw "Coverage tooltip $code"}
  }finally{$screen.Dispose()}
  if($ndsRows){
   & $pressPanel 160 220
   & $pressPanel 160 220
   if($t.GetField('coverageStart',$f).GetValue($p) -ne 3){throw "Coverage lost second page $code"}
   & $pressPanel 160 220
   & $coverageBack 155 0
   & $pressPanel 160 220
   if($t.GetField('coverageStart',$f).GetValue($p) -ne 6){throw "Coverage lost selected row $code"}
   & $pressPanel 160 220
   & $pressPanel 290 220
   $settingsPath=$t.GetProperty('SettingsFile',$f).GetValue($p)
   if(!([IO.File]::ReadAllLines($settingsPath) -contains 'finalOnly=1')){throw "Coverage option save $code"}
   $coverageX=$p.Width-10
   $listStart=$t.GetField('coverageStart',$f)
   $moveDrag=$t.GetMethod('OnMouseMove',$f)
   $releaseDrag=$t.GetMethod('OnMouseUp',$f)
   & $pressPanel $coverageX 205
   $lastRow=$groups[3].Count-10
   if($listStart.GetValue($p) -ne $lastRow){throw "Coverage seek $code $lastRow"}
   $dragArgs=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$coverageX,59,0)
   $moveDrag.Invoke($p,@($dragArgs))
   $releaseDrag.Invoke($p,@($dragArgs))
   if($listStart.GetValue($p) -ne 0 -or $t.GetField('coverageDrag',$f).GetValue($p) -ne -1){throw "Coverage drag $code"}
   foreach($amount in @(-120,120,120)){
    $t.GetMethod('OnMouseWheel',$f).Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,100,110,$amount)))
    if($listStart.GetValue($p) -ne [int]($amount -lt 0)){throw "Coverage wheel $code"}
   }
   & $pressPanel 290 220
   if($t.GetField('coverageStart',$f).GetValue($p) -ne 10 -or $t.GetMethod('CoverageHit',$f).Invoke($p,@(15,60)) -ne 140){throw "Expanded list $code"}
   if($env:PRP_PREVIEW_DIR){
    $full=New-Object Drawing.Bitmap 328,234
    try{$p.DrawToBitmap($full,$p.ClientRectangle);$full.Save((Join-Path $env:PRP_PREVIEW_DIR "expanded-$code.png"))}finally{$full.Dispose()}
   }
   & $pressPanel 15 42
  }
  & $pressPanel 90 42
  if(!$groups[0].Contains(74) -and !$groups[0].Contains(76)){throw "Coverage reset $code"}
  & $pressPanel ($p.Width-20) 42
  & $pressPanel ($p.Width-40) 15
  if($code -match '^(AX|BP)'){
   $bagSample=[string[]]@('','','1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10','-','-','-','-','-','-','0 -1 4 34 1 0 13 2 20 14 1 0 19 1 -8','bag 79 1 39 2 73 1 79 2 41 0 40 1000 93 1')
   $p.UpdateTeam($bagSample,$null)
   $view=$t.GetField('page',$f)
   $view.SetValue($p,[Enum]::Parse($view.FieldType,'Home'))
   $t.GetField('pick',$f).SetValue($p,0)
   $t.GetField('showBag',$f).SetValue($p,$true)
   & $pressPanel 18 118
   $rowList=$t.GetField('bagRows',$f).GetValue($p)
   $bagValues=$t.GetField('bag',$f).GetValue($p)
   foreach($testTab in @(@(25,'19,13,14,34,39,73,79'),@(98,'19,13'),@(160,'34'),@(216,'19,14'),@(290,'39,73,79'))){
    & $pressPanel $testTab[0] 48
    $itemOrder=($rowList | ForEach-Object {$bagValues[$_]}) -join ','
    if($itemOrder -ne $testTab[1]){throw "Iron bag tab $code $itemOrder expected $($testTab[1])"}
   }
   $probeBag=New-Object long[] 40
   $probeBag[4]=60
   $probeBag[10]=46
   $helpBag=$t.GetMethod('HelpfulBagItem',$f)
   & $pressPanel 98 48
   if(!$helpBag.Invoke($p,@(6,$probeBag.PSObject.BaseObject)) -or $helpBag.Invoke($p,@(12,$probeBag.PSObject.BaseObject))){throw "Bag healing amount $code"}
   $probeBag[10]=47
   if($helpBag.Invoke($p,@(6,$probeBag.PSObject.BaseObject))){throw "Bag overheal $code"}
   $bagBitmap=New-Object Drawing.Bitmap 328,234
   try{$p.DrawToBitmap($bagBitmap,(New-Object Drawing.Rectangle 0,0,328,234))}finally{$bagBitmap.Dispose()}
   if(!$t.GetField('sprites',$f).GetValue($p).ContainsKey([int]300013)){throw "Bag potion icon $code"}
   & $pressPanel 216 48
   $probeBag[39]=128
   if(!$helpBag.Invoke($p,@(9,$probeBag.PSObject.BaseObject))){throw "Bag toxic $code"}
   $probeBag[39]=16
   if($helpBag.Invoke($p,@(9,$probeBag.PSObject.BaseObject)) -or !$helpBag.Invoke($p,@(12,$probeBag.PSObject.BaseObject))){throw "Bag burn $code"}
   & $pressPanel 160 48
   $probeBag[12]=166
   $probeBag[13]=1
   if($helpBag.Invoke($p,@(3,$probeBag.PSObject.BaseObject))){throw "Bag Sketch $code"}
   $probeBag[12]=33
   if(!$helpBag.Invoke($p,@(3,$probeBag.PSObject.BaseObject))){throw "Bag low PP $code"}
   & $pressPanel 290 48
   $bagSample[9]='0 -1 0'
   $bagSample[10]='bag 75 1'
   $p.UpdateTeam($bagSample,$null)
   if($rowList.Count -ne 1 -or !$t.GetField('bagOpen',$f).GetValue($p)){throw "Only battle items $code"}
   $p.UpdateTeam([string[]]$bagSample[0..9],$null)
   if($t.GetField('bagOpen',$f).GetValue($p)){throw "Stale battle items $code"}
  }
  if($code -eq 'CPUJ'){
   $sample=New-Object long[] 32
   $sample[0]=133;$sample[2]=20;$sample[4]=50;$sample[10]=50;$sample[30]=230
   $coverageSlots[0]=$sample
   $bagField=$t.GetField('bag',$f)
   $bagField.SetValue($p,[long[]]@(0,0,7,17,2,20,18,1,0,38,3,0,158,1,-2,23,1,-8,41,2,0,154,5,0))
   $bagRows=$t.GetField('bagRows',$f).GetValue($p)
   $bagPage=$t.GetField('bagPage',$f)
   $bagOpen=$t.GetField('bagOpen',$f)
   & $pressPanel 18 118
   if(!$bagOpen.GetValue($p) -or $bagRows.Count -ne 7){throw 'Open bag'}
   $preview=New-Object Drawing.Bitmap 328,234
   try{
    $p.DrawToBitmap($preview,$p.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$preview.Save((Join-Path $env:PRP_PREVIEW_DIR 'bag-home.png'))}
   }finally{$preview.Dispose()}
   & $pressPanel 140 207
   & $pressPanel 145 100
   if($bagPage.GetValue($p) -ne 1){throw 'Bag paging'}
   & $pressPanel 20 207
   if($bagPage.GetValue($p) -ne 0){throw 'Bag previous'}
   foreach($choice in @(@(90,3),@(180,2),@(260,3))){
    & $pressPanel $choice[0] 48
    if($bagRows.Count -ne $choice[1]){throw 'Bag filter'}
   }
   & $pressPanel 295 207
   if($bagOpen.GetValue($p)){throw 'Bag back'}
   $bagField.SetValue($p,$null)
   $progress=$t.GetMethod('FriendshipProgress',$f)
   if($progress.Invoke($p,@(427,110)) -ne 50 -or $progress.Invoke($p,@(113,180)) -ne 50 -or $progress.Invoke($p,@(433,145)) -ne 50 -or $progress.Invoke($p,@(133,230)) -ne 100){throw 'Friendship thresholds'}
   if($t.GetMethod('LevelTooltip',$f).Invoke($p,@()) -notmatch '230 / 220'){throw 'Home friendship tooltip'}
   $view=$t.GetField('page',$f)
   $view.SetValue($p,[Enum]::Parse($view.FieldType,'Profile'))
   $preview=New-Object Drawing.Bitmap 328,234
   try{
    $p.DrawToBitmap($preview,$p.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$preview.Save((Join-Path $env:PRP_PREVIEW_DIR "friendship.png"))}
    if($preview.GetPixel(310,214).G -lt 130){throw 'Friendship bar'}
    $profileItem=$t.GetField('showItem',$f)
    $profileEV=$t.GetField('showEV',$f)
    $oldItem=$profileItem.GetValue($p)
    $oldEV=$profileEV.GetValue($p)
    try{
     foreach($layout in @(@($false,$true,194),@($true,$false,194),@($false,$false,174))){
      $profileItem.SetValue($p,$layout[0])
      $profileEV.SetValue($p,$layout[1])
      $p.DrawToBitmap($preview,$p.ClientRectangle)
      if($preview.GetPixel(310,$layout[2]).G -lt 130 -or $preview.GetPixel(310,214).G -ge 130){throw "Profile row spacing $code $layout"}
     }
     if($env:PRP_PREVIEW_DIR){$preview.Save((Join-Path $env:PRP_PREVIEW_DIR 'friendship-compact.png'))}
    }finally{
     $profileItem.SetValue($p,$oldItem)
     $profileEV.SetValue($p,$oldEV)
    }
   }finally{$preview.Dispose()}
   $view.SetValue($p,[Enum]::Parse($view.FieldType,'Home'))
   $preview=New-Object Drawing.Bitmap 328,234
   try{
    $p.DrawToBitmap($preview,$p.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$preview.Save((Join-Path $env:PRP_PREVIEW_DIR 'friendship-home.png'))}
    if($preview.GetPixel(185,57).G -lt 130){throw 'Home friendship bar'}
   }finally{$preview.Dispose()}
   $view.SetValue($p,[Enum]::Parse($view.FieldType,'Profile'))
   foreach($where in @(@(264,92),@(76,55))){
    & $pressPanel $where[0] $where[1]
    $evoHost=$t.GetField('dexPanel',$f).GetValue($p)
    if(!$evoHost){throw 'Evolution shortcut'}
    $evoBody=$evoHost.Controls|Where-Object {$_ -is [Windows.Forms.Panel]}|Select-Object -First 1
    if($evoBody.AutoScrollPosition.Y -ge 0 -or !($evoBody.Controls|Where-Object {$_.Text -match '220'})){throw 'Eevee evolution navigation'}
    $evoHost.Dispose()
    $view.SetValue($p,[Enum]::Parse($view.FieldType,'Home'))
   }
  }
  $coverageSlots[0]=$null
  $header=$t.GetMethod('LearnHeader',$f)
  $header.Invoke($p,@(1,1))
  if($t.GetField('upcoming',$f).GetValue($p) -le 1){throw "No next move $code"}
  $upcomingMoves=$t.GetField('upcomingMoves',$f).GetValue($p)
  if(!$upcomingMoves.Count -or !$t.GetField('levelHint',$f).GetValue($p).Contains("Lv.")){throw "Next move preview $code"}
  if($gen -in 4,5){
   $gridSize=$t.GetMethod('LevelGridSize',$f).Invoke($p,@())
   $levelCount=$t.GetField('moveLevels',$f).GetValue($p).Count
   if($gridSize.Height -ne 48+21*([Math]::Ceiling($levelCount/8)+$upcomingMoves.Count) -or $gridSize.Width -gt 300){throw "Level grid dimensions $code"}
   $gridImage=[Drawing.Bitmap]::new($gridSize.Width,$gridSize.Height)
   $gridGraphics=[Drawing.Graphics]::FromImage($gridImage)
   try{
    $t.GetMethod('DrawLevelGrid',$f).Invoke($p,(,$gridGraphics))
    if($gridImage.GetPixel(6,24).ToArgb() -eq $gridImage.GetPixel(4,22).ToArgb()){throw "Level grid border $code"}
    if($env:PRP_GRID){$gridImage.Save("$env:PRP_GRID/levels-$code.png")}
   }finally{$gridGraphics.Dispose();$gridImage.Dispose()}
   $gridPage=$t.GetField('page',$f)
   $gridPrev=$gridPage.GetValue($p)
   $gridPage.SetValue($p,[Enum]::Parse($gridPage.FieldType,'Home'))
   $gridPick=$t.GetField('pick',$f)
   $gridSlot=$gridPick.GetValue($p)
   $gridPick.SetValue($p,0)
   $coverageSlots[0]=[long[]](1,1,5,0,20,10,10,10,10,10,20,0,85,10,0,0,0,0,0,0)
   $gridMove=$t.GetMethod('OnMouseMove',$f)
   $levelBody=$t.GetMethod('BadgeBody',$f).Invoke($p,(,$null))
   $levelY=$levelBody.Top+[int](107*$levelBody.Height/181)
   $gridMove.Invoke($p,(,[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,90,$levelY,0)))
   $gridTip=$t.GetField('levelGrid',$f).GetValue($p)
   if(!$gridTip -or !$gridTip.GetToolTip($p)){throw "Level hover $code"}
   $gridMove.Invoke($p,(,[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,15,$levelY,0)))
   if(!$gridTip.GetToolTip($p).EndsWith($t.GetField('pages',$f).GetValue($p)[6])){throw "History hover action $code"}
   $refreshLevels=$t.GetMethod('RefreshLevelHover',$f)
   $normalTip=$t.GetField('tip',$f).GetValue($p)
   $coverageSlots[0][2]=100
   $refreshLevels.Invoke($p,@())
   if($gridTip.GetToolTip($p).Contains("Lv.")){throw "Stale level hover $code"}
   $gridMon=$coverageSlots[0]
   $coverageSlots[0]=$null
   $refreshLevels.Invoke($p,@())
   if($gridTip.GetToolTip($p) -or $normalTip.GetToolTip($p)){throw "Empty slot level hover $code"}
   $coverageSlots[0]=$gridMon
   $refreshLevels.Invoke($p,@())
   if(!$gridTip.GetToolTip($p)){throw "Restored level hover $code"}
   $gridMove.Invoke($p,(,[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,10,10,0)))
   if($gridTip.GetToolTip($p)){throw "Level grid did not close $code"}
   $coverageSlots[0]=$null
   $gridPick.SetValue($p,$gridSlot)
   $gridPage.SetValue($p,$gridPrev)
  }
  $testLevels=$t.GetField('formLevels',$f).GetValue($p)
  $testLevels.Add(999999,'0:5,1:1,16:4,12:2,12:3,12:2')
  try{
   $header.Invoke($p,@(999999,10))
   if(($upcomingMoves -join ',') -ne '2,3'){throw "Same level move preview $code"}
   $header.Invoke($p,@(999999,12))
   if(($upcomingMoves -join ',') -ne '4'){throw "Next level rollover $code"}
  }finally{$null=$testLevels.Remove(999999)}
  $header.Invoke($p,@(1,100))
  if($upcomingMoves.Count){throw "Stale next move $code"}
  if($t.GetField('upcoming',$f).GetValue($p) -ne 0){throw "Max level moves $code"}
  $exp=$t.GetMethod('Experience',$f)
  $caseMon=New-Object long[] 32
  $caseMon[0]=1;$caseMon[2]=5;$caseMon[31]=135
  $values=@($caseMon.PSObject.BaseObject,[long]0)
  if($exp.Invoke($p,$values) -ne 0 -or $values[1] -ne 44){throw "EXP $code"}
  $caseMon[31]=157
  if($exp.Invoke($p,$values) -ne 50){throw "EXP half $code"}
  foreach($invalidExp in 134,179,4294967295){
   $caseMon[31]=$invalidExp
   if($exp.Invoke($p,$values) -ne -1){throw "Stale EXP $code $invalidExp"}
  }
  $caseMon[2]=100;$caseMon[31]=1059860
  if($exp.Invoke($p,$values) -ne 100 -or $values[1] -ne 0){throw "EXP max $code"}
  $power=$t.GetMethod('MovePower',$f)
  if($gen -ge 5){
   $acro=New-Object long[] 34
   $oldOptions=@{}
   foreach($option in 'pick','showItem','hideValues','variablePower'){$oldOptions[$option]=$t.GetField($option,$f).GetValue($p)}
   try{
    $t.GetField('hideValues',$f).SetValue($p,$false)
    foreach($case in @(@(0,0,$true,$true,'110'),@(0,234,$true,$true,'55'),@(0,0,$true,$false,'55'),@(6,0,$false,$true,[string][char]0x2014),@(6,0,$true,$true,'110'))){
     $t.GetField('pick',$f).SetValue($p,$case[0])
     $acro[20]=$case[1]
     $t.GetField('showItem',$f).SetValue($p,$case[2])
     $t.GetField('variablePower',$f).SetValue($p,$case[3])
     if($power.Invoke($p,@(512,$acro.PSObject.BaseObject,0,'55')) -ne $case[4]){throw "Acrobatics $code $case"}
    }
   }finally{foreach($option in $oldOptions.Keys){$t.GetField($option,$f).SetValue($p,$oldOptions[$option])}}
  }
  $infectionText=$t.GetMethod('PokerusText',$f)
  $infectionMon=[long[]]::new(22)
  foreach($pair in @(@(0,'^$'),@(50,'^(Pok\xe9rus|\u5b9d\u53ef\u75c5\u6bd2)$'),@(48,'^(Cured|\u5df2\u75ca\u6108)$'),@(256,'^$'))){
   $infectionMon[21]=$pair[0]
   if($infectionText.Invoke($p,(,$infectionMon)) -notmatch $pair[1]){throw "Pokerus $code $pair"}
  }
  $sample=New-Object long[] 31
  $sample[0]=1;$sample[4]=48;$sample[10]=1;$sample[13]=1;$sample[30]=255
  if($code -match '^(AX|BP)'){
   $modeField=$t.GetField('nearMaxFriendshipPower',$f)
   if(!$modeField.GetValue($p) -or $power.Invoke($p,@(218,$sample.PSObject.BaseObject,0,'0')) -ne '<FR'){throw "GBA friendship default $code"}
   $readyField=$t.GetField('friendshipReadiness',$f)
   try{
    $readyField.SetValue($p,$false)
    foreach($threshold in $true,$false){
     $modeField.SetValue($p,$threshold)
     foreach($entry in @(@(216,255,'>FR'),@(218,0,'<FR'))){
      $sample[30]=$entry[1]
      if($power.Invoke($p,@($entry[0],$sample.PSObject.BaseObject,0,'0')) -ne $entry[2]){throw "Hidden friendship $code $entry"}
     }
    }
   }finally{$readyField.SetValue($p,$true);$modeField.SetValue($p,$false);$sample[30]=255}
  }
  foreach($case in @(@(175,'200'),@(179,'200'),@(284,'3'),@(323,'3'),@(216,'102'),@(218,'1'),@(376,'200'))){
   $expectedPower=if($gen -in 4,5 -and $case[0] -eq 218){'<FR'}else{$case[1]}
   if($power.Invoke($p,@($case[0],$sample.PSObject.BaseObject,0,'0')) -ne $expectedPower){throw "move $case"}
  }
  if($code -match '^(AX|BP)'){
   $moveFactor=$t.GetMethod('MoveFactor',$f)
   foreach($case in @(@(69,1,0,1),@(69,1,7,0),@(101,7,13,1),@(101,7,0,0),@(162,0,5,1),@(329,14,15,1),@(90,4,2,0),@(82,15,15,1),@(248,13,16,1),@(251,16,13,1),@(353,8,5,1),@(33,0,5,0.5),@(89,4,9,2))){
    $meta=[int[]]@(1,0,$case[2],$case[2])
    if($moveFactor.Invoke($p,@($case[0],$case[1],0,$sample.PSObject.BaseObject,$meta.PSObject.BaseObject)) -ne $case[3]){throw "GBA damage matchup $code $case"}
   }
  }
  if($code -match '^(ADA|APA|CPU|IPK|IPG|IR[ABDE])'){
   $moveFactor=$t.GetMethod('MoveFactor',$f)
   foreach($statusPair in @(@(73,11),@(86,4),@(261,9))){
    foreach($order in @(@(0,$statusPair[1]),@($statusPair[1],0),@(0,0))){
     $meta=[int[]]@(1,0,$order[0],$order[1])
     $expected=[int]($order[0]+$order[1] -eq 0)
     if($moveFactor.Invoke($p,@($statusPair[0],-1,0,$sample.PSObject.BaseObject,$meta.PSObject.BaseObject)) -ne $expected){throw "Status type order $code $statusPair $order"}
    }
   }
   foreach($case in @(@(69,1,0,1),@(69,1,7,0),@(101,7,13,1),@(101,7,0,0),@(162,0,5,1),@(329,14,15,1),@(33,0,5,0.5),@(92,-1,8,0),@(139,-1,3,0),@(77,-1,11,1))){
    $meta=[int[]]@(1,0,$case[2],$case[2])
    if($moveFactor.Invoke($p,@($case[0],$case[1],0,$sample.PSObject.BaseObject,$meta.PSObject.BaseObject)) -ne $case[3]){throw "Move matchup $code $case"}
   }
  }
  $hpSample=$sample.Clone()
  foreach($ppLeft in 0..8){
   $hpSample[13]=$ppLeft
   if($power.Invoke($p,@(376,$hpSample.PSObject.BaseObject,0,'0')) -ne @(0,200,80,60,50,40,40,40,40)[$ppLeft]){throw "Trump Card $code $ppLeft"}
  }
  $hpEdges=@(@(1,200,200),@(2,150,200),@(4,150,150),@(5,100,150),@(9,100,100),@(10,80,80),@(16,80,80),@(17,40,80),@(32,40,40),@(33,20,20),@(48,20,20))
  foreach($edge in $hpEdges){
   $hpSample[10]=$edge[0]
   foreach($id in 175,179,284,323){
    $expected=if($id -ge 200){[Math]::Floor(150*$edge[0]/48+0.5)}elseif($gen -in 4,5){$edge[2]}else{$edge[1]}
    if($power.Invoke($p,@($id,$hpSample.PSObject.BaseObject,0,'0')) -ne "$expected"){throw "HP boundary $code $id $edge"}
   }
  }
  $hpSample[10]=0
  foreach($id in 175,179,284,323){
   if($power.Invoke($p,@($id,$hpSample.PSObject.BaseObject,0,'150')) -ne [string][char]0x2014){throw "Fainted user power $code $id"}
  }
  foreach($unknown in -1,256){
   $hpSample[30]=$unknown
   foreach($id in 216,218){
    if($power.Invoke($p,@($id,$hpSample.PSObject.BaseObject,0,'0')) -ne [string][char]0x2014){throw "Unknown friendship $code $id"}
   }
  }
  $hpSample[30]=$sample[30]
  $hpSample[10]=48
  $hpSample[4]=0
  foreach($id in 175,179,284,323){
   if($power.Invoke($p,@($id,$hpSample.PSObject.BaseObject,0,'0')) -ne [string][char]0x2014){throw "Missing HP $code $id"}
  }
  if($code -match '^(AX|BP)'){
   $modeField=$t.GetField('nearMaxFriendshipPower',$f)
   $modeField.SetValue($p,$true)
   foreach($case in @(@(249,'>FR','<FR'),@(250,'100','<FR'),@(255,'102','<FR'),@(6,'>FR','<FR'),@(5,'>FR','100'),@(0,'>FR','102'))){
    $hpSample[30]=$case[0]
    foreach($id in 216,218){
     if($power.Invoke($p,@($id,$hpSample.PSObject.BaseObject,0,'0')) -ne $case[($id-214)/2]){throw "Friendship threshold $code $case"}
    }
   }
   $modeField.SetValue($p,$false)
  }
  if($code -match '^(AX|BP|ADA|APA|CPU|IPK|IPG|IR.)'){
   if($gen -in 4,5){
    $verifyBag=$t.GetMethod('HelpfulBagItem',$f)
    $bagField=$t.GetField('bag',$f)
    $filterField=$t.GetField('bagFilter',$f)
    $testMedicine={
     param($patient,$itemId,$tab=2,$amount=0)
     $priorBag=$bagField.GetValue($p)
     $priorFilter=$filterField.GetValue($p)
     try{
      $filterField.SetValue($p,[int]$tab)
      $bagField.SetValue($p,[long[]]@(0,0,1,$itemId,1,$amount))
      $verifyBag.Invoke($p,@(3,$patient.PSObject.BaseObject))
     }finally{
      $bagField.SetValue($p,$priorBag)
      $filterField.SetValue($p,$priorFilter)
     }
    }
   }
   $conditionReader=$t.GetMethod('Status',$f)
   $statusMon=New-Object long[] 33
   $statusMon[10]=10
   $rawCodes=if($code.StartsWith('IR')){0,1,2,3,4,5}else{0,64,7,32,16,128}
   foreach($statusIndex in 0..5){
    $statusMon[32]=$rawCodes[$statusIndex]
    if($conditionReader.Invoke($p,(,$statusMon.PSObject.BaseObject)) -ne $statusIndex){throw "status $code $statusIndex"}
   }
   if($gen -in 4,5){
    $statusMon[4]=30
    foreach($statusIndex in 0..5){
     $statusMon[32]=$rawCodes[$statusIndex]
     foreach($cure in 18..23+27+36+42+54+149..153+156+157+219){
      $valid=$statusIndex -gt 0 -and ($cure -in 23,27,36,42,54,157 -or $cure -eq @(0,22,21,20,19,18)[$statusIndex] -or $cure -eq @(0,149,150,153,152,151)[$statusIndex])
      if((& $testMedicine $statusMon $cure) -ne $valid){throw "NDS cure $code $statusIndex $cure"}
     }
    }
    if(!(& $testMedicine $statusMon 17 1 20) -or (& $testMedicine $statusMon 25 1 200)){throw "NDS healing $code"}
    $statusMon[12]=33
    $statusMon[13]=1
    if(!(& $testMedicine $statusMon 38 3)){throw "NDS ether $code"}
   }
   $statusMon[10]=0
   if($conditionReader.Invoke($p,(,$statusMon.PSObject.BaseObject)) -ne 6){throw "faint $code"}
  }
  $sample[3]=1073741823
  $expected=if($code -match '^(EK|EC|BN|A2)'){'60'}else{'70'}
  if($power.Invoke($p,@(237,$sample.PSObject.BaseObject,0,'0')) -ne $expected){throw "hidden power $code"}
  $togglePower=$t.GetField('variablePower',$f)
  $enemyPower=$t.GetField('enemyVitalsPower',$f)
  $powerPick=$t.GetField('pick',$f)
  $oldPick=$powerPick.GetValue($p)
  $powerPick.SetValue($p,6)
  $beforePower=$t.GetMethod('ExportOptions',$f).Invoke($p,@())
  $t.GetMethod('LoadOptions',$f).Invoke($p,(,[string[]]@()))
  $effectDefault=$t.GetField('showEffect',$f)
  if($effectDefault.GetValue($p) -ne ($gen -in 4,5)){throw "Effectiveness default $code"}
  foreach($effectChoice in 0,1){
   $t.GetMethod('LoadOptions',$f).Invoke($p,(,[string[]]@("effect=$effectChoice")))
   if($effectDefault.GetValue($p) -ne [bool]$effectChoice -or $t.GetMethod('ExportOptions',$f).Invoke($p,@()) -notcontains "effect=$effectChoice"){throw "Effectiveness preference $code $effectChoice"}
  }
  if($enemyPower.GetValue($p) -ne ($code -match '^(GC|GX|EK|EC|BN|A2)')){throw "Default foe power $code"}
  $t.GetMethod('LoadOptions',$f).Invoke($p,(,$beforePower))
  if($gen -in 4,5){
   $bar=$t.GetMethod('ShowLevelBar',$f)
   $aaSlots=$t.GetField('slots',$f).GetValue($p)
   $oldMember=$aaSlots[0]
   $aaVisible=$t.GetProperty('AccEvaVisible',$f)
   $aaHit=$t.GetMethod('Hit',$f)
   try{
    $aaSlots[0]=[long[]]::new(39)
    $aaSlots[0][0]=1
    $aaSlots[0][38]=12
    if($aaVisible.GetValue($p)){throw "Enemy ACC $code"}
    $powerPick.SetValue($p,0)
    if(!$aaVisible.GetValue($p) -or $aaHit.Invoke($p,@(($p.Width-140),84)) -ne 65 -or $aaHit.Invoke($p,@(($p.Width-140),98)) -ne 66){throw "Stage hit $code"}
    $t.GetMethod('LoadOptions',$f).Invoke($p,(,[string[]]@('accEva=0')))
    if($aaVisible.GetValue($p) -or $t.GetMethod('ExportOptions',$f).Invoke($p,@()) -notcontains 'accEva=0'){throw "ACC off $code"}
   }finally{$aaSlots[0]=$oldMember;$powerPick.SetValue($p,6)}
   foreach($mode in 0,1,2){
    $settings=[string[]]@("exp=$([int]($mode -eq 2))")
    if(!$mode){$settings+='hoverExp=0'}
    $t.GetMethod('LoadOptions',$f).Invoke($p,(,[string[]]$settings))
    $exportBar=$t.GetMethod('ExportOptions',$f).Invoke($p,@())
    $t.GetMethod('LoadOptions',$f).Invoke($p,(,$exportBar))
    if($bar.Invoke($p,@(0,50)) -ne ($mode -gt 0) -or $bar.Invoke($p,@(0,0)) -ne ($mode -eq 2) -or $bar.Invoke($p,@(6,50))){throw "EXP bar $code $mode"}
   }
   $t.GetMethod('LoadOptions',$f).Invoke($p,(,$beforePower))
  }
  $enemyPower.SetValue($p,$false)
  if($gen -in 4,5){
   $remainingPP=$t.GetField('actualPP',$f)
   $previousPP=$remainingPP.GetValue($p)
   try{
    $remainingPP.SetValue($p,$false)
    foreach($remaining in 0,1,2,3,4,5,8){
     $hpSample[13]=$remaining
     $remainingPP.SetValue($p,$false)
     if($power.Invoke($p,@(376,$hpSample.PSObject.BaseObject,0,'0')) -cne '40'){throw "Base Trump Card PP $code"}
     $remainingPP.SetValue($p,$true)
     if($power.Invoke($p,@(376,$hpSample.PSObject.BaseObject,0,'0')) -ne @(0,200,80,60,50,40,40,40,40)[$remaining]){throw "Actual foe Trump Card PP $code"}
    }
   }finally{$remainingPP.SetValue($p,$previousPP)}
  }
  $hasMarkers=$code -match '^(AX|BP|ADA|APA|CPU|IPK|IPG|IR.)'
  $markers=@{175='<HP';179='<HP';284='>HP';323='>HP';216='>FR';218='<FR'}
  foreach($id in 175,179,284,323,216,218){
   $hiddenPowerText=if($hasMarkers){$markers[$id]}else{[string][char]0x2014}
   if($power.Invoke($p,@($id,$sample.PSObject.BaseObject,0,'150')) -cne $hiddenPowerText){throw "Foe power $code $id"}
  }
  $enemyPower.SetValue($p,$true)
  if($power.Invoke($p,@(175,$sample.PSObject.BaseObject,0,'0')) -ne '200'){throw "Visible foe power $code"}
  $hpSample[4]=48
  foreach($edge in $hpEdges){
   $hpSample[10]=$edge[0]
   $want=if($gen -in 4,5){$edge[2]}else{$edge[1]}
   foreach($id in 175,179){
    if($power.Invoke($p,@($id,$hpSample.PSObject.BaseObject,0,'0')) -ne "$want"){throw "Foe HP boundary $code $id $edge"}
   }
  }
  $powerPick.SetValue($p,$oldPick)
  if($gen -ge 4){
   $powerSlots=$t.GetField('slots',$f).GetValue($p)
   $originalFoe=$powerSlots[6]
   try{
    $powerPick.SetValue($p,0)
    if($gen -in 4,5){
     $powerSlots[6]=$null
     $fixedBases=@{265='60';358='60';362='65'}
     if($gen -eq 5){$fixedBases[474]='65';$fixedBases[506]='50'}
     foreach($id in $fixedBases.Keys){
      $shown=$power.Invoke($p,@($id,$sample.PSObject.BaseObject,0,$fixedBases[$id]))
      if($shown -cne $fixedBases[$id]){throw "Outside battle base $code $id $shown"}
     }
     $targetMarkers=@{67='WT';447='WT';386='STA';378='>HP';462='>HP'}
     if($gen -eq 5){$targetMarkers[484]='>WT';$targetMarkers[535]='>WT'}
     foreach($id in $targetMarkers.Keys){
      $shown=$power.Invoke($p,@($id,$sample.PSObject.BaseObject,0,'0'))
      if($shown -cne $targetMarkers[$id]){throw "Outside battle marker $code $id $shown"}
     }
    }
    $powerSlots[6]=$sample.Clone()
    foreach($pair in @(@(1,3,130),@(2,3,65),@(24,48,130),@(25,48,65),@(0,48,0),@(49,48,0),@(0,0,0))){
     $powerSlots[6][10]=$pair[0]
     $powerSlots[6][4]=$pair[1]
     $expectedBrine=if($pair[2]){[string]$pair[2]}else{[string][char]0x2014}
     if($power.Invoke($p,@(362,$sample.PSObject.BaseObject,0,'65')) -ne $expectedBrine){throw "Brine HP $code $pair"}
    }
    foreach($id in 378,462){
     foreach($pair in @(@(1,400,1,1,1),@(1,16,9,8,7),@(1,3,41,40,39),@(1,2,61,60,60),@(1,1,121,120,120),@(2,1,0,0,0),@(0,0,0,0,0))){
      $powerSlots[6][10]=$pair[0]
      $powerSlots[6][4]=$pair[1]
      $want=if(!$pair[2]){[string][char]0x2014}else{[string]$pair[[Math]::Min(4,$gen-2)]}
      if($power.Invoke($p,@($id,$sample.PSObject.BaseObject,0,'0')) -ne $want){throw "Target HP power $code $id $pair"}
     }
    }
    $powerSlots[6]=$sample.Clone()
    $powerSlots[6][1]=456
    $powerSlots[6][10]=24
    if($gen -in 4,5){
     $unstaged=$powerSlots[6]
     foreach($state in @(@(31,0,'60'),@(32,0,'60'),@(35,0,[string][char]0x2014),@(39,13,[string][char]0x2014),@(39,6,'60'),@(39,7,'200'))){
      $opponent=New-Object long[] $state[0]
      [Array]::Copy($unstaged,$opponent,31)
      for($stage=32;$stage -lt $opponent.Length;$stage++){$opponent[$stage]=$state[1]}
      $powerSlots[6]=$opponent
      $shown=$power.Invoke($p,@(386,$sample.PSObject.BaseObject,0,'0'))
      if($shown -ne $state[2]){throw "Punishment stages $code $state got $shown"}
     }
     $powerSlots[6]=$unstaged
    }
    $expectedHalf=if($gen -eq 4){'61'}else{'60'}
    foreach($id in 378,462){
     if($power.Invoke($p,@($id,$sample.PSObject.BaseObject,0,'0')) -ne $expectedHalf){throw "Replacement target $code $id"}
    }
    $powerSlots[6]=$null
    if($gen -in 4,5 -and $power.Invoke($p,@(386,$sample.PSObject.BaseObject,0,'0')) -cne 'STA'){throw "Punishment out of battle $code"}
    foreach($id in 362,378,462){
     $afterExit=if($gen -in 4,5 -and $id -in 378,462){'>HP'}else{[string][char]0x2014}
     if($power.Invoke($p,@($id,$sample.PSObject.BaseObject,0,'0')) -cne $afterExit){throw "Departed target $code $id"}
    }
   }finally{$powerSlots[6]=$originalFoe;$powerPick.SetValue($p,$oldPick)}
  }
  $togglePower.SetValue($p,$false)
  if($hasMarkers){
   $markers+=@{67='WT';217='RNG';222='RNG';237='VAR'}
   if($gen -ge 4){$markers+=@{360='<SP';363='BRY';374='ITM';376='<PP';378='>HP';386='STA';447='WT';462='>HP'}}
   if($gen -eq 5){$markers+=@{251='VAR';484='>WT';486='>SP';515='HP';535='>WT'}}
   foreach($id in $markers.Keys){
    if($power.Invoke($p,@($id,$sample.PSObject.BaseObject,0,'0')) -cne $markers[$id]){throw "Move marker $code $id"}
   }
  }elseif($power.Invoke($p,@(175,$sample.PSObject.BaseObject,0,'0')) -ne '-'  -or $power.Invoke($p,@(284,$sample.PSObject.BaseObject,0,'150')) -ne '150'){throw "Base power $code"}
  $powerSettings=$t.GetMethod('ExportOptions',$f).Invoke($p,@())
  $togglePower.SetValue($p,$true)
  $enemyPower.SetValue($p,$false)
  $t.GetMethod('LoadOptions',$f).Invoke($p,(,$powerSettings))
  if(!$enemyPower.GetValue($p)){throw "Foe power settings $code"}
  $enemyPower.SetValue($p,$false)
  if($togglePower.GetValue($p)){throw "Variable power settings $code"}
  $togglePower.SetValue($p,$true)
  $typeMethod=$t.GetMethod('MoveType',$f)
  $itemMon=New-Object long[] 31
  if($gen -ge 4){
   foreach($pair in @(@(360,8),@(386,16),@(45,-1))){
    if($typeMethod.Invoke($p,@($pair[0],$itemMon.PSObject.BaseObject)) -ne $pair[1]){throw "Variable type $code $pair"}
   }
   $plates=9,10,12,11,14,1,3,4,2,13,6,5,7,15,16,8
   for($i=0;$i -lt 16;$i++){
    $itemMon[20]=298+$i
    if($typeMethod.Invoke($p,@(449,$itemMon.PSObject.BaseObject)) -ne $plates[$i]){throw "Plate $i $code"}
   }
   $itemMon[20]=644
   if($typeMethod.Invoke($p,@(449,$itemMon.PSObject.BaseObject)) -ne $(if($gen -ge 6){17}else{0})){throw "Pixie Plate $code"}
  }
  if($gen -ge 5){
   for($i=0;$i -lt 4;$i++){
    $itemMon[20]=116+$i
    if($typeMethod.Invoke($p,@(546,$itemMon.PSObject.BaseObject)) -ne @(10,12,9,14)[$i]){throw "Drive $i $code"}
   }
  }
  if($gen -eq 7){
   for($i=1;$i -le 17;$i++){
    $itemMon[20]=903+$i
    if($typeMethod.Invoke($p,@(718,$itemMon.PSObject.BaseObject)) -ne $i){throw "Memory $i $code"}
   }
  }
  $readWeight=$t.GetMethod('Weight',$f)
  if($code -notmatch '^(AX|BP|GC|GX)'){
   $formed=New-Object long[] 34
   $formed[0]=487;$formed[33]=1
   if($readWeight.Invoke($p,(,$formed.PSObject.BaseObject)) -ne 6500){throw "Origin Giratina $code"}
   if($code -match '^(EK|EC|BN|A2)'){
    $formed[0]=710;$formed[33]=3
    if($readWeight.Invoke($p,(,$formed.PSObject.BaseObject)) -ne 150){throw "Super Pumpkaboo $code"}
    $formed[20]=539
    if($readWeight.Invoke($p,(,$formed.PSObject.BaseObject)) -ne 75){throw "Super Pumpkaboo float stone $code"}
   }
  }
  $weighed=New-Object long[] 30
  $weighed[0]=1
  foreach($pair in @(@(134,0,138),@(135,0,34),@(134,539,69),@(135,539,17),@(103,539,69),@(0,539,34))){
   $weighed[11]=$pair[0]
   $weighed[20]=$pair[1]
   $kg10=if($code -match '^(IR|EK|EC|BN|A2)'){$pair[2]}else{69}
   if($readWeight.Invoke($p,(,$weighed.PSObject.BaseObject)) -ne $kg10){throw "weight modifiers $code $pair"}
  }
  if($code -match '^(IR|EK|EC|BN|A2)'){
   $weighed[0]=92
   $weighed[11]=135
   if($readWeight.Invoke($p,(,$weighed.PSObject.BaseObject)) -ne 1){throw "minimum weight $code"}
  }
  $hintMon=New-Object long[] 32
  $hintMon[0]=1
  if($code -eq 'BPEJ'){
   $defGroups=$t.GetMethod('DefenseGroups',$f)
   $defMember=$t.GetMethod('MemberData',$f)
   $defToggle=$t.GetField('includeAbility',$f)
   $wasIncluded=$defToggle.GetValue($p)
   $dexSeen=New-Object 'System.Collections.Generic.HashSet[int]'
   $defProbe=New-Object long[] 32
   $defStats=$t.GetField('stats',$f).GetValue($p)
   try{
    for($speciesIndex=0;$speciesIndex -lt $defStats.Length;$speciesIndex++){
     $dexNo=[int]$defStats[$speciesIndex].Split(' ')[0]
     if(!$dexNo -or !$dexSeen.Add($dexNo)){continue}
     $defProbe[0]=$speciesIndex+1
     $defData=$defMember.Invoke($p,(,$defProbe.PSObject.BaseObject))
     foreach($useAbilities in $false,$true){
      $defToggle.SetValue($p,$useAbilities)
      foreach($abilityIndex in 0,1){
       $defProbe[11]=$abilityIndex
       $multipliers=$defGroups.Invoke($p,@($defProbe.PSObject.BaseObject,$defData.PSObject.BaseObject))
       $drawRows=0
       $seenTypes=0
       $typeCount=0
       foreach($group in $multipliers.Values){
        $drawRows+=[Math]::Ceiling($group.Count/5)
        foreach($typeIndex in $group){$seenTypes=$seenTypes -bor (1 -shl $typeIndex);$typeCount++}
       }
       if($seenTypes -ne 131071 -or $typeCount -ne 17 -or $drawRows -gt 8){throw "Defense layout $dexNo $drawRows $typeCount"}
       if($dexNo -eq 6 -and (!$multipliers[[double]4].Contains(5) -or !$multipliers[[double]0].Contains(4))){throw 'Charizard defense'}
       if($dexNo -eq 92 -and $multipliers[[double]$(if($useAbilities){0}else{2})].Contains(4) -ne $true){throw 'Gastly Levitate toggle'}
      }
     }
    }
    if($dexSeen.Count -ne 386){throw "Defense coverage $($dexSeen.Count)"}
   }finally{$defToggle.SetValue($p,$wasIncluded)}
  }
  $hint=$t.GetMethod('DefenseHint',$f).Invoke($p,(,$hintMon.PSObject.BaseObject))
  if($hint -notmatch '2' -or $hint -notmatch '0[.,]25'){throw "Bulbasaur defense $code $hint"}
  if($gen -in 4,5){
   $layoutDefense=$t.GetMethod('DefenseGridLayout',$f)
   $sizeDefense=$layoutDefense.Invoke($p,@($null,$hintMon.PSObject.BaseObject))
   if($sizeDefense.Width -gt 300 -or $sizeDefense.Height -lt 87){throw "Defense layout $code"}
   $defImage=[Drawing.Bitmap]::new($sizeDefense.Width,$sizeDefense.Height)
   $defGraphics=[Drawing.Graphics]::FromImage($defImage)
   try{
    $drawSize=$layoutDefense.Invoke($p,@($defGraphics,$hintMon.PSObject.BaseObject))
    if($drawSize -ne $sizeDefense){throw "Defense measure $code"}
    if($env:PRP_PREVIEW_DIR){$defImage.Save("$env:PRP_PREVIEW_DIR/defense-$code.png")}
   }finally{$defGraphics.Dispose();$defImage.Dispose()}
   $defPanel=[Activator]::CreateInstance($t,@($code))
   try{
    $t.GetField('recordRoot',$f).SetValue($defPanel,"$pwd/work/defense-$code")
    $defPanel.Size=[Drawing.Size]::new(300,234)
    $defRows=[string[]]@("10 0 0 0 0 0 0 0","","1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10","-","-","-","-","-","-","-1 -1")
    $defPanel.UpdateTeam($defRows,$null)
    $moveDefense=$t.GetMethod('OnMouseMove',$f)
    foreach($dy in 60,90){
     $moveDefense.Invoke($defPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,15,$dy,0)))
     $defTip=$t.GetField('defenseGrid',$f).GetValue($defPanel)
     if(!$defTip.OwnerDraw -or !$defTip.GetToolTip($defPanel) -or $t.GetField('tip',$f).GetValue($defPanel).GetToolTip($defPanel)){throw "Defense tooltip $code $dy"}
    }
    $beforeDefense=$defTip.GetToolTip($defPanel)
    $defRows[2]=$defRows[2] -replace '^1 ','4 '
    $defPanel.UpdateTeam($defRows,$null)
    if(!$defTip.GetToolTip($defPanel) -or $beforeDefense -eq $defTip.GetToolTip($defPanel)){throw "Defense refresh $code"}
    $moveDefense.Invoke($defPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,15,160,0)))
    if($defTip.GetToolTip($defPanel)){throw "Defense leave $code"}
    $movePopup=$t.GetField('moveGrid',$f).GetValue($defPanel)
    $moveLayout=$t.GetMethod('MoveGridLayout',$f)
    if(!$movePopup.OwnerDraw -or !$movePopup.GetToolTip($defPanel)){throw "Move popup $code"}
    $moveShape=$moveLayout.Invoke($defPanel,(,$null))
    if($moveShape.Width -gt 300 -or $moveShape.Height -lt 55){throw "Move popup size $code"}
    $moveShot=[Drawing.Bitmap]::new($moveShape.Width,$moveShape.Height)
    $mg=[Drawing.Graphics]::FromImage($moveShot)
    try{
     if($moveLayout.Invoke($defPanel,(,$mg)) -ne $moveShape){throw "Move popup measurement $code"}
     if($env:PRP_PREVIEW_DIR){$moveShot.Save("$env:PRP_PREVIEW_DIR/move-grid-$code.png")}
    }finally{$mg.Dispose();$moveShot.Dispose()}
    $defRows[2]=$defRows[2].Replace('1 10 45 10','175 10 45 10')
    $defPanel.UpdateTeam($defRows,$null)
    if($t.GetField('gridMove',$f).GetValue($defPanel) -ne 175){throw "Move popup refresh $code"}
    $moveDefense.Invoke($defPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,15,60,0)))
    if($movePopup.GetToolTip($defPanel)){throw "Move popup leave $code"}
    $menuKey=$t.GetField('shortcuts',$f).GetValue($defPanel)[7]
    $keyArgs=[object[]]@([Windows.Forms.Message]::new(),$menuKey)
    if(!$t.GetMethod('ProcessCmdKey',$f).Invoke($defPanel,$keyArgs) -or $defTip.GetToolTip($defPanel)){throw "Defense keyboard $code"}
    $t.GetMethod('BackPanel',$f).Invoke($defPanel,@())
    $defRows[9]='-1 -1 7 38 999 0 17 2 20 18 1 0 158 2 -2 23 3 -8 27 1 0 41 2 0'
    $defPanel.UpdateTeam($defRows,$null)
    $totalHeal=$t.GetMethod('NdsHealingTotal',$f)
    foreach($sampleHeal in @(@(10,75,550),@(21,114,540),@(30,145,483),@(0,0,0))){
     foreach($hpMode in $true,$false){
      $amount=$totalHeal.Invoke($defPanel,@([long]$sampleHeal[0],$hpMode))
      if($amount -ne $sampleHeal[2-[int]$hpMode]){throw "Bag healing $code $sampleHeal $hpMode $amount"}
     }
    }
    $bagMouse=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,15,118,-120)
    $moveDefense.Invoke($defPanel,@($bagMouse))
    $bagPopup=$t.GetField('bagGrid',$f).GetValue($defPanel)
    $previewRows=$t.GetField('previewBagRows',$f).GetValue($defPanel)
    if(!$bagPopup.OwnerDraw -or ($previewRows -join ',') -ne '15,12,6,18,9,3,21'){throw "Bag order $code $previewRows"}
    if($env:PRP_PREVIEW_DIR){
     $homeBag=[Drawing.Bitmap]::new($defPanel.Width,$defPanel.Height)
     try{$defPanel.DrawToBitmap($homeBag,$defPanel.ClientRectangle);$homeBag.Save("$env:PRP_PREVIEW_DIR/bag-home-$code.png")}finally{$homeBag.Dispose()}
    }
    foreach($sampleCat in @(@(45,1,'15,12,6'),@(($defPanel.Width-145),2,'15,18,9'))){
     $catEvent=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,$sampleCat[0],118,0)
     $moveDefense.Invoke($defPanel,@($catEvent))
     if(($previewRows -join ',') -ne $sampleCat[2]){throw "Bag category $code $sampleCat $previewRows"}
     $t.GetMethod('OnMouseDown',$f).Invoke($defPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$sampleCat[0],118,0)))
     if(!$t.GetField('bagOpen',$f).GetValue($defPanel) -or $t.GetField('bagFilter',$f).GetValue($defPanel) -ne $sampleCat[1]){throw "Bag filter $code $sampleCat"}
     $t.GetMethod('BackPanel',$f).Invoke($defPanel,@())
    }
    $moveDefense.Invoke($defPanel,@($bagMouse))
    $bagShape=$t.GetMethod('BagGridSize',$f)
    $placement=$t.GetMethod('BagPlacement',$f)
    foreach($layout in @(@(-1920,0,-1912,900,7,7,$true),@(0,0,1918,45,20,20,$false),@(0,-1080,870,-650,40,24,$false),@(0,0,513,640,40,24,$true))){
     $bounds=[Drawing.Rectangle]::new($layout[0],$layout[1],1920,1080)
     $cursor=[Drawing.Point]::new($layout[2],$layout[3])
     $popup=$placement.Invoke($defPanel,@($bounds,$cursor,$layout[4]))
     if(!$bounds.Contains($popup) -or $popup.Contains($cursor) -or ($popup.Bottom -lt $cursor.Y) -ne $layout[6] -or $popup.Height -ne (32+21*$layout[5])){throw "Inventory placement $code $layout $popup"}
    }
    $capacity=$t.GetField('previewCapacity',$f)
    $capacity.SetValue($defPanel,7)
    if($bagShape.Invoke($defPanel,@()).Height -ne 179){throw "Full inventory $code"}

    $shape=$bagShape.Invoke($defPanel,@())
    $bagShot=[Drawing.Bitmap]::new($shape.Width,$shape.Height)
    $bg=[Drawing.Graphics]::FromImage($bagShot)
    try{
     $t.GetMethod('DrawBagGrid',$f).Invoke($defPanel,@($bg))
     if($env:PRP_PREVIEW_DIR){$bagShot.Save("$env:PRP_PREVIEW_DIR/bag-grid-$code.png")}
    }finally{$bg.Dispose();$bagShot.Dispose()}
    $capacity.SetValue($defPanel,6)
    $bagWheel=$t.GetMethod('OnMouseWheel',$f)
    $bagWheel.Invoke($defPanel,@($bagMouse))
    if(!$bagPopup.GetToolTip($defPanel).StartsWith('2 / 2') -or $bagShape.Invoke($defPanel,@()).Height -ne 53){throw "Bag page $code"}
    $fullBag=$defRows[9]
    $defRows[9]='-1 -1 1 17 1 20'
    $defPanel.UpdateTeam($defRows,$null)
    if(!$bagPopup.GetToolTip($defPanel).StartsWith('1 / 1')){throw "Bag shrink $code"}
    $defRows[9]=$fullBag
    $defPanel.UpdateTeam($defRows,$null)
    $bagWheel.Invoke($defPanel,@($bagMouse))
    $t.GetMethod('OnMouseDown',$f).Invoke($defPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,15,118,0)))
    if($bagPopup.GetToolTip($defPanel) -or !$t.GetField('bagOpen',$f).GetValue($defPanel) -or $t.GetField('bagPage',$f).GetValue($defPanel) -ne 1){throw "Bag jump $code"}
    $rowMouse=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,40,75,120)
    $moveDefense.Invoke($defPanel,@($rowMouse))
    $bagRowTip=$t.GetField('tip',$f).GetValue($defPanel)
    $copyBag=$t.GetMethod('StatCopyText',$f)
    $itemLabel=$t.GetMethod('Item',$f)
    if($copyBag.Invoke($defPanel,@(700)) -ne $itemLabel.Invoke($defPanel,@([long]41)) -or !$bagRowTip.GetToolTip($defPanel).Contains('PP')){throw "Inventory item hint $code"}
    if($copyBag.Invoke($defPanel,@(701))){throw "Empty inventory row $code"}
    $bagWheel.Invoke($defPanel,@($rowMouse))
    if($copyBag.Invoke($defPanel,@(700)) -ne $itemLabel.Invoke($defPanel,@([long]23)) -or !$bagRowTip.GetToolTip($defPanel).Contains(([string][char]215+' 3'))){throw "Inventory changed row $code"}

    $t.GetMethod('BackPanel',$f).Invoke($defPanel,@())
    $moveDefense.Invoke($defPanel,@($bagMouse))
    $defRows[9]='-1 -1 0'
    $defPanel.UpdateTeam($defRows,$null)
    if(!$bagPopup.GetToolTip($defPanel) -or $previewRows.Count){throw "Empty inventory preview $code"}
    $defRows[9]='-1 -1'
    $defPanel.UpdateTeam($defRows,$null)
    if($bagPopup.GetToolTip($defPanel)){throw "Bag empty $code"}
   }finally{$defPanel.Dispose()}
  }
  foreach($kind in 'A','M'){
   $msg=$t.GetMethod('DexHint',$f).Invoke($p,@($kind,1,'fallback'))
   if($msg -eq 'fallback' -or !$msg.EndsWith('fallback')){throw "dex hover $kind $code"}
  }
  $tooltip=$t.GetMethod('DexHint',$f)
  $sturdy=$tooltip.Invoke($p,@('A',5,'fallback'))
  $blast=$tooltip.Invoke($p,@('M',153,'fallback'))
  $blizzard=$tooltip.Invoke($p,@('M',59,'fallback'))
  if($gen -lt 5 -and ($sturdy -notmatch '1-hit KO' -or $sturdy -match '第七世代')){throw "Historical Sturdy $code $sturdy"}
  if((($blast -replace '\s+',' ') -match 'Halves the target') -ne ($gen -lt 5)){throw "Explosion change $code $blast"}
  if((($blizzard -replace '\s+',' ') -match 'Does not interact with Hail') -ne ($gen -eq 3)){throw "Blizzard change $code $blizzard"}
  if($gen -le 5){
   if($gen -ge 4){
    $moveInfo=$t.GetField('info',$f).GetValue($p)
    $hypnosis=if($code -match '^A(DA|PA)'){70}else{60}
    if($moveInfo[94] -ne "PSYCHIC 0 20 $hypnosis" -or $moveInfo[70] -ne 'GRASS 20 25 100' -or $moveInfo[66] -ne 'FIGHTING 0 20 100'){throw "NDS move table $code"}
   }
   $protect=if($gen -eq 5){4}else{3}
   $speed=if($gen -eq 5){2}else{1}
   foreach($case3 in @(@(245,"Contact Yes   Priority +$speed"),@(1,'Contact Yes'),@(98,'Contact Yes   Priority +1'),@(182,"Contact No   Priority +$protect"),@(68,'Contact Yes   Priority -5'))){
    $msg=$t.GetMethod('DexHint',$f).Invoke($p,@('M',$case3[0],'fallback'))
    if(($msg -split '\r?\n')[1] -ne $case3[1]){throw "Move details $code $msg"}
   }
   if($t.GetField('moveFlags',$f).GetValue($p).Length -ne @(354,467,559)[$gen-3]){throw "Move count $code"}
  }
  $hasIronmon=$code -match '^(AXV|AXP|BPE|BPR|BPG)'
  $summaryFn=$t.GetMethod('TrackerNote',$f)
  foreach($itemKey in 0,116,159,486,487,626){
   $note=$summaryFn.Invoke($p,@('I',$itemKey))
   $want=if($gen -notin 4,5){''}elseif($itemKey -eq 116 -and $gen -eq 5){'Genesect'}elseif($itemKey -eq 159){'Confuses'}elseif($itemKey -eq 486){'Lure Ball'}elseif($itemKey -eq 487){'Moon Ball'}else{''}
   if(($want -and !$note.Contains($want)) -or (!$want -and $note)){throw "Held item note $code $itemKey $note"}
  }
  $abilityLimit=if($hasIronmon){77}elseif($gen -eq 4){123}elseif($gen -eq 5){164}else{0}
  foreach($noteId in 0..165){
   $abilityText=$summaryFn.Invoke($p,@('A',$noteId))
   if([bool]$abilityText -ne ($noteId -gt 0 -and $noteId -le $abilityLimit)){throw "Ability note $code $noteId"}
  }
  $sturdy=$summaryFn.Invoke($p,@('A',5))
  if($sturdy.Contains('full HP') -ne ($gen -eq 5)){throw "Sturdy generation $code"}
  if($abilityLimit){
   $sturdyHint=$t.GetMethod('DexHint',$f).Invoke($p,@('A',5,'fallback')) -replace '\s+',' '
   if(!$sturdyHint.Contains($sturdy)){throw "Sturdy tooltip $code $sturdyHint"}
   $t.GetMethod('OpenDex',$f).Invoke($p,@('A',5))
   $sturdyHost=$t.GetField('dexPanel',$f).GetValue($p)
   try{
    if(!($sturdyHost.Controls|ForEach-Object {$_.Controls}|Where-Object {$_.Text -eq $sturdy})){throw "Sturdy detail $code"}
   }finally{$sturdyHost.Dispose()}
  }
  $noteLimit=if($hasIronmon){354}elseif($gen -eq 4){467}elseif($gen -eq 5){559}else{0}
  foreach($moveNumber in 0..560){
   $upstreamSummary=$summaryFn.Invoke($p,@('M',$moveNumber))
   if([bool]$upstreamSummary -ne ($moveNumber -gt 0 -and $moveNumber -le $noteLimit)){throw "Move summary $code $moveNumber"}
  }
  if($gen -in 4,5){
   if($summaryFn.Invoke($p,@('M',153)).Contains('Halves the target') -ne ($gen -eq 4)){throw "Explosion defense $code"}
   $terrain=$t.GetMethod('DexHint',$f).Invoke($p,@('M',267,'fallback')) -replace '\s+',' '
   if(!$terrain.Contains('ndstracker') -or $terrain.Contains('Puddle = Mud Bomb') -ne ($gen -eq 5)){throw "NDS terrain $code $terrain"}
  }
  $terrainHint=$t.GetMethod('DexHint',$f).Invoke($p,@('M',267,'fallback'))
  if($terrainHint.Contains('Ironmon') -ne $hasIronmon -or ($hasIronmon -and ($terrainHint -replace '\s+',' ') -notlike '*Sand: Earthquake*Underwater: Hydro Pump.*fallback')){throw "Nature Power $code $terrainHint"}
  if($gen -ge 6){
   $detailMethod=$t.GetMethod('MoveDetails',$f)
   $expectSwap=if($gen -eq 6){1}else{2}
   if($detailMethod.Invoke($p,@(502)) -ne "Contact No   Priority +$expectSwap"){throw "Ally Switch $code"}
   if($detailMethod.Invoke($p,@(100)) -ne 'Contact No'){throw "Teleport $code"}
   if($detailMethod.Invoke($p,@(594)) -ne 'Contact No   Priority +1'){throw "Water Shuriken priority $code"}
   if($t.GetMethod('DamageClass',$f).Invoke($p,@(594,10)) -ne $expectSwap){throw "Water Shuriken category $code"}
   if($gen -eq 7 -and $detailMethod.Invoke($p,@(660)) -ne 'Contact Yes   Priority +2'){throw "First Impression $code"}
  }
  $weight=$t.GetMethod('WeightPower',$flags)
  foreach($case in @(@(67,0,99,'20'),@(447,0,100,'40'),@(447,0,2000,'120'),@(484,500,100,'120'),@(535,499,100,'100'))){
   if($weight.Invoke($null,@($case[0],$case[1],$case[2])) -ne $case[3]){throw "weight $case"}
  }
  $defense=$t.GetMethod('DefenseMultiplier',$f)
  if($defense.Invoke($p,@(4,26,2.0)) -ne 0 -or $defense.Invoke($p,@(14,47,2.0)) -ne 1){throw 'ability'}
  $glyph=$t.GetMethod('DrawMultiplier',$f)
  $tile=[Drawing.Bitmap]::new(13,16)
  $canvas=[Drawing.Graphics]::FromImage($tile)
  try{
   $drawStage=$t.GetMethod('DrawStage',$f)
   foreach($delta in -6..6){
    $canvas.Clear([Drawing.Color]::Transparent)
    $drawStage.Invoke($p,@($canvas,$delta,0,0))
    $ink=0
    for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 13;$x++){
     if(!$tile.GetPixel($x,$y).A){continue}
     if($x -gt 4 -or $y -lt 3 -or $y -gt 9){throw "Stage bounds $code"}
     $ink++
    }}
    if($ink -ne 5*[Math]::Min(3,[Math]::Abs($delta))){throw "Stage glyph $code $delta"}
    if($delta -eq -1 -and [bool]$tile.GetPixel(0,3).A -ne ($gen -in 4,5)){throw "Stage order $code"}
   }
   foreach($entry in @(@(0,9),@(0.25,10),@(0.5,5),@(1,0),@(2,5),@(4,10),@(1.5,5),@(0.75,5))){
    $canvas.Clear([Drawing.Color]::Transparent)
    $glyph.Invoke($p,@($canvas,[double]$entry[0],0,0))
    $ink=0
    for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 13;$x++){
     if(!$tile.GetPixel($x,$y).A){continue}
     if($x -lt 3 -or $x -gt 7 -or $y -lt 4 -or $y -gt 8){throw "Effect bounds $code"}
     $ink++
    }}
    if($ink -ne $entry[1]){throw "Effect glyph $code $entry $ink"}
    if($ink -in 5,10){
     $top=if($ink -eq 5){5}else{4}
     if([bool]$tile.GetPixel(5,$top).A -ne ($entry[0] -gt 1)){throw "Effect direction $code $entry"}
    }
   }
  }finally{$canvas.Dispose();$tile.Dispose()}
  $matchup=$t.GetMethod('MoveMatchup',$f)
  $checkAttack=$t.GetMethod('AttackMatchup',$f)
  $passives=$t.GetField('includeAbility',$f)
  $beforePassive=$passives.GetValue($p)
  try{
   $passives.SetValue($p,$true)
   $generationNow=$t.GetField('generation',$f).GetValue($p)
   if($generationNow -eq 4 -or $generationNow -eq 5){
    $factorNow=$t.GetMethod('MoveFactor',$f)
    $soundTarget=[long[]]::new(41)
    $soundTarget[0]=1
    $soundTarget[11]=43
    foreach($soundId in 45,46,47,48,103,319,320,173,253,304,405,448){
     $elementNow=if($soundId -in 45,46,47,48,103,319,320){-1}else{0}
     foreach($sourceSkill in 0,104){
      $valueNow=$factorNow.Invoke($p,@($soundId,$elementNow,$sourceSkill,$soundTarget.PSObject.BaseObject,[int[]]@(1,0,0,0)))
      if($valueNow -ne [int]($sourceSkill -eq 104)){throw "Sound immunity $code $soundId $sourceSkill"}
     }
    }
   }
   foreach($pairNow in @(@(304,43,3),@(405,43,4),@(555,43,5),@(586,43,6),@(664,43,7),@(247,171,6),@(676,171,7))){
    $moveId,$defenderId,$introduced=$pairNow
    $expectedFactor=if($generationNow -ge $introduced){0}else{1}
    if($checkAttack.Invoke($p,@($moveId,0,0,$defenderId,0,0)) -ne $expectedFactor){throw "Attack immunity $code $moveId"}
    if($checkAttack.Invoke($p,@(33,0,0,$defenderId,0,0)) -ne 1 -or $checkAttack.Invoke($p,@($moveId,0,104,$defenderId,0,0)) -ne 1){throw "Attack immunity bypass $code $moveId"}
    $passives.SetValue($p,$false)
    if($checkAttack.Invoke($p,@($moveId,0,0,$defenderId,0,0)) -ne 1){throw "Attack types only $code $moveId"}
    $passives.SetValue($p,$true)
   }
  }finally{$passives.SetValue($p,$beforePassive)}
  if($code -match '^(AD|AP|CP|IP|IR|EK|EC|BN|A2)'){
   if($matchup.Invoke($p,@(4,0,26,12,12)) -ne 0 -or $matchup.Invoke($p,@(4,104,26,12,12)) -ne 2){throw "Mold Breaker $code"}
   if($matchup.Invoke($p,@(1,113,0,7,16)) -ne 2 -or $matchup.Invoke($p,@(0,113,0,7,7)) -ne 1){throw "Scrappy $code"}
   if($matchup.Invoke($p,@(1,113,25,7,7)) -ne 0){throw "Wonder Guard $code"}
   $t.GetField('includeAbility',$f).SetValue($p,$false)
   if($matchup.Invoke($p,@(1,113,0,7,16)) -ne 0 -or $matchup.Invoke($p,@(4,0,26,12,12)) -ne 2){throw "Types only $code"}
   $t.GetField('includeAbility',$f).SetValue($p,$true)
  }
  if($code -match '^(IR|EK|EC|BN|A2)'){
   foreach($breaker in 163,164){
    if($matchup.Invoke($p,@(9,$breaker,18,11,11)) -ne 2){throw "Ability bypass $code"}
   }
  }
  if($code -match '^(BN|A2)'){
   if($matchup.Invoke($p,@(9,104,232,11,11)) -ne 1.5 -or $matchup.Invoke($p,@(9,0,199,11,11)) -ne 1 -or $matchup.Invoke($p,@(10,0,199,11,11)) -ne 0.5){throw "Prism Armor / Water Bubble $code"}
  }
  $switch=$t.GetMethod('SwitchLog',$f)
  $switch.Invoke($p,@('one'))
  $mon=New-Object long[] 30
  $mon[0]=1;$mon[1]=123;$mon[2]=5;$mon[12]=1;$mon[29]=123
  if($code -in 'BPEJ','AXVJ','AXPJ','BPRJ','BPGJ'){
   $spark=[Activator]::CreateInstance($t,@($code))
   try{
    $t.GetField('recordRoot',$f).SetValue($spark,"$tmp/$code/spark")
    $spark.Width=320
    $sparkRows=[string[]]@('','123','1 124 5 0 20 10 10 10 10 10 20 0 1 10 0 0 0 0 0 0','-','-','-','-','-','1 123 5 0 20 10 10 10 10 10 20 0 1 10 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 123','0 -1')
    $spark.UpdateTeam($sparkRows,$null)
    $badge=[Drawing.Bitmap]::new(24,52)
    $brushCanvas=[Drawing.Graphics]::FromImage($badge)
    try{
     $drawBadge=$t.GetMethod('DrawStatusIcon',$f)
     $probeMon=$mon.Clone()
     foreach($case in @(@(0,17,$false,54),@(0,16,$false,54),@(0,0,$false,0),@(0,256,$false,0),@(6,17,$false,0),@(0,17,$true,26))){
      $t.GetField('pick',$f).SetValue($spark,$case[0])
      $probeMon[21]=$case[1]
      $brushCanvas.Clear([Drawing.Color]::Transparent)
      $drawBadge.Invoke($spark,@($brushCanvas,$probeMon.PSObject.BaseObject,$case[2]))
      $pixels=0
      foreach($y in 37..48){foreach($x in 8..19){if($badge.GetPixel($x,$y).A){$pixels++}}}
      if($pixels -ne $case[3]){throw "Status icon $code $case pixels=$pixels"}
     }
    }finally{$brushCanvas.Dispose();$badge.Dispose()}
    $ticks=$t.GetField('sparkleTicks',$f)
    $advance=$t.GetMethod('AdvanceSparkle',$f)
    $t.GetField('pick',$f).SetValue($spark,6)
    if($ticks.GetValue($spark) -ne 20 -or $t.GetMethod('HitBody',$f).Invoke($spark,@(12,41)) -ne 79){throw "Shiny trigger $code"}
    $advance.Invoke($spark,@())
    $sparkRows[8]=$sparkRows[8] -replace '20 0 1 10','19 0 1 10'
    $spark.UpdateTeam($sparkRows,$null)
    if($ticks.GetValue($spark) -ne 19){throw "Shiny reset on damage $code"}
    $t.GetField('pick',$f).SetValue($spark,6)
    $t.GetMethod('OnMouseDown',$f).Invoke($spark,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,12,41,0)))
    if($ticks.GetValue($spark) -ne 20){throw "Replay $code"}
    foreach($phase in 1..20){$advance.Invoke($spark,@())}
    if($t.GetField('sparkleTimer',$f).GetValue($spark).Enabled){throw "Shiny timer $code"}
    if($t.GetMethod('HitBody',$f).Invoke($spark,@(30,41)) -ne 20){throw "Portrait $code"}
   }finally{$spark.Dispose()}
  }
  if($gen -in 4,5){
   # ItemData.NATURE_SPECIFIC_BERRIES in item order, using explicit nature IDs.
   $badTaste=@(@(15,10,20,5),@(3,13,23,8),@(2,17,22,7),@(4,19,14,9),@(1,16,21,11))
   $taste=$t.GetMethod('BerryHint',$f)
   $fruit=$mon.Clone()
   foreach($itemId in 158..164){
    $fruit[20]=$itemId
    foreach($n in 0..24){
     $fruit[22]=$n
     $hint=$taste.Invoke($p,(,$fruit.PSObject.BaseObject))
     if($itemId -in 158,164){if($hint){throw "Unrelated berry $code"};continue}
     if(!$hint -or (($hint -match '\u5b9d\u53ef\u68a6\u8ba8\u538c|will dislike') -ne ($n -in $badTaste[($itemId-159)]))){throw "Berry hint $code $itemId $n $hint"}
    }
   }
   $hpPanel=[Activator]::CreateInstance($t,@($code))
   try{
    $t.GetField('recordRoot',$f).SetValue($hpPanel,"$tmp/$code/hidden")
    $hpPanel.Size=New-Object Drawing.Size 300,235
    $hpMon='1 124 5 0 20 10 10 10 10 10 20 65 237 15 0 0 0 0 0 0'
    $hpRows=[string[]]@('','123',$hpMon,'-','-','-','-','-','-','0 -1')
    $hpPanel.UpdateTeam($hpRows,$null)
    $hpHit=$t.GetMethod('HitBody',$f)
    $hpMouse=$t.GetMethod('OnMouseDown',$f)
    $hpSlot=$t.GetField('slots',$f)
    $hpType=$t.GetMethod('MoveType',$f)
    $hpClick={param($x,$button)
     $hpMouse.Invoke($hpPanel,@([Windows.Forms.MouseEventArgs]::new($button,1,$x,157,0)))
    }
    if($hpHit.Invoke($hpPanel,@(12,157)) -ne 95 -or $hpHit.Invoke($hpPanel,@(26,157)) -ne 96 -or $hpHit.Invoke($hpPanel,@(50,157)) -ne 10){throw "Hidden Power controls $code"}
    foreach($expectedType in 9,2,7,11,4,14,3,13,5,8,10,6,16,15,12,1){
     & $hpClick 26 'Left'
     $slotMon=$hpSlot.GetValue($hpPanel)[0]
     if($hpType.Invoke($hpPanel,@(237,$slotMon)) -ne $expectedType -or $slotMon[3] -ne 0){throw "Hidden Power type $expectedType $code"}
    }
    & $hpClick 12 'Left'
    if($hpType.Invoke($hpPanel,@(237,$slotMon)) -ne 12){throw "Hidden Power reverse $code"}
    $hpTimer=$t.GetField('hiddenLabelTimer',$f).GetValue($hpPanel)
    $hpLabel=$t.GetMethod('HiddenMoveLabel',$f)
    $hpName=$t.GetField('moves',$f).GetValue($hpPanel)[237]
    if(!$hpTimer.Enabled -or $hpTimer.Interval -ne 1500 -or $hpLabel.Invoke($hpPanel,@($slotMon,12)).Contains($hpName)){throw "Hidden Power flash $code"}
    $hpTimer.GetType().GetMethod('OnTick',$f).Invoke($hpTimer,@([EventArgs]::Empty))
    if($hpTimer.Enabled -or $hpLabel.Invoke($hpPanel,@($slotMon,12)) -ne "~$hpName" -or $hpType.Invoke($hpPanel,@(237,$slotMon)) -ne 12){throw "Hidden Power timed label $code"}
    if($env:PRP_PREVIEW_DIR -and $code -in 'ADAJ','IRBJ'){
     $img=New-Object Drawing.Bitmap 300,235
     try{$hpPanel.DrawToBitmap($img,$hpPanel.ClientRectangle);$img.Save("$env:PRP_PREVIEW_DIR/hidden-$code.png")}finally{$img.Dispose()}
    }
    & $hpClick 12 'Right'
    if($hpTimer.Enabled -or $hpLabel.Invoke($hpPanel,@($slotMon,1)) -ne $hpName -or $hpType.Invoke($hpPanel,@(237,$slotMon)) -ne 1){throw "Hidden Power reset $code"}
    $hpNavigate=$t.GetMethod('NavigatePanel',$f)
    $hpPreview=$t.GetProperty('CoveragePreview',$f)
    $hpTypes=$t.GetField('customTypes',$f).GetValue($hpPanel)
    & $hpClick 12 'Left'
    $hpNavigate.Invoke($hpPanel,@(23,$false))
    if(!$hpPreview.GetValue($hpPanel) -or !$hpTypes.Contains(12) -or $hpTypes.Count -ne 1){throw "Coverage ignores Hidden Power preview $code"}
    $hpEdit=$t.GetMethod('CoverageClick',$f)
    $hpEdit.Invoke($hpPanel,@(133))
    if($hpPreview.GetValue($hpPanel) -or $hpTypes.Count){throw "Coverage manual preview $code"}
    $hpEdit.Invoke($hpPanel,@(131))
    if(!$hpPreview.GetValue($hpPanel) -or !$hpTypes.Contains(12)){throw "Coverage restore preview $code"}
    if($env:PRP_PREVIEW_DIR -and $code -in 'ADAJ','IRBJ'){
     $img=New-Object Drawing.Bitmap 300,235
     try{$hpPanel.DrawToBitmap($img,$hpPanel.ClientRectangle);$img.Save("$env:PRP_PREVIEW_DIR/hidden-coverage-$code.png")}finally{$img.Dispose()}
    }
    $hpNavigate.Invoke($hpPanel,@(20,$false))
    if($hpType.Invoke($hpPanel,@(237,$slotMon)) -ne 1 -or $slotMon[3]){throw "Coverage preview leaked into profile $code"}
    $hpNavigate.Invoke($hpPanel,@(16,$false))
    & $hpClick 12 'Right'
    $hpNavigate.Invoke($hpPanel,@(23,$false))
    if($hpPreview.GetValue($hpPanel) -or !$hpTypes.Contains(1) -or $hpTypes.Contains(12)){throw "Coverage stale preview $code"}
    $hpNavigate.Invoke($hpPanel,@(16,$false))
    & $hpClick 26 'Left'
    $hpRows[2]=$hpMon.Replace('124','125')
    $hpPanel.UpdateTeam($hpRows,$null)
    if($hpTimer.Enabled -or $t.GetField('hiddenPreview',$f).GetValue($hpPanel)){throw "Hidden Power stale $code"}
    $hpRows[8]='7 567 5 0 20 10 10 10 10 10 20 67 1 10 0 0 0 0 0 0'
    $hpPanel.UpdateTeam($hpRows,$null)
    $t.GetField('pick',$f).SetValue($hpPanel,0)
    $t.GetField('showEffect',$f).SetValue($hpPanel,$true)
    $hpTargets=$t.GetMethod('MoveTargets',$f)
    $hpActual=$hpTargets.Invoke($hpPanel,@(237,0))
    if($hpActual.Count -ne 1 -or $hpActual[0].effect -ne ([string][char]215+'1')){throw "Single actual $code $($hpActual[0].effect)"}
    & $hpClick 12 'Left'
    & $hpClick 60 'Left'
    $hpElectric=$hpTargets.Invoke($hpPanel,@(237,0))
    if($hpElectric[0].effect -ne ([string][char]215+'2') -or $hpHit.Invoke($hpPanel,@(66,175)) -ne 166){throw "Single simulated $code"}
    $hint=$t.GetMethod('DetailHoverText',$f).Invoke($hpPanel,@(166))
    if(!$hint.Contains($t.GetMethod('HiddenHint',$f).Invoke($hpPanel,@()))){throw "Missing preview hint $code"}
    if($env:PRP_PREVIEW_DIR -and $code -in 'ADAJ','IRBJ'){
     $img=New-Object Drawing.Bitmap 300,235
     try{$hpPanel.DrawToBitmap($img,$hpPanel.ClientRectangle);$img.Save("$env:PRP_PREVIEW_DIR/single-$code.png")}finally{$img.Dispose()}
    }
    if($hpHit.Invoke($hpPanel,@(50,197)) -ne 10){throw "Single back $code"}
    & $hpClick 275 'Left'
    & $hpClick 12 'Right'
    if($hpTargets.Invoke($hpPanel,@(237,0))[0].effect -ne $hpActual[0].effect){throw "Single reset $code"}
    $hpDouble=[string[]]($hpRows+@("double -1 4 777 5 0 20 10 10 10 10 10 20 66 1 10 0 0 0 0 0 0"))
    $hpPanel.UpdateTeam($hpDouble,$null)
    $t.GetField('pick',$f).SetValue($hpPanel,0)
    & $hpClick 26 'Left'
    $dual=$hpTargets.Invoke($hpPanel,@(237,0))
    if($dual.Count -ne 2 -or $dual[0].effect -ne ([string][char]215+'0.5') -or $dual[1].effect -ne $dual[0].effect){throw "Dual fire $code $($dual.effect)"}
    & $hpClick 26 'Left'
    & $hpClick 26 'Left'
    & $hpClick 26 'Left'
    $dual=$hpTargets.Invoke($hpPanel,@(237,0))
    if($dual[0].effect -ne ([string][char]215+'2') -or $dual[1].effect -ne ([string][char]215+'0.5')){throw "Dual grass $code $($dual.effect)"}
    if($code -eq 'IRBJ'){
     $hpTriple=[string[]]($hpDouble+@("triple -1 1 888 5 0 20 10 10 10 10 10 20 65 1 10 0 0 0 0 0 0","formation5 multi3"))
     $hpPanel.UpdateTeam($hpTriple,$null)
     $tripleHp=$hpTargets.Invoke($hpPanel,@(237,0))
     if($tripleHp.Count -ne 3 -or $tripleHp[2].effect -ne ([string][char]215+'0.25')){throw "Triple grass $code $($tripleHp.effect)"}
    }
   }finally{$hpPanel.Dispose()}
  }
  $rareCheck=$t.GetMethod('IsShiny',$f)
  $sameCheck=$t.GetMethod('SameEncounter',$flags)
  $cutoff=if($code -match '^(EK|EC|BN|A2)'){16}else{8}
  foreach($xor in 0,7,8,15,16,65535){
   $candidate=$mon.Clone()
   $candidate[29]=123 -bxor ($xor -shl 16)
   $kind=if(!$xor){2}elseif($xor -lt $cutoff){1}else{0}
   if($t.GetMethod('ShinyKind',$f).Invoke($p,(,$candidate.PSObject.BaseObject)) -ne $kind){throw "Record shiny kind $code $xor"}
   if($t.GetMethod('ShinyKind',$f).Invoke($p,(,(New-Object long[] 20).PSObject.BaseObject)) -ne -1){throw "Legacy shiny $code"}
   if($rareCheck.Invoke($p,(,$candidate.PSObject.BaseObject)) -ne ($xor -lt $cutoff)){throw "Shiny threshold $code $xor"}
   if($sameCheck.Invoke($null,@($candidate.PSObject.BaseObject,$mon.PSObject.BaseObject)) -ne ($xor -eq 0)){throw "OT identity $code $xor"}
  }
  foreach($i in 1,2){$t.GetMethod('Observe',$f).Invoke($p,@($mon.PSObject.BaseObject,$true))}
  $switch.Invoke($p,@('two'))
  $records=$t.GetField('records',$f).GetValue($p)
  if($records.Count -ne 0){throw 'isolation'}
  $switch.Invoke($p,@('one'))
  if($records.Count -ne 1 -or @(Get-Content "$tmp/$code/one.tsv").Count -ne 1){throw 'restore'}
  if(!$t.GetMethod('IsShiny',$f).Invoke($p,(,$records['1-0000007B-00000000-0000007B']))){throw 'shiny'}
  $switch.Invoke($p,@('variants'))
  $observeVariant=$t.GetMethod('Observe',$f)
  foreach($iv in 0,1,1073741823){
   $variant=$mon.Clone()
   $variant[3]=$iv
   $observeVariant.Invoke($p,@($variant.PSObject.BaseObject,$true))
  }
  $variant[29]=456
  $observeVariant.Invoke($p,@($variant.PSObject.BaseObject,$true))
  $switch.Invoke($p,@('reload'))
  $switch.Invoke($p,@('variants'))
  if($records.Count -ne 4 -or !$records.ContainsKey('1-0000007B-3FFFFFFF-000001C8')){throw "IV variants reload $code"}
  $legacy="$tmp/$code/legacy.tsv"
  [IO.File]::WriteAllText($legacy,"1`t"+($mon -join ' '))
  $t.GetMethod('ReadRecords',$f).Invoke($p,@($legacy,$true))
  if($records.Count -ne 5 -or !$records.ContainsKey('1-0000007B-?-0000007B')){throw "Unknown IV vs zero $code"}
  $variantPath="$tmp/$code/variants.tsv"
  $legacyLines=[IO.File]::ReadAllLines($variantPath)
  if($legacyLines.Count -ne 5 -or ($legacyLines[-1].Split([char]9)[1].Split()[10] -ne '0')){throw "Unknown ability during import $code"}
  $t.GetMethod('ReadRecords',$f).Invoke($p,@($legacy,$true))
  if([IO.File]::ReadAllLines($variantPath).Count -ne 5){throw "Repeated import $code"}
  $switch.Invoke($p,@('reload'))
  $held=[IO.File]::Open($variantPath,'Open','ReadWrite','None')
  try{
   $switch.Invoke($p,@('variants'))
   if(!$t.GetField('recordReadFailed',$f).GetValue($p)){throw "Locked log $code"}
  }finally{$held.Dispose()}
  $t.GetMethod('WriteMarks',$f).Invoke($p,@())
  $observeVariant.Invoke($p,@($mon.PSObject.BaseObject,$false))
  if(([IO.File]::ReadAllLines($variantPath) -join '|') -ne ($legacyLines -join '|')){throw "Unread log overwritten $code"}
  $switch.Invoke($p,@('reload'))
  $switch.Invoke($p,@('variants'))
  if($records.Count -ne 5 -or $records['1-0000007B-?-0000007B'][10] -ne 0){throw "Legacy ability reload $code"}
  $t.GetMethod('ReadRecords',$f).Invoke($p,@("$tmp/$code/missing-import.tsv",$true))
  if(!$t.GetField('logError',$f).GetValue($p) -or $records.Count -ne 5){throw "Failed import $code"}
  $switch.Invoke($p,@('one'))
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
  if($gen -in 4,5){
   $open.Invoke($p,@('P',0))
   $dsHost=$t.GetField('dexPanel',$f).GetValue($p)
   $dsCards=$dsHost.Controls.Find('PokemonGrid',$true)[0]
   $dsQuery=$dsHost.Controls.Find('DexQuery',$true)[0]
   $dsMarks=$t.GetField('bookmarks',$f).GetValue($p)
   $savedMarks=@($dsMarks)
   $dsClick=[Windows.Forms.Control].GetMethod('OnClick',$f)
   $tapKey={param($keyName) $dsClick.Invoke($dsHost.Controls.Find($keyName,$true)[0],@([EventArgs]::Empty))}
   try{
    if($dsCards.Controls.Count -ne 4){throw "DS overview $code"}
    $firstDex=$dsCards.Controls[0].Tag
    $secondDex=$dsCards.Controls[1].Tag
    $dsClick.Invoke($dsCards.Controls[0],@([EventArgs]::Empty))
    & $tapKey DexNext
    if(!$dsHost.Controls.Find('DexTitle',$true)[0].Text.StartsWith(('#{0:D3}' -f $secondDex))){throw "DS sorted next $code"}
    & $tapKey DexPrevious
    if(!$dsHost.Controls.Find('DexTitle',$true)[0].Text.StartsWith(('#{0:D3}' -f $firstDex))){throw "DS sorted previous $code"}
    $t.GetField('dexBack',$f).GetValue($p).Invoke()
    $dsCards=$dsHost.Controls.Find('PokemonGrid',$true)[0]
    $dsQuery=$dsHost.Controls.Find('DexQuery',$true)[0]
    & $tapKey PokemonPrevious
    if($dsCards.Controls[0].Tag -eq $firstDex){throw "DS previous $code"}
    & $tapKey PokemonNext
    if($dsCards.Controls[0].Tag -ne $firstDex){throw "DS cycle $code"}
    foreach($keyName in 'B','U','L','B','A','X'){& $tapKey "DexKey$keyName"}
    if($dsCards.Controls.Count){throw "DS empty $code"}
    & $tapKey DexErase
    if($dsQuery.Text -ne 'BULBA' -or $dsCards.Controls[0].Tag -ne 1){throw "DS keyboard $code"}
    & $tapKey DexClear
    $dsMarks.Clear()
    [void]$dsMarks.Add(25)
    & $tapKey DexBookmarks
    if($dsCards.Controls.Count -ne 1 -or $dsCards.Controls[0].Tag -ne 25){throw "DS bookmarks $code"}
    $dsClick.Invoke($dsCards.Controls[0],@([EventArgs]::Empty))
    if($dsHost.Controls.Find('DexNext',$true)[0].Enabled -or $dsHost.Controls.Find('DexPrevious',$true)[0].Enabled){throw "DS singleton navigation $code"}
    $fileField=$t.GetField('recordFile',$f)
    $originalRecord=$fileField.GetValue($p)
    try{
     $fileField.SetValue($p,$null)
     & $tapKey DexFavorite
     if($dsMarks.Contains(25)){throw "DS unmark $code"}
     & $tapKey DexFavorite
     if(!$dsMarks.Contains(25)){throw "DS mark $code"}
    }finally{$fileField.SetValue($p,$originalRecord)}
    $t.GetField('dexBack',$f).GetValue($p).Invoke()
    $dsCards=$dsHost.Controls.Find('PokemonGrid',$true)[0]
    if($dsCards.Controls.Count -ne 1 -or $dsCards.Controls[0].Tag -ne 25){throw "DS bookmark return $code"}
    & $tapKey DexBookmarks
    $dsQuery=$dsHost.Controls.Find('DexQuery',$true)[0]
    $dsFilter=$dsHost.Controls.Find('PokemonFilter',$true)[0]
    $dsHost.Controls.Find('PokemonSort',$true)[0].SelectedIndex=0
    foreach($item in @(@(1,'Overgrow'),@(2,'Tackle'),@(0,'#001'))){
     $dsFilter.SelectedIndex=$item[0]
     $dsQuery.Text=$item[1]
     if($dsCards.Controls[0].Tag -ne 1){throw "DS filter $code $item"}
    }
   }finally{
    $dsMarks.Clear()
    foreach($bm in $savedMarks){[void]$dsMarks.Add($bm)}
    $dsHost.Dispose()
   }
  }
  if($gen -ge 3){
   $t.GetMethod('ReadRoutes',$f).Invoke($p,@())
   $lookupRoutes=$t.GetField('routes',$f).GetValue($p)
   if($t.GetProperty('HasRouteLocation',$f).GetValue($p)){
    $locationField=$t.GetField('currentRoute',$f)
    $beforeLocation=$locationField.GetValue($p)
    $hintMethod=$t.GetMethod('RouteHint',$f)
    $methodLabel=$t.GetMethod('EncounterName',$f)
    $speciesNames=$t.GetField('species',$f).GetValue($p)
    $previewList=$t.GetField('routePreviews',$f).GetValue($p)
    $rowCount=0
    try{
     for($locationId=1;$locationId -le $lookupRoutes.Count;$locationId++){
      $locationField.SetValue($p,$locationId)
      $area=$lookupRoutes[$locationId-1]
      $null=$hintMethod.Invoke($p,@(0))
      $foundLines=[Collections.Generic.HashSet[string]]::new()
      foreach($previewText in $previewList){
       $linesInPage=$previewText -split '\r?\n'
       if($linesInPage.Count -lt 2 -or $linesInPage.Count -gt 11){throw "Preview page size $code $locationId"}
       foreach($previewLine in $linesInPage[1..($linesInPage.Count-1)]){
        [void]$foundLines.Add($linesInPage[0]+'|'+$previewLine)
       }
      }
      foreach($record in $area.GetType().GetField('entries',$f).GetValue($area)){
       if($record[0] -ne 'W'){continue}
       $rowCount++
       $expectedLine=$methodLabel.Invoke($p,@($record[2]))+'|'+$speciesNames[[int]$record[3]-1]+'    '
       if($record[1] -eq 'never'){$expectedLine+=$t.GetMethod('EncounterRestriction',$flags).Invoke($null,(,$record))+'   '}
       $expectedLine+='Lv.'+$record[4]
       if($record[4] -ne $record[5]){$expectedLine+=[char]0x2013+$record[5]}
       if($record.Length -eq 9 -and $record[2] -eq 'Horde'){$expectedLine+='   '+$record[7]+'%   '+[char]215+$record[8]}
       elseif($record[6]){$expectedLine+='   '+($record[6] -replace '\.0$','')+'%'}
       if(!$foundLines.Contains($expectedLine)){throw "Missing encounter $code $locationId $expectedLine"}
      }
     }
     if(!$rowCount){throw "Empty route previews $code"}
     Write-Host "Preview $code $rowCount"
    }finally{
     $locationField.SetValue($p,$beforeLocation)
     $t.GetField('previewRoute',$f).SetValue($p,0)
     $previewList.Clear()
    }
   }
   if($code -match '^(BPE|AXV|AXP)'){
    $fish=$t.GetMethod('EncountersFor',$f).Invoke($p,@(349))
    if($fish.Count -ne 3){throw "Route 119 rods $code"}
    foreach($pair in $fish){
     $row=$pair.Value
     if(($row[4..6] -join ',') -ne '20,25,50' -or $row[2].Length -le 9){throw "Feebas pool $code"}
     $area=$lookupRoutes[$pair.Key-1]
     $total=0
     foreach($entry in $area.GetType().GetField('entries',$f).GetValue($area)){
      if($entry[0] -eq 'W' -and $entry[2] -eq $row[2]){$total+=[double]$entry[6]}
     }
     if($total -ne 100){throw "Route 119 tile total $code $total"}
    }
   }
   $firstDex=0
   foreach($lookupArea in $lookupRoutes){
    foreach($enc in $lookupArea.GetType().GetField('entries',$f).GetValue($lookupArea)){
     if($enc[0] -eq 'W'){$firstDex=[int]$enc[3];break}
    }
    if($firstDex){break}
   }
   if(!$firstDex){throw "Missing routes $code"}
   $lookupFactory=$a.GetType('Pilot+FieldWindow').GetMethod('CreateLookup',$flags)
   $lookupOwner=[Windows.Forms.Form]::new()
   try{
    $lookupForm=$lookupFactory.Invoke($null,@($lookupOwner,$code.Substring(0,3),$null))
    try{
     $gameBox=$lookupForm.Controls['LookupGame']
     $speciesBox=$lookupForm.Controls['LookupSpecies']
     $expectedIndex=[array]::IndexOf('AXV AXP BPE BPR BPG ADA APA CPU IPK IPG IRB IRA IRE IRD GC6 GXX EKJ EK2 ECR ECL BND BNE A2A A2B'.Split(),$code.Substring(0,3))
     if($gameBox.SelectedIndex -ne $expectedIndex){throw "Lookup game $code"}
     if($expectedIndex -ge 14){
      $speciesBox.SelectedIndex=$firstDex-1
      [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($lookupForm.AcceptButton,@([EventArgs]::Empty))
      $results=$lookupForm.Controls['LookupResults']
      $sameRows=$t.GetMethod('EncountersFor',$f).Invoke($p,@($firstDex))
      if($results.Items.Count -ne $sameRows.Count){throw "Lookup parity $code"}
      if(!$results.Items.Count -or !$results.Items[0].ToolTipText){throw "Quick lookup $code"}
      $lookupNote=$lookupForm.Controls['LookupNote']
      $checks=if($expectedIndex -eq 14){@(250)}elseif($expectedIndex -eq 15){@(149,152,155,158,239,213,246,307)}else{@()}
      $languageField=$a.GetType('UI').GetField('English',$flags)
      $oldLang=$languageField.GetValue($null)
      try{foreach($englishNote in $false,$true){
       $languageField.SetValue($null,$englishNote)
      foreach($checkDex in $checks){
       $speciesBox.SelectedIndex=$checkDex-1
       [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($lookupForm.AcceptButton,@([EventArgs]::Empty))
       if(!$lookupNote.Text -or !$results.Items.Count -or !$results.Items[0].ToolTipText.Contains($lookupNote.Text)){throw "GC requirement $code $checkDex"}
       $needed=[Windows.Forms.TextRenderer]::MeasureText($lookupNote.Text,$lookupNote.Font,[Drawing.Size]::new($lookupNote.Width,0),[Windows.Forms.TextFormatFlags]::WordBreak)
       if($needed.Height -gt $lookupNote.Height){throw "GC requirement clipped $code $checkDex $needed"}
      }
      }}finally{$languageField.SetValue($null,$oldLang)}
      $gameBox.SelectedIndex=if($expectedIndex -eq 14){15}else{14}
      if($lookupNote.Text){throw "Stale GC requirement $code"}
      if($results.Items.Count -or !$speciesBox.Enabled -or $speciesBox.Items.Count -ne 386){throw "Stale lookup $code"}
     }
    }finally{$lookupForm.Dispose()}
   }finally{$lookupOwner.Dispose()}
   $open.Invoke($p,@('P',[Math]::Max(1,$firstDex)))
   $lookupPanel=$t.GetField('dexPanel',$f).GetValue($p)
   try{
    $lookupButton=$lookupPanel.Controls.Find('SpeciesEncounters',$true)
    if([bool]$lookupButton.Count -ne [bool]$firstDex){throw "Encounter shortcut $code"}
    if($firstDex){
     $lookupClick=[Windows.Forms.Control].GetMethod('OnClick',$f)
     $lookupClick.Invoke($lookupButton[0],@([EventArgs]::Empty))
     $destinations=$lookupPanel.Controls.Find('EncounterDestination',$true)
     if(!$destinations.Count){throw "Empty species lookup $code"}
     if($env:PRP_PREVIEW_DIR){
      $shot=[Drawing.Bitmap]::new($lookupPanel.Width,$lookupPanel.Height)
      try{$lookupPanel.DrawToBitmap($shot,$lookupPanel.ClientRectangle);$shot.Save("$env:PRP_PREVIEW_DIR/lookup-$code.png")}finally{$shot.Dispose()}
     }
     $lookupClick.Invoke($destinations[0],@([EventArgs]::Empty))
     $expectedEntry=$t.GetMethod('EncountersFor',$f).Invoke($p,@($firstDex))[0].Value
     $markedRows=@($lookupPanel.Controls | ForEach-Object {$_.Controls} | Where-Object {[object]::ReferenceEquals($_.Tag,$expectedEntry)})
     if($markedRows.Count -ne 1){throw "Encounter highlight $code $firstDex $($markedRows.Count)"}
     if($markedRows[0].Top -lt 0 -or $markedRows[0].Bottom -gt $markedRows[0].Parent.ClientSize.Height){throw "Encounter outside viewport $code"}
     $lookupFilter=$lookupPanel.Controls.Find('RouteMethod',$true)
     if($lookupFilter.Count -and $lookupFilter[0].SelectedIndex -lt 1){throw "Route filter $code"}
     $lookupBack=$t.GetField('dexBack',$f).GetValue($p)
     $lookupBack.Invoke()
     if(!$lookupPanel.Controls.Find('EncounterDestination',$true).Count){throw "Lookup back $code"}
     $lookupBack.Invoke()
     if(!$lookupPanel.Controls.Find('SpeciesEncounters',$true).Count){throw "Species back $code"}
    }
   }finally{$lookupPanel.Dispose()}

   foreach($checkMove in @(68,85,182,237,594)){
    if($checkMove -eq 594 -and $gen -lt 6){continue}
    $open.Invoke($p,@('M',$checkMove))
    $checkPanel=$t.GetField('dexPanel',$f).GetValue($p)
    try{
     $catLabel=$checkPanel.Controls.Find('MoveCategory',$true)
     $wantCat=if($checkMove -eq 237 -and $gen -eq 3){''}elseif($checkMove -eq 182){'Status'}elseif($checkMove -eq 68 -or ($checkMove -eq 594 -and $gen -eq 6)){'Physical'}else{'Special'}
     if(($wantCat -and (!$catLabel.Count -or $catLabel[0].Text -ne $wantCat)) -or (!$wantCat -and $catLabel.Count)){throw "Category $code $checkMove $wantCat"}
    }finally{$checkPanel.Dispose()}
   }
   $open.Invoke($p,@('M',68))
   $detail=$t.GetField('dexPanel',$f).GetValue($p)
   try{
    $matches3=@($detail.Controls | ForEach-Object {$_.Controls} | Where-Object {$_.Text -eq 'Contact Yes   Priority -5'})
    $counterNotes=@($detail.Controls | ForEach-Object {$_.Controls} | Where-Object {$_.Text -eq $summaryFn.Invoke($p,@('M',68)) -and $_.Text})
    if($counterNotes.Count -ne [int]($noteLimit -gt 0)){throw "Ironmon Counter $code"}
    if($matches3.Count -ne 1){throw "Move detail label $code"}
    $powerRow=@($detail.Controls | ForEach-Object {$_.Controls} | Where-Object {$_.Text -like '*PP *'})
    if(!$powerRow.Count -or !$powerRow[0].Text.Contains([string][char]0x2014)){throw "Counter power $code $($powerRow.Text)"}
    if($env:PRP_PREVIEW_DIR){
     $bmp3=[Drawing.Bitmap]::new($detail.Width,$detail.Height)
     try{
      $detail.DrawToBitmap($bmp3,$detail.ClientRectangle)
      $bmp3.Save("$env:PRP_PREVIEW_DIR/counter-$code.png")
     }finally{$bmp3.Dispose()}
    }
   }finally{$detail.Dispose()}
  }
  if($code -match '^(GC6|GXX|EK|EC|BN|A2)'){
   $t.GetMethod('ReadRoutes',$f).Invoke($p,@())
   $ctrRoutes=$t.GetField('routes',$f).GetValue($p)
   $total=@{GC6=29;GXX=40;EKJ=79;EK2=79;ECR=152;ECL=152;BND=99;BNE=99;A2A=122;A2B=122}
   if($ctrRoutes.Count -ne $total[$code.Substring(0,3)]){throw "XD/3DS routes $code $($ctrRoutes.Count)"}
   $clusters=$t.GetField('wildSections',$f).GetValue($p)
   $expectedSections=@{GC6=27;GXX=34;EKJ=39;EK2=39;ECR=98;ECL=98;BND=49;BNE=48;A2A=69;A2B=69}
   if($code -match '^(BN|A2)'){
    $alola=$clusters['711']
    $open.Invoke($p,@('R',$alola[0]))
    $periodHost=$t.GetField('dexPanel',$f).GetValue($p)
    try{
     $commitChoice=[Windows.Forms.ComboBox].GetMethod('OnSelectionChangeCommitted',$f)
     $methodPick=$periodHost.Controls.Find('RouteMethod',$true)[0]
     $night=$t.GetMethod('EncounterName',$f).Invoke($p,@("Walking $([char]183) Night"))
     $methodPick.SelectedIndex=$methodPick.Items.IndexOf($night)
     if($methodPick.SelectedIndex -lt 1){throw "Missing Route 1 night $code"}
     $commitChoice.Invoke($methodPick,(,[EventArgs]::Empty))
     $sectionsPick=$periodHost.Controls.Find('RouteSection',$true)[0]
     $nextArea=-1
     for($j=1;$j -lt $alola.Count;$j++){
      $segment=$ctrRoutes[$alola[$j]-1]
      if($segment.GetType().GetField('entries',$f).GetValue($segment).Where({$_[2] -eq "Walking $([char]183) Night"}).Count){$nextArea=$j;break}
     }
     if($nextArea -lt 1){throw "Missing adjacent night $code"}
     $sectionsPick.SelectedIndex=$nextArea
     $commitChoice.Invoke($sectionsPick,(,[EventArgs]::Empty))
     if($periodHost.Controls.Find('RouteMethod',$true)[0].SelectedItem -ne $night){throw "Lost night $code"}
     $t.GetField('dexBack',$f).GetValue($p).Invoke()
     if($periodHost.Controls.Find('RouteMethod',$true)[0].SelectedItem -ne $night){throw "Lost night on return $code"}
     if($alola.Count -ne 5){throw "Route 1 sections $code"}
     $areasPick=$periodHost.Controls.Find('RouteSection',$true)[0]
     $areasPick.SelectedIndex=3
     $commitChoice.Invoke($areasPick,(,[EventArgs]::Empty))
     $schoolRoute=$ctrRoutes[$alola[3]-1]
     $schoolMons=$schoolRoute.GetType().GetField('entries',$f).GetValue($schoolRoute)
     $schoolFilter=$periodHost.Controls.Find('RouteMethod',$true)
     if($schoolFilter.Count -and $schoolFilter[0].SelectedIndex -ne 0){throw "School inherited night $code"}
     if($code -match '^BN' -and ($schoolMons.Count -ne 3 -or $schoolMons.Where({$_[4] -ne 6 -or $_[5] -ne 8}).Count)){throw "SM school levels $code"}
     if($env:PRP_PREVIEW_DIR){
      $previewSchool=New-Object Drawing.Bitmap $periodHost.Width,$periodHost.Height
      try{$periodHost.DrawToBitmap($previewSchool,$periodHost.ClientRectangle);$previewSchool.Save("$env:PRP_PREVIEW_DIR/school-$code.png")}finally{$previewSchool.Dispose()}
     }
     $t.GetField('dexBack',$f).GetValue($p).Invoke()
     if($periodHost.Controls.Find('RouteMethod',$true)[0].SelectedItem -ne $night){throw "Night after school $code"}
    }finally{$periodHost.Dispose()}
   }
   $sectionCount=0
   $largest=$null
   foreach($groupName in $clusters.Keys){
    $members=$clusters[$groupName]
    if($members.Count -lt 2){continue}
    $sectionCount+=$members.Count
    if(!$largest -or $members.Count -gt $largest.Count){$largest=$members}
   }
   if($sectionCount -ne $expectedSections[$code.Substring(0,3)]){throw "Route sections $code $sectionCount"}
   $open.Invoke($p,@('R',$largest[0]))
   $sectionHost=$t.GetField('dexPanel',$f).GetValue($p)
   try{
    $choice=$sectionHost.Controls.Find('RouteSection',$true)[0]
    if(!$choice -or $choice.Items.Count -ne $largest.Count -or $choice.SelectedIndex -ne 0){throw "Section choices $code"}
    $lastSection=$largest.Count-1
    $choice.SelectedIndex=$lastSection
    [Windows.Forms.ComboBox].GetMethod('OnSelectionChangeCommitted',$f).Invoke($choice,(,[EventArgs]::Empty))
    $destination=$sectionHost.Controls.Find('RouteSection',$true)[0]
    if($destination -eq $choice -or $destination.SelectedIndex -ne $lastSection){throw "Section navigation $code"}
    $methodControl=$sectionHost.Controls.Find('RouteMethod',$true)
    if($methodControl.Count -and $destination.Bottom -gt $methodControl[0].Top){throw "Section overlap $code"}
    $t.GetField('dexBack',$f).GetValue($p).Invoke()
    if($sectionHost.Controls.Find('RouteSection',$true)[0].SelectedIndex -ne 0){throw "Section return $code"}
   }finally{$sectionHost.Dispose()}
   $routeChecks=@(0,1,2,$ctrRoutes.Count)
   $lockedRoute=-1
   if($code -notin 'GC6J','GXXJ'){
    $marked=0
    $timedAreas=0
    $ratesFound=0
    $hordeRates=0
    $ambushRates=0
    $unratedHordes=0
    $mixedAreas=0
    if($code -match '^EC'){
     $expectedRock=@{'431'='75/28/50';'436'='74/17/5';'437'='299/12/1';'442'='75/36/5';'445'='75/34/5';'459'='74/15/15';'462'='74/15/50'}
     foreach($locationKey in $expectedRock.Keys){
      $matchCount=0
      foreach($sectionId in $clusters[$locationKey]){
       $section=$ctrRoutes[$sectionId-1]
       $rockEntries=@($section.GetType().GetField('entries',$f).GetValue($section)|Where-Object {$_[2] -eq 'RockSmash'})
       if(!$rockEntries.Count){continue}
       $matchCount++
       $rockResults=@($rockEntries|ForEach-Object {$_[3]+'/'+$_[4]+'/'+$_[6]})
       if($expectedRock[$locationKey] -notin $rockResults){throw "Rock Smash $code $locationKey $rockResults"}
       if($locationKey -in '437','445'){
        if($section.GetType().GetField('entries',$f).GetValue($section).Count -ne $rockEntries.Count){throw "Rock floor $code $locationKey"}
        $routeChecks+=$sectionId
       }
      }
      if($matchCount -ne 1){throw "Rock section $code $locationKey $matchCount"}
     }
    }
    $sosCount=0
    $sosExpected=@{196='Day';197='Night';367='Night';368='Day';61='Rain';62='Rain / Day';186='Rain / Night';704='Rain';705='Rain';444='Sandstorm';582='Hail';583='Hail';584='Hail'}
    $restriction=$t.GetMethod('EncounterRestriction',$flags)
    for($ri=0;$ri -lt $ctrRoutes.Count;$ri++){
     $area=$ctrRoutes[$ri]
     $sums=@{}
     $hordeMembers=@{}
     foreach($entry in $area.GetType().GetField('entries',$f).GetValue($area)){
      if($entry[2] -like 'SOS*' -and $sosExpected.ContainsKey([int]$entry[3])){
       $suffix=$sosExpected[[int]$entry[3]].Replace('/',[string][char]183)
       if(!$entry[2].EndsWith(" $([char]183) $suffix")){throw "SOS condition $code $entry"}
       if(!$sosCount){$routeChecks+=($ri+1)}
       $sosCount++
      }
      $captionLock=$restriction.Invoke($null,(,$entry))
      if($captionLock){
       $marked++
       if($lockedRoute -lt 0){$lockedRoute=$ri+1;$lockText=$captionLock}
      }
      if($entry[6]){
       $sums[$entry[2]]+=[int]$entry[6]
       $ratesFound++
       if($entry[2] -eq 'Horde'){$hordeRates++}
       if($entry[2] -like '* Ambush'){$ambushRates++}
       if(!$t.GetMethod('EncounterSummary',$f).Invoke($p,(,$entry)).EndsWith($entry[6]+'%')){throw "Encounter display $code $entry"}
      }elseif($entry[2] -eq 'Horde'){
       if($entry.Length -eq 9){
        $hordeMembers[$entry[7]]+=[int]$entry[8]
        $mixSummary=$t.GetMethod('EncounterSummary',$f).Invoke($p,(,$entry))
        if(!$mixSummary.EndsWith($entry[7]+'%   '+[char]215+$entry[8])){throw "Horde detail $code $mixSummary"}
       }else{$unratedHordes++}
      }
     }
     $dayKey="Walking $([char]183) Day"
     $nightKey="Walking $([char]183) Night"
     if($sums.ContainsKey($dayKey) -or $sums.ContainsKey($nightKey)){
      if(!$sums.ContainsKey($nightKey) -or !$sums.ContainsKey($dayKey) -or $sums.ContainsKey('Walking')){throw "Mixed encounter periods $code $ri"}
      $timedAreas++
     }
     if($hordeMembers.Count){
      if($hordeMembers.Count -ne 3 -or $hordeMembers['60'] -ne 5 -or $hordeMembers['35'] -ne 5 -or $hordeMembers['5'] -ne 5){throw "Horde groups $code $ri"}
      if(!$mixedAreas){$routeChecks+=($ri+1)}
      $mixedAreas++
     }
     foreach($sumRate in $sums.Values){if($sumRate -ne 100){throw "Incomplete encounter weights $code $ri"}}
    }
    $expectedSos=if($code -match "^BN"){19}elseif($code -match "^A2"){33}else{0}
    if($sosCount -ne $expectedSos){throw "SOS rows $code $sosCount"}
    $expectedPeriods=if($code -match "^BN"){41}elseif($code -match "^A2"){23}else{0}
    if($timedAreas -ne $expectedPeriods){throw "Encounter periods $code $timedAreas"}
    $expectedLocks=@{EKJ=6;EK2=6;ECR=2;ECL=2;BND=14;BNE=14;A2A=8;A2B=8}
    $expectedRates=@{EKJ=1088;EK2=1087;ECR=975;ECL=975;BND=673;BNE=684;A2A=592;A2B=592}
    if($code -match '^EK' -and ($hordeRates -ne 72 -or $ambushRates -ne 38 -or $mixedAreas -ne 10 -or $unratedHordes -ne 0)){throw "XY rates $code"}
    if($code -match '^EC' -and ($hordeRates -ne 117 -or $mixedAreas -ne 3 -or $unratedHordes -ne 0)){throw "ORAS rates $code"}
    if($marked -ne $expectedLocks[$code.Substring(0,3)] -or $ratesFound -ne $expectedRates[$code.Substring(0,3)]){throw "Encounter details $code $marked $ratesFound"}
    $routeChecks+=$lockedRoute
   }
   foreach($routeId in $routeChecks){
    if($routeId -and $routeId -le 3 -and $code -eq 'GXXJ'){
     $page=$ctrRoutes[$routeId-1]
     $rows=$page.GetType().GetField('entries',$f).GetValue($page)
     $expected=@('27,207,328','187,231,283','41,304,194')[$routeId-1]
     if(($rows[0..2] | ForEach-Object {$_[3]}) -join ',' -ne $expected -or ($rows[0..2] | ForEach-Object {$_[6]}) -join ',' -ne '50,35,15'){throw "XD $routeId encounters"}
    }
    $open.Invoke($p,@('R',$routeId))
    $ctrPanel=$t.GetField('dexPanel',$f).GetValue($p)
    try{
     if(!$routeId){
      $lookupClick.Invoke($ctrPanel.Controls.Find('RouteLookup',$true)[0],@([EventArgs]::Empty))
      $wildList=$ctrPanel.Controls.Find('DexIndex',$true)[0]
      if(!$wildList.Items.Count -or ($code -eq 'GXXJ' -and $wildList.Items.Count -ne 100) -or ($code -eq 'GC6J' -and $wildList.Items.Count -ne 55)){throw "Version lookup $code"}
      $wildList.SelectedIndex=1
      [Windows.Forms.Control].GetMethod('OnKeyDown',$f).Invoke($wildList,@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Enter)))
      if(!$ctrPanel.Controls.Find('EncounterDestination',$true).Count){throw "Encounter index $code"}
      $encTitle=$ctrPanel.Controls.Find('DexTitle',$true)[0].Text
      $lookupClick.Invoke($ctrPanel.Controls.Find('DexPrevious',$true)[0],@([EventArgs]::Empty))
      if($ctrPanel.Controls.Find('DexTitle',$true)[0].Text -eq $encTitle){throw "Lookup previous $code"}
      $lookupClick.Invoke($ctrPanel.Controls.Find('DexNext',$true)[0],@([EventArgs]::Empty))
      if($ctrPanel.Controls.Find('DexTitle',$true)[0].Text -ne $encTitle){throw "Lookup next $code"}
      $backDex=$t.GetField('dexBack',$f).GetValue($p)
      $backDex.Invoke()
      if($ctrPanel.Controls.Find('DexIndex',$true)[0].SelectedIndex -ne 1){throw "Lookup selection $code"}
      $backDex.Invoke()
     }
     if($routeId){
      $area=$ctrRoutes[$routeId-1]
      $entries=$area.GetType().GetField('entries',$f).GetValue($area)
      $multi=@($entries | ForEach-Object {$_[2]} | Sort-Object -Unique).Count -gt 1
      if($routeId -eq $lockedRoute){
       $foundLock=$false
       foreach($hostPanel in $ctrPanel.Controls){foreach($btn in $hostPanel.Controls){if($btn.Text.StartsWith($lockText)){$foundLock=$true}}}
       if(!$foundLock){throw "Missing locked encounter $code"}
      }
      if($multi -ne [bool]$ctrPanel.Controls.Find('NextMethod',$true).Count){throw "XD/3DS route filter $code"}
      $cells=@()
      foreach($memberRow in $entries){
       if($memberRow[2] -ne 'Horde' -or $memberRow.Length -ne 9){continue}
       $cell=$ctrPanel.Controls.Find(('HordeMember'+$memberRow[7]+'_'+$memberRow[3]),$true)[0]
       if(!$cell -or !$cell.Text.EndsWith(([string][char]215+$memberRow[8])) -or $cell.Right -gt $cell.Parent.ClientSize.Width){throw "Horde layout $code $memberRow"}
       foreach($priorCell in $cells){if($priorCell.Bounds.IntersectsWith($cell.Bounds)){throw "Horde overlap $code"}}
       $cells+=$cell
      }
      if($cells.Count -and $cells.Count -ne 4){throw "Horde membership $code"}
     }
     $routeBmp=[Drawing.Bitmap]::new($ctrPanel.Width,$ctrPanel.Height)
     try{
      $ctrPanel.DrawToBitmap($routeBmp,$ctrPanel.ClientRectangle)
      if($env:PRP_PREVIEW_DIR){$routeBmp.Save("$env:PRP_PREVIEW_DIR/area-$code-$routeId.png")}
     }finally{$routeBmp.Dispose()}
    }finally{$ctrPanel.Dispose()}
   }
  }
  if($code -match '^IR|^CPU|^IP|^EK|^EC|^BN|^A2'){
   $rotom=New-Object 'long[]' $(if($gen -ge 6){34}else{41})
   $rotom[0]=479
   $rotom[-1]=5
   $t.GetMethod('OpenMemberDex',$f).Invoke($p,(,$rotom.PSObject.BaseObject))
   $focusedPanel=$t.GetField('dexPanel',$f).GetValue($p)
   try{
    $fanIcon=$focusedPanel.Controls.Find('FormIcon15333',$true)[0]
    if(!$fanIcon -or $fanIcon.Top -lt 0 -or $fanIcon.Bottom -gt $fanIcon.Parent.ClientSize.Height -or
       $t.GetField('jumpToForm',$f).GetValue($p)){throw "Form navigation $code $($fanIcon.Bounds)"}
   }finally{$focusedPanel.Dispose()}
  }
  if($code -match '^IR|^CPU|^IP'){
   $open.Invoke($p,@('P',479))
   $formPanel=$t.GetField('dexPanel',$f).GetValue($p)
   try{
    foreach($variant in 1..5){
     $portrait=$formPanel.Controls.Find(('FormIcon'+(479*32+$variant)),$true)[0]
     if(!$portrait){throw "Missing Rotom $variant $code"}
     $canvas=New-Object Drawing.Bitmap 32,32
     try{$portrait.DrawToBitmap($canvas,$portrait.ClientRectangle)}finally{$canvas.Dispose()}
    }
   }finally{$formPanel.Dispose()}
  }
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
  $evoText=$book.GetType().GetField('text',$f).GetValue($book)
  if($gen -ge 6){
   $limits=if($code -match '^EK'){617,188}elseif($code -match '^EC'){621,191}elseif($code -match '^BN'){719,232}else{728,233}
   foreach($kindIndex in 0,1){
    $noteKind=@('M','A')[$kindIndex]
    $endId=$limits[$kindIndex]
    if(!$evoText.ContainsKey("$noteKind$endId") -or $evoText.ContainsKey("$noteKind$($endId+1)")){throw "Dex range $code $noteKind"}
    $t.GetMethod('OpenDex',$f).Invoke($p,@($noteKind,1))
    $endPanel=$t.GetField('dexPanel',$f).GetValue($p)
    try{
     $container=$endPanel.Controls.Find('DexTitle',$true)[0].Parent
     $prevButton=$container.Controls|Where-Object {$_.Text -eq [string][char]0x2039}|Select-Object -First 1
     $prevButton.PerformClick()
     if($endPanel.Controls.Find('DexTitle',$true)[0].Text -notlike "#$endId *"){throw "Dex wrap $code $noteKind $endId"}
    }finally{$endPanel.Dispose()}
   }
  }
  if($evoText['E266'] -notmatch '0.4' -or $evoText['E268'] -notmatch '5.9' -or $evoText['E292'] -notmatch '20'){throw "Split evolution $code"}
  if($code -in 'GC6J','GXXJ' -and $t.GetMethod('FriendshipTime',$f).Invoke($p,@(133))){throw "Cube Eevee clock $code"}
  if($code -eq 'GXXJ' -and ($evoText['E196'] -notmatch 'Sun Shard' -or $evoText['E197'] -notmatch 'Moon Shard')){throw 'XD Eevee shards'}
  if($code -in 'BPRJ','BPGJ','GC6J'){
   if($evoText['E196'] -match '220' -or $evoText['E197'] -match '220'){throw "No clock $code"}
  }elseif($evoText['E196'] -notmatch '220'){throw "Eevee $code"}
  if($code -in 'IPKJ','IPGJ'){
   foreach($key in 'E462','E470','E471','E476'){
    if($evoText[$key] -notmatch 'Platinum|\u767d\u91d1'){throw "HGSS transfer $key"}
   }
  }
  if($code -match '^(BN|A2)'){
   if(($evoText['E745'] -match '17:59') -ne ($code -match '^A2') -or $evoText['E350'] -notmatch ' / '){throw "Alola evolution $code"}
  }
  if($evoText['E169'] -notmatch '220'){throw "Friendship threshold $code"}
  if($code -in 'BPEJ','CPUJ'){
   $badge=$t.GetMethod('EvolutionBadge',$f)
   $lev=New-Object long[] 32
   $lev[2]=14
   $params=[object[]]@(1,$lev.PSObject.BaseObject,$false)
   if($badge.Invoke($p,$params) -ne 'Lv.16' -or $params[2]){throw "Early evolution $code"}
   $lev[2]=15
   if($badge.Invoke($p,$params) -ne 'Lv.16' -or !$params[2]){throw "Level evolution $code"}
   $lev[20]=if($code -eq 'BPEJ'){195}else{229}
   if($badge.Invoke($p,$params) -ne 'Lv.16' -or $params[2]){throw "Everstone $code"}
  }
  $heldMethod=$t.GetMethod('EvolutionItem',$f)
  $family=$t.GetMethod('PersonalBranch',$f)
  if($gen -ge 6){
   $evoBadge=$t.GetMethod('EvolutionBadge',$f)
   $candidate=New-Object long[] 34
   foreach($levelCase in @(@(664,9),@(665,12),@(677,25))){
    $candidate[0]=$levelCase[0];$candidate[2]=$levelCase[1]-1
    $ev=[object[]]@($levelCase[0],$candidate.PSObject.BaseObject,$false)
    if($evoBadge.Invoke($p,$ev) -ne "Lv.$($levelCase[1])" -or !$ev[2]){throw "Repeated evolution $code $levelCase"}
   }
   if($gen -eq 7){
    $rockRule=$t.GetMethod('EvolutionRule',$f)
    $rockPaths=$evoText['E745'].Split([string[]]@(' / '),[StringSplitOptions]::None)
    $normalPath=if($code -match '^(BND|A2A)'){0}else{1}
    if($rockRule.Invoke($p,@(745,$evoText['E745'],$null)) -ne $evoText['E745']){throw "Rockruff dex $code"}
    foreach($recordSize in 34,41){
     $rock=New-Object long[] $recordSize
     $rock[0]=744
     foreach($rockForm in 0,1,2){
      $rock[-1]=$rockForm
      $expectedPath=if(!$rockForm){$rockPaths[$normalPath]}elseif($rockForm -eq 1 -and $code -match '^A2'){$rockPaths[2]}else{$evoText['E745']}
      if($rockRule.Invoke($p,@(745,$evoText['E745'],$rock.PSObject.BaseObject)) -ne $expectedPath){throw "Rockruff path $code $recordSize $rockForm"}
     }
    }
    $candidate[0]=790
    $destination=if($code -match '^(BND|A2A)'){791}else{792}
    if($family.Invoke($p,@(790,$candidate.PSObject.BaseObject)) -ne $destination){throw "Cosmoem version $code"}
    foreach($level in 51,52,100){
     $candidate[2]=$level
     $ev=[object[]]@(790,$candidate.PSObject.BaseObject,$false)
     $null=$evoBadge.Invoke($p,$ev)
     if($ev[2] -ne ($level -eq 52)){throw "Cosmoem threshold $code $level"}
    }
   }
  }
  $clam=New-Object long[] 34
  $clam[0]=366
  foreach($evolved in 367,368){
   $id=$heldMethod.Invoke($p,@($evolved))
   $expectedItem=if($code -in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ','GC6J','GXXJ'){192}else{226}
   if($id -ne $expectedItem+$evolved-367){throw "Clamperl item $code"}
   $clam[20]=$id
   if($family.Invoke($p,@(366,$clam.PSObject.BaseObject)) -ne $evolved){throw "Clamperl trade $code"}
   $tradeArgs=[object[]]@(366,$clam.PSObject.BaseObject,$false)
   $null=$t.GetMethod('EvolutionBadge',$f).Invoke($p,$tradeArgs)
   if($tradeArgs[2]){throw "Trade shown as level evolution $code"}
  }
  $pathBadge=$t.GetMethod('EvolutionBadge',$f)
  $pathMask=$t.GetField('stoneMask',$f)
  $savedMask=$pathMask.GetValue($p)
  try{
   $pathMon=New-Object long[] 34
   $pathMask.SetValue($p,0)
   foreach($pathLevel in 18,19,20,100){
    $pathMon[2]=$pathLevel
    $pathArgs=[object[]]@(290,$pathMon.PSObject.BaseObject,$false)
    $null=$pathBadge.Invoke($p,$pathArgs)
    if($pathArgs[2] -ne ($pathLevel -in 19,20)){throw "Nincada readiness $code $pathLevel"}
   }
   $pathMon[2]=19
   $pathMon[20]=if($code -match '^(AXV|AXP|BPE|BPR|BPG|GC6|GXX)'){195}else{229}
   $null=$pathBadge.Invoke($p,$pathArgs)
   if($pathArgs[2]){throw "Nincada Everstone $code"}
   $pathMon[20]=0
   if($code -match '^(ADA|APA|CPU|IPK|IPG|IRB|IRA|IRE|IRD)'){
    foreach($evoCase in @(@(281,255,30),@(361,0,42))){
     $pathMon[0]=$evoCase[0]
     foreach($sexByte in 0,255){
      $pathMon[1]=$sexByte
      foreach($stoneBits in 0,128,256){
       $pathMask.SetValue($p,$stoneBits)
       foreach($advance in 1,2){
        $pathMon[2]=$evoCase[2]-$advance
        $pathArgs=[object[]]@($evoCase[0],$pathMon.PSObject.BaseObject,$false)
        $null=$pathBadge.Invoke($p,$pathArgs)
        if($pathArgs[2] -ne ($advance -eq 1 -or ($stoneBits -eq 256 -and $sexByte -eq $evoCase[1]))){throw "Dawn Stone $code $evoCase $sexByte $stoneBits $advance"}
       }
      }
     }
    }
   }
   if($t.GetField('generation',$f).GetValue($p) -ge 6){
    $genderSource=$t.GetField('partyGenders',$f)
    $beforeSex=$genderSource.GetValue($p)
    $pathTeam=$t.GetField('slots',$f).GetValue($p)
    $beforeMember=$pathTeam[0]
    try{
     $pathTeam[0]=$pathMon
     $pathMask.SetValue($p,256)
     $pathMon[2]=25
     foreach($sexValue in '0','254','255',''){
      $genderSource.SetValue($p,("gender "+$sexValue).Trim().Split())
      foreach($pathId in 281,361){
       $pathMon[0]=$pathId
       $pathArgs=[object[]]@($pathId,$pathTeam[0].PSObject.BaseObject,$false)
       $null=$pathBadge.Invoke($p,$pathArgs)
       if($pathArgs[2] -ne (($pathId -eq 281 -and $sexValue -eq '0') -or ($pathId -eq 361 -and $sexValue -eq '254'))){throw "CTR Dawn Stone $code $pathId $sexValue"}
      }
     }
    }finally{$pathTeam[0]=$beforeMember;$genderSource.SetValue($p,$beforeSex)}
   }
  }finally{$pathMask.SetValue($p,$savedMask)}
  $branchMethod=$t.GetMethod('PersonalBranch',$f)
  $specimen=New-Object long[] 32
  foreach($pair in @(@(21,20,106),@(20,21,107),@(21,21,237))){
   $specimen[5]=$pair[0];$specimen[6]=$pair[1]
   if($branchMethod.Invoke($p,@(236,$specimen.PSObject.BaseObject)) -ne $pair[2]){throw "Tyrogue stats $code"}
  }
  if($code -in 'BPEJ','CPUJ','IRBJ'){
   $badge=$t.GetMethod('EvolutionBadge',$f)
   $specimen[2]=6
   foreach($digit in 4,5,9,10){
    $specimen[1]=($digit -shl 16)+3
    $target=if($digit%10 -lt 5){266}else{268}
    $argsEvo=[object[]]@(265,$specimen.PSObject.BaseObject,$false)
    if($branchMethod.Invoke($p,@(265,$specimen.PSObject.BaseObject)) -ne $target -or !$badge.Invoke($p,$argsEvo) -or !$argsEvo[2]){throw "Wurmple branch $code $digit"}
   }
   if($code -ne 'BPEJ'){
    $specimen[2]=20
    foreach($sexByte in 0,255){
     $specimen[1]=$sexByte;$specimen[0]=412
     $target=if($sexByte -eq 0){413}else{414}
     if($branchMethod.Invoke($p,@(412,$specimen.PSObject.BaseObject)) -ne $target){throw "Burmy branch $code"}
     $specimen[0]=415
     $argsEvo=[object[]]@(415,$specimen.PSObject.BaseObject,$false)
     $result=$badge.Invoke($p,$argsEvo)
     if(($result -eq 'Lv.21') -ne ($sexByte -eq 0) -or $argsEvo[2] -ne ($sexByte -eq 0)){throw "Combee branch $code"}
    }
   }
  }
  if($code -in 'CPUJ','IRBJ','IRDJ','EKJJ','A2AJ'){
   $badge=$t.GetMethod('EvolutionBadge',$f)
   $monCheck=New-Object long[] 34
   $monCheck[0]=190;$monCheck[2]=10
   $argsCheck=[object[]]@(190,$monCheck.PSObject.BaseObject,$false)
   $missing=$badge.Invoke($p,$argsCheck)
   if($argsCheck[2] -or ($code -eq 'IRBJ' -and $missing -notmatch 'Lv.32')){throw "Move level $code $missing"}
   $monCheck[18]=458
   if($badge.Invoke($p,$argsCheck) -eq $missing -or !$argsCheck[2]){throw "Double Hit $code"}
   $monCheck[20]=229
   $null=$badge.Invoke($p,$argsCheck)
   if($argsCheck[2]){throw "Move Everstone $code"}
   $monCheck[0]=458;$monCheck[20]=0
   $partyCheck=$t.GetField('slots',$f).GetValue($p)
   $oldParty=$partyCheck.Clone()
   try{
    [Array]::Clear($partyCheck,0,6)
    $argsCheck[0]=458
    $null=$badge.Invoke($p,$argsCheck)
    if($argsCheck[2]){throw "Missing Remoraid $code"}
    $companion=New-Object long[] 34
    $companion[0]=223;$partyCheck[5]=$companion
    $null=$badge.Invoke($p,$argsCheck)
    if(!$argsCheck[2]){throw "Remoraid in party $code"}
    if($code -in 'EKJJ','A2AJ'){
     $argsCheck[0]=674;$monCheck[0]=674;$monCheck[2]=30;$companion[0]=215
     $null=$badge.Invoke($p,$argsCheck)
     if($argsCheck[2]){throw "Pancham too early $code"}
     $monCheck[2]=31
     $null=$badge.Invoke($p,$argsCheck)
     if(!$argsCheck[2]){throw "Pancham dark ally $code"}
     if($gen -eq 7){
      $companion[0]=19
      foreach($form in 0,1){
       $companion[33]=$form
       $null=$badge.Invoke($p,$argsCheck)
       if($argsCheck[2] -ne ($form -eq 1)){throw "Pancham regional ally $code $form"}
      }
     }
    }
   }finally{[Array]::Copy($oldParty,$partyCheck,6)}
  }
  $friend=$t.GetMethod('FriendshipEvolution',$f)
  if($code -eq 'CPUJ' -and (!$friend.Invoke($p,@(433)) -or $friend.Invoke($p,@(541)))){throw 'Gen 4 friendship'}
  if($code -eq 'IRBJ' -and !$friend.Invoke($p,@(541))){throw 'Gen 5 friendship'}
  if(!$friend.Invoke($p,@(42)) -or $friend.Invoke($p,@(1)) -or $friend.Invoke($p,@(133)) -eq ($code -in 'BPRJ','BPGJ','GC6J')){throw "Friendship evolution $code"}
  $dex=$book.GetType().GetField('pokemon',$f).GetValue($book)
  if($code -match '^IR'){
   $speciesTable=$t.GetField('stats',$f).GetValue($p)
   if($dex[1][6] -ne '65,,34' -or $dex[109][6] -ne '26,,'){throw "Gen V abilities $code"}
   foreach($number in 1..649){
    $abilities=$dex[$number][6].Split(',')
    $record=$speciesTable[$number-1].Split()
    $second=if($abilities[1]){$abilities[1]}else{$abilities[0]}
    if($record[4] -ne $abilities[0] -or $record[5] -ne $second){throw "Ability mismatch $code $number"}
   }
  }
  if($code -in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ'){
   $expectedForm=switch($code){
    'BPEJ' {@('speed','50 95 90 95 90 180','50:245')}
    'BPRJ' {@('attack','50 180 20 180 20 150','30:276')}
    'BPGJ' {@('defense','50 70 160 70 160 90','50:243')}
    default {@('normal','50 150 50 150 50 150','30:289')}
   }
   $art=$t.GetField('formImages',$f).GetValue($p)
   if($expectedForm[0] -eq 'normal'){
    if($art.ContainsKey(12352)){throw "Unexpected Deoxys icon $code"}
   }elseif($art[12352] -ne ('forms/386-'+$expectedForm[0]+'.png')){throw "Deoxys icon $code"}
   if(!$t.GetMethod('FormSuffix',$f).Invoke($p,@(386)) -or $dex[386][4] -ne $expectedForm[1] -or $dex[386][5] -notmatch $expectedForm[2]){throw "Deoxys data $code"}
  }
  $slots=$book.GetType().GetField('slot',$f).GetValue($book)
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
   if($code -match '^(ADA|APA|CPU|IPK|IPG|IR.)' -and $t.GetField('mapRoutes',$f).GetValue($p).Count -lt 70){throw "NDS missing wild locations $code"}
   if(!$routes.Count){throw "$code missing routes"}
   $teams=$t.GetField('trainerTeams',$f).GetValue($p)
   if($code -match '^(IRD|IRE)'){
    $links=$t.GetField('trainerDestination',$f).GetValue($p)
    if($links.Count -ne 343 -or !$links[164]){throw "Trainer locations $code"}
    $open.Invoke($p,@('R',[int]$links[164]))
    $localHost=$t.GetField('dexPanel',$f).GetValue($p)
    $clickLocal=[Windows.Forms.Control].GetMethod('OnClick',$f)
    $clickLocal.Invoke($localHost.Controls.Find('LocalTrainers',$true)[0],@([EventArgs]::Empty))
    $localRow=$localHost.Controls.Find('LocalTrainer164',$true)[0]
    if(!$localRow -or $localRow.Text -notlike '*Terrell*'){throw "Route 20 trainer $code"}
    $clickLocal.Invoke($localRow,@([EventArgs]::Empty))
    $captionLocal=$localHost.Controls.Find('TrainerName',$true)[0]
    if($captionLocal.Text -notlike '*#164'){throw "Trainer detail $code"}
    $clickLocal.Invoke($captionLocal,@([EventArgs]::Empty))
    if(!$localHost.Controls.Find('LocalTrainer164',$true).Length){throw "Trainer route return $code"}
    $localHost.Dispose()
   }
   if($code -match '^(AXV|AXP|BPE|BPR|BPG|ADA|APA|CPU|IPK|IPG|IRA|IRB|IRE|IRD)'){
    $open.Invoke($p,@('R',0))
    $gridHost=$t.GetField('dexPanel',$f).GetValue($p)
    $pressGrid=[Windows.Forms.Control].GetMethod('OnClick',$f)
    $pressGrid.Invoke($gridHost.Controls.Find('TrainerLookup',$true)[0],@([EventArgs]::Empty))
    $grid=$gridHost.Controls.Find('TrainerGrid',$true)[0]
    $groupBox=$gridHost.Controls.Find('TrainerGroup',$true)[0]
    $filterBox=$gridHost.Controls.Find('TrainerFilter',$true)[0]
    $queryBox=$gridHost.Controls.Find('TrainerQuery',$true)[0]
    $groups=$t.GetField('trainerGroups',$f).GetValue($p)
    if($groups.Count -ne $teams.Count -or $grid.Controls.Count -lt 6){throw "Trainer grid $code"}
    if($code -match '^(ADA|APA|CPU|IPK|IPG|IRA|IRB|IRE|IRD)'){
     $counts=@{ADA=849;APA=849;CPU=927;IPK=737;IPG=737;IRA=615;IRB=615;IRE=813;IRD=813}
     if($teams.Count -ne $counts[$code.Substring(0,3)]){throw "Incomplete rosters $code $($teams.Count)"}
     $groupBox.SelectedIndex=5
     if($code -match '^IR'){
      $queryBox.Text=if($code -match '^IR[DE]'){'Linebacker Dan'}else{'Mali'}
      if(!$grid.Controls['TrainerCard2']){throw "Gen V trainer identity $code"}
     }
     if($code -match '^(ADA|APA|CPU|IPK|IPG)'){
      $needle=if($code -match '^IP'){'Rival Silver'}else{'Youngster Logan'}
      $queryBox.Text=$needle
      if(!$grid.Controls['TrainerCard2'] -or !$grid.Controls['TrainerCard2'].AccessibleName.Contains($needle)){
       throw "Missing trainer identity $code $needle"
      }
     }
     $queryBox.Text='#2'
     if($grid.Controls.Count -ne 1 -or $grid.Controls[0].Tag -ne 2){throw "Extra team $code"}
     $pressGrid.Invoke($grid.Controls[0],@([EventArgs]::Empty))
     if(!$gridHost.Controls.Find('TeamSpecies',$true).Length){throw "Extra team details $code"}
     $t.GetField('dexBack',$f).GetValue($p).Invoke()
     foreach($pair in @{'grid'='TrainerGrid';'groupBox'='TrainerGroup';'filterBox'='TrainerFilter';'queryBox'='TrainerQuery'}.GetEnumerator()){
      Set-Variable -Name $pair.Key -Value ($gridHost.Controls.Find($pair.Value,$true)[0])
     }
     $queryBox.Clear()
    }
    $groupBox.SelectedIndex=2
    foreach($card in $grid.Controls){
     if($groups[$card.Tag] -ne 'Gym' -or $card.Right -gt $grid.Width -or $card.Bottom -gt $grid.Height){throw "Gym grid $code"}
    }
    $first=$grid.Controls[0].Tag
    $queryBox.Text="#$first"
    if($grid.Controls.Count -ne 1 -or $grid.Controls[0].Tag -ne $first){throw "Trainer number $code"}
    $gridBook=$t.GetField('book',$f).GetValue($p)
    $gridData=$gridBook.GetType().GetField('pokemon',$f).GetValue($gridBook)
    $unit=$teams[$first][0]
    $abilityId=[int]$gridData[$unit[1]][6].Split(',')[0]
    $lookups=@($t.GetField('species',$f).GetValue($p)[$unit[1]-1],$t.GetField('moves',$f).GetValue($p)[$unit[5]],$t.GetField('abilities',$f).GetValue($p)[$abilityId-1])
    foreach($filter in 1,2,3){
     $filterBox.SelectedIndex=$filter
     $queryBox.Text=$lookups[$filter-1]
     if(!$grid.Controls["TrainerCard$first"]){throw "Trainer filter $code $filter $first"}
     if($code -match '^(ADA|APA|CPU|IPK|IPG|IRA|IRB|IRE|IRD)'){continue}
     $conceal=$t.GetField('hideUnbeaten',$f)
     $conceal.SetValue($p,$true)
     try{
      $queryBox.Clear()
      $queryBox.Text=$lookups[$filter-1]
      if($grid.Controls.Count){throw "Concealed roster disclosed $code $filter"}
     }finally{$conceal.SetValue($p,$false)}
    }
    $queryBox.Clear()
    $groupBox.SelectedIndex=0
    $sortGrid=$gridHost.Controls.Find('TrainerSort',$true)[0]
    $sortGrid.SelectedIndex=3
    $lastMax=101
    foreach($card in $grid.Controls){
     $highest=($teams[$card.Tag] | ForEach-Object {$_[2]} | Measure-Object -Maximum).Maximum
     if($highest -gt $lastMax){throw "Trainer level order $code"}
     $lastMax=$highest
    }
    $pressGrid.Invoke($gridHost.Controls.Find('TrainerNext',$true)[0],@([EventArgs]::Empty))
    $nextId=$grid.Controls[0].Tag
    if(($teams[$nextId] | ForEach-Object {$_[2]} | Measure-Object -Maximum).Maximum -gt $lastMax){throw "Trainer level page $code"}
    $pressGrid.Invoke($grid.Controls[0],@([EventArgs]::Empty))
    if(!$gridHost.Controls.Find('TeamSpecies',$true).Length){throw "Trainer grid jump $code"}
    $t.GetField('dexBack',$f).GetValue($p).Invoke()
    if($gridHost.Controls.Find('TrainerGrid',$true)[0].Controls[0].Tag -ne $nextId){throw "Trainer grid return $code"}
    $gridHost.Dispose()
    $targetSpecies=[int]$teams[$first][-1][1]
    $targetName=$t.GetField('species',$f).GetValue($p)[$targetSpecies-1]
    $open.Invoke($p,@('P',$targetSpecies))
    $gridHost=$t.GetField('dexPanel',$f).GetValue($p)
    $pressGrid.Invoke($gridHost.Controls.Find('SpeciesTrainers',$true)[0],@([EventArgs]::Empty))
    $grid=$gridHost.Controls.Find('TrainerGrid',$true)[0]
    if(!$grid.Controls.Count -or $gridHost.Controls.Find('TrainerFilter',$true)[0].SelectedIndex -ne 1 -or
       $gridHost.Controls.Find('TrainerQuery',$true)[0].Text -ne $targetName){throw "Species trainer lookup $code"}
    foreach($card in $grid.Controls){
     if(!($teams[$card.Tag] | Where-Object {$_[1] -eq $targetSpecies})){throw "Wrong species $code"}
    }
    $pressGrid.Invoke($grid.Controls[0],@([EventArgs]::Empty))
    if(!$gridHost.Controls.Find('TeamSpecies',$true)[0].Text.Contains($targetName)){throw "Wrong member $code"}
    $t.GetField('dexBack',$f).GetValue($p).Invoke()
    $t.GetField('dexBack',$f).GetValue($p).Invoke()
    if(!$gridHost.Controls.Find('SpeciesTrainers',$true).Count){throw "Species trainer back $code"}
    $gridHost.Dispose()
   }
   if($code -match '^(AXV|AXP|BPE|BPR|BPG)'){
    $open.Invoke($p,@('P',0))
    $gridHost=$t.GetField('dexPanel',$f).GetValue($p)
    $pg=$gridHost.Controls.Find('PokemonGrid',$true)[0]
    $psort=$gridHost.Controls.Find('PokemonSort',$true)[0]
    $pfilt=$gridHost.Controls.Find('PokemonFilter',$true)[0]
    $pq=$gridHost.Controls.Find('DexQuery',$true)[0]
    $pq.Text='#001'
    if($pg.Controls.Count -ne 1 -or $pg.Controls[0].Tag -ne 1){throw "Dex number $code"}
    $pfilt.SelectedIndex=1
    $pq.Text=$t.GetField('abilities',$f).GetValue($p)[64]
    if($pg.Controls[0].Tag -ne 1){throw "Dex ability $code"}
    $pfilt.SelectedIndex=2
    $pq.Text=$t.GetField('moves',$f).GetValue($p)[33]
    if($pg.Controls[0].Tag -ne 1){throw "Dex move $code"}
    $pq.Text=''
    foreach($idx in 2..8){
     $psort.SelectedIndex=$idx
     $prevScore=9999
     foreach($card in $pg.Controls){
      $stats=[int[]]$gridData[$card.Tag][4].Split(' ')
      $score=if($idx -eq 2){($stats | Measure-Object -Sum).Sum}else{$stats[$idx-3]}
      if($score -gt $prevScore){throw "Dex order $code $idx"}
      $prevScore=$score
     }
    }
    $firstId=$pg.Controls[0].Tag
    $t.GetField('dexPage',$f).GetValue($p).Invoke(1)
    $nextId=$pg.Controls[0].Tag
    if($firstId -eq $nextId){throw "Dex page $code"}
    $pressGrid.Invoke($pg.Controls[0],@([EventArgs]::Empty))
    $t.GetField('dexBack',$f).GetValue($p).Invoke()
    if($gridHost.Controls.Find('PokemonGrid',$true)[0].Controls[0].Tag -ne $nextId){throw "Dex return $code"}
    $gridHost.Dispose()
   }
   $open.Invoke($p,@('M',0))
   $gymHost=$t.GetField('dexPanel',$f).GetValue($p)
   $gymBody=$gymHost.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
   $tapGym=[Windows.Forms.Control].GetMethod('OnClick',$f)
   $tapGym.Invoke($gymBody.Controls['GymRewards'],@([EventArgs]::Empty))
   $gymMoves=@($gymBody.Controls | Where-Object {$_.Name -like 'GymMove*'})
   if($code -match '^IP'){
    if($gymMoves.Count -ne 8){throw "Johto rewards $code"}
    $tapGym.Invoke($gymBody.Controls['KantoRewards'],@([EventArgs]::Empty))
    $gymMoves=@($gymBody.Controls | Where-Object {$_.Name -like 'GymMove*'})
    if($gymMoves[0].Text -notlike 'TM80*'){throw "Kanto rewards $code"}
   }
   $expectedRows=if($code -match '^IR[AB]'){10}else{8}
   if($gymMoves.Count -ne 8 -or @($gymBody.Controls | Where-Object {$_.Name -like 'GymLeader*'}).Count -ne $expectedRows -or $gymBody.VerticalScroll.Visible){throw "Gym rewards $code $($gymMoves.Count)"}
   foreach($gm in $gymMoves){
    $trainerKey=[int]$gm.Name.Substring(7)
    if(!$teams[$trainerKey] -or !$gymBody.Controls["GymLeader$trainerKey"] -or !$gm.Tag){throw "Gym target $code $trainerKey"}
   }
   $gymPreview=New-Object Drawing.Bitmap 328,234
   try{
    $p.DrawToBitmap($gymPreview,$p.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$gymPreview.Save((Join-Path $env:PRP_PREVIEW_DIR "gym-$code.png"))}
    $gymBack=$gymHost.Controls | Sort-Object Left -Descending | Select-Object -First 1
    $tapGym.Invoke($gymMoves[-1],@([EventArgs]::Empty))
    $tapGym.Invoke($gymBack,@([EventArgs]::Empty))
    $tapGym.Invoke($gymBody.Controls["GymLeader$trainerKey"],@([EventArgs]::Empty))
    if(!$gymBody.Controls['TeamSpecies']){throw "Gym trainer jump $code"}
    $tapGym.Invoke($gymBack,@([EventArgs]::Empty))
    if(!$gymBody.Controls["GymLeader$trainerKey"]){throw "Gym return $code"}
   }finally{$gymHost.Dispose();$gymPreview.Dispose()}
   $machines=$t.GetField('machineList',$f).GetValue($p)
   $expectedMachines=if($code -match '^IR'){101}elseif($code -match '^(AX|BP)'){58}else{100}
   if($machines.Count -ne $expectedMachines){throw "Machine count $code"}
   $table=@{}
   foreach($machine in $machines){
    $mt=$machine.GetType()
    $table[$mt.GetField('code',$f).GetValue($machine)]=$mt.GetField('move',$f).GetValue($machine)
   }
   if($table.HM01 -ne 15 -or ($code -match '^IP' -and $table.HM05 -ne 250) -or ($code -match '^IR' -and $table.TM95 -ne 555)){throw "Machine order $code"}
   if($expectedMachines -ge 100){
    foreach($queryType in 'M','A'){
     $queryId=if($queryType -eq 'M'){45}else{65}
     $open.Invoke($p,@($queryType,$queryId))
     $reverseHost=$t.GetField('dexPanel',$f).GetValue($p)
     $matchList=$reverseHost.Controls.Find('DexMatches',$true)[0]
     $ivysaur=@($matchList.Items | Where-Object {$_ -like '002 *'})
     if($queryType -eq 'M'){
      if($ivysaur.Count -ne 2 -or $ivysaur[0] -notmatch 'Lv\. 1 . 8$' -or $ivysaur[1] -notmatch 'Lv\. 3 . 12$'){throw "Repeated learn levels $code $ivysaur"}
     }elseif($ivysaur.Count -ne 1 -or (($ivysaur[0] -match ' 2$') -ne ($code -match '^IR'))){throw "Ability count $code $ivysaur"}
     $matchList.Parent.ScrollControlIntoView($matchList)
     $pic=[Drawing.Bitmap]::new(328,234)
     try{$p.DrawToBitmap($pic,$p.ClientRectangle)}finally{$pic.Dispose();$reverseHost.Dispose()}
    }
    $variants=$t.GetField('formLevels',$f).GetValue($p)
    if($variants.Count -ne $t.GetField('formStats',$f).GetValue($p).Count -or $variants[13217] -notmatch '26:350,' -or $variants[13218] -notmatch '26:429,'){throw "Variant table $code"}
    $sampleForm=New-Object long[] 34
    $sampleForm[0]=413;$sampleForm[33]=1
    $keyForm=$t.GetMethod('LearnKey',$f).Invoke($p,(,$sampleForm.PSObject.BaseObject))
    if($keyForm -ne 13217){throw "Learn key $code"}
    $header.Invoke($p,@(13217,10))
    $expectedNext=if($code -match '^(ADA|APA)'){20}else{15}
    if($t.GetField('upcoming',$f).GetValue($p) -ne $expectedNext){throw "Variant next move $code"}
    $open.Invoke($p,@('P',413))
    $vh=$t.GetField('dexPanel',$f).GetValue($p)
    $tapGym.Invoke($vh.Controls.Find('FormLevels13218',$true)[0],@([EventArgs]::Empty))
    $vb=$vh.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
    $variantMove=$t.GetField('moves',$f).GetValue($p)[429]
    $variantLink=$vb.Controls | Where-Object {$_.Text -like "Lv.26*$variantMove*"} | Select-Object -First 1
    if(!$variantLink){throw "Missing level 26 $code"}
    if($env:PRP_PREVIEW_DIR){
     $vp=New-Object Drawing.Bitmap 328,234
     try{$p.DrawToBitmap($vp,$p.ClientRectangle);$vp.Save((Join-Path $env:PRP_PREVIEW_DIR "variant-$code.png"))}finally{$vp.Dispose()}
    }
    $tapGym.Invoke($variantLink,@([EventArgs]::Empty))
    $trash=$t.GetField('formNames',$f).GetValue($p)[13218]
    if(!@($vb.Controls['DexMatches'].Items | Where-Object {$_ -like "413 *$trash   Lv. 26 *"}).Count){throw "Reverse form move $code"}
    $matchesList=$vb.Controls['DexMatches']
    $matchesList.SelectedItem=($matchesList.Items | Where-Object {$_ -like "413 *$trash   Lv. 26 *"} | Select-Object -First 1)
    $matchesList.TopIndex=$matchesList.SelectedIndex
    $matchAt=$matchesList.SelectedIndex
    $matchTop=$matchesList.TopIndex
    $keyArgs=New-Object Windows.Forms.KeyEventArgs ([Windows.Forms.Keys]::Enter)
    [Windows.Forms.Control].GetMethod('OnKeyDown',$f).Invoke($matchesList,@($keyArgs.PSObject.BaseObject))
    if(!$keyArgs.SuppressKeyPress -or !$vb.Controls['VariantSpecies']){throw "Reverse lookup Enter $code"}
    $tapGym.Invoke($vb.Controls['VariantSpecies'],@([EventArgs]::Empty))
    $targetIcon=$vb.Controls['FormIcon13218']
    if(!$targetIcon -or $targetIcon.Top -lt 0 -or $targetIcon.Bottom -gt $vb.ClientSize.Height){throw "Form backlink $code"}
    $returnDex=$t.GetField('dexBack',$f).GetValue($p)
    $returnDex.Invoke()
    $returnDex.Invoke()
    if($vb.Controls['DexMatches'].SelectedIndex -ne $matchAt -or $vb.Controls['DexMatches'].TopIndex -ne $matchTop){throw "Lost reverse lookup position $code"}
    $vh.Dispose()
    if($code -match '^IR'){
     $open.Invoke($p,@('A',142))
     $vh=$t.GetField('dexPanel',$f).GetValue($p)
     if(!@($vh.Controls.Find('DexMatches',$true)[0].Items | Where-Object {$_ -like "413 *$trash   *"}).Count){throw "Reverse hidden ability $code"}
     $vh.Dispose()
    }
    $open.Invoke($p,@('P',413))
    $formHost=$t.GetField('dexPanel',$f).GetValue($p)
    $formBody=$formHost.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
    $tapGym.Invoke($formBody.Controls['FormMachines13217'],@([EventArgs]::Empty))
    if(!$formBody.Controls['TM26'] -or $formBody.Controls['TM74']){throw "Sandy Cloak $code"}
    $tapGym.Invoke($formBody.Controls['MachineForm0'],@([EventArgs]::Empty))
    if($formBody.Controls['TM26'] -or $formBody.Controls['TM74']){throw "Plant Cloak $code"}
    $tapGym.Invoke($formBody.Controls['MachineForm2'],@([EventArgs]::Empty))
    if(!$formBody.Controls['TM74'] -or $formBody.Controls['TM26']){throw "Trash Cloak $code"}
    if($env:PRP_PREVIEW_DIR){
     $cloak=New-Object Drawing.Bitmap 328,234
     try{$p.DrawToBitmap($cloak,$p.ClientRectangle);$cloak.Save((Join-Path $env:PRP_PREVIEW_DIR "cloak-$code.png"))}finally{$cloak.Dispose()}
    }
    $tapGym.Invoke($formBody.Controls['TM74'],@([EventArgs]::Empty))
    $rows413=@($formBody.Controls['LearnersTM74'].Items | Where-Object {$_ -like '413 *'})
    $cloakName=$t.GetField('formNames',$f).GetValue($p)[13218]
    if($rows413.Count -ne 1 -or !$rows413[0].Contains($cloakName)){throw "Reverse cloak $code"}
    $formHost.Dispose()
   }
   foreach($dexId in 151,132,1){
    $open.Invoke($p,@('P',$dexId))
    $machineHost=$t.GetField('dexPanel',$f).GetValue($p)
    $machineBody=$machineHost.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
    $tapGym.Invoke($machineBody.Controls['MachineList'],@([EventArgs]::Empty))
    $compat=@($machineBody.Controls | Where-Object {$_.Name -match '^[TH]M[0-9]+$'})
    if(($dexId -eq 151 -and $compat.Count -ne $expectedMachines) -or ($dexId -eq 132 -and $compat.Count -ne 0)){throw "Machine compatibility $code $dexId"}
    if($dexId -eq 151){
     $tapGym.Invoke($machineBody.Controls['HM01'],@([EventArgs]::Empty))
     if(!$machineBody.Controls['LearnersHM01']){throw "Reverse learners $code"}
     $machineBack=$machineHost.Controls | Sort-Object Left -Descending | Select-Object -First 1
     $tapGym.Invoke($machineBack,@([EventArgs]::Empty))
    }
    $tapGym.Invoke($machineBody.Controls['GymCompatibility'],@([EventArgs]::Empty))
    $statuses=@($machineBody.Controls | Where-Object {$_.Name -like 'Accept*'})
    if($statuses.Count -ne $(if($code -match '^IP'){16}else{8})){throw "Gym compatibility $code"}
    foreach($status in $statuses){
     if($dexId -ne 1 -and $status.Tag -ne ($dexId -eq 151)){throw "Machine flags $code"}
    }
    if($dexId -eq 1 -and $env:PRP_PREVIEW_DIR){
     $mcPic=New-Object Drawing.Bitmap 328,234
     try{$p.DrawToBitmap($mcPic,$p.ClientRectangle);$mcPic.Save((Join-Path $env:PRP_PREVIEW_DIR "machines-$code.png"))}finally{$mcPic.Dispose()}
    }
    $machineHost.Dispose()
   }
   $teamSeen=$false
   foreach($roster in $teams.Values){
    foreach($member in $roster){
     if($member.Length -lt 6 -or $member.Length -gt 9){throw "Invalid trainer moves $code $member"}
    }
   }
   if($code -eq 'BPEJ' -and ($teams[1][0][5..8] -join ',') -ne '300,88,222,120'){throw 'Geodude level-up moves'}
   if($code -eq 'CPUJ' -and ($teams[850][0][5..6] -join ',') -ne '33,110'){throw 'Turtwig level-up moves'}
   if($code -eq 'IRBJ' -and ($teams[53][0][5..6] -join ',') -ne '33,39'){throw 'Tepig level-up moves'}
   if($code -eq 'BPEJ' -and $teams[265].Count -ne 3){throw 'Roxanne'}
   if($code -eq 'BPRJ' -and $teams[414][1][1] -ne 95){throw 'Brock'}
   $swarmMaps=0;$tileRows=0;$contestBefore=0;$contestAfter=0;$trees=0
   $routeNumber=0;$specialPreview=0;$longestName=0;$longestTrainer=0
   foreach($route in $routes){
    $routeNumber++;$hasSwarm=$false
    $entries=$route.GetType().GetField('entries',$f).GetValue($route)
    if($entries.Count -and $entries[0][0] -eq 'D'){
     $open.Invoke($p,@('R',[int]$routeNumber))
     $cardHost=$t.GetField('dexPanel',$f).GetValue($p)
     $cardBody=$cardHost.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
     $portraits=@($cardBody.Controls | Where-Object {$_.Height -eq 81 -and $_.Tag -and $_.Name -ne 'RivalTeam'})
     if($portraits.Count -ne @($entries | Where-Object {$_[3]}).Count){throw "Portrait count $code $routeNumber"}
     if(!$entries[0][3]){
      $rivals=@($cardBody.Controls | Where-Object {$_.Name -eq 'RivalTeam'})
      if(!$cardBody.Controls['RivalBanner'] -or $rivals.Count -ne $entries.Count){throw "Rival overview $code $routeNumber"}
      if($rivals[2].Right -gt $cardBody.ClientSize.Width){throw "Rival width $code"}
      $pressRival=[Windows.Forms.Control].GetMethod('OnClick',$f)
      $variants=if($entries[0][11] -eq '0'){1}else{3}
      for($choice=0;$choice -lt $variants;$choice++){
       $targetRival=$entries[$choice][2]
       $linkRival=$cardBody.Controls | Where-Object {$_.Tag -eq [int]$targetRival} | Select-Object -First 1
       $pressRival.Invoke($linkRival,@([EventArgs]::Empty))
       if(!$cardBody.Controls['TrainerPortrait'] -or $cardBody.Controls['TrainerName'].Text -notlike "*#$targetRival"){throw "Rival team $code $targetRival"}
       $stage=0
       foreach($direction in 'NextTrainer','PrevTrainer','PrevTrainer','NextTrainer'){
        $pressRival.Invoke($cardBody.Controls[$direction],@([EventArgs]::Empty))
        if($direction -eq 'NextTrainer'){$stage++}else{$stage--}
        $expectedId=$entries[($choice+$stage*$variants)][2]
        if($cardBody.Controls['TrainerName'].Text -notlike "*#$expectedId"){throw "Rival branch $code $targetRival $direction expected $expectedId"}
       }
       $pressRival.Invoke($cardBody.Controls['TrainerPortrait'],@([EventArgs]::Empty))
       if(!$cardBody.Controls['RivalBanner']){throw "Rival return $code $targetRival"}
      }
     }elseif($entries[0][11] -eq '1'){
      $pressGym=[Windows.Forms.Control].GetMethod('OnClick',$f)
      $pressGym.Invoke($portraits[2],@([EventArgs]::Empty))
      $pressGym.Invoke($cardBody.Controls['NextTrainer'],@([EventArgs]::Empty))
      if($cardBody.Controls['TrainerName'].Text -notlike "*#$($entries[3][2])"){throw "Gym branch next $code"}
      $pressGym.Invoke($cardBody.Controls['PrevTrainer'],@([EventArgs]::Empty))
      if($cardBody.Controls['TrainerName'].Text -notlike "*#$($entries[2][2])"){throw "Gym branch return $code"}
      $pressGym.Invoke($cardBody.Controls['TrainerPortrait'],@([EventArgs]::Empty))
     }
     $cardPic=New-Object Drawing.Bitmap 328,234
     try{
      $p.DrawToBitmap($cardPic,$p.ClientRectangle)
      if($env:PRP_PREVIEW_DIR){$cardPic.Save((Join-Path $env:PRP_PREVIEW_DIR "group-$code-$routeNumber.png"))}
     }finally{$cardPic.Dispose();$cardHost.Dispose()}
    }
    foreach($r in $entries){
     if($r[0] -eq 'W' -and $r[2] -match '^([0-9]):[0-3]+:([0-4])$'){
      $methodId=$Matches[1];$special=$Matches[2]
      if($special -eq '1'){
       $hasSwarm=$true
       if($code -match '^IP' -and $r[3] -eq '129'){throw 'Placeholder swarm'}
      }
      if($special -eq '2'){
       if($r[3] -ne '349'){throw 'Invalid Feebas tile'}
       $tileRows++
      }
      if($code -match '^IP'){
       if($methodId -eq '9'){$trees++}
       if($methodId -eq '6'){
        if($special -eq '4'){$contestBefore++;$specialPreview=$routeNumber}else{$contestAfter++}
       }
      }
     }
     if($r[0] -eq 'D' -or ($r[0] -eq 'T' -and $r[7] -eq '1')){
      $tid=[int]$r[2]
      $team=$teams[$tid]
      if(!$team -or $team.Count -gt 6){throw "Bad roster $code $tid"}
      if($code -match '^IR[AB]' -and $tid -eq 11 -and ($team[0][4] -ne 6 -or $team[1][4] -ne 12)){throw "BW member IV $code"}
      if($code -match '^IR[DE]' -and $tid -eq 378 -and ($team[0][4] -ne 12 -or $team[2][4] -ne 18)){throw "BW2 member IV $code"}
      if(!$teamSeen -and $team[0].Length -gt 5){
       $open.Invoke($p,@('R',[int]$routeNumber))
       $hostDex=$t.GetField('dexPanel',$f).GetValue($p)
       $bodyDex=$hostDex.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
       $link=$bodyDex.Controls | Where-Object {$_.Tag -eq $tid} | Select-Object -First 1
       if($link){
        $bodyDex.ScrollControlIntoView($link)
        $oldY=$bodyDex.AutoScrollPosition.Y
        [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($link,@([EventArgs]::Empty))
        $isDsTeam=$r[0] -eq 'D'
        if($isDsTeam){
         if(@($bodyDex.Controls | Where-Object {$_.Name -like 'Member*'}).Count -ne $team.Count){throw "Team slots $code"}
         $activate=[Windows.Forms.Control].GetMethod('OnClick',$f)
         if(!$bodyDex.Controls['TrainerPortrait']){throw "Trainer portrait $code $tid"}
         if($bodyDex.Controls['NextTrainer']){
         $activate.Invoke($bodyDex.Controls['NextTrainer'],@([EventArgs]::Empty))
         $activate.Invoke($bodyDex.Controls['PrevTrainer'],@([EventArgs]::Empty))
         if($bodyDex.Controls['TrainerName'].Text -notlike "*#$tid"){throw "Trainer cycle $code"}
         }
         if(($team.Count -gt 1) -ne [bool]$bodyDex.Controls['PrevMember']){throw "Member navigation $code"}
         if($team.Count -gt 1){$activate.Invoke($bodyDex.Controls['PrevMember'],@([EventArgs]::Empty))}
         $picked=$bodyDex.Controls['TeamSpecies'].Text
         if(!$bodyDex.Controls['TeamStatsSource'].Text.EndsWith(" "+$team[$team.Count-1][4])){throw "Member IV caption $code"}
         if(!$picked -or !$bodyDex.Controls['Estimate5']){throw "Team stats $code"}
        }else{
         if(@($bodyDex.Controls | Where-Object {$_.Name -match '^Member[0-5]$' -and $_.Text -like 'Lv.*'}).Count -ne $team.Count){throw "Roster view $code"}
         $profiles=$t.GetField('trainerProfiles',$f).GetValue($p)
         if($t.GetField('trainerIdentities',$f).GetValue($p).Count -ne $teams.Count){throw "Trainer identities $code"}
         if($profiles.Count -ne $teams.Count){throw "Trainer profiles $code"}
         if($code -eq 'BPEJ' -and ($profiles[265] -join ',') -ne '265,0,7,16,13,13'){throw 'Roxanne profile'}
         $lastIndex=$team.Count-1
         [Windows.Forms.Control].GetMethod('OnClick',$f).Invoke($bodyDex.Controls["Member$lastIndex"],@([EventArgs]::Empty))
         $picked=$bodyDex.Controls['TeamSpecies'].Text
        }
        $teamSeen=$true
        if($env:PRP_PREVIEW_DIR){
         $pic=New-Object Drawing.Bitmap 328,234
         try{$p.DrawToBitmap($pic,$p.ClientRectangle);$pic.Save((Join-Path $env:PRP_PREVIEW_DIR "team-$code.png"))}finally{$pic.Dispose()}
        }
        $pressDex=[Windows.Forms.Control].GetMethod('OnClick',$f)
        $returnLink=$hostDex.Controls | Sort-Object Left -Descending | Select-Object -First 1
        if($isDsTeam){
         $pressDex.Invoke($bodyDex.Controls['TrainerName'],@([EventArgs]::Empty))
        }else{
         $shuffle=$bodyDex.Controls['RandomTrainer']
         if(!$shuffle -or $shuffle.Image.Width -ne 32 -or $shuffle.Image.Height -ne 32){throw "Missing random trainer portrait $code"}
         $portraits=$t.GetField('trainerPortraits',$f).GetValue($p)
         foreach($trainerId in $teams.Keys){
          if(!$portraits.ContainsKey($trainerId) -or ![IO.File]::Exists($portraits[$trainerId])){throw "Missing portrait $code $trainerId"}
         }
         $locationLink=$bodyDex.Controls['TrainerRoute']
         if($locationLink -and $shuffle.Bounds.IntersectsWith($locationLink.Bounds)){throw "Trainer header overlap $code"}
         if(!$locationLink -or !$locationLink.Links.Count){throw "Missing trainer location $code"}
         $linkArgs=[Windows.Forms.LinkLabelLinkClickedEventArgs]::new($locationLink.Links[0])
         [Windows.Forms.LinkLabel].GetMethod('OnLinkClicked',$f).Invoke($locationLink,@($linkArgs))
        }
        if(!$bodyDex.Controls['DexTitle'] -or !($bodyDex.Controls|Where-Object {$_.Tag -eq $tid})){throw "Trainer route destination $code $tid"}
        $pressDex.Invoke($returnLink,@([EventArgs]::Empty))
        if($picked -ne $bodyDex.Controls['TeamSpecies'].Text){throw "Trainer route selection $code"}
        $moveLink=$bodyDex.Controls['TeamMove0']
        $pressDex.Invoke($moveLink,@([EventArgs]::Empty))
        $pressDex.Invoke($returnLink,@([EventArgs]::Empty))
        if($picked -ne $bodyDex.Controls['TeamSpecies'].Text){throw "Member lost $code"}
        if(!$isDsTeam){
         $before=$bodyDex.Controls['RandomTrainer']
         if($before.Text -ne "#$tid"){throw "Trainer number $code"}
         $pressDex.Invoke($before,@([EventArgs]::Empty))
         $after=$bodyDex.Controls['RandomTrainer']
         if(!$before.IsDisposed -or !$after.Image -or $after.Text -eq "#$tid" -or !$teams.ContainsKey([int]$after.Text.Substring(1))){throw "Random trainer destination $code"}
        }
        $pressDex.Invoke($returnLink,@([EventArgs]::Empty))
        if($hostDex.IsDisposed -or $oldY -ne $bodyDex.AutoScrollPosition.Y){throw "Team return $code"}
       }
       $hostDex.Dispose()
      }
     }
     if($r[0] -eq 'D' -and (($r[3] -and !$r[9]) -or ($r[4] -and !$r[8]))){throw "Missing NDS translation $code $r"}
     if($r[0] -eq 'T' -and $r[3] -and !$r[6]){throw "Missing GBA translation $code $r"}
     if($r[0] -eq 'T' -and $r[7] -eq '1' -and $r[3].Length -gt $longestName -and $teams.ContainsKey([int]$r[2])){
      $longestName=$r[3].Length;$longestTrainer=[int]$r[2]
     }
    }
    if($hasSwarm){$swarmMaps++}
   }
   if($code -match '^IP' -and ($swarmMaps -ne 20 -or $trees -eq 0 -or $contestBefore -ne 10 -or $contestAfter -eq 0)){throw "Johto special encounters $code"}
   if($code -match '^(ADA|APA|CPU)' -and $tileRows -ne 3){throw "Feebas rods $code"}
   if($code -eq 'CPUJ' -and $swarmMaps -ne 22){throw 'Platinum swarm locations'}
   if($code -match '^IR' -and !$swarmMaps){throw 'Unova swarms'}
   if(!$teamSeen){throw "Missing team links $code"}
   if($code -match '^(AXV|AXP|BPE|BPR|BPG)'){
    $maxTeam=$teams.Keys | Sort-Object {1000*$teams[$_].Count+$teams[$_][0][2]} -Descending | Select-Object -First 1
    $language=$a.GetType('UI').GetField('English',$flags)
    $originalLanguage=$language.GetValue($null);$originalWidth=$p.Width
    try{
     foreach($english in $true,$false){
      $language.SetValue($null,$english)
      foreach($pwidth in 300,355){
       $p.Width=$pwidth
       $open.Invoke($p,@('T',$longestTrainer))
       $panelHost=$t.GetField('dexPanel',$f).GetValue($p)
       try{
        $icon=$panelHost.Controls.Find('RandomTrainer',$true)[0]
        if(!$icon.Image -or $icon.Right -gt $icon.Parent.ClientSize.Width){throw "Portrait clipped $code $pwidth"}
        foreach($other in $icon.Parent.Controls){
         if($other -ne $icon -and $icon.Bounds.IntersectsWith($other.Bounds)){throw "Portrait covers $other $code $pwidth"}
        }
       }finally{$panelHost.Dispose()}
      }
     }
    }finally{$language.SetValue($null,$originalLanguage);$p.Width=$originalWidth}
    foreach($sampleId in @($maxTeam,$(if($code -match '^BP[RG]'){414}else{265}))){
     $open.Invoke($p,@('T',[int]$sampleId))
     $sampleHost=$t.GetField('dexPanel',$f).GetValue($p)
     $sampleBody=$sampleHost.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
     $samplePic=New-Object Drawing.Bitmap 328,234
     try{
      $p.DrawToBitmap($samplePic,$p.ClientRectangle)
      if($env:PRP_PREVIEW_DIR){$samplePic.Save((Join-Path $env:PRP_PREVIEW_DIR "gba-$code-$sampleId.png"))}
      if($sampleBody.VerticalScroll.Visible){throw "GBA team overflow $code $sampleId"}
      $portraitButton=$sampleBody.Controls['RandomTrainer']
      foreach($ctrl in $sampleBody.Controls){
       if($ctrl -ne $portraitButton -and $ctrl.Bounds.IntersectsWith($portraitButton.Bounds)){throw "Trainer portrait overlap $code $sampleId $ctrl"}
      }
      $leadSlots=$t.GetField('slots',$f).GetValue($p)
      $savedLead=$leadSlots[0]
      $minLevel=($teams[$sampleId] | ForEach-Object {$_[2]} | Measure-Object -Minimum).Minimum
      try{
       foreach($lv in @($minLevel,($minLevel-1))){
        $leadSlots[0]=[long[]]::new(128)
        $leadSlots[0][2]=$lv
        $sampleHost.Dispose()
        $open.Invoke($p,@('T',[int]$sampleId))
        $sampleHost=$t.GetField('dexPanel',$f).GetValue($p)
        $badge=$sampleHost.Controls.Find('TrainerLevels',$true)[0]
        $ink=if($lv -gt 0 -and $lv -lt $minLevel){'FF6161'}else{'FFE464'}
        if(!$badge -or $badge.ForeColor -ne $t.GetMethod('PanelColor',$f).Invoke($p,@($ink))){throw "Trainer level $code $sampleId $lv"}
       }
      }finally{$leadSlots[0]=$savedLead}
     }finally{$samplePic.Dispose();$sampleHost.Dispose()}
    }
   }
   if($code -match '^(ADA|APA|CPU|IPK|IPG|IR.)'){
    $fullId=$teams.Keys | Sort-Object {1000*$teams[$_].Count+$teams[$_][0][2]} -Descending | Select-Object -First 1
    $open.Invoke($p,@('T',[int]$fullId))
    $fullHost=$t.GetField('dexPanel',$f).GetValue($p)
    $fullBody=$fullHost.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
    $fullPic=New-Object Drawing.Bitmap 328,234
    try{
     $p.DrawToBitmap($fullPic,$p.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$fullPic.Save((Join-Path $env:PRP_PREVIEW_DIR "full-$code.png"))}
     $firstName=$fullBody.Controls['TeamSpecies'].Text
     if(!$firstName){throw "No team $fullId"}
     $lastIndex=$teams[$fullId].Count-1
     $activate.Invoke($fullBody.Controls["Member$lastIndex"],@([EventArgs]::Empty))
     $activate.Invoke($fullBody.Controls['NextMember'],@([EventArgs]::Empty))
     if($fullBody.Controls['TeamSpecies'].Text -ne $firstName){throw "Member cycle $code"}
    }finally{$fullPic.Dispose();$fullHost.Dispose()}
   }
   foreach($id in 0,1,$routes.Count,$specialPreview){
    $open.Invoke($p,@('R',[int]$id))
    $t.GetField('dexPanel',$f).GetValue($p).Dispose()
   }
  }
  $show=$t.GetMethod('ShowOptions',$f)
  $click=[Windows.Forms.Control].GetMethod('OnClick',$f)
  $themeMethod=$t.GetMethod('ThemeCode',$f)
  $baseline=$themeMethod.Invoke($p,@())
  $beforeTheme=$t.GetMethod('ExportOptions',$f).Invoke($p,@())
  $exchange=$t.GetMethod('ExchangeCode',$f)
  $import=$t.GetMethod('ImportTheme',$f)
  $ndsDefault='FFFFFF FFFFFF 00FF00 FF0000 FFFF00 FFFFFF AAAAAA 222222 AAAAAA 222222 000000 FFC631 7DB6FF DBDBDB 1 1 0 0 0 1'
  $isNds=$gen -in 4,5
  if($import.Invoke($p,@($ndsDefault)) -ne $isNds){throw "NDS format gate $code"}
  if($isNds){
   if($exchange.Invoke($p,@()) -ne $ndsDefault){throw "NDS default theme $code"}
   if(!$import.Invoke($p,@($ndsDefault.Substring(7))) -or $exchange.Invoke($p,@()) -ne $ndsDefault){throw "Legacy NDS theme $code"}
   $customCode=$ndsDefault.Replace('1 1 0 0 0 1','0 0 1 1 1 0')
   if(!$import.Invoke($p,@($customCode.ToLowerInvariant()))){throw "NDS custom theme $code"}
   $values=$t.GetMethod('ExportOptions',$f).Invoke($p,@())
   $t.GetMethod('LoadOptions',$f).Invoke($p,(,$beforeTheme))
   $t.GetMethod('LoadOptions',$f).Invoke($p,(,$values))
   if($exchange.Invoke($p,@()) -ne $customCode){throw "Lost theme values $code"}
   $preview=New-Object Drawing.Bitmap $p.Width,$p.Height
   try{
    $p.DrawToBitmap($preview,$p.ClientRectangle)
    if($preview.GetPixel(0,100).ToArgb() -ne [Drawing.Color]::Black.ToArgb()){throw "Black background $code"}
   }finally{$preview.Dispose()}
  }
  if(!$import.Invoke($p,@($baseline)) -or $themeMethod.Invoke($p,@()) -ne $baseline){throw "GBA import $code"}
  $unchanged=$exchange.Invoke($p,@())
  foreach($bad in 'bad',($baseline+' 1'),('XX'+$baseline.Substring(2)),($ndsDefault+'2')){
   if($import.Invoke($p,@($bad)) -or $exchange.Invoke($p,@()) -ne $unchanged){throw "Invalid theme accepted $code"}
  }
  $t.GetMethod('LoadOptions',$f).Invoke($p,(,$beforeTheme))
  foreach($tab in 0,1,2,3){
   $show.Invoke($p,@([int]$tab))
   $pane=$t.GetField('optionsPanel',$f).GetValue($p)
   if(!$pane -or $pane.Controls.Count -ne 7){throw "$code options layout"}
   if($tab -eq 2){
    $selector=@($pane.Controls[0].Controls | Where-Object {$_ -is [Windows.Forms.ComboBox]})[0]
    $presets=Get-Content assets/ironmon/themes.txt
    if($selector.Items.Count -ne 16){throw "Theme count $code"}
    for($i=0;$i -lt 14;$i++){
     $selector.SelectedIndex=$i+2
     if(($selector.SelectedItem+'|'+$themeMethod.Invoke($p,@())) -ne $presets[$i]){throw "Theme $code $i $($selector.SelectedItem) $($themeMethod.Invoke($p,@()))"}
    }
    $selector.SelectedIndex=0
    if($themeMethod.Invoke($p,@()) -ne $baseline){throw "Custom theme $code"}
    $selector.SelectedIndex=3
   }
   $t.GetField('iconSet',$f).SetValue($p,5)
   $click.Invoke($pane.Controls[1],@([EventArgs]::Empty))
   if($t.GetField('iconSet',$f).GetValue($p) -ne 0){throw 'Cancel did not restore settings'}
  }
  if($themeMethod.Invoke($p,@()) -ne $baseline){throw "Theme cancel $code"}
  $show.Invoke($p,@(2))
  $pane=$t.GetField('optionsPanel',$f).GetValue($p)
  $selector=@($pane.Controls[0].Controls | Where-Object {$_ -is [Windows.Forms.ComboBox]})[0]
  $selector.SelectedIndex=4
  $savedTheme=$themeMethod.Invoke($p,@())
  $follow=$pane.Controls[0].Controls['autoPartyTheme']
  if($gen -in 4,5){
   if(!$follow){throw "Missing lead theme $code"}
   $follow.Checked=$true
  }elseif($follow){throw "Unexpected lead theme $code"}
  $t.GetField('iconSet',$f).SetValue($p,5)
  $click.Invoke($pane.Controls[2],@([EventArgs]::Empty))
  $other=[Activator]::CreateInstance($t,@($code))
  try{
   if($t.GetField('iconSet',$f).GetValue($other) -ne 5){throw 'settings missing'}
   if($t.GetField('autoPartyTheme',$f).GetValue($other) -ne ($gen -in 4,5)){throw "Lead theme save $code"}
   if($themeMethod.Invoke($other,@()) -ne $savedTheme){throw "Theme save $code"}
  }finally{$other.Dispose()}
  $show.Invoke($p,@(2))
  $pane=$t.GetField('optionsPanel',$f).GetValue($p)
  $click.Invoke($pane.Controls[0].Controls['resetColors'],@([EventArgs]::Empty))
  $click.Invoke($pane.Controls[2],@([EventArgs]::Empty))
  $image=New-Object Drawing.Bitmap(64,64)
  $graphics=[Drawing.Graphics]::FromImage($image)
  try{
   if($code -match '^(AX|BP)'){
    $t.GetField('iconSet',$f).SetValue($p,7)
    $pal=$t.GetMethod('DrawPal',$f)
    $member=[long[]]::new(33)
    $member[1]=123
    $member[10]=10
    $dir=$t.GetMethod('WalkRow',$flags)
    $row=0
    foreach($key in 128,144,16,80,64,96,32,160){
     if($dir.Invoke($null,@($key)) -ne $row){throw "Pal direction $key"}
     $row++
    }
    foreach($state in 0,1,2,3){
     $member[32]=if($state -eq 2){1}else{0}
     $member[10]=if($state -eq 3){0}else{10}
     $t.GetField('palKeys',$f).SetValue($p,[int](16*($state -eq 1)))
     if(!$pal.Invoke($p,@($graphics,1,0,0,40,$member))){throw "Pal state $state"}
     if(!$t.GetField('sprites',$f).GetValue($p).ContainsKey([int](20001+1000*$state))){throw "Pal frame $state"}
    }
    if($t.GetField('palSheets',$f).GetValue($p).Count -ne 1222){throw 'Missing animation sheets'}
   }
   foreach($style in 1,2,3,4,5,6){
    $t.GetField('iconSet',$f).SetValue($p,[int]$style)
    if(!$t.GetMethod('DrawPortrait',$f).Invoke($p,@($graphics,1,0,0,40,$true))){throw "portrait $style"}
   }
   if($code -in 'IRBJ','CPUJ','A2AJ','BPEJ','BPRJ','BPGJ'){
    $t.GetField('iconSet',$f).SetValue($p,5)
    $illustration=$t.GetMethod('Sprite',$f)
    $cache=$t.GetField('sprites',$f).GetValue($p)
    $deoxysSlot=if($code -match '^BP'){410}else{386}
    $deoxysForm=if($code -eq 'BPEJ'){3}elseif($code -eq 'BPGJ'){2}else{1}
    $deoxysMon=New-Object long[] 34
    $deoxysMon[0]=$deoxysSlot
    $deoxysMon[33]=$deoxysForm
    foreach($rare in $true,$false){
     $illustration.Invoke($p,@($graphics,$deoxysSlot,0,0,40,$rare,$deoxysMon.PSObject.BaseObject,0))
     $sheetKey=12352+$deoxysForm+$(if($rare){200000}else{100000})
     if(!$cache.ContainsKey([int]$sheetKey)){throw "Alternate portrait $code $rare"}
    }
   }
   if($code -eq 'A2AJ' -and $t.GetMethod('DrawPortrait',$f).Invoke($p,@($graphics,807,0,0,40,$false))){throw 'unexpected portrait'}
  }finally{$graphics.Dispose();$image.Dispose()}
  if($code -match '^(AX|BP)'){
   $p.Width=328
   $left='1 123 5 0 20 10 10 10 10 10 20 0 1 10 0 0 0 0 0 0'
   $right=$left.Replace('123','456')
   $layout=if($code -match '^BP[RG]'){89}else{17}
   $battleRow=$left+' '+('0 '*12)+'6 6 6 6 6 6 6 0'
   $battleRows=[string[]]@('','42',$battleRow,'-','-','-','-','-',$battleRow.Replace('123','456'),'0 0','active3 0 123 9 10 0 26','active3 6 456 13 14 0')
   $confusionRows=$battleRows.Clone()
   $confusionRows[3]=$battleRow.Replace('123','789')
   $confusionRows[9]='0 0 3 140 1 0 141 1 0 19 1 -8'
   $confusionRows=[string[]]($confusionRows+@('double 1 -','active3 1 789 9 10 0 26','bag 40 1','field-status 0 0 3 0 0 0'))
   $filterItems=$t.GetMethod('FilterBag',$f)
   foreach($case in @(@('3 0 0 0',0),@('0 3 0 0',-1),@('0 0 4 0',1),@('0 0 0 0',-1),@('2 0 0 0',0),@('2',-1),@('3 0 0 0',-1))){
    $confusionRows[15]="field-status 0 0 $($case[0])"
    if($case[1] -eq -1 -and $case[0] -eq '3 0 0 0'){$confusionRows[10]='active3 0 999 9 10 0 26'}
    $p.UpdateTeam($confusionRows,$null)
    $combatants=$t.GetField('slots',$f).GetValue($p)
    foreach($at in 3,6,9,12){
     $filterItems.Invoke($p,@($(if($at -eq 12){4}else{2})))
     foreach($member in 0,1,6){
      if($helpBag.Invoke($p,@($at,$combatants[$member].PSObject.BaseObject)) -ne ($case[1] -eq $member)){throw "Confusion bag $code $case $member $at"}
     }
    }
   }
   $confusionRows[10]=$battleRows[10]
   $confusionRows[15]='field-status 0 0 3 0 0 0'
   $confusionRows[14]='bag 39 1'
   $confusionRows[2]=$battleRow -replace ' 0$',' 2'
   $p.UpdateTeam($confusionRows,$null)
   $allyNow=$t.GetField('slots',$f).GetValue($p)[0]
   if(!$helpBag.Invoke($p,@(12,$allyNow.PSObject.BaseObject))){throw "Sleep flute $code"}
   $filterItems.Invoke($p,@(2))
   if(!$helpBag.Invoke($p,@(3,$allyNow.PSObject.BaseObject))){throw "Confusion and sleep $code"}
   $confusionRows[8]='-'
   $p.UpdateTeam($confusionRows,$null)
   $allyNow=$t.GetField('slots',$f).GetValue($p)[0]
   if($helpBag.Invoke($p,@(3,$allyNow.PSObject.BaseObject))){throw "Confusion after exit $code"}
   $filterItems.Invoke($p,@(0))
   $saltRows=$battleRows.Clone()
   $saltRows[8]=$saltRows[8] -replace ' 0$',' 64'
   foreach($sub in 0,1,0){
    $saltRows[11]="active3 6 456 13 14 $sub 26"
    $p.UpdateTeam($saltRows,$null)
    $attacker=$t.GetField('slots',$f).GetValue($p)[0]
    $expectedPower=if($sub){'60'}else{'120'}
    if($power.Invoke($p,@(265,$attacker.PSObject.BaseObject,0,'60')) -ne $expectedPower){throw "GBA substitute $code $sub"}
   }
   $meta3=$t.GetMethod('MemberData',$f)
   $mons3=$t.GetField('slots',$f).GetValue($p)
   $p.UpdateTeam($battleRows,$null)
   if($meta3.Invoke($p,(,$mons3[0]))[2] -ne 9 -or $meta3.Invoke($p,(,$mons3[6]))[3] -ne 14){throw "GBA battle types $code"}
   if($meta3.Invoke($p,(,$mons3[0]))[4] -ne 26 -or $mons3[0][11] -ne 0){throw "GBA temporary ability $code"}
   $battleRows[11]='active3 6 456 9 10 0 26 2 31 32 33 34 35 85 5 0 0 0 0 0 0'
   $p.UpdateTeam($battleRows,$null)
   $trans3=$meta3.Invoke($p,(,$mons3[6]))
   if($trans3[0] -ne 2 -or $trans3[4] -ne 26 -or $mons3[6][0] -ne 1 -or $mons3[6][5] -ne 31 -or $mons3[6][12] -ne 85){throw "GBA transform $code"}
   $record3=$t.GetField('records',$f).GetValue($p)[($t.GetField('records',$f).GetValue($p).Keys -like '1-000001C8-*')[0]]
   if(!$record3 -or $record3[12] -eq 85){throw "GBA transform persistence $code"}
   $battleRows[11]='active3 6 456 13 14 0'
   $battleRows[10]='active3 0 123 9 10 0 255'
   $p.UpdateTeam($battleRows,$null)
   if($meta3.Invoke($p,(,$mons3[0]))[4] -ne 65){throw "GBA invalid ability $code"}
   $battleRows[10]='active3 0 999 9 10 0 26'
   $p.UpdateTeam($battleRows,$null)
   if($meta3.Invoke($p,(,$mons3[0]))[2] -ne 11 -or $meta3.Invoke($p,(,$mons3[0]))[4] -ne 65){throw "GBA stale type $code"}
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
   $trainerId=if($fr){414}else{265}
   $partyLine="trainer-party $trainerId 0"
   $slotTable=$t.GetField('stats',$f).GetValue($p)
   foreach($member in $teams[$trainerId]){
    $slot=1
    while($slot -le $slotTable.Count -and !$slotTable[$slot-1].StartsWith("$($member[1]) ")){$slot++}
    if($slot -gt $slotTable.Count){throw "Trainer slot $code"}
    $partyLine+=" $slot $($member[2])"
   }
   $trainerRows=[string[]]($walking+$partyLine)
   $trainerRows[8]=$right.Replace("1 456 5 ","74 456 12 ")
   $trainerRows[9]='0 0'
   $p.UpdateTeam($trainerRows,$null)
   $t.GetField('pick',$f).SetValue($p,6)
   $t.GetField('page',$f).SetValue($p,[Enum]::Parse($t.GetField('page',$f).FieldType,'Home'))
   if($t.GetMethod('Hit',$f).Invoke($p,@(15,119)) -ne 78){throw "Trainer opener $code"}
   $openerPic=New-Object Drawing.Bitmap 328,234
   try{
    $p.DrawToBitmap($openerPic,$p.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$openerPic.Save((Join-Path $env:PRP_PREVIEW_DIR "opener-$code.png"))}
   }finally{$openerPic.Dispose()}
   & $pressPanel 31 119
   $openedTrainer=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$openedTrainer -or !$openedTrainer.Controls.Find('TeamSpecies',$true).Length){throw "Open current trainer $code"}
   if($openedTrainer.Controls.Find('Member1',$true)[0].BackColor -ne [Drawing.Color]::FromArgb(63,66,78)){throw "GBA selected trainer member $code"}
   $statsTip=$t.GetField('tip',$f).GetValue($p)
   $statValues="trainer-stats $trainerId"+(" 121 92 75 133 96 104"*$teams[$trainerId].Count)
   $p.UpdateTeam([string[]]($trainerRows+@($statValues)),$null)
   foreach($anchor in 'Member1','MemberIV'){
    $shown=$statsTip.GetToolTip($openedTrainer.Controls.Find($anchor,$true)[0])
    if(!$shown.Contains('HP 121') -or !$shown.EndsWith(' 104')){throw "GBA trainer stats $code $shown"}
   }
   & $checkTeamGear $p $openedTrainer $trainerRows $teams[$trainerId][1] 'foe-slots 1 -1'
   $openedTrainer.Dispose()
   $p.UpdateTeam($trainerRows,$null)
   $postBattle=[string[]]$walking.Clone()
   $postBattle[0]='1000 0'
   $p.UpdateTeam($postBattle,$null)
   $t.GetField('pick',$f).SetValue($p,0)
   $trainerFooter=$t.GetProperty('TrainerSummaryView',$f)
   if(!$trainerFooter.GetValue($p) -or $t.GetMethod('Hit',$f).Invoke($p,@(115,220)) -ne 607){throw "Trainer summary $code"}
   $progressText=$t.GetMethod('TrainerSummaryText',$f).Invoke($p,@())
   if($progressText -notmatch ' 0/'){throw "Unconfirmed win $progressText $code"}
   $oldPanelWidth=$p.Width
   $p.Width=300
   $postImage=[Drawing.Bitmap]::new($p.Width,$p.Height)
   try{
    $p.DrawToBitmap($postImage,$p.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$postImage.Save("$env:PRP_PREVIEW_DIR/trainer-end-$code.png")}
    $savedBadges=@{}
    foreach($field in 'badgeLayout','mask','badgeStyle'){$savedBadges[$field]=$t.GetField($field,$f).GetValue($p)}
    try{
     $t.GetField('mask',$f).SetValue($p,255)
     $t.GetField('badgeStyle',$f).SetValue($p,0)
     foreach($pos in 0..3){
      $t.GetField('badgeLayout',$f).SetValue($p,$pos)
      $bounds3=$t.GetMethod('BadgeBody',$f).Invoke($p,(,$null))
      if($bounds3.Bottom -gt 214){throw "Badges cover trainer progress $code $pos"}
      foreach($x3 in 5,150,295){
       if($t.GetMethod('Hit',$f).Invoke($p,@($x3,220)) -ne 607){throw "Trainer footer link $code $pos $x3"}
      }
      $p.DrawToBitmap($postImage,$p.ClientRectangle)
      if($env:PRP_PREVIEW_DIR -and $code -eq 'BPEJ'){$postImage.Save("$env:PRP_PREVIEW_DIR/post-badge-$pos.png")}
     }
    }finally{
     foreach($field in $savedBadges.Keys){$t.GetField($field,$f).SetValue($p,$savedBadges[$field])}
    }
   }finally{$postImage.Dispose();$p.Width=$oldPanelWidth}
   & $pressPanel 115 220
   $postDex=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$postDex){throw "Trainer summary jump $code"}
   $postMethod=$postDex.Controls.Find('RouteMethod',$true)
   if($postMethod.Length -and $postMethod[0].SelectedIndex -ne ($postMethod[0].Items.Count-1)){throw "Trainer filter $code"}
   $postDex.Dispose()
   $postToggle=$t.GetField('showTrainerSummary',$f)
   $postToggle.SetValue($p,$false)
   $disabledSummary=$t.GetMethod('ExportOptions',$f).Invoke($p,@())
   $postToggle.SetValue($p,$true)
   $t.GetMethod('LoadOptions',$f).Invoke($p,(,$disabledSummary))
   if($trainerFooter.GetValue($p)){throw "Trainer summary disabled $code"}
   $postToggle.SetValue($p,$true)
   $postBattle[0]='1299 0'
   $p.UpdateTeam($postBattle,$null)
   if(!$trainerFooter.GetValue($p)){throw "Early summary timeout $code"}
   $postBattle[0]='1300 0'
   $p.UpdateTeam($postBattle,$null)
   if($trainerFooter.GetValue($p)){throw "Late summary timeout $code"}
   $p.UpdateTeam($trainerRows,$null)
   $postBattle[0]='1400 0'
   $p.UpdateTeam($postBattle,$null)
   $postBattle[0]='1399 0'
   $p.UpdateTeam($postBattle,$null)
   if($trainerFooter.GetValue($p)){throw "Rewind summary $code"}
   $p.UpdateTeam([string[]]$trainerRows[0..11],$null)
   $postBattle[0]='1600 0'
   $p.UpdateTeam($postBattle,$null)
   if($trainerFooter.GetValue($p)){throw "Wild summary $code"}
   $p.UpdateTeam($walking,$null)
   if($t.GetField('opposingTrainer',$f).GetValue($p)){throw "Stale trainer $code"}
   $hide=$t.GetField('hideUnbeaten',$f)
   $hide.SetValue($p,$true)
   $savedOptions=$t.GetMethod('ExportOptions',$f).Invoke($p,@())
   $hide.SetValue($p,$false)
   $t.GetMethod('LoadOptions',$f).Invoke($p,(,$savedOptions))
   if(!$hide.GetValue($p)){throw "Trainer visibility options $code"}
   $leaderId=if($fr){414}else{265}
   $leaderRoute=$routes | Where-Object {
    $rows=$_.GetType().GetField('entries',$f).GetValue($_)
    @($rows | Where-Object {$_[0] -eq 'T' -and $_[2] -eq "$leaderId"}).Count -gt 0
   } | Select-Object -First 1
   $memberName=$t.GetField('species',$f).GetValue($p)[$teams[$leaderId][1][1]-1]
   $matcher=$t.GetMethod('RouteMatches',$f)
   $open.Invoke($p,@('T',$leaderId))
   $hiddenHost=$t.GetField('dexPanel',$f).GetValue($p)
   $hiddenBody=$hiddenHost.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
   if($hiddenBody.Controls['TeamSpecies'] -or $hiddenBody.Controls['TeamMove0'] -or $matcher.Invoke($p,@($leaderRoute.PSObject.BaseObject,$memberName))){throw "Team leaked $code"}
   $hiddenPic=New-Object Drawing.Bitmap 328,234
   try{
    $p.DrawToBitmap($hiddenPic,$p.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$hiddenPic.Save((Join-Path $env:PRP_PREVIEW_DIR "hidden-$code.png"))}
   }finally{$hiddenPic.Dispose()}
   if($code -eq 'BPEJ'){
    $snapshot='trainer-party 265 2 74 12 74 12 320 15'
    $p.UpdateTeam([string[]]($walking+$snapshot),$null)
    if(!$hiddenBody.Controls['TeamSpecies'] -or !$hiddenBody.Controls['Member0'].Image -or $hiddenBody.Controls['Member1'].Image -or !$hiddenBody.Controls['Member2'].Image){throw 'Fainted duplicate slots'}
    $p.UpdateTeam([string[]]($walking+$snapshot.Replace('265 2','265 4')),$null)
    if(!$hiddenBody.Controls['Member1'].Image -or $hiddenBody.Controls['Member2'].Image){throw 'Fainted slot rollback'}
    foreach($bad in @($snapshot.Replace('320 15','320 14'),$snapshot.Replace('320 15','74 15'),$snapshot.Replace('265 2','265 8'),'trainer-party 265 2 74 12','')){
     $p.UpdateTeam([string[]]($walking+$snapshot),$null)
     $p.UpdateTeam([string[]]($walking+$bad),$null)
     if($hiddenBody.Controls['TeamSpecies']){throw "Stale fainted slot $bad"}
    }
   }
   $bits[$leaderId -shr 3]=1 -shl ($leaderId%8)
   $walking[11]='trainers '+[BitConverter]::ToString($bits).Replace('-','')
   $p.UpdateTeam($walking,$null)
   if(!$hiddenBody.Controls['TeamSpecies'] -or !$matcher.Invoke($p,@($leaderRoute.PSObject.BaseObject,$memberName))){throw "Team not revealed $code"}
   $walking[11]='trainers FZ'
   $p.UpdateTeam($walking,$null)
   if($hiddenBody.Controls['TeamSpecies']){throw "Stale reveal $code"}
   $hiddenHost.Dispose()
   $hide.SetValue($p,$false)
   $bits[$leaderId -shr 3]=0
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
   $t.GetMethod('OpenFilteredDex',$f).Invoke($p,@('R',$ix,'@trainers'))
   $areaPanel=$t.GetField('dexPanel',$f).GetValue($p)
   $areaMethods=$areaPanel.Controls.Find('RouteMethod',$true)
   if($areaMethods.Length -and $areaMethods[0].SelectedIndex -ne ($areaMethods[0].Items.Count-1)){throw "Area trainer filter $code"}
   $areaPanel.Dispose()
   $rosterTotal=0
   $rosterWon=0
   $localIds=@{}
   foreach($entry in $here.GetType().GetField('entries',$f).GetValue($here)){
    if($entry[0] -ne 'T' -or $entry[7] -ne '1' -or $localIds.ContainsKey($entry[2])){continue}
    $localIds[$entry[2]]=$true
    $people=$teams[[int]$entry[2]].Count
    $rosterTotal+=$people
    if($t.GetMethod('Defeated',$f).Invoke($p,(,$entry.PSObject.BaseObject))){$rosterWon+=$people}
   }
   $rosterProgress=$t.GetMethod('TrainerRosterProgress',$f).Invoke($p,@($here))
   if($rosterTotal -le $localIds.Count -or $rosterProgress -ne "$rosterWon/$rosterTotal"){throw "Trainer roster $code $rosterProgress expected $rosterWon/$rosterTotal"}
   $open.Invoke($p,@('R',[int]$ix))
   $t.GetField('dexPanel',$f).GetValue($p).Dispose()
   $walking[11]='trainers FZ'
   $p.UpdateTeam($walking,$null)
   if($null -ne $t.GetField('trainerBits',$f).GetValue($p)){throw "invalid flags $code"}
   $quickRoute=$t.GetMethod('QuickRoute',$f)
   $routeField=$t.GetField('currentRoute',$f)
   $townLayout=if($fr){78}else{10}
   $safariLayout=if($fr){147}elseif($code -eq 'BPEJ'){395}else{242}
   foreach($scenario in @(@($townLayout,12,1),@($townLayout,13,0),@($safariLayout,50,1))){
    $walking[10]="layout $($scenario[0])"
    $p.UpdateTeam($walking,$null)
    $hereIndex=$routeField.GetValue($p)
    $quickRoute.Invoke($p,@($scenario[1]))
    $routeHost=$t.GetField('dexPanel',$f).GetValue($p)
    $links=$routeHost.Controls.Find('NextRouteGroup',$true)
    if($links.Count -ne $scenario[2]){throw "Quick route group $code $scenario"}
    if($links.Count){
     $method=$routeHost.Controls.Find('RouteMethod',$true)[0]
     if(!$method -or $method.SelectedIndex -lt 1){throw "Quick walking $code $scenario"}
     $walkIndex=$method.SelectedIndex
     $click.Invoke($routeHost.Controls.Find('NextMethod',$true)[0],@([EventArgs]::Empty))
     $click.Invoke($routeHost.Controls.Find('PreviousMethod',$true)[0],@([EventArgs]::Empty))
     if($routeHost.Controls.Find('RouteMethod',$true)[0].SelectedIndex -ne $walkIndex){throw "Method wrap $code"}
     $links=$routeHost.Controls.Find('NextRouteGroup',$true)
     $click.Invoke($links[0],@([EventArgs]::Empty))
     if(!$links[0].IsDisposed -or $routeField.GetValue($p) -ne $hereIndex){throw "Quick route changed location $code"}
    }
    $routeHost.Dispose()
   }
   $missingRoute=$walking.Clone()
   $missingRoute[10]='layout 0'
   Test-LiveRouteIndex $walking $missingRoute
   $walking[10]='layout 0'
   $p.UpdateTeam($walking,$null)
   if($t.GetField('currentRoute',$f).GetValue($p) -ne 0){throw 'stale route'}
   $staged=$left+' 0 0 5 0 0 0 0 0 0 123 255 210 12 0 5 7 4 6 11'
   $battle=[string[]]@('','42',$staged,'-','-','-','-','-',$staged,'0 0')
   $p.UpdateTeam($battle,$null)
   $hit=$t.GetMethod('Hit',$f)
   if($hit.Invoke($p,@(238,52)) -ne 60 -or $hit.Invoke($p,@(238,107)) -ne 64 -or $hit.Invoke($p,@(240,221)) -ne 29){throw "battle stages $code"}
   $statPick=$t.GetField('pick',$f)
   $statHide=$t.GetField('hideValues',$f)
   $statExpanded=$t.GetField('statsOpen',$f)
   $beforeStatPick=$statPick.GetValue($p);$beforeHide=$statHide.GetValue($p)
   try{
    $statPick.SetValue($p,6)
    foreach($hiddenIV in $true,$false){
     $statHide.SetValue($p,$hiddenIV)
     $ivHit=if($hiddenIV){-1}else{9}
     foreach($rowMark in 0..5){
      $markY=42+14*$rowMark
      $markX=$p.Width-32
      $expectedMark=if($hiddenIV){610+$rowMark}else{9}
      if($hit.Invoke($p,@($markX,$markY)) -ne $expectedMark){throw "GBA marking area $code $hiddenIV $rowMark"}
      if($hiddenIV){& $pressPanel $markX $markY}
     }
     if($hiddenIV){
      if($env:PRP_PREVIEW_DIR){
       $markBitmap=[Drawing.Bitmap]::new($p.Width,$p.Height)
       try{$p.DrawToBitmap($markBitmap,$p.ClientRectangle);$markBitmap.Save("$env:PRP_PREVIEW_DIR/mark-$code.png")}finally{$markBitmap.Dispose()}
      }
      foreach($rowMark in 0..5){foreach($repeatMark in 1..3){& $pressPanel ($p.Width-32) (42+14*$rowMark)}}
     }
     if($hit.Invoke($p,@(($p.Width-55),42)) -ne 19 -or $hit.Invoke($p,@(($p.Width-54),42)) -ne $ivHit){throw "Stat and IV boundary $code $hiddenIV"}
     foreach($xy in @(@(($p.Width-65),42),@(($p.Width-109),54))){
      & $pressPanel $xy[0] $xy[1]
      $statDex=$t.GetField('dexPanel',$f).GetValue($p)
      if(!$statDex -or $statDex.Controls.Find('DexTitle',$true)[0].Text -notmatch '#001'){throw "Opponent stat link $code $hiddenIV"}
      $t.GetField('dexBack',$f).GetValue($p).Invoke()
      if($statPick.GetValue($p) -ne 6){throw "Opponent stat return $code"}
     }
    }
    & $pressPanel ($p.Width-36) 42
    if(!$statExpanded.GetValue($p)){throw "Opponent IV column $code"}
    & $pressPanel ($p.Width-65) 42
    if($statExpanded.GetValue($p)){throw "Opponent IV close $code"}
    $statPick.SetValue($p,0)
    if($hit.Invoke($p,@(($p.Width-65),42)) -ne 9){throw "Ally stats $code"}
   }finally{
    $statPick.SetValue($p,$beforeStatPick);$statHide.SetValue($p,$beforeHide)
   }
   $rotate=$t.GetMethod('AdvanceBattleStat',$f)
   $stat=$t.GetProperty('ActiveBattleStat',$f)
   foreach($index in @(0,1,2,3,4,-1)){
    $rotate.Invoke($p,@())
    if($stat.GetValue($p) -ne $index){throw "Battle rotation $code $index"}
   }
   $p.UpdateTeam([string[]]($battle+@('attack 33 12')),$null)
   1..6|ForEach-Object {$rotate.Invoke($p,@())}
   if($hit.Invoke($p,@(15,221)) -ne 75){throw "Damage link $code"}
   $p.UpdateTeam([string[]]($battle+@('attack 0 12')),$null)
   if($hit.Invoke($p,@(15,221)) -ne 29){throw "Double damage $code"}
   $p.UpdateTeam($battle,$null)
   if($t.GetProperty('DamageView',$f).GetValue($p)){throw "Stale damage $code"}
   $effects=$t.GetField('fieldEffects',$f).GetValue($p)
   $caption=$t.GetField('weatherCaption',$f)
   $weatherMove=$t.GetMethod('MoveType',$f)
   $acc=$t.GetMethod('MoveAccuracy',$f)
   $team=$t.GetField('slots',$f).GetValue($p)
   foreach($pair in @(@(5,10),@(24,5),@(96,9),@(128,14),@(0,0))){
    $p.UpdateTeam([string[]]($battle+@("field-status $($pair[0]) 4 0 0")),$null)
    $expectedPower=if($pair[0]){'100'}else{'50'}
    if($weatherMove.Invoke($p,@(311,$team[0].PSObject.BaseObject)) -ne $pair[1] -or $power.Invoke($p,@(311,$team[0].PSObject.BaseObject,0,'50')) -ne $expectedPower){throw "Weather Ball $code $pair"}
     CheckWeatherAccuracy $p $team[0].PSObject.BaseObject $pair[1] @(87,59)
   }
   $noFoe=[string[]]($battle+@('field-status 32 4 1 1'))
   $rightRow=$noFoe[8]
   $noFoe[8]='-'
   $p.UpdateTeam([string[]]($noFoe+@("double -1 $rightRow")),$null)
   if(!$t.GetField('hasWeather',$f).GetValue($p) -or $t.GetProperty('FirstFoe',$f).GetValue($p,$null) -ne 7){throw "Missing right-side weather $code"}
   $t.GetField('fieldPage',$f).SetValue($p,1)
   $p.UpdateTeam($noFoe,$null)
   if($t.GetField('weatherCaption',$f).GetValue($p) -or $t.GetField('fieldEffects',$f).GetValue($p).Count -or !$team[0]){throw "Orphaned field $code"}
   foreach($suppress in 13,76){
    $p.UpdateTeam([string[]](@('','42',$battleRow,'-','-','-','-','-',$battleRow,'0 0','field-status 1 4 0 0',"active3 6 123 9 10 0 $suppress")),$null)
    if($weatherMove.Invoke($p,@(311,$team[0].PSObject.BaseObject)) -ne 0 -or $power.Invoke($p,@(311,$team[0].PSObject.BaseObject,0,'50')) -ne '50'){throw "Weather suppression $code $suppress"}
     CheckWeatherAccuracy $p $team[0].PSObject.BaseObject 0 @(87)
   }
   $chart=$t.GetMethod('LiveMatchup',$f)
   foreach($reveal in 0,536870912,0){
    $p.UpdateTeam([string[]]($battle+@("double -1 $staged","field-status 0 0 0 0 0 $reveal")),$null)
    foreach($idx in 6,7){
     $identified=$idx -eq 7 -and $reveal
     foreach($atk in 0,1){
      $expected=if(!$identified){0}elseif($atk){0.5}else{1}
      if($chart.Invoke($p,@($atk,0,$team[$idx].PSObject.BaseObject,[int[]]@(0,0,7,3))) -ne $expected){throw "GBA Foresight $code $idx $atk $reveal"}
     }
    }
   }
   $p.UpdateTeam([string[]]($battle+@("double -1 $staged")),$null)
   if($weatherMove.Invoke($p,@(311,$team[0].PSObject.BaseObject)) -ne 0){throw "Stale weather $code"}
   $oldPick=$t.GetField('pick',$f).GetValue($p)
   $t.GetField('pick',$f).SetValue($p,0)
   $team[0][2]=40
   $team[6][2]=30
   $team[7][2]=41
   foreach($ohko in 12,32,90,329){
    if($acc.Invoke($p,@($ohko,$team[0].PSObject.BaseObject,'30')) -ne ('40/'+[char]215)){throw "OHKO $code $ohko"}
   }
   $t.GetField('pick',$f).SetValue($p,$oldPick)
   $p.UpdateTeam([string[]]($battle+@('field-status 32 4 1 0 0 2147483648')),$null)
   if($effects.Count -ne 2 -or $caption.GetValue($p) -notlike '*4*'){throw "Weather or effects $code"}
   $p.UpdateTeam([string[]]($battle+@('field-status 32 4 4294967295 0','side-status 4 2 0 0 0 0 0 3 5 1')),$null)
   $clickField=$t.GetMethod('OnMouseDown',$f)
   $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,240,221,0)))
   $lastPage=[int][Math]::Ceiling($effects.Count/6.0)
   if($lastPage -lt 2){throw 'Missing battle effects'}
   & $wheel $p -120
   if($t.GetField('fieldPage',$f).GetValue($p) -ne 1){throw "Field wheel $code"}
   & $wheel $p 120
   foreach($i in ((1..$lastPage)+@(0))){
    $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,($p.Width-80),45,0)))
    if($i -eq 1){
     $fieldHover=$t.GetMethod('OnMouseMove',$f)
     $fieldTip=$t.GetField('tip',$f).GetValue($p)
     $oldEffect=$effects[0]
     $fieldLinks=$t.GetField('fieldMoves',$f).GetValue($p)
     $oldMove=$fieldLinks[0]
     try{
      $effects[0]='Long field effect '+('ABCDE'*18)
      foreach($linked in $true,$false){
       if(!$linked){[void]$fieldLinks.Remove(0)}
       $fieldHover.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,20,70,0)))
       $hint=$fieldTip.GetToolTip($p)
       if(!$hint.StartsWith($effects[0]) -or $hint.Contains([Environment]::NewLine) -ne $linked){throw "Field tooltip $code $linked $hint"}
      }
     }finally{$effects[0]=$oldEffect;$fieldLinks[0]=$oldMove}
     if($hit.Invoke($p,@([int]($p.Width/2),218)) -ne 980){throw "Field scope button $code"}
     $scopeMenu=$t.GetMethod('ScopeMenu',$f).Invoke($p,@())
     try{
      if($scopeMenu.Items.Count -lt 4 -or !$scopeMenu.Items[0].Checked){throw "Field scope entries $code"}
      $seenRows=@()
      foreach($item in $scopeMenu.Items){
       if($item.Checked){continue}
       $item.PerformClick()
       $scope=$t.GetField('fieldScope',$f).GetValue($p)
       if($scope -lt 0 -or !$item.Text){throw "Empty field group $code"}
       $rowAt=$t.GetMethod('EffectRow',$f)
       for($k=0;$k -lt $effects.Count;$k++){
        $actualRow=$rowAt.Invoke($p,@($k))
        if($actualRow -lt 0){break}
        if($actualRow -in $seenRows){throw "Duplicated field row $code"}
        $seenRows+=$actualRow
        if($k -lt 6 -and $fieldLinks.ContainsKey($actualRow) -and $hit.Invoke($p,@(20,(70+23*$k))) -ne (1000+$fieldLinks[$actualRow])){throw "Filtered move link $code $scope $k"}
       }
      }
      if($seenRows.Count -ne $effects.Count){throw "Lost field rows $code"}
      $turnCaption=$t.GetProperty('TurnCaption',$f)
      foreach($turn in 1,2,256,257,0){
       $p.UpdateTeam([string[]]($battle+@('field-status 32 4 4294967295 0','side-status 4 2 0 0 0 0 0 3 5 1',"battle-turn $turn")),$null)
       $captionText=$turnCaption.GetValue($p)
       if($turn -in 1,2,256){if(!$captionText.EndsWith(" $turn")){throw "Turn change $code $turn"}}
       elseif($captionText){throw "Invalid turn $code $turn"}
      }
      $t.GetMethod('SelectScope',$f).Invoke($p,@(4))
      $p.UpdateTeam([string[]]($battle+@('field-status 32 3 4294967295 0','side-status 3 2 0 0 0 0 0 3 5 1','battle-turn 125')),$null)
      if($t.GetField('fieldScope',$f).GetValue($p) -ne 4){throw "Field scope lost on refresh $code"}
      if($env:PRP_PREVIEW_DIR){
       $scopeImage=[Drawing.Bitmap]::new($p.Width,234)
       try{$p.DrawToBitmap($scopeImage,$p.ClientRectangle);$scopeImage.Save("$env:PRP_PREVIEW_DIR/scope-$code.png")}finally{$scopeImage.Dispose()}
      }
      $p.UpdateTeam([string[]]($battle+@('field-status 32 2 4294967295 0')),$null)
      if($t.GetField('fieldScope',$f).GetValue($p) -ne -1){throw "Stale field scope $code"}
      $p.UpdateTeam([string[]]($battle+@('field-status 32 4 4294967295 0','side-status 4 2 0 0 0 0 0 3 5 1')),$null)
      $scopeMenu.Items[0].PerformClick()
     }finally{$scopeMenu.Dispose()}
     foreach($scopeTarget in 4,5){
      $tabRect=$t.GetMethod('ScopeBox',$f).Invoke($p,@($scopeTarget))
      $tabX=$tabRect.Left+8
      if($hit.Invoke($p,@($tabX,218)) -ne (981+$scopeTarget)){throw "Field tab $code $scopeTarget"}
      foreach($desired in $scopeTarget,-1){
       $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$tabX,218,0)))
       if($t.GetField('fieldScope',$f).GetValue($p) -ne $desired){throw "Toggle field tab $code $desired"}
      }
     }
     if($hit.Invoke($p,@(20,218)) -ne -1 -or $hit.Invoke($p,@(($p.Width-14),218)) -ne 42){throw "Field first page $code"}
     $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,($p.Width-14),218,0)))
     if($t.GetField('fieldPage',$f).GetValue($p) -ne 2 -or $hit.Invoke($p,@(20,218)) -ne 41){throw "Field next $code"}
     $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,20,218,0)))
     if($hit.Invoke($p,@(20,70)) -ne 1115 -or $hit.Invoke($p,@(20,116)) -ne 1191){throw "Side links $code"}
     $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,20,116,0)))
     $effectDex=$t.GetField('dexPanel',$f).GetValue($p)
     if(!$effectDex -or $effectDex.IsDisposed){throw "Side dex jump $code"}
     $effectDex.Dispose()
     if($effects[2] -notlike '*3*'){throw "Spikes $code"}
    }
    if($t.GetField('fieldPage',$f).GetValue($p) -ne $i){throw "Battle page $code $i"}
   }
   $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,100,90,0)))
   $sources=$t.GetField('fieldSources',$f).GetValue($p)
   $bound=[string[]]($battle+@('field-status 0 0 139264 0','wrapped-by 1 0'))
   $p.UpdateTeam($bound,$null)
   if($sources.Count -ne 2 -or $sources[0] -ne 6 -or $sources[1] -ne 6){throw "Field sources $code"}
   $t.GetField('page',$f).SetValue($p,[Enum]::Parse($t.GetField('page',$f).FieldType,'Battle'))
   $t.GetField('fieldPage',$f).SetValue($p,1)
   if($hit.Invoke($p,@(20,70)) -ne 2006){throw "Bound source link $code"}
   $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,20,70,0)))
   $sourceDex=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$sourceDex -or $sourceDex.IsDisposed){throw "Source dex jump $code"}
   $sourceDex.Dispose()
   $loafRows=$t.GetField('fieldAbilities',$f).GetValue($p)
   $loafBase=$battle+@("double -1 $battleRow",'field-status 0 0 0 0 0 0')
   $emptyVolatile='volatile '+('0 '*43)+'0'
   foreach($case in @(@(54,8,1),@(54,2,0),@(26,8,0),@(54,16,0),@(54,8,1))){
    $p.UpdateTeam([string[]]($loafBase+@("active3 7 123 0 0 0 $($case[0])","$emptyVolatile $($case[1])")),$null)
    if($loafRows.Count -ne $case[2]){throw "Truant slot $code $case"}
   }
   $t.GetField('page',$f).SetValue($p,[Enum]::Parse($t.GetField('page',$f).FieldType,'Battle'))
   $t.GetField('fieldPage',$f).SetValue($p,1)
   if($loafRows[0] -ne 54 -or $hit.Invoke($p,@(20,70)) -ne 2154){throw "Truant ability link $code"}
   $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,20,70,0)))
   $loafDex=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$loafDex -or $loafDex.IsDisposed){throw "Truant ability page $code"}
   $loafDex.Dispose()
   $sport='volatile '+('0 '*33)+'196608 '+('0 '*9)+'0'
   $p.UpdateTeam([string[]]($loafBase+@($sport)),$null)
   if($loafRows.Count -or $sources.Count -ne 2 -or $sources[0] -ne 7 -or $sources[1] -ne 7){throw "Sport sources $code"}
   $disabled='volatile 0 33 85 '+('0 '*18)+'0'
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0',$disabled)),$null)
   & $checkAffected 0 50 33
   & $checkAffected 1 227 85
   $fromFoe='volatile 13 0 0 0 0 0 0 0 0 0 1 '+('0 '*10)+'0'
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0',$fromFoe)),$null)
   $t.GetField('page',$f).SetValue($p,[Enum]::Parse($t.GetField('page',$f).FieldType,'Battle'))
   $t.GetField('fieldPage',$f).SetValue($p,1)
   if($hit.Invoke($p,@(20,70)) -ne 1073 -or $hit.Invoke($p,@(20,93)) -ne 1199 -or
      $hit.Invoke($p,@(($p.Width-30),70)) -ne 2006 -or $hit.Invoke($p,@(($p.Width-30),93)) -ne 2006){throw "Move and source links $code"}
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 139264 0','wrapped-by 255 0')),$null)
   if($sources.Count -ne 1 -or $sources.ContainsKey(0)){throw "Invalid bound source $code"}
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 196608 0')),$null)
   if($sources.Count){throw "Ambiguous source $code"}
   foreach($trap in '1 0','0 0','3 0','1','1 0'){
    $p.UpdateTeam([string[]]($battle+@('field-status 0 0 67108864 0',"escape-by $trap")),$null)
    if($sources.ContainsValue(6) -ne ($trap -eq '1 0')){throw "Escape link $code $trap"}
   }
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0','escape-by 1 0')),$null)
   if($sources.Count){throw "Stale escape link $code"}
   $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,100,90,0)))
   $links=$t.GetField('fieldMoves',$f).GetValue($p)
   $cast3=[string[]]@('','42',$battleRow,($battleRow -replace '^1 123 ','4 222 '),'-','-','-','-',$battleRow.Replace('123','456'),'0 0','active3 0 123 9 10 0 26','active3 6 456 13 14 0','field-status 0 0 0 0','delayed 0 0 0 2 1 0 3 0 248 0 0 0')
   $p.UpdateTeam($cast3,$null)
   $origins=$t.GetField('fieldOrigins',$f).GetValue($p)
   $originDex=$origins[0].GetType().GetField('dex',$f)
   if($origins.Count -ne 2 -or $originDex.GetValue($origins[0]) -ne 4 -or $originDex.GetValue($origins[1]) -ne 1){throw "Delayed cast $code $effects"}
   $cast3[9]='1 0'
   $cast3[10]='active3 1 222 9 10 0 26'
   $cast3[13]='delayed 0 0 0 1 1 0 2 0 248 0 0 0'
   $p.UpdateTeam($cast3,$null)
   $t.GetField('page',$f).SetValue($p,[Enum]::Parse($t.GetField('page',$f).FieldType,'Battle'))
   $t.GetField('fieldPage',$f).SetValue($p,1)
   if($hit.Invoke($p,@(20,93)) -ne 1248 -or $hit.Invoke($p,@(($p.Width-30),93)) -ne 3001){throw "Delayed links $code"}
   $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,($p.Width-30),93,0)))
   $originPanel=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$originPanel -or $originPanel.IsDisposed){throw "Delayed source page $code"}
   $originPanel.Dispose()
   $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,100,90,0)))
   if($originDex.GetValue($origins[1]) -ne 1){throw "Delayed switch $code $effects"}
   $p.UpdateTeam([string[]]$cast3[0..12],$null)
   $p.UpdateTeam($cast3,$null)
   if($origins.ContainsKey(1)){throw "Late cast assigned to replacement $code"}
   $delayed='delayed 0 0 0 1 4 0 2 0 248 0 0 0 0 0 0 0 0 0 3 2 353 0 0 1'
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0 0 0',$delayed)),$null)
   if(($links.Values -join ',') -ne '273,248,353,282' -or $effects[0] -notlike '*1*5*' -or $effects[2] -notlike '*3*'){throw "Delayed move $code"}
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0 0 0',($delayed -replace '3 2 353 0 0 1','0 2 353 0 0 0'))),$null)
   if($effects.Count -ne 2){throw "Expired move $code"}
   $summary=$t.GetProperty('FieldSummary',$f)
   $index=$t.GetProperty('SummaryIndex',$f)
   $p.UpdateTeam([string[]]($battle+@('field-status 32 4 1 1','side-status 4 2 1 3 1 2 1 3 2 1')),$null)
   $selected=$t.GetField('pick',$f).GetValue($p)
   $expected=if($selected -eq 6){11}else{10}
   if($index.GetValue($p) -ne $expected){throw "Personal effect priority $code"}
   $t.GetField('battleStat',$f).SetValue($p,5)
   $rotate.Invoke($p,@())
   if($hit.Invoke($p,@(20,221)) -ne 77){throw "Field footer $code"}
   $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,20,221,0)))
   if($t.GetField('fieldPage',$f).GetValue($p) -ne 2){throw "Field deep link $code"}
   $clickField.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,100,90,0)))
   $p.UpdateTeam([string[]]($battle+@('field-status 32 4 0 0','side-status 4 0 0 0 0 2 0 0 0 0')),$null)
   if($index.GetValue($p) -ne ($expected-10)){throw "Side effect priority $code"}
   $p.UpdateTeam([string[]]($battle+@('field-status 32 4 0 0')),$null)
   if($summary.GetValue($p) -ne $caption.GetValue($p)){throw "Weather summary $code"}
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0')),$null)
   if($summary.GetValue($p)){throw "Clear weather summary $code"}
   $terrainNames='Grass','Long Grass','Sand','Underwater','Water','Pond','Mountain','Cave','Building'
   foreach($areaId in 0,1,2,3,4,5,6,7,8,19,20,-1,255){
    $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0',"battle-terrain $areaId")),$null)
    if($areaId -ge 0 -and $areaId -le 19){
     if($effects.Count -ne 1 -or $effects[0] -ne ('Terrain: '+$terrainNames[[Math]::Min(8,$areaId)])){throw "Terrain $code $areaId"}
    }elseif($effects.Count){throw "Invalid terrain $code"}
    if($summary.GetValue($p)){throw "Terrain replaced status $code"}
   }
   $extraStatus='volatile '+('0 '*33)+'36 33 0 0 0 2 0 3 301 2 0'
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0 0 0',$extraStatus)),$null)
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0 0 0',$extraStatus,'battle-terrain 1')),$null)
   if($effects.Count -ne 6 -or $links.ContainsKey(0) -or $links[1] -ne 73){throw "Terrain move links $code"}
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0 0 0',$extraStatus)),$null)
   if($effects.Count -ne 5 -or $effects[1] -notlike '*3*' -or ($links.Values -join ',') -ne '73,195,50,301,269'){throw "Volatile effects $code"}
   $p.UpdateTeam([string[]]($battle+@('field-status 0 0 0 0 0 0','volatile 1')),$null)
   if($effects.Count -or $links.Count){throw "Stale volatile effects $code"}
   $p.UpdateTeam([string[]]($battle+@('field-status 96 4 0 0')),$null)
   if($effects.Count -or !$caption.GetValue($p) -or $caption.GetValue($p) -like '*4*'){throw "Permanent weather $code"}
   $p.UpdateTeam($battle,$null)
   if($caption.GetValue($p)){throw "Stale weather $code"}
   if($code -in 'BPEJ','BPRJ','AXVJ'){
    $p.UpdateTeam([string[]]($battle+@('stones 8')),$null)
    $stoneArgs=[object[]]@(25,(New-Object long[] 32).PSObject.BaseObject,$false)
    $null=$t.GetMethod('EvolutionBadge',$f).Invoke($p,$stoneArgs)
    if(!$stoneArgs[2]){throw "Thunder Stone $code"}
    $p.UpdateTeam($battle,$null)
    $null=$t.GetMethod('EvolutionBadge',$f).Invoke($p,$stoneArgs)
    if($stoneArgs[2]){throw "Stale Thunder Stone $code"}
   }
   $wild=[string[]]($battle+@('balls 0 2 5 30 0 4 0 0 0 12 0 1',('battle 123 1 20 25 6 0 12 3 4 4 0 0 1 0 01'+('00'*48))))
   & $checkWildLog $wild $battle $(if($fr){'layout 5'}else{'layout 3'})
   $p.UpdateTeam($wild,$null)
   if($hit.Invoke($p,@(200,219)) -ne 70 -or !$t.GetField('alreadyCaught',$f).GetValue($p)){throw "catch link $code"}
   $clickCatch=$t.GetMethod('OnMouseDown',$f)
   $routeWild=[string[]]($wild+@($(if($fr){'layout 89'}else{'layout 17'})))
   $p.UpdateTeam($routeWild,$null)
   $resolveWild=$t.GetMethod('WildRouteMethod',$f)
   $walkingDex=if($fr){16}else{265}
   $routeStats=$t.GetField('stats',$f).GetValue($p)
   $internalDex=1
   while($internalDex -le $routeStats.Length -and !$routeStats[$internalDex-1].StartsWith("$walkingDex ")){$internalDex++}
   $walkingRows=$routeWild.Clone()
   $walkingRows[8]=$staged.Replace('1 123 5 ',"$internalDex 123 3 ")
   $walkingRows[11]=$walkingRows[11].Replace('battle 123 1 ',"battle 123 $internalDex ")
   $p.UpdateTeam($walkingRows,$null)
   $rot=$t.GetField('battleStat',$f)
   $rot.SetValue($p,6)
   $advanceRoute=$t.GetMethod('AdvanceBattleStat',$f)
   $advanceRoute.Invoke($p,@())
   $progress=$t.GetMethod('BattleRouteProgress',$f).Invoke($p,@('Walking'))
   if($rot.GetValue($p) -ne 7 -or $progress -notmatch '^1/' -or $hit.Invoke($p,@(15,219)) -ne 608 -or $hit.Invoke($p,@(200,219)) -ne 70){throw "Route footer $code $progress $internalDex"}
   if($env:PRP_PREVIEW_DIR){
    $footBmp=[Drawing.Bitmap]::new($p.Width,$p.Height)
    try{$p.DrawToBitmap($footBmp,$p.ClientRectangle);$footBmp.Save("$env:PRP_PREVIEW_DIR/route-footer-$code.png")}finally{$footBmp.Dispose()}
   }
   & $pressPanel 15 219
   $openedRoute=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$openedRoute -or !$openedRoute.Controls.Find('RouteMethod',$true).Count){throw "Battle route jump $code"}
   foreach($display in 0,2,3,1){
    $displayButton=$openedRoute.Controls.Find("RouteDisplay$display",$true)[0]
    if(!$displayButton){throw "Missing route display $code $display"}
    $click.Invoke($displayButton,@([EventArgs]::Empty))
    $selected=$openedRoute.Controls.Find("RouteDisplay$display",$true)[0]
    $texts=@($selected.Parent.Controls | Where-Object {$_ -is [Windows.Forms.Button] -and ($_.Text.Length -gt 4 -or $_.Name -like 'RouteSpecies*')} | ForEach-Object {$_.Text})
    $sampleText=($texts -join ' ')
    if(($display -eq 0 -and !$sampleText.Contains('Lv.3    '+[char]215+'1')) -or
       ($display -eq 1 -and (!$sampleText.Contains('Lv.') -or $sampleText.Contains('%'))) -or
       ($display -eq 2 -and ($sampleText.Contains('Lv.') -or !$sampleText.Contains('%'))) -or
       ($display -eq 3 -and (!$sampleText.Contains('Lv.') -or !$sampleText.Contains('%')))){throw "Route mode $code $display $sampleText"}
    if($display -in 1,2){
     $tiles=@($selected.Parent.Controls | Where-Object {$_.Name -like 'RouteSpecies*'})
     if($tiles.Count -lt 2 -or $tiles[0].Right -gt $tiles[1].Left -or !$tiles[0].AccessibleName){throw "Route grid $code $display"}
    }
    if($env:PRP_PREVIEW_DIR -and $display -in 1,3){
     $routeBmp=[Drawing.Bitmap]::new($openedRoute.Width,$openedRoute.Height)
     try{$openedRoute.DrawToBitmap($routeBmp,$openedRoute.ClientRectangle);$routeBmp.Save("$env:PRP_PREVIEW_DIR/route-modes-$code-$display.png")}finally{$routeBmp.Dispose()}
    }
   }
   $click.Invoke($tiles[0],@([EventArgs]::Empty))
   if(!$openedRoute.Controls.Find('DexPortrait',$true).Count){throw "Route species link $code"}
   $openedRoute.Dispose()
   $reloadRoute=$t.GetMethod('SwitchLog',$f)
   $routeKey=[IO.Path]::GetFileNameWithoutExtension($t.GetField('recordFile',$f).GetValue($p))
   $reloadRoute.Invoke($p,@('0000EEEE'))
   if($t.GetMethod('BattleRouteProgress',$f).Invoke($p,@('Walking')) -notmatch '^0/'){throw "Route footer isolation $code"}
   $reloadRoute.Invoke($p,@($routeKey))
   if($t.GetMethod('BattleRouteProgress',$f).Invoke($p,@('Walking')) -ne $progress){throw "Route footer reload $code"}
   $advanceRoute.Invoke($p,@())
   if($rot.GetValue($p) -ne -1){throw "Route rotation $code"}
   $p.UpdateTeam($routeWild,$null)
   if($resolveWild.Invoke($p,@($walkingDex,3)) -ne 'Walking' -or
      $null -ne $resolveWild.Invoke($p,@($walkingDex,80)) -or
      $null -ne $resolveWild.Invoke($p,@(1,5))){throw "Wild method filter $code"}
   $lake=[string[]]($wild+@($(if($fr){'layout 78'}else{'layout 1'})))
   foreach($rod in 262,263,264,0){
    $report=if($rod){$lake+@("fishing-rod $rod")}else{$lake}
    $p.UpdateTeam([string[]]$report,$null)
    $expectedRod=if($rod -eq 262){'Old Rod'}elseif($rod -eq 263){'Good Rod'}else{$null}
    if($resolveWild.Invoke($p,@(129,10)) -ne $expectedRod){throw "Fishing route $code $rod"}
   }
   $p.UpdateTeam($routeWild,$null)
   if(!$fr){
    $fishSlot=1
    while($fishSlot -le $routeStats.Length -and !$routeStats[$fishSlot-1].StartsWith('349 ')){$fishSlot++}
    $fishRows=$wild.Clone()
    $fishRows[8]=$staged.Replace('1 123 5 ',"$fishSlot 87654 23 ")
    $fishRows[11]=$fishRows[11].Replace('battle 123 1 ',"battle 87654 $fishSlot ")
    $fishRows=[string[]]($fishRows+@('layout 35'))
    $p.UpdateTeam($fishRows,$null)
    if($resolveWild.Invoke($p,@(349,23))){throw "Assumed unknown rod $code"}
    $rods=@('Old Rod','Good Rod','Super Rod')
    foreach($n in 0,1,2,0){
     $p.UpdateTeam([string[]]($fishRows+@("fishing-rod $(262+$n)")),$null)
     $tile=$resolveWild.Invoke($p,@(349,23))
     if($tile -ne ($rods[$n]+' '+[char]183+' Feebas Tile') -or $resolveWild.Invoke($p,@(349,26))){throw "Tile method $code $tile"}
     if($t.GetMethod('BattleRouteProgress',$f).Invoke($p,@($tile)) -notmatch '^1/'){throw "Tile progress $code $tile"}
    }
    $t.GetMethod('WriteMarks',$f).Invoke($p,@())
    $reloadRoute.Invoke($p,@('0000EEEE'))
    $reloadRoute.Invoke($p,@($routeKey))
    $rodRecords=@($t.GetMethod('EntriesWithMarks',$f).Invoke($p,@())|Where-Object {$_ -match '^W\s+\w+\s+35\s+349\s+23\s+87654\s'})
    if($rodRecords.Count -ne 3){throw "Rod export $code $rodRecords"}
    foreach($r in $rods){
     $tile=$r+' '+[char]183+' Feebas Tile'
     if($t.GetMethod('BattleRouteProgress',$f).Invoke($p,@($tile)) -notmatch '^1/'){throw "Rod reload $code $tile"}
    }
    $p.UpdateTeam($routeWild,$null)
   }
   $rockMap=if($fr){151}else{27}
   $rockLevel=if($fr){40}else{10}
   $p.UpdateTeam([string[]]($wild+@("layout $rockMap",'wild-area RockSmash')),$null)
   if($resolveWild.Invoke($p,@(74,$rockLevel)) -ne 'RockSmash'){throw "Rock Smash route $code"}
   $p.UpdateTeam($routeWild,$null)
   $priorWildSlot=$statPick.GetValue($p)
   try{
    $statPick.SetValue($p,6)
    if($hit.Invoke($p,@(14,122)) -ne 17){throw "Wild route pin $code"}
    & $pressPanel 14 122
    $wildRouteHost=$t.GetField('dexPanel',$f).GetValue($p)
    if(!$wildRouteHost.Controls.Find('RouteMethod',$true).Count){throw "Wild route destination $code"}
    $wildRouteHost.Dispose()
    $p.UpdateTeam($wild,$null)
    if($hit.Invoke($p,@(14,122)) -eq 17){throw "Stale route pin $code"}
   }finally{$statPick.SetValue($p,$priorWildSlot)}
   $benchWild=$wild.Clone()
   $benchWild[3]=$left.Replace('1 123 ','1 456 ')
   $p.UpdateTeam($benchWild,$null)
   $oldCatchWidth=$p.Width
   $oldCatchPick=$t.GetField('pick',$f).GetValue($p)
   try{
    $t.GetField('pick',$f).SetValue($p,1)
    foreach($cw in 300,328,355){
     $p.Width=$cw
     if(!$t.GetProperty('CatchFooter',$f).GetValue($p) -or $t.GetProperty('BadgeView',$f).GetValue($p)){throw "Bench catch footer $code"}
     foreach($cx in 12,($cw-50)){
      if($hit.Invoke($p,@($cx,219)) -ne 70){throw "Bench catch link $code $cw"}
     }
     $benchPic=New-Object Drawing.Bitmap $cw,$p.Height
     try{$p.DrawToBitmap($benchPic,$p.ClientRectangle)}finally{$benchPic.Dispose()}
    }
    $benchEvent=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,12,219,0)
    $clickCatch.Invoke($p,(,$benchEvent))
    if($t.GetField('page',$f).GetValue($p).ToString() -ne 'Catch'){throw "Bench catch open $code"}
    $p.UpdateTeam($battle,$null)
    if($t.GetProperty('CatchFooter',$f).GetValue($p) -or $hit.Invoke($p,@(12,219)) -eq 70){throw "Stale bench catch $code"}
   }finally{
    $p.Width=$oldCatchWidth
    $t.GetField('pick',$f).SetValue($p,$oldCatchPick)
    $p.UpdateTeam($wild,$null)
   }
   foreach($point in @(@(200,219),@(200,60))){
    $evt=New-Object Windows.Forms.MouseEventArgs ([Windows.Forms.MouseButtons]::Left),1,$point[0],$point[1],0
    $clickCatch.Invoke($p,@($evt.PSObject.BaseObject))
   }
   if($t.GetField('hpAdjust',$f).GetValue($p) -ne -10 -or $t.GetField('catchState',$f).GetValue($p)[2] -ne 20){throw "HP preview $code"}
   $changed=$wild.Clone()
   $changed[-2]=$changed[-2].Replace('5 30','5 29')
   $p.UpdateTeam($changed,$null)
   if($t.GetField('hpAdjust',$f).GetValue($p) -ne -10){throw "inventory reset preview $code"}
   $probeCatch=$t.GetMethod('CatchPreview',$f)
   $previewClick={param($dx)
    $clickCatch.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,($p.Width-$dx),60,0)))
   }
   $originalWidth=$p.Width
   foreach($widthCase in 300,328,355){
    $p.Width=$widthCase
    & $previewClick 23
    $forecast=$probeCatch.Invoke($p,@())
    if($forecast[2] -ne 1 -or $t.GetField('catchState',$f).GetValue($p)[2] -ne 20){throw "Catch 1 HP $code $widthCase"}
    $p.UpdateTeam($wild,$null)
    if($probeCatch.Invoke($p,@())[2] -ne 1){throw "Inventory reset 1 HP $code"}
    & $previewClick 64
    if($probeCatch.Invoke($p,@())[2] -le 1){throw "Catch increase from 1 HP $code"}
    & $previewClick 103
    if($probeCatch.Invoke($p,@())[2] -ne 20){throw "Catch actual HP $code"}
   }
   $p.Width=$originalWidth
   & $previewClick 23
   $changed[-1]=$changed[-1].Replace('20 25','12 25')
   $p.UpdateTeam($changed,$null)
   if($t.GetField('hpAdjust',$f).GetValue($p) -ne 0){throw "stale HP preview $code"}
   $p.UpdateTeam([string[]]@('partial'),$null)
   if($t.GetField('catchState',$f).GetValue($p) -or $t.GetField('alreadyCaught',$f).GetValue($p) -or $t.GetField('page',$f).GetValue($p).ToString() -ne 'Home'){throw "stale catch $code"}
   $p.UpdateTeam($changed,$null)
   if($hit.Invoke($p,@(200,219)) -ne 70){throw "catch recovery $code"}
   $clickCatch.Invoke($p,@((New-Object Windows.Forms.MouseEventArgs ([Windows.Forms.MouseButtons]::Left),1,200,219,0).PSObject.BaseObject))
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
   $doubleWidth=$p.Width
   try{
    foreach($tw in 300,301,328,355){
     $p.Width=$tw
     $boundary=$t.GetMethod('TabEdge',$f).Invoke($p,@(7))
     foreach($px in ($boundary-1),$boundary){
      $evt=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$px,10,0)
      $t.GetMethod('OnMouseDown',$f).Invoke($p,(,$evt))
      $expected=if($px -lt $boundary){6}else{7}
      if($t.GetField('pick',$f).GetValue($p) -ne $expected){throw "Double click target $code $tw $px"}
     }
    }
   }finally{$p.Width=$doubleWidth}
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
    $delta=0x560
    $stageDelta=if($bw){0x14bc}else{0x14c8}
   }
   $ownAt=$enemyAt-$delta
   $ram[$partyAt-4]=2
   $words=$readerType.GetMethod('Words',$flags)
   foreach($j in 0,1,2){
    $raw=New-Object byte[] $step
    $raw[136]=if($four){16}else{4};$raw[0]=21+$j;$raw[6]=1;$raw[8]=1;$raw[140]=5;$raw[142]=12;$raw[144]=20
    if($j -eq 1){
     $raw[59]=128;$raw[64]=9
     $letter=if($four){3}else{0x3042}
     [BitConverter]::GetBytes([uint16]$letter).CopyTo($raw,72)
     [BitConverter]::GetBytes([uint16](32778+$letter)).CopyTo($raw,6)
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
     if(!$side){$ram[$live+24]=6}
     ([byte[]](24,1,32,0,44,0,51,0,67,0)).CopyTo($ram,($live+0xee))
     $at=$live+0xfc
     ([byte[]](12,0,5,7,4,6,11)).CopyTo($ram,$at)
    }
   }
   $panelRead=$readerType.GetMethod('NdsPanel',$f)
   if($code -in 'ADAJ','APAJ'){
    $dpBase=$partyAt+0x5e70
    foreach($index in 0,3,5,7,8,10,12,19,20,21,22,23,24,25,26,27,28){[BitConverter]::GetBytes([int](500000+$index)).CopyTo($ram,($dpBase+4*$index))}
    ([byte[]](1,2,0,0)).CopyTo($ram,($partyAt-32))
    $ram[$partyAt-26]=129
    ([byte[]](44,1,22,33)).CopyTo($ram,($partyAt-18))
    $dpDex=$partyAt+0x1248
    $ram[$dpDex]=1
    $ram[$dpDex+61]=240
    $ram[$dpDex+64]=3
    $ram[$dpDex+125]=240
    $ram[$dpDex+128]=255
    foreach($idDP in 46,63,64,65,66){[BitConverter]::GetBytes([uint16](9000+$idDP)).CopyTo($ram,($dpBase+176+2*($idDP-44)))}
    [BitConverter]::GetBytes([uint16]65535).CopyTo($ram,($dpBase+176+46))
    $dpExpected='stats 500000 500005 500003 500007 500008 500010 500012 1081353 513 2 3 2 500020 500021 500022 500025 500026 500027 9046 9063 9064 9065 9066 500023 500028 65535 500019 500024'
   }
   if($code -in 'CPUJ','IPGJ','IPKJ'){
    $recordAt=if($hg){$partyAt+0x4aa4}else{$partyAt+0x6110}
    $length=if($hg){448}else{444}
    $first=if($hg){8}else{4}
    $buffer=New-Object byte[] $length
    $words4=if($hg){72}else{71}
    for($ri=0;$ri -lt $words4;$ri++){$buffer[4*$ri]=$ri+1}
    for($ri=$words4;$ri -lt $words4+77;$ri++){$buffer[4*$words4+2*($ri-$words4)]=$ri+1}
    $sum=($buffer[$first..($length-5)]|Measure-Object -Sum).Sum
    [BitConverter]::GetBytes([uint32]($sum+65536)).CopyTo($buffer,($length-4))
    $readerType.GetMethod('Words',$flags).Invoke($null,@($buffer.PSObject.BaseObject,$first,($length-4-$first),[uint32]($sum+65536)))
    $buffer.CopyTo($ram,$recordAt)
    $expected=if($hg){'stats 3 1 2 9 10 11 12 13 21 23 24 31 26 28 29 37 42 47 60 70 71 6 22 27'}else{'stats 2 1 5 8 9 10 11 12 20 22 23 30 25 27 28 36 41 46 59 69 70 13 16 61'}
    $extraIds=if($hg){24,29,42,50,51,74,77,79,80,91,92,93,94,95,96,97,98,99,100,101,115,116,120}else{41,47,48,49,52,53,54,56,57,61,62,63,64,65,70,73,76,78,79,90,91,92,93,94,95,96,97,98,99,100,114,115,116,117,20,25,23,28}
    $expected+=' '+(($extraIds|ForEach-Object {$_+1}) -join ' ')
    $records=$readerType.GetMethod('Records4',$flags)
    $ram[$recordAt+40]=$ram[$recordAt+40] -bxor 1
    if($records.Invoke($null,@($ram.PSObject.BaseObject,$partyAt,$hg))){throw "Bad checksum accepted $code"}
    $buffer.CopyTo($ram,$recordAt)
   }
   if(!$four){
    $bw=$code -in 'IRBJ','IRAJ'
    $wallet=if($bw){$partyAt+0x83f8}else{$partyAt+0x82f8}
    $caughtAt=if($bw){$partyAt+0x8800}else{$partyAt+0x8600}
    ([byte[]](12,0,34,56)).CopyTo($ram,($partyAt+0x61c))
    ([byte[]](57,48,0,0,5)).CopyTo($ram,$wallet)
    $careAt=$partyAt+$(if($bw){0x7ff8}else{0x7ef8})
    $ram[$careAt]=1
    [Array]::Copy($ram,$partyAt,$ram,($careAt+4),136)
    [BitConverter]::GetBytes([int]123456).CopyTo($ram,($careAt+224))
    $ram[$careAt+452]=55
    $ram[$careAt+456]=3
    $rec5At=$partyAt+0x4bf8
    $sample5=New-Object byte[] 472
    foreach($id in 1..70){$sample5[($id-1)*4]=100+$id}
    foreach($id in 71..166){[BitConverter]::GetBytes([uint16](65000+$id)).CopyTo($sample5,(280+2*($id-71)))}
    $words.Invoke($null,@($sample5.PSObject.BaseObject,0,472,[uint32]1234))
    $invalid5=New-Object byte[] 480
    $invalid5[0]=100
    $sample5.CopyTo($invalid5,4)
    [BitConverter]::GetBytes([uint32]1234).CopyTo($invalid5,476)
    $invalid5[7]=$invalid5[7] -bxor 128
    $readRecords5=$readerType.GetMethod('Records5',$flags)
    $isSequel=$code -match '^IR[ED]'
    if($readRecords5.Invoke($null,@($invalid5.PSObject.BaseObject,(-0x4bf8),$isSequel))){throw "Invalid Gen5 count $code"}
    foreach($fieldId in 2,49,52,67){
     $sample5.CopyTo($invalid5,4)
     $at=3+4*$fieldId
     $invalid5[$at]=$invalid5[$at] -bxor 128
     $report=$readRecords5.Invoke($null,@($invalid5.PSObject.BaseObject,(-0x4bf8),$isSequel))
     $mainOnly=$fieldId -eq 2 -or ($isSequel -and $fieldId -in 49,52)
     if(!$report.StartsWith('counts5 101 100 104 ') -or (($report.Split(' ').Length -eq 25) -ne $mainOnly)){throw "Gen5 record isolation $code $fieldId"}
    }
    $ram[$rec5At]=100
    $sample5.CopyTo($ram,($rec5At+4))
    [BitConverter]::GetBytes([uint32]1234).CopyTo($ram,($rec5At+476))
    $subAt=if($bw){$partyAt+0x8ef8}else{$partyAt+0x8cf8}
    foreach($i in 0..28){[BitConverter]::GetBytes([uint16](500+$i)).CopyTo($ram,($partyAt+0xa954+2*$i))}
    $ram[$subAt]=85
    foreach($i in 4..21){$ram[$subAt+2*$i]=$i}
    $ram[$caughtAt]=1
    $ram[$caughtAt+84]=3
    $ram[$caughtAt+168]=2
    $ram[$caughtAt+252]=2
    $ram[$caughtAt+336]=2
    $ram[$caughtAt+336+81]=255
   }
   $plain=$readerType.GetMethod('Nds',$f).Invoke($reader,@($ram.PSObject.BaseObject,$false))
   if(!$four){
    # During a switch the BattleMon may already describe a different
    # species. Keep the checked party member and the other column intact.
    $switchRam5=$ram.Clone()
    foreach($at5 in 0x300000,0x300200){
     $switchRam5[$at5+12]=1
     $switchRam5[$at5+0x20]=1
     $switchRam5[$at5+0x104]=33
     $switchRam5[$at5+0x106]=9
     $switchRam5[$at5+0x13c]=65
     $switchRam5[$at5+0x13e]=80
    }
    $beforeSwitch5=$panelRead.Invoke($reader,@($switchRam5.PSObject.BaseObject,$null))
    foreach($side5 in 0,1){
     $slot5=1+5*$side5
     $row5=2+$slot5
     $at5=0x300000+512*$side5
     $original5=$plain[$row5]+' 4 '+(1-$side5)
     $current5=$beforeSwitch5[$row5].Split()
     if($current5.Count -ne 41 -or $current5[10] -ne 9 -or $current5[12] -ne 33 -or $current5[39] -ne 1 -or
        !($beforeSwitch5 -match "^active5 $slot5 \d+ 0 0 80 65 ")){throw "Gen5 switch setup $code $slot5"}
     $other5=$switchRam5.Clone()
     $other5[$at5+12]=2
     $other5[$at5+14]=61
     $other5[$at5+16]=0
     $other5[$at5+0xfc]=2
     $other5[$at5+0x104]=85
     if(!$side5){$other5[$at5+24]=32}
     $during5=$panelRead.Invoke($reader,@($other5.PSObject.BaseObject,$null))
     if($during5[$row5] -ne $original5 -or $during5[11-$row5] -ne $beforeSwitch5[11-$row5] -or
        $during5[9] -notmatch '^1 ' -or $during5 -match "^(active|original)5 $slot5 "){
      throw "Gen5 switch leaked level, stats, HP, ability, moves, stages or status $code $slot5"
     }
     $resumed5=$panelRead.Invoke($reader,@($switchRam5.PSObject.BaseObject,$null))
     if(($resumed5 -join '|') -ne ($beforeSwitch5 -join '|')){throw "Gen5 switch recovery $code $slot5"}
    }
    [Array]::Clear($switchRam5,$enemyAt,$step)
    $retreat5=$panelRead.Invoke($reader,@($switchRam5.PSObject.BaseObject,$null))
    if($retreat5[8] -ne '-' -or $retreat5[9] -notmatch '^-1 ' -or $retreat5[3] -ne ($plain[3]+' 4 1') -or
       $retreat5 -match '^(active|original)5 '){throw "Gen5 switch battle exit $code"}
   }
   # Egg in slot one, active nicknamed member in the original second/sixth
   # slot. The panel must not mutate the normal or egg-only RNG snapshots.
   $eggReader=[Activator]::CreateInstance($readerType,$f,$null,@($code),$null)
   $readSlots=$readerType.GetMethod('Nds',$f)
   $firstEgg=[byte[]]$ram[$partyAt..($partyAt+$step-1)]
   $words.Invoke($null,@($firstEgg.PSObject.BaseObject,8,128,[uint32]1))
   $firstEgg[59]=64
   [BitConverter]::GetBytes([uint16]0x4001).CopyTo($firstEgg,6)
   $words.Invoke($null,@($firstEgg.PSObject.BaseObject,8,128,[uint32]0x4001))
   foreach($realSlot in 1,5){
    $eggRam=$ram.Clone()
    $eggRam[$partyAt-4]=1+$realSlot
    foreach($groupAt in $partyAt,$ownAt){
     [Array]::Copy($ram,($groupAt+$step),$eggRam,($groupAt+$realSlot*$step),$step)
     [Array]::Clear($eggRam,$groupAt,($realSlot*$step))
     $firstEgg.CopyTo($eggRam,$groupAt)
    }
    if(!$four){[BitConverter]::GetBytes((0x2000000+$ownAt+$realSlot*$step)).CopyTo($eggRam,0x300000)}
    $normalRows=$readSlots.Invoke($eggReader,@($eggRam.PSObject.BaseObject,$false))
    $eggOnly=$readSlots.Invoke($eggReader,@($eggRam.PSObject.BaseObject,$true))
    $eggPanel=$panelRead.Invoke($eggReader,@($eggRam.PSObject.BaseObject,$normalRows.PSObject.BaseObject))
    if($normalRows[2] -ne '-' -or $normalRows[2+$realSlot] -ne $plain[3] -or $normalRows[9] -notmatch '^-1 ' -or
       $eggOnly[2] -ne $plain[2] -or $eggOnly[2+$realSlot] -ne '-'){throw "NDS egg RNG isolation $code $realSlot"}
    if($eggPanel[9] -notmatch "^$realSlot " -or $eggPanel[2] -ne '-' -or $eggPanel[2+$realSlot].Split().Count -ne 41 -or
       ($eggPanel -match '^names ')[0].Split()[1+$realSlot] -notmatch '^[DU][0-9A-F]{4}$'){throw "NDS egg party slot $code $realSlot"}
   }
   # A stale copied member and a party containing only an egg are not battles.
   $eggRam[$ownAt+5*$step+8]=$eggRam[$ownAt+5*$step+8] -bxor 1
   $staleEgg=$panelRead.Invoke($eggReader,@($eggRam.PSObject.BaseObject,$null))
   if($staleEgg[9] -notmatch '^-1 ' -or $staleEgg -match '^active[45] '){throw "NDS egg stale copy $code"}
   $eggRam[$partyAt-4]=1
   $justEgg=$readSlots.Invoke($eggReader,@($eggRam.PSObject.BaseObject,$false))
   $eggPanel=$panelRead.Invoke($eggReader,@($eggRam.PSObject.BaseObject,$justEgg.PSObject.BaseObject))
   if($eggPanel[8] -ne '-' -or $justEgg[8] -ne $plain[8] -or $eggPanel -match '^names '){throw "NDS egg-only party $code"}
   $repelAt=$partyAt+$(if($hg){0x6871}elseif($code -eq 'CPUJ'){0x7fd3}elseif($four){0x73a0}elseif($code -in 'IRBJ','IRAJ'){0x8d29}else{0x8b25})
   $beforeRepel=$ram[$repelAt]
   foreach($remaining in 250,199,87,1,0,200,55,255){
    $ram[$repelAt]=$remaining
    $repelRows=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))
    $lineRepel=$repelRows -match '^repel '
    $wantRepel=if($remaining -eq 255){0}else{$remaining}
    if($wantRepel -gt 0 -and $lineRepel[0] -ne "repel $remaining"){throw "Repel read $code $remaining"}
    $p.UpdateTeam([string[]]$repelRows,$null)
    if($t.GetField('repelSteps',$f).GetValue($p) -ne $wantRepel){throw "Repel steps $code $remaining"}
    $duration=if(!$wantRepel){0}elseif($remaining -in 200,55){200}else{250}
    if($t.GetField('repelDuration',$f).GetValue($p) -ne $duration){throw "Repel duration $code $remaining"}
   }
   $ram[$repelAt]=$beforeRepel
   $medAt=if(!$four){$partyAt-0x230}elseif($hg){$partyAt+0xacc}elseif($code -eq 'CPUJ'){$partyAt+0xaac}else{$partyAt+0xaa8}
   $itemAt=if(!$four){$partyAt-0xa08}elseif($hg){$partyAt+0x5ac}elseif($code -eq 'CPUJ'){$partyAt+0x590}else{$partyAt+0x58c}
   ([byte[]](83,0,1,0,107,0,1,0,108,0,2,0,109,0,1,0,110,0,1,0)).CopyTo($ram,$itemAt)
   $berries=if($four){160}else{192}
   ([byte[]](17,0,2,0,18,0,1,0,38,0,3,0)).CopyTo($ram,$medAt)
   ([byte[]](158,0,1,0)).CopyTo($ram,($medAt+$berries))
   if($four){
    $battleBag=if($hg){$enemyAt-0x8590}elseif($code -eq 'CPUJ'){$enemyAt-0x7ba0}else{$enemyAt-0x791c}
    ([byte[]](24,0,1,0)).CopyTo($ram,$battleBag)
    $battlePocket=$battleBag-($medAt-$itemAt)
    ([byte[]](80,0,1,0)).CopyTo($ram,$battlePocket)
    $battleItems=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))
    if($battleItems -notcontains 'stones 1'){throw "battle stones $code"}
    if($battleItems[9] -notmatch ' 1 24 1 -8$'){throw "battle pocket $code"}
    $ram[$battleBag+3]=255
   }
   if($four){
    $battleRam=$ram.Clone()
    foreach($side in 0,1){
     $b4=$rootAt+192*$side-24
     ([byte[]](1,0,31,0,32,0,35,0,33,0,34,0,85,0)).CopyTo($battleRam,$b4)
     $battleRam[$b4+32]=90+$side
     ([byte[]](13,10,34,26)).CopyTo($battleRam,($b4+36))
     $battleRam[$b4+44]=7
     $battleRam[$b4+52]=5
     $battleRam[$b4+76]=9
     $battleRam[$b4+80]=20
     $battleRam[$b4+108]=64
     $battleRam[$b4+120]=12
    }
    $read4={ $panelRead.Invoke($reader,@($battleRam.PSObject.BaseObject,$plain.PSObject.BaseObject)) }
    $orderRam=$battleRam.Clone()
    $orderAt=$rootAt-24-0xb58
    foreach($case4 in @('0132 3210','0123 0123','0123 0100','0023 3210','0123 0124','0000 0000')){
     $orders=$case4.Replace(' ','')
     for($i4=0;$i4 -lt 8;$i4++){$orderRam[$orderAt+$i4]=[int]$orders.Substring($i4,1)}
     $ordered=$panelRead.Invoke($reader,@($orderRam.PSObject.BaseObject,$plain.PSObject.BaseObject))
     $expected4=$case4 -in '0132 3210','0123 0123'
     if(($ordered -contains 'formation4 double') -ne $expected4){throw "Order arrays $code $case4"}
     $p.UpdateTeam($ordered,$null)
     $t.GetField('pick',$f).SetValue($p,1)
     if($t.GetProperty('TargetCount',$f).GetValue($p) -ne (1+[int]$expected4)){throw "Left only $code $case4"}
     if($expected4 -and ($ordered[10] -ne 'double -1 -' -or $t.GetField('slots',$f).GetValue($p)[7])){throw "Phantom foe $code"}
    }
    # Repeat with a relocated save block and every regional pointer, including DP revisions.
    $profiles4=$readerType.GetField('profiles',$f).GetValue($reader)
    $count4=0
    foreach($key4 in $profiles4.Keys){
     if(!$key4.StartsWith($code.Substring(0,3))){continue}
     $count4++
     $region4=$key4.Substring(0,4)
     $locale4=[Activator]::CreateInstance($readerType,$f,$null,@($region4),$null)
     $prof4=$profiles4[$key4]
     $local4=New-Object byte[] 4194304
     if($key4.EndsWith('*')){$local4[0x3ffe6c]=12}
     [BitConverter]::GetBytes(0x02080000).CopyTo($local4,($prof4[0]-0x2000000))
     $dest4=0x80000+$prof4[2]
     [Array]::Copy($battleRam,($partyAt-4),$local4,(0x80000+$prof4[1]-4),1420)
     [Array]::Copy($battleRam,($enemyAt-$delta),$local4,($dest4-$delta),($delta+1416))
     $live4=$dest4-$stageDelta-24
     ([byte[]](0,1,2,3,3,2,1,0)).CopyTo($local4,($live4-0xb58))
     foreach($side4 in 0,1){
      [Array]::Clear($local4,$live4,768)
      [Array]::Copy($battleRam,($rootAt-24),$local4,($live4+384*$side4),384)
      $snap4=$panelRead.Invoke($locale4,@($local4.PSObject.BaseObject,$null))
      if($snap4 -notcontains 'formation4 double'){throw "Missing double $key4 $side4"}
      $p.UpdateTeam($snap4,$null)
      if($t.GetProperty('FirstFoe',$f).GetValue($p,$null) -ne 6+$side4){throw "Wrong foe $key4 $side4"}
     }
    }
    if($count4 -lt 7){throw "Missing profiles $code $count4"}
    # Move either or both live BattleMon records to the right, leaving
    # the opposite trainer's slot independent. Never touch the party records.
    foreach($mask4 in 1,2,3){
     $split4=$battleRam.Clone()
     foreach($side4 in 0,1){
      $from4=$rootAt-24+192*$side4
      [Array]::Clear($split4,($from4+384),192)
      if($mask4 -band (1 -shl $side4)){
       [Array]::Copy($split4,$from4,$split4,($from4+384),192)
       [Array]::Clear($split4,$from4,192)
      }
     }
     $layout4=$panelRead.Invoke($reader,@($split4.PSObject.BaseObject,$plain.PSObject.BaseObject))
     if($layout4 -notcontains 'formation4 double'){throw "Missing double $code $mask4"}
     $split4[$enemyAt-$(if($hg){0xafbe}elseif($code -eq 'CPUJ'){0xa5be}else{0xa2fa})]=1
     $pairTrainer=$panelRead.Invoke($reader,@($split4.PSObject.BaseObject,$plain.PSObject.BaseObject))
     if(!($pairTrainer -match '^trainer-party 1 0 1 5')){throw "Gen4 trainer vacant $code $mask4"}
     $p.UpdateTeam($layout4,$null)
     $columns4=$t.GetField('slots',$f).GetValue($p)
     $foe4=if($mask4 -band 2){7}else{6}
     $ally4=if($mask4 -band 1){'partner'}else{'lead'}
     if($columns4[$foe4][1] -ne 23 -or $columns4[13-$foe4] -or $t.GetField($ally4,$f).GetValue($p) -ne 1){throw "Wrong column $code $mask4"}
     $t.GetField('pick',$f).SetValue($p,1)
     if($t.GetProperty('TargetCount',$f).GetValue($p) -ne 2){throw "Missing empty column $code $mask4"}
     $t.GetMethod('FocusFoe',$f).Invoke($p,@($foe4))
     if($t.GetMethod('TargetSlot',$f).Invoke($p,@(0)) -ne $foe4){throw "Lost focus $code $mask4"}
     $t.GetMethod('FocusFoe',$f).Invoke($p,@(-1))
     if($mask4 -band 2){
      $split4[$rootAt+192-24]=1
      $split4[$rootAt+192-24+76]=5
      $invalid4=$panelRead.Invoke($reader,@($split4.PSObject.BaseObject,$plain.PSObject.BaseObject))
      if($invalid4 -contains 'formation4 double'){throw "Incomplete switch $code"}
     }
    }
    $activeRows=[string[]](& $read4)
    if($activeRows[3] -notmatch '^1 22 5 0 20 31 32 33 34 35 9 26 85 7 .* 64 2$' -or !($activeRows -match '^active4 6 23 12 9 91 ')){throw "BattleMon $code $($activeRows[3])"}
    $trainerByte=$enemyAt-$(if($hg){0xafbe}elseif($code -eq 'CPUJ'){0xa5be}else{0xa2fa})
    $trainerRam=$battleRam.Clone()
    $trainerRam[$trainerByte]=1
    $trainerSample=$panelRead.Invoke($reader,@($trainerRam.PSObject.BaseObject,$plain.PSObject.BaseObject))
    if($activeRows -notcontains 'wild-encounter' -or $trainerSample -contains 'wild-encounter'){throw "Gen4 trainer marker $code"}
    & $checkWildLog $activeRows $trainerSample $(if($hg){'location 33'}else{'location 342'})
    $p.UpdateTeam($activeRows,$null)
    $activeSlots=$t.GetField('slots',$f).GetValue($p)
    $subRam=$battleRam.Clone()
    $baseSub=$rootAt+192-24
    $chart=$t.GetMethod('LiveMatchup',$f)
    $identify4=$subRam.Clone()
    foreach($flag in 0,1,2,0){
     $identify4[$baseSub+0x73]=if($flag -eq 1){32}else{0}
     $identify4[$baseSub+0x82]=if($flag -eq 2){64}else{0}
     $p.UpdateTeam($panelRead.Invoke($reader,@($identify4.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null)
     if($chart.Invoke($p,@(0,0,$activeSlots[6].PSObject.BaseObject,[int[]]@(0,0,7,7))) -ne [int]($flag -eq 1) -or
        $chart.Invoke($p,@(13,0,$activeSlots[6].PSObject.BaseObject,[int[]]@(0,0,16,16))) -ne [int]($flag -eq 2)){throw "Gen4 identified immunity $code $flag"}
    }
    $allyRam=$subRam.Clone()
    foreach($volatileState in 2,0){
     $allyRam[$rootAt-24+0x70]=$volatileState
     $p.UpdateTeam(($panelRead.Invoke($reader,@($allyRam.PSObject.BaseObject,$plain.PSObject.BaseObject))),$null)
     $activeParty=$t.GetField('slots',$f).GetValue($p)
     $leadNow=$t.GetField('lead',$f).GetValue($p)
     if($leadNow -lt 0 -or (& $testMedicine $activeParty[$leadNow] 156) -ne ($volatileState -gt 0) -or (& $testMedicine $activeParty[6] 156)){throw "NDS Persim $code $leadNow $volatileState"}
    }
    $oldVolatile=$subRam[$baseSub+0x70]
    foreach($condition4 in 3,0,16,0){
     $subRam[$baseSub+0x70]=$condition4
     $p.UpdateTeam(($panelRead.Invoke($reader,@($subRam.PSObject.BaseObject,$plain.PSObject.BaseObject))),$null)
     $conditions4=$t.GetField('fieldEffects',$f).GetValue($p)
     $conditionLinks=$t.GetField('fieldMoves',$f).GetValue($p)
     if($conditions4.Count -ne [int]($condition4 -gt 0) -or $conditionLinks.ContainsValue(253) -ne ($condition4 -eq 16)){throw "Volatile status $code $condition4 $conditions4"}
    }
    $subRam[$baseSub+0x70]=$oldVolatile
    foreach($hpSub in 0,5,0){
     $subRam[$baseSub+0xa0]=$hpSub
     $p.UpdateTeam(($panelRead.Invoke($reader,@($subRam.PSObject.BaseObject,$plain.PSObject.BaseObject))),$null)
     $subSlots=$t.GetField('slots',$f).GetValue($p)
     if($t.GetMethod('BehindSubstitute',$f).Invoke($p,(,$subSlots[6])) -ne ($hpSub -gt 0)){throw "Substitute HP $code $hpSub"}
     if($t.GetMethod('BehindSubstitute',$f).Invoke($p,(,$subSlots[1]))){throw "Substitute leak $code"}
     $subLinks=$t.GetField('fieldMoves',$f).GetValue($p)
     $subRows=@($subLinks.Keys | Where-Object {$subLinks[$_] -eq 164})
     if($subRows.Count -ne [int]($hpSub -gt 0)){throw "Substitute link $code $hpSub"}
     if($hpSub){
      $subText=$t.GetField('fieldEffects',$f).GetValue($p)[$subRows[0]]
      if(!$subText.EndsWith($t.GetField('moves',$f).GetValue($p)[164])){throw "Substitute label $code"}
     }
     $subTarget=$subSlots[6]
     $subOld=$subTarget[-2]
     try{
      foreach($moveSub in 265,358){
       $subTarget[-2]=if($moveSub -eq 265){if($four){64}else{1}}else{if($four){1}else{2}}
       $expectSub=if($hpSub){'60'}else{'120'}
       $subPower=$power.Invoke($p,@($moveSub,$subSlots[1].PSObject.BaseObject,0,'60'))
       if(($subPower -split '/')[0] -ne $expectSub){throw "Substitute power $code $moveSub $hpSub $subPower"}
      }
     }finally{$subTarget[-2]=$subOld}
    }
    $currentMeta=$t.GetMethod('MemberData',$f)
    $readActiveWeight=$t.GetMethod('Weight',$f)
    if($currentMeta.Invoke($p,(,$activeSlots[1]))[2] -ne 12 -or $readActiveWeight.Invoke($p,(,$activeSlots[6])) -ne 91){throw "Battle types/weight $code"}
    $bonus=$t.GetMethod('SameTypeBonus',$f)
    if(!$bonus.Invoke($p,@(85,$activeSlots[1].PSObject.BaseObject)) -or $bonus.Invoke($p,@(86,$activeSlots[1].PSObject.BaseObject))){throw "Current type STAB $code"}
    $effectSkill=$t.GetMethod('EffectiveAbility',$f)
    $effectFlags=$t.GetMethod('InactiveEffects',$f)
    $element4=$t.GetMethod('MoveType',$f)
    $actor=$rootAt-24
    foreach($scenario in @(@(26,0,0,26,0),@(26,1024,0,0,5),@(26,2097152,0,0,1),@(121,2097152,0,121,0),@(103,0,0,103,2),@(103,2097152,0,0,1),@(103,2097152,3,0,3),@(26,0,5,26,2),@(26,0,0,26,0))){
     $battleRam[$actor+39]=$scenario[0]
     [BitConverter]::GetBytes([int]$scenario[1]).CopyTo($battleRam,($actor+128))
     [BitConverter]::GetBytes([int]($scenario[2] -shl 19)).CopyTo($battleRam,($actor+140))
     [BitConverter]::GetBytes([uint16]298).CopyTo($battleRam,($actor+120))
     $p.UpdateTeam([string[]](& $read4),$null)
     $subject=$activeSlots[1].PSObject.BaseObject
     if($effectSkill.Invoke($p,(,$subject)) -ne $scenario[3] -or $effectFlags.Invoke($p,(,$subject)) -ne $scenario[4]){throw "Effect state $code $scenario"}
     $expectedType=if($scenario[4] -band 2){0}else{9}
     if($element4.Invoke($p,@(449,$subject)) -ne $expectedType -or $subject[20] -ne 298){throw "Judgment item $code $scenario"}
     $stored=$t.GetField('records',$f).GetValue($p)[($t.GetField('records',$f).GetValue($p).Keys -like '1-00000016-*')[0]]
     if($stored[11] -eq 103 -or $stored[11] -eq 121){throw "Temporary ability logged $code"}
    }
    $match4=$t.GetMethod('LiveMatchup',$f)
    foreach($case4 in @(@(8192,0,298,0),@(8192,1024,298,2),@(8192,0,278,2),@(532480,0,278,0),@(0,0,298,2))){
     [BitConverter]::GetBytes([int]$case4[0]).CopyTo($battleRam,($actor+140))
     [BitConverter]::GetBytes([int]$case4[1]).CopyTo($battleRam,($actor+128))
     [BitConverter]::GetBytes([uint16]$case4[2]).CopyTo($battleRam,($actor+120))
     $p.UpdateTeam([string[]](& $read4),$null)
     $subject=$activeSlots[1].PSObject.BaseObject
     if($match4.Invoke($p,@(4,104,$subject,[int[]]@(0,0,9,9))) -ne $case4[3]){throw "Magnet Rise $code $case4"}
    }
    if($four){
     $fieldAt=$rootAt-24-0x2d40+0x180
     foreach($completed in 0,256,9999,10000){
      [BitConverter]::GetBytes([int]$completed).CopyTo($battleRam,($fieldAt-0x30))
      $p.UpdateTeam([string[]](& $read4),$null)
      $expectedTurn=if($completed -lt 10000){$completed+1}else{0}
      if($t.GetField('battleTurn',$f).GetValue($p) -ne $expectedTurn){throw "Gen IV turn $code $completed"}
     }
     [Array]::Clear($battleRam,($fieldAt-0x30),4)
     $effects4=$t.GetField('fieldEffects',$f)
     foreach($ambient in @(@(0x32001,10,2,0),@(4,5,0,26),@(16,9,0,26),@(128,14,0,26),@(0x8000,0,0,26),@(0x7000,0,0,26),@(0,0,0,26))){
      [BitConverter]::GetBytes([int]$ambient[0]).CopyTo($battleRam,$fieldAt)
      $battleRam[$fieldAt+4]=3
      $p.UpdateTeam([string[]](& $read4),$null)
      $subject=$activeSlots[1].PSObject.BaseObject
      if($effects4.GetValue($p).Count -ne $ambient[2] -or $effectSkill.Invoke($p,(,$subject)) -ne $ambient[3] -or $element4.Invoke($p,@(311,$subject)) -ne $ambient[1]){throw "Gen IV field $code $ambient"}
     CheckWeatherAccuracy $p $subject $ambient[1] @(87,59)
     }
     $followLinks=$t.GetField('fieldMoves',$f).GetValue($p)
     foreach($redirect in 0,1,2,3){
      $posRam=$battleRam.Clone()
      $baseMon=$rootAt-24+192*($redirect%2)
      if($redirect -ge 2){
       [Array]::Copy($posRam,$baseMon,$posRam,($baseMon+384),192)
       [Array]::Clear($posRam,$baseMon,192)
      }
      $sideAt=$fieldAt+68+8*($redirect%2)
      foreach($flag in 1,0,1){
       $posRam[$sideAt+2]=16*$flag+32*$redirect
       $p.UpdateTeam($panelRead.Invoke($reader,@($posRam.PSObject.BaseObject,$null)),$null)
       if($followLinks.Count -ne $flag -or ($flag -and ($followLinks[0] -ne 266 -or $t.GetField('firstEffect',$f).GetValue($p)[$redirect] -ne 0))){throw "Follow Me $code $redirect $flag"}
      }
      $posRam[$sideAt+2]=16+32*($redirect -bxor 1)
      $p.UpdateTeam($panelRead.Invoke($reader,@($posRam.PSObject.BaseObject,$null)),$null)
      if($followLinks.Count){throw "Follow Me wrong side $code $redirect"}
      $posRam[$sideAt+2]=16+32*$redirect
      $posRam[$rootAt-24+192*$redirect+76]=0
      $p.UpdateTeam($panelRead.Invoke($reader,@($posRam.PSObject.BaseObject,$null)),$null)
      if($followLinks.Count){throw "Follow Me fainted $code $redirect"}
     }
     $battleRam[$fieldAt]=1
     foreach($ability4 in @(13,76,26)){
      $battleRam[$actor+39]=$ability4
      $p.UpdateTeam([string[]](& $read4),$null)
      $expectedSky=if($ability4 -eq 26){10}else{0}
      if($element4.Invoke($p,@(311,$activeSlots[1].PSObject.BaseObject)) -ne $expectedSky){throw "Weather ability $code $ability4"}
     }
     [BitConverter]::GetBytes([int]0x334f).CopyTo($battleRam,($fieldAt+60))
     [BitConverter]::GetBytes([int]0x484).CopyTo($battleRam,($fieldAt+64))
     [BitConverter]::GetBytes([int](7*4+6*128+2*4096+5*131072)).CopyTo($battleRam,($fieldAt+68))
     $battleRam[$fieldAt+72]=3
     $battleRam[$fieldAt+80]=9
     $battleRam[$fieldAt+8]=3
     $battleRam[$fieldAt+16]=248
     $battleRam[$fieldAt+24]=1
     $battleRam[$fieldAt+13]=1
     $battleRam[$fieldAt+57]=3
     $p.UpdateTeam([string[]](& $read4),$null)
     $links4=$t.GetField('fieldMoves',$f).GetValue($p)
     $origins4=$t.GetField('fieldOrigins',$f).GetValue($p)
     if(!$origins4.ContainsKey(10)){throw "Missing future source $code"}
     $battleRam[$fieldAt+8]=2
     $p.UpdateTeam([string[]](& $read4),$null)
     if(!$origins4.ContainsKey(10)){throw "Lost future source $code"}
     $expected4=@(115,113,191,219,54,366,381,191,446,390,248,273)
     if($links4.Count -ne $expected4.Count){throw "Field effects $code $($effects4.GetValue($p))"}
     for($k4=0;$k4 -lt $expected4.Count;$k4++){
      if($links4[$k4] -ne $expected4[$k4]){throw "Field link $code $k4"}
     }
     [BitConverter]::GetBytes([uint16]353).CopyTo($battleRam,($fieldAt+16))
     $battleRam[$fieldAt+80]=13
     $p.UpdateTeam([string[]](& $read4),$null)
     if($links4.Count -ne 11 -or $links4[9] -ne 353 -or $links4[10] -ne 273){throw "Doom Desire and invalid Toxic Spikes $code"}
     $t.GetField('fieldPage',$f).SetValue($p,2)
     [Array]::Clear($battleRam,($fieldAt+8),60)
     $p.UpdateTeam([string[]](& $read4),$null)
     if($links4.Count -or $t.GetField('fieldPage',$f).GetValue($p) -ne 1){throw "Field cleared $code"}
     [Array]::Clear($battleRam,($fieldAt+68),16)
     [BitConverter]::GetBytes([int]0x01e00000).CopyTo($battleRam,($actor+128))
     [BitConverter]::GetBytes([int](2+3*8+4*256)).CopyTo($battleRam,($actor+136))
     [BitConverter]::GetBytes([uint16]85).CopyTo($battleRam,($actor+168))
     [BitConverter]::GetBytes([uint16]467).CopyTo($battleRam,($actor+172))
     [BitConverter]::GetBytes([int](2*8192+3*65536+4*524288)).CopyTo($battleRam,($actor+192+140))
     $p.UpdateTeam([string[]](& $read4),$null)
     & $checkAffected 4 50 85
     & $checkAffected 5 227 467
     $timed4=@(380,357,379,392,50,227,269,393,377,373)
     $captions4=$effects4.GetValue($p)
     $names4=$t.GetField('moves',$f).GetValue($p)
     if($links4.Count -ne 10 -or !$captions4[4].Contains($names4[85]) -or !$captions4[5].Contains($names4[467])){throw "Volatile moves $code $captions4"}
     for($k4=0;$k4 -lt $timed4.Count;$k4++){
      if($links4[$k4] -ne $timed4[$k4]){throw "Volatile link $code $k4"}
      if($k4 -ge 4 -and !$captions4[$k4].Contains([string](2+(($k4-4)%3)))){throw "Volatile timer $code $k4"}
     }
     [Array]::Clear($battleRam,($actor+128),12)
     [Array]::Clear($battleRam,($actor+192+140),4)
     $p.UpdateTeam([string[]](& $read4),$null)
     if($links4.Count -or $t.GetField('affectedMoves',$f).GetValue($p).Count){throw "Expired effects $code"}
     $sourceData4=$t.GetField('fieldSources',$f).GetValue($p)
     $battleRam[$actor+113]=32
     foreach($binding4 in 64,0,192,64){
      $battleRam[$actor+140]=$binding4
      $boundRows=[string[]](& $read4)
      $p.UpdateTeam($boundRows,$null)
      if($sourceData4.ContainsValue(6) -ne ($binding4 -eq 64)){throw "Binding source $code $binding4"}
     }
     $p.UpdateTeam([string[]]@($boundRows|Where-Object {$_ -notmatch '^active4 6 '}),$null)
     if($sourceData4.Count){throw "Stale binding source $code"}
     $battleRam[$actor+115]=4
     $battleRam[$actor+141]=1
     $trapScreen=$t.GetField('page',$f)
     $savedScreen=$trapScreen.GetValue($p)
     $trapScreen.SetValue($p,[Enum]::Parse($trapScreen.FieldType,'Battle'))
     $trapHit=$t.GetMethod('HitBody',$f)
     foreach($bindingId in 20,35,83,128,250,328,463,85,65535,0){
      [BitConverter]::GetBytes([uint16]$bindingId).CopyTo($battleRam,($actor+170))
      $p.UpdateTeam([string[]](& $read4),$null)
      $t.GetField('fieldPage',$f).SetValue($p,1)
      $wantedHit=if($bindingId -in 85,65535,0){2006}else{1000+$bindingId}
      if($trapHit.Invoke($p,@(20,70)) -ne $wantedHit -or $trapHit.Invoke($p,@(($p.Width-30),70)) -ne 2006 -or
         $trapHit.Invoke($p,@(20,93)) -ne 2006){throw "Trap links $code $bindingId $($effects4.GetValue($p))"}
     }
     $trapScreen.SetValue($p,$savedScreen)
     $t.GetField('fieldPage',$f).SetValue($p,0)
     $battleRam[$actor+113]=0
     $battleRam[$actor+170]=35
     foreach($sourceIndex in 0,3,1){
      $battleRam[$actor+141]=$sourceIndex
      $p.UpdateTeam([string[]](& $read4),$null)
      if($links4.Count -or $sourceData4.ContainsValue(6) -ne ($sourceIndex -eq 1)){throw "Escape source $code $sourceIndex"}
     }
     $battleRam[$actor+115]=0
     $battleRam[$actor+141]=0
     $battleRam[$actor+113]=0
     $battleRam[$actor+128]=13
     $battleRam[$actor+140]=1
     $battleRam[$actor+114]=2
     $p.UpdateTeam([string[]](& $read4),$null)
     if($sourceData4.Count -ne 3 -or $sourceData4.ContainsValue(6) -eq $false){throw "Gen IV source links $code $($effects4.GetValue($p))"}
     $sourceRows=[string[]](& $read4)
     $withoutLive=[string[]]@($sourceRows|Where-Object {$_ -notmatch '^active4 6 '})
     $p.UpdateTeam($withoutLive,$null)
     if($sourceData4.Count){throw "Missing source battler $code"}
     $battleRam[$actor+128]=0
     $battleRam[$actor+140]=0
     $battleRam[$actor+114]=0
     [Array]::Clear($battleRam,($actor+168),6)
     $battleRam[$actor+137]=2
     $battleRam[$actor+192+137]=3
     $p.UpdateTeam([string[]](& $read4),$null)
     $screen4=$t.GetField('page',$f)
     $before4=$screen4.GetValue($p)
     $screen4.SetValue($p,[Enum]::Parse($screen4.FieldType,'Battle'))
     $t.GetField('fieldPage',$f).SetValue($p,1)
     $screen4.SetValue($p,$before4)
     $t.GetField('fieldPage',$f).SetValue($p,0)
     $battleRam[$actor+137]=0
     $battleRam[$actor+192+137]=0
     $battleRam[$fieldAt+4]=9
     $p.UpdateTeam([string[]](& $read4),$null)
     if($null -ne $t.GetField('weatherCaption',$f).GetValue($p) -or $element4.Invoke($p,@(311,$activeSlots[1].PSObject.BaseObject)) -ne 0){throw "Stale weather $code"}
     $battleRam[$fieldAt]=0
     $battleRam[$fieldAt+4]=0
    }
    $battleRam[$rootAt+12]=11
    $p.UpdateTeam([string[]](& $read4),$null)
    if($currentMeta.Invoke($p,(,$activeSlots[1]))[2] -ne 10){throw "Changed type $code"}
    if(!$bonus.Invoke($p,@(55,$activeSlots[1].PSObject.BaseObject)) -or $bonus.Invoke($p,@(85,$activeSlots[1].PSObject.BaseObject))){throw "Updated STAB $code"}
    $battleRam[$rootAt-24]=2
    $battleRam[$rootAt-24+114]=32
    $transformed=[string[]](& $read4)
    $p.UpdateTeam($transformed,$null)
    $transMeta=$currentMeta.Invoke($p,(,$activeSlots[1]))
    if($transMeta[0] -ne 2 -or $activeSlots[1][0] -ne 1 -or $activeSlots[1][1] -ne 22 -or $activeSlots[1][12] -ne 85){throw "Transform identity $code"}
    $record=$t.GetField('records',$f).GetValue($p)[($t.GetField('records',$f).GetValue($p).Keys -like '1-00000016-*')[0]]
    if(!$record -or $record[12] -eq 85 -or $record[11] -eq 26){throw "Transform leaked into record $code"}
    # ndstracker uses the last valid PID for the same transformed battler.
    $battleRam[$rootAt+80]=99
    foreach($tick in 1,2){
     $recovered4=[string[]](& $read4)
     if(!($recovered4 -match '^active4 1 22 ')){throw "Lost transformed identity $code"}
    }
    $battleRam[$rootAt+92]=1
    if(([string[]](& $read4)) -match '^active4 1 '){throw "Recovered wrong OT $code"}
    $battleRam[$rootAt+92]=0
    if(([string[]](& $read4)) -match '^active4 1 '){throw "Stale identity survived gap $code"}
    $battleRam[$rootAt+80]=22
    $null=& $read4
    $battleRam[$rootAt-24+114]=0
    $battleRam[$rootAt+80]=99
    if(([string[]](& $read4)) -match '^active4 1 '){throw "Recovered outside Transform $code"}
    $battleRam[$rootAt+80]=22
    $originalBattle=$battleRam
    $battleRam=$originalBattle.Clone()
    # PID 0 is valid when the encrypted party member decodes correctly.
    $zero4=$raw.Clone()
    $words.Invoke($null,@($zero4.PSObject.BaseObject,136,20,[uint32]23))
    $zero4[0]=0
    $words.Invoke($null,@($zero4.PSObject.BaseObject,136,20,[uint32]0))
    $zero4.CopyTo($battleRam,$enemyAt)
    $battleRam[$rootAt+192+80]=0
    if(!(([string[]](& $read4)) -match '^active4 6 0 ')){throw "Valid PID zero $code"}
    # Identical entries must never be resolved by first match.
    $zero4.CopyTo($battleRam,($enemyAt+$step))
    if(([string[]](& $read4)) -match '^active4 6 '){throw "Ambiguous duplicate $code"}
    # Same PID, distinct OT. The second member is the active one.
    $words.Invoke($null,@($zero4.PSObject.BaseObject,8,128,[uint32]1))
    $zero4[12]=7
    $zero4[6]=8
    $words.Invoke($null,@($zero4.PSObject.BaseObject,8,128,[uint32]8))
    $zero4.CopyTo($battleRam,($enemyAt+$step))
    $battleRam[$rootAt+192+92]=7
    $unique4=[string[]](& $read4)
    if(!($unique4 -match '^active4 6 0 ') -or $unique4[8].Split()[29] -ne '7'){throw "Distinct OT duplicate $code"}
    $battleRam=$originalBattle
    $battleRam[$rootAt+192+92]=1
    $switched=[string[]](& $read4)
    $p.UpdateTeam($switched,$null)
    if(($switched -match '^active4 ') -or $activeSlots[1][10] -ne 12 -or $currentMeta.Invoke($p,(,$activeSlots[1]))[2] -ne 11){throw "Stale switch $code"}
   }
   if($four){
    $careAt=$partyAt+$(if($hg){0x1564}elseif($code -eq 'CPUJ'){0x15b4}else{0x1384})
    [Array]::Copy($ram,$partyAt,$ram,($careAt+236),136)
    $ram[$careAt+468]=99
    $ram[$careAt+475]=1
   }
   $liveRows=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))
   if($code -in 'CPUJ','IPGJ','IPKJ'){
    if($liveRows[-1] -ne $expected -or $ram[$recordAt+40] -ne $buffer[40]){throw "Game records $code $($liveRows[-1])"}
   }
   if($liveRows -notcontains 'stones 456'){throw "item pocket $code $($liveRows -like 'stones *')"}
   $ram[$itemAt+3]=255
   $badPocket=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))
   if($badPocket -notcontains 'stones 0' -or $badPocket[9] -ne $liveRows[9]){throw "invalid stone count $code"}
   $ram[$itemAt+3]=0
   if($liveRows[9] -notmatch ' 4 17 2 20 18 1 0 38 3 0 158 1 -2$' -or $plain[9].Split().Count -ne 2){throw "medicine $code $($liveRows[9])"}
   if($liveRows[9] -notmatch '^1 ' -or $liveRows[3] -notmatch ' 12 0 5 7 4 6 11 (16|4) 1$' -or $liveRows[8].Split().Count -ne 41 -or $plain[3].Split().Count -ne 32){throw "NDS active slots $code"}
   if(!$four){
    if($liveRows[3] -notmatch '^1 22 6 0 20 280 32 44 51 67 9 ' -or $liveRows[8] -match ' 280 32 ' -or $plain[3] -notmatch '^1 22 5 0 20 0 0 0 0 0 12 '){throw "Gen5 player battle stats $code"}
    $ram[0x300018]=5
    $ram[0x3000f2]=0
    $partial=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))
    if($partial[3] -notmatch '^1 22 5 0 20 0 0 0 0 0 9 '){throw "Gen5 partial stats $code"}
    $ram[0x3000f2]=44
   }
   $p.UpdateTeam($liveRows,$null)
   if($four){
    $roamRam=$ram.Clone()
    $pt=$code -eq 'CPUJ'
    $at4=if($hg){0x238a4}elseif($pt){0x24fe8}else{0x245b4}
    $map4=if($hg){33}else{342}
    $mapOffset=if($hg){0x1244}elseif($pt){0x1294}else{0x144c}
    [BitConverter]::GetBytes(0x02080000).CopyTo($roamRam,($profile[3]-0x2000000))
    [BitConverter]::GetBytes([uint16]$map4).CopyTo($roamRam,(0x80000+$mapOffset))
    $ids4=if($hg){243,244,380,381}elseif($pt){481,488,491,146,145,144}else{481,488}
    for($j=0;$j -lt $ids4.Count;$j++){
     $slot4=$at4+20*$j
     $roamMap=if($hg -and $j -ge 2){89+$j}else{$map4+$j}
     [BitConverter]::GetBytes([uint32]$roamMap).CopyTo($roamRam,$slot4)
     [BitConverter]::GetBytes([uint16]$ids4[$j]).CopyTo($roamRam,($slot4+12))
     [BitConverter]::GetBytes(31 -shl 15).CopyTo($roamRam,($slot4+4))
     $roamRam[$slot4+8]=35
     $roamRam[$slot4+14]=55
     $roamRam[$slot4+16]=50
     $roamRam[$slot4+17]=128
     $roamRam[$slot4+18]=1
    }
    $readRoam4={ $p.UpdateTeam([string[]]$panelRead.Invoke($reader,@($roamRam.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null) }
    & $readRoam4
    if($t.GetField('currentRoute',$f).GetValue($p) -le 0){throw "Live route $code"}
    $group4=$t.GetField('roamers',$f).GetValue($p)
    $count4=if($pt){5}elseif($hg){3}else{$ids4.Count}
    $lastRoamer=if($code -eq "IPKJ"){380}else{$ids4[-1]}
    if($group4.Count -ne $count4 -or $group4[0][2] -ne $map4 -or $group4[0][5] -ne 6 -or $group4[0][6] -ne 10 -or $group4[0][8] -ne (31 -shl 25)){throw "roamer data $code $($group4.Count)"}
    $route4=$t.GetMethod('RoamerRoute',$f).Invoke($p,@($map4))
    if($route4 -ne $(if($hg){29}else{201})){throw "roamer route $code"}
    $view=$t.GetField('page',$f)
    $oldView=$view.GetValue($p)
    $view.SetValue($p,[Enum]::Parse($view.FieldType,'Menu'))
    & $pressPanel 35 207
    if($view.GetValue($p).ToString() -ne 'Map'){throw "roamer menu $code"}
    $preview=New-Object Drawing.Bitmap 328,234
    try{
     $p.DrawToBitmap($preview,$p.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$preview.Save((Join-Path $env:PRP_PREVIEW_DIR "roam-$code.png"))}
    }finally{$preview.Dispose()}
    & $pressPanel 33 (72+30*($count4-1))
    $chosen=$t.GetField('selectedRoamer',$f)
    if($chosen.GetValue($p) -ne $lastRoamer){throw "roamer select $code"}
    $roamRam[$at4+18]=0
    & $readRoam4
    if($t.GetField('roaming',$f).GetValue($p)[0] -ne $lastRoamer){throw "roamer selection lost $code"}
    & $pressPanel 290 47
    if($chosen.GetValue($p) -ne 0){throw "roamer return $code"}
    $view.SetValue($p,$oldView)
    $p.UpdateTeam($liveRows,$null)
   }
   if($bw){
    $roamAt=if($code -eq 'IRBJ'){0x23d524}else{0x23d530}
    $playerMap=if($code -eq 'IRBJ'){0x24f76c}else{0x24f78c}
    $species5=if($code -eq 'IRBJ'){641}else{642}
    ([byte[]](81,1,10,0,31,0,0,62,255,255,255,255,129,2,71,0,40,2,1)).CopyTo($ram,$roamAt)
    $ram[$roamAt+12]=$species5-512
    ([byte[]](81,1)).CopyTo($ram,$playerMap)
    $roamRead={ $panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject)) }
    $roamRows=[string[]](& $roamRead)
    if($roamRows -notcontains "roam $species5 337 337 40 71 2 10 4294967295 1040187423"){throw "roam read $code $($roamRows[-1])"}
    $p.UpdateTeam($roamRows,$null)
    if($t.GetField('currentRoute',$f).GetValue($p) -le 0){throw "Live BW route $code"}
    $view=$t.GetField('page',$f)
    $oldView=$view.GetValue($p)
    $view.SetValue($p,[Enum]::Parse($view.FieldType,'Menu'))
    & $pressPanel 35 207
    if($view.GetValue($p).ToString() -ne 'Map'){throw "roam menu $code"}
    $preview=New-Object Drawing.Bitmap 328,234
    try{
     $p.DrawToBitmap($preview,$p.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$preview.Save((Join-Path $env:PRP_PREVIEW_DIR "roam-$code.png"))}
    }finally{$preview.Dispose()}
    $view.SetValue($p,$oldView)
    $ram[$roamAt]=89
    $p.UpdateTeam([string[]](& $roamRead),$null)
    if($t.GetField('roaming',$f).GetValue($p)[1] -ne 345){throw "roam update $code"}
    $ram[$roamAt+17]=99
    $p.UpdateTeam([string[]](& $roamRead),$null)
    if($null -ne $t.GetField('roaming',$f).GetValue($p)){throw "stale roamer $code"}
    $ram[$roamAt+18]=0
    if((& $roamRead) -notcontains 'roam 0'){throw 'inactive roamer'}
    $p.UpdateTeam($liveRows,$null)
   }
   $stoneCheck=$t.GetMethod('EvolutionBadge',$f)
   foreach($stoneSpecies in 25,176,198,200,361){
    $stoneArgs=[object[]]@($stoneSpecies,(New-Object long[] 32).PSObject.BaseObject,$false)
    $stoneLabel=$stoneCheck.Invoke($p,$stoneArgs)
    if($stoneArgs[2] -ne ($stoneSpecies -ne 361)){throw "stone badge $code $stoneSpecies $stoneLabel"}
   }
   $p.UpdateTeam($badPocket,$null)
   if($t.GetField('stoneMask',$f).GetValue($p) -ne 0){throw "stale stones $code"}
   $p.UpdateTeam($liveRows,$null)
   if($code -in 'CPUJ','IPGJ','IPKJ'){
    if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne $expected){throw "Panel stats $code"}
    Test-StatsPages $p $t $f $code
   }
   # Keep the party and weather intact while only the opponent row disappears.
   $noFoe=[string[]]@($liveRows | Where-Object {$_ -notmatch '^(field[45]|double|triple) '})
   $rightRow=$noFoe[8]
   $noFoe[8]='-'
   $noFoe+=$(if($four){'field4 1 5'}else{'field5 3 0 0 0 2 5'})
   $p.UpdateTeam([string[]]($noFoe+@("double -1 $rightRow")),$null)
   if(!$t.GetField('hasWeather',$f).GetValue($p) -or $t.GetProperty('FirstFoe',$f).GetValue($p,$null) -ne 7){throw "Missing right-side weather $code"}
   $t.GetField('fieldPage',$f).SetValue($p,1)
   $p.UpdateTeam($noFoe,$null)
   if($t.GetField('weatherCaption',$f).GetValue($p) -or $t.GetField('fieldEffects',$f).GetValue($p).Count -or
      $t.GetField('fieldPage',$f).GetValue($p) -or !$t.GetField('slots',$f).GetValue($p)[0]){throw "Orphaned field $code"}
   foreach($errorType in 'missing','short','null-row','bad-flags'){
    $validSnapshot=[string[]]@($liveRows | Where-Object {$_ -notmatch '^field[45] '})
    $validSnapshot+=$(if($four){'field4 1 5'}else{'field5 0 0 0 0 2 5'})
    $p.UpdateTeam($validSnapshot,$null)
    $broken=[string[]]$validSnapshot.Clone()
    switch($errorType){
     'missing' {$broken=$null}
     'short' {$broken=[string[]]@('partial')}
     'null-row' {[Array]::Clear($broken,5,1)}
     'bad-flags' {$broken[9]='invalid'}
    }
    $p.UpdateTeam($broken,$null)
    if($t.GetField('weatherCaption',$f).GetValue($p) -or $t.GetField('liveBattlers',$f).GetValue($p).Count -or
       $t.GetProperty('FirstFoe',$f).GetValue($p,$null) -ne -1){throw "Stale battle $code $errorType"}
    $p.UpdateTeam($validSnapshot,$null)
    if(!$t.GetField('hasWeather',$f).GetValue($p) -or $t.GetProperty('FirstFoe',$f).GetValue($p,$null) -lt 6){throw "Missing restored battle $code $errorType"}
   }
   $p.UpdateTeam([string[]]@('partial'),$null)
   if(!$four -and $t.GetField('counts5',$f).GetValue($p)){throw "Stale Gen5 records $code"}
   if($t.GetField('gameCounters',$f).GetValue($p)){throw "Stale truncated report $code"}
   $p.UpdateTeam($liveRows,$null)
   if(!$t.GetField('gameCounters',$f).GetValue($p)){throw "Stats recovery $code"}
   if($four){
    if(($t.GetField("daycareData",$f).GetValue($p) -join ",") -ne "0,0,1,99,1,0,1"){throw "Care4 $code $($liveRows -like 'care *')"}
    $t.GetMethod("ShowCounters",$f).Invoke($p,@())
    $sv=$t.GetField("counterPanel",$f).GetValue($p)
    $bmp=New-Object Drawing.Bitmap $sv.Width,$sv.Height
    try{
     $trRam=$ram.Clone()
     $plat=$code -eq 'CPUJ'
     $general4=$partyAt-0x98
     if($plat){$general4-=8}
     $trAt=$general4+0x64
     if($plat){$trAt+=4}
     $dexAt=$general4+4+$(if($hg){0x12b8}elseif($plat){0x1328}else{0x12dc})
     $bpAt=$general4+$(if($hg){0x5bb8}elseif($plat){0x7234}else{0x65f8})
     [Array]::Clear($trRam,$dexAt,128)
     $trRam[$dexAt+61]=240
     $trRam[$dexAt+125]=255
     [BitConverter]::GetBytes(999999).CopyTo($trRam,($trAt+20))
     $trRam[$trAt+26]=255;$trRam[$trAt+31]=255
     [BitConverter]::GetBytes([uint16]123).CopyTo($trRam,($trAt+34))
     $trRam[$trAt+36]=59;$trRam[$trAt+37]=59
     [BitConverter]::GetBytes([uint16]987).CopyTo($trRam,$bpAt)
     $trRows=$panelRead.Invoke($reader,@($trRam.PSObject.BaseObject,$plain.PSObject.BaseObject))
     $p.UpdateTeam($trRows,$null)
     $trData=$t.GetField('trainer4',$f)
     $badgeCount=if($hg){16}else{8}
     if(($trData.GetValue($p) -join ',') -ne "446399,999999,$badgeCount,5,1,987"){throw "Trainer4 $code $($trRows -like 'trainer4 *')"}
     $trTab='counter3'
     $tab=$sv.Controls.Find($trTab,$true)[0]
     $tab.GetType().GetMethod("OnClick",$f).Invoke($tab,@([EventArgs]::Empty))
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "trainer4-$code.png"))}
     $trRam[$trAt+36]=60
     $p.UpdateTeam($panelRead.Invoke($reader,@($trRam.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null)
     if($trData.GetValue($p)){throw "Invalid trainer4 minutes $code"}
     $p.UpdateTeam($liveRows,$null)
     $tab=$sv.Controls.Find("counter1",$true)[0]
     $tab.GetType().GetMethod("OnClick",$f).Invoke($tab,@([EventArgs]::Empty))
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "care-$code.png"))}
    }finally{$bmp.Dispose();$sv.Dispose()}
   }
   if(!$four){
    if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne 'stats 45296 12345 2 3 1 2 85 4 5 6 7 9 10 11 12 13 14 15 16 18 19 20 21 1 123456 0 0 1'){throw "Gen5 stats $code $($liveRows[-1])"}
    $t.GetMethod('ShowCounters',$f).Invoke($p,@())
    $sv=$t.GetField('counterPanel',$f).GetValue($p)
    $bmp=New-Object Drawing.Bitmap $sv.Width,$sv.Height
    try{
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "stats-$code.png"))}
     if(($t.GetField('daycareData',$f).GetValue($p) -join ',') -ne '1,123456,0,0,1,1,0'){throw "Daycare species $code"}
     $brokenCare=$ram.Clone()
     $brokenCare[$careAt+20]=$brokenCare[$careAt+20] -bxor 1
     $badRows=$panelRead.Invoke($reader,@($brokenCare.PSObject.BaseObject,$plain.PSObject.BaseObject))
     if(!($badRows -contains 'care 1 123456 0 0 1 0 0')){throw "Daycare checksum fallback $code"}
     if(($t.GetField('counts5',$f).GetValue($p) -join ',') -ne '101,100,104,105,106,107,108,109,110,111,112,113,114,115,116,117,118,119,121,122,124,128,133,134'){throw "BW records $code"}
     $extraStats=$sv.Controls.Find('moreStats5',$true)[0]
     $extraStats.GetType().GetMethod('OnClick',$f).Invoke($extraStats,@([EventArgs]::Empty))
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "records-$code.png"))}
     $switchCounts=$t.GetMethod('ReadCounts5',$f)
     $switchCounts.Invoke($p,(,('counts5 '+(1..24 -join ' '))))
     if($extraStats.Text -notmatch '2/2'){throw "Stale 3-page navigation $code"}
     $switchCounts.Invoke($p,(,('counts5 '+(1..12 -join ' '))))
     if($extraStats.Text -match '2/'){throw "Stale 2-page navigation $code"}
     $switchCounts.Invoke($p,(,@($liveRows -match '^counts5 ')[0]))
     if($extraStats.Text -notmatch '2/3'){throw "Missing second page $code"}
     $step5=$t.GetField('stepCounterPage',$f).GetValue($p)
     $step5.Invoke(1)
     if($extraStats.Text -notmatch '3/3'){throw "Statistics next via pad $code"}
     $step5.Invoke(-1)
     if($extraStats.Text -notmatch '2/3'){throw "Statistics previous via pad $code"}
     $extraStats.GetType().GetMethod('OnClick',$f).Invoke($extraStats,@([EventArgs]::Empty))
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "links-$code.png"))}
     $hoverStats=[Windows.Forms.Control].GetMethod('OnMouseMove',$f)
     $counterTip=$t.GetField('tip',$f).GetValue($p)
     $largeRows=$t.GetField('counts5',$f).GetValue($p)
     $beforeValue=$largeRows[18]
     try{
      $largeRows[18]=999999999
      $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
      $hoverStats.Invoke($sv,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,($sv.Width-20),39,0)))
      if(!$counterTip.GetToolTip($sv).EndsWith((999999999).ToString('N0'))){throw "Missing full counter $code"}
      if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "links-wide-$code.png"))}
     }finally{$largeRows[18]=$beforeValue}
     $extraStats.GetType().GetMethod('OnClick',$f).Invoke($extraStats,@([EventArgs]::Empty))
     $detailList=$sv.Controls.Find('recordDetails5',$true)[0]
     $expectedSize=if($bw){53}else{62}
     if($detailList.Items.Count -ne $expectedSize){throw "Gen5 detail count $code $($detailList.Items.Count)"}
     $detailValues=$t.GetField('details5',$f).GetValue($p)
     if($detailValues[0] -ne 102 -or $detailValues[24] -ne (152*[int]$isSequel) -or $detailValues[25] -ne 65071 -or $detailValues[-1] -ne (65131*[int]$isSequel)){throw "Gen5 detail offsets $code"}
     if($detailList.Items.Contains(21) -eq $bw -or $detailList.Items.Contains(61) -eq $bw){throw "Gen5 sequel only $code"}
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save("$env:PRP_PREVIEW_DIR/details5-$code.png")}
     $detailList.SelectedIndex=17
     $detailList.TopIndex=16
     $selectionChanges=[Collections.Generic.List[int]]::new()
     $detailList.add_SelectedIndexChanged({$selectionChanges.Add($detailList.SelectedIndex)})
     $readExtra=$t.GetMethod('ReadCounts5',$f)
     $allRecords=@($liveRows -match '^counts5 ')[0]
     $readExtra.Invoke($p,(,$allRecords.Replace(' 65071 ',' 65535 ')))
     if($selectionChanges.Count -or $detailList.SelectedIndex -ne 17){throw "Selection reset during live update $code"}
     if($detailList.TopIndex -ne 16 -or $t.GetField('details5',$f).GetValue($p)[25] -ne 65535){throw "Gen5 scroll and upper bound $code"}
     $readExtra.Invoke($p,(,$allRecords.Replace(' 65071 ',' 65536 ')))
     if($t.GetField('details5',$f).GetValue($p) -or $detailList.Items.Count -ne 1 -or $t.GetField('counts5',$f).GetValue($p).Length -ne 24){throw "Invalid short record $code"}
     $readExtra.Invoke($p,(,('counts5 '+(1..24 -join ' '))))
     if($t.GetField('details5',$f).GetValue($p) -or $t.GetField('counts5',$f).GetValue($p).Length -ne 24){throw "Legacy 24 records $code"}
     $readExtra.Invoke($p,(,'counts5 1 2 3'))
     if($t.GetField('counts5',$f).GetValue($p)){throw "Truncated extra stats $code"}
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     $readExtra.Invoke($p,(,('counts5 '+(1..12 -join ' '))))
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     foreach($legacyPageClick in 1..2){
      $extraStats.GetType().GetMethod('OnClick',$f).Invoke($extraStats,@([EventArgs]::Empty))
      if($extraStats.Text -match '2/2'){throw "Legacy second page $code"}
     }
     $p.UpdateTeam($liveRows,$null)
     $subButton=$sv.Controls.Find('counter1',$true)[0]
     [Windows.Forms.Button].GetMethod('OnClick',$f).Invoke($subButton,@([EventArgs]::Empty))
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "subway-$code.png"))}
     $hoverStats.Invoke($sv,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,($sv.Width-20),39,0)))
     if($counterTip.GetToolTip($sv)){throw "Stale stats after switching to Subway $code"}
     $pwtTab=$sv.Controls.Find('counter3',$true)
     if($code -in 'IREJ','IRDJ'){
      if($pwtTab.Count -ne 1 -or ($t.GetField('pwtCounters',$f).GetValue($p) -join ',') -ne (500..528 -join ',')){throw "PWT records $code"}
      foreach($button in $pwtTab[0],$sv.Controls.Find('pwtSection',$true)[0]){
       [Windows.Forms.Button].GetMethod('OnClick',$f).Invoke($button,@([EventArgs]::Empty))
       $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
       if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "$($button.Name)-$code.png"))}
      }
      $pwtReader=$t.GetMethod('ReadPwt',$f)
      foreach($badPwt in 'pwt 5',('pwt '+((1..28+@(65536)) -join ' ')),$null){
       $pwtReader.Invoke($p,@($badPwt))
       if($null -ne $t.GetField('pwtCounters',$f).GetValue($p)){throw "Stale PWT $code"}
       $p.UpdateTeam($liveRows,$null)
       if($t.GetField('pwtCounters',$f).GetValue($p)[28] -ne 528){throw "PWT recovery $code"}
      }
     }elseif($pwtTab.Count -or ($liveRows -match '^pwt ')){throw "PWT on original BW $code"}
     $careButton=$sv.Controls.Find('counter2',$true)[0]
     [Windows.Forms.Button].GetMethod('OnClick',$f).Invoke($careButton,@([EventArgs]::Empty))
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "care-$code.png"))}
    }finally{$bmp.Dispose();$sv.Dispose()}
    $invalid=$ram.Clone()
    $invalid[$careAt+228]=1
    $invalid[$careAt+456]=2
    $p.UpdateTeam($panelRead.Invoke($reader,@($invalid.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null)
    $careStats=$t.GetField('gameCounters',$f).GetValue($p)
    if($careStats.Length -ne 28 -or $careStats[26] -ne 55 -or $careStats[27] -ne 0){throw "Day Care slot update $code"}
    foreach($idx in 455,228){
     $invalid[$careAt+$idx]=255
     $p.UpdateTeam($panelRead.Invoke($reader,@($invalid.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null)
     $careStats=$t.GetField('gameCounters',$f).GetValue($p)
     if($careStats.Length -ne 23 -or $careStats[6] -ne 85){throw "Invalid Day Care data affected subway $code"}
     $invalid[$careAt+$idx]=0
    }
    $invalid[$partyAt+0x61e]=60
    $p.UpdateTeam($panelRead.Invoke($reader,@($invalid.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null)
    if($t.GetField('gameCounters',$f).GetValue($p)){throw "Stale BW stats $code"}
    $p.UpdateTeam($liveRows,$null)
   }
   if($code -in 'ADAJ','APAJ'){
    if($liveRows[-1] -ne $dpExpected -or ('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne $dpExpected){throw "DP counters $code"}
    $t.GetMethod('ShowCounters',$f).Invoke($p,@())
    $stepsDP=$t.GetProperty('Steps',$f)
    if($stepsDP.GetValue($p) -ne 500005){throw "DP steps $code"}
    $readDp=$t.GetMethod('ReadCounters',$f)
    foreach($fault in @(@(12,1000000000,12),@(22,10000,18),@(24,-1,23),@(25,65536,25),@(26,1000000000,26),@(27,-1,26))){
     $parts=$dpExpected.Split(' ')
     $parts[1+$fault[0]]=[string]$fault[1]
     $readDp.Invoke($p,(,($parts -join ' ')))
     if($t.GetField('gameCounters',$f).GetValue($p).Length -ne $fault[2] -or $stepsDP.GetValue($p) -ne 500005){throw "DP counter group $code $fault"}
     $readDp.Invoke($p,(,$dpExpected))
    }
    $t.GetMethod('ResetSteps',$f).Invoke($p,@())
    if($stepsDP.GetValue($p) -ne 0){throw "DP reset $code"}
    $t.GetMethod('ResetSteps',$f).Invoke($p,@())
    if($stepsDP.GetValue($p) -ne 500005){throw "DP resume $code"}
    $dpView=$t.GetField('counterPanel',$f).GetValue($p)
    $bitmap=New-Object Drawing.Bitmap $dpView.Width,$dpView.Height
    try{
     $dpView.DrawToBitmap($bitmap,$dpView.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bitmap.Save((Join-Path $env:PRP_PREVIEW_DIR "stats-$code.png"))}
     $moreDP=$dpView.Controls.Find('counter2',$true)[0]
     $click.Invoke($moreDP,@([EventArgs]::Empty))
     $dpView.DrawToBitmap($bitmap,$dpView.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bitmap.Save((Join-Path $env:PRP_PREVIEW_DIR "link-$code.png"))}
     $nextDP=$dpView.Controls.Find('moreStats4',$true)[0]
     $click.Invoke($nextDP,@([EventArgs]::Empty))
     $dpList=$t.GetField('recordList5',$f).GetValue($p)
     if($dpList.Items.Count -ne 10 -or ($t.GetField('details5',$f).GetValue($p) -join ',') -ne '9046,9063,9064,9065,9066,500023,500028,65535,500019,500024'){throw "DP 16-bit stats $code"}
     $dpView.DrawToBitmap($bitmap,$dpView.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bitmap.Save((Join-Path $env:PRP_PREVIEW_DIR "extra-$code.png"))}
     $dpList.TopIndex=9
     if($dpList.GetItemRectangle(9).Bottom -gt $dpList.ClientSize.Height){throw "DP trade counter clipped $code"}
     if($env:PRP_PREVIEW_DIR){
      $dpView.DrawToBitmap($bitmap,$dpView.ClientRectangle)
      $bitmap.Save((Join-Path $env:PRP_PREVIEW_DIR "extra-bottom-$code.png"))
     }
     foreach($idDraw in 23,28){
      $badDraw=$ram.Clone()
      [BitConverter]::GetBytes([uint32]1000000000).CopyTo($badDraw,($dpBase+4*$idDraw))
      $p.UpdateTeam($panelRead.Invoke($reader,@($badDraw.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null)
      if($dpList.Items.Count -ne 5 -or $t.GetField('gameCounters',$f).GetValue($p).Length -ne 23){throw "DP legacy record fallback $code $idDraw"}
      $p.UpdateTeam($liveRows,$null)
      if($dpList.Items.Count -ne 10){throw "DP record recovery $code $idDraw"}
     }
     $badExtra=$ram.Clone()
     [BitConverter]::GetBytes([uint16]10000).CopyTo($badExtra,($dpBase+176+44))
     $p.UpdateTeam($panelRead.Invoke($reader,@($badExtra.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null)
     if($t.GetField('details5',$f).GetValue($p) -or $t.GetField('gameCounters',$f).GetValue($p).Length -ne 18){throw "Stale DP extras $code"}
     $click.Invoke($nextDP,@([EventArgs]::Empty))
     $badBattle=$ram.Clone()
     $badBattle[$dpBase+4*26+3]=255
     $p.UpdateTeam($panelRead.Invoke($reader,@($badBattle.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null)
     if($t.GetField('gameCounters',$f).GetValue($p).Length -ne 12){throw "Stale DP link stats $code"}
     $dpView.DrawToBitmap($bitmap,$dpView.ClientRectangle)
    }finally{$bitmap.Dispose();$dpView.Dispose()}
    $invalid=$ram.Clone()
    $invalid[$dpBase+3]=255
    $p.UpdateTeam($panelRead.Invoke($reader,@($invalid.PSObject.BaseObject,$plain.PSObject.BaseObject)),$null)
    if($t.GetField('gameCounters',$f).GetValue($p)){throw "Stale DP counters $code"}
    $p.UpdateTeam($liveRows,$null)
   }
   $counts=$t.GetField('encounterStats',$f).GetValue($p)[1]
   $individuals=$counts.GetType().GetField('individuals',$f).GetValue($counts)
   $before=$individuals.Count
   if(!$four){
    if($liveRows[3] -notmatch '^1 22 6 0 20 280 32 44 51 67 9 ' -or $liveRows[8] -match ' 280 32 ' -or $plain[3] -notmatch '^1 22 5 0 20 0 0 0 0 0 12 '){throw "Gen5 player battle stats $code"}
    $ram[0x300018]=5
    $ram[0x3000f2]=0
    $partial=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))
    if($partial[3] -notmatch '^1 22 5 0 20 0 0 0 0 0 9 '){throw "Gen5 partial stats $code"}
    $ram[0x3000f2]=44
   }
   $p.UpdateTeam($liveRows,$null)
   if($code -in 'CPUJ','IPGJ','IPKJ'){
    if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne $expected){throw "Panel stats $code"}
    Test-StatsPages $p $t $f $code
   }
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
   $saltSlot=$t.GetMethod('TargetSlot',$f).Invoke($p,@(0))
   $saltTarget=$t.GetMethod('ViewedTarget',$f).Invoke($p,@($saltSlot))
   $saltStatus=if($saltTarget.Length -in 34,41){-2}else{-1}
   $oldStatus=$saltTarget[$saltStatus]
   try{
    if($power.Invoke($p,@(265,$activeMon.PSObject.BaseObject,0,'60')) -ne '60'){throw "burn Smelling Salts $code"}
    $saltTarget[$saltStatus]=if($four){64}else{1}
    if($power.Invoke($p,@(265,$activeMon.PSObject.BaseObject,0,'60')) -ne '120'){throw "paralysis Smelling Salts $code"}
   }finally{$saltTarget[$saltStatus]=$oldStatus}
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
    $wildRam=$ram.Clone()
    $wildRam[0x30020c]=1
    [BitConverter]::GetBytes([uint16]321).CopyTo($wildRam,0x300346)
    $wildSample=$panelRead.Invoke($reader,@($wildRam.PSObject.BaseObject,$plain.PSObject.BaseObject))
    $trainerRam=$wildRam.Clone()
    [Array]::Clear($trainerRam,$enemyAt+$step,5*$step)
    $trainerByte=$rootAt-0x7a
    $trainerRam[$trainerByte]=1
    $trainerSample=$panelRead.Invoke($reader,@($trainerRam.PSObject.BaseObject,$plain.PSObject.BaseObject))
    if($wildSample -notcontains 'wild-encounter' -or $trainerSample -contains 'wild-encounter'){throw "Gen5 trainer marker $code $wildSample"}
    if($wildSample -notcontains 'battle-turn 322' -or ($trainerSample -match '^battle-turn ')){throw "Gen V turn $code"}
    $checkBattleTurn5={
     param($snapshot,$expected)
     $sample=$snapshot.Clone()
     $sample[0x30020c]=1
     $main5=$rootAt-0xcc
     $server5=0x310000
     $flow5=0x320000
     foreach($link in @(@(($main5+8),$server5),@(($server5+4),$main5),@(($server5+8),($rootAt-4)),@(($server5+0x44),$flow5))){
      [BitConverter]::GetBytes([int](0x2000000+$link[1])).CopyTo($sample,$link[0])
     }
     [BitConverter]::GetBytes([int]($expected-1)).CopyTo($sample,($flow5+16))
     $readTurn5={ $panelRead.Invoke($reader,@($sample.PSObject.BaseObject,$null)) -match '^battle-turn ' }
     $actualTurn5=@(& $readTurn5)
     if($actualTurn5.Count -ne 1 -or $actualTurn5[0] -ne "battle-turn $expected"){throw "Server turn $code $expected $actualTurn5"}
     # The lead switches. A fresh battler's counter must not reset the battle.
     [Array]::Copy($sample,0x300200,$sample,0x330000,0x148)
     [BitConverter]::GetBytes([int]0x2330000).CopyTo($sample,($rootAt+28))
     $sample[0x330146]=0
     $sample[0x330147]=0
     if((& $readTurn5) -notcontains "battle-turn $expected"){throw "Turn after switch $code"}
     foreach($badAt in ($server5+4),($server5+8),($server5+0x44),($flow5+16)){
      $save5=$sample[$badAt]
      $sample[$badAt]=255
      if($badAt -eq $flow5+16){$sample[$badAt+2]=1}
      if((& $readTurn5) -contains "battle-turn $expected"){throw "Stale turn $code $badAt"}
      $sample[$badAt]=$save5
     }
    }
    & $checkBattleTurn5 $wildRam 15
    & $checkBattleTurn5 $trainerRam 1
    & $checkWildLog $wildSample $trainerSample $(if($bw){'location 337'}else{'location 437'})
    $modeAt=if($bw){$enemyAt+0x3b604}else{$enemyAt+0x3c530}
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
   if(!$four){
    & $checkBattleTurn5 $ram 42
    foreach($difference in 0,12,56,65){
     $newPid=if($difference){22}else{0}
     $duplicateRam=$ram.Clone()
     $replacement=[byte[]]$ram[$partyAt..($partyAt+$step-1)]
     $words.Invoke($null,@($replacement.PSObject.BaseObject,136,20,[uint32]21))
     if($difference){
      # Same species and PID, different OT, IVs or Gen V nature.
      $words.Invoke($null,@($replacement.PSObject.BaseObject,8,128,[uint32]1))
      $replacement[$difference]=1
      $checksum=if($difference -eq 65){257}else{2}
      [BitConverter]::GetBytes([uint16]$checksum).CopyTo($replacement,6)
      $words.Invoke($null,@($replacement.PSObject.BaseObject,8,128,[uint32]$checksum))
     }
     $replacement[0]=$newPid
     $words.Invoke($null,@($replacement.PSObject.BaseObject,136,20,[uint32]$newPid))
     $replacement.CopyTo($duplicateRam,$partyAt)
     $replacement.CopyTo($duplicateRam,$ownAt)
     $verified=$panelRead.Invoke($reader,@($duplicateRam.PSObject.BaseObject,$null))
     if($verified[9] -notmatch '^1 ' -or $verified[10] -notmatch '^double 0 1 24 '){throw "Double identity $code PID=$newPid $($verified[9]) $($verified[10])"}
    }
    $cloneRam=$ram.Clone()
    [Array]::Copy($ram,$partyAt+$step,$cloneRam,$partyAt,$step)
    [Array]::Copy($ram,$ownAt+$step,$cloneRam,$ownAt,$step)
    $unresolved=$panelRead.Invoke($reader,@($cloneRam.PSObject.BaseObject,$null))
    if($unresolved -contains 'formation5 double'){throw "Ambiguous party identity $code"}
   }
   $p.UpdateTeam($pairRows,$null)
   $t.GetField('pick',$f).SetValue($p,1)
   if($power.Invoke($p,@(386,$activeMon.PSObject.BaseObject,0,'0')) -ne '200/80'){throw "double punishment $code"}
   if(!$four){
    $pinAllowed=$t.GetField('allowPin',$f)
    $oldPin=$pinAllowed.GetValue($p)
    $pinAllowed.SetValue($p,$true)
    $pinTest=$t.GetMethod('TogglePin',$f)
    $currentPick=$t.GetField('pick',$f)
    foreach($ours in 0,1){
     foreach($theirs in 0,1){
      $partial=$ram.Clone()
      [Array]::Clear($partial,($rootAt+4*(1-$ours)),4)
      [Array]::Clear($partial,($rootAt+28+4*(1-$theirs)),4)
      $p.UpdateTeam($panelRead.Invoke($reader,@($partial.PSObject.BaseObject,$null)),$null)
      if($t.GetProperty('FirstFoe',$f).GetValue($p,$null) -ne 6+$theirs -or $t.GetProperty('FirstAlly',$f).GetValue($p,$null) -ne 1-$ours){throw "Double survivors $code $ours $theirs"}
      $currentPick.SetValue($p,(1-$ours))
      $t.GetMethod('CycleBattler',$f).Invoke($p,@(1))
      if($currentPick.GetValue($p) -ne 1-$ours -or $t.GetProperty('TargetCount',$f).GetValue($p,$null) -ne 2){throw "Double cycling $code $ours $theirs"}
      $pinTest.Invoke($p,@((6+$theirs)))
      if($currentPick.GetValue($p) -ne 6){throw "Pin survivor $code"}
      $pinTest.Invoke($p,@(6))
      if($currentPick.GetValue($p) -ne 6+$theirs){throw "Release survivor $code"}
     }
    }
    $pinAllowed.SetValue($p,$oldPin)
    $p.UpdateTeam($pairRows,$null)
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
    & $checkBattleTurn5 $ram 322
    $trio=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$null))
    # Rebase from upstream MemoryAddresses.lua rather than duplicating
    # PartyReader's enemy-relative offsets in every regional fixture.
    $allProfiles=$readerType.GetField('profiles',$f).GetValue($reader)
    $regionalCount=0
    foreach($region in $allProfiles.Keys){
     if($region.Length -ne 4 -or $region.Substring(0,3) -ne $code.Substring(0,3)){continue}
     $regionalCount++
     $localeReader=[Activator]::CreateInstance($readerType,$f,$null,@($region),$null)
     $player=$allProfiles[$region][1]-0x2000000
     $foe=$allProfiles[$region][2]-0x2000000
     if($bw){
      $shift=$player-0x2349b4
      $baseOwn=0x26a794+$shift
      $baseRoot=0x269838+$shift
      $format=0x2a62f8+$shift
     }else{
      $shift=$player-0x19728
      $baseOwn=0x53610+$shift
      $baseRoot=0x526a8+$shift
      $format=0x900a0+$shift
     }
     $regional=New-Object byte[] 4194304
     $regional[$player-4]=3
     [Array]::Copy($ram,$partyAt,$regional,$player,660)
     [Array]::Copy($ram,$ownAt,$regional,$baseOwn,660)
     # Re-encode a changed held item so the active lead checksum differs.
     $leadSum=[BitConverter]::ToUInt16($regional,($baseOwn+6))
     $words.Invoke($null,@($regional.PSObject.BaseObject,($baseOwn+8),128,[uint32]$leadSum))
     $regional[$baseOwn+10]=1
     $leadSum++
     [BitConverter]::GetBytes([uint16]$leadSum).CopyTo($regional,($baseOwn+6))
     $words.Invoke($null,@($regional.PSObject.BaseObject,($baseOwn+8),128,[uint32]$leadSum))
     [Array]::Copy($ram,$enemyAt,$regional,$foe,660)
     [Array]::Copy($ram,$rootAt,$regional,$baseRoot,56)
     [Array]::Copy($ram,0x300000,$regional,0x300000,3072)
     foreach($pos in 0..5){
      $livePos=0x300000+512*$pos
      $oldBase=if($pos%2){$enemyAt}else{$ownAt}
      $newBase=if($pos%2){$foe}else{$baseOwn}
      $memberPtr=[BitConverter]::ToInt32($ram,$livePos)-$oldBase+$newBase
      [BitConverter]::GetBytes($memberPtr).CopyTo($regional,$livePos)
     }
     $regional[$baseRoot-0x7a]=1
     foreach($pos in 1,3,5){$regional[0x300000+512*$pos+12]=1}
     foreach($style in 0..3){
      $regional[$format]=$style
      $snapshot5=$panelRead.Invoke($localeReader,@($regional.PSObject.BaseObject,$null))
      $expectedOrder=if($style -eq 0){'0 -1 -1'}elseif($style -eq 1){'0 1 -1'}else{'0 1 2'}
      if($snapshot5 -notcontains "trainer-active $expectedOrder"){throw "Regional trainer order $region $style"}
      if(!($snapshot5 -match '^trainer-party 1 0 1 5 1 5 1 5$')){throw "Regional trainer $region $style $($snapshot5 -match '^trainer-party')"}
      if($snapshot5[8] -notmatch '^1 23 ' -or $snapshot5[9] -notmatch '^1 ' -or
         ($snapshot5 -contains 'formation5 double') -ne ($style -eq 1) -or
         ($snapshot5 -contains 'formation5 triple') -ne ($style -eq 2) -or
         [bool]($snapshot5 -match '^double 0 1 24 ') -ne ($style -ge 1) -or
         [bool]($snapshot5 -match '^triple 2 1 26 ') -ne ($style -ge 2)){
       throw "Regional battle layout $region $style"
      }
     }
     if($region -eq $code){
      # The alternate BW/B2W2 battle table must use the same physical slot
      # for its checksum-validated identity comparison.
      $regionalEgg=$regional.Clone()
      $regionalEgg[$format]=0
      $firstEgg.CopyTo($regionalEgg,$player)
      $firstEgg.CopyTo($regionalEgg,$baseOwn)
      $alternate=$panelRead.Invoke($localeReader,@($regionalEgg.PSObject.BaseObject,$null))
      if($alternate[2] -ne '-' -or $alternate[9] -notmatch '^1 ' -or
         $alternate -notcontains 'trainer-active 0 -1 -1'){throw "NDS egg regional layout $region"}
     }
     $regional[$format]=1
     $regional[0x300610]=0
     $faintedPair=$panelRead.Invoke($localeReader,@($regional.PSObject.BaseObject,$null))
     if(!($faintedPair -match '^trainer-party 1 2 1 5 1 5 1 5$')){throw "Right foe HP $region $($faintedPair -match '^trainer-party')"}
     [Array]::Copy($regional,0x300200,$regional,0x300600,4)
     $badPair=$panelRead.Invoke($localeReader,@($regional.PSObject.BaseObject,$null))
     if($badPair -match '^trainer-party '){throw "Duplicate slot $region"}
    }
    if($regionalCount -ne 7){throw "Missing regional profiles $code"}
    if($trio[11] -notmatch '^triple 2 1 26 '){throw "triple slot snapshot $code"}
    $p.UpdateTeam($trio,$null)
    $multiRam=$ram.Clone()
    foreach($pos in 0..5){
     $multiRam[$rootAt+24+28*$pos]=1
     $addr=0x300000+$pos*512
     [BitConverter]::GetBytes((0x2000000+$addr)).CopyTo($multiRam,($rootAt+28*$pos))
     $multiRam[$addr+12]=1
     $multiRam[$addr+0xf8]=10
     $multiRam[$addr+0xf9]=15
     $multiRam[$addr+0x30]=5
    }
    $multiRam[$rootAt-0x7a]=1
    $multiRows=$panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null))
    if($multiRows -match '^trainer-party '){throw "Multi trainer $code"}
    if($multiRows[10] -notmatch '^double -1 1 24 ' -or $multiRows[11] -notmatch '^triple -1 1 26 '){throw "Multi foes $code"}
    $p.UpdateTeam($multiRows,$null)
    $team5=$t.GetField('slots',$f).GetValue($p)
    if($team5[8][1] -ne 26 -or $team5[7][1] -ne 24 -or $t.GetField('partner',$f).GetValue($p) -ne -1){throw "NPC partner $code"}
    $liveMeta=$t.GetMethod('MemberData',$f)
    if($liveMeta.Invoke($p,(,$team5[8]))[3] -ne 15 -or $team5[8][39] -ne 5){throw "Live gen5 status $code"}
    # BattleMon weight, ability, item and form are per-position, including NPC battles.
    foreach($width5 in 2,3){
     foreach($remain5 in 0..($width5-1)){
      $alone5=$multiRam.Clone()
      if($width5 -eq 2){$alone5[$rootAt+24+28*4]=0}
      foreach($col5 in 0..($width5-1)){
       if($col5 -ne $remain5){[Array]::Clear($alone5,($rootAt+28+56*$col5),4)}
      }
      $p.UpdateTeam($panelRead.Invoke($reader,@($alone5.PSObject.BaseObject,$null)),$null)
      $t.GetField('pick',$f).SetValue($p,1)
      if($t.GetProperty('FoeColumns',$f).GetValue($p,$null) -ne $width5 -or
         $t.GetProperty('TargetCount',$f).GetValue($p,$null) -ne $width5 -or
         $t.GetField('partner',$f).GetValue($p) -ne -1 -or $t.GetField('thirdPartner',$f).GetValue($p) -ne -1 -or
         $t.GetMethod('OutOfReach',$f).Invoke($p,@(33,6))){throw "Multi formation $code $width5 $remain5"}
      foreach($col5 in 0..2){
       if(($null -ne $team5[6+$col5]) -ne ($col5 -eq $remain5)){throw "Multi survivor $code $width5 $remain5 $col5"}
      }
      $t.GetMethod('FocusFoe',$f).Invoke($p,@((6+$remain5)))
      if($t.GetMethod('TargetSlot',$f).Invoke($p,@(0)) -ne 6+$remain5){throw "Multi focus $code"}
      $t.GetMethod('FocusFoe',$f).Invoke($p,@(-1))
     }
    }
    $p.UpdateTeam($multiRows,$null)
    $tabWidth=$p.Width
    $tabEdge=$t.GetMethod('TabEdge',$f)
    $tabHit=$t.GetMethod('Hit',$f)
    try{
     foreach($tw in 300,301,328,355){
      $p.Width=$tw
      foreach($idx in 0..8){
       $x0=$tabEdge.Invoke($p,@($idx))
       $x1=$tabEdge.Invoke($p,@(($idx+1)))
       if($x1-$x0 -lt 26 -or $x1 -gt $tw-58){throw "Triple width $code $tw $idx"}
       $expected=if($idx -ge 6){@(6,49,57)[$idx-6]}elseif($team5[$idx]){$idx}else{-1}
       foreach($px in $x0,($x1-1)){
        if($tabHit.Invoke($p,@($px,10)) -ne $expected){throw "Triple tab bounds $code $tw $idx $px"}
       }
      }
      $tabPic=New-Object Drawing.Bitmap $tw,$p.Height
      try{$p.DrawToBitmap($tabPic,$p.ClientRectangle)}finally{$tabPic.Dispose()}
     }
    }finally{$p.Width=$tabWidth}
    $posRam=$multiRam.Clone()
    foreach($column in 0..2){$posRam[0x300200+1024*$column+0x13e]=69}
    foreach($column in 0,2,1){
     foreach($j in 0..2){$posRam[0x300200+1024*$j+0x1f2]=if($j -eq $column){4}else{0}}
     $posData=$panelRead.Invoke($reader,@($posRam.PSObject.BaseObject,$null))
     $p.UpdateTeam($posData,$null)
     $posLinks=$t.GetField('fieldMoves',$f).GetValue($p)
     $posRows=@($posLinks.Keys | Where-Object {$posLinks[$_] -eq 164})
     $posIndex=$t.GetField('firstEffect',$f).GetValue($p)[@(1,3,7)[$column]]
     if($posRows.Count -ne 1 -or $posIndex -ne $posRows[0]){throw "Substitute column $code $column"}
     $posText=$t.GetField('fieldEffects',$f).GetValue($p)[$posIndex]
     if(!$posText.Contains(" $($column+1)    ")){throw "Substitute column text $code $posText"}
    }
    $p.UpdateTeam($multiRows,$null)
    $liveAt=0x300200
    $liveWeight=$t.GetMethod('Weight',$f)
    $power5=$t.GetMethod('WeightPower',$flags)
    foreach($sample in @(@(1500,0,0,1500,'100'),@(500,0,0,500,'80'),@(1,135,539,1,'20'),@(501,134,539,501,'80'),@(501,103,539,501,'80'),@(501,135,539,125,'40'),@(65535,135,539,69,'20'))){
     [BitConverter]::GetBytes([uint16]$sample[0]).CopyTo($multiRam,($liveAt+0x13e))
     $multiRam[$liveAt+0x13c]=$sample[1]
     [BitConverter]::GetBytes([uint16]$sample[2]).CopyTo($multiRam,($liveAt+0x12))
     $now=$panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null))
     $p.UpdateTeam($now,$null)
     $hg5=$liveWeight.Invoke($p,(,$team5[6]))
     if($hg5 -ne $sample[3] -or $power5.Invoke($null,@(447,0,$hg5)) -ne $sample[4]){throw "Live weight $code $hg5 $sample"}
     if($liveWeight.Invoke($p,(,$team5[8])) -ne 69){throw "Weight crossed positions $code"}
    }
    [BitConverter]::GetBytes([uint16]500).CopyTo($multiRam,($liveAt+0x13e))
    foreach($condition5 in @(@(134,1,0,250,1),@(134,1,2,500,3),@(134,0,2,1000,2),@(103,0,0,500,2),@(103,1,0,250,1),@(134,8,8,500,0))){
     $multiRam[$liveAt+0x13c]=$condition5[0]
     $multiRam[$liveAt+0x5c]=$condition5[1]
     $multiRam[$liveAt+0x68]=$condition5[2]
     $p.UpdateTeam($panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null)),$null)
     $state5=$t.GetMethod('InactiveEffects',$f).Invoke($p,(,$team5[6]))
     if($liveWeight.Invoke($p,(,$team5[6])) -ne $condition5[3] -or $state5 -ne $condition5[4]){throw "Gen5 effect flags $code $condition5"}
    }
    $subRam=$multiRam.Clone()
    $baseSub=$liveAt
    $allyRam=$subRam.Clone()
    foreach($volatileState in 2,0){
     $allyRam[0x30013e]=69 # Valid BattleMon weight enables the active5 payload.
     $allyRam[0x300034]=$volatileState
     $p.UpdateTeam(($panelRead.Invoke($reader,@($allyRam.PSObject.BaseObject,$null))),$null)
     $activeParty=$t.GetField('slots',$f).GetValue($p)
     $leadNow=$t.GetField('lead',$f).GetValue($p)
     if($leadNow -lt 0 -or (& $testMedicine $activeParty[$leadNow] 156) -ne ($volatileState -gt 0) -or (& $testMedicine $activeParty[6] 156)){throw "NDS Persim $code $leadNow $volatileState"}
    }
    $confusion5=$subRam.Clone()
    foreach($test5 in @(@(0,0),@(2,0),@(10,5),@(8,5),@(0,0))){
     $confusion5[$baseSub+0x34]=$test5[0]
     $confusion5[$baseSub+0x1f2]=$test5[1]
     $p.UpdateTeam(($panelRead.Invoke($reader,@($confusion5.PSObject.BaseObject,$null))),$null)
     $liveTeam=$t.GetField('slots',$f).GetValue($p)
     $liveEffects=$t.GetField('fieldEffects',$f).GetValue($p)
     $confused=[int](($test5[0] -band 7) -ne 0)
     $substitute=[int]($test5[1] -gt 0)
     if($liveEffects.Count -ne ($confused+$substitute) -or $t.GetField('fieldMoves',$f).GetValue($p).ContainsValue(164) -ne [bool]$substitute){throw "Gen V confusion $code $test5 $liveEffects"}
     if(($t.GetMethod('InactiveEffects',$f).Invoke($p,(,$liveTeam[1])) -band 64) -or
        ($t.GetMethod('InactiveEffects',$f).Invoke($p,(,$liveTeam[6])) -band 64) -ne 64*$confused){throw "Gen V confusion position $code"}
    }
    foreach($hpSub in 0,5,0){
     $subRam[$baseSub+0x1f2]=$hpSub
     $p.UpdateTeam(($panelRead.Invoke($reader,@($subRam.PSObject.BaseObject,$null))),$null)
     $subSlots=$t.GetField('slots',$f).GetValue($p)
     if($t.GetMethod('BehindSubstitute',$f).Invoke($p,(,$subSlots[6])) -ne ($hpSub -gt 0)){throw "Substitute HP $code $hpSub"}
     if($t.GetMethod('BehindSubstitute',$f).Invoke($p,(,$subSlots[1]))){throw "Substitute leak $code"}
     $subLinks=$t.GetField('fieldMoves',$f).GetValue($p)
     $subRows=@($subLinks.Keys | Where-Object {$subLinks[$_] -eq 164})
     if($subRows.Count -ne [int]($hpSub -gt 0)){throw "Substitute link $code $hpSub"}
     if($hpSub){
      $subText=$t.GetField('fieldEffects',$f).GetValue($p)[$subRows[0]]
      if(!$subText.EndsWith($t.GetField('moves',$f).GetValue($p)[164])){throw "Substitute label $code"}
     }
     $subTarget=$subSlots[6]
     $subOld=$subTarget[-2]
     try{
      foreach($moveSub in 265,358){
       $subTarget[-2]=if($moveSub -eq 265){if($four){64}else{1}}else{if($four){1}else{2}}
       $expectSub=if($hpSub){'60'}else{'120'}
       $subPower=$power.Invoke($p,@($moveSub,$subSlots[1].PSObject.BaseObject,0,'60'))
       if(($subPower -split '/')[0] -ne $expectSub){throw "Substitute power $code $moveSub $hpSub $subPower"}
      }
     }finally{$subTarget[-2]=$subOld}
    }
    $sturdyRam=$multiRam.Clone()
    $sturdyRam[$liveAt+0x13c]=5
    foreach($off in 0,1,0){
     $sturdyRam[$liveAt+0x5c]=$off
     $p.UpdateTeam($panelRead.Invoke($reader,@($sturdyRam.PSObject.BaseObject,$null)),$null)
     $block=$t.GetMethod('SturdyBlocks',$f).Invoke($p,@(65,$team5[6].PSObject.BaseObject))
     if($block -ne ($off -eq 0)){throw "Suppressed Sturdy $code $off"}
    }
    $field5=$partyAt-$(if($bw){0x3e600}else{0x40ae4})
    $skyRam=$ram.Clone()
    $type5=$t.GetMethod('MoveType',$f)
    $pow5=$t.GetMethod('MovePower',$f)
    $skyCaption=$t.GetField('weatherCaption',$f)
    foreach($sky5 in @(@(1,5,9),@(2,8,10),@(3,1,14),@(4,255,5),@(5,5,0),@(1,9,0),@(2,0,0))){
     $skyRam[$field5]=$sky5[0]
     $skyRam[$field5+4]=$sky5[1]
     $p.UpdateTeam($panelRead.Invoke($reader,@($skyRam.PSObject.BaseObject,$null)),$null)
     $user5=$team5[1].PSObject.BaseObject
     $want5=if($sky5[2]){'100'}else{'50'}
     if($type5.Invoke($p,@(311,$user5)) -ne $sky5[2] -or $pow5.Invoke($p,@(311,$user5,0,'50')) -ne $want5){throw "Gen5 Weather Ball $code $sky5"}
     CheckWeatherAccuracy $p $user5 $sky5[2] @(87,59,542)
     if($skyCaption.GetValue($p) -match '255' -or (!$sky5[2] -and $skyCaption.GetValue($p))){throw "Gen5 weather caption $code $sky5"}
    }
    $skyRam[$field5]=2
    $skyRam[$field5+4]=5
    foreach($side5 in 4,5){
     $end5=0x300000+512*$side5
     $skyRam[$end5+12]=1
     $skyRam[$end5+0x13e]=69
     foreach($air5 in @(@(76,0,7,0),@(13,0,7,0),@(76,1,7,10),@(76,0,0,10),@(65,0,7,10))){
      $skyRam[$end5+0x13c]=$air5[0]
      $skyRam[$end5+0x5c]=$air5[1]
      $skyRam[$end5+16]=$air5[2]
      $p.UpdateTeam($panelRead.Invoke($reader,@($skyRam.PSObject.BaseObject,$null)),$null)
      if($type5.Invoke($p,@(311,$team5[1].PSObject.BaseObject)) -ne $air5[3]){throw "Gen5 third column weather $side5 $code $air5"}
     }
    }
    foreach($side5 in 0,28){[Array]::Clear($skyRam,($rootAt+$side5),4)}
    $p.UpdateTeam($panelRead.Invoke($reader,@($skyRam.PSObject.BaseObject,$null)),$null)
    if($type5.Invoke($p,@(311,$team5[2].PSObject.BaseObject)) -ne 10){throw "Gen5 weather after left faint $code"}
    $versus5=$t.GetMethod('LiveMatchup',$f)
    $links5=$t.GetField('fieldMoves',$f).GetValue($p)
    $multiRam[$liveAt+0x13c]=26
    foreach($entry5 in @(@(1,0),@(2,1),@(6,3),@(7,4))){
     $offset5=$field5+4*$entry5[0]
     $multiRam[$offset5+0x148]=1
     $multiRam[$offset5+0x28]=42
     $multiRam[$offset5+0x48]=$entry5[1]
    }
    $rows5=$panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null))
    $mapping5=[IO.MemoryMappedFiles.MemoryMappedFile]::CreateNew("PokeRNGPilot.NDS.$PID",8200*8)
    $bridge5=$mapping5.CreateViewAccessor()
    $process5=[Diagnostics.Process]::GetCurrentProcess()
    try{
     $packed5=([uint64]0x1535 -shl 50)
     $shifts5=0,4,8,11,14,17,20,22,24
     $vals5=8,7,5,4,4,3,3,2,1
     for($i5=0;$i5 -lt 9;$i5++){$packed5=$packed5 -bor ([uint64]$vals5[$i5] -shl $shifts5[$i5])}
     $packed5=$packed5 -bor ([uint64]2 -shl 25)
     $bridge5.Write(8199*8,[uint64]$packed5)
     $t.GetMethod('UpdateNdsTeam',$f).Invoke($p,@($rows5.PSObject.BaseObject,$process5))
     if($links5.Count -ne 14){throw "Side bridge $code $($links5.Count) $($rows5[0])"}
     $ids5=115,113,191,219,54,446,366,390,381,115
     for($i5=0;$i5 -lt 10;$i5++){if($links5[($i5+4)] -ne $ids5[$i5]){throw "Side order $code $i5"}}
     $noRooms5=[string[]]@($rows5|Where-Object {$_ -notlike 'field5 *'})
     $t.GetMethod('UpdateNdsTeam',$f).Invoke($p,@($noRooms5.PSObject.BaseObject,$process5))
     if($links5.Count -ne 10){throw "Sides without weather $code"}
     $sidePage5=$t.GetField('page',$f)
     $previous5=$sidePage5.GetValue($p)
     $sideIndex5=$t.GetField('fieldPage',$f)
     $sidePage5.SetValue($p,[Enum]::Parse($sidePage5.FieldType,'Battle'))
     try{
      foreach($n5 in 1,2){
       $sideIndex5.SetValue($p,$n5)
       $hit5=$t.GetMethod('HitBody',$f).Invoke($p,@(36,72))
       if($hit5 -ne (1000+$ids5[6*($n5-1)])){throw "Gen5 side click $code $hit5"}
       if($env:PRP_PREVIEW_DIR){
        $pic5=[Drawing.Bitmap]::new($p.Width,$p.Height)
        try{$p.DrawToBitmap($pic5,$p.ClientRectangle);$pic5.Save("$env:PRP_PREVIEW_DIR/sides-$code-$n5.png")}finally{$pic5.Dispose()}
       }
      }
      $newTag=[uint64]6 -shl 60
      $maxSides=$newTag -bor ([uint64]1049759999 -shl 30) -bor [uint64]1049759999
      $bridge5.Write(8199*8,[uint64]$maxSides)
      $t.GetMethod('UpdateNdsTeam',$f).Invoke($p,@($noRooms5.PSObject.BaseObject,$process5))
      if($links5.Count -ne 28){throw "All side slots $code"}
      $partners5=$t.GetField('pledgePartners',$f).GetValue($p)
      if($partners5.Count -ne 6){throw "Pledge links $code"}
      $onlyExtras=$newTag -bor [uint64](1049760000-2099520)
      $bridge5.Write(8199*8,[uint64]$onlyExtras)
      $t.GetMethod('UpdateNdsTeam',$f).Invoke($p,@($noRooms5.PSObject.BaseObject,$process5))
      if($links5.Count -ne 5 -or $links5[0] -ne 469 -or $links5[1] -ne 501){throw "Guard links $code"}
      $sideIndex5.SetValue($p,1)
      foreach($n5 in 0..2){
       $rowY=118+23*$n5
       $hitLeft=$t.GetMethod('HitBody',$f).Invoke($p,@(64,$rowY))
       $hitRight=$t.GetMethod('HitBody',$f).Invoke($p,@(200,$rowY))
       if($hitLeft -ne 1518+$n5 -or $hitRight -ne 1518+(($n5+1)%3)){throw "Pledge pair $code $n5"}
      }
      if($env:PRP_PREVIEW_DIR){
       $pic5=[Drawing.Bitmap]::new($p.Width,$p.Height)
       try{$p.DrawToBitmap($pic5,$p.ClientRectangle);$pic5.Save("$env:PRP_PREVIEW_DIR/pledge-$code.png")}finally{$pic5.Dispose()}
      }
      $bridge5.Write(8199*8,[uint64]($newTag -bor [uint64]1073741823))
      $t.GetMethod('UpdateNdsTeam',$f).Invoke($p,@($noRooms5.PSObject.BaseObject,$process5))
      if($links5.Count -or $partners5.Count){throw "Invalid side payload $code"}
     }finally{$sidePage5.SetValue($p,$previous5);$sideIndex5.SetValue($p,0)}
     $bridge5.Write(8199*8,[uint64]0)
     $t.GetMethod('UpdateNdsTeam',$f).Invoke($p,@($noRooms5.PSObject.BaseObject,$process5))
     if($links5.Count){throw "Stale side timers $code"}
    }finally{$bridge5.Dispose();$mapping5.Dispose();$process5.Dispose()}
    if($rows5 -notcontains 'field5 5 4 2 1 0 0'){throw "Gen5 room duration $code"}
    $p.UpdateTeam($rows5,$null)
    if($links5.Count -ne 4 -or $links5[0] -ne 433 -or $links5[1] -ne 356 -or $links5[2] -ne 472 -or $links5[3] -ne 478){throw "Gen5 room links $code"}
    if($liveWeight.Invoke($p,(,$team5[6])) -ne 500 -or $versus5.Invoke($p,@(4,0,$team5[6].PSObject.BaseObject,[int[]]@(0,0,2,9))) -ne 2){throw "Gravity and Magic Room $code"}
    $multiRam[$field5+0x148+4]=0
    $multiRam[$field5+0x48+8]=5
    $multiRam[$field5+0x28+24]=255
    $multiRam[$field5+0x148+28]=2
    $p.UpdateTeam($panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null)),$null)
    if($links5.Count -or $liveWeight.Invoke($p,(,$team5[6])) -ne 250 -or $versus5.Invoke($p,@(4,0,$team5[6].PSObject.BaseObject,[int[]]@(0,0,9,9))) -ne 0){throw "Expired Gen5 effects $code"}
    foreach($case in @(@(9,1,171),@(10,1,174),@(12,1,259),@(16,1,380),@(18,1,73),@(21,1,275),@(31,1,479),@(35,1,392),
       @(14,18,281),@(15,42,377),@(20,34,195),@(8,(44+35*32768),35),@(17,(1+7*512),193),@(17,(1+16*512),357),
       @(17,1,0),@(14,42,0),@(8,(44+85*32768),0),@(9,0,0))){
     $sampleRam=$multiRam.Clone()
     [BitConverter]::GetBytes([int]$case[1]).CopyTo($sampleRam,($liveAt+0x1c+4*$case[0]))
     $p.UpdateTeam($panelRead.Invoke($reader,@($sampleRam.PSObject.BaseObject,$null)),$null)
     if($links5.Count -ne [int]($case[2] -gt 0) -or ($case[2] -and $links5[0] -ne $case[2])){throw "Gen5 condition $code $case"}
     foreach($idx in 6,7){
      if($versus5.Invoke($p,@(0,0,$team5[$idx].PSObject.BaseObject,[int[]]@(0,0,7,7))) -ne [int]($idx -eq 6 -and $case[2] -eq 193) -or
         $versus5.Invoke($p,@(13,0,$team5[$idx].PSObject.BaseObject,[int[]]@(0,0,16,16))) -ne [int]($idx -eq 6 -and $case[2] -eq 357)){throw "Gen5 immunity $code $case $idx"}
     }
     if($case[2] -and $case[0] -in 8,14,15,20){
      $sampleRam[$liveAt+0xac+$case[0]]=($case[1] -shr 3) -band 63
      $p.UpdateTeam($panelRead.Invoke($reader,@($sampleRam.PSObject.BaseObject,$null)),$null)
      if($links5.Count){throw "Expired Gen5 countdown $code $case"}
     }
    }
    $fromRam=$multiRam.Clone()
    $fromRam[0x300019]=3
    $fromRam[0x30013e]=69
    $fromRam[$liveAt+0x19]=9
    $fromRam[$liveAt+0x38]=3+8*3
    [BitConverter]::GetBytes([int](44+512*3+35*32768)).CopyTo($fromRam,($liveAt+0x3c))
    $sourceLinks=$t.GetField('fieldSources',$f).GetValue($p)
    foreach($sourceID in 3,4,3){
     $fromRam[0x300019]=$sourceID
     $p.UpdateTeam($panelRead.Invoke($reader,@($fromRam.PSObject.BaseObject,$null)),$null)
     if($links5.Count -ne 1 -or $links5[1] -ne 35 -or $sourceLinks.Count -ne $(if($sourceID -eq 3){2}else{0})){throw "Gen5 condition source $code $sourceID $($sourceLinks.Count)"}
    }
    $view5=$t.GetField('page',$f)
    $page5=$t.GetField('fieldPage',$f)
    $saveView=$view5.GetValue($p)
    $savePage=$page5.GetValue($p)
    $saveWidth=$p.Width
    try{
     $view5.SetValue($p,[Enum]::Parse($view5.FieldType,'Battle'))
     $page5.SetValue($p,1)
     $linkTest=$t.GetMethod('Hit',$f)
     $sourceHit=2000+$t.GetField('lead',$f).GetValue($p)
     foreach($width in 300,355){
      $p.Width=$width
      $divide=[int][Math]::Floor($width*3/5)
      if($linkTest.Invoke($p,@(20,70)) -ne $sourceHit -or $linkTest.Invoke($p,@(($divide-1),93)) -ne 1035 -or
         $linkTest.Invoke($p,@($divide,93)) -ne $sourceHit){throw "Gen5 binding source hit $code $width"}
      $image=[Drawing.Bitmap]::new($p.Width,$p.Height)
      try{
       $p.DrawToBitmap($image,$p.ClientRectangle)
       if($env:PRP_PREVIEW_DIR){$image.Save("$env:PRP_PREVIEW_DIR/source-$code-$width.png")}
      }finally{$image.Dispose()}
     }
    }finally{$view5.SetValue($p,$saveView);$page5.SetValue($p,$savePage);$p.Width=$saveWidth}
    $fromRam[0x300619]=3
    $p.UpdateTeam($panelRead.Invoke($reader,@($fromRam.PSObject.BaseObject,$null)),$null)
    if($sourceLinks.Count){throw "Ambiguous Gen5 source $code"}
    $timedRam=$multiRam.Clone()
    foreach($idx in @(11,13,23)){
     [BitConverter]::GetBytes([int](2+3*8+85*512)).CopyTo($timedRam,($liveAt+0x1c+4*$idx))
     $timedRam[$liveAt+0xac+$idx]=2
    }
    $p.UpdateTeam($panelRead.Invoke($reader,@($timedRam.PSObject.BaseObject,$null)),$null)
    if($links5.Count -ne 3 -or $links5[0] -ne 269 -or $links5[1] -ne 50 -or $links5[2] -ne 227){throw "Timed conditions $code"}
    & $checkAffected 1 50 85
    & $checkAffected 2 227 85
    $timedText=$t.GetField('fieldEffects',$f).GetValue($p)
    $affectedMove=$t.GetField('moves',$f).GetValue($p)[85]
    if(!$affectedMove -or $timedText[0].Contains($affectedMove) -or !$timedText[1].Contains($affectedMove) -or !$timedText[2].Contains($affectedMove) -or $timedText[2] -notmatch '1 '){throw "Timed text $code $timedText"}
    foreach($idx in @(11,13,23)){$timedRam[$liveAt+0xac+$idx]=3}
    $p.UpdateTeam($panelRead.Invoke($reader,@($timedRam.PSObject.BaseObject,$null)),$null)
    if($links5.Count -or $t.GetField('affectedMoves',$f).GetValue($p).Count){throw "Expired conditions $code"}
    foreach($lift in @(@(30,393,5),@(32,477,3),@(19,373,5))){
     $airRam=$multiRam.Clone()
     $airRam[$liveAt+0x13c]=65
     [Array]::Clear($airRam,($liveAt+0x12),2)
     $idx=$lift[0]
     [BitConverter]::GetBytes([int](2+8*$lift[2])).CopyTo($airRam,($liveAt+0x1c+4*$idx))
     foreach($root in @(0,21,31,0)){
      $airRam[$liveAt+0x70]=[byte]($root -eq 21)
      $airRam[$liveAt+0x98]=[byte]($root -eq 31)
      $p.UpdateTeam($panelRead.Invoke($reader,@($airRam.PSObject.BaseObject,$null)),$null)
      $expected=if($root -or $idx -eq 19){2}else{0}
      $rootMove=if($root -eq 21){275}else{479}
      if($links5.Count -ne (1+[int]($root -ne 0)) -or ($root -and $links5[1] -ne $rootMove) -or $links5[0] -ne $lift[1] -or $versus5.Invoke($p,@(4,0,$team5[6].PSObject.BaseObject,[int[]]@(0,0,9,9))) -ne $expected){throw "Floating $code $idx $root"}
     }
     $airRam[$liveAt+0xac+$idx]=$lift[2]
     $p.UpdateTeam($panelRead.Invoke($reader,@($airRam.PSObject.BaseObject,$null)),$null)
     if($links5.Count -or $versus5.Invoke($p,@(4,0,$team5[6].PSObject.BaseObject,[int[]]@(0,0,9,9))) -ne 2){throw "Expired lift $code"}
    }
    foreach($ground5 in @(@(541,0,0,0),@(541,1,0,2),@(541,0,1,2),@(278,0,0,2),@(278,0,1,0))){
     [BitConverter]::GetBytes([uint16]$ground5[0]).CopyTo($multiRam,($liveAt+0x12))
     $multiRam[$liveAt+0x13c]=if($ground5[0] -eq 278){26}else{65}
     $multiRam[$field5+0x48+8]=if($ground5[1]){0}else{5}
     $multiRam[$field5+0x148+28]=$ground5[2]
     $p.UpdateTeam($panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null)),$null)
     if($ground5[0] -eq 278 -and !$ground5[2] -and $versus5.Invoke($p,@(4,0,$team5[6].PSObject.BaseObject,[int[]]@(0,0,2,9))) -ne 1){throw "Gen5 Iron Ball dual type $code"}
     if($versus5.Invoke($p,@(4,0,$team5[6].PSObject.BaseObject,[int[]]@(0,0,9,9))) -ne $ground5[3]){throw "Gen5 grounding item $code $ground5"}
    }
    $multiRam[$field5+0x148+28]=0
    foreach($badSlot in @(@(560,5),@(85,65),@(0,5),@(85,0))){
     $moveRam=$multiRam.Clone()
     $moveRam[$liveAt+0x104]=33
     $moveRam[$liveAt+0x106]=9
     [BitConverter]::GetBytes([uint16]$badSlot[0]).CopyTo($moveRam,($liveAt+0x12e))
     $moveRam[$liveAt+0x130]=$badSlot[1]
     $report=$panelRead.Invoke($reader,@($moveRam.PSObject.BaseObject,$null))
     $moveFields=$report[8].Split()
     if($badSlot[1] -eq 0){
      $p.UpdateTeam($report,$null)
      $recordKey=$t.GetMethod('Identity',$f).Invoke($p,(,$team5[6]))
      $stored=$t.GetField('records',$f).GetValue($p)[$recordKey]
      if(!$stored -or $stored[12] -eq 33 -or $stored[18] -ne 0 -or $team5[6][12] -ne 33 -or $team5[6][13] -ne 9 -or $team5[6][18] -ne 85){throw "Temporary battle moves persisted $code"}
      if($moveFields[12] -ne '33' -or $moveFields[18] -ne '85' -or $moveFields[19] -ne '0'){throw "Exhausted move $code"}
     }elseif($moveFields[12] -eq '33' -or $moveFields[18] -ne '0'){throw "Partial move snapshot $code"}
    }
    $p.UpdateTeam($panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null)),$null)
    $t.GetField('pick',$f).SetValue($p,6)
    $t.GetField('detail',$f).SetValue($p,0)
    $copyRam=$multiRam.Clone()
    $copyRam[$liveAt+0x1b]=32
    $copyRam[$liveAt+0x141]=3
    $copyRam[$liveAt+0x104]=85
    $copyRam[$liveAt+0x106]=5
    $copyRam[$liveAt+0x13c]=26
    $p.UpdateTeam($panelRead.Invoke($reader,@($copyRam.PSObject.BaseObject,$null)),$null)
    if($t.GetField('detail',$f).GetValue($p) -ne -1){throw "Stale move after Transform $code"}
    $records5=$t.GetField('records',$f).GetValue($p)
    $real5=$records5[($records5.Keys -like '1-00000017-*')[0]]
    if(!$real5 -or $real5[12] -eq 85 -or $team5[6][12] -ne 85 -or $team5[6][5] -ne 280 -or $team5[6][13] -ne 5){throw "Gen5 transformed stats and history $code"}
    $battleName=$t.GetMethod('BattleName',$f)
    $transformName=$t.GetField('moves',$f).GetValue($p)[144]
    if($team5[6][40] -eq 3 -or !$battleName.Invoke($p,@($team5[6].PSObject.BaseObject,1)).StartsWith($transformName)){throw "Gen5 copied form leaked $code"}
    $matchRam=$copyRam.Clone()
    foreach($peer5 in 0x300000,0x300600){
     [Array]::Copy($matchRam,$liveAt+0xee,$matchRam,$peer5+0xee,12)
     [Array]::Copy($matchRam,$liveAt+0x104,$matchRam,$peer5+0x104,62)
     $matchedRows=$panelRead.Invoke($reader,@($matchRam.PSObject.BaseObject,$null))
     $matchedLine=($matchedRows -match '^active5 6 23 ')[0].Split()
     if($peer5 -eq 0x300000){
      if($matchedLine.Count -ne 24 -or $matchedLine[23] -ne 1){throw "Transform unique $code $matchedLine"}
      $p.UpdateTeam($matchedRows,$null)
      if(!$battleName.Invoke($p,@($team5[6].PSObject.BaseObject,1)).StartsWith($transformName)){throw "Same species Transform $code"}
      $matchedRows=$matchedRows -replace '^(active5 6 23 .*) 1$', '$1 25'
      $originalRow5=$matchedRows[8].Split()
      $originalRow5[12]='33';$originalRow5[13]='34'
      $matchedRows[8]=$originalRow5 -join ' '
      $p.UpdateTeam($matchedRows,$null)
      $originalMember=$t.GetMethod('HistoryMember',$f)
      $historyMon=$originalMember.Invoke($p,(,$team5[6]))
      if($liveMeta.Invoke($p,(,$historyMon))[0] -ne 1 -or $historyMon[12] -ne 33 -or $historyMon[40] -eq 3){throw "Transform move history $code"}
      $pageField5=$t.GetField('page',$f)
      $previousPage5=$pageField5.GetValue($p)
      $pageField5.SetValue($p,[Enum]::Parse($pageField5.FieldType,'History'))
      $loggedMoves5=$t.GetMethod('HistoryRows',$f).Invoke($p,@())
      if($loggedMoves5.id -notcontains 33 -or $loggedMoves5.id -contains 85){throw "Temporary move in history $code"}
      $shot5=[Drawing.Bitmap]::new($p.Width,$p.Height)
      try{
       $p.DrawToBitmap($shot5,$p.ClientRectangle)
       if($env:PRP_PREVIEW_DIR){$shot5.Save("$env:PRP_PREVIEW_DIR/transform-history-$code.png")}
      }finally{$pageField5.SetValue($p,$previousPage5);$shot5.Dispose()}
      $pinOption5=$t.GetField('allowPin',$f)
      $savedPin5=$pinOption5.GetValue($p)
      $pinOption5.SetValue($p,$true)
      $togglePin5=$t.GetMethod('TogglePin',$f)
      $togglePin5.Invoke($p,@(6))
      try{
       $frozen5=$t.GetField('pinnedFoe',$f).GetValue($p)
       $p.UpdateTeam($panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null)),$null)
       $frozenHistory5=$originalMember.Invoke($p,(,$frozen5))
       if(!$frozen5 -or $frozen5[12] -ne 85 -or $frozenHistory5[12] -ne 33 -or $liveMeta.Invoke($p,(,$frozenHistory5))[0] -ne 1){throw "Pinned Transform history $code"}
      }finally{
       $togglePin5.Invoke($p,@(6))
       $pinOption5.SetValue($p,$savedPin5)
       $p.UpdateTeam($matchedRows,$null)
      }
      if($liveMeta.Invoke($p,(,$team5[6]))[0] -ne 25 -or $team5[6][0] -ne 1 -or $real5[0] -ne 1){throw "Transform portrait $code"}
     }else{
      $p.UpdateTeam($matchedRows,$null)
      if($matchedLine.Count -ne 23 -or $liveMeta.Invoke($p,(,$team5[6]))[0] -ne 1){throw "Transform ambiguous $code $matchedLine"}
     }
    }
    $copyRam[$liveAt+0x1b]=64
    $copyRam[$liveAt+24]=7
    [BitConverter]::GetBytes((0x2000000+$enemyAt+$step)).CopyTo($copyRam,($liveAt+4))
    $p.UpdateTeam($panelRead.Invoke($reader,@($copyRam.PSObject.BaseObject,$null)),$null)
    if($team5[6][1] -ne 24 -or $team5[6][2] -ne 7 -or $team5[6][12] -eq 85 -or $records5[($records5.Keys -like '1-00000018-*')[0]][2] -ne 5){throw "Gen5 Illusion followed visible member $code"}
    $disguise5=$raw.Clone()
    $words.Invoke($null,@($disguise5.PSObject.BaseObject,136,20,[uint32]$disguise5[0]))
    $disguise5[0]=81
    $words.Invoke($null,@($disguise5.PSObject.BaseObject,136,20,[uint32]81))
    $disguise5.CopyTo($copyRam,($enemyAt+3*$step))
    [BitConverter]::GetBytes((0x2000000+$enemyAt+3*$step)).CopyTo($copyRam,($liveAt+4))
    $p.UpdateTeam($panelRead.Invoke($reader,@($copyRam.PSObject.BaseObject,$null)),$null)
    if($team5[6][1] -ne 81 -or ($records5.Keys -like '1-00000051-*')){throw "Gen5 Illusion of reserve $code"}
    [Array]::Clear($copyRam,($liveAt+4),4)
    $copyRam[$liveAt+24]=5
    $p.UpdateTeam($panelRead.Invoke($reader,@($copyRam.PSObject.BaseObject,$null)),$null)
    if($team5[6]){throw "Gen5 partial Illusion $code"}
    $p.UpdateTeam($panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null)),$null)
    if($team5[6][1] -ne 23 -or $team5[6][12] -eq 85){throw "Gen5 restored identity $code"}
    $multiRam[$rootAt+24+28*4]=0
    $multiRam[0x300200+0x30]=0
    $multiRam[0x300200+0x24]=2
    $multiRam[0x300600+12]=2
    $multiRam[0x300600+16]=0
    $multiRows=$panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null))
    $p.UpdateTeam($multiRows,$null)
    if($null -ne $team5[8] -or $team5[6][39] -ne 2 -or $team5[7].Length -ne 34 -or $team5[7][32] -ne 4 -or
       $team5[7][10] -ne 12 -or $liveMeta.Invoke($p,(,$team5[7]))[2] -ne 11){throw "Multi switch $code"}
    $p.UpdateTeam($trio,$null)
    $range=$t.GetMethod('TripleRange',$f)
    $near=$range.Invoke($p,@(33))
    if(!$near -or $near -eq $range.Invoke($p,@(16)) -or $near -eq $range.Invoke($p,@(89))){throw "Triple range $code"}
    $t.GetField('pick',$f).SetValue($p,1)
    $reach=$t.GetMethod('OutOfReach',$f)
    if($env:PRP_PREVIEW_DIR -and $code -eq 'IRBJ'){
     $oldSize=$p.Size
     $p.Size=New-Object Drawing.Size 328,234
     $battlePreview=New-Object Drawing.Bitmap 328,234
     $savedMon=$team5[1]
     $effectFlag=$t.GetField('showEffect',$f)
     $savedEffect=$effectFlag.GetValue($p)
     try{
      $effectFlag.SetValue($p,$true)
      $team5[1]=$savedMon.Clone()
      foreach($i in 0..3){$team5[1][12+2*$i]=@(386,90,67,33)[$i];$team5[1][13+2*$i]=10}
      $team5[1][19]=0
      $p.DrawToBitmap($battlePreview,$p.ClientRectangle)
      $battlePreview.Save((Join-Path $env:PRP_PREVIEW_DIR "triple-$code.png"))
      $t.GetField('detail',$f).SetValue($p,0)
      $p.DrawToBitmap($battlePreview,$p.ClientRectangle)
      $battlePreview.Save((Join-Path $env:PRP_PREVIEW_DIR "targets-$code.png"))
     }finally{$effectFlag.SetValue($p,$savedEffect);$t.GetField('detail',$f).SetValue($p,-1);$team5[1]=$savedMon;$battlePreview.Dispose();$p.Size=$oldSize}
    }
    $detailField=$t.GetField('detail',$f)
    $rowHit=$t.GetMethod('HitBody',$f)
    $oldMove=$team5[1][12]
    try{
     $team5[1][12]=386
     $detailField.SetValue($p,0)
     foreach($n in 0..2){
      foreach($x in 53,($p.Width-28)){
       if($rowHit.Invoke($p,@($x,(169+15*$n))) -ne (166+$n)){throw "Detail target hit $code $n $x"}
      }
     }
     if($rowHit.Invoke($p,@(15,154)) -ne 48 -or $rowHit.Invoke($p,@(($p.Width-25),154)) -ne 10){throw "Detail header hit $code"}
     $clickTarget=$t.GetMethod('OnMouseDown',$f)
     $moveMouse=$t.GetMethod('OnMouseMove',$f)
     $moveMouse.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,53,170,0)))
     $hoverDetail=$t.GetField('hover',$f)
     if($hoverDetail.GetValue($p) -ne 166){throw "Initial target hover $code"}
     $t.GetMethod('FocusFoe',$f).Invoke($p,@(7))
     if($hoverDetail.GetValue($p) -ne 167){throw "Stationary detail target $code"}
     $focusedTip=$t.GetField('tip',$f).GetValue($p).GetToolTip($p)
     $focusedLine=$t.GetMethod('TargetHint',$f).Invoke($p,@(386,0))
     if(!$focusedLine.Contains('80') -or !$focusedTip.StartsWith($focusedLine)){throw "Focused row tooltip $code $focusedTip"}
     $t.GetMethod('FocusFoe',$f).Invoke($p,@(-1))
     if($hoverDetail.GetValue($p) -ne 166){throw "Restored detail target $code"}
     $padFlag=$t.GetField('ndsPad',$f)
     $padPrevField=$t.GetField('previousPad',$f)
     $savedPad=$padFlag.GetValue($p)
     $savedPrev=$padPrevField.GetValue($p)
     $targetPad=$t.GetMethod('HandlePad',$f)
     $focusField=$t.GetField('focusedFoe',$f)
     $leftKey=$t.GetMethod('PadMask',$f).Invoke($p,@(4))
     $rightKey=$t.GetMethod('PadMask',$f).Invoke($p,@(5))
     try{
      $padFlag.SetValue($p,$true)
      $padPrevField.SetValue($p,0)
      foreach($case in @(@(780,-1),@(0,-1),@($leftKey,7),@($leftKey,7),@(0,7),@($leftKey,8),@(0,8),@($rightKey,7),@(($leftKey -bor $rightKey),-1))){
       $targetPad.Invoke($p,@($case[0]))
       $expectedHover=if($case[1] -lt 0){166}else{160+$case[1]}
       if($focusField.GetValue($p) -ne $case[1] -or $hoverDetail.GetValue($p) -ne $expectedHover -or $detailField.GetValue($p) -ne 0){throw "Move detail pad $code $case"}
      }
     }finally{
      $padFlag.SetValue($p,$savedPad)
      $padPrevField.SetValue($p,$savedPrev)
     }
     $detailSlots=$t.GetField('slots',$f).GetValue($p)
     $departed=$detailSlots[6]
     try{
      $detailSlots[6]=$null
      $t.GetMethod('RefreshMoveHover',$f).Invoke($p,@())
      if($hoverDetail.GetValue($p) -ne -1 -or $t.GetField('tip',$f).GetValue($p).GetToolTip($p)){throw "Stale empty target $code"}
     }finally{$detailSlots[6]=$departed}
     $t.GetMethod('RefreshMoveHover',$f).Invoke($p,@())
     if($hoverDetail.GetValue($p) -ne 166){throw "Returning target $code"}
     $t.GetMethod('OnMouseLeave',$f).Invoke($p,@([EventArgs]::Empty))
     foreach($y in 185,170){
      $clickTarget.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Middle,1,53,$y,0)))
      $expectFocus=if($y -eq 185){7}else{-1}
      if($t.GetField('focusedFoe',$f).GetValue($p) -ne $expectFocus){throw "Detail focus $code $y"}
     }
     $clickTarget.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,53,185,0)))
     $targetDex=$t.GetField('dexPanel',$f).GetValue($p)
     if(!$targetDex){throw "Target dex $code"}
     $targetDex.Dispose()
     if($detailField.GetValue($p) -ne 0){throw "Target detail lost $code"}
    }finally{$team5[1][12]=$oldMove;$detailField.SetValue($p,-1)}
    $targetHelp=$t.GetMethod('TargetHint',$f)
    $originalHP=@($team5[7][10],$team5[7][4],$team5[8][10],$team5[8][4])
    try{
     $team5[7][10]=50;$team5[7][4]=100;$team5[8][10]=100;$team5[8][4]=100
     $getRows=$t.GetMethod('MoveTargets',$f)
     $brineRows=$getRows.Invoke($p,@(362,0))
     if(!$brineRows[0].notice -or $brineRows[1].power -ne '130' -or $brineRows[2].power -ne '65'){throw "Brine targets $code"}
     $team5[7][10]=0
     foreach($id in 362,386,447,506,92,329){
      $downRows=$getRows.Invoke($p,@($id,0))
      if(!$downRows[1].notice -or !$downRows[1].name -or $downRows[1].power -or $downRows[1].accuracy -or $downRows[1].effect -or $downRows[2].notice){throw "Fainted target details $code $id"}
     }
     $emptyValue=[string][char]0x2014
     foreach($id in 362,386,447,506){
      $split=$power.Invoke($p,@($id,$activeMon.PSObject.BaseObject,0,'65')).Split('/')
      if($split.Count -ne 3 -or $split[1] -ne $emptyValue -or $split[2] -eq $emptyValue){throw "Fainted power $code $id"}
     }
     $team5[7][10]=50
     foreach($id in 378,462){
      $splitPower=$power.Invoke($p,@($id,$activeMon.PSObject.BaseObject,0,'0'))
      if($splitPower -ne ([string][char]0x2014+'/60/120')){throw "Target HP reach $code $id $splitPower"}
     }
    }finally{
     $team5[7][10]=$originalHP[0];$team5[7][4]=$originalHP[1];$team5[8][10]=$originalHP[2];$team5[8][4]=$originalHP[3]
    }
    foreach($statusID in 73,86,261,137,45,47,103,319,320){
     $statusRows=$t.GetMethod('MoveTargets',$f).Invoke($p,@($statusID,0))
     if($statusRows.Count -ne 3 -or !$statusRows[0].notice -or !$statusRows[1].accuracy){throw "Status targets $code $statusID"}
    }
    $poisonRows=$t.GetMethod('MoveTargets',$f).Invoke($p,@(92,0))
    if($poisonRows.Count -ne 3 -or !$poisonRows[0].notice -or $poisonRows[1].accuracy -ne '90'){throw "Toxic targets $code"}
    $targetsView=$t.GetMethod('MoveTargets',$f).Invoke($p,@(386,0))
    if($targetsView.Count -ne 3 -or !$targetsView[0].notice -or $targetsView[0].power -or $targetsView[1].power -ne '80' -or $targetsView[2].power -ne '120' -or $targetsView[1].accuracy -ne '100'){throw "Move details $code"}
    $hintRows=$targetHelp.Invoke($p,@(386,0)).Split([char]10)
    if($hintRows.Count -ne 3 -or $hintRows[1] -notmatch '80' -or $hintRows[2] -notmatch '120'){throw "Target breakdown $code $hintRows"}
    if(!$reach.Invoke($p,@(33,6)) -or $reach.Invoke($p,@(16,6)) -or $reach.Invoke($p,@(33,8))){throw "Triple reach $code"}
    $hoverField=$t.GetField('hover',$f)
    $normalMoveTip=$t.GetField('tip',$f).GetValue($p)
    $hoverField.SetValue($p,10)
    $team5[1][12]=386
    $t.GetMethod('FocusFoe',$f).Invoke($p,@(6))
    if($targetHelp.Invoke($p,@(386,0)).Split([char]10).Count -ne 1){throw "Focused target hint $code"}
    if($range.Invoke($p,@(33)) -eq $near){throw "Triple focus warning $code"}
    $t.GetMethod('FocusFoe',$f).Invoke($p,@(-1))
    $moveTip=$t.GetField('moveGrid',$f).GetValue($p)
    if(!$moveTip.OwnerDraw -or $normalMoveTip.GetToolTip($p)){throw "Duplicate move hint $code"}
    if($hoverField.GetValue($p) -ne 10 -or !$moveTip.GetToolTip($p).Contains($hintRows[2])){throw "Stationary move hover $code"}
    $team5[1][12]=0
    $t.GetMethod('RefreshMoveHover',$f).Invoke($p,@())
    if($hoverField.GetValue($p) -ne -1 -or $moveTip.GetToolTip($p)){throw "Empty move hover $code"}
    $team5[1][12]=$oldMove
    foreach($position in @(@(1,([string][char]0x2014+'/80/120')),@(2,('200/80/'+[char]0x2014)),@(0,'200/80/120'))){
     $t.GetField('pick',$f).SetValue($p,$position[0])
     $result=$power.Invoke($p,@(386,$activeMon.PSObject.BaseObject,0,'0'))
     if($result -ne $position[1]){throw "Triple punishment $code $result vs $position"}
    }
    $t.GetField('pick',$f).SetValue($p,6)
    if(!$reach.Invoke($p,@(33,1)) -or $reach.Invoke($p,@(33,0))){throw "Enemy triple reach $code"}
    foreach($missing in 0,1){
     $partial=$ram.Clone()
     [Array]::Clear($partial,($rootAt+28+4*$missing),4)
     $partialRows=$panelRead.Invoke($reader,@($partial.PSObject.BaseObject,$null))
     $p.UpdateTeam($partialRows,$null)
     if($null -ne $team5[6+$missing] -or $team5[8][1] -ne 26){throw "Missing opponent $code $missing"}
     $p.Width=328
     $hit=$t.GetMethod('Hit',$f)
     if($hit.Invoke($p,@((208+24*$missing),10)) -ne -1 -or $hit.Invoke($p,@(258,10)) -ne 57){throw "Empty opponent tab $code $missing"}
    }
    $partial=$ram.Clone()
    [Array]::Clear($partial,($rootAt+36),4)
    $p.UpdateTeam($panelRead.Invoke($reader,@($partial.PSObject.BaseObject,$null)),$null)
    $t.GetField('pick',$f).SetValue($p,1)
    if($null -ne $team5[8] -or !$reach.Invoke($p,@(33,6))){throw "Missing far foe range $code"}
    $accuracy5=$t.GetMethod('MoveAccuracy',$f)
    foreach($moveID in 12,32,90,329){
     $actual=$accuracy5.Invoke($p,@($moveID,$team5[1].PSObject.BaseObject,'30'))
     if(!$actual.StartsWith(([string][char]0x2014+'/'))){throw "Triple OHKO $code $moveID $actual"}
    }
    $focusOHKO=$t.GetMethod('FocusFoe',$f)
    $factorOHKO=$t.GetMethod('MoveFactor',$f)
    $focusOHKO.Invoke($p,@(7))
    $oldOHKO=@($team5[1][2],$team5[1][11],$team5[7][2],$team5[7][11])
    try {
     $team5[1][2]=40
     $team5[7][2]=30
     $team5[7][11]=5
     foreach($atk in 65,104,163,164){
      $team5[1][11]=$atk
      $wantAcc=if($atk -eq 65){[string][char]215}else{'40'}
      foreach($moveID in 12,32,90,329){
       $actual=$accuracy5.Invoke($p,@($moveID,$team5[1].PSObject.BaseObject,'30'))
       $factor=$factorOHKO.Invoke($p,@($moveID,0,$atk,$team5[7].PSObject.BaseObject,[int[]]@(0,0,0,0)))
       if($actual -ne $wantAcc -or $factor -ne [int]($atk -ne 65)){throw "Sturdy $code $moveID $atk $actual $factor"}
      }
     }
    }finally{
     $team5[1][2],$team5[1][11],$team5[7][2],$team5[7][11]=$oldOHKO
     $focusOHKO.Invoke($p,@(-1))
    }
    foreach($survivor in 0,1,2){
     $single=$ram.Clone()
     foreach($i in 0,1,2){if($i -ne $survivor){[Array]::Clear($single,($rootAt+28+4*$i),4)}}
     $p.UpdateTeam($panelRead.Invoke($reader,@($single.PSObject.BaseObject,$null)),$null)
     $t.GetField('pick',$f).SetValue($p,0)
     if($t.GetProperty('TargetCount',$f).GetValue($p,$null) -ne 3){throw "Lost triple columns $code $survivor"}
     $t.GetMethod('FocusFoe',$f).Invoke($p,@((6+$survivor)))
     $p.UpdateTeam($panelRead.Invoke($reader,@($single.PSObject.BaseObject,$null)),$null)
     if($t.GetProperty('TargetCount',$f).GetValue($p,$null) -ne 1 -or
        $t.GetMethod('TargetSlot',$f).Invoke($p,@(0)) -ne (6+$survivor) -or
        $targetHelp.Invoke($p,@(386,0)).Split([char]10).Count -ne 1){throw "Single foe focus $code $survivor"}
     $t.GetMethod('FocusFoe',$f).Invoke($p,@(-1))
     foreach($col in 0,1,2){
      $expected=if($col -eq $survivor){@(6,49,57)[$col]}else{-1}
      if($hit.Invoke($p,@((208+24*$col),10)) -ne $expected){throw "Single remaining foe $code $survivor $col"}
     }
    }
    $playerOrder=@(1,0,2)
    # Cross both occupancy masks. Exercise the reader, panel and target
    # ordering together, including a lead change during move inspection.
    $shown=$t.GetField('pick',$f)
    $detailField=$t.GetField('detail',$f)
    $targetAt=$t.GetMethod('TargetSlot',$f)
    $columnCount=$t.GetProperty('TargetCount',$f)
    $followField=$t.GetField('followEnemy',$f)
    $oldFollow=$followField.GetValue($p)
    $followField.SetValue($p,$false)
    try{
     foreach($cols in 2,3){
      $full=(1 -shl $cols)-1
      $matrix=$ram.Clone()
      $matrix[$modeAt]=$cols-1
      $fullRows=$panelRead.Invoke($reader,@($matrix.PSObject.BaseObject,$null))
      foreach($ourMask in 1..$full){
       foreach($theirMask in 1..$full){
        $testRam=$matrix.Clone()
        foreach($col in 0..($cols-1)){
         if(!($ourMask -band (1 -shl $col))){[Array]::Clear($testRam,($rootAt+4*$col),4)}
         if(!($theirMask -band (1 -shl $col))){[Array]::Clear($testRam,($rootAt+28+4*$col),4)}
        }
        $sampleRows=$panelRead.Invoke($reader,@($testRam.PSObject.BaseObject,$null))
        $ourCol=0
        while(!($ourMask -band (1 -shl $ourCol))){$ourCol++}
        $theirCol=0
        while(!($theirMask -band (1 -shl $theirCol))){$theirCol++}
        foreach($inspect in $playerOrder[$ourCol],(6+$theirCol)){
         $p.UpdateTeam($fullRows,$null)
         $shown.SetValue($p,$inspect)
         $detailField.SetValue($p,0)
         $p.UpdateTeam($sampleRows,$null)
         $context="$code $cols $ourMask $theirMask $inspect"
         if($shown.GetValue($p) -ne $inspect -or $detailField.GetValue($p) -ne 0){throw "Lost inspection $context"}
         if($columnCount.GetValue($p) -ne $cols){throw "Target count $context"}
         foreach($col in 0..($cols-1)){
          $actual=$targetAt.Invoke($p,@($col))
          if($inspect -lt 6){
           if($actual -ne 6+$col -or ($null -ne $team5[$actual]) -ne [bool]($theirMask -band (1 -shl $col))){throw "Enemy column $context $col"}
          }else{
           $wanted=if($ourMask -band (1 -shl $col)){$playerOrder[$col]}else{-1}
           if($actual -ne $wanted){throw "Player column $context $col"}
          }
         }
        }
       }
      }
     }
    }finally{
     $detailField.SetValue($p,-1)
     $followField.SetValue($p,$oldFollow)
     $p.UpdateTeam($trio,$null)
    }
    foreach($mask5 in 1..6){
     $p.UpdateTeam($trio,$null)
     $partial=$ram.Clone()
     foreach($col in 0..2){
      if(($mask5 -band (1 -shl $col)) -eq 0){[Array]::Clear($partial,($rootAt+4*$col),4)}
     }
     $t.GetField('pick',$f).SetValue($p,0)
     $p.UpdateTeam($panelRead.Invoke($reader,@($partial.PSObject.BaseObject,$null)),$null)
     $selected=$t.GetField('pick',$f).GetValue($p)
     if(($mask5 -band (1 -shl [array]::IndexOf($playerOrder,$selected))) -eq 0){throw "Inactive player selected $code $mask5 $selected"}
     $t.GetField('pick',$f).SetValue($p,6)
     foreach($col in 0..2){
      $expected=if($mask5 -band (1 -shl $col)){$playerOrder[$col]}else{-1}
      if($t.GetMethod('TargetSlot',$f).Invoke($p,@($col)) -ne $expected -or $null -eq $team5[6+$col]){throw "Player column $code $mask5 $col"}
     }
    }
    $swapped=$ram.Clone()
    [Array]::Copy($ram,$rootAt,$swapped,($rootAt+4),4)
    [Array]::Copy($ram,($rootAt+4),$swapped,$rootAt,4)
    $swappedRows=$panelRead.Invoke($reader,@($swapped.PSObject.BaseObject,$null))
    $p.UpdateTeam($swappedRows,$null)
    $t.GetField('pick',$f).SetValue($p,1)
    if($reach.Invoke($p,@(33,6)) -or $reach.Invoke($p,@(33,8))){throw "Stale edge after moving to center $code"}
    $t.GetField('pick',$f).SetValue($p,0)
    if(!$reach.Invoke($p,@(33,6))){throw "Stale center after moving to edge $code"}
    $swapped[$modeAt]=3
    $p.UpdateTeam($panelRead.Invoke($reader,@($swapped.PSObject.BaseObject,$null)),$null)
    if($reach.Invoke($p,@(33,6)) -or $null -eq $team5[8] -or $team5[8][1] -ne 26){throw "Stale triple formation $code"}
    $p.UpdateTeam($trio,$null)
    $t.GetField('pick',$f).SetValue($p,0)
    $p.Width=328
    $hit=$t.GetMethod('Hit',$f)
    $pad=$t.GetMethod('HandlePad',$f)
    $t.GetField('ndsPad',$f).SetValue($p,$true)
    $pad.Invoke($p,@(0))
    foreach($step in @(@(512,'80'),@(512,'120'),@(512,'120'),@(256,'80'),@(768,'200/80/120'))){
     $pad.Invoke($p,@($step[0]))
     $pad.Invoke($p,@(0))
     if($power.Invoke($p,@(386,$activeMon.PSObject.BaseObject,0,'0')) -ne $step[1]){throw "Target power $code $step"}
    }
    $t.GetField('ndsPad',$f).SetValue($p,$false)
    foreach($expectedPower in '120','200/80/120','120'){
     $t.GetMethod('OnMouseDown',$f).Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Middle,1,258,10,0)))
     if($power.Invoke($p,@(386,$activeMon.PSObject.BaseObject,0,'0')) -ne $expectedPower){throw "Target mouse $code $expectedPower"}
    }
    foreach($pair in @(@(230,7),@(258,8),@(208,6),@(10,0))){
     $t.GetField('statsOpen',$f).SetValue($p,$true)
     $t.GetField('detail',$f).SetValue($p,1)
     $t.GetMethod('OnMouseDown',$f).Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$pair[0],10,0)))
     if($t.GetField('pick',$f).GetValue($p) -ne $pair[1] -or $t.GetField('statsOpen',$f).GetValue($p) -or $t.GetField('detail',$f).GetValue($p) -ne -1){throw "tab switch $code $pair"}
    }
    if($hit.Invoke($p,@(208,10)) -ne 6 -or $hit.Invoke($p,@(230,10)) -ne 49 -or $hit.Invoke($p,@(258,10)) -ne 57){throw "triple tabs $code"}
    $t.GetField('pick',$f).SetValue($p,8)
    $p.UpdateTeam($pairRows,$null)
    if($t.GetField('focusedFoe',$f).GetValue($p) -ne -1){throw "Stale focus $code"}
    if($t.GetField('pick',$f).GetValue($p) -ne 6 -or $t.GetField('thirdPartner',$f).GetValue($p) -ne -1){throw "triple to double $code"}
   }
   $ram[$at+2]=13
   if($panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$plain.PSObject.BaseObject))[8].Split().Count -ne 34){throw "invalid NDS stages $code"}
   if(!$four){Test-ExtraSteps $code $plain @($liveRows -match '^(stats|counts5) ')}
   if($four -or $code.StartsWith('IR')){
    $locId=if($hg){33}elseif($four){342}elseif($bw){337}else{437}
    $routeName=if($hg){'29'}elseif($four){'201'}elseif($bw){'7'}else{'19'}
    if(!$four -and !$bw){
     $locRam=$ram.Clone()
     foreach($zone in 437,446,65535,437){
      [BitConverter]::GetBytes([uint16]$zone).CopyTo($locRam,($partyAt+0x6fc))
      $locRows=$panelRead.Invoke($reader,@($locRam.PSObject.BaseObject,$null))
      if($locRows -notcontains "location $zone" -or $t.GetProperty('HasRoamers',$f).GetValue($p)){throw "B2W2 zone $code $zone"}
      $p.UpdateTeam($locRows,$null)
      $locIndex=$t.GetField('currentRoute',$f).GetValue($p)
      if($zone -eq 65535){if($locIndex){throw "B2W2 stale zone $code"};continue}
      $locPage=$routes[$locIndex-1]
      $expectedRoad=if($zone -eq 437){'19'}else{'20'}
      if(!$locIndex -or $locPage.GetType().GetField('title',$f).GetValue($locPage) -notmatch $expectedRoad){throw "B2W2 route $code $zone"}
     }
    }
    $fieldRows=[string[]]$plain.Clone()
    $fieldRows[8]='-'
    if($four){
     $stepPanel=[Activator]::CreateInstance($t,@($code))
     try{
      $stepPanel.Size=New-Object Drawing.Size 328,234
      $t.GetField('pedometer',$f).SetValue($stepPanel,$true)
      $t.GetField('rotation',$f).SetValue($stepPanel,0)
      $stepRows=[string[]]($fieldRows+@($liveRows -match '^stats '))
      $stepPanel.UpdateTeam($stepRows,$null)
      $viewSteps=$t.GetProperty('StepView',$f)
      $totalSteps=$t.GetProperty('Steps',$f)
      $totalBefore=$totalSteps.GetValue($stepPanel)
      if(!$viewSteps.GetValue($stepPanel) -or $totalBefore -lt 1){throw "Gen IV pedometer missing $code"}
      $t.GetField('mask',$f).SetValue($stepPanel,255)
      $t.GetField('badgeStyle',$f).SetValue($stepPanel,0)
      $stepHit=$t.GetMethod('Hit',$f)
      foreach($stepLayout in 0..5){
       $t.GetField('badgeLayout',$f).SetValue($stepPanel,$stepLayout)
       $stepBody=$t.GetMethod('BadgeBody',$f).Invoke($stepPanel,(,$null))
       if($stepBody.Bottom -gt 214){throw "Badge overlaps step bar $code $stepLayout"}
       if($stepHit.Invoke($stepPanel,@(55,220)) -ne 54 -or $stepHit.Invoke($stepPanel,@(301,220)) -ne 55){throw "Step bar hit $code $stepLayout"}
       if($stepBody.Top -gt 33 -and $stepHit.Invoke($stepPanel,@(160,36)) -ne -1){throw "Badge triggers step action $code $stepLayout"}
      }
      $t.GetMethod('ResetSteps',$f).Invoke($stepPanel,@())
      if($totalSteps.GetValue($stepPanel) -ne 0){throw "Gen IV zero steps $code"}
      $stepPanel.UpdateTeam($fieldRows,$null)
      if($viewSteps.GetValue($stepPanel)){throw "Stale pedometer $code"}
      $stepPanel.UpdateTeam($stepRows,$null)
      $t.GetMethod('ResetSteps',$f).Invoke($stepPanel,@())
      if($totalSteps.GetValue($stepPanel) -ne $totalBefore){throw "Gen IV total steps $code"}
     }finally{$stepPanel.Dispose()}
    }
    $p.UpdateTeam([string[]]($fieldRows+@("location $locId")),$null)
    $routeIndex=$t.GetField('currentRoute',$f).GetValue($p)
    $here=$routes[$routeIndex-1]
    if($routeIndex -le 0 -or $here.GetType().GetField('title',$f).GetValue($here) -notmatch $routeName){throw "NDS wrong location $code"}
    $t.GetField('pick',$f).SetValue($p,1)
    $t.GetField('footerPage',$f).SetValue($p,2)
    $t.GetField('showRoute',$f).SetValue($p,$true)
    $t.GetField('page',$f).SetValue($p,[Enum]::Parse($t.GetField('page',$f).FieldType,'Home'))
    $hit=$t.GetMethod('Hit',$f)
    if($hit.Invoke($p,@(38,220)) -ne 56){throw "NDS route footer $code"}
    $routeMouse=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,38,220,0)
    $t.GetMethod('OnMouseMove',$f).Invoke($p,@($routeMouse))
    $hoverTip=$t.GetField('routeGrid',$f).GetValue($p)
    if(!$hoverTip.OwnerDraw -or $t.GetField('tip',$f).GetValue($p).GetToolTip($p)){throw "Route tooltip conflict $code"}
    $drawCard=$t.GetMethod('DrawRouteGrid',$f)
    $cardSize=$t.GetMethod('RouteGridSize',$f)
    $firstRouteHint=$hoverTip.GetToolTip($p)
    $previews=$t.GetField('routePreviews',$f).GetValue($p)
    if($previews.Count -lt 2 -or !$firstRouteHint.Contains('Lv.') -or !$firstRouteHint.Contains($previews[0])){throw "Route preview $code $firstRouteHint"}
    foreach($wheelDelta in -120,120,120,-120){
     $t.GetMethod('OnMouseWheel',$f).Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,38,220,$wheelDelta)))
     if($t.GetField('pick',$f).GetValue($p) -ne 1){throw "Route wheel changed battler $code"}
     $cursor=$t.GetField('previewIndex',$f).GetValue($p)
     if(!$hoverTip.GetToolTip($p).Contains($previews[$cursor])){throw "Route wheel tooltip $code"}
     $card=$cardSize.Invoke($p,@())
     if($card.Width -lt 300 -or $card.Height -lt 103 -or $card.Height -gt 346){throw "Route size $code"}
     $picture=[Drawing.Bitmap]::new($card.Width,$card.Height)
     $canvas=[Drawing.Graphics]::FromImage($picture)
     try{
      $drawCard.Invoke($p,@($canvas))
      if($env:PRP_PREVIEW_DIR){$picture.Save("$env:PRP_PREVIEW_DIR/encounters-$code-$cursor.png")}
     }finally{$canvas.Dispose();$picture.Dispose()}
    }
    if($hoverTip.GetToolTip($p) -ne $firstRouteHint){throw "Route wheel wrap $code"}
    $t.GetMethod('OnMouseLeave',$f).Invoke($p,@([EventArgs]::Empty))
    if($hoverTip.GetToolTip($p)){throw "Stale route grid $code"}
    $t.GetMethod('OnMouseMove',$f).Invoke($p,@($routeMouse))
    $badgeSettings=@{}
    foreach($name in 'mask','badgeLayout','badgeStyle'){$badgeSettings[$name]=$t.GetField($name,$f).GetValue($p)}
    try{
     $t.GetField('mask',$f).SetValue($p,255)
     $t.GetField('badgeStyle',$f).SetValue($p,0)
     foreach($routeLayout in 0..5){
      $t.GetField('badgeLayout',$f).SetValue($p,$routeLayout)
      $bodyRect=$t.GetMethod('BadgeBody',$f).Invoke($p,(,$null))
      if($bodyRect.Bottom -gt 214 -or $hit.Invoke($p,@(38,220)) -ne 56 -or $hit.Invoke($p,@(($p.Width-5),220)) -ne 56){throw "Route bar $code $routeLayout"}
      if($bodyRect.Left -gt 0 -and $hit.Invoke($p,@(6,100)) -ne -1){throw "Badge opens route $code $routeLayout"}
     }
    }finally{
     foreach($name in $badgeSettings.Keys){$t.GetField($name,$f).SetValue($p,$badgeSettings[$name])}
    }
    & $pressPanel 38 220
    $wildDex=$t.GetField('dexPanel',$f).GetValue($p)
    if(!$wildDex -or $wildDex.IsDisposed -or $hoverTip.GetToolTip($p)){throw "NDS route jump $code"}
    $selectors=$wildDex.Controls.Find('RouteMethod',$true)
    if($selectors.Count){
     $last=$selectors[0].Items.Count-1
     if($selectors[0].SelectedIndex -ne 0){throw "NDS route overview $code"}
     $click.Invoke($wildDex.Controls.Find('NextMethod',$true)[0],@([EventArgs]::Empty))
     if($wildDex.Controls.Find('RouteMethod',$true)[0].SelectedIndex -ne 1){throw "NDS first method $code"}
     $click.Invoke($wildDex.Controls.Find('PreviousMethod',$true)[0],@([EventArgs]::Empty))
     if($wildDex.Controls.Find('RouteMethod',$true)[0].SelectedIndex -ne $last){throw "NDS method wrap $code"}
     Write-Host "NDS route methods $code $last"
    }
    $preview=New-Object Drawing.Bitmap 328,234
    try{
     $p.DrawToBitmap($preview,$p.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$preview.Save((Join-Path $env:PRP_PREVIEW_DIR "route-$code.png"))}
    }finally{$preview.Dispose();$wildDex.Dispose()}
    Test-LiveRouteIndex ($fieldRows+@("location $locId")) ($fieldRows+@('location 65535'))
    $p.UpdateTeam([string[]]($fieldRows+@('location 65535')),$null)
    if($t.GetField('currentRoute',$f).GetValue($p)){throw "Stale NDS location $code"}
   }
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
   $snapshot[2]='1 123 5 0 20 10 10 10 10 10 20 0 237 10 85 10 338 10 354 10'
   $p.UpdateTeam($snapshot,$null)
   $t.GetField('moveIcons',$f).SetValue($p,$true)
   $p.Width=328
   if($t.GetField('shortcuts',$f).GetValue($p).Length -ne 12){throw 'shortcut count'}
   foreach($region in 0..3){
    $t.GetField('badgeRegion',$f).SetValue($p,$region)
    foreach($layout in 0..5){
     $t.GetField('badgeLayout',$f).SetValue($p,$layout)
     foreach($panelWidth in 300,355,328){
     $p.Width=$panelWidth
     $rect=$t.GetMethod('BadgeBody',$f).Invoke($p,(,$null))
     $spacer=$t.GetField('badgeSpacer',$f)
     if(!$spacer.GetValue($p)){throw 'Badge spacing default'}
     $spacer.SetValue($p,$false)
     $compact=$t.GetMethod('BadgeBody',$f).Invoke($p,(,$null))
     $spacer.SetValue($p,$true)
     $delta=if($region -lt 2){10}else{5}
     if(($compact.Width-$rect.Width)+($compact.Height-$rect.Height) -ne $delta){throw "Badge spacing $region $layout $panelWidth"}
     foreach($probe in @(@(1,70),@(($panelWidth-1),70),@(150,36),@(150,230))){
      if(!$rect.Contains($probe[0],$probe[1]) -and $t.GetMethod('Hit',$f).Invoke($p,$probe) -ne -1){throw "Badge opens unrelated page $region $layout $panelWidth"}
     }
     $levelX=$rect.X+[int](80*$rect.Width/$panelWidth)
     $levelY=$rect.Y+[int](24*$rect.Height/181)
     if($t.GetMethod('Hit',$f).Invoke($p,@($levelX,$levelY)) -ne 50){throw "Short member nature hit $code $layout $region $panelWidth"}
     $summary=$t.GetMethod('LevelTooltip',$f).Invoke($p,@())
     if($summary -notmatch '^Lv[.]5  .+  [+].+  -.+'){throw "Nature details $summary"}
     $x=$rect.X+[int](($panelWidth-138)*$rect.Width/$panelWidth)
     $y=$rect.Y+[int](10*$rect.Height/181)
     if($t.GetMethod('Hit',$f).Invoke($p,@($x,$y)) -ne 52){throw "Badge hit $layout"}
     foreach($probe in @(@(14,158,95),@(30,158,96),@(100,158,10),@(100,174,11),@(100,190,12),@(100,206,13))){
      $mx=$rect.X+[int]($probe[0]*$rect.Width/$panelWidth)
      $my=$rect.Y+[int](($probe[1]-33)*$rect.Height/181)
      if($t.GetMethod('Hit',$f).Invoke($p,@($mx,$my)) -ne $probe[2]){throw "Badge move hit $code $layout $region $panelWidth $probe"}
     }
     if($env:PRP_PREVIEW_DIR -and $region -eq 0 -and $panelWidth -eq 300){
      $smallBadge=[Drawing.Bitmap]::new(300,234)
      try{
       $p.DrawToBitmap($smallBadge,$p.ClientRectangle)
       $smallBadge.Save("$env:PRP_PREVIEW_DIR/badge-moves-$code-$layout.png")
      }finally{$smallBadge.Dispose()}
     }
     }
     $img=New-Object Drawing.Bitmap 328,234
     try{$p.DrawToBitmap($img,(New-Object Drawing.Rectangle 0,0,328,234))}finally{$img.Dispose()}
    }
   }
  }
  "$code OK"
 }finally{$p.Dispose()}
}
