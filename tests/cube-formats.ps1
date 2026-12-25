param([Parameter(Mandatory=$true)][string]$Gci,[string]$Exe='build/Nds/PokeRNGPilot.exe')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$lib=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path).GetType('Library')
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$encode=$lib.GetMethod('EncodeCube',$flags)
$decode=$lib.GetMethod('DecodeCube',$flags)
$bytes=[IO.File]::ReadAllBytes((Resolve-Path $Gci).Path)
foreach($ext in '.gci','.gcs','.sav','.raw','.gcp'){
 $out=$encode.Invoke($null,@($bytes,$ext))
 $result=$decode.Invoke($null,(,[byte[]]$out))
 if($result.Count -ne 1){throw 'count'}
 $expected=$bytes.Clone()
 if($ext -in '.raw','.gcp'){
  $expected[54]=0;$expected[55]=5
  if($out.Length -ne 524288){throw 'card size'}
  $out[8192]=0
  if($decode.Invoke($null,(,[byte[]]$out)).Count -ne 1){throw 'directory redundancy'}
  $out[16384]=0
  $blocked=$false
  try{$decode.Invoke($null,(,[byte[]]$out))}catch{$blocked=$true}
  if(!$blocked){throw 'accepted bad directories'}
 }
 if([Convert]::ToBase64String($expected) -ne [Convert]::ToBase64String($result[0])){throw $ext}
 "$ext OK"
}
# Build a two-entry image with a non-contiguous first save.
$image=$encode.Invoke($null,@($bytes,'.raw'))
$card=[byte[]]::new(1048576)
[Array]::Copy($image,$card,$image.Length)
$card[35]=8
$sum=$lib.GetMethod('CardSum',$flags)
$null=$sum.Invoke($null,@($card,0,508,508,$true))
$block=8192
$count=($bytes.Length-64)/8192
[Array]::Copy($card,8192,$card,8256,64)
$card[8259]=69
$card[8311]=60
[Array]::Copy($bytes,64,$card,60*8192,$bytes.Length-64)
[Array]::Copy($card,6*8192,$card,58*8192,8192)
$bat=24576
$card[$bat+11]=58;$card[$bat+117]=7
$card[$bat+13]=0
for($i=60;$i -lt 60+$count;$i++){$card[$bat+2*$i+1]=$i+1}
$card[$bat+2*(59+$count)]=255;$card[$bat+2*(59+$count)+1]=255
$card[$bat+7]=123-2*$count
$card[$bat+9]=59+$count
$null=$sum.Invoke($null,@($card,8192,16380,16380,$true))
$null=$sum.Invoke($null,@($card,24580,32768,24576,$true))
[Array]::Copy($card,8192,$card,16384,8192)
[Array]::Copy($card,24576,$card,32768,8192)
$pair=$decode.Invoke($null,(,[byte[]]$card))
if($pair.Count -ne 2 -or [Convert]::ToBase64String($pair[0]) -ne [Convert]::ToBase64String($expected)){throw 'fragmented card'}
'Multi-entry fragmented card OK'
