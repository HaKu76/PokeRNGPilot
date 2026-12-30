param([ValidateSet(151,249,250,407,408,410,360,388,390,398,401,402,403,404,405,406)][int]$Species=398,[ValidateSet('BPEJ','BPEE','BPED','BPEF','BPEI','BPES')][string]$Rom='BPEJ',[string]$Exe="build/Nds/PokeRNGPilot.exe")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$t=$a.GetType("Pilot")
$p=[Activator]::CreateInstance($t)
$t.GetField('romCode',$f).SetValue($p,$Rom)
$t.GetMethod('BuildStarter',$f).Invoke($p,$null)
$w=$t.GetField('starterWindow',$f).GetValue($p)
$grid=$w.Controls | Where-Object {$_ -is [Windows.Forms.ListView]}
$w.ShowInTaskbar=$false
$w.Opacity=0
$w.Show()
$island=$Species -in 151,249,250,407,408,410
$legend=$Species -gt 400 -or $island
$cat=$w.Controls['Category']
$mon=$w.Controls['Species']
$found=$false
foreach($c in 0..($cat.Items.Count-1)){
 $cat.SelectedIndex=$c
 foreach($i in 0..($mon.Items.Count-1)){
  $item=$mon.Items[$i]
  if($item.GetType().GetField('Species',$f).GetValue($item) -eq $Species){
   $mon.SelectedIndex=$i
   $found=$true
   break
  }
 }
 if($found){break}
}
if(!$found){throw "No target $Species"}
if($legend){
 $t.GetField('latestGbaReport',$f).SetValue($p,[string[]]@("painting-repel 250","travel $($Species*10+1)"))
}
$t.GetField('staticTools',$f).GetValue($p).Controls.Find('UsePainting',$true)[0].Checked=$true
$row=[Windows.Forms.ListViewItem]::new([string[]]@('76DA0321','CBADD44D','Hardy','—','Star','30','31','30','19','31','30','2','Grass'))
$row.Tag=[Convert]::ToUInt32('76DA0321',16)
[void]$grid.Items.Add($row)
$row.Selected=$true
try{
 $grid.GetType().GetMethod('OnDoubleClick',$f).Invoke($grid,@([EventArgs]::Empty))
 $tools=$t.GetField('staticTools',$f).GetValue($p)
 $panel=$tools.Controls['SeedStep']
 if(!$panel.Visible -or $panel.Controls['Origins'].SelectedItems[0].Text -ne 'FE87'){throw 'Painting step missing'}
 $travel=$panel.Controls['AutoTravel']
 if($Species -in 401,402,404,405,406,151,249,250,407,408,410){
  if($travel.Visible -or $panel.Controls['TowerMode']){throw 'Unexpected travel mode'}
 }elseif(!$travel.Visible -or !$travel.Checked){throw 'Missing automatic route'}
 $transfer=$panel.GetType().GetField('transfer',$f).GetValue($panel)
 $hint=$panel.GetType().GetField('hint',$f).GetValue($panel)
 $image=$panel.GetType().GetField('seedImage',$f).GetValue($panel)
 $height=$tools.Height
 foreach($manual in $true,$false){
  $goal=if($manual){0x717A}else{0x76DA0321}
  $panel.Open([uint32]$goal,$manual,$transfer)
  if($panel.GetType().GetField('multiple',$f).GetValue($panel).Visible){throw 'Unexpected multi-seed option'}
  if($travel.Visible -and $travel.Left -ne $panel.Controls['Origins'].Left){throw 'Misaligned travel option'}
  foreach($size in 560,850){
   $tools.Height=$size
   $tools.PerformLayout()
   if(($Species -notin 401,402,404,405,406,151,249,250,407,408,410 -and (!$travel.Visible -or $travel.Bottom -gt $hint.Top)) -or $hint.Bottom -gt $panel.Controls['Launch'].Top){throw 'Route controls overlap'}
   $link=$panel.Controls['WeatherMap']
   if(!$tools.Controls['SeedBack'].Visible -or $tools.Controls['SeedBack'].Bottom -gt $panel.Top){throw 'Back outside header'}
   if($panel.Controls['Launch'].Width -ne $panel.Width-32 -or $panel.Controls['Transfer'].Bottom -gt $panel.Controls['Origins'].Top){throw 'Bad action layout'}
   if(!$image -or $image.Right -gt $hint.Left){throw 'Misaligned painting guide'}
   if($Species -in 404,405){
    if(!$link.Visible -or $link.Left -ne $hint.Left -or $link.Top -lt $hint.Bottom -or $link.Bottom -gt $panel.Controls['Launch'].Top){throw 'Misplaced map link'}
   }elseif($link.Visible -or $image.Top -ne $hint.Top -or $image.Height -ne $hint.Height){throw 'Misaligned guide'}
  }
 }
 $tools.Height=$height
 if($Species -notin 401,402,404,405,406,151,249,250,407,408,410){
 $travel.Checked=$false
 if($panel.GetType().GetProperty('ChainPickup',$f).GetValue($panel)){throw 'Manual travel ignored'}
 $travel.Checked=$true
 }
 $panel.GetType().GetField('source',$f).SetValue($panel,$w)
 $mask=New-Object byte[] 65536
 $mask[0xfe87]=1
 $panel.GetType().GetField('mask',$f).SetValue($panel,$mask)
 $t.GetField('emeraldOrigin',$f).SetValue($p,[uint32]0xfe87)
 $dir=Join-Path $env:TEMP ([guid]::NewGuid().ToString())
 [void][IO.Directory]::CreateDirectory($dir)
 $t.GetField('bridgeDir',$f).SetValue($p,$dir)
 $t.GetField('native',$f).SetValue($p,[Diagnostics.Process]::GetCurrentProcess())
 $t.GetField('loaded',$f).SetValue($p,$true)
 $data=$t.GetField('data',$f).GetValue($p)
 $data[0]=0xfe87
 $data[1]=[uint32]4155959380
 $panel.EndSeed(32,0xfe87)
 $option=if($Species -in 404,405){21064}elseif($legend){21001}else{11001}
 $offset=@{407=404;408=431;249=275;250=377;410=500;151=108;360=164;388=2;390=2;398=2;401=102;402=102;403=78;404=283;405=287;406=95}[$Species]
 $command="31 1993999137 4155959380 $Species $option $offset 49018"
 if($legend){$command+=" 1"}
 if($Species -notin 401,402,404,405,406,151,249,250,407,408,410){
 $request=Get-Content (Join-Path $dir request) -Raw
 if($request -ne $command){throw "Expected $command, got $request"}
 }elseif(Test-Path (Join-Path $dir request)){throw "Unexpected auto travel"}
 if($panel.Visible -or $t.GetField('guidePage',$f).GetValue($p) -ne 1){throw 'missing wait'}
 if($w.Controls['Seed'].Text -ne '0000FE87' -or $w.Controls['InitialAdvances'].Value -ne 49018 -or $grid.SelectedItems[0].SubItems[1].Text -ne 'CBADD44D'){throw 'Transfer failed'}
 if($Species -in 404,405){
  $key=if($Species -eq 404){"kyogre-position"}else{"groudon-position"}
  $locations=if($Species -eq 404){9..16}else{1..8}
  if(!$t.GetField("caveTravel",$f).GetValue($p)){throw 'Missing weather handoff'}
  $file="roms/Pokemon Emerald Version("+@{BPEJ='JP';BPEE='US';BPED='DE';BPEF='FR';BPEI='IT';BPES='ES'}[$Rom]+").gba"
  if(Test-Path $file){
   $t.GetField("staticPath",$f).SetValue($p,(Resolve-Path $file).Path)
   $link=$tools.Controls.Find("WeatherMap",$true)|Where-Object {$_.Visible}|Select-Object -First 1
   if(!$link -or $w.Controls["WeatherMap"]){throw 'Map must be in the guide'}
   $link.PerformClick()
   $map=$t.GetField("weatherMap",$f).GetValue($p)
   if(!$map){throw 'Missing map'}
  }
  foreach($loc in $locations){
   $t.GetField("latestGbaReport",$f).SetValue($p,[string[]]@("weather-route $loc 17","$key 0"))
   if($map){
    $map.Sync()
    if(!$map.GetType().GetField("terrain",$f).GetValue($map) -or $map.Controls["Locate"].Enabled){throw "Invalid terrain or stale player $loc"}
    $layout=@(30,30,31,31,32,32,34,34,21,21,41,41,43,43,45,45)[$loc-1]
    $t.GetField("latestGbaReport",$f).SetValue($p,[string[]]@("weather-route $loc 17","$key 0","layout $layout","player-tile 11 10 0"))
    $map.Sync()
    if(!$map.Controls["Locate"].Enabled){throw "Player missing $loc"}
   }
   $route=$t.GetMethod("CaveHint",$f).Invoke($p,@($false))
   if(!$route.Contains(@("114","114","115","115","116","116","118","118","105","105","125","125","127","127","129","129")[$loc-1])){throw "Wrong route $loc"}
  }
  $t.GetField("startPaintingTrip",$f).GetValue($p).Invoke()
  if(Test-Path (Join-Path $dir request)){throw 'Pressed before reaching Kyogre'}
  $t.GetField("latestGbaReport",$f).SetValue($p,[string[]]@("$key 3"))
  $t.GetField("refreshTower",$f).GetValue($p).Invoke()
  $t.GetField("startPaintingTrip",$f).GetValue($p).Invoke()
  if((Get-Content (Join-Path $dir request) -Raw) -ne "7 1993999137 4155959380 $Species 21064 $offset 49018"){throw 'Wrong final step'}
 }elseif($island -or $Species -in 401,402){
  if(!$t.GetField("caveTravel",$f).GetValue($p)){throw "Missing manual handoff"}
  if($island){
   $t.GetField("startPaintingTrip",$f).GetValue($p).Invoke()
   if(Test-Path (Join-Path $dir request)){throw 'Departed before landing'}
   $t.GetField('latestGbaReport',$f).SetValue($p,[string[]]@("landed $($Species*10+1)"))
   $t.GetField("refreshTower",$f).GetValue($p).Invoke()
   $t.GetField("startPaintingTrip",$f).GetValue($p).Invoke()
   $key=if($Species -eq 250){21064}else{21001}
   if((Get-Content (Join-Path $dir request) -Raw) -ne "31 1993999137 4155959380 $Species $key $offset 49018 1 3"){throw "Wrong island trigger"}
  }
 }elseif(!$t.GetField("paintingTrip",$f).GetValue($p)){throw "Missing painting route"}
 if($Species -eq 406){

  if($t.GetField("towerSegment",$f).GetValue($p) -ne 2){throw 'Missing tower handoff'}
  foreach($steps in 0,103,176,177,250){
   $entry=if($steps -lt 177){3}else{2}
   $t.GetField("latestGbaReport",$f).SetValue($p,[string[]]@("tower-entry $entry","painting-repel $steps"))
   $t.GetField("refreshTower",$f).GetValue($p).Invoke()
   if($t.GetProperty("TowerRepel",$f).GetValue($p) -ne $steps){throw 'Repel count missing'}
   $message=$t.GetMethod("TowerHint",$f).Invoke($p,$null)
   if($message.Contains("177") -ne ($steps -gt 0 -and $steps -lt 177)){throw "Incorrect Repel hint for $steps"}
  }
  $t.GetField("latestGbaReport",$f).SetValue($p,[string[]]@("tower-entry 0","painting-repel 177"))
  $t.GetField("refreshTower",$f).GetValue($p).Invoke()
  [IO.File]::Delete((Join-Path $dir request))
  $t.GetField("startPaintingTrip",$f).GetValue($p).Invoke()
  if((Get-Content (Join-Path $dir request) -Raw) -ne ($command+" 2")){throw 'Wrong tower command'}
  $t.GetMethod("StarterProgress",$f).Invoke($p,@(8,[long]43000))
 }
 $t.GetField("starterActive",$f).SetValue($p,$false)
 $sample="$Species 3417166925 20 0 62 24 42 38 41 15"
 $report=if($legend){"-|$sample"}else{"$sample|-"}
 $t.GetField("livePokemon",$f).SetValue($p,$report)
 $team=$t.GetField('team',$f).FieldType.GetConstructors($f)[0].Invoke(@($Rom))
 $t.GetField('team',$f).SetValue($p,$team)
 foreach($compact in $false,$true){
  if($compact){$tools.Controls.Add($team);$team.Dock='Bottom'}
  $t.GetField("guideStep",$f).GetValue($p).Invoke(2)
  $status=$t.GetField("starterStatus",$f).GetValue($p)
  $status.Text=""
  $status.Text="PID 与个体值已核对"
  $t.GetField("layoutStatic",$f).GetValue($p).Invoke()
  $line=$tools.Controls|Where-Object {$_.Visible -and $_.Text -eq $status.Text}|Select-Object -First 1
  $button=$tools.Controls|Where-Object {$_.Visible -and $_ -is [Windows.Forms.Button] -and $_.Top -gt 250}|Select-Object -First 1
  if(!$line -or !$button -or $line.Bottom -gt $button.Top -or $line.Height -lt $line.Font.Height){throw "Verification overlaps actions"}
  foreach($key in "TargetPid","ActualPid"){
   if($tools.Controls.Find($key,$true)[0].Text -ne "CBADD44D"){throw "Wrong $key"}
  }
  $b=[Drawing.Bitmap]::new($tools.Width,$tools.Height)
  $tools.DrawToBitmap($b,[Drawing.Rectangle]::new(0,0,$tools.Width,$tools.Height))
  $b.Save("$pwd/work/checkpid-$compact.png")
  $b.Dispose()
  $t.GetField("guideStep",$f).GetValue($p).Invoke(1)
  if(!$t.GetField("liveLine",$f).GetValue($p).Visible){throw "Missing wait telemetry"}
 }
 'Painting OK'
}finally{$w.Dispose()}
