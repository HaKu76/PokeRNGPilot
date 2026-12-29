param([string]$Exe='build/check-static4.exe',[string]$HeaderRoot='roms')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$sf=[Reflection.BindingFlags]"Static,NonPublic"
$t=$a.GetType("Pilot")
$window=$a.GetType('Pilot+FieldWindow')
$session=$a.GetType('Pilot+DsSession')
function Get-Widget($name){$window.GetField($name,$f).GetValue($w)}
# Test each local visibility flag without showing or activating either window.
$state=[Windows.Forms.Control].GetMethod("GetState",$f)
$click=[Windows.Forms.Button].GetMethod("OnClick",$f)
function Test-LocalVisibility($control){$state.Invoke($control,@(2))}
function Assert-FrameRange($start,$size){
 $first=Get-Widget 'first'
 $count=Get-Widget 'count'
 if(!$first.Enabled -or !$count.Enabled -or $first.Value -ne $start -or $count.Value -ne $size){
  throw "$code expected $start + $size, got $($first.Value) + $($count.Value)"
 }
}
function Assert-RoamControls($active,$search){
 foreach($name in 'direction','buttonLabel','offset','offsetLabel'){
  if((Test-LocalVisibility (Get-Widget $name)) -eq $active){throw "$code unexpected $name in roamer mode $active"}
 }
 foreach($name in 'roamLimit','roamTries','roamAuto'){
  if((Test-LocalVisibility (Get-Widget $name)) -ne $active){throw "$code unexpected $name in roamer mode $active"}
 }
 if((Get-Widget 'lead').Enabled -eq $active){throw "$code lead setting not restored"}
 if((Test-LocalVisibility (Get-Widget 'seed')) -eq $search -or (Test-LocalVisibility (Get-Widget 'bootFrom').Parent) -ne $search){
  throw "$code wrong dates or Seed input"
 }
 if(!$active){
  if((Test-LocalVisibility (Get-Widget 'pidFirst')) -ne $search){throw "$code starter PID control not restored"}
  return
 }
 foreach($name in 'chatot','autoSave','pidFirst'){
  if(Test-LocalVisibility (Get-Widget $name)){throw "$code unexpected $name for roamer"}
 }
}
function Assert-RoamLayout($picture){
 $steps.PerformLayout()
 $shown=@($steps.Controls|Where-Object {$_.Visible})
 if((Get-Widget 'starterPicture').Visible -ne $picture){throw "$code wrong guide visibility"}
 if((Get-Widget 'guide').Visible -eq (Get-Widget 'gearPictures').Visible -or !(Get-Widget 'roamTries').Visible){throw "$code missing guide or attempts"}
 $auto=Get-Widget 'roamAuto'
 $label=Get-Widget 'roamLimit'
 $limit=Get-Widget 'roamTries'
 $next=Get-Widget 'roamSearch'
 if(!$auto.Visible -or $auto.Top -ne $label.Top -or $label.Top -ne $limit.Top -or
    $label.Text -notmatch '^(最多尝试次数|Max attempts)$' -or $limit.Left -lt $label.Right -or
    $auto.GetPreferredSize([Drawing.Size]::Empty).Width -gt $auto.Width){
  throw "$code attempts or auto rollover clipped $($auto.Text) $($auto.Bounds)"
 }
 if($next.Visible){
  $main=Get-Widget 'run'
  $team=Get-Widget 'game'
  if($main.Top -ne $next.Top -or $team.Top -ne $next.Top -or $team.Right -ge $next.Left -or $next.Right -ge $main.Left -or
     $next.Height -ne $main.Height -or (Get-Widget 'chatot').Visible){
   throw "$code follow-up must share the bottom action bar"
  }
  foreach($btn in $team,$next,$main){
   $text=[Windows.Forms.TextRenderer]::MeasureText($btn.Text,$btn.Font)
   if($text.Width+4 -gt $btn.Width){throw "$code clipped button $($btn.Text) $text $($btn.Bounds)"}
  }
 }
 foreach($k in 0..($shown.Count-1)){
  $c=$shown[$k]
  if(!$steps.ClientRectangle.Contains($c.Bounds)){throw "$code outside panel $($c.Text) $($c.Bounds)"}
  for($j=0;$j -lt $k;$j++){
   $b=$shown[$j]
   $overlap=[Drawing.Rectangle]::Intersect($c.Bounds,$b.Bounds)
   if($overlap.Width -gt 2 -and $overlap.Height -gt 2){throw "$code overlap $($c.Text) $($b.Text) $overlap"}
  }
  if($c -is [Windows.Forms.Label] -and $c.Text){
   $flags=[Windows.Forms.TextFormatFlags]::WordBreak -bor [Windows.Forms.TextFormatFlags]::NoPadding
   $need=[Windows.Forms.TextRenderer]::MeasureText($c.Text,$c.Font,[Drawing.Size]::new($c.Width,999),$flags)
   if($need.Height -gt $c.Height+2){throw "$code clipped $($c.Text) needs $need in $($c.Bounds)"}
  }
 }
}
function Test-RoamRecord($images,$position){
 # Synthetic snapshots only. No emulator, input, network or save files.
 $ram=$session.GetField('Bytes',$f).GetValue($ds)
 $reader=$session.GetField('Reader',$f).GetValue($ds)
 $base=$reader.GetType().GetField('profiles',$f).GetValue($reader)[$code][1]-0x2000000
 $record=$base+$(if($code.StartsWith('IRB')){0x8d10}else{0x8cfc})
 $data=$window.GetField('data',$f).GetValue($w)
 $process=[Diagnostics.Process]::GetCurrentProcess()
 $refresh=$window.GetMethod('RefreshDs',$f)
 $child=$session.GetField('Child',$f)
 $ready=$session.GetField('Ready',$f)
 $run=Get-Widget 'run'
 try{
  $jump=$window.GetMethod('JumpDs',$sf)
  $seed=$jump.Invoke($null,@([uint64]0x0370D5DD1D8E2322,[uint32]389,$true))
  $session.GetField('Seed',$f).SetValue($ds,$seed)
  $session.GetField('Id',$f).SetValue($ds,[uint32]3050217609)
  $window.GetField('identity',$f).SetValue($w,[uint32]3050217609)
  $window.GetField('sessionTimer5',$f).SetValue($w,[uint32]3074)
  $child.SetValue($ds,$process)
  $ready.SetValue($ds,$true)
  $ram[$base+0x7478]=2
  if($images[0]){
   # The communication prompts must relinquish their space to the door guide.
   $session.GetField('Seed',$f).SetValue($ds,[uint64]0x0370D5DD1D8E2322)
   $refresh.Invoke($w,$null)
   if(!(Get-Widget 'gearPictures').Visible -or (Get-Widget 'starterPicture').Visible -or $run.Enabled){
    throw "$code overlapping C-Gear and roamer guides"
   }
   $pictures=@((Get-Widget 'gearPictures').Controls|Where-Object { $_.GetType().Name -eq 'WaitingImage' })
   if($pictures.Count -ne 2 -or @($pictures|Where-Object {$_.Image.Width -ne 256 -or $_.Image.Height -ne 192}).Count){throw "$code wrong communication guides"}
   Assert-RoamLayout $false
   $session.GetField('Seed',$f).SetValue($ds,$seed)
  }
  # Withhold the final dialogue from this instance only, even if embedded.
  [BitConverter]::GetBytes([uint16]337).CopyTo($ram,$base+0x1af58)
  $final=$images[3]
  try{
   $images[3]=$null
   $refresh.Invoke($w,$null)
   if($run.Enabled){throw "$code enabled automation without the final dialogue"}
  }finally{$images[3]=$final}
  foreach($map in 344,337){
   [BitConverter]::GetBytes([uint16]$map).CopyTo($ram,$base+0x1af58)
   $refresh.Invoke($w,$null)
   if(!(Get-Widget 'live').Text.Contains("389 / $($data[$position])")){throw "$code missing live PID frame"}
   if(!$images[0] -or !$images[1] -or !$images[3] -or (!$images[2] -and $code[3] -ne 'I')){
    if($run.Enabled){throw "$code enabled automation without guides"}
    return
   }
   $phase=if($map -eq 344){0}else{3}
   if(!$run.Enabled -or (Get-Widget 'starterPicture').Image -ne $images[$phase]){throw "$code wrong prompt on map $map"}
   Assert-RoamLayout $true
  }
  $window.GetField('roamStartMap',$f).SetValue($w,337)
  $window.GetField('roamStartSeed',$f).SetValue($w,$seed)
  $window.GetField('roamActual',$f).SetValue($w,983)
  $window.GetField('roamMin',$f).SetValue($w,983)
  $refresh.Invoke($w,$null)
  $refresh.Invoke($w,$null)
  $candidate=Get-Widget 'roamCandidate'
  if((Get-Widget 'status').Text -notmatch '(未命中|Miss).*918.*983.*\+65' -or (Get-Widget 'rail').Index -ne 2 -or
     !(Get-Widget 'roamSearch').Visible -or (Get-Widget 'roamNext') -lt 983 -or !$candidate -or !$candidate[8] -or
     $candidate[0] -ne (Get-Widget 'roamNext') -or !$run.Enabled -or (Get-Widget 'live').Text -notmatch 'Timer0 0C02'){
   throw "$code lost miss after rollback: $((Get-Widget 'status').Text)"
  }
  Assert-RoamLayout $true
  $q=Get-Widget 'query'
  $original=[uint32[]]$q.Clone()
  try{
   # This candidate must survive disjoint nature, gender, ability, Hidden Power,
   # shiny subtype and IV filters, even beyond the original PID range.
   $q[8]=1 -shl (($candidate[10]+1)%25)
   $q[9]=0x02020001
   $q[10]=3-$candidate[8]
   $q[45]=$q[45] -bor 1280
   $q[14]=$q[20]=(($candidate[5] -band 31)+1)%32
   $q[6]=1
   $before=$q -join ','
   $frame=$window.GetMethod('NextRoamFrame',$f).Invoke($w,@([int]$position))
   if($frame -ne $candidate[0] -or (Get-Widget 'roamCandidate')[1] -ne $candidate[1] -or
      ($q -join ',') -ne $before){throw "$code shiny rollover inherited or modified filters"}
  }finally{$original.CopyTo($q,0)}
  $follow=Get-Widget 'roamSearch'
  $originalText=$follow.Text
  $teamPanel=Get-Widget 'cubeParty'
  $wasVisible=$teamPanel.Visible
  try{
   $follow.Text=if($english){'Try 1000000'}else{'顺延 1000000'}
   foreach($shown in $false,$true){
    $teamPanel.Visible=$shown
    $window.GetMethod('LayoutSteps',$f).Invoke($w,$null)
    Assert-RoamLayout $true
   }
  }finally{$teamPanel.Visible=$wasVisible;$follow.Text=$originalText;$window.GetMethod('LayoutSteps',$f).Invoke($w,$null)}
  $ram[$base+0x7478]=3
  [BitConverter]::GetBytes([uint16]65535).CopyTo($ram,$record)
  $ram[$record+2]=$data[$position+10]
  [BitConverter]::GetBytes($data[$position+1]).CopyTo($ram,$record+8)
  [BitConverter]::GetBytes([uint16]$data[$position+2]).CopyTo($ram,$record+12)
  $ram[$record+14]=100
  $ram[$record+16]=40
  $ram[$record+18]=1
  # The live stream is already past the actual generation frame.
  $session.GetField('Seed',$f).SetValue($ds,$jump.Invoke($null,@([uint64]0x0370D5DD1D8E2322,[uint32]953,$true)))
  foreach($different in 1,0){
   [BitConverter]::GetBytes([uint32]($data[$position+5] -bxor $different)).CopyTo($ram,$record+4)
   $refresh.Invoke($w,$null)
   $result=if($different){if($english){'Mismatch'}else{'与目标不符'}}else{if($english){'Matched'}else{'已命中'}}
   if($run.Enabled -or (Get-Widget 'roamSearch').Visible -or (Get-Widget 'rail').Index -ne 2 -or !(Get-Widget 'status').Text.Contains($result)){
    throw "$code failed $result check: $((Get-Widget 'status').Text)"
   }
   if(!$different -and (Get-Widget 'live').Text -notmatch '(生成 PID 帧|Generated PID frame)\s+918$'){throw "$code missing generation frame"}
   Assert-RoamLayout $true
  }
  $ram[$base+0x7478]=2
  $ram[$record+18]=0
  $session.GetField('Seed',$f).SetValue($ds,$seed)
  $refresh.Invoke($w,$null)
  if(!$run.Enabled -or (Get-Widget 'rail').Index -ne 1 -or (Get-Widget 'status').Text.Contains($result)){
   throw "$code retained the previous match after restoring a state"
  }
 }finally{$child.SetValue($ds,$null);$ready.SetValue($ds,$false);$process.Dispose()}
}
function Test-RunningPlan {
 # Simulate opening the calculator before the game, then starting the same
 # ROM from the library. The first poll must only bind, never start or close.
 $lib=$a.GetType('Library')
 $libraryStub=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($lib)
 $homeField=$t.GetField('Home',$f)
 $previous=$homeField.GetValue($pilot)
 $path=$session.GetField('Path',$f).GetValue($ds)
 $codes=[Collections.Generic.Dictionary[string,string]]::new()
 $codes.Add($path,$code)
 $owner=[Diagnostics.Process]::GetCurrentProcess()
 $plan=[datetime]'2026-02-01T09:59:26'
 $row=$table.CurrentCell.RowIndex
 try{
  $lib.GetField('codes',$f).SetValue($libraryStub,$codes)
  $lib.GetField('ptGame',$f).SetValue($libraryStub,$path)
  $lib.GetField('ptCode',$f).SetValue($libraryStub,$code)
  $lib.GetField('nds',$f).SetValue($libraryStub,$owner)
  $homeField.SetValue($pilot,$libraryStub)
  $window.GetField('dsClock',$f).SetValue($w,$plan)
  $window.GetField('waitingForExit',$f).SetValue($w,$true)
  $w.TopLevel=$false
  $setState.Invoke($w,@(2,$true))
  $window.GetMethod('PollDs',$f).Invoke($w,$null)
  if($session.GetField('Child',$f).GetValue($ds) -ne $owner -or (Get-Widget 'waitingForExit') -or
     (Get-Widget 'dsClock') -ne $plan -or $table.CurrentCell.RowIndex -ne $row -or !(Get-Widget 'run').Enabled -or
     (Get-Widget 'run').Text -notmatch '^(按计划重启|Restart)$' -or !(Get-Widget 'gearPictures').Visible){
   throw "$code failed to attach to a newly started session"
  }
 }finally{
  $setState.Invoke($w,@(2,$false))
  $session.GetField('Child',$f).SetValue($ds,$null)
  $window.GetField('dsClock',$f).SetValue($w,$null)
  $homeField.SetValue($pilot,$previous)
  $owner.Dispose()
  $window.GetMethod('SelectTarget',$f).Invoke($w,$null)
 }
}
function Test-RoamUI {
 $steps=Get-Widget 'Steps'
 # Make Visible and Dock participate in layout without a top-level window.
 (Get-Widget 'dsTimer').Stop()
 $steps.TopLevel=$false
 $setState=[Windows.Forms.Control].GetMethod('SetState',$f)
 $setState.Invoke($steps,@(2,$true))
 try{
  $modes=@($w.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton'}|Sort-Object Left)
  $cats=$window.GetField('categories',$f).GetValue($w)
  $index=$cats.IndexOf([uint32]6)
  $terrain=Get-Widget 'terrain'
  $images=$window.GetField('roamImages',$f).GetValue($w)
  # Italian combines the last two conversations in one prompt.
  if($code[3] -in 'D','F','I','J','O','S'){
   foreach($phase in 0..3){
    if($phase -eq 2 -and $code[3] -eq 'I'){continue}
    if(!$images[$phase] -or $images[$phase].Width -ne 256 -or $images[$phase].Height -ne 192){
     throw "$code missing roamer guide $phase"
    }
   }
  }
  $table=Get-Widget 'table'
  $expected=if($code.StartsWith('IRB')){641}else{642}
  $caption=if($english){'Roamers'}else{'游走'}
  if($index -lt 0 -or $terrain.Items[$index] -ne $caption){throw "$code missing $caption"}
  Assert-RoamControls $false $true
  (Get-Widget 'first').Value=7
  (Get-Widget 'count').Value=37
  (Get-Widget 'pickup').Value=2
  (Get-Widget 'pickupCount').Value=3
  $terrain.SelectedIndex=$index
  Assert-RoamControls $true $true
  Assert-FrameRange 0 2000
  if((Get-Widget 'pickup').Value -ne 0 -or (Get-Widget 'pickupCount').Value -ne 1 -or
     (Get-Widget 'roamTries').Value -ne 10){throw "$code bad roamer defaults"}
  Assert-RoamLayout $false
  $click.Invoke($modes[0],@([EventArgs]::Empty))
  Assert-RoamControls $true $false
  Assert-FrameRange 0 2000
  Assert-RoamLayout ($null -ne $images[0])
  $door=$images[0]
  try{
   $images[0]=$null
   $window.GetMethod('SelectTarget',$f).Invoke($w,$null)
   Assert-RoamLayout $false
  }finally{$images[0]=$door}
  (Get-Widget 'seed').Text='0370D5DD1D8E2322'
  $generate=$window.GetMethod('GenerateDs',$f)
  $generate.Invoke($w,$null)
  $data=$window.GetField('data',$f).GetValue($w)
  if($table.RowCount -ne 2000 -or $data[2] -ne $expected -or $data[871*11] -ne 918 -or $data[871*11+1] -ne 0x304F8D44){
   throw "$code wrong roamer generation"
  }
  $table.CurrentCell=$table[0,871]
  $window.GetMethod('SelectTarget',$f).Invoke($w,$null)
  Assert-RoamLayout ($null -ne $door)
  Test-RoamRecord $images (871*11)
  if($code -eq 'IRAJ'){Test-RunningPlan}
  (Get-Widget 'cubeParty').Visible=$false
  $window.GetMethod('LayoutSteps',$f).Invoke($w,$null)
  Assert-RoamLayout ($null -ne $door)
  (Get-Widget 'count').Value=2100
  $click.Invoke($modes[1],@([EventArgs]::Empty))
  Assert-RoamControls $true $true
  Assert-RoamLayout $false
  $terrain.SelectedIndex=0
  Assert-RoamControls $false $true
  Assert-FrameRange 7 37
  if((Get-Widget 'pickup').Value -ne 2 -or (Get-Widget 'pickupCount').Value -ne 3){throw "$code lost ordinary IV range"}
  $click.Invoke($modes[0],@([EventArgs]::Empty))
  if($table.RowCount){throw "$code restored an old roamer target"}
  $generate.Invoke($w,$null)
  if(!$table.RowCount){throw "$code failed to generate starters"}
  $terrain.SelectedIndex=$index
  Assert-FrameRange 0 2100
  Assert-RoamControls $true $false
  if($table.RowCount){throw "$code old starter still armed"}
 }finally{$setState.Invoke($steps,@(2,$false))}
}
function Test-JohtoRange($expected){
 $table=Get-Widget 'table'
 $modes=@($w.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton'}|Sort-Object Left)
 foreach($mode in 1,0){
  $click.Invoke($modes[$mode],@([EventArgs]::Empty))
  Assert-FrameRange $expected 1
  if($table.RowCount){throw "$code restored another starter's results"}
 }
}
function Test-JohtoTransfer($expected){
 $modes=@($w.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton'}|Sort-Object Left)
 $generate=$window.GetMethod('GenerateDs',$f)
 $table=Get-Widget 'table'
 $seed=Get-Widget 'seed'
 $seed.Text='080A0331'
 $generate.Invoke($w,$null)
 $goal=$window.GetField('data',$f).GetValue($w)
 if($table.RowCount -ne 1 -or $goal[0] -ne $expected){throw "$code did not generate exactly one frame"}
 $click.Invoke($modes[1],@([EventArgs]::Empty))
 $bounds=$window.GetField('bounds',$f).GetValue($w)
 foreach($k in 0..5){
  $iv=($goal[5] -shr (5*$k)) -band 31
  $bounds[0,$k].Value=$iv
  $bounds[1,$k].Value=$iv
 }
 foreach($size in 1,3){
  $start=if($size -eq 1){$expected}else{[Math]::Max(0,$expected-1)}
  (Get-Widget 'first').Value=$start
  (Get-Widget 'count').Value=$size
  $generate.Invoke($w,$null)
  $end=[DateTime]::UtcNow.AddSeconds(10)
  while(!$table.RowCount -and [DateTime]::UtcNow -lt $end){
   [Windows.Forms.Application]::DoEvents()
   Start-Sleep -Milliseconds 5
  }
  $query=$window.GetField('query',$f).GetValue($w)
  $data=$window.GetField('data',$f).GetValue($w)
  if($query[5] -ne $start -or $query[6] -ne $size -or !$table.RowCount){
   throw "$code search $start + $size, got $($query[5]) + $($query[6]) with $($table.RowCount) rows: $((Get-Widget 'summary').Text)"
  }
  $row=-1
  foreach($i in 0..($table.RowCount-1)){
   $j=11*$i
   if($data[$j] -lt $start -or $data[$j] -ge $start+$size){throw "$code search outside requested range"}
   if($data[$j+6] -eq 0x080A0331 -and $data[$j+1] -eq $goal[1]){$row=$i}
  }
  if($row -lt 0){throw "$code missing generated target in search"}
 }
 $table.CurrentCell=$table['origin',$row]
 $transfer=@($table.ContextMenuStrip.Items|Where-Object {$_.Text -in '带入生成器','Use in generator'})
 if($transfer.Count -ne 1){throw "$code missing generator transfer"}
 $transfer[0].PerformClick()
 Assert-FrameRange $expected 1
 $actual=$window.GetField('data',$f).GetValue($w)
 if($seed.Text -ne '080A0331' -or $table.RowCount -ne 1 -or $actual[1] -ne $goal[1] -or $actual[5] -ne $goal[5]){
  throw "$code failed search to generator transfer"
 }
 $click.Invoke($modes[1],@([EventArgs]::Empty))
 Assert-FrameRange $start 3
 if(!$table.RowCount){throw "$code lost search results"}
 $click.Invoke($modes[0],@([EventArgs]::Empty))
 Assert-FrameRange $expected 1
 foreach($k in 0..5){$bounds[0,$k].Value=0;$bounds[1,$k].Value=31}
}
function Test-JohtoFrames($index,$expected){
 if((Get-Widget 'table').RowCount -ne 0){throw 'Previous starter still armed'}
 $bytes=$session.GetField('Bytes',$f).GetValue($ds)
 $reader4=$session.GetField('Reader',$f).GetValue($ds)
 $address=$reader4.GetType().GetMethod('SeedAddress',$f).Invoke($reader4,@($false))
 $start=[uint32]@(0x040A023F,0x030A0219,0x080A0331)[$index]
 $word=[uint32](([uint64]1812433253*($start -bxor ($start -shr 30))+1) -band 4294967295L)
 [BitConverter]::GetBytes($start).CopyTo($bytes,$address+4)
 [BitConverter]::GetBytes($word).CopyTo($bytes,$address+8)
 $jump=$window.GetMethod('JumpDs',$sf)
 $refresh=$window.GetMethod('RefreshDs',$f)
 $session.GetField('Id',$f).SetValue($ds,[uint32]3050217609)
 $seedField=$session.GetField('Seed',$f)
 $seedField.SetValue($ds,[uint64]$start)
 $frame=if($english){'Frame  '}else{'当前帧  '}
 $live=Get-Widget 'live'
 $child=$session.GetField('Child',$f)
 $ready=$session.GetField('Ready',$f)
 $process=[Diagnostics.Process]::GetCurrentProcess()
 try{
  $child.SetValue($ds,$process)
  $ready.SetValue($ds,$true)
  $refresh.Invoke($w,$null)
  if(!$live.Text.EndsWith($frame+'0')){throw "No live frame before selection: $($live.Text)"}
  $child.SetValue($ds,$null)
  $modes=@($w.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton'}|Sort-Object Left)
  $click.Invoke($modes[0],@([EventArgs]::Empty))
  (Get-Widget 'seed').Text=$start.ToString('X8')
  Assert-FrameRange $expected 1
  $window.GetMethod('GenerateDs',$f).Invoke($w,$null)
  $table=Get-Widget 'table'
  if($table.RowCount -ne 1){throw "No Johto row: $((Get-Widget 'summary').Text)"}
  $table.CurrentCell=$table[0,0]
  $window.GetMethod('SelectTarget',$f).Invoke($w,$null)
  $child.SetValue($ds,$process)
  $ready.SetValue($ds,$true)
  $trigger=if($english){'A at 0    Remaining 0'}else{'第 0 帧按 A    剩余 0'}
  foreach($n in 0,12,0){
   $seedField.SetValue($ds,$jump.Invoke($null,@([uint64]$start,[uint32]$n,$false)))
   $refresh.Invoke($w,$null)
   if(!$live.Text.Contains($start.ToString('X8')) -or !$live.Text.Contains($frame+$n) -or
      (Test-LocalVisibility (Get-Widget 'chatot')) -or
      (Get-Widget 'run').Enabled -ne ($n -eq 0) -or ($n -eq 0 -and !$live.Text.EndsWith($trigger))){
    throw "Unexpected Johto frame $n for slot $index : $($live.Text)"
   }
   $size=[Windows.Forms.TextRenderer]::MeasureText($live.Text,$live.Font,[Drawing.Size]::new(273,999),[Windows.Forms.TextFormatFlags]::WordBreak)
   if($size.Height -gt 60){throw "Clipped Johto frame text: $($live.Text)"}
  }
  if($index -eq 2){
   # Real IPGJ snapshot after one extra advance and opening the machine.
   # The MT buffer has changed, but the initial Seed and frame are recoverable.
   [BitConverter]::GetBytes([uint32]0x403CC104).CopyTo($bytes,$address)
   [BitConverter]::GetBytes([uint32]0xFCD5BBE6L).CopyTo($bytes,$address+4)
   [BitConverter]::GetBytes([uint32]0x2BE793CC).CopyTo($bytes,$address+8)
   $seedField.SetValue($ds,[uint64]0x403CC104)
   $refresh.Invoke($w,$null)
   if(!$live.Text.Contains('080A0319') -or !$live.Text.Contains($frame+'13')){throw "Wrong frame after opening: $($live.Text)"}
  }
 }finally{$child.SetValue($ds,$null);$ready.SetValue($ds,$false);$process.Dispose()}
}
$topPixels=$window.GetMethod('TopPixels',$sf)
# Replay the actual GPU buffers at Yes, No and Yes again. Each pair contains
# a top and bottom screen (256 x 192 x 4). The button outlines animate.
$match=$window.GetMethod('IsBwChoice',$sf)
$observations=(Get-Content -Raw -Encoding UTF8 tests/nds-scenes.json|ConvertFrom-Json).PSObject.Properties.Name
$stream=[IO.File]::OpenRead("$PSScriptRoot\nds_bw\choice-frames.gz")
$gzip=[IO.Compression.GZipStream]::new($stream,[IO.Compression.CompressionMode]::Decompress)
$reader=[IO.BinaryReader]::new($gzip)
try{
 foreach($code in 'IRBJ','IRBO','IRAO'){
  $dex=if($code -eq 'IRAO'){501}else{498}
  foreach($stage in 'yes','no','again'){
   $upper=[int[]]::new(49152)
   [Buffer]::BlockCopy($reader.ReadBytes(196608),0,$upper,0,196608)
   $lower=$reader.ReadBytes(196608)
   if($lower.Length -ne 196608){throw 'Truncated BW sample'}
   foreach($i in 0..2){
    $target=495+3*$i
    $image=[Drawing.Image]::FromFile("$pwd\assets\guides\$code\static-0-0-$i-$target.png")
    try{$actual=$match.Invoke($null,@($upper,$lower,$image))}finally{$image.Dispose()}
    if($actual -ne ($target -eq $dex -and $stage -ne 'no')){throw "Wrong BW answer $code $stage $target"}
   }
  }
 }
 if($gzip.ReadByte() -ne -1){throw 'Extra BW sample'}
}finally{$reader.Dispose();$gzip.Dispose();$stream.Dispose()}
$menu=$a.GetType('Pilot+FieldWindow+ContinuePlan4').GetMethod('ContinueSelected',$sf)
foreach($fixture in Get-ChildItem tests/fixtures/lake -Filter '*.png'){
 $image=[Drawing.Image]::FromFile($fixture.FullName)
 try{
  $pixels=$topPixels.Invoke($null,(,$image))
  if($menu.Invoke($null,(,$pixels)) -ne $fixture.Name.StartsWith('continue')){
   throw "Wrong menu recognition $($fixture.Name)"
  }
 }finally{$image.Dispose()}
}
foreach($english in $false,$true){
 # UI.English is static readonly. Use fresh JIT code for each language.
 $a=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Exe).Path))
 $t=$a.GetType('Pilot')
 $window=$a.GetType('Pilot+FieldWindow')
 $session=$a.GetType('Pilot+DsSession')
 $topPixels=$window.GetMethod('TopPixels',$sf)
 $a.GetType("UI").GetField("English",$sf).SetValue($null,$english)
 $pilot=[Activator]::CreateInstance($t)
 try{
  foreach($rom in Get-ChildItem $HeaderRoot -Recurse -Filter '*.nds'){
   $stream=$rom.OpenRead()
   try{$header=[byte[]]::new(32);[void]$stream.Read($header,0,32)}finally{$stream.Dispose()}
   $code=[Text.Encoding]::ASCII.GetString($header,12,4)
   if($code -notmatch '^(ADA|APA|CPU|IPK|IPG|IRB|IRA|IRE|IRD)'){continue}
   $ds=$session.GetConstructors($f)[0].Invoke(@($null,$code,$rom.FullName,0))
   $w=$window.GetConstructors($f)[0].Invoke(@($pilot,$false,$null,$ds))
   try{
    $species=Get-Widget 'species'
    if($species.Items.Count -lt 3){throw "$code missing starters"}
    if($code.StartsWith('IP')){Assert-FrameRange 0 1}
    elseif(!$code.StartsWith('IR')){Assert-FrameRange 0 1000}
    if($code -eq 'APAJ'){
     $w.PerformLayout()
     $modes=@($w.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton'}|Sort-Object Left)
     $time=Get-Widget 'staticTime4'
     if(!(Test-LocalVisibility $time) -or $time.Enabled -or $time.Right -gt (Get-Widget 'first').Left){throw 'Search layout'}
     $click.Invoke($modes[0],@([EventArgs]::Empty))
     if((Test-LocalVisibility $time) -or !(Test-LocalVisibility (Get-Widget 'seed'))){throw 'Generator layout'}
     $click.Invoke($modes[1],@([EventArgs]::Empty))
     if(!(Test-LocalVisibility $time) -or (Test-LocalVisibility (Get-Widget 'seed'))){throw 'Search layout after switching'}
    }
    $previous=$null
    foreach($i in 0..2){
     if($code.StartsWith('IP')){
      $dexList=$window.GetField('dex',$f).GetValue($w)
      $johto=$dexList.IndexOf([uint32](152+3*$i))
      if($johto -lt 0 -or ($i -eq 0 -and $species.SelectedIndex -ne $johto)){throw "Wrong starter for $code"}
      $species.SelectedIndex=$johto
      Test-JohtoRange (4*$i)
     }else{$species.SelectedIndex=$i}
     $key=$window.GetMethod('StaticSceneKey',$f).Invoke($w,$null)
     $image=$window.GetMethod('StaticSceneImage',$f).Invoke($w,$null)
     if(!$key){throw "Missing key $code $i"}
     $offsets=$window.GetField('StaticOffsets',$sf).GetValue($null)
     $path="assets/guides/$code/$key.png"
     if(!(Test-Path -LiteralPath $path)){
      if($observations -contains "$code/$key"){throw "Lost verified reference $code $key"}
      if($image -or $offsets.ContainsKey("$code/$key")){throw "Unexpected fallback $code $key"}
      continue
     }
     $height=if($code.StartsWith('IR')){384}else{192}
     $expected=if($code.StartsWith('IP')){4*$i}else{0}
     if(!$image -or $image.Width -ne 256 -or $image.Height -ne $height){throw "Missing $code $key"}
     if(!$offsets.ContainsKey("$code/$key") -or $offsets["$code/$key"] -ne $expected){throw "Missing offset $key"}
     $pixels=$window.GetMethod('TopPixels',$sf).Invoke($null,(,$image))
     if($code.StartsWith('IR')){
      $bottom=$image.Clone([Drawing.Rectangle]::new(0,192,256,192),$image.PixelFormat)
      try{$raw=$topPixels.Invoke($null,(,$bottom))}finally{$bottom.Dispose()}
      $bytes=[byte[]]::new(256*192*4)
      [Buffer]::BlockCopy($raw,0,$bytes,0,$bytes.Length)
      $match=$window.GetMethod('IsBwChoice',$sf)
      if(!$match.Invoke($null,@($pixels,$bytes,$image))){throw "BW prompt rejected $code $key"}
      if($previous -and $match.Invoke($null,@($previous,$bytes,$image))){throw "Wrong BW starter accepted $code $key"}
      [Array]::Clear($bytes,92*256*4,40*256*4)
      if($match.Invoke($null,@($pixels,$bytes,$image))){throw "Missing BW selection accepted $code $key"}
      $previous=$pixels
      continue
     }
     if($code.StartsWith('IP')){
      if(!$window.GetMethod('AtMachine4',$sf).Invoke($null,@($pixels,$pixels))){throw "Machine $key"}
      if($code -eq 'IPGJ'){Test-JohtoFrames $i $expected}
      Test-JohtoTransfer $expected
      continue
     }
     $matcher=$window.GetMethod('IsDpChoice',$sf)
     if(!$matcher.Invoke($null,@($pixels,$pixels))){throw "Cannot match $code $key"}
     if($previous -and $matcher.Invoke($null,@($previous,$pixels))){throw "Accepted wrong starter $code $key"}
     $previous=$pixels
    }
    if($code -match '^IR[AB]'){Test-RoamUI}
    if($code -match '^IR[DE]' -and ((Get-Widget 'roamTries') -or $window.GetField('categories',$f).GetValue($w).Contains([uint32]6))){
     throw "$code Black/White roamer controls leaked into B2W2"
    }
    if($code.StartsWith('IP')){
     $species.SelectedIndex=$dexList.IndexOf([uint32]1)
     Assert-FrameRange 0 1000
     (Get-Widget 'first').Value=27
     (Get-Widget 'count').Value=313
     $species.SelectedIndex=$dexList.IndexOf([uint32]155)
     Assert-FrameRange 4 1
     (Get-Widget 'first').Value=19
     (Get-Widget 'count').Value=6
     (Get-Widget 'terrain').SelectedIndex=1
     Assert-FrameRange 27 313
     (Get-Widget 'terrain').SelectedIndex=0
     Assert-FrameRange 0 1
     $species.SelectedIndex=$dexList.IndexOf([uint32]252)
     Assert-FrameRange 27 313
    }
   }finally{$w.Dispose()}
   Write-Output "$code $($header[30]) English=$english"
  }
 }finally{$pilot.Dispose()}
}
