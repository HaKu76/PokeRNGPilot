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
   $bench=$ctrFixture.Clone()
   $bench[136]=$bench[136] -bxor 3
   [BitConverter]::GetBytes([uint16](($sum+1) -band 65535)).CopyTo($bench,22)
   $versions=if($generation -eq 6){'EKJ','EK2','ECR','ECL'}else{'BND','BNE','A2A','A2B'}
   foreach($ver in $versions){
    $group=@('EK','EC','BN','A2').IndexOf($ver.Substring(0,2))
    $layout=$partyType.GetField('ctrBattles',$flags).GetValue($null)[$group]
    $getFoe=$partyType.GetMethod('CtrOpponent',$flags)
    foreach($mode in 'wild','trainer','later','overlap','switch','invalid','idle','pp'){
     $reads=[int[]]@(0)
     $rpc=[Func[int,int,byte[]]]{
      param($address,$size)
      $block=New-Object byte[] ($size+16)
      if($address -eq $layout[2]){
       $reads[0]++
       if($mode -ne 'idle'){$block[16]=1}
       if($mode -eq 'switch' -and $reads[0] -gt 1){$block[16]=2}
      }elseif($size -eq 1){
       if($mode -eq 'pp'){$block[16]=65}
      }elseif($mode -eq 'later' -and $address -eq $layout[1]){
       $block=$bench
      }elseif($mode -eq 'later' -and $address -eq ($layout[1]+484)){
       $block=$ctrFixture
      }elseif(($address -eq $layout[0] -and $mode -notin 'trainer','later') -or ($address -eq $layout[1] -and $mode -in 'trainer','overlap')){
       $block=$ctrFixture.Clone()
       if($mode -eq 'invalid'){$block[22]=$block[22] -bxor 1}
      }
      return ,$block
     }
     $call=[object[]]@($ver,$rpc,0)
     $foe=$getFoe.Invoke($null,$call)
     if($mode -in 'wild','trainer','later'){
      if($foe -ne $row -or $call[2] -ne 254){throw "CTR opponent $ver $mode"}
     }elseif($foe -ne '-' -or $call[2] -ne 255){throw "Invalid opponent $ver $mode"}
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
$sample=$forward.Invoke($null,@([uint32]0,[uint32]37902,1))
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
 $cq=$cd.Controls.Find('filter',$true)[0]
 $urls=@($cl.Items|ForEach-Object {$_.Tag})
 $expected=[regex]::Matches([IO.File]::ReadAllText("$PWD/CREDITS.md"),'https://github\.com/[a-zA-Z0-9_.-]+/[a-zA-Z0-9_.-]+')|ForEach-Object {$_.Value}|Sort-Object -Unique
 if($expected.Count -lt 34 -or ($expected|Where-Object {$_ -notin $urls}) -or ($urls|Sort-Object -Unique).Count -ne $urls.Count){throw "Missing or duplicate project"}
 foreach($q in 'Dolphin','Ironmon'){
  $cq.Text=$q
  if($cl.Items.Count -ne 2){throw "Credits filter $q"}
 }
 $cq.Text=''
 if($cl.Items.Count -ne $urls.Count){throw 'Credits clear filter'}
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
$extType=$a.GetType('Pilot+TeamPanel+TrackerExtension')
$ef=[Reflection.BindingFlags]'Instance,NonPublic,Public'
foreach($sample in 'BattleHP','loop','bad','memory'){
 $src=switch($sample){
  'BattleHP' {[IO.File]::ReadAllBytes("$PWD/scripts/extensions/BattleHP.lua")}
  'loop' {[Text.Encoding]::UTF8.GetBytes("return function() while true do end end")}
  'bad' {[Text.Encoding]::UTF8.GetBytes("return !")}
  'memory' {[Text.Encoding]::UTF8.GetBytes("return function() return {status=string.rep('z',8000000)} end")}
 }
 $ext=[Activator]::CreateInstance($extType,$ef,$null,@(,[byte[]]$src),$null)
 try{
  $live=$extType.GetProperty('live',$ef).GetValue($ext,$null)
  if($live -ne ($sample -eq 'BattleHP')){throw "Extension state $sample"}
  if(!$live){continue}
  $data=New-Object int[] 45
  $data[30]=25;$data[31]=8;$data[32]=21;$data[33]=21
  $tick=$extType.GetMethod('Tick',$ef)
  $tick.Invoke($ext,@('afterBattleBegins',$data.PSObject.BaseObject))
  foreach($hp in 21,12,18){$data[32]=$hp;$tick.Invoke($ext,@('afterBattleDataUpdate',$data.PSObject.BaseObject))}
  $value=$extType.GetField('status',$ef).GetValue($ext)
  if($extType.GetField('version',$ef).GetValue($ext) -ne '1.2' -or $extType.GetField('author',$ef).GetValue($ext) -ne 'PokeRNGPilot'){throw 'Extension metadata'}
  $configure=$extType.GetMethod('Configure',$ef)
  $configure.Invoke($ext,$null)
  if($extType.GetField('status',$ef).GetValue($ext) -match ' HP'){throw 'Enemy HP leaked into party filter'}
  $configure.Invoke($ext,$null)
  if($extType.GetField('status',$ef).GetValue($ext) -notmatch '6 HP'){throw 'Lost HP on filter change'}
  if($value -notmatch '\+6 HP' -or $value -notmatch '-9 HP'){throw "Extension HP $value"}
  $tick.Invoke($ext,@('afterBattleBegins',$data.PSObject.BaseObject))
  $tick.Invoke($ext,@('afterBattleDataUpdate',$data.PSObject.BaseObject))
  if($extType.GetField('status',$ef).GetValue($ext) -match ' HP'){throw 'Extension battle reset'}
 }finally{$ext.Dispose()}
}
$persistSource=[Text.Encoding]::UTF8.GetBytes(@"
local api=TrackerAPI
local function read(k) return api.getExtensionSetting('My_Test',k) end
if read('flag')~=nil then
 assert(read('flag')==false and read('decimal')==1.25 and read('count')==42)
 assert(read('text_value')=='line\n'..string.char(0,228,184,173))
 return {status='loaded'}
end
return {status='new',configureOptions=function()
 api.saveExtensionSetting('My Test','flag',false)
 api.saveExtensionSetting('My Test','decimal',1.25)
 api.saveExtensionSetting('My Test','count','42')
 api.saveExtensionSetting('My Test','text value','line\n'..string.char(0,228,184,173))
end}
"@)
$optionFile="$tmp/BPE.ini.extensions.Test.lua.settings"
foreach($expected in 'new','loaded','broken'){
 if($expected -eq 'broken'){[IO.File]::WriteAllBytes($optionFile,[Text.Encoding]::ASCII.GetBytes('PRP1x'))}
 $instance=[Activator]::CreateInstance($extType,$ef,$null,@($persistSource,$optionFile),$null)
 try{
  $seen=$extType.GetField('status',$ef).GetValue($instance)
  if($seen -ne $(if($expected -eq 'loaded'){'loaded'}else{'new'})){throw "Extension settings $expected $seen"}
  if($expected -eq 'new'){$configure.Invoke($instance,$null)}
 }finally{$instance.Dispose()}
}
$hpBytes=[IO.File]::ReadAllBytes("$PWD/scripts/extensions/BattleHP.lua")
foreach($version in 'BPE','BPR','BPE'){
 $hpFile="$tmp/$version.ini.extensions.BattleHP.lua.settings"
 $already=[IO.File]::Exists($hpFile)
 $instance=[Activator]::CreateInstance($extType,$ef,$null,@($hpBytes,$hpFile),$null)
 try{
  $seen=$extType.GetField('status',$ef).GetValue($instance)
  if($seen -ne $(if($already){"1$([char]0x2013)6"}else{"1$([char]0x2013)9"})){throw "BattleHP settings $version $seen"}
  $configure.Invoke($instance,$null)
 }finally{$instance.Dispose()}
}
$ballSource=[Text.Encoding]::UTF8.GetBytes(@"
local ext={}
function ext.afterRedraw()
 local images=Constants.PixelImages
 local count=0
 for key,image in pairs(images) do
  count=count+1
  assert(#image>0 and #image[1]>0,key)
  for _,row in ipairs(image) do
   for _,v in ipairs(row) do assert(type(v)=='number' and v>=0,key) end
  end
 end
 assert(count==48 and #images.GEAR==8 and #images.BACK_ARROW[1]==16)
 assert(images.STAR:getColors()[3]==Drawing.Colors.WHITE and images.CALENDAR:getColors()[3]==Drawing.Colors.RED)
 assert(images.HEART.iconColors[1]==0xFFF04037 and Drawing.ColorEffects.DISABLE==0xB0000000)
 local draw,balls=Drawing.drawImageAsPixels,TrackerScreen.PokeBalls
 local marks=''
 Drawing.drawImageAsPixels=function(image,x,y,palette,shadow)
  assert(x==240+9*#marks and y==3)
  local master=image==Constants.PixelImages.MASTERBALL_SMALL
  assert(master==(image[3][3]==4))
  marks=marks..(palette==balls.ColorListFainted and '-' or master and palette==balls.ColorListMasterBall and 'M' or 'P')
  draw(image,x,y,palette,shadow)
 end
 Drawing.drawTrainerTeamPokeballs(240,3,0xff202020)
 Drawing.drawImageAsPixels=draw
 ext.status=marks
end
return ext
"@)
$ballProbe=[Activator]::CreateInstance($extType,$ef,$null,@(,$ballSource),$null)
try{
 $ballData=$extType.GetField('snapshot',$ef).GetValue($ballProbe)
 $ballData[30]=1
 $ballData[49]=349
 foreach($region in 0,1){
  $ballData[53]=3+(6 -shl 8)+(9 -shl 16)+($region -shl 24)
  $extType.GetMethod('Tick',$ef).Invoke($ballProbe,@('afterRedraw',$ballData))
  $expect=if($region){'MM-MM-'}else{'PP-PP-'}
  if($extType.GetField('status',$ef).GetValue($ballProbe) -ne $expect){throw "Trainer balls $region $($extType.GetField('error',$ef).GetValue($ballProbe))"}
 }
}finally{$ballProbe.Dispose()}
$callbackSource=[Text.Encoding]::UTF8.GetBytes("local x={} function x.onButtonClicked(b) if b.id==132 then assert(b.type==Constants.ButtonTypes.CHECKBOX and type(b.toggleState)=='boolean') x.status=tostring(b.toggleState) return end if b.id==45 then assert(b.page=='Menu' and b.text==b:getText()) x.status=b:getText() return end if b.id==0 then assert(b:isVisible() and b.isHighlighted and b.type==Constants.ButtonTypes.POKEMON_ICON and b:getIconId()==1 and b.box[1]==240 and b.clickableArea[3]==33 and b.mouseX==252 and b.page=='Home') end x.status=b.id..'/'..b.x..'/'..b.y end function x.afterRedraw() x.status=x.status..'!' end return x")
$callbacks=[Activator]::CreateInstance($extType,$ef,$null,@(,$callbackSource),$null)
try{
 $dispatch=$extType.GetMethod('Dispatch',$ef)
 $dispatch.Invoke($callbacks,@('onButtonClicked:15:275:10'))
 $dispatch.Invoke($callbacks,@('afterRedraw'))
 if($extType.GetField('status',$ef).GetValue($callbacks) -ne '15/275/10!'){throw 'Extension click and redraw'}
 $dispatch.Invoke($callbacks,@('onButtonClicked:0:12:9:240:0:33:33:7:1:1:252:9:Home'))
 if($extType.GetField('status',$ef).GetValue($callbacks) -ne '0/12/9'){throw 'Extension button metadata'}
 $caption=([string][char]0x56fe)+([char]0x9274)+': Look up'
 $dispatch.Invoke($callbacks,@("onButtonClicked:45:12:9:240:0:33:33:2:0:0:252:9:Menu:$caption"))
 if($extType.GetField('status',$ef).GetValue($callbacks) -ne $caption){throw 'Extension UTF8 button text'}
 foreach($state in 0,1){
  $dispatch.Invoke($callbacks,@("onButtonClicked:132:210:42:430:33:90:26:3:0:${state}:450:42:Coverage:Final only"))
  if($extType.GetField('status',$ef).GetValue($callbacks) -ne ([bool]$state).ToString().ToLowerInvariant()){throw "Lua checkbox $state"}
 }
}finally{$callbacks.Dispose()}
$overlaySource=[Text.Encoding]::UTF8.GetBytes("local x={} function x.afterRedraw() local h=Input.StatHighlighter Drawing.initialize() Drawing.clearGUI() Drawing.drawInputOverlay() x.status=h:getSelectedStat()..'/'..tostring(h:isActive())..'/'..tostring(h:shouldDisplay()) end return x")
$overlay=[Activator]::CreateInstance($extType,$ef,$null,@(,$overlaySource),$null)
try{
 $inputWords=New-Object int[] ($extType.GetField('snapshot',$ef).GetValue($overlay).Length)
 foreach($frame in 0,29,30,59,60,149,150){
  $inputWords[48]=7+(4 -shl 8)+($frame -shl 11)+(352 -shl 19)
  $extType.GetMethod('Tick',$ef).Invoke($overlay,@('afterRedraw',$inputWords.PSObject.BaseObject))
  $want='spa/'+($frame -lt 150).ToString().ToLowerInvariant()+'/'+($frame -lt 150 -and $frame%60 -lt 30).ToString().ToLowerInvariant()
  if($extType.GetField('status',$ef).GetValue($overlay) -ne $want){throw "Highlight $frame $want $($extType.GetField('error',$ef).GetValue($overlay))"}
 }
}finally{$overlay.Dispose()}
$buttonSource=[Text.Encoding]::UTF8.GetBytes(@"
local x={status=''}
function x.onButtonClicked(b) x.status=x.status..b.text end
function x.afterRedraw()
 if x.done then return end
 for i=1,3 do
  Drawing.drawButton{box={245,10,12,12},clickableArea={250,20,20,20},text=tostring(i),
   type=Constants.ButtonTypes.FULL_BORDER,isVisible=function() return i~=2 and not x.done end,
   onClick=function(self) x.done=true x.status=x.status..'!' end}
 end
end
return x
"@)
$custom=[Activator]::CreateInstance($extType,$ef,$null,@(,$buttonSource),$null)
try{
 $pointer=$extType.GetMethod('Pointer',$ef)
 $dispatch.Invoke($custom,@('afterRedraw'))
 if($pointer.Invoke($custom,@(245,10)) -or !$pointer.Invoke($custom,@(270,40))){throw 'Custom click area'}
 $dispatch.Invoke($custom,@('afterRedraw'))
 if($extType.GetField('status',$ef).GetValue($custom) -ne '1!3!' -or $pointer.Invoke($custom,@(260,30))){throw 'Custom button queue'}
}finally{$custom.Dispose()}
$resolve=$a.GetType('Pilot+TeamPanel').GetMethod('ResolveExtensions',$flags)
$registry=[Activator]::CreateInstance($resolve.GetParameters()[0].ParameterType)
$created=@()
try{
 foreach($spec in 'Child:Middle','Middle:Base','LoopA:LoopB','LoopB:LoopA','Base:'){
  $name,$required=$spec.Split(':')
  $lua="local x={requiredExtKeys={'$required'}} function x.startup() x.status='ready' end return x"
  if($name -eq 'Base'){$lua="local x={data={true,4.5,'ready'},count=0} x.tools={{n=3}} x.tools[1].add=function(self,v) self.n=self.n+v return self.n end x.tools[1]['a.b']=function(v) return v*2 end function x.press(config) local btn=config.list[1] return btn:onClick(7),btn['get.text']() end function x.apply(a,fn,b) local v=fn(a) return fn({v=v+b}) end function x:plus(v) return self.count+v,nil,{self.count} end function x.echo(v) return v end function x.fail() error('base error') end function x.afterProgramDataUpdate() x.count=x.count+1 end return x"}
  if($name -eq 'Middle'){$lua="local x={requiredExtKeys={'Base'}} function x.startup() local b=CustomCode.ExtensionLibrary.Base.selfObject assert(TrackerAPI.isExtensionEnabled('Base') and TrackerAPI.getExtensionSelf('Base')==b) assert(b.data[1] and b.data[2]==4.5 and b.startup==nil) x.status=b.data[3] end function x.testFailure() CustomCode.ExtensionLibrary.Base.selfObject.fail() end function x.afterProgramDataUpdate() local b=CustomCode.EnabledExtensions[1].selfObject local tools=b.tools[1] assert(tools:add(5)==tools.n+5 and tools['a.b'](4)==8) local btn={count=3} function btn:onClick(v) self.count=self.count+v return self.count end btn['get.text']=function() return tostring(btn.count) end local count,label=b.press({list={btn}}) assert(count==10 and label=='10' and btn.count==10) local calls=0 local z,m,r=b.apply({v=3},function(a) calls=calls+1 return a.v*2,nil,{a.v} end,4) assert(calls==2 and z==20 and m==nil and r[1]==10) local sum,gap,t=b:plus(7) assert(sum==b.count+7 and gap==nil and t[1]==b.count and b.echo(true)) x.status=tostring(b.count) b.count=999 end return x"}
  if($name -eq 'Child'){$lua="local x={requiredExtKeys={'Middle'}} function x.startup() x.status=CustomCode.ExtensionLibrary.Middle.selfObject.status end return x"}
  $scriptBytes=[Text.Encoding]::UTF8.GetBytes($lua)
  $entry=[Activator]::CreateInstance($extType,$ef,$null,@(,$scriptBytes),$null)
  $created+=$entry
  $registry.Add("$name.lua",$entry)
 }
 $order=$resolve.Invoke($null,@(,$registry))
 if($order.Count -ne 3 -or $order[0] -ne $created[4] -or $order[1] -ne $created[1] -or $order[2] -ne $created[0]){throw 'Extension startup order'}
 if($extType.GetField('error',$ef).GetValue($created[2]) -notmatch 'LoopB'){throw 'Extension cycle'}
 foreach($n in 1,2){
  $dispatch.Invoke($created[4],@('afterProgramDataUpdate'))
  $dispatch.Invoke($created[1],@('afterProgramDataUpdate'))
  if($extType.GetField('status',$ef).GetValue($created[1]) -ne "$n"){throw 'Extension dependency isolation'}
 }
 $second=[Activator]::CreateInstance($resolve.GetParameters()[0].ParameterType)
 try{
  foreach($key in 'Base.lua','Middle.lua'){
   $body=if($key -eq 'Base.lua'){"return {count=77, tools={check=function() return 77 end}, fail=function() error('base error') end}"}else{"local x={requiredExtKeys={'Base'}} function x.startup() x.cached=CustomCode.ExtensionLibrary.Base.selfObject.tools.check x.status=tostring(x.cached()) end function x.unload() x.cached() end return x"}
   $b=[Text.Encoding]::UTF8.GetBytes($body)
   $second.Add($key,[Activator]::CreateInstance($extType,$ef,$null,@(,$b),$null))
  }
  [void]$resolve.Invoke($null,@(,$second))
  $dispatch.Invoke($created[1],@('afterProgramDataUpdate'))
  if($extType.GetField('status',$ef).GetValue($second['Middle.lua']) -ne '77' -or $extType.GetField('status',$ef).GetValue($created[1]) -ne '2'){throw 'Cross-panel extension state'}
  $second['Base.lua'].Dispose()
  $dispatch.Invoke($second['Middle.lua'],@('unload'))
  if($extType.GetField('error',$ef).GetValue($second['Middle.lua']) -notmatch 'Dependency closed'){throw 'Stale dependency method'}
 }finally{foreach($other in $second.Values){$other.Dispose()}}
 foreach($scenario in 'expired','failure','busy','nested','later','repeat','replace'){
  $pair=[Activator]::CreateInstance($resolve.GetParameters()[0].ParameterType)
  try{
   $provider="local f local x={} function x.store(cb) f=cb end function x.nested(t) f=function() return t.btn:onClick(3) end end function x.run() local a,b=f() x.status=a..'/'..b end function x.apply(cb) cb() end function x.ping() end return x"
   $action=switch($scenario){
    'nested' {"b.nested({btn={v=4,onClick=function(self,n) self.v=self.v+n return self.v,n end}})"}
    'busy' {"b.apply(function() b.ping() end)"}
    'failure' {"b.apply(function() error('callback failed') end)"}
    'replace' {"for i=1,32 do b.store(function() return 7,i end) end"}
    'repeat' {"local i=0 b.store(function() i=i+1 return i,2 end) b.run()"}
    default {"b.store(function() return 7,3 end)"}
   }
   $consumer="return {requiredExtKeys={'Base'},test=function() local b=CustomCode.ExtensionLibrary.Base.selfObject $action end}"
   foreach($key in 'Base.lua','Middle.lua'){
    $src=if($key -eq 'Base.lua'){$provider}else{$consumer}
    $pair.Add($key,[Activator]::CreateInstance($extType,$ef,$null,@(,[Text.Encoding]::UTF8.GetBytes($src)),$null))
   }
   [void]$resolve.Invoke($null,@(,$pair))
   $dispatch.Invoke($pair['Middle.lua'],@('test'))
   if($scenario -eq 'replace'){for($i=0;$i -lt 36;$i++){$dispatch.Invoke($pair['Middle.lua'],@('test'))}}
   $consumerError=$extType.GetField('error',$ef).GetValue($pair['Middle.lua'])
   if($scenario -in 'busy','failure'){
    $expected=if($scenario -eq 'busy'){'Dependency busy'}else{'callback failed'}
    if($consumerError -notmatch $expected){throw "Callback $scenario $consumerError"}
   }else{
    if($consumerError){throw "Callback registration $scenario $consumerError"}
    if($scenario -eq 'expired'){$pair['Middle.lua'].Dispose()}
    $dispatch.Invoke($pair['Base.lua'],@('run'))
    $callbackError=$extType.GetField('error',$ef).GetValue($pair['Base.lua'])
    if($scenario -eq 'expired'){
     if($callbackError -notmatch 'Callback expired'){throw "Stale callback $callbackError"}
     continue
    }
    $expected=if($scenario -eq 'repeat'){'2/2'}elseif($scenario -eq 'replace'){'7/32'}else{'7/3'}
    if($callbackError -or $extType.GetField('status',$ef).GetValue($pair['Base.lua']) -ne $expected){throw "Delayed callback $scenario $callbackError"}
    if($scenario -eq 'nested'){
     $dispatch.Invoke($pair['Base.lua'],@('run'))
     if($extType.GetField('status',$ef).GetValue($pair['Base.lua']) -ne '10/3'){throw 'Delayed receiver state'}
    }
   }
   $dispatch.Invoke($pair['Base.lua'],@('ping'))
   if($extType.GetField('error',$ef).GetValue($pair['Base.lua'])){throw 'Provider stack'}
  }finally{foreach($ext in $pair.Values){$ext.Dispose()}}
 }
 [void]$registry.Remove('Base.lua')
 $order=$resolve.Invoke($null,@(,$registry))
 if($order.Count -or $extType.GetField('started',$ef).GetValue($created[0])){throw 'Dependency disable'}
 $registry.Add('Base.lua',$created[4])
 $order=$resolve.Invoke($null,@(,$registry))
 if($order.Count -ne 3 -or $extType.GetField('status',$ef).GetValue($created[0]) -ne 'ready'){throw 'Dependency recovery'}
 $dispatch.Invoke($created[1],@('testFailure'))
 if($extType.GetField('error',$ef).GetValue($created[1]) -notmatch 'base error'){throw 'Missing dependency error'}
 $dispatch.Invoke($created[4],@('afterProgramDataUpdate'))
 if($extType.GetField('error',$ef).GetValue($created[4])){throw 'Dependency stack not restored'}
}finally{foreach($entry in $created){$entry.Dispose()}}
'Tracker extensions OK'
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
function Test-StatsPages($p,$t,$f,$code){
 $t.GetMethod('ShowCounters',$f).Invoke($p,@())
 $statsView=$t.GetField('counterPanel',$f).GetValue($p)
 $statsBitmap=New-Object Drawing.Bitmap $statsView.Width,$statsView.Height
 try{
  $statsView.DrawToBitmap($statsBitmap,$statsView.ClientRectangle)
  $overview=$statsBitmap.Clone()
  $page=@($statsView.Controls[0].Controls | Where-Object Width -eq 86)[0]
  $caption=$page.Text
  $click=[Windows.Forms.Button].GetMethod('OnClick',$f)
  $click.Invoke($page,@([EventArgs]::Empty))
  if($page.Text -eq $caption){throw "Stats page $code"}
  $statsView.DrawToBitmap($statsBitmap,$statsView.ClientRectangle)
  $different=$false
  for($y=30;$y -lt $statsBitmap.Height -and !$different;$y++){
   for($x=0;$x -lt $statsBitmap.Width;$x++){
    if($overview.GetPixel($x,$y) -ne $statsBitmap.GetPixel($x,$y)){$different=$true;break}
   }
  }
  if(!$different){throw "Stats page content $code"}
  $click.Invoke($page,@([EventArgs]::Empty))
  if($page.Text -ne $caption){throw "Stats overview $code"}
 }finally{if($overview){$overview.Dispose()};$statsBitmap.Dispose();$statsView.Dispose()}
}
foreach($sampleCode in 'BPEJ','CPUJ','IREJ','EKJJ','A2AJ'){
 $previewPanel=[Activator]::CreateInstance($t,@($sampleCode))
 try{
  $previewPanel.Size=New-Object Drawing.Size 328,234
  $t.GetField('displayGender',$f).SetValue($previewPanel,$true)
  $sampleRows=[string[]]@('10 0 0 0 0 0 0 0','','1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10','-','-','-','-','-','-','-1 0')
  $previewPanel.UpdateTeam($sampleRows,$null)
  if($sampleCode -in 'BPEJ','CPUJ','IREJ'){
   $repelSrc=[Text.Encoding]::UTF8.GetBytes("local x={} function x.afterRedraw() local r=Program.ActiveRepel assert(Drawing.getImagePath('Repel')=='ironmon_tracker/images/icons/repel.png') r:draw() x.status=r.stepCount..'/'..r.duration..'/'..tostring(r:shouldDisplay()) end return x")
   $repelExt=[Activator]::CreateInstance($extType,$ef,$null,@(,$repelSrc),$null)
   $repelBmp=New-Object Drawing.Bitmap 328,234
   try{
    foreach($left in 250,42,0){
     $previewPanel.UpdateTeam([string[]]($sampleRows+@("repel $left")),$null)
     $previewPanel.DrawToBitmap($repelBmp,$previewPanel.ClientRectangle)
     if($env:PRP_PREVIEW_DIR -and $left -eq 250){$repelBmp.Save((Join-Path $env:PRP_PREVIEW_DIR "repel-$sampleCode.png"))}
     $snapshotRepel=$t.GetMethod('ExtensionParty',$f).Invoke($previewPanel,@())
     $extType.GetMethod('Tick',$ef).Invoke($repelExt,@('afterRedraw',$snapshotRepel))
     $expectRepel=if($left){"$left/250/true"}else{"0/100/false"}
     if($extType.GetField('status',$ef).GetValue($repelExt) -ne $expectRepel){throw "Repel overlay $sampleCode $left $($extType.GetField('status',$ef).GetValue($repelExt)) $($extType.GetField('error',$ef).GetValue($repelExt))"}
    }
   }finally{$repelBmp.Dispose();$repelExt.Dispose()}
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
   $link=$t.GetMethod('HistoryLink',$f)
   $hh=$t.GetMethod('HitBody',$f)
   $wheel={param($hostPanel,$amount)
    $t.GetMethod('OnMouseWheel',$f).Invoke($hostPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,100,110,$amount)))
   }
   $offset=$t.GetField('scroll',$f)
   foreach($kind in 'Seen','History'){
    $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,$kind))
    $entries=$t.GetMethod('HistoryRows',$f).Invoke($histPanel,@())
    $originalCount=$entries.Count
    if(!$originalCount){throw "Missing $kind fixture $sampleCode"}
    while($entries.Count -lt 7){$entries.Add($entries[0])}
    & $wheel $histPanel -120
    & $wheel $histPanel -120
    if($offset.GetValue($histPanel) -ne 6 -or $hh.Invoke($histPanel,@(290,210)) -ne -1){throw "Last $kind page $sampleCode"}
    & $wheel $histPanel 120
    if($offset.GetValue($histPanel) -ne 0 -or $hh.Invoke($histPanel,@(20,210)) -ne -1){throw "First $kind page $sampleCode"}
    $entries.RemoveRange($originalCount,($entries.Count-$originalCount))
   }
   if($link.Invoke($histPanel,@(0)) -ne 4 -or $hh.Invoke($histPanel,@(30,68)) -ne 150){throw "History lookup $sampleCode"}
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
    if($t.GetField('scroll',$f).GetValue($histPanel) -ne 6){throw "Pad paging $sampleCode"}
   }else{$t.GetField('scroll',$f).SetValue($histPanel,6)}
   if($link.Invoke($histPanel,@(0)) -ne 1 -or $hh.Invoke($histPanel,@(30,90)) -ne -1){throw "History page $sampleCode"}
   $known=$t.GetMethod('KnowsMove',[Reflection.BindingFlags]'Static,NonPublic')
   $hm=$t.GetField('slots',$f).GetValue($histPanel)[0]
   if($known.Invoke($null,@($hm.PSObject.BaseObject,1)) -or !$known.Invoke($null,@($hm.PSObject.BaseObject,242))){throw "History move replacement $sampleCode"}
   $t.GetField('scroll',$f).SetValue($histPanel,0)
   foreach($section in 'History','Seen'){
    $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,$section))
    $wheel={param($hostPanel,$amount)
    $t.GetMethod('OnMouseWheel',$f).Invoke($hostPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,100,110,$amount)))
   }
   $offset=$t.GetField('scroll',$f)
   foreach($kind in 'Seen','History'){
    $hv.SetValue($histPanel,[Enum]::Parse($hv.FieldType,$kind))
    $entries=$t.GetMethod('HistoryRows',$f).Invoke($histPanel,@())
    $originalCount=$entries.Count
    if(!$originalCount){throw "Missing $kind fixture $sampleCode"}
    while($entries.Count -lt 7){$entries.Add($entries[0])}
    & $wheel $histPanel -120
    & $wheel $histPanel -120
    if($offset.GetValue($histPanel) -ne 6 -or $hh.Invoke($histPanel,@(290,210)) -ne -1){throw "Last $kind page $sampleCode"}
    & $wheel $histPanel 120
    if($offset.GetValue($histPanel) -ne 0 -or $hh.Invoke($histPanel,@(20,210)) -ne -1){throw "First $kind page $sampleCode"}
    $entries.RemoveRange($originalCount,($entries.Count-$originalCount))
   }
   if($link.Invoke($histPanel,@(0)) -ne 4){throw "History species $sampleCode"}
    $t.GetMethod('OnMouseDown',$f).Invoke($histPanel,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,30,68,0)))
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
    $idx=$dexHost.Controls.Find('DexIndex',$true)[0]
    $idx.SelectedIndex=30
    $quick.Invoke($histPanel,@(0))
    $quick.Invoke($histPanel,@(1))
    $selectedRow=$idx.SelectedIndex
    $firstRow=$idx.TopIndex
    if($selectedRow -le 30){throw 'Dex pad paging'}
    [Windows.Forms.Control].GetMethod('OnKeyDown',$f).Invoke($idx,@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Enter)))
    if(!$idx.IsDisposed){throw 'Dex index navigation'}
    $quick.Invoke($histPanel,@(513))
    $restored=$dexHost.Controls.Find('DexIndex',$true)[0]
    if($restored.SelectedIndex -ne $selectedRow -or $restored.TopIndex -ne $firstRow){throw 'Dex list position'}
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
    if($t.GetField('marks',$f).GetValue($histPanel)[7][1] -ne '+'){throw "NDS locked stat mark $sampleCode"}
    $histPanel.UpdateTeam($sampleRows,$null)
    $pinnedEvent=$t.GetMethod('ExtensionButton',$f).Invoke($histPanel,@(6,208,10)).Split(':')
    if($pinnedEvent[8] -ne '7' -or [int]$pinnedEvent[9] -ne $viewed.GetValue($histPanel,$null)[0]){throw "Pinned callback $sampleCode"}
    if($viewed.GetValue($histPanel,$null)[1] -ne 333 -or $live[6]){throw "Pin after battle $sampleCode"}
    $bitmap=New-Object Drawing.Bitmap 328,234
    try{$histPanel.DrawToBitmap($bitmap,$histPanel.ClientRectangle)}finally{$bitmap.Dispose()}
    $t.GetMethod('ProcessCmdKey',$f).Invoke($histPanel,@((New-Object Windows.Forms.Message).PSObject.BaseObject,[Windows.Forms.Keys]::L))|Out-Null
    if($viewed.GetValue($histPanel,$null)[1] -ne 123){throw "Unpin after battle $sampleCode"}
    $histPanel.UpdateTeam($doubleRows,$null)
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
$optionSource=[Text.Encoding]::UTF8.GetBytes(@"
local api=TrackerAPI
local e={}
function e.startup()
 assert(api.getOption("Show nicknames")==false)
 assert(not api.setTheme() and not api.setTheme("bad") and not api.setTheme(nil,"missing"))
 assert(api.setTheme(nil,"Leaf Green"))
 assert(api.getTheme()==api.getTheme("Leaf Green"))
 local fire=api.getTheme("Fire Red")
 assert(not api.setTheme(fire,"Invalid|Name",true))
 assert(api.setTheme(fire:lower(),"Sample",true))
 assert(api.getTheme()==fire and api.getTheme("Sample")==fire)
 assert(Options["Allow sprites to walk"] and Options["Determine friendship readiness"])
 assert(api.setOption("Allow sprites to walk",false))
 assert(api.setOption("Determine friendship readiness",false))
 assert(not Options["Allow sprites to walk"] and not Options["Determine friendship readiness"])
 assert(api.setOption("Show nicknames",true))
 assert(api.setOption("Display gender",true))
 assert(api.setOption("Show physical special icons",false))
 assert(api.setOption("Color stat numbers by nature",false))
 assert(api.setOption("Allow carousel rotation",false))
 assert(api.setOption("Calculate variable damage",false))
 assert(api.setOption("Show last damage calcs",false))
 for i=1,6 do
  assert(api.setOption("Pokemon icon set",tostring(i)))
  assert(api.getOption("Pokemon icon set")==tostring(i))
  local style=Options.getIconSet()
  assert(Options.IconSetMap[i]==style and Options.IconSetMap[tostring(i)]==style)
  assert(Drawing.getImagePath("PokemonIcon","25")=="ironmon_tracker/images/"..style.folder.."/25"..style.extension)
  assert(not Drawing.getImagePath("PokemonIcon","../25"))
 end
 assert(Options.getIconSet().isAnimated and Options.CONTROLS["Info shortcut"]=="R")
 assert(not api.setOption("Pokemon icon set","7"))
 assert(api.getOption("Info shortcut")=="R")
 assert(not api.setOption("Info shortcut","Start","CONTROLS"))
 assert(not api.setOption("Info shortcut","B","FILES"))
 assert(not api.setOption("Info shortcut","B, A","CONTROLS"))
 assert(api.setOption("Info shortcut","B","CONTROLS"))
 assert(api.getOption("Info shortcut")=="B")
 assert(api.setOption("CarouselSpeed","3"))
 assert(api.getOption("CarouselSpeed")=="3" and api.getOption("Show nicknames"))
 assert(not api.setOption("Show nicknames","false"))
 assert(not api.setOption("CarouselSpeed","9"))
 assert(not api.setOption("Unknown",true) and api.getOption("Unknown")==nil)
end
function e.configureOptions()
 assert(api.getOption("Show nicknames")==false)
 assert(not api.changeScreen(TrackerScreen))
 assert(not api.setTheme(nil,"Leaf Green"))
 assert(not api.setOption("Display pedometer",true))
 e.status="protected"
end
return e
"@)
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
$optPanel=[Activator]::CreateInstance($t,@('BPEJ'))
$viewerFlag=$t.GetField('showLeadViewer',$f)
$overrideField=$t.GetField('viewerOverride',$f)
$viewerFlag.SetValue($optPanel,$true)
$pictureSource=[Text.Encoding]::UTF8.GetBytes(@"
local p=Drawing.AnimatedPokemon
return {
 startup=function()
  Drawing.setupAnimatedPictureBox()
  assert(p:isVisible() and p.POPUP_HEIGHT==250)
  Drawing.setAnimatedPokemon(25)
  Drawing.relocateAnimatedPokemon()
 end,
 configureOptions=function() p:hide() end,
 afterEachFrame=function() p:setPokemon(4) p:show() end,
 afterRedraw=function() p:destroy() assert(not p:isVisible()) end
}
"@)
$picExt=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('picture.lua',$pictureSource))
try{
 if($overrideField.GetValue($optPanel) -ne 25){throw "Picture startup $($extType.GetField('error',$ef).GetValue($picExt))"}
 $extType.GetMethod('Configure',$ef).Invoke($picExt,@())
 if($overrideField.GetValue($optPanel) -ne -2){throw 'Picture hide'}
 foreach($picStep in @(@('frames:1:16:0:1',4),@('afterRedraw',0),@('frames:1:16:0:1',4))){
  $dispatch.Invoke($picExt,@($picStep[0]))
  if($overrideField.GetValue($optPanel) -ne $picStep[1]){throw "Picture event $picStep"}
 }
}finally{$picExt.Dispose();$viewerFlag.SetValue($optPanel,$false)}
if($overrideField.GetValue($optPanel) -ne 0){throw 'Picture extension unload'}
$probe=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('options.lua',$optionSource))
try{
 if(!$t.GetField('showNickname',$f).GetValue($optPanel)){throw "Option write $($extType.GetField('error',$ef).GetValue($probe))"}
 $reopened=[Activator]::CreateInstance($t,@('BPEJ'))
 try{
  $fire=(Get-Content assets/ironmon/themes.txt -First 1).Split('|')[1]
  if($t.GetMethod('ThemeCode',$f).Invoke($reopened,@()) -ne $fire -or $t.GetField('savedThemes',$f).GetValue($reopened)['Sample'] -ne $fire){throw 'Theme reload'}
  $t.GetMethod('ShowOptions',$f).Invoke($reopened,@(2))
  $themePane=$t.GetField('optionsPanel',$f).GetValue($reopened)
  $themeList=@($themePane.Controls[0].Controls | Where-Object {$_ -is [Windows.Forms.ComboBox]})[0]
  if(!$themeList.Items.Contains('Sample')){throw 'Missing saved theme'}
  $themePane.Dispose()
  if($t.GetField('allowWalking',$f).GetValue($reopened) -or $t.GetField('friendshipReadiness',$f).GetValue($reopened)){throw 'Extension options high flags reload'}
  if($t.GetField('padBindings',$f).GetValue($reopened)[8] -ne 1 -or $t.GetField('iconSet',$f).GetValue($reopened) -ne 7 -or $t.GetField('rotateDamage',$f).GetValue($reopened) -or $t.GetField('variablePower',$f).GetValue($reopened)){throw 'Extended options reload'}
  if(!$t.GetField('displayGender',$f).GetValue($reopened) -or $t.GetField('showCategory',$f).GetValue($reopened) -or $t.GetField('natureNumbers',$f).GetValue($reopened)){throw 'Battle display settings'}
  if(!$t.GetField('showNickname',$f).GetValue($reopened) -or $t.GetField('rotation',$f).GetValue($reopened) -ne 0 -or $t.GetField('stoppedSpeed',$f).GetValue($reopened) -ne 4){throw 'Option reload'}
 }finally{$reopened.Dispose()}
 $t.GetField('showNickname',$f).SetValue($optPanel,$false)
 $t.GetMethod('ShowOptions',$f).Invoke($optPanel,@(0))
 $editor=$t.GetField('optionsPanel',$f).GetValue($optPanel)
 $extType.GetMethod('Configure',$ef).Invoke($probe,@())
 if($extType.GetField('status',$ef).GetValue($probe) -ne 'protected'){throw 'Option editor guard'}
 $editor.Dispose()
 $failedSource=[Text.Encoding]::UTF8.GetBytes("return {startup=function() assert(TrackerAPI.setOption('Display pedometer',true)) assert(TrackerAPI.setOption('Info shortcut','A','CONTROLS')) assert(TrackerAPI.setTheme(TrackerAPI.getTheme('Leaf Green'),'rollback',true)) error('rollback') end}")
 $failed=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('failed.lua',$failedSource))
 try{
  if($t.GetField('padBindings',$f).GetValue($optPanel)[8] -ne 1){throw 'Control rollback'}
  if($t.GetMethod('ThemeCode',$f).Invoke($optPanel,@()) -ne $fire -or $t.GetField('savedThemes',$f).GetValue($optPanel).ContainsKey('rollback')){throw 'Failed theme rollback'}
  if($extType.GetField('error',$ef).GetValue($failed) -notmatch 'rollback' -or $t.GetField('pedometer',$f).GetValue($optPanel)){throw 'Failed callback changed panel'}
 }finally{$failed.Dispose()}
 $secondSource=[Text.Encoding]::UTF8.GetBytes(@"
return {startup=function()
 local api=TrackerAPI
 assert(api.getTheme('Sample')==api.getTheme('Fire Red'))
 assert(api.setTheme(api.getTheme('GameCube'),'Sample',true))
 assert(api.setTheme(nil,'Sample'))
 assert(api.getTheme()==api.getTheme('GameCube'))
end}
"@)
 $second=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('second.lua',$secondSource))
 try{
  $themes=$t.GetField('savedThemes',$f).GetValue($optPanel)
  $cube=(Get-Content assets/ironmon/themes.txt | Where-Object { $_.StartsWith('GameCube|') }).Split('|')[1]
  if($themes.Count -ne 1 -or $themes['Sample'] -ne $cube -or $t.GetMethod('ThemeCode',$f).Invoke($optPanel,@()) -ne $cube){throw 'Cross-extension theme update'}
 }finally{$second.Dispose()}
 $optPanel.UpdateTeam([string[]]@('10 0 0 0 0 0 0 0','','1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10','-','-','-','-','-','-','-1 0'),$null)
 $null=$optPanel.Handle
 $navSource=[Text.Encoding]::UTF8.GetBytes(@"
local n=0
local views={NavigationMenu,TypeDefensesScreen,CoverageCalcScreen,TeamViewArea,MoveHistoryScreen,BattleDetailsScreen,HealsInBagScreen,TrackerScreen,InfoScreen,StatsScreen,Theme}
return {configureOptions=function()
 n=n+1
 assert(not TrackerAPI.changeScreen({}))
 assert(TrackerAPI.changeScreen(views[n]))
end}
"@)
 $nav=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('nav.lua',$navSource))
 try{
  foreach($dest in 'Menu','Defense','Coverage','Party','History','Battle','Bag','Home','dexPanel','counterPanel','optionsPanel'){
   $extType.GetMethod('Configure',$ef).Invoke($nav,@())
   [Windows.Forms.Application]::DoEvents()
   if($dest.EndsWith('Panel')){
    $overlay=$t.GetField($dest,$f).GetValue($optPanel)
    if(!$overlay){throw "Missing extension screen $dest"}
    $overlay.Dispose()
   }else{
    $current=$t.GetField('page',$f).GetValue($optPanel).ToString()
    if($t.GetField('bagOpen',$f).GetValue($optPanel)){$current='Bag'}
    if($current -ne $dest){throw "Expected $dest got $current $($extType.GetField('error',$ef).GetValue($nav))"}
   }
  }
 }finally{$nav.Dispose()}
 $sceneSource=[Text.Encoding]::UTF8.GetBytes(@"
local n=0
return {configureOptions=function()
 n=n+1
 local s=InfoScreen.Screens
 assert(not InfoScreen.changeScreenView(s.POKEMON_INFO,256))
 assert(not InfoScreen.changeScreenView(s.ROUTE_INFO,{mapId=395,encounterArea='INVALID'}))
 if n==1 or n==6 then assert(Input.infoShortcutPressed())
 elseif n==2 then assert(InfoScreen.changeScreenView(s.POKEMON_INFO,277))
 elseif n==3 then
  assert(InfoScreen.changeScreenView(s.MOVE_INFO,33))
  assert(InfoScreen.prevScreen==s.POKEMON_INFO and InfoScreen.prevScreenInfo==277)
 elseif n==4 then assert(InfoScreen.changeScreenView(s.ABILITY_INFO,1))
 else assert(InfoScreen.changeScreenView(s.ROUTE_INFO,{mapId=395,encounterArea=RouteData.EncounterArea.LAND})) end
end}
"@)
 $sceneExt=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('scene.lua',$sceneSource))
 try{
  foreach($step in 1..6){
   $extType.GetMethod('Configure',$ef).Invoke($sceneExt,@())
   [Windows.Forms.Application]::DoEvents()
   $overlay=$t.GetField('dexPanel',$f).GetValue($optPanel)
   if(!$overlay){throw "Missing scene $step $($extType.GetField('error',$ef).GetValue($sceneExt))"}
   if($step -eq 5 -and $overlay.Controls.Find('RouteMethod',$true)[0].SelectedIndex -lt 1){throw 'Missing encounter area'}
   $overlay.Dispose()
  }
 }finally{$sceneExt.Dispose()}
 $moveSource=[Text.Encoding]::UTF8.GetBytes(@"
local e={}
function e.onButtonClicked(b)
 assert(not Input.checkAnyMovesClicked(246,95))
 assert(Input.checkAnyMovesClicked(b.mouseX,b.mouseY))
 e.status=tostring(InfoScreen.infoLookup)
end
function e.configureOptions()
 assert(not Input.checkAnyMovesClicked(247,94))
 assert(not Input.checkAnyMovesClicked(323,125))
 assert(Input.checkAnyMovesClicked(247,126))
 e.status=tostring(InfoScreen.infoLookup)
end
return e
"@)
 $moveExt=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('moves.lua',$moveSource))
 $moveActive=$t.GetField('running',$f).GetValue($optPanel)
 $moveActive.Add($moveExt)
 try{
  foreach($idx in 0..4){
   if($idx -lt 4){$t.GetMethod('ExtensionInput',$f).Invoke($optPanel,@((10+$idx),55,(155+16*$idx)))}
   else{$extType.GetMethod('Configure',$ef).Invoke($moveExt,@())}
   [Windows.Forms.Application]::DoEvents()
   $moveDex=$t.GetField('dexPanel',$f).GetValue($optPanel)
   if(!$moveDex -or $extType.GetField('status',$ef).GetValue($moveExt) -ne @(1,45,52,242,242)[$idx]){throw "Move slot $idx $($extType.GetField('error',$ef).GetValue($moveExt))"}
   $moveDex.Dispose()
  }
  $membersNow=$t.GetField('slots',$f).GetValue($optPanel)
  $selectedNow=$t.GetField('pick',$f)
  $oldSecond=$membersNow[1]
  try{
   $membersNow[1]=$membersNow[0].Clone()
   $membersNow[1][1]=456
   $membersNow[1][12]=33
   $selectedNow.SetValue($optPanel,1)
   $t.GetMethod('ExtensionInput',$f).Invoke($optPanel,@(10,55,155))
   [Windows.Forms.Application]::DoEvents()
   $moveDex=$t.GetField('dexPanel',$f).GetValue($optPanel)
   if(!$moveDex -or $extType.GetField('status',$ef).GetValue($moveExt) -ne '33'){throw 'Stale selected move'}
   $moveDex.Dispose()
  }finally{$membersNow[1]=$oldSecond;$selectedNow.SetValue($optPanel,0)}
 }finally{[void]$moveActive.Remove($moveExt);$moveExt.Dispose()}
 $brokenNav=[Text.Encoding]::UTF8.GetBytes("return {startup=function() assert(TrackerAPI.changeScreen(StatsScreen)) error('cancel navigation') end}")
 $nav=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('broken-nav.lua',$brokenNav))
 try{
  [Windows.Forms.Application]::DoEvents()
  if($extType.GetField('error',$ef).GetValue($nav) -notmatch 'cancel navigation' -or $t.GetField('counterPanel',$f).GetValue($optPanel)){throw 'Failed callback navigated'}
 }finally{$nav.Dispose()}
 $repeat=[Text.Encoding]::UTF8.GetBytes("return {configureOptions=function() TrackerAPI.changeScreen(CoverageCalcScreen) end}")
 $nav=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('repeat.lua',$repeat))
 try{
  $extType.GetMethod('Configure',$ef).Invoke($nav,@())
  [Windows.Forms.Application]::DoEvents()
  $t.GetField('expandedRows',$f).SetValue($optPanel,$true)
  $extType.GetMethod('Configure',$ef).Invoke($nav,@())
  [Windows.Forms.Application]::DoEvents()
  if($t.GetField('page',$f).GetValue($optPanel).ToString() -ne 'Coverage' -or !$t.GetField('expandedRows',$f).GetValue($optPanel)){throw 'Duplicate navigation reset coverage'}
 }finally{$nav.Dispose()}
 $screenSource=[Text.Encoding]::UTF8.GetBytes(@"
assert(Drawing.getImagePath("AnimatedPokemon","sample")=="pokemonAnimated/sample.gif")
assert(not Drawing.getImagePath("AnimatedPokemon","../bad"))
local page={Buttons={},Pager={position=0}}
function page.Pager:nextPage() self.position=self.position+1 end
function page.Pager:prevPage() self.position=self.position-1 end
function page.checkInput(x,y)
 if x==300 and y==40 then page.Pager.position=page.Pager.position+10 return end
 Input.checkButtonsClicked(x,y,page.Buttons)
end
function page:refreshButtons()
 page.Pager.position=0
 page.checkWheelInput=nil
 self.Buttons.Test={box={290,35,20,15},text="test",onClick=function() error("duplicate dispatch") end}
 self.Buttons.Back={box={248,10,40,20},text="Back",onClick=function() Program.changeScreenView(TrackerScreen) end}
end
function page.drawScreen()
 assert(Program.currentScreen==page)
 gui.drawRectangle(240,0,150,160,0,0xff224488)
 Drawing.drawButton(page.Buttons.Back)
 Drawing.drawButton(page.Buttons.Test)
 gui.drawPixel(255,80,0xff000000+page.Pager.position)
 if page.Pager.position==10 then
  page.checkWheelInput=function(delta) page.Pager.position=page.Pager.position+delta end
 end
end
function page.drawAnimations() gui.drawPixel(250,42,0xffabcdef) end
return {configureOptions=function() assert(TrackerAPI.changeScreen(page)) end}
"@)
 $custom=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('custom.lua',$screenSource))
 $runtime=$t.GetField('running',$f).GetValue($optPanel)
 $runtime.Add($custom)
 $screenBitmap=New-Object Drawing.Bitmap 328,234
 try{
  $optPanel.Size=$screenBitmap.Size
  $enablePad=$t.GetField('gbaPad',$f)
  $priorPad=$enablePad.GetValue($optPanel)
  $enablePad.SetValue($optPanel,$true)
  $onPad=$t.GetMethod('HandlePad',$f)
  $padNext=$t.GetMethod('PadMask',$f).Invoke($optPanel,@(7))
  $padPrev=$t.GetMethod('PadMask',$f).Invoke($optPanel,@(6))
  foreach($exit in 'button','back','escape','chord'){
   $extType.GetMethod('Configure',$ef).Invoke($custom,@())
   [Windows.Forms.Application]::DoEvents()
   $optPanel.DrawToBitmap($screenBitmap,$optPanel.ClientRectangle)
   if($screenBitmap.GetPixel(10,42).ToArgb() -ne 0xffabcdef -or $screenBitmap.GetPixel(10,43).ToArgb() -ne 0xff224488){throw "Custom draw $($extType.GetField('error',$ef).GetValue($custom))"}
   foreach($keyProbe in @(@(0,0),@($padNext,1),@($padNext,1),@(0,1),@($padPrev,0),@(0,0))){
    $onPad.Invoke($optPanel,@($keyProbe[0]))
    $optPanel.DrawToBitmap($screenBitmap,$optPanel.ClientRectangle)
    if($screenBitmap.GetPixel(15,80).B -ne $keyProbe[1]){throw "Custom joypad $exit $keyProbe"}
   }
   foreach($wheelCase in @(@(-120,1),@(100,1),@(120,0),@(0,10),@(120,130))){
    $wheelEvent=New-Object Windows.Forms.MouseEventArgs ([Windows.Forms.MouseButtons]::None),0,60,40,$wheelCase[0]
    if($wheelCase[0] -eq 0){
     $wheelEvent=New-Object Windows.Forms.MouseEventArgs ([Windows.Forms.MouseButtons]::Left),1,60,40,0
     $t.GetMethod('OnMouseDown',$f).Invoke($optPanel,@($wheelEvent.PSObject.BaseObject))
     $t.GetMethod('OnMouseUp',$f).Invoke($optPanel,@($wheelEvent.PSObject.BaseObject))
    }else{$t.GetMethod('OnMouseWheel',$f).Invoke($optPanel,@($wheelEvent.PSObject.BaseObject))}
    $optPanel.DrawToBitmap($screenBitmap,$optPanel.ClientRectangle)
    if($screenBitmap.GetPixel(15,80).B -ne $wheelCase[1]){throw "Custom pager $exit $wheelCase $($screenBitmap.GetPixel(15,80)) $($extType.GetField('error',$ef).GetValue($custom))"}
   }
   if($exit -eq 'chord'){
    $onPad.Invoke($optPanel,@(($padNext -bor $padPrev)))
   }elseif($exit -eq 'escape'){
    $t.GetMethod('ProcessCmdKey',$f).Invoke($optPanel,@((New-Object Windows.Forms.Message).PSObject.BaseObject,[Windows.Forms.Keys]::Escape))|Out-Null
   }else{
    $mouseButton=if($exit -eq 'button'){'Left'}else{'Right'}
    $ev=New-Object Windows.Forms.MouseEventArgs ([Windows.Forms.MouseButtons]$mouseButton),1,12,16,0
    $t.GetMethod('OnMouseDown',$f).Invoke($optPanel,@($ev.PSObject.BaseObject))
    $t.GetMethod('OnMouseUp',$f).Invoke($optPanel,@($ev.PSObject.BaseObject))
   }
   [Windows.Forms.Application]::DoEvents()
   if($t.GetField('customScreen',$f).GetValue($optPanel) -or !$extType.GetProperty('live',$ef).GetValue($custom)){throw "Custom screen exit $exit"}
  }
  $extType.GetMethod('Configure',$ef).Invoke($custom,@())
  [Windows.Forms.Application]::DoEvents()
 }finally{$enablePad.SetValue($optPanel,$priorPad);$screenBitmap.Dispose();$null=$runtime.Remove($custom);$custom.Dispose()}
 if($t.GetField('customScreen',$f).GetValue($optPanel)){throw 'Unloaded screen still active'}
 $faultSource=[Text.Encoding]::UTF8.GetBytes("return {startup=function() TrackerAPI.changeScreen({drawScreen=function() error('page failed') end}) end}")
 $fault=$t.GetMethod('LoadExtension',$f).Invoke($optPanel,@('fault.lua',$faultSource))
 $runtime.Add($fault)
 $faultBitmap=New-Object Drawing.Bitmap 328,234
 try{
  [Windows.Forms.Application]::DoEvents()
  $optPanel.DrawToBitmap($faultBitmap,$optPanel.ClientRectangle)
  if($t.GetField('customScreen',$f).GetValue($optPanel) -or $extType.GetField('error',$ef).GetValue($fault) -notmatch 'page failed'){throw 'Broken view not released'}
  $optPanel.DrawToBitmap($faultBitmap,$optPanel.ClientRectangle)
 }finally{$faultBitmap.Dispose();$null=$runtime.Remove($fault);$fault.Dispose()}
}finally{
 $probe.Dispose()
 $optPanel.Dispose()
 Remove-Item -LiteralPath (Join-Path $tmp 'tracker/BPE.ini') -ErrorAction SilentlyContinue
}
foreach($code in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ','GC6J','GXXJ','ADAJ','APAJ','CPUJ','IPKJ','IPGJ','IRBJ','IRAJ','IREJ','IRDJ','EKJJ','EK2J','ECRJ','ECLJ','BNDJ','BNEJ','A2AJ','A2BJ'){
 $p=[Activator]::CreateInstance($t,@($code))
 try{
  $t.GetField('recordRoot',$f).SetValue($p,"$tmp/$code")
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
  if($code -in 'CPUJ','IREJ'){
   $ndsClock=[Text.Encoding]::UTF8.GetBytes(@"
local ext={status=''}
function ext.startup()
 Program.addFrameCounter('nds',3,function()
  local keys=joypad.get()
  assert(keys.X and not keys.Y and keys.Touch and keys.Start)
  ext.status=ext.status..'tick'
 end)
end
return ext
"@)
   $probe=[Activator]::CreateInstance($extType,$ef,$null,@(,$ndsClock),$null)
   $running=$t.GetField('running',$f).GetValue($p)
   $running.Add($probe)
   $session=[Diagnostics.Process]::GetCurrentProcess()
   $map=[IO.MemoryMappedFiles.MemoryMappedFile]::CreateNew("PokeRNGPilot.NDS.$PID",8)
   $writer=$map.CreateViewAccessor()
   try{
    $rows=[string[]]@('DEADBEEF','','-','-','-','-','-','-','-','-1 -1')
    $updateDs=$t.GetMethod('UpdateNdsTeam',$f)
    foreach($n in 90,90,91,92,93,93,70,72){
     $writer.Write([long]0,([long]0x4453140800000000+$n))
     $updateDs.Invoke($p,@($rows.PSObject.BaseObject,$session))
    }
    if($extType.GetField('status',$ef).GetValue($probe) -ne 'tick'){throw "NDS frame and button sample $code"}
    $writer.Write([long]0,[long]0)
    $updateDs.Invoke($p,@($rows.PSObject.BaseObject,$session))
    if($t.GetField('extensionFrame',$f).GetValue($p) -ne $null -or $t.GetField('palKeys',$f).GetValue($p)){throw "Stale NDS sample $code"}
   }finally{$writer.Dispose();$map.Dispose();$session.Dispose();[void]$running.Remove($probe);$probe.Dispose()}
  }
  if($code -in 'BPEJ','BPRJ'){
   $tidProbe=if($code -eq 'BPEJ'){656}else{150}
   $mapProbe=if($code -eq 'BPEJ'){3}else{12}
   $winBytes=New-Object byte[] $(if($code -eq 'BPEJ'){108}else{96})
   $winBytes[$tidProbe -shr 3]=1 -shl ($tidProbe % 8)
   $flagProbe='trainers '+[BitConverter]::ToString($winBytes).Replace('-','')
   $lookupSource=[Text.Encoding]::UTF8.GetBytes(@"
local api=TrackerAPI
local ext={status=''}
local ends=0
function ext.afterBattleEnds()
 ends=ends+1
 assert(ends==1 and api.getBattleOutcome()==7 and not api.inActiveBattle())
 ext.status='caught'
end
function ext.afterProgramDataUpdate()
 if not api.inActiveBattle() then
  assert(not api.hasGameStarted())
  assert(next(api.getActiveBattlePokemon())==nil and not api.getEnemyPokemon())
  assert(api.getPlayerPokemon().pokemonID==1 and not api.getBadgeList()[2])
  assert(not api.hasDefeatedTrainer($tidProbe))
  assert(api.getMapId()==0 and not next(api.getBagItems().Other) and not next(api.getBagItems().PokeBalls))
  ext.status='field'..tostring(api.getBattleOutcome())
  return
 end
 assert(api.getBattleOutcome()==0 and api.hasGameStarted())
 local info=api.getPokemonInfo(1)
 assert(info.pokemonID==1 and info.bst==318 and info.abilities[1]==65 and info.types[2]=='poison')
 assert(info.friendshipBase==70 and info.catchRate==45 and info.expYield==64 and info.evolution=='16')
 info.movelvls[1][1]=999
 assert(api.getPokemonInfo(1).movelvls[1][1]==4 and api.getPokemonInfo(25).evolution.evoItemIds[1]==96)
 assert(api.getPokemonInfo(277).bst==310 and api.getPokemonInfo(277).types[2]=='')
 local move=api.getMoveInfo(1)
 assert(move.id=='1' and move.power=='40' and move.iscontact and move.category=='Physical' and #move.summary>0)
 local ability=api.getAbilityInfo(1)
 assert(ability.id==1 and #ability.description>0 and #ability.descriptionEmerald>0)
 assert(not api.getPokemonInfo(412) and not api.getMoveInfo(0) and not api.getAbilityInfo(78))
 local rewards=api.getGymTMs()
 assert(#rewards==8 and rewards[1]==39 and api.getGymTMs(2)==($tidProbe==656 and 8 or 3))
 rewards[1]=0
 assert(api.getGymTMs(1)==39 and not api.getGymTMs(9))
 assert(api.getItemName(13,true)=='Potion' and api.getItemName(13) and not api.getItemName(9999))
 local party=api.getActiveBattlePokemon()
 assert(party[1]==Party[2] and party[2]==Party[7] and party[3]==Party[1] and party[4]==Party[8])
 local savedDraw=Drawing.drawImageAsPixels
 local coords={}
 Drawing.drawImageAsPixels=function(image,x,y,palette)
  assert(image==Constants.PixelImages.POKEBALL_SMALL and y==5 and palette==TrackerScreen.PokeBalls.ColorList)
  coords[#coords+1]=x
 end
 Drawing.drawTrainerTeamPokeballs(244,5)
 Drawing.drawImageAsPixels=savedDraw
 assert(#coords==2 and coords[1]==244 and coords[2]==271)
 assert(api.getEnemyPokemon(3)==party[2] and api.getEnemyPokemon(6)==party[4] and not api.getEnemyPokemon(1))
 local p=api.getPlayerPokemon()
 assert(p.gender==254)
 assert(p==party[1] and p.pokemonID==4 and p.curHP==15 and p.stats.hp==20 and p.stats.spe==11)
 assert(p.moves[1].id==10 and p.moves[1].pp==35 and p.moves[4].pp==7)
 assert(p.ivs.atk==31 and p.evs.spe==13 and p.statStages.atk==8 and p.statStages.eva==4)
 assert(p.status==1 and p.sleep_turns==3 and api.hasPokerus() and api.isShiny())
 assert(api.getAbilityIdOfPokemon(p)==66 and api.getPokemonTypes()[1]=='fire')
 assert(api.getPokemonTypes(true,false)[1]=='grass' and api.getBadgeList()[2])
 assert(api.getMoveIdFromTMHMNumber(1)==264 and api.getMoveIdFromTMHMNumber(1,true)==15)
 local pos=Program.getPlayerMapTile()
 assert(pos.x==3 and pos.y==6 and Program.readFlashLevel()==8 and RouteData.canSeeDarkArea())
 if $mapProbe==12 then
  assert(not RouteData.canSeeDarkArea(154) and TrainerMapData.getTrainerIdFromMapTile(4,7)==150)
  assert(not Input.checkAnyTrainersClicked(128,88))
 else assert(not RouteData.canSeeDarkArea(133)) end
 local route=api.getRouteInfo($mapProbe)
 assert(route.icon:getIconPath()=="ironmon_tracker/images/maps/"..($tidProbe==656 and "city-map" or "gym-building")..".png")
 local meta=api.getTrainerInfo($tidProbe)
 assert(meta.routeId==$mapProbe and meta.class.filename==($tidProbe==656 and "wally" or "picnicker"))
 assert(not api.getRouteInfo(99999) and api.getTrainerInfo(99999).class.filename=="unknown")
 local trainer=api.getTrainerGameData($tidProbe)
 assert(trainer and trainer.defeated and trainer.partySize==1 and trainer.party[1].level==($tidProbe==656 and 16 or 19))
 assert(trainer.party[1].pokemonID==($tidProbe==656 and 392 or 118))
 assert(trainer.partyFlags==0 and #trainer.items==4 and trainer.trainerClass~="")
 if $tidProbe==656 then
  assert(trainer.trainerPic==70 and trainer.gender==0 and #trainer.trainerName==9)
 else
  assert(trainer.trainerPic==87 and trainer.gender==254 and api.getTrainerGameData(326).trainerName=="ABC")
 end
 trainer.party[1].level=99
 local found=false
 for _,t in ipairs(api.getTrainersOnRoute()) do if t.trainerId==$tidProbe and t.party[1].level~=99 then found=true end end
 assert(found and #api.getTrainersOnRoute(99999)==0)
 local bag=api.getBagItems()
 assert(api.getMapId()==$mapProbe and bag.PokeBalls[4]==7 and bag.HPHeals[19]==2 and bag.StatusHeals[19]==2)
 assert(bag.PPHeals[138]==1 and bag.EvoStones[93]==3 and bag.Other[79]==5)
 assert(bag.healingTotal==6 and bag.healingPercentage==250 and bag.healingValue==50)
 ext.status='double'
end
return ext
"@)
   $probe=[Activator]::CreateInstance($extType,$ef,$null,@(,$lookupSource),$null)
   $running=$t.GetField('running',$f).GetValue($p)
   $registry=$t.GetField('extensions',$f).GetValue($p)
   $registry.Add('probe',$probe)
   $running.Add($probe)
   try{
    $ally='1 3 5 0 20 12 13 14 10 11 15 0 10 35 0 0 0 0 0 0'
    $activeMon='4 2 5 992 20 12 13 14 10 11 15 0 10 35 45 30 0 0 9 7 0 17 2 0 0 0 0 0 13 2 70 135 8 6 6 6 6 6 4 3'
    $p.UpdateTeam([string[]]@('10 0 0 0 0 0 0 0','',$ally,$activeMon,'-','-','-','-',$ally,'1 2',"double 0 $activeMon",'battle-result 0','foe-slots 2 5','rival-name L00BB00BC00BD',"layout $mapProbe","player-tile 3 6 8",$flagProbe,'balls 0 0 0 7 0 0 0 0 0 0 0 0','bag 19 2 138 1 93 3 143 4 79 5'),$null)
    if($extType.GetField('status',$ef).GetValue($probe) -ne 'double'){throw "Double API $code $($extType.GetField('error',$ef).GetValue($probe))"}
    $mapIcon=$extType.GetMethod('ImageFor',$ef).Invoke($probe,@('ironmon_tracker/images/maps/gym-building.png'))
    if(!$mapIcon -or $mapIcon.Width -le 0){throw "Map icon $code"}
    $fieldReport=[string[]]@('11 0 0 0 0 0 0 0','',$ally,'-','-','-','-','-','-','-1 -1','battle-result 7')
    $p.UpdateTeam($fieldReport,$null)
    if($extType.GetField('status',$ef).GetValue($probe) -ne 'caught'){throw "Battle end $code $($extType.GetField('error',$ef).GetValue($probe))"}
    foreach($result in 1,2,4,7,0,7){
     $fieldReport[10]="battle-result $result"
     $p.UpdateTeam($fieldReport,$null)
     if($extType.GetField('status',$ef).GetValue($probe) -ne "field$result"){throw "Stale outcome $code $result"}
    }
    $p.UpdateTeam([string[]]$fieldReport[0..9],$null)
    if($extType.GetField('status',$ef).GetValue($probe) -ne 'fieldnil'){throw "Missing battle result $code"}
   }finally{[void]$running.Remove($probe);[void]$registry.Remove('probe');$probe.Dispose();$t.GetField('extensionFrame',$f).SetValue($p,$null)}
  }
  if($code -in 'AXVJ','BPEJ','BPGJ'){
   $gbaSource=[Text.Encoding]::UTF8.GetBytes(@"
local ext={status=''}
function ext.startup()
 Program.addFrameCounter('keys',1,function()
  local k=joypad.get()
  ext.status=ext.status..(k.A and 'A' or k.Start and 'S' or k.L and 'L' or '-')
 end)
end
return ext
"@)
   $probe=[Activator]::CreateInstance($extType,$ef,$null,@(,$gbaSource),$null)
   $running=$t.GetField('running',$f).GetValue($p)
   $running.Add($probe)
   try{
    foreach($sample in @('10 10 0','15 10 0 12 1 13 0 14 8 15 0','15 10 0 12 1 13 0 14 8 15 0','17 10 0 12 1 13 0 14 8 15 0 16 512 17 0','60 59 1 60 0','61 59 1 60 0','62 60 1024','5 5 0','6 5 0 6 1')){
     $frame=$sample.Split(' ')[0]
     $rows=[string[]]@("$frame 0 0 0 0 0 0 0",'','-','-','-','-','-','-','-','-1 -1','pal-keys 0',"pal-history $sample")
     $p.UpdateTeam($rows,$null)
    }
    $actual=$extType.GetField('status',$ef).GetValue($probe)
    if($actual -ne '-A-S-L--A'){throw "GBA input order $code $actual"}
   }finally{[void]$running.Remove($probe);$probe.Dispose();$t.GetField('extensionFrame',$f).SetValue($p,$null)}
  }
  if($code -in 'IRBJ','IPKJ'){
   $historySource=[Text.Encoding]::UTF8.GetBytes(@"
local ext={status=''}
function ext.startup()
 Program.addFrameCounter('tap',1,function()
  local prev,now=Input.getPreviousJoypad(),Input.getJoypad()
  assert(now and (prev==Input.prevJoypadInput or (not prev and not next(Input.prevJoypadInput))))
  Input.updateJoypad()
  Input.updateJoypad()
  assert(prev==Input.getPreviousJoypad() and now==Input.getJoypad())
  assert(Input.getJoypadInputFormatted().X==now.X)
  ext.status=ext.status..(now.X and 'X' or now.Touch and 'T' or prev and prev.X and 'R' or '-')
 end)
end
return ext
"@)
   $probe=[Activator]::CreateInstance($extType,$ef,$null,@(,$historySource),$null)
   $running=$t.GetField('running',$f).GetValue($p)
   $running.Add($probe)
   $session=[Diagnostics.Process]::GetCurrentProcess()
   $map=[IO.MemoryMappedFiles.MemoryMappedFile]::CreateNew("PokeRNGPilot.NDS.$PID",4098*8)
   $writer=$map.CreateViewAccessor()
   try{
    $rows=[string[]]@('DEADBEEF','','-','-','-','-','-','-','-','-1 -1')
    $updateDs=$t.GetMethod('UpdateNdsTeam',$f)
    foreach($sample in @(@(4094,90,0,1),@(4095,91,0,0),@(4096,92,1024,0),@(4097,93,0,0),@(4098,94,4096,0),@(4099,95,1024,1),@(4100,200,0,2),@(4101,201,0,2))){
     $seq=[long]$sample[0]
     $writer.Write([long](16+8*($seq%4096)),(($seq -shl 48) -bor ([long]$sample[2] -shl 32) -bor $sample[1]))
     if(!$sample[3]){continue}
     $writer.Write([long]8,([long]0x4454000000000000 -bor ([long]$sample[3] -shl 32) -bor $seq))
     $updateDs.Invoke($p,@($rows.PSObject.BaseObject,$session))
     $updateDs.Invoke($p,@($rows.PSObject.BaseObject,$session))
    }
    $actual=$extType.GetField('status',$ef).GetValue($probe)
    if($actual -ne '-XRTX-'){throw "NDS one-frame presses $code $actual"}
    [void]$running.Remove($probe)
    $padPanel=[Activator]::CreateInstance($t,@($code))
    try{
     foreach($flag in 'ndsPad','allowPin'){$t.GetField($flag,$f).SetValue($padPanel,$true)}
     $padPick=$t.GetField('pick',$f)
     $padPin=$t.GetField('pinnedFoe',$f)
     $rows[2]='1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10'
     $rows[8]=$rows[2].Replace('1 123 ','4 222 ')
     $rows[9]='0 0'
     foreach($step in @(@(1,0,0,0),@(2,8,-1,0),@(3,0,6,0),@(4,4,6,1),@(5,4,6,1),@(6,0,6,1),@(7,780,6,1),@(8,0,6,1),@(9,4,6,0),@(10,8,0,0),@(11,8,0,0))){
      $seq=[long]$step[0]
      $writer.Write([long](16+8*$seq),(($seq -shl 48) -bor ([long]$step[1] -shl 32) -bor $seq))
      if($step[2] -lt 0){continue}
      $writer.Write([long]8,([long]0x4454000300000000 -bor $seq))
      $updateDs.Invoke($padPanel,@($rows.PSObject.BaseObject,$session))
      if($padPick.GetValue($padPanel) -ne $step[2] -or [int]($null -ne $padPin.GetValue($padPanel)) -ne $step[3]){throw "NDS pad $code $step"}
     }
    }finally{$padPanel.Dispose()}
   }finally{$writer.Dispose();$map.Dispose();$session.Dispose();[void]$running.Remove($probe);$probe.Dispose()}
  }
  if($code -in 'BPEJ','CPUJ'){
   if($code -eq 'BPEJ'){
    $timerSource=[Text.Encoding]::UTF8.GetBytes(@"
local ext={status=''}
local function append(k) ext.status=ext.status..k end
function ext.startup()
 local n=0
 local ds=FrameCounter(2,function(value) n=n+value end,5)
 ds.pause() ds.decrement() ds.decrement() assert(n==0)
 ds.resume() ds.decrement() ds.reset() ds.decrement() assert(n==0)
 ds.decrement() ds.setFrames(1) ds.decrement() assert(n==10)
 local t=Program.addFrameCounter('held',2,function() append('H') end,2)
 t:pause()
 Program.addFrameCounter('once',3,function()
  assert(joypad.get().A and joypad.getimmediate().L and not joypad.get().B)
  append('A') t:unpause()
  Program.addFrameCounter('once',1,function() append('B') end,1)
 end,1)
 Program.addFrameCounter('scaled',3,function() append('S') end,1,true)
 Program.addFrameCounter('cancel',1,function() append('X') end)
 Program.removeFrameCounter('cancel')
end
return ext
"@)
    $timerPlugin=[Activator]::CreateInstance($extType,$ef,$null,@(,$timerSource),$null)
    $running=$t.GetField('running',$f).GetValue($p)
    $running.Add($timerPlugin)
    try{
     $t.GetField('palKeys',$f).SetValue($p,513)
     $advance=$t.GetMethod('AdvanceExtensions',$f)
     foreach($pair in @(@(100,1000),@(100,1200),@(103,1225),@(95,1240),@(95,1300))){
      $advance.Invoke($p,@("$($pair[0]) 0 0 0 0 0 0 0",$pair[1]))
     }
     $statusField=$extType.GetField('status',$ef)
     if($statusField.GetValue($timerPlugin) -ne 'A'){throw "Frame counter pause or rewind $($timerPlugin.error)"}
     $advance.Invoke($p,@('101 0 0 0 0 0 0 0',1350))
     if($statusField.GetValue($timerPlugin) -notmatch '^AB(HS|SH)H$'){throw "Frame counter scaling $($statusField.GetValue($timerPlugin))"}
    }finally{[void]$running.Remove($timerPlugin);$timerPlugin.Dispose();$t.GetField('palKeys',$f).SetValue($p,0)}
   }
   $mouseSource=[Text.Encoding]::UTF8.GetBytes(@"
local ext={status=''}
function ext.onButtonClicked(b) if b.test then ext.events=ext.events..'C' end end
function ext.inputCheckMGBA() ext.status=ext.status..'G' end
function ext.inputCheckBizhawk() ext.status=ext.status..'D' end
function ext.afterEachFrame()
 ext.status=ext.status..(Input.getScrollWheelChange()==120 and '+' or '.')
end
function ext.afterRedraw()
 Drawing.drawButton{box={250,10,20,20},text='Tap',onClick=function()
  local original,lead=Input.getJoypadInputFormatted,Party[1]
  Party[1]={}
  for i,pad in ipairs{{Down=true},{Right=true,Down=true},{Right=true},{Right=true,Up=true},{Up=true},{Left=true,Up=true},{Left=true},{Left=true,Down=true}} do
   Input.getJoypadInputFormatted=function() return pad end
   assert(Input.getSpriteFacingDirection('walk')==i)
   assert(Input.getSpriteFacingDirection('idle')==1)
  end
  Party[1]=nil
  assert(Input.getSpriteFacingDirection('walk')==1)
  Input.getJoypadInputFormatted,Party[1]=original,lead
  local tile=Input.getClickedScreenTile(31,24)
  assert(tile.x==1 and tile.y==2 and not Input.getClickedScreenTile(241,0))
  local active=true
  ext.events=''
  local function hit() active=false ext.events=ext.events..'H' end
  Input.checkButtonsClicked(4,6,{
   first={test=true,box={4,6,2,2},onClick=hit,isVisible=function() return active end},
   second={test=true,clickableArea={0,0,4,6},onClick=hit,isVisible=function() return active end},
   hidden={box={4,6,2,2},isVisible=function() return false end,onClick=hit},
   ignored={box={4,6,2,2},clickableArea={9,9,1,1},onClick=hit}})
  assert(ext.events=='CHCH')
  local p=Input.getMousePosition()
  local raw=input.getmouse()
  assert(p.x==254 and p.y==16 and raw.Left and not raw.Right)
  ext.status=tostring(raw.Y)
 end}
end
return ext
"@)
   $mouseExt=[Activator]::CreateInstance($extType,$ef,$null,@(,$mouseSource),$null)
   $running=$t.GetField('running',$f).GetValue($p)
   $running.Add($mouseExt)
   try{
    $dispatch.Invoke($mouseExt,@('afterRedraw'))
    $mouseEvent={param($eventName,$btn,$delta)
     $t.GetMethod($eventName,$f).Invoke($p,@([Windows.Forms.MouseEventArgs]::new($btn,1,14,16,$delta)))
    }
    & $mouseEvent 'OnMouseMove' ([Windows.Forms.MouseButtons]::None) 0
    if($p.Cursor -ne [Windows.Forms.Cursors]::Hand){throw "Custom hover $code"}
    & $mouseEvent 'OnMouseDown' ([Windows.Forms.MouseButtons]::Left) 0
    & $mouseEvent 'OnMouseUp' ([Windows.Forms.MouseButtons]::Left) 0
    & $mouseEvent 'OnMouseWheel' ([Windows.Forms.MouseButtons]::None) 120
    & $mouseEvent 'OnMouseMove' ([Windows.Forms.MouseButtons]::None) 0
    $platform=if($code -eq 'BPEJ'){1}else{0}
    $dispatch.Invoke($mouseExt,@("frames:2:33:0:$platform"))
    $wanted=if($platform){'16G+G.'}else{'-352D+D.'}
    $observed=$extType.GetField('status',$ef).GetValue($mouseExt)
    if($observed -ne $wanted){throw "Extension mouse $code $observed vs $wanted"}
    $t.GetMethod('OnMouseLeave',$f).Invoke($p,@([EventArgs]::Empty))
   }finally{[void]$running.Remove($mouseExt);$mouseExt.Dispose()}
   $animSource=[Text.Encoding]::UTF8.GetBytes(@"
return {afterRedraw=function()
 local t=SpriteData.Types
 assert(SpriteData.DefaultType==t.Idle)
 Drawing.drawSpriteIcon(240,0,1,t.Idle)
 Input.getSpriteFacingDirection=function(kind) assert(kind==t.Walk) return 8 end
 Drawing.drawPokemonIcon(1,272,0,32,32,t.Walk)
 Drawing.drawButton{type=Constants.ButtonTypes.POKEMON_ICON,box={304,0,32,32},getIconId=function() return 1,t.Sleep end}
 Drawing.drawSpriteIcon(336,0,1,t.Faint)
 Drawing.drawPokemonIcon(1,368,0,32,32,"None")
end}
"@)
   $animPlugin=[Activator]::CreateInstance($extType,$ef,$null,@(,$animSource),$null)
   $iconField=$t.GetField('iconSet',$f)
   $oldIcons=$iconField.GetValue($p)
   $sheet=New-Object Drawing.Bitmap 160,32
   $sheetGraphics=[Drawing.Graphics]::FromImage($sheet)
   try{
    $iconField.SetValue($p,7)
    $extType.GetMethod('Paint',$ef).Invoke($animPlugin,@($p,$sheetGraphics))
    foreach($mode in 0..4){
     $key=if($mode -eq 4){1}else{20001+1000*$mode}
     if(!$t.GetField('sprites',$f).GetValue($p).ContainsKey([int]$key)){throw "Missing extension animation $code $mode"}
     $foundPixel=$false
     foreach($x in 0..31){foreach($y in 0..31){if($sheet.GetPixel((32*$mode+$x),$y).A){$foundPixel=$true;break}};if($foundPixel){break}}
     if(!$foundPixel){throw "Empty extension sprite $code $mode"}
    }
    if($env:PRP_PREVIEW_DIR){$sheet.Save((Join-Path $env:PRP_PREVIEW_DIR "sprite-modes-$code.png"))}
   }finally{$iconField.SetValue($p,$oldIcons);$sheetGraphics.Dispose();$sheet.Dispose();$animPlugin.Dispose()}
   $previewSource=[Text.Encoding]::UTF8.GetBytes(@"
local ext={status=''}
function ext.afterRedraw()
 Drawing.drawTrackerThemePreview(244,4,{['Positive text']=0xff00ff00,['Negative text']=0xffff0000,['Intermediate text']=0xff0000ff},true)
 Drawing.drawTransparentTextbox(300,2,'test',0,0xffabcdef)
 Drawing.drawSpriteIcon(305,26,25)
 Drawing.drawButton(Drawing.createUIElementBackButton(function() ext.status='back' end,0xffff0000))
end
return ext
"@)
   $previewPlugin=[Activator]::CreateInstance($extType,$ef,$null,@(,$previewSource),$null)
   $surface=New-Object Drawing.Bitmap 150,160
   $context=[Drawing.Graphics]::FromImage($surface)
   try{
    $extType.GetMethod('Paint',$ef).Invoke($previewPlugin,@($p,$context))
    if($surface.GetPixel(42,9).G -ne 255 -or $surface.GetPixel(42,18).R -ne 255 -or $surface.GetPixel(6,34).B -ne 255){throw "Theme preview $code"}
    if($surface.GetPixel(61,3).A -ne 191 -or $surface.GetPixel(132,147).R -ne 255){throw "Overlay textbox or arrow $code"}
    if($pointer.Invoke($previewPlugin,@(366,143)) -or !$pointer.Invoke($previewPlugin,@(367,143))){throw "Back hit area $code"}
   }finally{$context.Dispose();$surface.Dispose();$previewPlugin.Dispose()}
   $tile=New-Object Drawing.Bitmap 2,1
   $tile.SetPixel(0,0,[Drawing.Color]::Blue);$tile.SetPixel(1,0,[Drawing.Color]::Lime)
   $tile.Save("$tmp/tile.png",[Drawing.Imaging.ImageFormat]::Png);$tile.Dispose()
   $themeCheck=@'
assert(#Constants.OrderedLists.PRELOADED_THEMES==14)
for _,name in ipairs(Constants.OrderedLists.PRELOADED_THEMES) do assert(#TrackerAPI.getTheme(name)==80) end
assert(TrackerAPI.getTheme('Fire Red'):sub(15,20)=='55CB6B')
assert(TrackerAPI.getTheme('Default Theme'):sub(15,20)=='00FF00')
assert(TrackerAPI.getTheme('missing')=='')
return {afterRedraw=function()
 local code=TrackerAPI.getTheme()
 assert(code==TrackerAPI.getTheme('Active Theme (Custom)'))
 assert(code:sub(15,20)==string.format('%06X',Theme.COLORS['Positive text']&0xffffff))
'@
   $draw=[Text.Encoding]::UTF8.GetBytes($themeCheck+" local x=Constants.SCREEN.WIDTH gui.drawRectangle(x,0,150,64,0,0xff111111) Drawing.drawPercentageBar(x+4,5,40,8,.25,{0xffff0000,0xff00ff00},true) Drawing.drawHeader(x+4,20,'HP',0xffffffff) Drawing.drawPokemonIcon(25,x+64,6,32,32) Drawing.clearImageCache() Drawing.drawImage('tile.png',x+100,2) Drawing.drawImageRegion('tile.png',1,0,1,1,x+105,2,8,8) Drawing.drawImage('missing.png',x+115,2) Drawing.drawImageAsPixels({{1,1,0,2}},x+5,50,{'Positive text','Negative text'}) Drawing.drawMoveEffectiveness(x+20,46,4) Drawing.drawMoveEffectiveness(x+30,46,.25) Drawing.drawSelectionIndicators(x+44,49,14,10,0xff00ffff,1,4,1) Drawing.drawUnderline({box={x+80,48,12,6}},0xffff0000) Drawing.drawRightJustifiedNumber(x+99,48,3,3) Drawing.drawTypeIcon(PokemonData.Types.PSYCHIC,x+100,12) Drawing.drawStatusIcon(MiscData.StatusCodeMap[MiscData.StatusType.Toxic],x+132,12) gui.drawImage('ironmon_tracker/images/types/FIRE_empty.png',x+100,27) Drawing.drawTypeIcon(PokemonData.Types.EMPTY,x+130,32) local t=Constants.ButtonTypes Drawing.drawButton{type=t.CIRCLE,box={x+4,71,14,14},boxColors={0xffffffff,0xffff0000}} Drawing.drawButton{type=t.PIXELIMAGE,box={x+22,71,2,1},image={{1,2}},iconColors={0xff0000ff,0xff00ff00}} Drawing.drawButton{type=t.IMAGE,image='tile.png',box={x+35,71,2,1}} Drawing.drawButton{type=t.ICON_BORDER,box={x+45,71,20,18},image={{1}},textColor=0xff00ffff,draw=function(self) gui.drawPixel(x+68,71,0xffff0000) end} Drawing.drawButton{type=t.COLORPICKER,themeColor='Positive text',box={x+76,71,12,12}} Drawing.drawButton{type=t.CHECKBOX,toggleState=true,toggleColor=0xffff0000,box={x+135,71,10,10}} assert(not Drawing.getImagePath('PokemonType','../bad')) end}")
   $plugin=[Activator]::CreateInstance($extType,$ef,$null,@(,$draw),$null)
   $extType.GetField('imageRoot',$ef).SetValue($plugin,[IO.Path]::GetFullPath($tmp))
   $canvas=New-Object Drawing.Bitmap 160,96
   $graphics=[Drawing.Graphics]::FromImage($canvas)
   try{
    $extType.GetMethod('Paint',$ef).Invoke($plugin,@($p,$graphics))
    if($canvas.GetPixel(11,78).R -ne 255 -or $canvas.GetPixel(4,71).A -ne 0 -or $canvas.GetPixel(22,71).B -ne 255 -or $canvas.GetPixel(23,71).G -ne 255 -or $canvas.GetPixel(35,71).B -ne 255 -or $canvas.GetPixel(53,79).G -ne 255 -or $canvas.GetPixel(68,71).R -ne 255 -or $canvas.GetPixel(81,77).A -ne 255 -or $canvas.GetPixel(140,76).R -ne 255){throw "$code extension button styles"}
    if($canvas.GetPixel(100,2).B -ne 255 -or $canvas.GetPixel(101,2).G -ne 255 -or $canvas.GetPixel(112,9).G -ne 255 -or $canvas.GetPixel(113,9).G -ne 17){throw "$code image crop"}
    foreach($sample in @(@("types/psychic",100,12),@("status/PSN",132,12),@("types/fire_empty",100,27))){
     $icon=New-Object Drawing.Bitmap "$PWD/assets/ironmon/$($sample[0]).png"
     try{
      $opaque=0
      for($iy=0;$iy -lt $icon.Height;$iy++){for($ix=0;$ix -lt $icon.Width;$ix++){
       $pixel=$icon.GetPixel($ix,$iy)
       if($pixel.A -ne 255){continue}
       $opaque++
       if($canvas.GetPixel(($sample[1]+$ix),($sample[2]+$iy)).ToArgb() -ne $pixel.ToArgb()){throw "$code icon $sample $ix $iy"}
      }}
      if(!$opaque){throw "Empty asset $sample"}
     }finally{$icon.Dispose()}
    }
    $colors=$t.GetField('palette',$f).GetValue($p)
    $green=$t.GetMethod('PanelColor',$f).Invoke($p,@('7CF65A'))
    $red=$t.GetMethod('PanelColor',$f).Invoke($p,@('FF6161'))
    foreach($xy in @(@(5,50),@(6,50),@(22,50),@(22,52))){
     if($canvas.GetPixel($xy[0],$xy[1]).ToArgb() -ne $green.ToArgb()){throw "$code positive indicator $xy"}
    }
    foreach($xy in @(@(8,50),@(32,51),@(32,53))){
     if($canvas.GetPixel($xy[0],$xy[1]).ToArgb() -ne $red.ToArgb()){throw "$code negative indicator $xy"}
    }
    if($canvas.GetPixel(7,50).R -ne 17 -or $canvas.GetPixel(82,53).R -ne 255){throw "$code matrix gap or underline"}
    foreach($x in 43,59){foreach($y in 48,60){
     if($canvas.GetPixel($x,$y).ToArgb() -ne [Drawing.Color]::Cyan.ToArgb()){throw "$code selection corners"}
    }}
    $colors['7CF65A']=[Drawing.Color]::Blue
    $lock=[IO.File]::Open("$tmp/tile.png",'Open','ReadWrite','None');$lock.Dispose()
    $replacement=New-Object Drawing.Bitmap 2,1
    $replacement.SetPixel(1,0,[Drawing.Color]::Red)
    $replacement.Save("$tmp/tile.png",[Drawing.Imaging.ImageFormat]::Png);$replacement.Dispose()
    $extType.GetMethod('Paint',$ef).Invoke($plugin,@($p,$graphics))
    if($canvas.GetPixel(22,50).ToArgb() -ne [Drawing.Color]::Blue.ToArgb()){throw "$code theme refresh"}
    $colors['7CF65A']=$green
    if($canvas.GetPixel(112,9).R -ne 255 -or $canvas.GetPixel(112,9).G -ne 0){throw "$code image cache refresh"}
    if($canvas.GetPixel(33,8).R -ne 17 -or $canvas.GetPixel(34,8).R -ne 255 -or $canvas.GetPixel(44,8).G -ne 255 -or $canvas.GetPixel(150,8).A -ne 0){throw "$code drawing geometry"}
    $glyphs=0;$pixels=0
    foreach($y in 0..42){foreach($x in 0..96){
     if($x -lt 42 -and $y -gt 18 -and $canvas.GetPixel($x,$y).R -gt 128){$glyphs++}
     if($x -ge 64 -and $canvas.GetPixel($x,$y).R -ne 17){$pixels++}
    }}
    if(!$glyphs -or !$pixels){throw "$code drawing missing text or icon"}
   }finally{$graphics.Dispose();$canvas.Dispose();$plugin.Dispose()}
  }
  if($code -match '^(EK|EC|BN|A2)'){
   $set=@('EK','EC','BN','A2').IndexOf($code.Substring(0,2))
   $addrList=@(0x8ce2814,0x8cfbd88,0x34197648,0x33f8127c)[$set],@(0x8c6a6ac,0x8c71dc0,0x330d8fc0,0x33015210)[$set],@(0x8c79c3c,0x8c81340,0x330d67d0,0x33012818)[$set],@(0x8c82ba0,0x8c8b36c,0x33124d58,0x33061168)[$set],@(0x8c67ecc,0x8c6f5e0,0x330d647c,0x330124a8)[$set]
   $readCtr=[Func[int,int,byte[]]]{
    param($address,$size)
    $block=New-Object byte[] ($size+16)
    if($set -lt 2 -and $address -eq @(0x8c6a6a0,0x8c6ddd4)[$set] -and $size -eq 2){
     $block[16]=133;$block[17]=240
     return ,$block
    }
    switch($addrList.IndexOf($address)){
     0 {$block[16]=1;$block[18]=5}
     1 {$block[16]=77;$block[$size+12]=14}
     2 {$block[16]=123}
     3 {$block[16]=44;if($size -eq 8){$block[20]=98}}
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
   $clockSource=[Text.Encoding]::UTF8.GetBytes("local x={status=''} function x.startup() Program.addFrameCounter('hid',1,function() local p=joypad.get() x.status=x.status..(p.A and p.Touch and 'T' or '-') end) end return x")
   $probe=[Activator]::CreateInstance($extType,$ef,$null,@(,$clockSource),$null)
   $running=$t.GetField('running',$f).GetValue($p)
   $running.Add($probe)
   try{
    $advance=$t.GetMethod('AdvanceExtensions',$f)
    $now=1000
    foreach($header in 'hid 60 0','hid 60 0','hid 63 4097','hid 40 0','hid 41 0','','hid 100 0','hid 100 0','hid 101 4097'){
     $advance.Invoke($p,@($header,$now))
     $now+=600
    }
    $seen=$extType.GetField('status',$ef).GetValue($probe)
    if($seen -ne '--T-T'){throw "CTR pause rewind disconnect $code $seen"}
   }finally{[void]$running.Remove($probe);$probe.Dispose();$t.GetField('extensionFrame',$f).SetValue($p,$null)}
   $ctrRows=$partyType.GetMethod('Empty',$flags).Invoke($null,@())
   $line=$partyType.GetMethod('CtrSummary',$flags).Invoke($null,@($code.Substring(0,3),$ctrRows.PSObject.BaseObject,$readCtr))
   $want=if($set -lt 2){'stats 3900 77 14 44'}else{'stats 3900 77 14 44 98'}
   $badgeMask=if($set -lt 2){133}else{-1}
   $amount=if($set -lt 2){200}else{120}
   if($line -ne $want -or $ctrRows[1] -ne '123' -or $ctrRows[9] -ne "-1 $badgeMask 1 25 2 $amount"){throw "CTR stats $code $line"}
   $ctrRows[2]='1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10'
   $p.UpdateTeam([string[]]($ctrRows+@($line)),$null)
   if($t.GetField("mask",$f).GetValue($p) -ne $badgeMask){throw "CTR badges $code"}
   if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne $want){throw "CTR stats view $code"}
   $profileLog=$t.GetField('recordFile',$f)
   $profileRecords=$t.GetField('records',$f).GetValue($p)
   $firstLog="$tmp/$code/0000007B.tsv"
   if(!(Test-Path -LiteralPath $firstLog)){throw "Missing trainer log $code"}
   $ctrRows[1]='4294967295'
   $ctrRows[2]=$ctrRows[2].Replace('1 123 ','4 456 ')
   $p.UpdateTeam($ctrRows,$null)
   if($profileRecords.ContainsKey('1-0000007B') -or !(Test-Path -LiteralPath "$tmp/$code/FFFFFFFF.tsv")){throw "Trainer separation $code"}
   $ctrRows[1]=''
   $ctrRows[2]=$ctrRows[2].Replace('4 456 ','7 789 ')
   $p.UpdateTeam($ctrRows,$null)
   if($profileLog.GetValue($p) -or (Test-Path -LiteralPath "$tmp/$code/console.tsv") -or @(Get-Content "$tmp/$code/FFFFFFFF.tsv").Count -ne 1){throw "Unknown trainer leaked $code"}
   $ctrRows[1]='123'
   $ctrRows[2]='-'
   $p.UpdateTeam($ctrRows,$null)
   if(!$profileRecords.ContainsKey('1-0000007B') -or $profileRecords.Count -ne 1){throw "Trainer reload $code"}
   $p.UpdateTeam([string[]]@('partial'),$null)
  }
  if($code -in 'GC6J','GXXJ'){
   $gcReport=if($code -eq 'GC6J'){'stats 321 99 500'}else{'stats 321 99'}
   $gcRows=[string[]]@('10 0 0 0 0 0 0 0','','1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10','-','-','-','-','-','-','-1 -1 2 13 4 20 139 11 10',$gcReport)
   $p.UpdateTeam($gcRows,$null)
   if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne $gcReport -or $t.GetField('bag',$f).GetValue($p)[2] -ne 2){throw "Cube stats and bag $code"}
   $gcRows[9]='-1 -1'
   $p.UpdateTeam([string[]]$gcRows[0..9],$null)
   if($t.GetField('gameCounters',$f).GetValue($p) -or $t.GetField('bag',$f).GetValue($p)){throw "Cube stale $code"}
  }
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
  $coverageSlots=$t.GetField('slots',$f).GetValue($p)
  $coverageSlots[0]=[long[]](1,1,5,0,20,10,10,10,10,10,20,0,85,10,0,0,0,0,0,0)
  $touch=$t.GetMethod('OnMouseDown',$f)
  $pressPanel={param($x,$y) $touch.Invoke($p,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$x,$y,0)))}
  & $pressPanel ($p.Width-40) 15
  $buttonEvent=$t.GetMethod('ExtensionButton',$f).Invoke($p,@(23,215,88))
  $pageLabel=$t.GetField('pages',$f).GetValue($p)[3]
  if(!$buttonEvent.EndsWith(":Menu:$pageLabel")){throw "Coverage button label $code"}
  & $pressPanel 215 88
  if($t.GetField('page',$f).GetValue($p).ToString() -ne 'Coverage'){throw "Coverage entry $code"}
  if(!$t.GetField('coverageList',$f).GetValue($p)){& $pressPanel 12 42}
  $checkEvent=$t.GetMethod('ExtensionButton',$f).Invoke($p,@(132,($p.Width-100),42)).Split(':')
  if($checkEvent[8] -ne '3' -or [int]$checkEvent[10] -ne [int]$t.GetField('finalOnly',$f).GetValue($p)){throw "Coverage checkbox $code"}
  $groups=$t.GetField('coverageGroups',$f).GetValue($p)
  if($code -match '^IR' -and !$groups[3].Contains((479*32+4))){throw "Fan Rotom coverage $code"}
  if(!$groups[0].Contains(292) -or !$groups[0].Contains(74) -or !$groups[5].Contains(130)){throw "Electric coverage $code"}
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
   $savedSlots.CopyTo($coverageSlots,0)
   $sel.SetValue($p,$savedPick)
   $mode.SetValue($p,$savedMode)
  }
  $sync=$t.GetMethod('SyncCoverage',$f)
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
  $hpSample=$sample.Clone()
  foreach($ppLeft in 0..8){
   $hpSample[13]=$ppLeft
   if($power.Invoke($p,@(376,$hpSample.PSObject.BaseObject,0,'0')) -ne @(0,200,80,60,50,40,40,40,40)[$ppLeft]){throw "Trump Card $code $ppLeft"}
  }
  foreach($edge in @(@(1,200),@(2,150),@(4,150),@(5,100),@(9,100),@(10,80),@(16,80),@(17,40),@(32,40),@(33,20),@(48,20))){
   $hpSample[10]=$edge[0]
   foreach($id in 175,179,284,323){
    $expected=if($id -lt 200){$edge[1]}else{[Math]::Floor(150*$edge[0]/48+0.5)}
    if($power.Invoke($p,@($id,$hpSample.PSObject.BaseObject,0,'0')) -ne "$expected"){throw "HP boundary $code $id $edge"}
   }
  }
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
  $togglePower=$t.GetField('variablePower',$f)
  $enemyPower=$t.GetField('enemyVitalsPower',$f)
  $powerPick=$t.GetField('pick',$f)
  $oldPick=$powerPick.GetValue($p)
  $powerPick.SetValue($p,6)
  $beforePower=$t.GetMethod('ExportOptions',$f).Invoke($p,@())
  $t.GetMethod('LoadOptions',$f).Invoke($p,(,[string[]]@()))
  if($enemyPower.GetValue($p) -ne ($code -match '^(GC|GX|EK|EC|BN|A2)')){throw "Default foe power $code"}
  $t.GetMethod('LoadOptions',$f).Invoke($p,(,$beforePower))
  $enemyPower.SetValue($p,$false)
  foreach($id in 175,179,284,323,216,218){
   if($power.Invoke($p,@($id,$sample.PSObject.BaseObject,0,'150')) -ne [string][char]0x2014){throw "Foe power $code $id"}
  }
  $enemyPower.SetValue($p,$true)
  if($power.Invoke($p,@(175,$sample.PSObject.BaseObject,0,'0')) -ne '200'){throw "Visible foe power $code"}
  $powerPick.SetValue($p,$oldPick)
  $togglePower.SetValue($p,$false)
  if($power.Invoke($p,@(175,$sample.PSObject.BaseObject,0,'0')) -ne '-' -or $power.Invoke($p,@(284,$sample.PSObject.BaseObject,0,'150')) -ne '150'){throw "Base power $code"}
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
  $hint=$t.GetMethod('DefenseHint',$f).Invoke($p,(,$hintMon.PSObject.BaseObject))
  if($hint -notmatch '2' -or $hint -notmatch '0[.,]25'){throw "Bulbasaur defense $code $hint"}
  foreach($kind in 'A','M'){
   $msg=$t.GetMethod('DexHint',$f).Invoke($p,@($kind,1,'fallback'))
   if($msg -eq 'fallback' -or !$msg.EndsWith('fallback')){throw "dex hover $kind $code"}
  }
  $weight=$t.GetMethod('WeightPower',$flags)
  foreach($case in @(@(67,0,99,'20'),@(447,0,100,'40'),@(447,0,2000,'120'),@(484,500,100,'120'),@(535,499,100,'100'))){
   if($weight.Invoke($null,@($case[0],$case[1],$case[2])) -ne $case[3]){throw "weight $case"}
  }
  $defense=$t.GetMethod('DefenseMultiplier',$f)
  if($defense.Invoke($p,@(4,26,2.0)) -ne 0 -or $defense.Invoke($p,@(14,47,2.0)) -ne 1){throw 'ability'}
  $matchup=$t.GetMethod('MoveMatchup',$f)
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
  if($evoText['E266'] -notmatch '0.4' -or $evoText['E268'] -notmatch '5.9' -or $evoText['E292'] -notmatch '20'){throw "Split evolution $code"}
  if($code -in 'BPRJ','BPGJ'){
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
    }
   }finally{[Array]::Copy($oldParty,$partyCheck,6)}
  }
  $friend=$t.GetMethod('FriendshipEvolution',$f)
  if($code -eq 'CPUJ' -and (!$friend.Invoke($p,@(433)) -or $friend.Invoke($p,@(541)))){throw 'Gen 4 friendship'}
  if($code -eq 'IRBJ' -and !$friend.Invoke($p,@(541))){throw 'Gen 5 friendship'}
  if(!$friend.Invoke($p,@(42)) -or $friend.Invoke($p,@(1)) -or $friend.Invoke($p,@(133)) -eq ($code -in 'BPRJ','BPGJ')){throw "Friendship evolution $code"}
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
    if(!@($vb.Controls['DexMatches'].Items | Where-Object {$_ -like "413 *$trash"}).Count){throw "Reverse form move $code"}
    $vh.Dispose()
    if($code -match '^IR'){
     $open.Invoke($p,@('A',142))
     $vh=$t.GetField('dexPanel',$f).GetValue($p)
     if(!@($vh.Controls.Find('DexMatches',$true)[0].Items | Where-Object {$_ -like "413 *$trash"}).Count){throw "Reverse hidden ability $code"}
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
   $routeNumber=0;$specialPreview=0
   foreach($route in $routes){
    $routeNumber++;$hasSwarm=$false
    $entries=$route.GetType().GetField('entries',$f).GetValue($route)
    if($entries.Count -and $entries[0][0] -eq 'D'){
     $open.Invoke($p,@('R',[int]$routeNumber))
     $cardHost=$t.GetField('dexPanel',$f).GetValue($p)
     $cardBody=$cardHost.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
     $portraits=@($cardBody.Controls | Where-Object {$_.Height -eq 81 -and $_.Tag})
     if($portraits.Count -ne @($entries | Where-Object {$_[3]}).Count){throw "Portrait count $code $routeNumber"}
     if($portraits.Count -ge 6 -and $portraits[5].Bottom -gt $cardBody.ClientSize.Height){throw "Trainer card clipping $code"}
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
         $activate.Invoke($bodyDex.Controls['NextTrainer'],@([EventArgs]::Empty))
         $activate.Invoke($bodyDex.Controls['PrevTrainer'],@([EventArgs]::Empty))
         if($bodyDex.Controls['TrainerName'].Text -notlike "*#$tid *"){throw "Trainer cycle $code"}
         $activate.Invoke($bodyDex.Controls['PrevMember'],@([EventArgs]::Empty))
         $picked=$bodyDex.Controls['TeamSpecies'].Text
         if(!$bodyDex.Controls['TrainerName'].Text.EndsWith(" "+$team[$team.Count-1][4])){throw "Member IV caption $code"}
         if(!$picked -or !$bodyDex.Controls['Estimate5']){throw "Team stats $code"}
        }else{
         if(@($bodyDex.Controls | Where-Object {$_.Text -like 'Lv.*'}).Count -ne $team.Count){throw "Roster view $code"}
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
        $moveLink=$bodyDex.Controls['TeamMove0']
        $pressDex.Invoke($moveLink,@([EventArgs]::Empty))
        $pressDex.Invoke($returnLink,@([EventArgs]::Empty))
        if($picked -ne $bodyDex.Controls['TeamSpecies'].Text){throw "Member lost $code"}
        $pressDex.Invoke($returnLink,@([EventArgs]::Empty))
        if($hostDex.IsDisposed -or $oldY -ne $bodyDex.AutoScrollPosition.Y){throw "Team return $code"}
       }
       $hostDex.Dispose()
      }
     }
     if($r[0] -eq 'D' -and (($r[3] -and !$r[9]) -or ($r[4] -and !$r[8]))){throw "Missing NDS translation $code $r"}
     if($r[0] -eq 'T' -and $r[3] -and !$r[6]){throw "Missing GBA translation $code $r"}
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
    foreach($sampleId in @($maxTeam,$(if($code -match '^BP[RG]'){414}else{265}))){
     $open.Invoke($p,@('T',[int]$sampleId))
     $sampleHost=$t.GetField('dexPanel',$f).GetValue($p)
     $sampleBody=$sampleHost.Controls | Where-Object {$_.AutoScroll} | Select-Object -First 1
     $samplePic=New-Object Drawing.Bitmap 328,234
     try{
      $p.DrawToBitmap($samplePic,$p.ClientRectangle)
      if($env:PRP_PREVIEW_DIR){$samplePic.Save((Join-Path $env:PRP_PREVIEW_DIR "gba-$code-$sampleId.png"))}
      if($sampleBody.VerticalScroll.Visible){throw "GBA team overflow $code $sampleId"}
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
   if($code -eq 'A2AJ' -and $t.GetMethod('DrawPortrait',$f).Invoke($p,@($graphics,807,0,0,40,$false))){throw 'unexpected portrait'}
  }finally{$graphics.Dispose();$image.Dispose()}
  if($code -match '^(AX|BP)'){
   $p.Width=328
   $left='1 123 5 0 20 10 10 10 10 10 20 0 1 10 0 0 0 0 0 0'
   $right=$left.Replace('123','456')
   $layout=if($code -match '^BP[RG]'){89}else{17}
   $battleRow=$left+' '+('0 '*12)+'6 6 6 6 6 6 6 0'
   $battleRows=[string[]]@('','42',$battleRow,'-','-','-','-','-',$battleRow.Replace('123','456'),'0 0','active3 0 123 9 10 0 26','active3 6 456 13 14 0')
   $meta3=$t.GetMethod('MemberData',$f)
   $mons3=$t.GetField('slots',$f).GetValue($p)
   $p.UpdateTeam($battleRows,$null)
   if($meta3.Invoke($p,(,$mons3[0]))[2] -ne 9 -or $meta3.Invoke($p,(,$mons3[6]))[3] -ne 14){throw "GBA battle types $code"}
   if($meta3.Invoke($p,(,$mons3[0]))[4] -ne 26 -or $mons3[0][11] -ne 0){throw "GBA temporary ability $code"}
   $battleRows[11]='active3 6 456 9 10 0 26 2 31 32 33 34 35 85 5 0 0 0 0 0 0'
   $p.UpdateTeam($battleRows,$null)
   $trans3=$meta3.Invoke($p,(,$mons3[6]))
   if($trans3[0] -ne 2 -or $trans3[4] -ne 26 -or $mons3[6][0] -ne 1 -or $mons3[6][5] -ne 31 -or $mons3[6][12] -ne 85){throw "GBA transform $code"}
   $record3=$t.GetField('records',$f).GetValue($p)['1-000001C8']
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
   & $pressPanel 15 119
   $openedTrainer=$t.GetField('dexPanel',$f).GetValue($p)
   if(!$openedTrainer -or !$openedTrainer.Controls.Find('TeamSpecies',$true).Length){throw "Open current trainer $code"}
   $openedTrainer.Dispose()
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
   $walking[10]='layout 0'
   $p.UpdateTeam($walking,$null)
   if($t.GetField('currentRoute',$f).GetValue($p) -ne 0){throw 'stale route'}
   $staged=$left+' 0 0 5 0 0 0 0 0 0 123 255 210 12 0 5 7 4 6 11'
   $battle=[string[]]@('','42',$staged,'-','-','-','-','-',$staged,'0 0')
   $p.UpdateTeam($battle,$null)
   $hit=$t.GetMethod('Hit',$f)
   if($hit.Invoke($p,@(238,52)) -ne 60 -or $hit.Invoke($p,@(238,107)) -ne 64 -or $hit.Invoke($p,@(240,221)) -ne 29){throw "battle stages $code"}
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
   }
   foreach($suppress in 13,76){
    $p.UpdateTeam([string[]](@('','42',$battleRow,'-','-','-','-','-',$battleRow,'0 0','field-status 1 4 0 0',"active3 6 123 9 10 0 $suppress")),$null)
    if($weatherMove.Invoke($p,@(311,$team[0].PSObject.BaseObject)) -ne 0 -or $power.Invoke($p,@(311,$team[0].PSObject.BaseObject,0,'50')) -ne '50'){throw "Weather suppression $code $suppress"}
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
   $links=$t.GetField('fieldMoves',$f).GetValue($p)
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
   $extraStatus='volatile '+('0 '*33)+'36 33 0 0 0 2 0 3 301 2 0'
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
    foreach($index in 0,3,5,7,8,10,12){[BitConverter]::GetBytes([int](500000+$index)).CopyTo($ram,($dpBase+4*$index))}
    ([byte[]](1,2,0,0)).CopyTo($ram,($partyAt-32))
    $ram[$partyAt-26]=129
    ([byte[]](44,1,22,33)).CopyTo($ram,($partyAt-18))
    $dpDex=$partyAt+0x1248
    $ram[$dpDex]=1
    $ram[$dpDex+61]=240
    $ram[$dpDex+64]=3
    $ram[$dpDex+125]=240
    $ram[$dpDex+128]=255
    $dpExpected='stats 500000 500005 500003 500007 500008 500010 500012 1081353 513 2 3 2'
   }
   if($code -in 'CPUJ','IPGJ','IPKJ'){
    $recordAt=if($hg){$partyAt+0x4aa4}else{$partyAt+0x6110}
    $length=if($hg){448}else{444}
    $first=if($hg){8}else{4}
    $buffer=New-Object byte[] $length
    for($ri=0;$ri -le 70;$ri++){$buffer[4*$ri]=$ri+1}
    $sum=($buffer[$first..($length-5)]|Measure-Object -Sum).Sum
    [BitConverter]::GetBytes([uint32]($sum+65536)).CopyTo($buffer,($length-4))
    $readerType.GetMethod('Words',$flags).Invoke($null,@($buffer.PSObject.BaseObject,$first,($length-4-$first),[uint32]($sum+65536)))
    $buffer.CopyTo($ram,$recordAt)
    $expected=if($hg){'stats 3 1 2 9 10 11 12 13 21 23 24 31 26 28 29 37 42 47 60 70 71 6 22 27'}else{'stats 2 1 5 8 9 10 11 12 20 22 23 30 25 27 28 36 41 46 59 69 70 13 16 61'}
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
    [BitConverter]::GetBytes([int]123456).CopyTo($ram,($careAt+224))
    $ram[$careAt+452]=55
    $ram[$careAt+456]=3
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
    $activeRows=[string[]](& $read4)
    if($activeRows[3] -notmatch '^1 22 5 0 20 31 32 33 34 35 9 26 85 7 .* 64 2$' -or !($activeRows -match '^active4 6 23 12 9 91 ')){throw "BattleMon $code $($activeRows[3])"}
    $p.UpdateTeam($activeRows,$null)
    $activeSlots=$t.GetField('slots',$f).GetValue($p)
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
     $stored=$t.GetField('records',$f).GetValue($p)['1-00000016']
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
     $effects4=$t.GetField('fieldEffects',$f)
     foreach($ambient in @(@(0x32001,10,2,0),@(4,5,0,26),@(16,9,0,26),@(128,14,0,26),@(0x8000,0,0,26),@(0x7000,0,0,26),@(0,0,0,26))){
      [BitConverter]::GetBytes([int]$ambient[0]).CopyTo($battleRam,$fieldAt)
      $battleRam[$fieldAt+4]=3
      $p.UpdateTeam([string[]](& $read4),$null)
      $subject=$activeSlots[1].PSObject.BaseObject
      if($effects4.GetValue($p).Count -ne $ambient[2] -or $effectSkill.Invoke($p,(,$subject)) -ne $ambient[3] -or $element4.Invoke($p,@(311,$subject)) -ne $ambient[1]){throw "Gen IV field $code $ambient"}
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
     $battleRam[$fieldAt+8]=2
     $battleRam[$fieldAt+16]=248
     $battleRam[$fieldAt+24]=1
     $battleRam[$fieldAt+13]=1
     $battleRam[$fieldAt+57]=3
     $p.UpdateTeam([string[]](& $read4),$null)
     $links4=$t.GetField('fieldMoves',$f).GetValue($p)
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
     if($links4.Count){throw "Expired effects $code"}
     [Array]::Clear($battleRam,($actor+168),6)
     $battleRam[$actor+137]=2
     $battleRam[$actor+192+137]=3
     $p.UpdateTeam([string[]](& $read4),$null)
     $screen4=$t.GetField('page',$f)
     $before4=$screen4.GetValue($p)
     $screen4.SetValue($p,[Enum]::Parse($screen4.FieldType,'Battle'))
     $t.GetField('fieldPage',$f).SetValue($p,1)
     foreach($i4 in 0,1){
      $event4=$t.GetMethod('ExtensionButton',$f).Invoke($p,@(1269,40,(72+23*$i4)))
      if(!$event4.EndsWith(':'+$effects4.GetValue($p)[$i4]) -or $event4.Split(':')[7] -ne '23'){throw "Duplicate field action $code $event4"}
     }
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
    $record=$t.GetField('records',$f).GetValue($p)['1-00000016']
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
     [BitConverter]::GetBytes([uint16]($map4+$j)).CopyTo($roamRam,$slot4)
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
   $p.UpdateTeam([string[]]@('partial'),$null)
   if($t.GetField('gameCounters',$f).GetValue($p)){throw "Stale truncated report $code"}
   $p.UpdateTeam($liveRows,$null)
   if(!$t.GetField('gameCounters',$f).GetValue($p)){throw "Stats recovery $code"}
   if(!$four){
    if(('stats '+($t.GetField('gameCounters',$f).GetValue($p) -join ' ')) -ne 'stats 45296 12345 2 3 1 2 85 4 5 6 7 9 10 11 12 13 14 15 16 18 19 20 21 1 123456 0 0 1'){throw "Gen5 stats $code $($liveRows[-1])"}
    $t.GetMethod('ShowCounters',$f).Invoke($p,@())
    $sv=$t.GetField('counterPanel',$f).GetValue($p)
    $bmp=New-Object Drawing.Bitmap $sv.Width,$sv.Height
    try{
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "stats-$code.png"))}
     $subButton=$sv.Controls.Find('counter1',$true)[0]
     [Windows.Forms.Button].GetMethod('OnClick',$f).Invoke($subButton,@([EventArgs]::Empty))
     $sv.DrawToBitmap($bmp,$sv.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bmp.Save((Join-Path $env:PRP_PREVIEW_DIR "subway-$code.png"))}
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
    $t.GetMethod('ResetSteps',$f).Invoke($p,@())
    if($stepsDP.GetValue($p) -ne 0){throw "DP reset $code"}
    $t.GetMethod('ResetSteps',$f).Invoke($p,@())
    if($stepsDP.GetValue($p) -ne 500005){throw "DP resume $code"}
    $dpView=$t.GetField('counterPanel',$f).GetValue($p)
    $bitmap=New-Object Drawing.Bitmap $dpView.Width,$dpView.Height
    try{
     $dpView.DrawToBitmap($bitmap,$dpView.ClientRectangle)
     if($env:PRP_PREVIEW_DIR){$bitmap.Save((Join-Path $env:PRP_PREVIEW_DIR "stats-$code.png"))}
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
    $trio=$panelRead.Invoke($reader,@($ram.PSObject.BaseObject,$null))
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
    $multiRows=$panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null))
    if($multiRows[10] -notmatch '^double -1 1 24 ' -or $multiRows[11] -notmatch '^triple -1 1 26 '){throw "Multi foes $code"}
    $p.UpdateTeam($multiRows,$null)
    $team5=$t.GetField('slots',$f).GetValue($p)
    if($team5[8][1] -ne 26 -or $team5[7][1] -ne 24 -or $t.GetField('partner',$f).GetValue($p) -ne -1){throw "NPC partner $code"}
    $liveMeta=$t.GetMethod('MemberData',$f)
    if($liveMeta.Invoke($p,(,$team5[8]))[3] -ne 15 -or $team5[8][39] -ne 5){throw "Live gen5 status $code"}
    # BattleMon weight, ability, item and form are per-position, including NPC battles.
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
    foreach($ground5 in @(@(541,0,0,0),@(541,1,0,2),@(541,0,1,2),@(278,0,0,2),@(278,0,1,0))){
     [BitConverter]::GetBytes([uint16]$ground5[0]).CopyTo($multiRam,($liveAt+0x12))
     $multiRam[$liveAt+0x13c]=if($ground5[0] -eq 278){26}else{65}
     $multiRam[$field5+0x48+8]=if($ground5[1]){0}else{5}
     $multiRam[$field5+0x148+28]=$ground5[2]
     $p.UpdateTeam($panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null)),$null)
     if($versus5.Invoke($p,@(4,0,$team5[6].PSObject.BaseObject,[int[]]@(0,0,9,9))) -ne $ground5[3]){throw "Gen5 grounding item $code $ground5"}
    }
    $multiRam[$field5+0x148+28]=0
    $copyRam=$multiRam.Clone()
    $copyRam[$liveAt+0x1b]=32
    $copyRam[$liveAt+0x104]=85
    $copyRam[$liveAt+0x106]=5
    $copyRam[$liveAt+0x13c]=26
    $p.UpdateTeam($panelRead.Invoke($reader,@($copyRam.PSObject.BaseObject,$null)),$null)
    $records5=$t.GetField('records',$f).GetValue($p)
    $real5=$records5['1-00000017']
    if(!$real5 -or $real5[12] -eq 85 -or $team5[6][12] -ne 85 -or $team5[6][5] -ne 280 -or $team5[6][13] -ne 5){throw "Gen5 transformed stats and history $code"}
    $copyRam[$liveAt+0x1b]=64
    $copyRam[$liveAt+24]=7
    [BitConverter]::GetBytes((0x2000000+$enemyAt+$step)).CopyTo($copyRam,($liveAt+4))
    $p.UpdateTeam($panelRead.Invoke($reader,@($copyRam.PSObject.BaseObject,$null)),$null)
    if($team5[6][1] -ne 24 -or $team5[6][2] -ne 7 -or $team5[6][12] -eq 85 -or $records5['1-00000018'][2] -ne 5){throw "Gen5 Illusion followed visible member $code"}
    $disguise5=$raw.Clone()
    $words.Invoke($null,@($disguise5.PSObject.BaseObject,136,20,[uint32]$disguise5[0]))
    $disguise5[0]=81
    $words.Invoke($null,@($disguise5.PSObject.BaseObject,136,20,[uint32]81))
    $disguise5.CopyTo($copyRam,($enemyAt+3*$step))
    [BitConverter]::GetBytes((0x2000000+$enemyAt+3*$step)).CopyTo($copyRam,($liveAt+4))
    $p.UpdateTeam($panelRead.Invoke($reader,@($copyRam.PSObject.BaseObject,$null)),$null)
    if($team5[6][1] -ne 81 -or $records5.ContainsKey('1-00000051')){throw "Gen5 Illusion of reserve $code"}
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
    $multiRows=$panelRead.Invoke($reader,@($multiRam.PSObject.BaseObject,$null))
    $p.UpdateTeam($multiRows,$null)
    if($null -ne $team5[8] -or $team5[6][39] -ne 2 -or $team5[7][39] -ne 4 -or $liveMeta.Invoke($p,(,$team5[7]))[2] -ne 11){throw "Multi switch $code"}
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
    $targetsView=$t.GetMethod('MoveTargets',$f).Invoke($p,@(386,0))
    if($targetsView.Count -ne 3 -or !$targetsView[0].notice -or $targetsView[0].power -or $targetsView[1].power -ne '80' -or $targetsView[2].power -ne '120' -or $targetsView[1].accuracy -ne '100'){throw "Move details $code"}
    $hintRows=$targetHelp.Invoke($p,@(386,0)).Split([char]10)
    if($hintRows.Count -ne 3 -or $hintRows[1] -notmatch '80' -or $hintRows[2] -notmatch '120'){throw "Target breakdown $code $hintRows"}
    if(!$reach.Invoke($p,@(33,6)) -or $reach.Invoke($p,@(16,6)) -or $reach.Invoke($p,@(33,8))){throw "Triple reach $code"}
    $t.GetMethod('FocusFoe',$f).Invoke($p,@(6))
    if($targetHelp.Invoke($p,@(386,0)).Split([char]10).Count -ne 1){throw "Focused target hint $code"}
    if($range.Invoke($p,@(33)) -eq $near){throw "Triple focus warning $code"}
    $t.GetMethod('FocusFoe',$f).Invoke($p,@(-1))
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
    if($reach.Invoke($p,@(33,6))){throw "Stale triple formation $code"}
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
   if($four -or $bw){
    $locId=if($hg){33}elseif($four){342}else{337}
    $routeName=if($hg){'29'}elseif($four){'201'}else{'7'}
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
    if($hit.Invoke($p,@(38,220)) -ne 56){throw "NDS route footer $code"}
    & $pressPanel 38 220
    $wildDex=$t.GetField('dexPanel',$f).GetValue($p)
    if(!$wildDex -or $wildDex.IsDisposed){throw "NDS route jump $code"}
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
   $snapshot[2]='1 123 5 0 20 10 10 10 10 10 20 0 1 10 0 0 0 0 0 0'
   $p.UpdateTeam($snapshot,$null)
   $p.Width=328
   if($t.GetField('shortcuts',$f).GetValue($p).Length -ne 12){throw 'shortcut count'}
   foreach($region in 0..3){
    $t.GetField('badgeRegion',$f).SetValue($p,$region)
    foreach($layout in 0..5){
     $t.GetField('badgeLayout',$f).SetValue($p,$layout)
     foreach($panelWidth in 300,355,328){
     $p.Width=$panelWidth
     $rect=$t.GetMethod('BadgeBody',$f).Invoke($p,(,$null))
     $x=$rect.X+[int](($panelWidth-138)*$rect.Width/$panelWidth)
     $y=$rect.Y+[int](10*$rect.Height/181)
     if($t.GetMethod('Hit',$f).Invoke($p,@($x,$y)) -ne 52){throw "Badge hit $layout"}
     $args52=$t.GetMethod('ExtensionButton',$f).Invoke($p,@(52,$x,$y)).Split(':')
     if($args52.Count -ne 14 -or $args52[8] -ne '6' -or [int]$args52[11] -ne (240+$x) -or [int]$args52[12] -ne $y){throw "Extension coordinates $layout"}
     $box52=New-Object Drawing.Rectangle ([int]$args52[4]),([int]$args52[5]),([int]$args52[6]),([int]$args52[7])
     if(!$box52.Contains((240+$x),$y)){throw "Extension hit rectangle $layout"}
     foreach($edge in $box52.Left,($box52.Right-1)){
      foreach($row in $box52.Top,($box52.Bottom-1)){
       if($t.GetMethod('Hit',$f).Invoke($p,@(($edge-240),$row)) -ne 52){throw "Extension button edge $layout"}
      }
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
