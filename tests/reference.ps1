param([switch]$English)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory=(Resolve-Path dist).Path
$asm=[Reflection.Assembly]::LoadFile((Resolve-Path dist/PokeRNGPilot.exe).Path)
$env:PATH="$pwd/dist;"+$env:PATH
$lib=$asm.GetType('Library')
$guides=$asm.GetType('GuideImages').GetMethod('Exists',[Reflection.BindingFlags]'Static,NonPublic')
$asm.GetType('UI').GetField('English',[Reflection.BindingFlags]'Static,NonPublic').SetValue($null,$English.IsPresent)
$libraryForm=[Activator]::CreateInstance($lib)
$timer=New-Object Windows.Forms.Timer
$timer.Interval=150
$timer.add_Tick({
 $win=[Windows.Forms.Application]::OpenForms | Where-Object { $_.Controls | Where-Object {$_ -is [Windows.Forms.ListView]} } | Select-Object -Last 1
 if(!$win){return}
 $timer.Stop()
 try{
  $game=$win.Controls['GuideGame']
  $pick=$win.Controls['GuideLanguage']
  if(!$game -or !$pick -or $game.Bounds.IntersectsWith($pick.Bounds)){throw 'Guide selectors'}
  $rows=$win.Controls | Where-Object {$_ -is [Windows.Forms.ListView]}
  $found=@{}
  $emerald=@{}
  $pic=$win.Controls|Where-Object {$_ -is [Windows.Forms.PictureBox]}|Select-Object -First 1
  $gen=$win.Controls['GuideGeneration']
  if(!$gen -or $gen.Bounds.IntersectsWith($game.Bounds)){throw 'Generation selector'}
  for($j=0;$j -lt $gen.Items.Count;$j++){
   $gen.SelectedIndex=$j
  for($g=0;$g -lt $game.Items.Count;$g++){
   $game.SelectedIndex=$g
   if(!$pick.Items.Count){throw 'Missing language'}
  for($i=0;$i -lt $pick.Items.Count;$i++){
   $pick.SelectedIndex=$i
   $jp=@($rows.Items|Where-Object {$_.Tag -match 'BPEJ.+1-(277|280|283)\.png$'})
   if($jp.Count -and (($rows.Items | ForEach-Object {[IO.Path]::GetFileNameWithoutExtension([string]$_.Tag)}) -join ',') -notmatch '^tid,sid,1-277,1-280,1-283,capture,.*1-360,1-388,1-390,1-385,2-317,2-317-119-1,2-317-119-2,2-317-120-1,2-317-120-2,2-317-120-3,2-317-120-4,2-317-120-5,painting,2-100,2-100-2,2-100-3,.*1-398'){throw 'Unexpected Emerald order'}
   if($jp.Count -and ($rows.Items|Where-Object {$_.Text -match '^(Starters|\u5fa1\u4e09\u5bb6)$' -and !$guides.Invoke($null,@([string]$_.Tag))})){throw 'Empty starter row'}
   foreach($row in $rows.Items){
    if(!$row.Tag -or !$guides.Invoke($null,@([string]$row.Tag))){continue}
    if(!$English -and $row.Text -cmatch '^[a-z]|^\d+-'){throw "Raw guide: $($row.Text)"}
    $row.Selected=$true
    $found[$row.Tag]=$true
    if($row.Tag -match 'BPEJ.+1-(277|280|283)\.png$'){
     if(!$pic.Visible -or !$pic.Image){throw "No preview for $($row.Text)"}
     $emerald[$row.Tag]=$true
    }
    if($row.Tag -match 'BPEJ.+1-360\.png$' -and (!$pic.Visible -or !$pic.Image)){throw 'Missing Wynaut preview'}
    if($row.Tag -match 'AX[VP]J.+tid.png' -and $row.Text -cne 'TID'){throw 'Raw TID filename'}
    if($row.Tag -match 'GC6.+name-confirmation' -and $row.ToolTipText -notmatch '\u6821\u51c6|recalibrated'){throw 'Missing calibration hint'}
    if($row.Tag -match 'GC6.+name-confirmation' -and $row.SubItems[1].Text -match '\d'){throw 'Fixed Colosseum offset'}
   }
  }
  }
  }
  foreach($name in $asm.GetManifestResourceNames()){
   if($name -notlike 'guides/*'){continue}
   $path=[IO.Path]::GetFullPath("assets/"+$name)
   if($name -match '/(tower-entry|pier-[^/]+)\.png$'){
    if($found[$path]){throw "Automation image in reference: $name"}
    continue
   }
   if(!$found[$path]){throw "Missing $name"}
  }
  if($emerald.Count -ne 3){throw "Missing Emerald starter images"}
  $script:count=$found.Count
 }catch{$script:issue=$_}finally{$win.Close()}
})
$timer.Start()
try{$lib.GetMethod('ShowReference',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($libraryForm,@())}finally{$timer.Dispose();$libraryForm.Dispose()}
if($script:issue){throw $script:issue}
if(!$script:count){throw 'Empty list'}
"Guide images: $script:count"
