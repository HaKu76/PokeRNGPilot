param([string]$Folder)
$ErrorActionPreference='Stop'
$type=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path).GetType('PartyReader')
$locate=$type.GetMethod('LocateField5',[Reflection.BindingFlags]'NonPublic,Instance')
foreach($file in Get-ChildItem -LiteralPath $Folder -Filter '*.bin'){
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
