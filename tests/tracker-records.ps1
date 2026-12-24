$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType('Pilot+TeamPanel')
$f=[Reflection.BindingFlags]'Instance,Public,NonPublic'
foreach($en in $false,$true){
 $a.GetType('UI').GetField('English','Static,NonPublic').SetValue($null,$en)
 $owner=[Windows.Forms.Form]::new()
 $p=[Activator]::CreateInstance($t,@('BPEJ'))
 $owner.Controls.Add($p)
 foreach($id in 0,1,8){
  $m=New-Object long[] 30
  $m[0]=1;$m[1]=$id;$m[2]=5
  $t.GetMethod('Observe',$f).Invoke($p,@($m.PSObject.BaseObject,$true))
 }
 $timer=[Windows.Forms.Timer]::new()
 $timer.Interval=100
 $script:err='no dialog'
 $timer.add_Tick({
  $timer.Stop()
  $d=[Windows.Forms.Application]::OpenForms[0]
  try{
   $list=$d.Controls|Where-Object {$_ -is [Windows.Forms.ListView]}
   $bar=$d.Controls|Where-Object {$_ -is [Windows.Forms.FlowLayoutPanel]}
   $txt=$d.Controls|Where-Object {$_ -is [Windows.Forms.TextBox]}
   if($txt.Right -ge $bar.Left -or $bar.Right -gt $d.ClientSize.Width -or $list.Items.Count -ne 3){throw "layout $($txt.Bounds) $($bar.Bounds) $($list.Items.Count)"}
   $bar.Controls[1].Checked=$true
   if($list.Items.Count -ne 2){throw 'filter'}
   $txt.Text='00000001'
   if($list.Items.Count -ne 1){throw 'combined'}
   $script:err=''
  }catch{$script:err="$_"}finally{$d.Close()}
 })
 $timer.Start()
 $t.GetMethod('BrowseRecords',$f).Invoke($p,@())
 $timer.Dispose();$owner.Dispose()
 if($script:err){throw $script:err}
 "Record filter OK en=$en"
}
