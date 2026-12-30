param([string]$Exe="build/Nds/PokeRNGPilot.exe",[switch]$LeafGreen)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$t=$a.GetType("Pilot")
$p=[Activator]::CreateInstance($t)
$t.GetField('romCode',$f).SetValue($p,$(if($LeafGreen){"BPGJ"}else{"BPRJ"}))
$t.GetMethod('BuildStarter',$f).Invoke($p,$null)
$w=$t.GetField('starterWindow',$f).GetValue($p)
$grid=$w.Controls | Where-Object {$_ -is [Windows.Forms.ListView]}
$w.ShowInTaskbar=$false
$w.Opacity=0
$w.Show()
$row=[Windows.Forms.ListViewItem]::new([string[]]@('DC299E9F','1E9A7A07','Jolly','F','Square','30','31','31','30','31','31','2','Grass'))
$row.Tag=[Convert]::ToUInt32('DC299E9F',16)
[void]$grid.Items.Add($row)
$row.Selected=$true
try{
 $grid.GetType().GetMethod('OnDoubleClick',$f).Invoke($grid,@([EventArgs]::Empty))
 $tools=$t.GetField('staticTools',$f).GetValue($p)
 $panel=$tools.Controls['SeedStep']
 $preview=$panel.GetType().GetField('seedImage',$f).GetValue($panel)
 if(!$preview.Visible -or !$preview.Image -or $preview.Height -le 0){throw 'Missing Seed Bot title image'}
 if($LeafGreen){'BPGJ Seed Bot title image OK';return}
 $list=$panel.Controls['Origins']
 $cap=$panel.Controls['SeedCap']
 if($cap.Value -ne 100000 -or $list.Items.Count -ne 0 -or $panel.Controls['Launch'].Enabled){throw 'Max Advances failed'}
 $multi=$panel.GetType().GetField('multiple',$f).GetValue($panel)
 $cap.Value=111405
 if($multi.Visible){throw 'Single seed offers multi match'}
 if($list.Items.Count -ne 1 -or $list.Items[0].Text -ne 'C8D0'){throw 'Limit must be inclusive'}
 $cap.Value=1000000
 if(!$multi.Visible){throw 'Missing multi match'}
 if(!$panel.Visible -or $list.Items.Count -lt 2){throw "Missing Seed choices"}
 $advance=$t.GetMethod('AdvanceSeed',[Reflection.BindingFlags]'Static,NonPublic')
 foreach($item in $list.Items){
  $distance=[uint32]($item.SubItems[1].Text.Replace(',',''))
  if($advance.Invoke($null,@([uint32]$item.Tag,$distance)) -ne $row.Tag){throw "Bad target"}
 }
 $lookup=$t.GetMethod('BootOrigins',[Reflection.BindingFlags]'Static,NonPublic')
 foreach($s in 0,1,65535){
  foreach($distance in 0,1,1000000){
   $target=$advance.Invoke($null,@([uint32]$s,[uint32]$distance))
   $found=@($lookup.Invoke($null,@($target,$false,[uint32]$distance)))
   if($found[0] -ne $s){throw "Index boundary failed $s $distance"}
  }
 }
 $boot=[uint32]$list.Items[1].Tag
 $n=[uint32]($list.Items[1].SubItems[1].Text.Replace(',',''))
 $mask=New-Object byte[] 65536
 $mask[$boot]=1
 $panel.GetType().GetField('mask',$f).SetValue($panel,$mask)
 $panel.GetType().GetField('source',$f).SetValue($panel,$w)
 $t.GetField('data',$f).GetValue($p)[0]=$advance.Invoke($null,@($boot,[uint32]2))
 $t.GetField('nativeAdvances',$f).SetValue($p,[uint32]2)
 $panel.EndSeed(24,$boot)
 if($panel.Visible -or $t.GetField('guidePage',$f).GetValue($p) -ne 1){throw 'Not on wait page'}
 if($w.Controls['Seed'].Text -ne $boot.ToString('X8') -or $w.Controls['InitialAdvances'].Value -ne $n -or $grid.SelectedItems[0].SubItems[1].Text -ne '1E9A7A07'){throw 'Transfer failed'}
 $pics=$tools.Controls | ForEach-Object {$_.Controls} | Where-Object {$_ -is [Windows.Forms.PictureBox] -and $_.Visible}
 if(!$pics -or !$pics.Image){throw 'Missing waiting image'}
 "BPRJ seed, advances, matching second result and waiting screen OK"
}finally{$w.Dispose();$p.Dispose()}

$p=[Activator]::CreateInstance($t)
$t.GetField('romCode',$f).SetValue($p,'BPRJ')
$library=$a.GetType('Library')
$gameLibrary=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($library)
$library.GetField('pilot',$f).SetValue($gameLibrary,$p)
$rom="fixture.gba"
$codes=[Collections.Generic.Dictionary[string,string]]::new()
$codes.Add($rom,'BPRJ')
$library.GetField('codes',$f).SetValue($gameLibrary,$codes)
$t.GetField('Home',$f).SetValue($p,$gameLibrary)
$t.GetField('staticPath',$f).SetValue($p,$rom)
 $t.GetMethod('OpenField',$f).Invoke($p,@($false))
 $wild=$t.GetField('field',$f).GetValue($p)
 $wt=$wild.GetType()

 $table=$wt.GetField('table',$f).GetValue($wild)
 $go=$wt.GetField('run',$f).GetValue($wild)
 $search=$wild.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton' -and $_.Text -eq '检索器'}
 $search.PerformClick()
 $bounds=$wt.GetField('bounds',$f).GetValue($wild)
 foreach($k in 0..5){$bounds[0,$k].Value=29}
 $wt.GetField('generate',$f).GetValue($wild).PerformClick()
 $deadline=[datetime]::Now.AddSeconds(10)
 while(!$wild.Enabled -and [datetime]::Now -lt $deadline){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15}

 "rows $($table.RowCount) button $($go.Text)"
 $j=$wt.GetProperty("Selected",$f).GetValue($wild,$null)
 $data=$wt.GetField('data',$f).GetValue($wild)
 $pidWanted=$data[$j+1]
 $go.PerformClick()
 $panel=$wt.GetField("rtc",$f).GetValue($wild)
 if(!$panel.Visible){throw "no wild seed panel"}
 $preview=$panel.GetType().GetField('seedImage',$f).GetValue($panel)
 if(!$preview.Visible -or !$preview.Image -or $preview.Height -le 0){throw 'Missing Seed Bot title image'}

 $list=$panel.Controls['Origins']
 $panel.Controls['SeedCap'].Value=1000000
 $origin=$list.SelectedItems[0].Text
 $panel.Controls['Transfer'].PerformClick()
 [Windows.Forms.Application]::DoEvents()
 $data=$wt.GetField('data',$f).GetValue($wild)
 if(!$table.RowCount -or $data[1] -ne $pidWanted){throw "PID changed ($pidWanted) to $($data[1])"}
 "BPRJ wild $origin $pidWanted OK"
 $wild.Dispose()
 $p.Dispose()
