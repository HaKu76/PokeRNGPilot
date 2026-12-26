param([ValidateSet('zh','en','both')][string]$Locale='both')
$ErrorActionPreference='Stop'
if($Locale -eq 'both'){
 & powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File $PSCommandPath -Locale en
 if($LASTEXITCODE){throw 'English form regression'}
 $Locale='zh'
}
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$static=[Reflection.BindingFlags]'Static,NonPublic,Public'
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('prp-forms-'+[guid]::NewGuid())
[void][IO.Directory]::CreateDirectory($tmp)
# Pilot caches the nature names at type initialization.
$a.GetType('UI').GetField('English',$static).SetValue($null,($Locale -eq 'en'))
$a.GetType('Pilot').GetField('root',$static).SetValue($null,$tmp)
function Get-FormField($name){return ,$t.GetField($name,$f).GetValue($panel)}
function Set-FormField($name,$value){$t.GetField($name,$f).SetValue($panel,$value)}
function Get-MemberValue($name,[long[]]$row){return ,$t.GetMethod($name,$f).Invoke($panel,(,$row.PSObject.BaseObject))}
function Save-FormPreview($name){
 if(!$env:PRP_PREVIEW_DIR){return}
 $bitmap=New-Object Drawing.Bitmap $panel.Width,$panel.Height
 try{
  $panel.DrawToBitmap($bitmap,$panel.ClientRectangle)
  $bitmap.Save("$env:PRP_PREVIEW_DIR/$Locale-form-$name.png")
 }finally{$bitmap.Dispose()}
}
$natures=$a.GetType('Pilot').GetField('natures',$static).GetValue($null)
if(($natures[0] -eq 'Hardy') -ne ($Locale -eq 'en')){throw 'Wrong language in nature labels'}
$sets=@{412=3;421=2;422=2;423=2;585=4;586=4;521=2;592=2;593=2}
$names=@{}
Get-Content -Encoding UTF8 "work/ref-PokeFinder_CHN/Core/Resources/i18n/$Locale/forms_$Locale.txt" |ForEach-Object {
 $v=$_.Split(',')
 $names["$($v[0])-$($v[1])"]=$v[2]
}
try{
 foreach($code in 'ADAJ','APAJ','CPUJ','IPKJ','IPGJ','IRAJ','IRBJ','IREJ','IRDJ'){
  $panel=[Activator]::CreateInstance($t,@($code))
  $image=New-Object Drawing.Bitmap 32,32
  $g=[Drawing.Graphics]::FromImage($image)
  try{
   Set-FormField recordRoot (Join-Path $tmp $code)
   Set-FormField allowPin $true
   Set-FormField followEnemy $true
   $panel.CreateControl()
   if(((Get-FormField typeNames)[0] -eq 'Normal') -ne ($Locale -eq 'en')){throw 'Wrong language in type labels'}
   $gen5=$code.StartsWith('IR')
   $looks=Get-FormField appearanceNames
   $expected=if($gen5){9}else{5}
   if($looks.Count -ne $expected){throw "Appearance groups $code $($looks.Count)"}
   $stats=Get-FormField formStats
   $art=$t.GetMethod('DrawNdsForm',$f)
   $keys=@($stats.Keys)
   foreach($id in $looks.Keys){
    $count=if($id -eq 351){4}else{$sets[$id]}
    if(!$count -or $looks[$id].Length -ne $count){throw "Appearance count $code $id"}
    $row=New-Object long[] 34
    $row[0]=$id
    $row[1]=255
    $base=(Get-MemberValue MemberData $row) -join ','
    for($i=0;$i -lt $count;$i++){
     if($id -in 521,592,593){
      $row[1]=if($i){1}else{255}
      $row[33]=1-$i
     }else{
      $row[33]=$i
      if($looks[$id][$i] -cne $names["$id-$i"]){throw "PF name $code $id $i"}
     }
     $expectedKey=if($i){$id*32+$i}else{0}
     if((Get-MemberValue PortraitKey $row) -ne $expectedKey -or (Get-MemberValue FormKey $row) -ne 0 -or
       ((Get-MemberValue MemberData $row) -join ',') -ne $base -or (Get-MemberValue LearnKey $row) -ne $id){
      throw "Cosmetic form changed stats $code $id $i"
     }
     if($i){$keys+=$expectedKey}
    }
    $row[1]=255
    $row[33]=31
    if((Get-MemberValue PortraitKey $row) -ne 0){throw "Invalid form $code $id"}
   }
   foreach($key in $stats.Keys){
    $id=[int][Math]::Floor($key/32)
    if((Get-FormField formNames)[$key] -cne $names["$id-$($key%32)"]){throw "Stat form name $code $key"}
   }
   foreach($style in 0..6){
    Set-FormField iconSet $style
    foreach($key in $keys){
     foreach($shiny in $false,$true){
      if(!$art.Invoke($panel,@($g,[int]$key,0,0,32,$shiny))){throw "Missing image $code $style $key $shiny"}
     }
    }
   }
   $id=if($gen5){585}else{412}
   $last=$looks[$id].Length-1
   $row=New-Object long[] 34
   $row[0]=$id;$row[1]=132;$row[2]=12;$row[4]=24;$row[10]=20;$row[33]=$last
   $rows=[string[]]@('','125',($row -join ' '),'-','-','-','-','-',($row -join ' '),'0 0')
   Set-FormField iconSet 1
   $panel.UpdateTeam($rows,$null)
   $t.GetMethod('TogglePin',$f).Invoke($panel,@(6))
   $row[33]=0
   $rows[8]=$row -join ' '
   $panel.UpdateTeam($rows,$null)
   $pinned=Get-FormField pinnedFoe
   if(!$pinned -or (Get-MemberValue PortraitKey $pinned) -ne ($id*32+$last)){throw "Pinned form $code"}
   if(!$t.GetMethod('TabCaption',$f).Invoke($panel,@(6)).Contains($looks[$id][$last])){throw "Form tooltip $code"}
   foreach($width in 300,328,355){
    $panel.Width=$width
    if($code -eq 'IRBJ'){Save-FormPreview "home-$width"}
    $t.GetMethod('OpenMemberDex',$f).Invoke($panel,(,$pinned.PSObject.BaseObject))
    $hostPanel=Get-FormField dexPanel
    try{
     $portrait=$hostPanel.Controls.Find('DexPortrait',$true)[0]
     if(!$portrait.AccessibleName.EndsWith($looks[$id][$last])){throw "Member to dex $code"}
     if($code -in 'IRBJ','CPUJ'){Save-FormPreview "$id-$width"}
     $right=0
     for($i=0;$i -le $last;$i++){
      $button=$hostPanel.Controls.Find("DexAppearance$i",$true)[0]
      if(!$button -or $button.Left -lt $right -or $button.Top -lt $portrait.Bottom -or
         $button.Right -gt $button.Parent.ClientSize.Width -or
         [Windows.Forms.TextRenderer]::MeasureText($button.Text,$button.Font).Width -gt $button.Width){
       throw "Appearance layout $code $width $i"
      }
      $right=$button.Right
      $button.PerformClick()
      if(!$portrait.AccessibleName.EndsWith($looks[$id][$i])){throw "Form preview $code $i"}
     }
     $hostPanel.Controls.Find('DexAppearance1',$true)[0].PerformClick()
     $back=Get-FormField dexBack
     $hostPanel.Controls.Find('DexDefenses',$true)[0].PerformClick()
     $back.Invoke()
     if(!$hostPanel.Controls.Find('DexPortrait',$true)[0].AccessibleName.EndsWith($looks[$id][1])){throw "Back to form $code"}
    }finally{$hostPanel.Dispose()}
   }
  }finally{$g.Dispose();$image.Dispose();$panel.Dispose()}
 }
 foreach($code in 'EKJJ','EK2J','ECRJ','ECLJ','BNDJ','BNEJ','A2AJ','A2BJ'){
  $panel=[Activator]::CreateInstance($t,@($code))
  try{
   Set-FormField recordRoot (Join-Path $tmp $code)
   if((Get-FormField appearanceNames).Count){throw "Unexpected NDS cosmetic forms $code"}
   foreach($key in $stats.Keys){
    $id=[int][Math]::Floor($key/32)
    if((Get-FormField formNames)[$key] -cne $names["$id-$($key%32)"]){throw "Shared form label $code $key"}
   }
  }finally{$panel.Dispose()}
 }
 Write-Output "NDS appearance, stat forms, portraits, navigation and shared 3DS labels ($Locale) OK"
}finally{
 [IO.Directory]::Delete($tmp,$true)
}
