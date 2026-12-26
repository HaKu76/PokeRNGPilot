$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory=(Resolve-Path dist).Path
$asm=[Reflection.Assembly]::LoadFile((Resolve-Path dist/PokeRNGPilot.exe).Path)
$env:PATH="$pwd/dist;"+$env:PATH
$lib=$asm.GetType('Library')
$libraryForm=[Activator]::CreateInstance($lib)
$timer=New-Object Windows.Forms.Timer
$timer.Interval=150
$timer.add_Tick({
 $win=[Windows.Forms.Application]::OpenForms | Where-Object { $_.Controls | Where-Object {$_ -is [Windows.Forms.ListView]} } | Select-Object -Last 1
 if(!$win){return}
 $timer.Stop()
 try{
  $pick=$win.Controls | Where-Object {$_ -is [Windows.Forms.ComboBox]}
  $rows=$win.Controls | Where-Object {$_ -is [Windows.Forms.ListView]}
  $found=@{}
  for($i=0;$i -lt $pick.Items.Count;$i++){
   $pick.SelectedIndex=$i
   foreach($row in $rows.Items){
    if(!$row.Tag -or ![IO.File]::Exists($row.Tag)){continue}
    $row.Selected=$true
    $found[$row.Tag]=$true
    if($row.Tag -match 'AX[VP]J.+tid.png' -and $row.Text -cne 'TID'){throw 'Raw TID filename'}
    if($row.Tag -match 'GC6.+name-confirmation' -and $row.ToolTipText -notmatch '\u6821\u51c6|recalibrated'){throw 'Missing calibration hint'}
    if($row.Tag -match 'GC6.+name-confirmation' -and $row.SubItems[1].Text -match '\d'){throw 'Fixed Colosseum offset'}
   }
  }
  foreach($pic in Get-ChildItem dist/assets/guides -Recurse -Filter '*.png'){if(!$found[$pic.FullName]){throw "Missing $pic"}}
  $script:count=$found.Count
 }catch{$script:issue=$_}finally{$win.Close()}
})
$timer.Start()
try{$lib.GetMethod('ShowReference',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($libraryForm,@())}finally{$timer.Dispose();$libraryForm.Dispose()}
if($script:issue){throw $script:issue}
if(!$script:count){throw 'Empty list'}
"Guide images: $script:count"
