param([ValidateSet('zh','en','both')][string]$Locale='both')
$ErrorActionPreference='Stop'
if($Locale -eq 'both'){
 & powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File $PSCommandPath -Locale en
 if($LASTEXITCODE){throw 'English NDS route regression'}
 $Locale='zh'
}
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$static=[Reflection.BindingFlags]'Static,NonPublic,Public'
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('prp-nds-route-'+[guid]::NewGuid())
[void][IO.Directory]::CreateDirectory($tmp)
$a.GetType('UI').GetField('English',$static).SetValue($null,($Locale -eq 'en'))
$a.GetType('Pilot').GetField('root',$static).SetValue($null,$tmp)
function Get-PanelField($name){return ,$t.GetField($name,$f).GetValue($p)}
function Set-PanelField($name,$value){$t.GetField($name,$f).SetValue($p,$value)}
function Send-RouteMouse($name,$button='None',$delta=0,$x=30,$y=122){
 $e=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]$button,1,$x,$y,$delta)
 $t.GetMethod("On$name",$f).Invoke($p,@($e))
}
function Assert-RouteProgress($expected){
 $actual=$t.GetMethod('NdsRouteProgress',$f).Invoke($p,@())
 if($actual -ne $expected){throw "$code progress '$actual', expected '$expected'"}
 $hit=$t.GetMethod('Hit',$f)
 foreach($x in 12,30,58){
  if(($hit.Invoke($p,@($x,122)) -eq 609) -ne ($expected -ne '')){throw "$code route hit x=$x"}
 }
 if($hit.Invoke($p,@(75,122)) -eq 609){throw "$code PID overlap"}
}
function New-RouteMember($dex,$personality){
 $mon=[long[]]::new(41)
 $mon[0]=$dex
 $mon[1]=$personality
 $mon[2]=12
 foreach($i in 4..10){$mon[$i]=25}
 foreach($i in 32..38){$mon[$i]=6}
 return ,$mon
}
try{
 foreach($code in 'ADAJ','APAJ','CPUJ','IPKJ','IPGJ','IRAJ','IRBJ','IREJ','IRDJ'){
  $p=[Activator]::CreateInstance($t,@($code))
  try{
   Set-PanelField recordRoot (Join-Path $tmp $code)
   foreach($name in 'showRoute','showPid','showFirstFight','allowPin'){Set-PanelField $name $true}
   Set-PanelField pedometer $false
   $p.Size=[Drawing.Size]::new(300,234)
   $t.GetMethod('ReadRoutes',$f).Invoke($p,@())
   # Choose a real mapped section with duplicate encounters and several species.
   $location=$null
   $routes=Get-PanelField routes
   if($code -match '^(ADA|APA|CPU|IPK|IPG|IR[ABDE])'){
    $destinations=Get-PanelField trainerDestination
    $open=$t.GetMethod('OpenDex',$f)
    $click=[Windows.Forms.Control].GetMethod('OnClick',$f)
    $places=@($destinations.Values | Sort-Object -Unique)
    $expected=if($code -match '^IR[DE]'){67,343}elseif($code -match '^IR'){54,231}elseif($code -match '^IP'){53,265}else{59,332}
    if($places.Count -ne $expected[0] -or $destinations.Count -ne $expected[1]){throw "$code trainer coverage $($places.Count) / $($destinations.Count)"}
    $anchor=if($code -match '^IR[DE]'){646,'Pinwheel Forest (Interior)'}elseif($code -match '^IR'){2,'Route 2'}elseif($code -match '^IP'){8,'Route 30'}else{2,'Route 202'}
    $area=$routes[$destinations[$anchor[0]]-1]
    if($area.GetType().GetField('wildLocation',$f).GetValue($area) -ne $anchor[1] -and
       !$area.GetType().GetField('search',$f).GetValue($area).StartsWith($anchor[1]+' ')){throw "$code wrong trainer location"}
    foreach($place in $places){
     $open.Invoke($p,@('R',[int]$place))
     $window=Get-PanelField dexPanel
     try{
      $click.Invoke($window.Controls.Find('LocalTrainers',$true)[0],@([EventArgs]::Empty))
      $lastBottom=0
      foreach($pair in $destinations.GetEnumerator() | Where-Object Value -eq $place | Sort-Object Key){
       $row=$window.Controls.Find("LocalTrainer$($pair.Key)",$true)[0]
       if(!$row -or $row.Right -gt $p.Width -or $row.Top -lt $lastBottom){throw "$code $place trainer bounds $($pair.Key)"}
       $lastBottom=$row.Bottom
      }
     }finally{$window.Dispose()}
    }
   }
   foreach($pair in (Get-PanelField mapRoutes).GetEnumerator()){
    $route=$routes[$pair.Value-1]
    $rows=$route.GetType().GetField('entries',$f).GetValue($route)
    $ids=@(foreach($entry in $rows){if($entry[0] -eq 'W'){[int]$entry[3]}})
    $unique=@($ids|Sort-Object -Unique)
    if($unique.Count -gt 1 -and $unique.Count -lt $ids.Count){
     $location="location $($pair.Key)"
     break
    }
   }
   if(!$location){throw "$code missing encounter fixture"}
   $gen=Get-PanelField generation
   $meta=(Get-PanelField stats)[$unique[0]-1].Split()
   $active="active$gen 6 456 $($meta[2]) $($meta[3]) 91"
   if($gen -eq 5){$active+=" $($meta[4]) 0 0 0"}
   $ally=New-RouteMember 25 123
   $foe=New-RouteMember $unique[0] 456
   $foe[11]=[long]$meta[4]
   $foe[21]=17
   $base=@('1','125',($ally -join ' '),'-','-','-','-','-',($foe -join ' '),'0 -1',$location)
   $wild=[string[]]($base+@('wild-encounter',$active))
   $p.UpdateTeam($wild,[uint32]125)
   $select=$t.GetMethod('SelectBattler',$f)
   $select.Invoke($p,@(6,$true))
   $ratio="1/$($unique.Count)"
   Assert-RouteProgress $ratio
   $bmp=[Drawing.Bitmap]::new($p.Width,$p.Height)
   try{
    $p.DrawToBitmap($bmp,$p.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$bmp.Save("$env:PRP_PREVIEW_DIR/$Locale-nds-route-$code.png")}
   }finally{$bmp.Dispose()}
   Send-RouteMouse MouseMove
   $grid=Get-PanelField routeGrid
   $hint=$grid.GetToolTip($p)
   if(!$hint.Contains($ratio) -or (Get-PanelField previewIndex) -ne 0){throw "$code sightings not first"}
   if($Locale -eq 'en' -and !$hint.Contains('Left-click')){throw "$code click instructions"}
   Send-RouteMouse MouseDown Left
   $page=Get-PanelField previewIndex
   if($page -ne (Get-PanelField previewObservedPages) -or !$page -or $grid.GetToolTip($p) -eq $hint){throw "$code encounter table"}
   Send-RouteMouse MouseWheel None -120
   if((Get-PanelField previewIndex) -ne (($page+1)%(Get-PanelField routeCards).Count) -or (Get-PanelField pick) -ne 6){throw "$code wheel"}
   Send-RouteMouse MouseWheel None 120
   Send-RouteMouse MouseDown Left
   if($grid.GetToolTip($p) -ne $hint){throw "$code return to sightings"}
   Send-RouteMouse MouseDown Left
   Send-RouteMouse MouseMove None 0 84
   if($grid.GetToolTip($p)){throw "$code lingering preview"}
   Send-RouteMouse MouseMove
   if($grid.GetToolTip($p) -ne $hint){throw "$code hover reset"}
   $t.GetMethod('OnMouseLeave',$f).Invoke($p,@([EventArgs]::Empty))
   if($grid.GetToolTip($p)){throw "$code mouse leave"}
   $pin=$t.GetMethod('TogglePin',$f)
   $pin.Invoke($p,@(6))
   Assert-RouteProgress ''
   $pin.Invoke($p,@(6))
   Assert-RouteProgress $ratio
   Set-PanelField showRoute $false
   Assert-RouteProgress ''
   Set-PanelField showRoute $true
   $select.Invoke($p,@(0,$true))
   Assert-RouteProgress ''
   $select.Invoke($p,@(6,$true))
   Send-RouteMouse MouseMove
   $p.UpdateTeam([string[]]($wild+'trainer-party 1 0'),[uint32]125)
   Assert-RouteProgress ''
   if($grid.GetToolTip($p)){throw "$code stale wild preview in trainer battle"}
   $p.UpdateTeam([string[]]($base+'wild-encounter'),[uint32]125)
   Assert-RouteProgress ''
   if($gen -eq 5){
    $p.UpdateTeam([string[]]($base+@('wild-encounter','active5 6 456')),[uint32]125)
    Assert-RouteProgress ''
   }
   $p.UpdateTeam([string[]]($base+$active),[uint32]125)
   Assert-RouteProgress ''
   $wild[8]=((New-RouteMember $unique[1] 456) -join ' ')
   $p.UpdateTeam($wild,[uint32]125)
   $select.Invoke($p,@(6,$true))
   Assert-RouteProgress "2/$($unique.Count)"
   $wild[10]='location 65535'
   $p.UpdateTeam($wild,[uint32]125)
   Assert-RouteProgress ''
   $base[8]='-'
   $base[9]='-1 -1'
   $base[2]=$ally[0..30] -join ' '
   $p.UpdateTeam([string[]]$base,[uint32]125)
   $select.Invoke($p,@(0,$true))
   if($t.GetMethod('Hit',$f).Invoke($p,@(35,219)) -ne 56){throw "$code missing route overview"}
   Send-RouteMouse MouseMove None 0 35 219
   if($Locale -eq 'en' -and !$grid.GetToolTip($p).Contains('Right-click')){throw "$code footer click instructions"}
   Send-RouteMouse MouseDown Right 0 35 219
   if((Get-PanelField previewIndex) -lt (Get-PanelField previewObservedPages)){throw "$code footer toggle"}
  }finally{$p.Dispose()}
 }
 Write-Output "NDS battle sightings, encounter table and route overview ($Locale) OK"
}finally{
 [IO.Directory]::Delete($tmp,$true)
}
