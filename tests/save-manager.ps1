function Test-SaveLayout($form){
 foreach($a in $form.Controls){
  if(!$form.ClientRectangle.Contains($a.Bounds)){throw "Outside $a"}
  foreach($b in $form.Controls){
   if($a -ne $b -and $a.Bounds.IntersectsWith($b.Bounds)){throw "Overlap $a $b"}
  }
 }
}
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$assembly=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$lib=$assembly.GetType('Library')
$flags=[Reflection.BindingFlags]'Static,NonPublic,Public'
$recycle=$lib.GetMethod('RecycleBattery',$flags)
$resolve=$lib.GetMethod('ResolveBattery',$flags)
$lockType=$lib.GetNestedType('SaveLease',[Reflection.BindingFlags]'NonPublic')
$root=Join-Path ([IO.Path]::GetTempPath()) ('prp-save-'+[guid]::NewGuid())
foreach($code in 'BPEJ','IRBJ'){
 $dir=Join-Path $root $(if($code -eq 'BPEJ'){'GBA'}else{'NDS'})
 [IO.Directory]::CreateDirectory($dir)|Out-Null
 $dest=[string](Join-Path $dir 'demo.rev1.sav')
 $legacy=[string](Join-Path $root 'demo.rev1.sav')
 $instant=Join-Path $dir $(if($code -eq 'BPEJ'){'demo.rev1.ss0'}else{'demo.rev1.ml0'})
 [IO.File]::WriteAllText($legacy,'legacy')
 [IO.File]::WriteAllText($instant,'do not touch')
 [IO.File]::WriteAllText($dest,'my saved progress')
 $get=[Func[string]]{$resolve.Invoke($null,@($dest,$code,$legacy,$legacy))}
 $info=Get-Item -LiteralPath $dest
 $argsSave=@($dest,$info.LastWriteTimeUtc.Ticks,$info.Length,[IntPtr]::Zero)
 $lease=[Activator]::CreateInstance($lockType,[Reflection.BindingFlags]'Instance,NonPublic',$null,@($dest,$false),$null)
 try{
  $blocked=$false
  try{$recycle.Invoke($null,$argsSave)}catch{$blocked=$true}
  if(!$blocked -or !(Test-Path -LiteralPath $dest)){throw 'Missing lease protection'}
 }finally{$lease.Dispose()}
 if($env:PRP_RECYCLE_TEST -eq '1'){
  $recycle.Invoke($null,$argsSave)
  if((Test-Path -LiteralPath $dest) -or $get.Invoke() -ne $dest){throw 'Legacy re-imported'}
  $bin=(New-Object -ComObject Shell.Application).Namespace(10)
  $found=@($bin.Items()|Where-Object {$_.ExtendedProperty('System.Recycle.DeletedFrom') -eq $dir})
  if(!$found.Count){throw 'Missing recycled file'}
  [IO.File]::WriteAllText($dest,'new game')
  "$code Recycle Bin OK"
 }
 if([IO.File]::ReadAllText($instant) -ne 'do not touch' -or [IO.File]::ReadAllText($legacy) -ne 'legacy'){throw 'Sibling file changed'}
}
$id=[Func[string,string]]{param($f) $f}
$memo=$lib.GetMethod('SaveNotePath',$flags).Invoke($null,@([string]$root,[string]$dest,$false))
$writeNote=$lib.GetMethod('WriteSaveNote',$flags)
$writeNote.Invoke($null,@([string]$memo,'test-note'))
$form=$lib.GetMethod('SaveLibrary',$flags).Invoke($null,@([string]$root,[string[]]@((Join-Path $root "NDS/missing.sav")),$id,[Drawing.Font]::new('Microsoft YaHei UI',10),$null))
try{
 $form.ShowInTaskbar=$false
 $form.StartPosition='Manual'
 $form.Location=[Drawing.Point]::new(-3000,-3000)
 $form.Show()
 [Windows.Forms.Application]::DoEvents()
 Test-SaveLayout $form
 $rows=$form.Controls['AllSaves']
 if($rows.ContextMenuStrip.Items.Count -ne 4){throw 'Save menu'}
 if($rows.Items.Count -ne 2){throw 'Missing or duplicate saves'}
 $query=$form.Controls['SearchSaves']
 $query.Text='test-note'
 if($rows.Items.Count -ne 1 -or $rows.Items[0].Text -ne 'NDS' -or $rows.Items[0].SubItems[4].Text -ne 'test-note'){throw 'Note search or platform isolation'}
 $writeNote.Invoke($null,@([string]$memo,''))
 if(Test-Path -LiteralPath $memo){throw 'Note clear'}
 $query.Text='noresult'
 if($rows.Items.Count){throw 'Search failed'}
 $query.Text='demo'
 if($rows.Items.Count -ne 2){throw 'Search reset failed'}
 $form.Controls[0].SelectedIndex=1
 if($rows.Items.Count -ne 1 -or $rows.Items[0].Text -ne 'GBA'){throw 'Platform filter'}
 $form.Width+=150
 Test-SaveLayout $form
 $form.Scale([Drawing.SizeF]::new(1.5,1.5))
 Test-SaveLayout $form
 'Global list without ROMs, filters and layout OK'
}finally{$form.Dispose()}

$import=$lib.GetMethod('ImportBattery',$flags)
$copy=[string](Join-Path $root 'NDS/renamed.sav')
$import.Invoke($null,@($legacy,$copy))
if([IO.File]::ReadAllText($copy) -ne 'legacy' -or !(Test-Path -LiteralPath $legacy)){throw 'Copy failed'}
foreach($bad in @(@($legacy,$copy),@([string]$instant,($copy+'2.sav')))){
 $blocked=$false
 try{$import.Invoke($null,$bad)}catch{$blocked=$true}
 if(!$blocked){throw 'Unsafe import'}
}
'Import and overwrite protection OK'

$snapshot=$lib.GetMethod('SnapshotBattery',$flags)
$restore=$lib.GetMethod('RestoreBattery',$flags)
foreach($platform in 'GBA','NDS'){
 $save=[string](Join-Path $root "$platform/demo.rev1.sav")
 $first=$snapshot.Invoke($null,@($save,'ID'))
 [IO.File]::WriteAllText($save,'starter')
 $second=$snapshot.Invoke($null,@($save,'starter'))
 if($first -eq $second){throw 'duplicate snapshot'}
 $lease=[Activator]::CreateInstance($lockType,[Reflection.BindingFlags]'Instance,NonPublic',$null,@($save,$false),$null)
 try{
  $blocked=$false
  try{$restore.Invoke($null,@($save,$first))}catch{$blocked=$true}
  if(!$blocked){throw 'restore during game'}
 }finally{$lease.Dispose()}
 [void]$restore.Invoke($null,@($save,$first))
 if([IO.File]::ReadAllText($save) -ne [IO.File]::ReadAllText($first) -or [IO.File]::ReadAllText($second) -ne 'starter'){throw 'restore failed'}
 if([IO.Directory]::GetFiles([IO.Path]::GetDirectoryName($first),'*.sav').Count -ne 3){throw 'missing auto backup'}
 [IO.File]::Delete($save)
 [void]$restore.Invoke($null,@($save,$second))
 if([IO.File]::ReadAllText($save) -ne 'starter'){throw 'restore missing save'}
 "$platform multiple snapshots and restore OK"
}
