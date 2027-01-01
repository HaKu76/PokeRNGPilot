# Build with tests/nds-static-route.ps1 -BuildOnly -RunnerName RouteSwordPlan.
param([ValidatePattern('^Route[A-Za-z0-9]+$')][string]$RunnerName='RouteSwordPlan')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path "build/nds-lab/$RunnerName.exe").Path)
$type=$assembly.GetType('Pilot+FieldWindow',$true)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$decode=$type.GetMethod('TopPixels',$flags)
$arrow=$type.GetMethod('CryArrow5',$flags)
$count=0
$early=0
$upperCount=0
foreach($dir in Get-ChildItem assets/guides -Directory -Filter 'IR??'){
    foreach($file in Get-ChildItem $dir.FullName -File -Filter 'static-*.png'){
        if($file.BaseName -notmatch '^static-\d+-[34]-\d+-(637|638|639|640|646)$'){continue}
        $dex=[int]$Matches[1]
        $sequel=$dir.Name[2] -in 'E','D'
        $upper=$dex -eq 646 -or ($dex -eq 637 -and !$sequel) -or ($dex -in 638,639,640 -and $sequel)
        $image=[Drawing.Image]::FromFile($file.FullName)
        try{$pixels=$decode.Invoke($null,@($image))}
        finally{$image.Dispose()}
        if(!$arrow.Invoke($null,@($pixels,$upper))){throw "No arrow in $($file.FullName)"}
        $count++
        if($upper){$upperCount++}
        # Keep the entire dialogue but remove the arrow from the input buffer.
        $top=if($upper){32}else{176}
        for($y=$top;$y -lt $top+8;$y++){
            for($x=240;$x -lt 248;$x++){$pixels[$y*256+$x]=0xfbfbfb}
        }
        if($arrow.Invoke($null,@($pixels,$upper))){throw "Accepted early dialogue $($file.FullName)"}
        $early++
    }
}
if(!$upperCount -or $count -le $upperCount){throw 'Missing upper or lower text samples'}
"Verified $count dialogue arrows ($upperCount upper) and rejected $early premature confirmations"
