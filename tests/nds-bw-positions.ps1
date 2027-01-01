# Build RouteForest with nds-static-route.ps1 before running this offline check.
param([ValidatePattern('^Route[A-Za-z0-9]+$')][string]$RunnerName='RouteForest')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path "build/nds-lab/$RunnerName.exe").Path)
$type=$assembly.GetType('PartyReader',$true)
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$position=$type.GetMethod('FieldPosition5',$flags)
$window=$assembly.GetType('Pilot+FieldWindow',$true)
$decode=$window.GetMethod('TopPixels',[Reflection.BindingFlags]'Static,NonPublic')
$match=$window.GetMethod('SameRegion',[Reflection.BindingFlags]'Static,NonPublic')
$sand=$window.GetMethod('DesertText',[Reflection.BindingFlags]'Static,NonPublic')
$baseSites=@(
    (555,35,158,58,34,0,1),(555,35,158,59,36,0,1),(555,35,158,56,32,0,1),
    (555,35,158,63,35,0,1),(555,35,158,66,32,0,1),
    (571,25,385,16,23,0,1),(645,70,376,22,14,0,1),(518,50,153,13,3,2,1),(494,15,237,4,4,0,1),(646,75,234,15,13,0,1),
    (637,70,182,16,5,0,1),(638,42,335,7,5,0,1),(639,42,229,5,5,0,1),(640,42,156,15,12,0,1),
    (590,20,331,113,372,0,1),(590,20,331,104,377,0,2),
    (590,30,355,435,116,0,1),(590,30,355,430,115,0,2),
    (591,40,355,469,105,0,1),(591,40,355,463,101,0,2)
)
$checked=0
$prompts=0
$shared=0
foreach($line in Get-Content assets/ironmon/nds.txt | Where-Object {$_ -match '^IR[AB][JDIFSO] '}){
    $code=$line.Split(' ')[0]
    $dragon=if($code.StartsWith('IRB')){643}else{644}
    $sites=$baseSites + ,($dragon,50,213,16,12,0,1)
    $team=[int]$line.Split(' ')[2]-0x2000000
    $reader=$type.GetConstructors($flags)[0].Invoke((,$code))
    $ram=[byte[]]::new(0x400000)
    $at=$team+0x1d000
    $ram[$at+8]=255
    $ram[$at+12]=1
    [BitConverter]::GetBytes([uint32]::MaxValue).CopyTo($ram,$at+44)
    foreach($site in ($sites + ,($dragon,50,278,16,40,0,2))){
        $dex,$level,$map,$x,$y,$face,$index=$site
        [BitConverter]::GetBytes([uint16]$map).CopyTo($ram,$team+0x1af58)
        [BitConverter]::GetBytes([uint16]$x).CopyTo($ram,$at+60)
        [BitConverter]::GetBytes([uint16]$y).CopyTo($ram,$at+64)
        $ram[$at+24]=$face
        if($position.Invoke($reader,@($ram,$dex,$level)) -ne $index){throw "$code $dex position"}
        if($dex -eq $dragon -and $position.Invoke($reader,@($ram,(1287-$dragon),50)) -ne 0){throw "$code other dragon"}
        foreach($off in ($at+60),($at+64),($at+24),($team+0x1af58)){
            $ram[$off]=$ram[$off] -bxor 1
            if($position.Invoke($reader,@($ram,$dex,$level)) -ne 0){throw "$code $dex wrong position"}
            $ram[$off]=$ram[$off] -bxor 1
        }
        $checked++
    }
    $screens=@{}
    foreach($dex in 571,645,518,494,646,637,638,639,640,$dragon){
        $file=Get-Item "assets/guides/$code/static-0-*-*-$dex.png"
        if(@($file).Count -ne 1){throw "$code $dex missing reference"}
        $image=[Drawing.Image]::FromFile($file.FullName)
        try {$screens[$dex]=$decode.Invoke($null,@($image))} finally {$image.Dispose()}
    }
    $image=[Drawing.Image]::FromFile((Resolve-Path "assets/guides/$code/static-0-3-4-555.png").Path)
    try {$letters=$decode.Invoke($null,@($image))} finally {$image.Dispose()}
    if(!$sand.Invoke($null,@($letters,$letters))){throw "$code desert text"}
    foreach($id in $screens.Keys){
        if($sand.Invoke($null,@($screens[$id],$letters))){throw "$code false desert prompt $id"}
        $site=$sites | Where-Object { $_[0] -eq $id }
        $level=$site[1]
        $y=if($id -in 637,646){6}else{150}
        foreach($other in $screens.Keys){
            $same=if($id -eq 571){$sand.Invoke($null,@($screens[$other],$screens[$id]))}else{$match.Invoke($null,@($screens[$other],$screens[$id],8,$y,225,31,4))}
            # Some translations use identical cries. Exercise the production
            # map and facing check along with the text comparison.
            $which=$sites | Where-Object { $_[0] -eq $other }
            [BitConverter]::GetBytes([uint16]$which[2]).CopyTo($ram,$team+0x1af58)
            [BitConverter]::GetBytes([uint16]$which[3]).CopyTo($ram,$at+60)
            [BitConverter]::GetBytes([uint16]$which[4]).CopyTo($ram,$at+64)
            $ram[$at+24]=$which[5]
            if($same -and $id -ne $other){ $shared++ }
            $accepted=$same -and $position.Invoke($reader,@($ram,$id,$level)) -eq 1
            if($accepted -ne ($id -eq $other)){throw "$code $id vs $other"}
        }
        $prompts++
    }
}
if($checked -ne 264 -or $prompts -ne 120){throw 'Missing version'}
"Checked $checked positions, $($checked*4) wrong positions, $prompts prompts and $($prompts*9) wrong encounters ($shared shared cries)."

# Include White 2's long Route 13 actor list. The earlier scan ended at
# 0x21000 and could not see its player despite having the correct map.
$sequelChecked=0
foreach($line in Get-Content assets/ironmon/nds.txt | Where-Object {$_ -match '^IR[ED][JDIFSO] '}){
    $code=$line.Split(' ')[0]
    $team=[int]$line.Split(' ')[2]-0x2000000
    $reader=$type.GetConstructors($flags)[0].Invoke((,$code))
    foreach($site in (638,370,684,191,135352),(639,474,725,139,132280),(640,365,468,176,130488)){
        $dex,$area,$x,$y,$offset=$site
        $ram=[byte[]]::new(0x400000)
        $at=$team+$offset
        $ram[$at+8]=255
        $ram[$at+12]=231
        [BitConverter]::GetBytes([uint32]::MaxValue).CopyTo($ram,$at+44)
        [BitConverter]::GetBytes([uint16]$area).CopyTo($ram,$team+0x6fc)
        [BitConverter]::GetBytes([uint16]$x).CopyTo($ram,$at+60)
        [BitConverter]::GetBytes([uint16]$y).CopyTo($ram,$at+64)
        if($position.Invoke($reader,@($ram,$dex,42)) -ne 0){throw "$code $dex BW level accepted"}
        foreach($level in 45,65){
            if($position.Invoke($reader,@($ram,$dex,$level)) -ne 1){throw "$code $dex $level missing player"}
            foreach($off in ($at+60),($at+64),($at+24),($team+0x6fc),($at+8),($at+44)){
                $ram[$off]=$ram[$off] -bxor 1
                if($position.Invoke($reader,@($ram,$dex,$level)) -ne 0){throw "$code $dex false match at $off"}
                $ram[$off]=$ram[$off] -bxor 1
            }
            $sequelChecked++
        }
    }
}
if($sequelChecked -ne 72){throw 'Missing B2/W2 revision or level'}
"Checked $sequelChecked B2/W2 positions, $($sequelChecked*6) invalid player or map states and $($sequelChecked/2) wrong levels."
