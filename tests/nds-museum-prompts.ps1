# Run after nds-static-route.ps1 -BuildOnly -RunnerName RouteMuseum
param([ValidatePattern('^Route[A-Za-z0-9]+$')][string]$RunnerName='RouteMuseum')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path "build/nds-lab/$RunnerName.exe").Path)
$type=$assembly.GetType('Pilot+FieldWindow',$true)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$decode=$type.GetMethod('TopPixels',$flags)
$match=$type.GetMethod('ReceiptText5',$flags)
$arrow=$type.GetMethod('ReceiptArrow5',$flags)
$end=$type.GetMethod('ReceiptEnd5',$flags)
$checked=0
$rejected=0
$variations=0
foreach($folder in Get-ChildItem assets/guides -Directory | Where-Object { $_.Name -like 'IR[ABDE]?' }){
    $screens=@{}
    $rev=[int]($folder.Name -like 'IR[DE]J')
    foreach($file in Get-ChildItem $folder.FullName -File | Where-Object { $_.Name -like "static-$rev-1-*.png" -or $_.Name -eq 'static-0-2-9-129.png' }){
        $image=[Drawing.Image]::FromFile($file.FullName)
        try { $screens[$file.Name]=$decode.Invoke($null,@($image)) }
        finally { $image.Dispose() }
    }
    if($folder.Name -like 'IR[DE]J' -and $screens.Count -lt 9){throw "Incomplete museum images for $($folder.Name)"}
    foreach($left in $screens.Keys){
        $reference=$screens[$left]
        $blank=[int[]]::new($reference.Length)
        if($match.Invoke($null,@($blank,$reference))){ throw "Blank screen accepted for $left" }
        if($arrow.Invoke($null,(,$blank))){ throw "Arrow detected on blank screen" }
        $single=$end.Invoke($null,@($reference,169)) -lt 0
        # Shift the text after the trainer name as a shorter or longer name would.
        foreach($shift in -14,18){
            $sample=$reference.Clone()
            if($single -and $end.Invoke($null,@($sample,152))+$shift -gt 237){ continue }
            foreach($y in 152..166){
                $offset=$y*256
                [Array]::Clear($sample,$offset+10,228)
                [Array]::Copy($reference,$offset+52,$sample,$offset+52+$shift,168)
            }
            if(!$match.Invoke($null,@($sample,$reference))){ throw "Name width changed match for $left" }
            foreach($right in $screens.Keys){
                if($left -ne $right -and $match.Invoke($null,@($sample,$screens[$right]))){
                    throw "Name width caused false match for $left vs $right"
                }
            }
            $variations++
        }
        foreach($right in $screens.Keys){
            $result=$match.Invoke($null,@($screens[$left],$screens[$right]))
            if($result -ne ($left -eq $right)){ throw "$($folder.Name) $left vs $right" }
            if($result){ $checked++ }else{ $rejected++ }
        }
    }
}
if(!$rejected){ throw 'No distinct fossil prompts checked' }
"Matched $checked prompts and $variations name-width changes. Rejected $rejected different targets."
