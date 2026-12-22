param([string]$Exe='build/Nds/PokeRNGPilot.exe')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$sf=[Reflection.BindingFlags]"Static,NonPublic"
$t=$a.GetType("Pilot")
$p=[Activator]::CreateInstance($t)
$t.GetField('romCode',$f).SetValue($p,'AXPJ')
$library=$a.GetType('Library')
$gameLibrary=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($library)
$library.GetField('pilot',$f).SetValue($gameLibrary,$p)
$rom="fixture.gba"
$codes=[Collections.Generic.Dictionary[string,string]]::new()
$codes.Add($rom,'AXPJ')
$library.GetField('codes',$f).SetValue($gameLibrary,$codes)
$t.GetField('Home',$f).SetValue($p,$gameLibrary)
$t.GetField('staticPath',$f).SetValue($p,$rom)
$t.GetMethod('BuildStarter' ,$f).Invoke($p,$null)
$w=$t.GetField('starterWindow',$f).GetValue($p)
$w.Opacity=0;$w.ShowInTaskbar=$false;$w.Show()
$grid=$w.Controls|Where-Object {$_ -is [Windows.Forms.ListView]}
try {
 $w.Controls['Shiny'].SelectedIndex=2
 foreach($c in $w.Controls){foreach($v in $c.Controls){if($v -is [Windows.Forms.NumericUpDown] -and $v.Maximum -eq 31 -and $v.Value -eq 0){$v.Value=30}}}
 $find=$w.Controls|Where-Object {$_.Text -eq '检索'}
 $find.PerformClick()
 $deadline=[datetime]::Now.AddSeconds(8)
 while(!$grid.Enabled -and [datetime]::Now -lt $deadline){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15}
 $sample=$grid.Items|Where-Object {$_.SubItems[1].Text -eq '23F29EC6'}
 if(!$sample -or $sample.SubItems[4].Text -ne '待定'){throw "Missing pending PID. Results $($grid.Items.Count)"}
 "AXPJ results $($grid.Items.Count)"
 $sample.Selected=$true
 $run=$t.GetField('starterRun',$f).GetValue($p)
 if($run.Text -ne '查 TID/SID'){throw $run.Text}
 $run.GetType().GetMethod('OnClick',$f).Invoke($run,@([EventArgs]::Empty))
 $pairs=$t.GetField('pairs',$f).GetValue($p)
 $pt=$pairs.GetType()
 $ids=$pt.GetField('grid',$f).GetValue($pairs)
 if($ids.RowCount -lt 1 -or $ids.Rows[0].Cells[3].Value -ne '方块'){throw 'ID planner routing failed'}
 $fix=$pt.GetField('fixTid',$f).GetValue($pairs)
 $fix.Checked=$true
 $pt.GetField('requestedTid',$f).GetValue($pairs).Value=33947
 $pt.GetMethod('SearchPid',$f).Invoke($pairs,$null)
 if(!$ids.RowCount -or $ids.Rows[0].Cells[1].Value -ne '33947' -or $ids.Rows[0].Cells[2].Value -ne '14767'){throw 'Fixed TID mismatch'}
 $t.GetField('loaded',$f).SetValue($p,$true)
 $t.GetField('data',$f).GetValue($p)[1]=[uint32]967804059
 $pt.GetField('returnTarget',$f).GetValue($pairs).PerformClick()
 if($grid.SelectedItems[0].SubItems[1].Text -ne '23F29EC6' -or $grid.SelectedItems[0].SubItems[4].Text -ne '方块' -or $run.Text -ne '选择 RTC'){throw 'ID -> static failed'}
 $t.GetField('loaded',$f).SetValue($p,$false)
 $t.GetField('data',$f).GetValue($p)[1]=0
 $t.GetMethod('OpenField',$f).Invoke($p,@($false))
 $wild=$t.GetField('field',$f).GetValue($p)
 $wt=$wild.GetType()
 $wt.GetField('shiny',$f).GetValue($wild).SelectedIndex=2
 $wt.GetField('count',$f).GetValue($wild).Value=20
 $wt.GetField('generate',$f).GetValue($wild).PerformClick()
 $table=$wt.GetField('table',$f).GetValue($wild)
 $go=$wt.GetField('run',$f).GetValue($wild)
 if(!$table.RowCount -or $go.Text -ne '查 TID/SID' -or !$go.Enabled){throw "Wild generation failed $($go.Text) $($table.RowCount)"}
 $go.PerformClick()
 if(!$pairs.Visible -or !$pt.GetField('wildTarget',$f).GetValue($pairs) -or !$ids.RowCount){throw 'Wild ID navigation failed'}
 $pt.GetField('returnTarget',$f).GetValue($pairs).PerformClick()
 $search=$wild.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton' -and $_.Text -eq '检索器'}
 $search.PerformClick()
 $bounds=$wt.GetField('bounds',$f).GetValue($wild)
 foreach($k in 0..5){$bounds[0,$k].Value=29}
 $wt.GetField('generate',$f).GetValue($wild).PerformClick()
 $deadline=[datetime]::Now.AddSeconds(10)
 while(!$wild.Enabled -and [datetime]::Now -lt $deadline){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15}
 if(!$table.RowCount -or $go.Text -ne '查 TID/SID' -or !$go.Enabled){throw "Wild search failed $($go.Text) $($table.RowCount)"}
 "AXPJ wild search $($table.RowCount) results"
 $wild.Dispose()
 $pairs.Dispose()
 $testPid=[uint32]0x23F29EC6
 $rows=[uint32[]]::new(128*6)
 foreach($kind in 2,1,0){
  $n=$t.GetMethod('FreeTidPlans',$sf).Invoke($null,@($testPid,$kind,[uint32]5000,$rows))
  if(!$n){throw 'No ID pairs'}
  foreach($i in 0..($n-1)){
   $j=6*$i
   $seed=$rows[$j];$frame=$rows[$j+1];$pair=$rows[$j+2]
   $state=$t.GetMethod('AdvanceSeed',$sf).Invoke($null,@($seed,$frame))
   $x=$t.GetMethod('NextSeed',$sf).Invoke($null,@($state))
   $y=$t.GetMethod('NextSeed',$sf).Invoke($null,@($x))
   if(($x -shr 16) -ne ($pair -shr 16) -or ($y -shr 16) -ne ($pair -band 65535)){throw 'SID/TID order'}
   $xor=($testPid -bxor ($testPid -shr 16) -bxor $pair -bxor ($pair -shr 16)) -band 65535
   if($xor -ge 8 -or ($kind -eq 2 -and $xor) -or ($kind -eq 1 -and !$xor)){throw 'Shiny mismatch'}
   if(!$i){"kind $kind n $n seed $($seed.ToString('X4')) frame $frame tid $($pair -band 65535) sid $($pair -shr 16) date $($rows[$j+4].ToString('X8')) time $($rows[$j+5].ToString('X4'))"}
  }
 }
}finally{$w.Dispose();$p.Dispose()}
