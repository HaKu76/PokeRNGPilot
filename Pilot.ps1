param([switch]$Check,[ValidateSet('XY','ORAS','SM','USUM')][string]$TimeFinder)
$ErrorActionPreference='Stop'
[AppDomain]::CurrentDomain.SetData("PokeRNGPilot.Home",$PSScriptRoot)
[Environment]::CurrentDirectory="$PSScriptRoot\build\Release"
Add-Type -ReferencedAssemblies System.Drawing,System.Windows.Forms,System.IO.Compression -Path "$PSScriptRoot\src\StarterPlan.cs","$PSScriptRoot\src\Tracker.cs","$PSScriptRoot\src\TrackerDex.cs","$PSScriptRoot\src\TrackerOptions.cs","$PSScriptRoot\src\TrackerInput.cs","$PSScriptRoot\src\Field.cs","$PSScriptRoot\src\DsIds.cs","$PSScriptRoot\src\DsField.cs","$PSScriptRoot\src\Cube.cs","$PSScriptRoot\src\Battle.cs","$PSScriptRoot\src\Pairs.cs","$PSScriptRoot\src\PartyReader.cs","$PSScriptRoot\src\CtrTimeFinder.cs","$PSScriptRoot\src\CtrAutomationRpc.cs","$PSScriptRoot\src\CtrTimeline.cs","$PSScriptRoot\src\CtrStarter.cs","$PSScriptRoot\src\CtrStarterForm.cs","$PSScriptRoot\src\CtrStorage.cs","$PSScriptRoot\src\PfTools.cs","$PSScriptRoot\src\Program.cs","$PSScriptRoot\src\Native.cs","$PSScriptRoot\src\Platinum.cs","$PSScriptRoot\src\Pilot.cs","$PSScriptRoot\src\Controls.cs","$PSScriptRoot\src\Emulator.cs","$PSScriptRoot\src\Calculator.cs","$PSScriptRoot\src\Modules.cs","$PSScriptRoot\src\Starter.cs","$PSScriptRoot\src\Guide.cs","$PSScriptRoot\src\UI.cs","$PSScriptRoot\src\RomCheck.cs","$PSScriptRoot\src\Library.cs","$PSScriptRoot\src\SaveManager.cs","$PSScriptRoot\src\CubeSaves.cs" -WarningAction SilentlyContinue
[Windows.Forms.Application]::EnableVisualStyles()
if (!$Check) {
 if ($TimeFinder) { [Windows.Forms.Application]::Run([TimeFinderWindow]::Open($TimeFinder)) }
 else { [Windows.Forms.Application]::Run([Library]::new()) }
}
