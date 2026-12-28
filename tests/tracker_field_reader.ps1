param([string]$Folder)
$ErrorActionPreference='Stop'
[Environment]::CurrentDirectory="$PWD"
$type=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path).GetType('PartyReader')
$instance=[Reflection.BindingFlags]'NonPublic,Instance'
$locate=$type.GetMethod('LocateField5',$instance)
# An optional directory comes from tracker_field5.py --reader. Without
# local ROMs the synthetic panel checks below can still run independently.
$files=@(if($Folder){Get-ChildItem -LiteralPath $Folder -File -Filter '*.bin'})
if($Folder -and !$files.Count){throw 'No field overlays to verify'}
foreach($file in $files){
 $code,$base,$team,$expected,$wrapper=$file.BaseName.Split('_')
 $reader=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($type)
 $ram=New-Object byte[] 4194304
 [IO.File]::ReadAllBytes($file.FullName).CopyTo($ram,[int]$base)
 $params=@($ram.PSObject.BaseObject,[int]$team)
 if($locate.Invoke($reader,$params) -ne [int]$expected){throw "Field location $code"}
 $at=[int]$base+[int]$wrapper
 $ram[$at+0x88]=0
 if($locate.Invoke($reader,$params) -ne -1){throw "Stale field $code"}
 $ram[$at+0x88]=2
 [Array]::Copy($ram,$at,$ram,512,168)
 $ram[$at]=0
 if($locate.Invoke($reader,$params) -ne [int]$expected){throw "Reloaded field $code"}
 $ram[523]=255
 if($locate.Invoke($reader,$params) -ne -1){throw "Invalid field pointer $code"}
}
if($Folder){Write-Output "Compiled locator checks on ROM overlays: $($files.Count)"}

# These fixtures exercise the Korean branch, not the Korean ROM layout.
# Only the profiles are real. Build a valid singles battle and deliberately
# locate the field somewhere other than the Japanese or western offsets.
$panel=$type.GetMethod('NdsPanel',$instance)
$words=$type.GetMethod('Words',[Reflection.BindingFlags]'Static,NonPublic')
function Set-RamWord([int]$At,[int]$Value){
 [BitConverter]::GetBytes($Value).CopyTo($ram,$At)
}
function Set-FieldWrapper([int]$At,[int]$Field){
 Set-RamWord $At 0x48011c01
 Set-RamWord ($At+4) 0x47184b01
 Set-RamWord ($At+8) (0x02000000+$Field)
 Set-RamWord ($At+12) (0x02000001+$getter)
 foreach($call in -0xbc,-0xac,-0x98,-0x88){
  $entry = if($call -eq -0xbc){0x60}elseif($call -eq -0xac){0x68}elseif($call -eq -0x98){0x78}else{0x88}
  Set-RamWord ($At+$call) (0x02000000+$Field)
  Set-RamWord ($At+$call+4) (0x02000001+$At+$entry)
 }
 $tick=[int[]](0x2a006802,0x6841d00b,0xd00829ff,0x60411e49,
               0x0611d105,0x21000e0a,0x1c106001,0x20004770)
 [Buffer]::BlockCopy($tick,0,$ram,($At+0x88),32)
}
function Assert-PanelField([string]$Expected,[int]$Effects=0){
 $rows=$panel.Invoke($reader,@($ram.PSObject.BaseObject,$null))
 # A missing field must not pass because an unrelated party check failed.
 if($rows[9] -notmatch '^0 ' -or $rows[8] -notmatch '^1 22 '){throw "Synthetic battle invalid $code"}
 foreach($entry in '0 21','6 22'){
  if($rows -notcontains "active5 $entry 0 0 69 0 0 0 $Effects"){throw "Battle field flags $code $entry $($rows -match '^active5 ')"}
 }
 $actual=($rows -match '^field5 ') -join ';'
 if($actual -ne $Expected){throw "Panel field $code expected [$Expected], got [$actual]"}
}
foreach($code in 'IRBK','IRAK','IREK','IRDK'){
 $reader=[Activator]::CreateInstance($type,$instance,$null,@($code),$null)
 $profile=$type.GetField('profiles',$instance).GetValue($reader)[$code]
 $team=$profile[1]-0x02000000
 $enemy=$profile[2]-0x02000000
 $bw=$code -match '^IR[BA]'
 $own=$team+$(if($bw){0x26a794-0x2349b4}else{0x53610-0x19728})
 $table=$team+$(if($bw){0x269838-0x2349b4}else{0x526a8-0x19728})
 $ram=New-Object byte[] 4194304
 $ram[$team-4]=1
 foreach($side in 0,1){
  $member=if($side){$enemy}else{$own}
  $raw=New-Object byte[] 220
  $raw[0]=21+$side;$raw[6]=1;$raw[8]=1
  $raw[140]=5;$raw[142]=12;$raw[144]=20
  $words.Invoke($null,@($raw.PSObject.BaseObject,8,128,[uint32]1))
  $words.Invoke($null,@($raw.PSObject.BaseObject,136,20,[uint32](21+$side)))
  $raw.CopyTo($ram,$member)
  if(!$side){$raw.CopyTo($ram,$team)}
  $live=0x300000+512*$side
  Set-RamWord ($table+28*$side) (0x02000000+$live)
  Set-RamWord $live (0x02000000+$member)
  $ram[$live+12]=1;$ram[$live+14]=20;$ram[$live+16]=9
  $ram[$live+24]=5;$ram[$live+0x13e]=69
  ([byte[]](6,6,6,6,6,6,6)).CopyTo($ram,($live+0xfc))
 }
 $decoys=if($bw){0x3e600,0x3e5c0}else{0x40ae4,0x40b04}
 foreach($delta in $decoys){$ram[$team-$delta]=1;$ram[$team-$delta+4]=8}
 Assert-PanelField ''
 $field=$team-0x40000
 $getter=0x800
 Set-RamWord $getter 0x18410089
 Set-RamWord ($getter+4) 0x00802052
 Set-RamWord ($getter+8) 0x47705808
 Set-FieldWrapper 0x400 $field
 $ram[$field]=2;$ram[$field+4]=5
 foreach($slot in 1,2,6,7){
  $ram[$field+4*$slot+0x148]=1
  $ram[$field+4*$slot+0x28]=42
  $ram[$field+4*$slot+0x48]=@{1=0;2=1;6=3;7=4}[$slot]
 }
 Assert-PanelField 'field5 5 4 2 1 2 5' 6
 # Expired gravity and inactive Magic Room must stop affecting both sides.
 $ram[$field+8+0x48]=5
 $ram[$field+28+0x148]=0
 Assert-PanelField 'field5 5 0 2 0 2 5'
 $ram[$getter]=0
 Assert-PanelField ''
 $ram[$getter]=0x89
 $ram[0x400]=0
 Set-FieldWrapper 0x600 ($field+0x800)
 $ram[$field+0x800]=4;$ram[$field+0x804]=255
 Assert-PanelField 'field5 0 0 0 0 4 255'
 $ram[$team-0x50000]=3;$ram[$team-0x50000+4]=6
 Set-RamWord 0x608 (0x02000000+$team-0x50000)
 Assert-PanelField ''
 Write-Output "Synthetic NdsPanel field routing OK: $code"
}
