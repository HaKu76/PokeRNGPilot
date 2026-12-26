param([ValidateSet('zh','en','both')][string]$Locale='both')
$ErrorActionPreference='Stop'
if($Locale -eq 'both'){
 & powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File $PSCommandPath -Locale en
 if($LASTEXITCODE){throw 'English move preview regression'}
 $Locale='zh'
}
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$static=[Reflection.BindingFlags]'Static,NonPublic,Public'
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('prp-move-'+[guid]::NewGuid())
[void][IO.Directory]::CreateDirectory($tmp)
# Pilot caches the nature names at type initialization.
$a.GetType('UI').GetField('English',$static).SetValue($null,($Locale -eq 'en'))
$a.GetType('Pilot').GetField('root',$static).SetValue($null,$tmp)
function Get-PanelField($name){return ,$t.GetField($name,$f).GetValue($p)}
function Set-PanelField($name,$value){$t.GetField($name,$f).SetValue($p,$value)}
function Set-MoveHover($row){
 $event=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::None,0,68,(157+16*$row),0)
 $t.GetMethod('OnMouseMove',$f).Invoke($p,@($event))
}
function Assert-MoveHeader($id,$type,$pp,$power,$accuracy){
 $actual=foreach($name in 'gridMove','gridType','gridPP','gridPower','gridAccuracy'){Get-PanelField $name}
 if(($actual -join ',') -ne (@($id,$type,$pp,$power,$accuracy) -join ',')){throw "$code header $actual expected $id $type $pp $power $accuracy"}
 $layout=$t.GetMethod('MoveGridLayout',$f)
 $size=$layout.Invoke($p,(,$null))
 if($size.Width -gt $p.Width -or $size.Height -lt 40){throw "$code layout $size"}
 $bmp=[Drawing.Bitmap]::new($size.Width,$size.Height)
 $g=[Drawing.Graphics]::FromImage($bmp)
 try{
  if($layout.Invoke($p,(,$g)) -ne $size){throw "$code measurement $size"}
  if($env:PRP_PREVIEW_DIR -and $code -eq 'IRBJ'){
   $bmp.Save("$env:PRP_PREVIEW_DIR/$Locale-move-$id-$type-$pp.png")
  }
 }finally{$g.Dispose();$bmp.Dispose()}
}
try{
 foreach($code in 'ADAJ','APAJ','CPUJ','IPKJ','IPGJ','IRAJ','IRBJ','IREJ','IRDJ'){
  $p=[Activator]::CreateInstance($t,@($code))
  try{
   Set-PanelField recordRoot (Join-Path $tmp $code)
   Set-PanelField showFirstFight $true
   Set-PanelField mask (-1)
   Set-PanelField lead 0
   Set-PanelField pick 0
   Set-PanelField variablePower $true
   $p.Size=New-Object Drawing.Size 300,234
   $team=Get-PanelField slots
   $team[0]=[long[]](4,123,30,0,100,50,50,50,50,50,100,0,311,7,87,8,237,9,362,6)
   $team[6]=[long[]](25,456,30,0,100,50,50,50,50,50,20,0,33,10,0,0,0,0,0,0)
   $refresh=$t.GetMethod('RefreshMoveHover',$f)
   Set-MoveHover 0
   Assert-MoveHeader 311 0 7 50 100
   Set-PanelField weatherElement 10
   $refresh.Invoke($p,@())
   Assert-MoveHeader 311 10 7 100 100
   # PP alone changes while both the move ID and the tooltip body stay the same.
   $body=Get-PanelField gridDescription
   $team[0][13]=6
   $refresh.Invoke($p,@())
   Assert-MoveHeader 311 10 6 100 100
   if((Get-PanelField gridDescription) -ne $body){throw "$code PP-only refresh"}
   Set-MoveHover 1
   Assert-MoveHeader 87 12 8 120 '-'
   Set-PanelField weatherElement 9
   $refresh.Invoke($p,@())
   Assert-MoveHeader 87 12 8 120 50
   Set-MoveHover 2
   Assert-MoveHeader 237 1 9 30 100
   Set-PanelField hiddenOwner $team[0]
   Set-PanelField hiddenPreview 9
   $refresh.Invoke($p,@())
   Assert-MoveHeader 237 9 9 30 100
   # A historical Hidden Power uses the template, never the current preview or PP.
   $t.GetMethod('SetMoveGrid',$f).Invoke($p,@(237,'History',-1))
   Assert-MoveHeader 237 18 15 'VAR' 100
   $team[7]=$team[6].Clone()
   $team[7][10]=100
   Set-MoveHover 3
   Assert-MoveHeader 362 10 6 '130/65' 100
   if((Get-PanelField gridDescription) -notmatch '(?s)130.*65'){throw "$code split power details"}
   $team[0][18]=0
   $refresh.Invoke($p,@())
   if((Get-PanelField gridMove) -or (Get-PanelField moveGrid).GetToolTip($p)){throw "$code stale tooltip"}

   $factor=$t.GetMethod('MoveFactor',$f)
   $scales=$t.GetMethod('UsesTypeMultiplier',$f)
   $gen5=(Get-PanelField generation) -eq 5
   # Struggle vs Ghost, Beat Up vs Psychic, Future Sight vs Dark, Doom Desire vs Rock.
   foreach($case in @(@(165,0,7,1),@(251,16,13,2),@(248,13,16,0),@(353,8,5,2),@(69,1,7,0))){
    $id=$case[0]
    $typed=$gen5 -and $id -notin 165,69
    $expected=if($typed -or $id -eq 69){$case[3]}else{1}
    $meta=[int[]]@(1,0,$case[2],$case[2])
    $value=$factor.Invoke($p,@($id,$case[1],0,$team[6].PSObject.BaseObject,$meta.PSObject.BaseObject))
    if($value -ne $expected -or $scales.Invoke($p,@($id)) -ne $typed){throw "$code matchup $id $value"}
   }
  }finally{$p.Dispose()}
 }
 Write-Output "NDS live and historical move previews, typeless matchups ($Locale) OK"
}finally{
 [IO.Directory]::Delete($tmp,$true)
}
