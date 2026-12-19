param([switch]$Check)
$ErrorActionPreference='Stop'
[Environment]::CurrentDirectory="$PSScriptRoot\build\Release"
Add-Type -ReferencedAssemblies System.Drawing,System.Windows.Forms -Path "$PSScriptRoot\src\Pilot.cs","$PSScriptRoot\src\Controls.cs","$PSScriptRoot\src\Emulator.cs","$PSScriptRoot\src\Calculator.cs","$PSScriptRoot\src\Modules.cs","$PSScriptRoot\src\Coast.cs","$PSScriptRoot\src\Library.cs" -WarningAction SilentlyContinue
[Windows.Forms.Application]::EnableVisualStyles()
if (!$Check) { [Windows.Forms.Application]::Run([Library]::new()) }
