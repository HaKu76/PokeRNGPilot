param([ValidateSet('zh','en')][string]$Locale='zh')
$ErrorActionPreference='Stop'
# UI.English is static readonly. The release JIT can inline its first value,
# so a second pass in the same process would silently test the same language.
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
    $search.Text=$moves[22]
    (Find-HistoryControl 'SpeciesMove1').PerformClick()
    $mon[0]=7;$mon[1]=789;$mon[2]=25
    $observe.Invoke($panel,@($mon.PSObject.BaseObject,$true))
    $refresh=$t.GetField('refreshSpecies',$f)
    $refresh.GetValue($panel).Invoke()
    if($search.Text -ne $moves[22] -or $items.SelectedItem -ne $species[0] -or !$description.Text.Contains($moves[22])){throw "Lost search or detail $code"}
    $search.Clear()
    if(!$items.Items.Contains($species[6])){throw "Missing new opponent $code"}
    $mon[0]=1;$mon[1]=790;$mon[2]=70
    $observe.Invoke($panel,@($mon.PSObject.BaseObject,$true))
    $refresh.GetValue($panel).Invoke()
    foreach($i in 0,1){
     if(!(Find-HistoryControl "SpeciesMove$i").Text.Contains('*')){throw "Missing old move marker $code $i"}
    }
    $rows=$t.GetField('foeMoves',$f).GetValue($panel)[[long]1]
    $rows[0].lastLevel=1
    $rows[1].lastLevel=70
    $mon[2]=71
    $observe.Invoke($panel,@($mon.PSObject.BaseObject,$true))
    $refresh.GetValue($panel).Invoke()
    foreach($i in 0,1){
     if((Find-HistoryControl "SpeciesMove$i").Text.Contains('*')){throw "Stale old move marker $code $i"}
    }
    (Find-HistoryControl 'SpeciesBack').PerformClick()
    if($refresh.GetValue($panel)){throw "Leaked history listener $code"}
    if(!$page.IsDisposed){throw "Back $code"}
    if(!([IO.File]::ReadAllText("$tmp/$key.tsv").Contains("M"+[char]9+"1"+[char]9+"..+..."))){throw "Persisted marking $code"}
    # Rotom changes secondary type only in Gen V. Replay the log before
    # reading the title, then switch appliances without closing the browser.
    $trainer=if($code -eq 'CPUJ'){444}else{555}
    $rotom=[long[]]::new(41)
    $rotom[0]=479;$rotom[1]=123;$rotom[2]=40;$rotom[11]=26
    foreach($i in 4..10){$rotom[$i]=50}
    foreach($i in 32..38){$rotom[$i]=6}
    $rotom[40]=1
    $snapshot=[string[]]@('1',"$trainer",'-','-','-','-','-','-',($rotom -join ' '),'0 -1')
    $panel.UpdateTeam($snapshot,$null)
    $reopen.Invoke($panel,@($key))
    $reopen.Invoke($panel,@($trainer.ToString('X8')))
    $page=$t.GetMethod('TrackedSpeciesPage',$f).Invoke($panel,@(479))
    $hostForm.Controls.Add($page)
    $typeNames=$t.GetField('typeNames',$f).GetValue($panel)
    foreach($form in 1,2,0){
     if($form -ne 1){
      $rotom[40]=$form;$snapshot[8]=$rotom -join ' '
      $panel.UpdateTeam($snapshot,$null)
     }
     $secondary=if($code -eq 'CPUJ' -or !$form){7}else{8+$form}
     $suffix=$t.GetMethod('FormSuffix',$f).Invoke($panel,@([int](479*32+$form)))
     $title=(Find-HistoryControl 'SpeciesTitle').Text
     if($title -ne ($species[478]+$suffix+'    Lv. 40')){throw "Rotom form $code $form $title"}
     if((Find-HistoryControl 'SpeciesTypes').Text -ne ($typeNames[12]+' / '+$typeNames[$secondary])){throw "Rotom type $code $form"}
     $shot=[Drawing.Bitmap]::new(708,405)
     try{$page.DrawToBitmap($shot,$page.ClientRectangle)}finally{$shot.Dispose()}
    }
    $export=Join-Path $tmp "$key-forms.tsv"
    $entries=$t.GetMethod('EntriesWithMarks',$f).Invoke($panel,@())
    $events=@($entries | Where-Object {$_ -match "^F\s"})
    if($events.Count -ne 3){throw "Expected three form changes $key"}
    [IO.File]::WriteAllLines($export,[string[]]@($events[0],$events[1],"F`t$([Guid]::NewGuid().ToString('N'))`t479 31"))
    $reopen.Invoke($panel,@("$key-import"))
    $read=$t.GetMethod('ReadRecords',$f)
    foreach($pass in 1,2){
     $read.Invoke($panel,@($export.PSObject.BaseObject,$true))
     if($t.GetField('encounterForms',$f).GetValue($panel)[479] -ne 2 -or $t.GetField('orderedLog',$f).GetValue($panel).Count -ne 2){throw "Form import $key $pass"}
    }
    if(!$page.IsDisposed){throw "History browser retained previous trainer $key"}
    $individualKey="$key-individual"
    $reopen.Invoke($panel,@($individualKey))
    foreach($variant in 1,2){
     $rotom[1]=100+$variant;$rotom[2]=20+$variant;$rotom[40]=$variant
     $rotom[12]=if($variant -eq 1){33}else{22}
     $observe.Invoke($panel,@($rotom.Clone(),$true))
    }
    # Repeat an identical earlier snapshot after a form change.
    $rotom[40]=0
    $observe.Invoke($panel,@($rotom.Clone(),$true))
    $rotom[40]=2
    $observe.Invoke($panel,@($rotom.Clone(),$true))
    $reopen.Invoke($panel,@($key))
    $reopen.Invoke($panel,@($individualKey))
    $records=$t.GetField('records',$f).GetValue($panel)
    if($records.Count -ne 2){throw "Unexpected form identities $key"}
    foreach($item in $records.Values){
     $variant=[int]$item[1]-100
     $page=$t.GetMethod('EncounterPage',$f).Invoke($panel,@(479,$item.PSObject.BaseObject))
     $hostForm.Controls.Add($page)
     $suffix=$t.GetMethod('FormSuffix',$f).Invoke($panel,@([int](479*32+$variant)))
     if((Find-HistoryControl 'SpeciesTitle').Text -ne ($species[478]+$suffix+'    Lv. '+(20+$variant))){throw "Wrong form for PID $key $variant"}
     if((Find-HistoryControl 'SpeciesVisits').Text -ne ('PID  '+$item[1].ToString('X8'))){throw "Wrong PID $key"}
     $move=if($variant -eq 1){33}else{22}
     if((Find-HistoryControl 'SpeciesMove0').Tag -ne $move -or (Find-HistoryControl 'SpeciesMove1').Enabled){throw "Mixed move history $key"}
     $page.Dispose()
    }
    $counts=$t.GetField('encounterStats',$f).GetValue($panel)[1]
    $types=$counts.GetType().GetField('groups',$f).GetValue($counts)[1]
    if($code -eq 'IREJ' -and (!$types.ContainsKey(9) -or !$types.ContainsKey(10) -or $types.ContainsKey(7))){throw "Wrong form statistics $key"}
    $hostForm.Controls.Add($panel)
    $timer=[Windows.Forms.Timer]::new()
    $timer.Interval=100
    $script:browseError='Missing record dialog'
    $timer.add_Tick({
     $timer.Stop()
     $dialog=[Windows.Forms.Application]::OpenForms | Where-Object {$_.Modal} | Select-Object -First 1
     try{
      $list=$dialog.Controls|Where-Object {$_ -is [Windows.Forms.ListView]}
      $query=$dialog.Controls|Where-Object {$_ -is [Windows.Forms.TextBox]}
      $query.Text='00000065'
      if($list.Items.Count -ne 1 -or !$list.Items[0].Text.Contains($t.GetMethod('FormSuffix',$f).Invoke($panel,@(15329)))){throw "Wrong list name $key"}
      $list.Items[0].Selected=$true
      $list.GetType().GetMethod('OnItemActivate',$f).Invoke($list,@([EventArgs]::Empty))
      if($dialog.Controls.Find('SpeciesVisits',$true)[0].Text -ne 'PID  00000065'){throw "Activation $key"}
      $dialog.Controls.Find('SpeciesBack',$true)[0].PerformClick()
      if($query.Text -ne '00000065' -or $list.SelectedItems.Count -ne 1 -or $list.SelectedItems[0].SubItems[1].Text -ne '00000065'){throw "Return selection $key"}
      $script:browseError=''
     }catch{$script:browseError="$_"}finally{$dialog.Close()}
    })
    $timer.Start()
    try{$t.GetMethod('BrowseRecords',$f).Invoke($panel,@())}finally{$timer.Dispose()}
    if($script:browseError){throw $script:browseError}
    $panel.Size=[Drawing.Size]::new(300,180)
    $t.GetMethod('ShowEncounterStats',$f).Invoke($panel,@())
    $chart=$t.GetField('optionsPanel',$f).GetValue($panel)
    $bars=$chart.Controls.Find('EncounterBars',$true)[0]
    $nextGroup=$chart.Controls.Find('NextGroup',$true)[0]
    $back=$chart.Controls.Find('Back',$true)[0]
    $click=[Windows.Forms.Control].GetMethod('OnClick',$f)
    $nextGroup.PerformClick()
    $typeId=if($code -eq 'CPUJ'){7}else{9}
    $bar=$bars.Controls | Where-Object {$_.Tag -eq $typeId}
    $click.Invoke($bar,@([EventArgs]::Empty))
    if($bars.Controls.Count -ne 1 -or $bars.Controls[0].Tag -ne 479 -or $bars.Controls[0].AccessibleName -notmatch '100%'){throw "Type subset $key"}
    $click.Invoke($bars.Controls[0],@([EventArgs]::Empty))
    $dexPage=$t.GetField('dexPanel',$f).GetValue($panel)
    if(!$dexPage){throw "Chart dex link $key"}
    $dexPage.Dispose()
    $back.PerformClick()
    if($chart.IsDisposed -or $bars.Controls.Count -lt 2){throw "Type return $key"}
    foreach($step in 1..3){$nextGroup.PerformClick()}
    $click.Invoke($bars.Controls[0],@([EventArgs]::Empty))
    if($bars.Controls.Count -ne 1 -or $bars.Controls[0].AccessibleName -notmatch '2 +100%'){throw "BST subset $key"}
    $back.PerformClick()
    $back.PerformClick()
    foreach($dex in 1..13){
     $rotom[0]=$dex;$rotom[1]=200+$dex;$rotom[40]=0
     $observe.Invoke($panel,@($rotom.Clone(),$true))
    }
    $t.GetMethod('ShowEncounterStats',$f).Invoke($panel,@())
    $chart=$t.GetField('optionsPanel',$f).GetValue($panel)
    $bars=$chart.Controls.Find('EncounterBars',$true)[0]
    foreach($height in 180,234,310){
     $panel.Height=$height
     $prevPage=$chart.Controls.Find('PreviousPage',$true)[0]
     $nextPage=$chart.Controls.Find('NextPage',$true)[0]
     while($prevPage.Enabled){$prevPage.PerformClick()}
     $all=@()
     do{
      foreach($bar in $bars.Controls){
       if($bar.Bottom -gt $bars.Height -or $all -contains $bar.Tag){throw "Chart clipping or duplicate $key $height"}
       $all+=$bar.Tag
      }
      if(!$nextPage.Enabled){break}
      $nextPage.PerformClick()
     }while($true)
     if($all.Count -ne 14){throw "Chart missing species $key $height $($all.Count)"}
    }
    $chart.Dispose()
    "Tracked species $key OK"
   }finally{$hostForm.Dispose();$panel.Dispose()}
 }
}finally{$language.SetValue($null,$original)}
