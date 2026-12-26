param([ValidateSet('zh','en','both')][string]$Locale='both')
$ErrorActionPreference='Stop'
# UI.English is static readonly. The release JIT can inline its first value,
# so a second pass in the same process would silently test the same language.
if($Locale -eq 'both'){
 & powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File $PSCommandPath -Locale en
 if($LASTEXITCODE){throw 'English history regression'}
}
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$flags=[Reflection.BindingFlags]'Static,NonPublic,Public'
$language=$a.GetType('UI').GetField('English',$flags)
$original=$language.GetValue($null)
$tmp=Join-Path ([IO.Path]::GetTempPath()) ('prp-history-'+[guid]::NewGuid())
[void][IO.Directory]::CreateDirectory($tmp)
$a.GetType('Pilot').GetField('root',$flags).SetValue($null,$tmp)
function Find-HistoryControl([string]$name){
 $ctrl=$page.Controls.Find($name,$true)[0]
 if(!$ctrl){throw "Control $name"}
 return $ctrl
}
try{
 $en=$Locale -eq 'en'
 $language.SetValue($null,$en)
 foreach($code in 'CPUJ','IREJ'){
   $panel=[Activator]::CreateInstance($t,@($code))
   $hostForm=New-Object Windows.Forms.Form
   try{
    $hostForm.ClientSize=New-Object Drawing.Size 708,405
    $hostForm.StartPosition='Manual'
    $hostForm.Location=New-Object Drawing.Point -3200,-3200
    $hostForm.ShowInTaskbar=$false
    $t.GetField('recordRoot',$f).SetValue($panel,$tmp)
    $key="$code-$en"
    $t.GetMethod('SwitchLog',$f).Invoke($panel,@($key))
    $observe=$t.GetMethod('Observe',$f)
    # Party-only species must not leak into the opponent browser. 33 was
    # observed twice across two individuals, 22 once, 45 still has full PP.
    foreach($sample in @(@(3,1,7,10,1,0,0),@(1,2,8,33,1,45,40),@(1,3,14,33,1,22,1),@(4,4,10,10,35,0,0))){
     $mon=[long[]]@($sample[0],$sample[1],$sample[2],0,20,10,10,10,10,10,20,65,$sample[3],$sample[4],$sample[5],$sample[6],0,0,0,0)
     $observe.Invoke($panel,@($mon.PSObject.BaseObject,($sample[0] -ne 3)))
    }
    $t.GetMethod('ChangeMark',$f).Invoke($panel,@(25,0))
    $reopen=$t.GetMethod('SwitchLog',$f)
    $reopen.Invoke($panel,@("$key-other"))
    $reopen.Invoke($panel,@($key))
    $page=$t.GetMethod('TrackedSpeciesPage',$f).Invoke($panel,@(1))
    $hostForm.Controls.Add($page)
    $hostForm.Show()
    [Windows.Forms.Application]::DoEvents()
    $items=Find-HistoryControl 'SpeciesIndex'
    if(((Find-HistoryControl 'SpeciesBack').Text -eq 'Back') -ne $en){throw "Wrong language $key"}
    $search=Find-HistoryControl 'SpeciesSearch'
    $description=Find-HistoryControl 'SpeciesDescription'
    $species=$t.GetField('species',$f).GetValue($panel)
    $moves=$t.GetField('moves',$f).GetValue($panel)
    if($items.Items.Count -ne 3 -or $items.SelectedItem -ne $species[0] -or $items.Items.Contains($species[2])){throw "Scope $code"}
    if((Find-HistoryControl 'SpeciesMove0').Tag -ne 33 -or (Find-HistoryControl 'SpeciesMove1').Tag -ne 22 -or (Find-HistoryControl 'SpeciesMove2').Enabled){throw "Observed moves $code"}
    if(!$description.Text.Contains($moves[33])){throw "First move details $code"}
    (Find-HistoryControl 'SpeciesMove1').PerformClick()
    if(!$description.Text.Contains($moves[22])){throw "Second move details $code"}
    (Find-HistoryControl 'SpeciesMark2').PerformClick()
    if((Find-HistoryControl 'SpeciesMark2').Text -notmatch '\+'){throw "Stat marking $code"}
    $items.SelectedIndex=0
    (Find-HistoryControl 'SpeciesPrevious').PerformClick()
    if($items.SelectedIndex -ne 2){throw "Back wrap $code"}
    (Find-HistoryControl 'SpeciesNext').PerformClick()
    if($items.SelectedIndex -ne 0){throw "Next wrap $code"}
    $search.Text=$species[3]
    if($items.Items.Count -ne 1 -or (Find-HistoryControl 'SpeciesMove0').Enabled -or $description.Text){throw "Unobserved opponent $code"}
    $search.Text='no-match-9999'
    if($items.Items.Count -ne 0 -or (Find-HistoryControl 'SpeciesMark0').Enabled -or (Find-HistoryControl 'SpeciesNext').Enabled){throw "No results $code"}
    $search.Text=$moves[22]
    if($items.Items.Count -ne 1 -or $items.SelectedItem -ne $species[0] -or (Find-HistoryControl 'SpeciesMark2').Text -notmatch '\+'){throw "Move search $code"}
    $search.Clear()
    if($env:PRP_PREVIEW_DIR){
     $image=New-Object Drawing.Bitmap 708,405
     try{$page.DrawToBitmap($image,$page.ClientRectangle);$image.Save("$env:PRP_PREVIEW_DIR/species-$key.png")}finally{$image.Dispose()}
    }
    (Find-HistoryControl 'SpeciesBack').PerformClick()
    if(!$page.IsDisposed){throw "Back $code"}
    if(!([IO.File]::ReadAllText("$tmp/$key.tsv").Contains("M"+[char]9+"1"+[char]9+"..+..."))){throw "Persisted marking $code"}
    "Tracked species $key OK"
   }finally{$hostForm.Dispose();$panel.Dispose()}
 }
}finally{$language.SetValue($null,$original)}
