param([ValidateSet('zh','en')][string]$Locale='zh')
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
$assembly.GetType('UI').GetField('English',$flags).SetValue($null,($Locale -eq 'en'))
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
$id=[Func[string,string]]{param($f) if($f.Contains('GBA')){'Emerald  BPEJ'}else{'Black  IRBJ'}}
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
 if(($rows.Columns[0].Text -eq 'System') -ne ($Locale -eq 'en')){throw 'Wrong display language'}
 if($rows.ContextMenuStrip.Items.Count -ne 4){throw 'Save menu'}
 if($rows.Items.Count -ne 2){throw 'Missing or duplicate saves'}
 $click=[Windows.Forms.ListView].GetMethod('OnColumnClick',$flags -bor [Reflection.BindingFlags]::Instance)
 $marked=$rows.Items[0]
 $marked.Checked=$true
 foreach($column in 1,2,4,3,0){
  $eventArgs=[Windows.Forms.ColumnClickEventArgs]::new($column)
  $click.Invoke($rows,@($eventArgs))
  $first=$rows.Items[0]
  if($column -eq 0 -and $first.Text -ne 'GBA'){throw 'Platform ascending'}
  if($column -eq 3 -and $first.SubItems[3].Tag -lt $rows.Items[1].SubItems[3].Tag){throw 'Newest first'}
  $click.Invoke($rows,@($eventArgs))
  if($column -eq 0 -and $rows.Items[0].Text -ne 'NDS'){throw 'Platform descending'}
  if(!$marked.Checked -or !$marked.Selected){throw 'Sort lost checked save'}
 }
 $marked.Checked=$false
 $click.Invoke($rows,@([Windows.Forms.ColumnClickEventArgs]::new(0)))
 # Drive the native state icons in this off-screen list, including the
 # case where several selected rows are checked and one is unchecked.
 Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class SaveCheckTest {
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr w,int id,IntPtr key,IntPtr position);
 public static void Click(IntPtr list,int x,int y){
  var pos=new IntPtr(x | y<<16);
  SendMessage(list,0x201,new IntPtr(1),pos);
  SendMessage(list,0x202,IntPtr.Zero,pos);
 }
}
"@
 foreach($index in 0,1,0,1){
  $item=$rows.Items[$index]
  $before=$item.Checked
  $other=$rows.Items[1-$index].Checked
  $x=$item.Bounds.Left+8
  $y=$item.Bounds.Top+[int]($item.Bounds.Height/2)
  if(!($rows.HitTest($x,$y).Location -band [Windows.Forms.ListViewHitTestLocations]::StateImage)){throw 'Missing checkbox hit target'}
  [SaveCheckTest]::Click($rows.Handle,$x,$y)
  if($item.Checked -eq $before -or $rows.Items[1-$index].Checked -ne $other){throw "Click changed wrong checks $index $before"}
 }
 $events=[Reflection.BindingFlags]'Instance,NonPublic'
 $keys=[Windows.Forms.Control].GetMethod('OnKeyDown',$events)
 $keys.Invoke($rows,@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::A)))
 if(!$rows.CheckBoxes -or $rows.CheckedItems.Count -ne 2 -or $rows.SelectedItems.Count -ne 2){throw 'Select all saves'}
 $click=[Windows.Forms.Control].GetMethod('OnMouseDown',$events)
 $point=$rows.Items[1].Bounds.Location
 $click.Invoke($rows,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,($point.X+8),($point.Y+4),0)))
 if($rows.SelectedItems.Count -ne 2){throw 'Right click lost selection'}
 $menu=$rows.ContextMenuStrip
 $opening=[Windows.Forms.ToolStripDropDown].GetMethod('OnOpening',$events)
 $opening.Invoke($menu,@([ComponentModel.CancelEventArgs]::new()))
 if(@($menu.Items|Where-Object Available).Count -ne 1 -or $menu.Items[3].Text -notmatch '2'){throw 'Multi-save menu'}
 $rows.Items[1].Checked=$false
 if($rows.CheckedItems.Count -ne 1 -or $rows.SelectedItems.Count -ne 1){throw 'Uncheck one save'}
 $opening.Invoke($menu,@([ComponentModel.CancelEventArgs]::new()))
 if(@($menu.Items|Where-Object Available).Count -ne 4){throw 'Single-save menu'}
 $one=$lib.GetMethod('SingleSaveRow',$flags)
 $rows.SelectedItems.Clear()
 $rows.Items[1].Selected=$true
 if($one.Invoke($null,@($rows)) -ne $rows.Items[0]){throw 'Restore metadata follows focus instead of check'}
 $click.Invoke($rows,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,40,($rows.Items[1].Bounds.Bottom+15),0)))
 $empty=[ComponentModel.CancelEventArgs]::new()
 $opening.Invoke($menu,@($empty))
 if(!$empty.Cancel -or $rows.CheckedItems.Count -ne 1){throw 'Blank context target'}
 $click.Invoke($rows,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,($point.X+38),($point.Y+4),0)))
 $opening.Invoke($menu,@([ComponentModel.CancelEventArgs]::new()))
 if($rows.CheckedItems.Count -or $one.Invoke($null,@($rows)) -ne $rows.Items[1]){throw 'Stale check on right-click outside batch'}
 $rows.Items[0].Checked=$true
 $rows.Items[1].Checked=$true
 $rows.SelectedItems.Clear()
 $click.Invoke($rows,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,($point.X+38),($point.Y+4),0)))
 if($rows.SelectedItems.Count -ne 2 -or $form.Controls['CardAction'].Enabled){throw 'Right-click inside batch or unsafe restore'}
 $previewKey=[Windows.Forms.Control].GetMethod('OnPreviewKeyDown',$events)
 $escape=[Windows.Forms.PreviewKeyDownEventArgs]::new([Windows.Forms.Keys]::Escape)
 $previewKey.Invoke($rows,@($escape))
 if(!$escape.IsInputKey){throw 'Escape would close the dialog'}
 $keys.Invoke($rows,@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Escape)))
 if($rows.CheckedItems.Count -or $rows.SelectedItems.Count){throw 'Escape kept checked saves'}
 $rows.Items[0].Checked=$true
 $rows.Items[0].Checked=$false
 if($rows.SelectedItems.Count){throw 'Stale selection after unchecking'}
 $click.Invoke($rows,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,($point.X+8),($point.Y+4),0)))
 if($rows.SelectedItems.Count -ne 1 -or !$rows.Items[1].Selected){throw 'Right click on unselected save'}
 $rows.Items[0].Checked=$true
 $rows.Items[1].Checked=$true
 if($env:PRP_PREVIEW_DIR){
  $preview=New-Object Drawing.Bitmap $form.Width,$form.Height
  try{$form.DrawToBitmap($preview,$([Drawing.Rectangle]::new(0,0,$form.Width,$form.Height)));$preview.Save((Join-Path $env:PRP_PREVIEW_DIR "save-check-$Locale.png"))}finally{$preview.Dispose()}
 }
 $rows.Items[0].Selected=$false
 $opening.Invoke($menu,@([ComponentModel.CancelEventArgs]::new()))
 if($menu.Items[3].Text -notmatch '2'){throw 'Checked saves lost after focus change'}
 'Save multi-select and context menu OK'
 if($env:PRP_RECYCLE_TEST -eq '1'){
  Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class SavePromptTest {
 [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string text);
 [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,int command);
 [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr window,int id);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w,int msg,int id,IntPtr param);
 public static bool Answer(IntPtr owner,int id){
  IntPtr popup=IntPtr.Zero;
  do {popup=FindWindowEx(IntPtr.Zero,popup,"#32770",null);} while(popup!=IntPtr.Zero && GetWindow(popup,4)!=owner);
  return popup!=owner && GetWindow(popup,4)==owner && GetDlgItem(popup,id)!=IntPtr.Zero && PostMessage(popup,273,id,IntPtr.Zero);
 }
}
"@
  $temporary=@($rows.Items|ForEach-Object {$_.Tag})
  foreach($path in $temporary){if(!$path.StartsWith($root+'\')){throw 'Expected temporary saves'}}
  if($rows.CheckedItems.Count -ne 2){throw 'Missing checks before delete'}
  $timer=[Windows.Forms.Timer]::new()
  $timer.Interval=100
  $timer.Add_Tick({if([SavePromptTest]::Answer($form.Handle,$answer)){$timer.Stop()}elseif([DateTime]::Now -gt $deadline){[Environment]::Exit(32)}})
  try{
   foreach($answer in 2,1){
    $deadline=[DateTime]::Now.AddSeconds(5)
    $timer.Start()
    $keys.Invoke($rows,@([Windows.Forms.KeyEventArgs]::new([Windows.Forms.Keys]::Delete)))
    if($timer.Enabled){throw 'Missing confirmation'}
    foreach($path in $temporary){
     if([IO.File]::Exists($path) -ne ($answer -eq 2)){throw 'Batch recycle or cancel failed'}
     if($answer -eq 1){[IO.File]::WriteAllText($path,'my saved progress')}
    }
    if(![IO.File]::Exists($instant)){throw 'Instant save lost'}
   }
  }finally{$timer.Dispose()}
  $writeNote.Invoke($null,@([string]$memo,'test-note'))
  ($form.Controls|Where-Object {$_.Name -eq '' -and $_ -is [Windows.Forms.Button] -and $_.Top -lt 70}).PerformClick()
  'Batch cancel and recycle OK'
 }
 $query=$form.Controls['SearchSaves']
 $query.Text='test-note'
 if($rows.CheckedItems.Count){throw 'Hidden checks after filter'}
 if($rows.Items.Count -ne 1 -or $rows.Items[0].Text -ne 'NDS' -or $rows.Items[0].SubItems[4].Text -ne 'test-note'){throw 'Note search or platform isolation'}
 $writeNote.Invoke($null,@([string]$memo,''))
 if(Test-Path -LiteralPath $memo){throw 'Note clear'}
 $query.Text='noresult'
 if($rows.Items.Count){throw 'Search failed'}
 $query.Text='demo'
 if($rows.Items.Count -ne 2){throw 'Search reset failed'}
 $form.Controls[0].SelectedIndex=1
 if($rows.Items.Count -ne 1 -or $rows.Items[0].Text -ne 'GBA'){throw 'Platform filter'}
 $form.Width=$form.MinimumSize.Width
 Test-SaveLayout $form
 $form.Width+=300
 Test-SaveLayout $form
 $form.Scale([Drawing.SizeF]::new(1.5,1.5))
 Test-SaveLayout $form
 'Global list without ROMs, filters and layout OK'
}finally{$form.Dispose()}

$import=$lib.GetMethod('ImportBattery',$flags)
$matcher=$lib.GetMethod('MatchBattery',$flags)
$ids=[Func[string,string]]{param($f) [IO.Path]::GetFileNameWithoutExtension($f).Split('-')[0]}
$targets=[string[]]@("$root/GBA/BPGJ00-leaf.sav","$root/GBA/BPGJ01-leaf.sav","$root/NDS/IRBJ00-black.sav")
$targets=[string[]]($targets+@("$root/GBA/AXPE00-sapphire.sav","$root/GBA/AXPE01-sapphire.sav"))
$targets=[string[]]($targets+@("$root/NDS/IRAJ01-white.sav","$root/NDS/IRDJ00-white2.sav"))
$targets=[string[]]($targets+@("$root/NDS/IPGJ00-silver.sav","$root/NDS/IPGE00-silver.sav"))
foreach($case in @(
 @('Pokemon - SoulSilver Version (Japan)-20270101-175129-834.sav',524288,'NDS',7),
 @('IPGJ00-silver-20270101-175129-834.sav',524288,'NDS',7),
 @('精灵宝可梦 白_ver.2.1.8.sav',524288,'NDS',5),
 @('精灵宝可梦 白 2_ver.2.1.8.sav',524288,'NDS',6),
 @('宝可梦 蓝宝石 美版 1.1.sav',131088,'GBA',4),
 @('宝可梦 蓝宝石 美版.sav',131088,'GBA',-1),
 @('宝可梦 蓝宝石 美版 1.2.sav',131072,'GBA',-1),
 @('宝可梦 黑 日版 Rev 0.sav',524288,'NDS',2),
 @('POKEMON_LEAF_BPGJ00.sav',131072,'GBA',0),
 @('leaf_bpgj01.SAV',131072,'GBA',1),
 @('leaf_BPGJ00 (2).sav',131072,'GBA',0),
 @('leaf_BPGJ.sav',131072,'GBA',-1),
 @('pokemon_IRBJ.sav',524288,'NDS',2),
 @('IRBJ00-black.sav',524288,'NDS',2),
 @('leaf_BPGJ00.sav',524288,$null,-1),
 @('unknown.sav',524288,'NDS',-1),
 @('unknown.sav',131072,'GBA',-1)
)){
 $inputPath=[string](Join-Path $root $case[0])
 [IO.File]::WriteAllBytes($inputPath,[byte[]]::new($case[1]))
 $arguments=[object[]]@($inputPath,[string]$root,$targets,$ids,$null)
 $matched=$matcher.Invoke($null,$arguments)
 $expected=if($case[3] -ge 0){$targets[$case[3]]}else{$null}
 if($matched -ne $expected -or $arguments[4] -ne $case[2]){throw "Match failed $inputPath $matched $($arguments[4])"}
}
'Battery platform, filename and game revision matching OK'
$copy=[string](Join-Path $root 'NDS/renamed.sav')
$import.Invoke($null,@($legacy,$copy))
if([IO.File]::ReadAllText($copy) -ne 'legacy' -or !(Test-Path -LiteralPath $legacy)){throw 'Copy failed'}
foreach($platform in 'GBA','NDS'){
 $current=[string](Join-Path $root "$platform/active.sav")
 [IO.File]::WriteAllText($current,'active')
 $previous=$null
 foreach($value in 'first','second'){
  $external=[string](Join-Path $root "$value.sav")
  [IO.File]::WriteAllText($external,$value)
  $result=$import.Invoke($null,@($external,$current))
  if($result -eq $previous -or [IO.File]::ReadAllText($current) -ne 'active' -or
     [IO.File]::ReadAllText($result) -ne $value -or [IO.File]::ReadAllText("$result.txt") -ne "$value.sav"){
   throw "Import backup $platform"
  }
  $previous=$result
 }
}
foreach($bad in ,@([string]$instant,($copy+'2.sav'))){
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
