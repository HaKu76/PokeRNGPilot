param([switch]$WithEvidence,[switch]$WithWindows)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$files=[regex]::Matches((Get-Content CMakeLists.txt -Raw),'src\\\\\w+\.cs') | ForEach-Object { $_.Value.Replace('\\','\') }
$outDir=Join-Path $PWD 'build'
[void][IO.Directory]::CreateDirectory($outDir)
function Invoke-CtrTest([string]$entry,[string]$source,[string[]]$parameters){
    $source=(Resolve-Path -LiteralPath $source).Path
    $binary=Join-Path $outDir ("ctr-"+$entry+"-"+[Guid]::NewGuid().ToString('N')+".exe")
    try {
        & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /reference:System.IO.Compression.dll "/main:$entry" "/out:$binary" $files $source
        if($LASTEXITCODE){throw "Failed to build $entry"}
        & $binary @parameters
        if($LASTEXITCODE){throw "Failed $entry"}
    } finally {
        if(Test-Path -LiteralPath $binary){Remove-Item -LiteralPath $binary}
    }
}
$evidence='work/ctr-acceptance'
$sun="$evidence/Sun/bridge/fda7d9f673b9d073"
$us="$evidence/US/starter-grass/a2bc2d76061b52f6"
$um="$evidence/UM/starter-grass/90c85bb0a92cb906"
if($WithEvidence){
    Invoke-CtrTest CtrTimelineTest tests/ctr_timeline.cs @($sun,$us,$um)
    Invoke-CtrTest CtrStarterTest tests/ctr_starter.cs @(
        "$evidence/Y/starter-table/1549742bc3a51371",
        "$evidence/Sun/bedroom/79528102eefb983b",$sun,
        "$evidence/X/starter-table/a2b4ea4ed63f2ab0",
        "$evidence/Moon/bridge/6a04e70d1a9d9f67",
        "$evidence/OR/starter-bag/990cdb08f1791a26",
        "$evidence/AS/starter-bag/8cf306c0db6e6f6b",$us,$um,
        "$evidence/Y/route2-last-step/176fb8f66c5fd02c",
        "$evidence/X/route2-last-step/abc349364b560eb3",
        "$evidence/X/farfetchd/e88b2662aeb1d94a",
        "$evidence/Y/farfetchd/a120b1dde45bac96",
        "$evidence/X/lab-battle/29d1b7be8be4c75c",
        "$evidence/Y/lab-battle/f13551ba7d0dff10",
        "$evidence/X/snorlax/36e13dc675e0e6d8",
        "$evidence/Y/snorlax/eb349800e7a68848",
        "$evidence/X/magikarp/14b796d0009f9231","$evidence/Y/magikarp/4e04e57722972c15",
        "$evidence/X/eevee/6cf71600de3daf72","$evidence/Y/eevee/7390505faf97031f",
        "$evidence/X/fossils/912ddc421a761f5f","$evidence/Y/fossils/dc21d88bf93d3833",
        "$evidence/X/steelix/7e25c428dbead979","$evidence/Y/steelix/96e3b0d1233ea522",
        "$evidence/X/lucario/25bc973120920d3f","$evidence/Y/lucario/ea7cba91dcfbcc9e",
        "$evidence/X/lapras/c040c78e484a3841","$evidence/Y/lapras/2fdbb97ee66b1497",
        "$evidence/X/xerneas/d48ac7d2f5135f4e","$evidence/Y/yveltal/0d525db4525151d5",
        "$evidence/X/bisharp/5952c5c83e224ec0","$evidence/Y/bisharp/1951fc80b3ebf73e",
        "$evidence/X/shauna-656/dd56826546b9d254",
        "$evidence/X/shauna-650/e10e43e21de890d1",
        "$evidence/X/shauna-653/12a01caa423dd968",
        "$evidence/Y/shauna-656/a9aa423d2ab429f3",
        "$evidence/Y/shauna-650/56135e46f812af0f",
        "$evidence/Y/shauna-653/6a8c4438e05ad354",
        "$evidence/X/ralts/6531d655ae197bae","$evidence/Y/ralts/8ba39664218cdb94",
        "$evidence/X/zygarde/d0e23b7fc9406547",
        "$evidence/Y/zygarde/0f93a7347dbf67e7",
        "$evidence/X/mewtwo/e5f294974e84ab18",
        "$evidence/Y/mewtwo/67fe5b14d880a9e4",
        "$evidence/X/bird-144/4919f2805afd2f1e",
        "$evidence/X/bird-145/7d322e5babc8cfe0",
        "$evidence/X/bird-146/7a7318f2b6fe3bd4",
        "$evidence/Y/bird-144/14788e832ddb2a3e",
        "$evidence/Y/bird-145/1438a5514dc2e12d",
        "$evidence/Y/bird-146/96be983947a624e1",
        "$evidence/OR/wurmple/b6befea94db2a731",
        "$evidence/AS/wurmple/662406fecf0f88e7",
        "$evidence/OR/dexnav-east/23c8b95430506613",
        "$evidence/AS/dexnav-east/8b7bb3fd6eaba9c7",
        "$evidence/OR/makuhita/627327c3287106a7",
        "$evidence/AS/makuhita/976c33c47b8e33e5",
        "$evidence/OR/cosplay/c6e18acd3040a9d8",
        "$evidence/AS/cosplay/e424847c7bacffbc",
        "$evidence/OR/wynaut/91b5a9f9ade9c7cc",
        "$evidence/AS/wynaut/6458065c79ea6d60")
    python -B tests/ctr_inventory.py --check --evidence --drivers
}else{
    Invoke-CtrTest CtrTimelineTest tests/ctr_timeline.cs @()
    python -B tests/ctr_inventory.py --check
}
if($LASTEXITCODE){throw 'Inventory mismatch'}
if($WithWindows){
    Invoke-CtrTest CtrStarterFormTest tests/ctr_starter_form.cs @()
    Invoke-CtrTest CtrStarterFormTest tests/ctr_starter_form.cs @('en')
}
