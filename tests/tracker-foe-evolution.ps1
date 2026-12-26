param([ValidateSet('zh','en','both')][string]$Locale='both')
$ErrorActionPreference='Stop'
if($Locale -eq 'both'){
 & powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File $PSCommandPath -Locale en
 if($LASTEXITCODE){throw 'English foe evolution regression'}
 $Locale='zh'
}
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$static=[Reflection.BindingFlags]'Static,NonPublic,Public'
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('prp-foe-evo-'+[guid]::NewGuid())
$a.GetType('UI').GetField('English',$static).SetValue($null,($Locale -eq 'en'))
$a.GetType('Pilot').GetField('root',$static).SetValue($null,$tmp)
function Get-PanelField($name){return ,$t.GetField($name,$f).GetValue($p)}
function Set-PanelField($name,$value){$t.GetField($name,$f).SetValue($p,$value)}
function Get-FoeBadge {
 $mon=$t.GetProperty('ViewedMember',$f).GetValue($p,$null)
 return $t.GetMethod('NdsFoeEvolutionBadge',$f).Invoke($p,@([int]$mon[0],$mon.PSObject.BaseObject))
}
function Get-LevelHint {return $t.GetMethod('LevelTooltip',$f).Invoke($p,@())}
function Test-LevelClick([int]$id,[string]$condition){
 $tap=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,78,58,0)
 $t.GetMethod('OnMouseDown',$f).Invoke($p,@($tap))
 $dex=Get-PanelField dexPanel
 if(!$dex){throw "Evolution entry $code $id"}
 try{
  $body=$dex.Controls | Where-Object {$_ -is [Windows.Forms.Panel]} | Select-Object -First 1
  if(!$dex.Controls.Find('DexTitle',$true)[0].Text.StartsWith(('#{0:D3}' -f $id)) -or
     $body.AutoScrollPosition.Y -ge 0 -or !($body.Controls | Where-Object {$_.Text.Contains($condition)})){
   throw "Wrong evolution page $code $id"
  }
 }finally{$dex.Dispose()}
}
foreach($code in 'ADAJ','CPUJ','IPKJ','IRBJ','IREJ'){
 $p=[Activator]::CreateInstance($t,@($code))
 try{
  Set-PanelField recordRoot (Join-Path $tmp $code)
  Set-PanelField mask (-1)
  Set-PanelField showExperience $true
  Set-PanelField allowPin $true
  $slots=Get-PanelField slots
  $slots[0]=[long[]]@(223,100,10,0,30,10,10,10,10,10,30,55,1,30,0,0,0,0,0,0)
  # A short battle row has no party experience or friendship fields.
  $slots[6]=[long[]]@(4,123,15,0,40,12,12,12,12,12,35,66,10,20,0,0,0,0,0,0)
  Set-PanelField pick 6
  $p.CreateControl()
  $hit=$t.GetMethod('HitBody',$f)
  foreach($width in 300,364){
   $p.Width=$width
   if($hit.Invoke($p,@(78,58)) -ne 50 -or $hit.Invoke($p,@(78,50)) -ne 46 -or
      $hit.Invoke($p,@(($width-138),58)) -ne 53 -or $hit.Invoke($p,@(78,67)) -eq 50){
    throw "Level hit bounds $code $width"
   }
   if((Get-FoeBadge) -ne 'Lv.16' -or !(Get-LevelHint).Contains('Lv.16')){throw "Level rule $code"}
   $image=New-Object Drawing.Bitmap $p.Width,$p.Height
   try{
    $p.DrawToBitmap($image,$p.ClientRectangle)
    if($env:PRP_PREVIEW_DIR){$image.Save("$env:PRP_PREVIEW_DIR/foe-evolution-$code-$Locale-$width.png")}
   }finally{$image.Dispose()}
  }
  Test-LevelClick 4 'Lv.16'
  $slots[6]=[long[]]::new(32)
  $foe=$slots[6]
  $foe[0]=172;$foe[1]=102;$foe[2]=5;$foe[30]=233;$foe[31]=125
  if((Get-FoeBadge) -ne ([char]0x2665).ToString()+'220' -or !(Get-LevelHint).Contains('220') -or
     (Get-LevelHint).Contains('233') -or $t.GetMethod('ShowLevelBar',$f).Invoke($p,@(6,50))){
   throw "Foe friendship or experience leaked $code"
  }
  $foe[0]=25
  $stoneText=Get-LevelHint
  Set-PanelField stoneMask 511
  if((Get-LevelHint) -ne $stoneText -or !(Get-FoeBadge)){throw "Player stones affected opponent $code"}
  $foe[0]=458
  $partyText=Get-LevelHint
  $slots[0][0]=4
  if((Get-LevelHint) -ne $partyText){throw "Party evolution leaked $code"}
  $foe[0]=415;$foe[1]=255
  if((Get-FoeBadge) -ne [string][char]0x2014){throw "Male Combee $code"}
  $foe[1]=1
  if((Get-FoeBadge) -notmatch '21'){throw "Female Combee $code"}
  $foe[0]=265
  $names=Get-PanelField species
  foreach($digit in 4,5){
   $foe[1]=$digit -shl 16
   if((Get-FoeBadge) -ne $names[$(if($digit -eq 4){265}else{267})]){throw "Wurmple branch $code $digit"}
  }
  $foe[0]=172
  $t.GetMethod('TogglePin',$f).Invoke($p,@(6))
  $foe[0]=4
  if(!(Get-LevelHint).Contains('220')){throw "Pinned opponent $code"}
  Test-LevelClick 172 '220'
  $t.GetMethod('TogglePin',$f).Invoke($p,@(6))
  if((Get-FoeBadge) -ne 'Lv.16'){throw "Restored opponent $code"}
  Set-PanelField pick 0
  $slots[0]=[long[]]$foe.Clone()
  $slots[0][0]=172
  if(!(Get-LevelHint).Contains('233 / 220') -or !$t.GetMethod('ShowLevelBar',$f).Invoke($p,@(0,50))){
   throw "Party progress regression $code"
  }
  "Foe evolution $code $Locale OK"
 }finally{$p.Dispose()}
}
