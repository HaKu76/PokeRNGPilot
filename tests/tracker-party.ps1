param([ValidateSet('zh','en')][string]$Locale='zh')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$static=[Reflection.BindingFlags]'Static,NonPublic,Public'
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('prp-party-'+[guid]::NewGuid())
[void][IO.Directory]::CreateDirectory($tmp)
# Pilot caches the nature names at type initialization.
$a.GetType('UI').GetField('English',$static).SetValue($null,($Locale -eq 'en'))
$a.GetType('Pilot').GetField('root',$static).SetValue($null,$tmp)
function Get-PanelField($name){return ,$t.GetField($name,$f).GetValue($p)}
function Set-PanelField($name,$value){$t.GetField($name,$f).SetValue($p,$value)}
function Get-PanelProperty($name){return ,$t.GetProperty($name,$f).GetValue($p,$null)}
function Test-PartyView($name){
 $bitmap=New-Object Drawing.Bitmap $p.Width,$p.Height
 try{
  $p.DrawToBitmap($bitmap,$p.ClientRectangle)
  if($env:PRP_PREVIEW_DIR -and $name -and $code -eq 'BPRJ'){
   $bitmap.Save("$env:PRP_PREVIEW_DIR/$Locale-$name.png")
  }
 }finally{$bitmap.Dispose()}
}
try{
 foreach($code in 'AXVJ','AXPJ','BPEJ','BPRJ','BPGJ','ADAJ','APAJ','CPUJ','IPKJ','IPGJ','IRAJ','IRBJ','IREJ','IRDJ'){
  $p=[Activator]::CreateInstance($t,@($code))
  try{
   Set-PanelField recordRoot (Join-Path $tmp $code)
   if(Get-PanelProperty GbaTracker){
    if(!(Get-PanelField showEggData)){throw "$code Egg default"}
    $load=$t.GetMethod('LoadOptions',$f)
    $load.Invoke($p,(,[string[]]@('showEggData=0')))
    if(!(Get-PanelField showEggData)){throw "$code legacy Egg default"}
    Set-PanelField showEggData $false
    $saved=$t.GetMethod('ExportOptions',$f).Invoke($p,@())
    Set-PanelField showEggData $true
    $load.Invoke($p,(,$saved))
    if(Get-PanelField showEggData){throw "$code Egg opt-out"}
   }
   Set-PanelField followEnemy $true
   Set-PanelField showEggData $false
   Set-PanelField iconSet 0
   $p.Size=New-Object Drawing.Size 300,336
   $one='1 124 5 0 20 10 10 10 10 10 20 0 1 15 0 0 0 0 0 0'
   $two='4 127 5 0 20 10 10 10 10 10 20 0 1 15 0 0 0 0 0 0'
   $foe='7 135 30 0 20 10 10 10 10 10 20 0 1 15 0 0 0 0 0 0'
   $rows=[string[]]@('','125',$one,$two,'-','-','-','-','-','-1 -1','egg-slots 1')
   if(Get-PanelProperty NdsRows){
    $rows[2]=$one.Replace('20 0 1 15','0 0 1 15')
    $p.UpdateTeam($rows,$null)
    if((Get-PanelField pick) -ne 1 -or (Get-PanelField partyEggs) -ne 0){throw "$code healthy lead"}
    $t.GetMethod('SelectBattler',$f).Invoke($p,@(0,$true))
    $rows[3]=$two.Replace('20 0 1 15','19 0 1 15')
    $p.UpdateTeam($rows,$null)
    if((Get-PanelField pick) -ne 0){throw "$code manually selected fainted member"}
    $rows[2]=$one
    $rows[8]=$foe
    $rows[9]='0 -1'
    $p.UpdateTeam($rows,$null)
    if((Get-PanelField pick) -ne 6){throw "$code follow opponent"}
    $rows[2]=$one.Replace('20 0 1 15','0 0 1 15')
    $rows[8]='-'
    $rows[9]='-1 -1'
    $p.UpdateTeam($rows,$null)
    if((Get-PanelField pick) -ne 1){throw "$code stale active member after battle"}
    $rows[2]='-'
    $p.UpdateTeam($rows,$null)
    if((Get-PanelField pick) -ne 1){throw "$code empty slot"}
    continue
   }
   $p.UpdateTeam($rows,$null)
   if((Get-PanelField pick) -ne 1 -or (Get-PanelProperty FirstAlly) -ne 1 -or (Get-PanelField history).Count -ne 1){throw "$code Egg lead"}
   if($t.GetMethod('HitBody',$f).Invoke($p,@(12,10)) -ne -1){throw "$code hidden Egg tab"}
   $rect=$t.GetMethod('PartyCard',$f).Invoke($p,@(0))
   $pageType=$t.GetField('page',$f).FieldType
   Set-PanelField page ([Enum]::Parse($pageType,'Party'))
   foreach($style in 0..7){
    Set-PanelField iconSet $style
    if($t.GetMethod('HitBody',$f).Invoke($p,@(($rect.X+8),($rect.Y+20))) -ne -1){throw "$code Egg card"}
    Test-PartyView "egg-$style"
   }
   Set-PanelField page ([Enum]::Parse($pageType,'Home'))
   Set-PanelField showEggData $true
   $t.GetMethod('RefreshOptions',$f).Invoke($p,@())
   $t.GetMethod('SelectBattler',$f).Invoke($p,@(0,$true))
   if((Get-PanelProperty ViewedMember)[1] -ne 124 -or (Get-PanelProperty FirstAlly) -ne 1){throw "$code Egg details"}
   Test-PartyView 'egg-detail'
   $rows[2]=$one.Replace('124','125')
   $p.UpdateTeam($rows,$null)
   if((Get-PanelField history).Count -ne 1 -or (Get-PanelProperty ViewedMember)[1] -ne 125){throw "$code Egg data leakage"}
   if($t.GetMethod('ExportOptions',$f).Invoke($p,@()) -notcontains 'showEggData=1'){throw "$code Egg option"}
   Set-PanelField showEggData $false
   $t.GetMethod('RefreshOptions',$f).Invoke($p,@())
   if((Get-PanelField pick) -ne 1){throw "$code hide Egg"}
   $rows[10]='egg-slots 0'
   $p.UpdateTeam($rows,$null)
   if((Get-PanelField history).Count -ne 2 -or (Get-PanelProperty FirstAlly) -ne 0){throw "$code hatch"}
   $rows[8]=$foe
   $rows[9]='0 -1'
   $rows[10]='ghost-foe 30'
   $p.UpdateTeam($rows,$null)
   if($code -in 'BPRJ','BPGJ'){
    if(!(Get-PanelProperty ViewingGhost) -or (Get-PanelProperty ViewedMember) -or (Get-PanelField history).Count -ne 2){throw "$code hidden ghost"}
    if($t.GetMethod('HitBody',$f).Invoke($p,@(210,11)) -ne 6 -or $t.GetMethod('HitBody',$f).Invoke($p,@(100,146)) -ne -1){throw "$code ghost input"}
    foreach($style in 0..7){
     Set-PanelField iconSet $style
     Test-PartyView "ghost-$style"
    }
    $rows[10]='ghost-foe 31'
    $p.UpdateTeam($rows,$null)
    if((Get-PanelProperty GhostCaption) -notlike '*Lv.31' -or !(Get-PanelProperty ViewingGhost)){throw "$code ghost level change"}
    $t.GetMethod('CycleView',$f).Invoke($p,@())
    if((Get-PanelField pick) -ne 0){throw "$code ghost to party"}
    $dynamic=Get-PanelField variablePower
    $ghostUser=Get-PanelProperty ViewedMember
    foreach($case in @(@($true,'0'),@($false,'WT'))){
     Set-PanelField variablePower $case[0]
     $shown=$t.GetMethod('MovePower',$f).Invoke($p,@(67,$ghostUser.PSObject.BaseObject,0,'0'))
     if($shown -cne $case[1]){throw "$code ghost weight $shown"}
    }
    Set-PanelField variablePower $dynamic
    $t.GetMethod('CycleView',$f).Invoke($p,@())
    if(!(Get-PanelProperty ViewingGhost)){throw "$code party to ghost"}
    $rows[10]='egg-slots 0'
    $p.UpdateTeam($rows,$null)
   }
   if((Get-PanelProperty ViewingGhost) -or (Get-PanelProperty ViewedMember)[1] -ne 135 -or (Get-PanelField history).Count -ne 3){throw "$code visible foe"}
   $rows[9]='invalid'
   $rows[10]='egg-slots 3'
   $p.UpdateTeam($rows,$null)
   if((Get-PanelField partyEggs) -or (Get-PanelProperty ViewedMember)){throw "$code invalid snapshot"}
  }finally{$p.Dispose()}
 }
 Write-Output "Party selection, Eggs and ghosts ($Locale) OK"
}finally{
 [IO.Directory]::Delete($tmp,$true)
}
