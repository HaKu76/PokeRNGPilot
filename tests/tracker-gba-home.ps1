param([ValidateSet('zh','en')][string]$Locale='zh')
$ErrorActionPreference='Stop'
# UI.English and the localized labels are cached for the life of a process.
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$assembly=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$assembly.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$static=[Reflection.BindingFlags]'Static,NonPublic,Public'
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('prp-gba-home-'+[guid]::NewGuid())
[void][IO.Directory]::CreateDirectory($tmp)
function Get-HomeField($name){return ,$t.GetField($name,$f).GetValue($panel)}
function Set-HomeField($name,$value){$t.GetField($name,$f).SetValue($panel,$value)}
function Test-HomeInk($color,$left,$top,$right,$bottom){
 for($x=$left;$x -lt $right;$x++){
  for($y=$top;$y -lt $bottom;$y++){
   if($image.GetPixel($x,$y).ToArgb() -eq $color.ToArgb()){return $true}
  }
 }
 return $false
}
try{
 $english=$Locale -eq 'en'
 $assembly.GetType('UI').GetField('English',$static).SetValue($null,$english)
 $assembly.GetType('Pilot').GetField('root',$static).SetValue($null,$tmp)
 $edge=$t.GetMethod('MoveHistoryEdge',$static).Invoke($null,@($english))
 $progress=$t.GetProperty('MoveProgressEdge',$f)
 $ink=$t.GetMethod('HpInk',$f)
 $hit=$t.GetMethod('Hit',$f)
 $record=$t.GetMethod('TrackSpeciesMoves',$f)
 foreach($code in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ','GC6J','CPUJ','IPKJ','IRBJ','EKJJ'){
  $panel=[Activator]::CreateInstance($t,@($code))
  try{
   Set-HomeField recordRoot (Join-Path $tmp $code)
   Set-HomeField mask (-1)
   Set-HomeField lead 0
   Set-HomeField pick 0
   $team=Get-HomeField slots
   $team[0]=[long[]](1,123,10,0,100,10,10,10,10,10,50,0,33,30,45,30,0,0,0,0)
   $team[6]=[long[]](19,456,10,0,100,10,10,10,10,10,50,0,33,30,45,30,1,30,52,20)
   if($code -in 'CPUJ','IPKJ','IRBJ'){
    $names=Get-HomeField species
    $priorName=$names[0]
    $team[6]=$null
    Set-HomeField mask 255
    Set-HomeField badgeStyle 0
    try{
     $names[0]=if($english){'Feraligatr Long Name Regression'}else{([string][char]0x5999)*18}
     Set-HomeField badgeRegion 0
     foreach($layout in 2,3,4){
      Set-HomeField badgeLayout $layout
      foreach($w in 300,328,355){
       $panel.Size=[Drawing.Size]::new($w,234)
       $body=$t.GetMethod('BadgeBody',$f).Invoke($panel,(,$null))
       if($body.Width -ge $w){throw "Missing rail $code"}
       $image=[Drawing.Bitmap]::new($w,234)
       $plain=[Drawing.Bitmap]::new($w,234)
       try{
        Set-HomeField displayGender $false
        $panel.DrawToBitmap($plain,$panel.ClientRectangle)
        Set-HomeField displayGender $true
        $panel.DrawToBitmap($image,$panel.ClientRectangle)
        if($env:PRP_PREVIEW_DIR){$image.Save("$env:PRP_PREVIEW_DIR/$Locale-rail-$code-$layout-$w.png")}
        $nameX=$body.Left+[int](72*$body.Width/$w)
        $nameMove=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,$nameX,43,0)
        $t.GetMethod('OnMouseMove',$f).Invoke($panel,@($nameMove))
        if(!(Get-HomeField tip).GetToolTip($panel).Contains($names[0])){throw "Full name hover $code $w $layout"}
        $longName=$names[0]
        try{
         $names[0]='New name'
         $t.GetMethod('RefreshMemberHover',$f).Invoke($panel,@())
         if(!(Get-HomeField tip).GetToolTip($panel).Contains('New name')){throw "Stale name $code $w $layout"}
        }finally{$names[0]=$longName}
        $t.GetMethod('OnMouseLeave',$f).Invoke($panel,@([EventArgs]::Empty))
        if((Get-HomeField tip).GetToolTip($panel)){throw "Stale hover after leave $code"}
        $diff=0
        for($x=$body.Left;$x -lt $body.Right;$x++){
         for($y=35;$y -lt 85;$y++){
          if($image.GetPixel($x,$y).ToArgb() -eq $plain.GetPixel($x,$y).ToArgb()){continue}
          if($x -gt $body.Left+60*$body.Width/$w -or $y -lt 65){throw "Name or gear displaced by gender $code $w $layout"}
          $diff++
         }
        }
        if($diff -lt 5){throw "Missing portrait gender $code $w $layout"}
        # A final evolution has no badge. The level prefix must be the
        # same at level 10 and 11, even with the narrowest badge rail.
        try{
         $team[0][0]=3
         $panel.DrawToBitmap($plain,$panel.ClientRectangle)
         if($env:PRP_PREVIEW_DIR){$plain.Save("$env:PRP_PREVIEW_DIR/$Locale-final-$code-$layout-$w.png")}
         $team[0][2]=11
         $panel.DrawToBitmap($image,$panel.ClientRectangle)
         $first=$body.Left+[int](63*$body.Width/$w)
         $changed=0
         for($x=$first;$x -lt $first+35;$x++){
          for($y=53;$y -lt 64;$y++){
           if($image.GetPixel($x,$y).ToArgb() -eq $plain.GetPixel($x,$y).ToArgb()){continue}
           if($x -lt $first+15){throw "Missing level prefix $code $w $layout"}
           $changed++
          }
         }
         if(!$changed){throw "Missing level digits $code $w $layout"}
        }finally{$team[0][0]=1;$team[0][2]=10}
       }finally{$image.Dispose();$plain.Dispose()}
      }
     }
    }finally{$names[0]=$priorName}
   }
   if($code -notmatch '^(AX|BP)'){
    if($ink.Invoke($panel,(,$team[0])) -ne 'FFFFFF' -or $progress.GetValue($panel) -ne $edge){throw "$code changed outside GBA"}
    continue
   }
   $colors=Get-HomeField palette
   $colors['FFFFFF']=[Drawing.Color]::FromArgb(23,191,223)
   $colors['FFE464']=[Drawing.Color]::FromArgb(241,127,34)
   $colors['FF6161']=[Drawing.Color]::FromArgb(255,91,126)
   $panel.Size=[Drawing.Size]::new(300,234)
   $image=[Drawing.Bitmap]::new($panel.Width,$panel.Height)
   try{
    foreach($case in @(@(20,100,'FF6161'),@(21,100,'FFE464'),@(50,100,'FFE464'),@(51,100,'FFFFFF'),@(10,21,'FFE464'),@(11,21,'FFFFFF'))){
     $team[0][10]=$case[0];$team[0][4]=$case[1]
     $panel.DrawToBitmap($image,$panel.ClientRectangle)
     if(!(Test-HomeInk $colors[$case[2]] 63 52 130 65)){throw "$code HP threshold $case"}
    }
    # Long names keep the same text area with gender on or off. A short name
    # keeps its symbol inline. The lower corner stays clear of the type bars.
    Set-HomeField displayGender $true
    Set-HomeField showNickname $true
    $names=Get-HomeField nicknames
    $names[0]='AB'
    $panel.DrawToBitmap($image,$panel.ClientRectangle)
    if(!(Test-HomeInk $colors['FFFFFF'] 80 41 97 49) -or (Test-HomeInk $colors['FFFFFF'] 46 68 58 80)){throw "$code inline gender"}
    $names[0]=if($english){'W'*16}else{([string][char]0x706b)*9}
    foreach($personality in 123,1){
     $team[0][1]=$personality
     $panel.DrawToBitmap($image,$panel.ClientRectangle)
     if(!(Test-HomeInk $colors['FFFFFF'] 46 68 58 80) -or $hit.Invoke($panel,@(51,73)) -ne 20){throw "$code portrait gender $personality"}
     $withGender=$image.Clone()
     try{
      Set-HomeField displayGender $false
      $panel.DrawToBitmap($image,$panel.ClientRectangle)
      for($x=63;$x -lt 161;$x++){
       for($y=37;$y -lt 51;$y++){
        if($image.GetPixel($x,$y).ToArgb() -ne $withGender.GetPixel($x,$y).ToArgb()){throw "$code shortened name $x $y"}
       }
      }
     }finally{$withGender.Dispose();Set-HomeField displayGender $true}
    }
    Set-HomeField pick 6
    if($ink.Invoke($panel,(,$team[6])) -ne 'FFFFFF'){throw "$code opponent HP threshold"}
    Set-HomeField trackedFoeMoves $true
    $record.Invoke($panel,@($team[6].PSObject.BaseObject,15))
    if($progress.GetValue($panel) -ne $edge){throw "$code marker with four moves"}
    $another=$team[6].Clone()
    $another[1]++;$another[12]=85
    $record.Invoke($panel,@($another.PSObject.BaseObject,1))
    $marked=$progress.GetValue($panel)
    if($marked -le $edge -or $hit.Invoke($panel,@(($marked-1),140)) -ne 26 -or $hit.Invoke($panel,@($marked,140)) -ne 51){throw "$code marked header hit bounds"}
    $panel.DrawToBitmap($image,$panel.ClientRectangle)
    if(!(Test-HomeInk $colors['FFE464'] ($marked-11) 135 $marked 149)){throw "$code missing marker"}
    $click=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,($marked-7),140,0)
    $t.GetMethod('OnMouseDown',$f).Invoke($panel,@($click))
    if((Get-HomeField page).ToString() -ne 'History' -or $t.GetMethod('HistoryRows',$f).Invoke($panel,@()).Count -ne 5){throw "$code marker history"}
    $t.GetMethod('BackPanel',$f).Invoke($panel,@())
    Set-HomeField trackedFoeMoves $false
    if($progress.GetValue($panel) -ne $edge){throw "$code direct history"}
    Set-HomeField trackedFoeMoves $true
    Set-HomeField pick 0
    if($progress.GetValue($panel) -ne $edge){throw "$code marker on party member"}
    Set-HomeField mask 0
    Set-HomeField badgeLayout 2
    Set-HomeField badgeStyle 0
    $panel.DrawToBitmap($image,$panel.ClientRectangle)
    if(!(Test-HomeInk $colors['FFFFFF'] 60 68 74 80)){throw "$code gender with badge rail"}
   }finally{$image.Dispose()}
  }finally{$panel.Dispose()}
 }
 Write-Output "GBA home HP, move history and GBA/NDS badge rail labels ($Locale) OK"
}finally{
 if([IO.Path]::GetDirectoryName($tmp) -eq [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') -and [IO.Path]::GetFileName($tmp) -like 'prp-gba-home-*'){
  [IO.Directory]::Delete($tmp,$true)
 }
}
