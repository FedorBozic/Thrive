[CmdletBinding()]
param(
    [ValidateRange(1, 10000)][int]$Worlds = 1,
    [ValidateRange(1, 1000000)][int]$Generations = 50,
    [long]$Seed = 1,
    [ValidateSet("Default", "IronRich", "SulfurRich", "SulfurAdapted", "SulfurLate", "IronAdapted", "FullSearch", "NoUptake", "GlucoseFade", "FadeNoUptake", "NoHydrolysis", "FadeNoHydrolysis", "NoPlume", "NoThermosynthesis", "PondOrigin", "SunlitOrigin", "SunlitNoIron", "Calibration")][string]$Scenario = "Default",
    [ValidateRange(1, 64)][int]$Workers = 1,
    [ValidateRange(1, 1000000)][int]$Checkpoint = 10,
    [string]$Output = (Join-Path $PSScriptRoot ("reports/lab/" + (Get-Date -Format "yyyyMMdd-HHmmss"))),
    [string]$Godot = $env:GODOT_BIN,
    [switch]$Resume,
    [switch]$ReportOnly,
    [switch]$Background
)

$ErrorActionPreference = "Stop"
$Scenario = @("Default", "IronRich", "SulfurRich", "SulfurAdapted", "SulfurLate", "IronAdapted", "FullSearch", "NoUptake", "GlucoseFade", "FadeNoUptake", "NoHydrolysis", "FadeNoHydrolysis", "NoPlume", "NoThermosynthesis", "PondOrigin", "SunlitOrigin", "SunlitNoIron", "Calibration") | Where-Object { $_ -eq $Scenario }
if ($Scenario -eq "Calibration" -and !$PSBoundParameters.ContainsKey("Generations")) { $Generations = 6 }
$arguments = @("$PSScriptRoot/tools/evolution_lab.py", "--output", $Output, "--workers", $Workers)
if ($ReportOnly) {
    $arguments += "--report-only"
} else {
    if ($Godot) { $arguments += @("--godot", $Godot) }
    if ($Resume) {
        $arguments += "--resume"
        if ($PSBoundParameters.ContainsKey("Generations")) { $arguments += @("--generations", $Generations) }
        foreach ($setting in "Seed", "Scenario", "Worlds", "Checkpoint") {
            if ($PSBoundParameters.ContainsKey($setting)) { throw "$setting is fixed by the original experiment" }
        }
    } else {
        $arguments += @("--worlds", $Worlds, "--generations", $Generations, "--seed", $Seed,
            "--scenario", $Scenario, "--checkpoint", $Checkpoint)
    }
}
if ($Background) { $arguments += "--background" }
& python @arguments
if ($LASTEXITCODE -ne 0) { throw "Evolution lab failed. See the output directory and worker logs." }
