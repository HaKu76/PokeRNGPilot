param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$code=$assembly.GetType("Library").GetMethod("Code",[Reflection.BindingFlags]'NonPublic,Static')
function Test-Header([string]$extension,[hashtable]$entries,[string]$expected) {
    $file=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()+$extension)
    try {
        $data=New-Object byte[] 16777216
        foreach($pair in $entries.GetEnumerator()){
            $bytes=$pair.Value
            if($bytes -is [string]){$bytes=[Text.Encoding]::ASCII.GetBytes($bytes)}
            $bytes.CopyTo($data,[int]$pair.Key)
        }
        [IO.File]::WriteAllBytes($file,$data)
        $result=$code.Invoke($null,@([string]$file))
        if([string]$result -cne $expected){throw "$extension expected $expected, got $result"}
    }finally{[IO.File]::Delete($file)}
}
foreach($id in 'AXVJ','AXPE','BPRD','BPGI','BPEJ'){Test-Header '.gba' @{172=$id} $id}
foreach($id in 'CPUJ','IPGE','IRBK','IREJ','IRBO','IRAO','IREO','IRDO'){Test-Header '.nds' @{12=$id} $id}
Test-Header '.gba' @{172='CPUJ'} ''
Test-Header '.nds' @{12='CPUO'} ''
Test-Header '.iso' @{0='GC6J';28=[byte[]](0xc2,0x33,0x9f,0x3d)} 'GC6J'
Test-Header '.rvz' @{0='RVZ';88='GXXE';116=[byte[]](0xc2,0x33,0x9f,0x3d)} 'GXXE'
Test-Header '.cci' @{256='NCSD';288=[byte[]](32,0,0,0);16640='NCCH';16720='CTR-P-A2BA'} 'A2BA'
Test-Header '.cxi' @{256='NCCH';336='CTR-P-EKJA'} 'EKJA'
Test-Header '.cci' @{256='NCSD'} ''

$dir=Split-Path (Resolve-Path $Exe).Path
$catalog=$assembly.GetType("Library").GetMethod("DiscDatabase",[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,@("$dir\assets\roms.tsv"))
foreach($key in '5b460ab10358fba74d14a704db0d9517172ee3b6','96B2B686D202A13DD15261FB7CFFBCB2F08C0A77','237CC2E34E51DC291EB61238B8E75F9E78BA1285'){
 if(!$catalog.ContainsKey($key)){throw "Missing ROM checksum $key"}
}
