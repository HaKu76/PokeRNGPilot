param([switch]$Check)
$ErrorActionPreference='Stop'
[Environment]::CurrentDirectory="$PSScriptRoot\build\Release"
Add-Type -ReferencedAssemblies System.Drawing,System.Windows.Forms,System.IO.Compression -Path "$PSScriptRoot\src\StarterPlan.cs","$PSScriptRoot\src\Tracker.cs","$PSScriptRoot\src\TrackerDex.cs","$PSScriptRoot\src\TrackerOptions.cs","$PSScriptRoot\src\TrackerExtensions.cs","$PSScriptRoot\src\Field.cs","$PSScriptRoot\src\DsIds.cs","$PSScriptRoot\src\DsField.cs","$PSScriptRoot\src\Cube.cs","$PSScriptRoot\src\Battle.cs","$PSScriptRoot\src\Pairs.cs","$PSScriptRoot\src\PartyReader.cs","$PSScriptRoot\src\Native.cs","$PSScriptRoot\src\Platinum.cs","$PSScriptRoot\src\Pilot.cs","$PSScriptRoot\src\Controls.cs","$PSScriptRoot\src\Emulator.cs","$PSScriptRoot\src\Calculator.cs","$PSScriptRoot\src\Modules.cs","$PSScriptRoot\src\Starter.cs","$PSScriptRoot\src\Guide.cs","$PSScriptRoot\src\UI.cs","$PSScriptRoot\src\RomCheck.cs","$PSScriptRoot\src\Library.cs","$PSScriptRoot\src\SaveManager.cs","$PSScriptRoot\src\CubeSaves.cs" -WarningAction SilentlyContinue
[Windows.Forms.Application]::EnableVisualStyles()
if (!$Check) { [Windows.Forms.Application]::Run([Library]::new()) }
