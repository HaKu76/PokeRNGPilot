param([ValidateSet('zh','en','both')][string]$Locale='both')
$ErrorActionPreference='Stop'
if($Locale -eq 'both'){
 & powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File $PSCommandPath -Locale en
 if($LASTEXITCODE){throw 'English visit regression'}
 $Locale='zh'
}
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$static=[Reflection.BindingFlags]'Static,NonPublic,Public'
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('prp-visits-'+[guid]::NewGuid())
[void][IO.Directory]::CreateDirectory($tmp)
$a.GetType('UI').GetField('English',$static).SetValue($null,($Locale -eq 'en'))
$a.GetType('Pilot').GetField('root',$static).SetValue($null,$tmp)
function Set-VisitField($field,$value){$t.GetField($field,$f).SetValue($p,$value)}
function Get-VisitField($field){return ,$t.GetField($field,$f).GetValue($p)}
function New-VisitMember([int]$species,[int]$personality,[int]$level,[int]$pp=34){
 $m=[long[]]::new(41-[int]$gba)
 $m[0]=$species;$m[1]=$personality;$m[2]=$level
 foreach($i in 4..10){$m[$i]=24}
 if(!$gba -and $species -eq 1){$m[11]=65}
 $m[12]=33;$m[13]=$pp;$m[20]=17
 foreach($i in 32..38){$m[$i]=6}
 return ($m -join ' ')
}
function New-VisitActive($slot,$personality){
 if($gba){return "active3 $slot $personality 11 3 0 0"}
 if($gen -eq 4){return "active4 $slot $personality 11 3 120"}
 return "active5 $slot $personality 11 3 120 65 17 0 0"
}
function Send-Visit([int]$personality,[int]$level,[int]$position=0,[string]$kind='W',[int]$pp=34,[int]$sid=10){
 $list=@('1',"$sid",$ally,'-','-','-','-','-','-','-1 -1')
 if($personality){
  $list[8]=New-VisitMember 1 $personality $level $pp
  $list[9]='0 -1'
  if($kind -ne 'gap'){$list+=New-VisitActive 6 $personality}
  if($gba){$list+=@("foe-slots $position -1","encounter3 $kind")}
 }
 $p.UpdateTeam([string[]]$list,$null)
}
function Test-Visits([int]$count,[int]$level,[string]$step){
 $v=(Get-VisitField visits)[1]
 if(!$v){throw "$code $step missing visit, rows $((Get-VisitField visits).Count), active $((Get-VisitField liveBattlers).Count)"}
 $total=$v.GetType().GetField("total",$f).GetValue($v)
 $last=$v.GetType().GetField("last",$f).GetValue($v)
 if($total -ne $count -or $last -ne $level){throw "$code $step expected $count / $level got $total / $last"}
}
function Get-VisitCaption{return ,$t.GetMethod('VisitText',$f).Invoke($p,@(6))}
function Invoke-VisitClick($x,$y){
 $e=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,$x,$y,0)
 $t.GetMethod('OnMouseDown',$f).Invoke($p,@($e))
}
function Save-VisitPreview($tag){
 $bitmap=[Drawing.Bitmap]::new($p.Width,$p.Height)
 try{
  $p.DrawToBitmap($bitmap,$p.ClientRectangle)
  if($env:PRP_PREVIEW_DIR -and $code -in 'CPUJ','IRBJ','BPEJ'){
   $bitmap.Save("$env:PRP_PREVIEW_DIR/$Locale-visits-$code-$tag-$($p.Width).png")
  }
 }finally{$bitmap.Dispose()}
}
try{
 foreach($code in 'AXVJ','AXPJ','BPEJ','BPGJ','BPRJ','ADAJ','APAJ','CPUJ','IPGJ','IPKJ','IRAJ','IRBJ','IRDJ','IREJ'){
  $p=[Activator]::CreateInstance($t,@($code))
  try{
   $dir=Join-Path $tmp $code
   Set-VisitField recordRoot $dir
   $gen=Get-VisitField generation
   $gba=$gen -eq 3
   Set-VisitField trackedFoeMoves $false
   Set-VisitField followEnemy $true
   Set-VisitField allowPin $true
   Set-VisitField showFirstFight $true
   Set-VisitField showItem $true
   Set-VisitField iconSet 0
   $ally=New-VisitMember 4 101 10
   $select=$t.GetMethod('SelectBattler',$f)
   $switch=$t.GetMethod('SwitchLog',$f)
   $hit=$t.GetMethod('Hit',$f)
   $p.Size=[Drawing.Size]::new(300,234)
   Send-Visit 111 14
   Send-Visit 111 14 0 W 33
   $select.Invoke($p,@(0,$true))
   $select.Invoke($p,@(6,$true))
   Test-Visits 1 0 'same fight'
   $first=Get-VisitCaption
   if($first[0] -notmatch '  1$' -or $first[1] -match '14'){throw "$code first sighting $first"}
   if($hit.Invoke($p,@(72,100)) -ne 47 -or $hit.Invoke($p,@(169,94)) -ne 620){throw "$code live item/ability overlap"}
   Invoke-VisitClick 169 94
   if($hit.Invoke($p,@(72,100)) -ne 620 -or (Get-VisitField trackedFoeMoves)){throw "$code switch to sightings"}
   $settings=$t.GetProperty('SettingsFile',$f).GetValue($p,$null)
   if(!([IO.File]::ReadAllLines($settings) -contains 'showVisits=1')){throw "$code visit preference"}
   Invoke-VisitClick 72 100
   if($hit.Invoke($p,@(72,100)) -ne 47){throw "$code restore ability"}
   Send-Visit 0 0
   Test-Visits 1 14 'battle ended'
   Send-Visit 222 8 0 T
   Test-Visits 2 14 'second encounter'
   Send-Visit 222 8 0 gap
   if($null -ne (Get-VisitCaption)){throw "$code unverified opponent"}
   Send-Visit 222 8 0 T
   Test-Visits 2 14 'restored after partial snapshot'
   if(!$gba){$t.GetMethod('TogglePin',$f).Invoke($p,@(6))}
   Send-Visit 0 0
   Send-Visit 333 9 0 T
   Test-Visits 3 8 'lower last level'
   if(!$gba){
    if((Get-VisitCaption)[1] -notmatch 'Lv\.14$'){throw "$code pinned data changed"}
    $t.GetMethod('TogglePin',$f).Invoke($p,@(6))
   }
   $select.Invoke($p,@(6,$true))
   $live=Get-VisitCaption
   $count=if($gba){2}else{3}
   if($live[0] -notmatch "  $count$" -or $live[1] -notmatch 'Lv\.8$'){throw "$code incorrect visits $live"}
   if(!$t.GetMethod('TabCaption',$f).Invoke($p,@(6)).Contains($live[1])){throw "$code tab tooltip"}
   $summary=(Get-VisitField visits)[1]
   if($gba -and $summary.GetType().GetField("wild",$f).GetValue($summary) -ne 1){throw "$code wild count"}
   foreach($width in 300,328,355){
    $p.Width=$width
    foreach($tracked in $true,$false){
     Set-VisitField showVisits $tracked
     Save-VisitPreview $tracked
     if($hit.Invoke($p,@(($width-130),94)) -ne 620){throw "$code $width missing switch"}
    }
   }
   Send-Visit 444 5 1 T
   if($gba){Test-Visits 4 8 'defer GBA level'}else{Test-Visits 4 9 'switch out'}
   Send-Visit 333 9 0 T
   if($gba){Test-Visits 4 8 'count each GBA position once'}else{Test-Visits 5 5 'NDS switch in again'}
   Send-Visit 0 0
   $expected=if($gba){4}else{5}
   $recent=if($gba){5}else{9}
   Test-Visits $expected $recent 'before export'
   $p.UpdateTeam([string[]]@('1','10',$ally,'-','-','-','-','-','-','-1 -1'),$null)
   $t.GetMethod('WriteMarks',$f).Invoke($p,@())
   $file="$dir/0000000A.tsv"
   $switch.Invoke($p,@('second'))
   if((Get-VisitField visits).Count){throw "$code visits leaked to another trainer"}
   $reader=$t.GetMethod('ReadRecords',$f)
   foreach($round in 1,2){$reader.Invoke($p,@($file,$true))}
   Test-Visits $expected $recent 'idempotent import'
   $switch.Invoke($p,@('0000000A'))
   Test-Visits $expected $recent 'reload'
   if(!$gba){
    $page=$t.GetMethod('TrackedSpeciesPage',$f).Invoke($p,@(1))
    try{
     if($page.Controls.Find('SpeciesVisits',$true)[0].Text -notmatch "  $expected$" -or $page.Controls.Find('SpeciesTitle',$true)[0].Text -notmatch "Lv. $recent$"){throw "$code history level/count"}
    }finally{$page.Dispose()}
   }
   # An older or malformed export cannot replace a known, later level.
   $mode=if($gba){'W'}else{'N'}
   $bad="$dir/mixed.tsv"
   $tab=[char]9
   $token=[guid]::NewGuid().ToString("N")
   $samples=@("S{0}$token{0}15{0}1{0}88{0}$mode" -f $tab)
   foreach($item in '0 42','1 101','66666 12','1 0'){
    $samples+=("S{0}{1}{0}20{0}{2}{0}$mode" -f $tab,[guid]::NewGuid().ToString("N"),$item.Replace(' ',[string]$tab))
   }
   [IO.File]::WriteAllLines($bad,[string[]]$samples)
   $reader.Invoke($p,@($bad,$true))
   Test-Visits ($expected+1) $recent 'invalid or older export'
   # Two opponents with identical data in different columns. A changed
   # left-hand column may not count the other one a second time.
   $same=New-VisitMember 1 700 22
   $pair=@('2','20',$ally,(New-VisitMember 7 202 23),'-','-','-','-',$same,'0 -1',"double 1 $same",(New-VisitActive 6 700),(New-VisitActive 7 700))
   if($gba){$pair+=@('foe-slots 0 1','encounter3 T')}
   $p.UpdateTeam([string[]]$pair,$null)
   Test-Visits 2 0 'same species in both columns'
   $pair[8]=New-VisitMember 1 711 23
   $pair[11]=New-VisitActive 6 711
   if($gba){$pair[13]='foe-slots 2 1'}
   $p.UpdateTeam([string[]]$pair,$null)
   if($gba){Test-Visits 3 0 'left switch'}else{Test-Visits 3 22 'left switch'}
   $pair[9]='0 -1 0'
   $p.UpdateTeam([string[]]$pair,$null)
   if((Get-VisitField visits)[1].GetType().GetField('total',$f).GetValue((Get-VisitField visits)[1]) -ne 3){throw "$code bag refresh counted twice"}
   if($gen -eq 5){
    $pair[8]=New-VisitMember 1 712 20
    $pair[11]='active5 6 712'
    $p.UpdateTeam([string[]]$pair,$null)
    Test-Visits 3 22 'disguise'
    if($null -ne (Get-VisitCaption)){throw "$code disguise shows private history"}
   }
  }finally{$p.Dispose()}
 }
 Write-Output "Species visits and prior level, switch, pin and import ($Locale) OK"
}finally{[IO.Directory]::Delete($tmp,$true)}
