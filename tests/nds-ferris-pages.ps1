# Exercise the actual pre-input gate with local upper-screen captures, without starting a game.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
Push-Location $project
try {
    & "$PSScriptRoot/nds-static-route.ps1" -BuildOnly -RunnerName RouteFerrisPages
    if ($LASTEXITCODE) { throw 'Lab build failed' }
    Add-Type -AssemblyName System.Drawing
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$project/build/nds-lab/RouteFerrisPages.exe"))
    $type = $assembly.GetType('Pilot+FieldWindow', $true)
    Add-Type -AssemblyName System.Windows.Forms
    $source = Get-Content src/DsField.cs -Raw -Encoding UTF8
    $hints = [regex]::Matches($source,'(?m)^ +Ferris5(?:&&left!=0)?\?UI\.T\("([^"]+)","([^"]+)"\)')
    if ($hints.Count -ne 2) { throw 'Expected both Ferris wheel hints' }
    $hint = [Activator]::CreateInstance($assembly.GetType('Pilot+StepHint',$true),$true)
    # Reproduce the narrow 125% panel regardless of the test host's desktop DPI.
    $font = [Drawing.Font]::new('Microsoft YaHei UI',[single](10*120/72),[Drawing.GraphicsUnit]::Pixel)
    $sheet = [Drawing.Bitmap]::new(516,102)
    try {
        $hint.Font = $font
        $hint.SetBounds(0,0,129,102)
        $x = 0
        foreach ($match in $hints) {
            foreach ($lang in 1,2) {
                $hint.Text = [regex]::Unescape($match.Groups[$lang].Value)
                $lines = $hint.Text.Split([char]10)
                if ($lines.Count*$font.Height -gt $hint.Height) { throw 'Ferris hint too tall' }
                foreach ($line in $lines) {
                    $size = [Windows.Forms.TextRenderer]::MeasureText($line,$font,[Drawing.Size]::Empty,[Windows.Forms.TextFormatFlags]'NoPadding,SingleLine')
                    if ($size.Width -gt $hint.Width) { throw "Ferris hint wraps: $line" }
                }
                $hint.DrawToBitmap($sheet,[Drawing.Rectangle]::new($x,0,129,102))
                $x += 129
            }
        }
        $sheet.Save("$project/build/nds-lab/ferris-hints.png",[Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $hint.Dispose()
        $font.Dispose()
        $sheet.Dispose()
    }
    $pixels = $type.GetMethod('TopPixels', [Reflection.BindingFlags]'Static,NonPublic')
    $gate = $type.GetMethod('FerrisPage5', [Reflection.BindingFlags]'Static,NonPublic')
    $positive = 0
    $negative = 0
    $early = 0
    foreach ($folder in Get-ChildItem -Directory assets/guides/IR[DE]?) {
        $pages = @{}
        foreach ($file in Get-ChildItem -File -LiteralPath $folder.FullName) {
            if ($file.Name -notmatch '^static-[01]-[78]-\d+-\d+\.png$') { continue }
            $bitmap = [Drawing.Bitmap]::new($file.FullName)
            try { $pages[$file.Name] = $pixels.Invoke($null, @( $bitmap )) }
            finally { $bitmap.Dispose() }
        }
        # Include completed local measurements before their planned reruns.
        # Ignore active trials until the measurement has been published.
        $exchange = "$project/build/nds-lab/relic/$($folder.Name)/1064/exchange"
        if (Test-Path -LiteralPath $exchange) {
            foreach ($trial in Get-ChildItem -Directory -LiteralPath $exchange) {
                $dir = $trial.FullName
                if (Test-Path -LiteralPath "$dir/planned/checkpoints.json") {
                    $dir = "$dir/planned"
                } elseif (!(Test-Path -LiteralPath "$dir/measured.json")) { continue }
                $count = (Get-Content -Raw -LiteralPath "$dir/checkpoints.json" | ConvertFrom-Json).earlier_pages
                if (!$count) { continue }
                $last = [Drawing.Bitmap]::new("$dir/waiting.png")
                try { $expected = $pixels.Invoke($null, @($last)) }
                finally { $last.Dispose() }
                if (!$gate.Invoke($null,@($expected,$expected))) { throw "Missing matching page in $dir" }
                for ($i=0; $i -lt $count; $i++) {
                    $pic = [Drawing.Bitmap]::new("$dir/previous-$i.png")
                    try { $actual = $pixels.Invoke($null,@($pic)) }
                    finally { $pic.Dispose() }
                    if ($gate.Invoke($null,@($actual,$expected))) { throw "Accepted earlier page $i in $dir" }
                    $early++
                }
            }
        }
        foreach ($a in $pages.Keys) {
            foreach ($b in $pages.Keys) {
                $match = $gate.Invoke($null, @($pages[$a], $pages[$b]))
                if ($match -ne ($a -eq $b)) { throw "$folder $a vs $b" }
                if ($match) { $positive++ } else { $negative++ }
            }
        }
    }
    if (!$positive -or !$negative) { throw 'Missing Ferris wheel fixtures' }
    Write-Output "Ferris wheel pages matched $positive, rejected $negative wrong offers and $early earlier pages"
} finally {
    Pop-Location
}
