[CmdletBinding()]
param(
    [ValidateRange(1, 10000)][int]$Worlds = 1,
    [ValidateRange(1, 1000000)][int]$Generations = 50,
    [long]$Seed = 1,
    [ValidateSet("Default", "IronRich", "SulfurRich", "SulfurAdapted", "SulfurLate", "IronAdapted", "FullSearch", "NoUptake", "GlucoseFade", "FadeNoUptake", "NoHydrolysis", "FadeNoHydrolysis", "NoPlume", "NoThermosynthesis", "PondOrigin", "SunlitOrigin", "SunlitNoIron", "SunlitForager", "SunlitPump", "SunlitPump2", "SunlitRedox", "SunlitRedoxHigh", "SunlitRedoxPending", "SunlitIronHistory", "Calibration")][string]$Scenario = "Default",
    [ValidateSet("reference", "ammonia", "founders", "combined")][string]$Treatment,
    [ValidateSet("p2a", "migration", "settling", "both")][string]$Dynamics,
    [ValidateRange(1, 64)][int]$Workers = 1,
    [ValidateRange(1, 1000000)][int]$Checkpoint = 10,
    [string]$Output = (Join-Path $PSScriptRoot ("reports/lab/" + (Get-Date -Format "yyyyMMdd-HHmmss"))),
    [string]$Godot = $env:GODOT_BIN,
    [switch]$Resume,
    [switch]$ReportOnly,
    [switch]$Modifiers,
    [ValidateRange(0, 10)][double]$Hydrogen,
    [switch]$NoHeat,
    [switch]$NoPhototrophy,
    [switch]$Background
)

$ErrorActionPreference = "Stop"
$Scenario = $MyInvocation.MyCommand.Parameters['Scenario'].Attributes.ValidValues | Where-Object { $_ -eq $Scenario }
if ($Scenario -eq "Calibration" -and !$PSBoundParameters.ContainsKey("Generations")) { $Generations = 6 }
$arguments = @("$PSScriptRoot/tools/evolution_lab.py", "--output", $Output, "--workers", $Workers)
if ($Treatment) { $arguments += @("--treatment", $Treatment.ToLowerInvariant()) }
if ($Dynamics) { $arguments += @("--dynamics", $Dynamics.ToLowerInvariant()) }
if ($PSBoundParameters.ContainsKey("Hydrogen")) {
    $arguments += @("--hydrogen", $Hydrogen.ToString([Globalization.CultureInfo]::InvariantCulture))
}
if ($NoHeat) { $arguments += "--no-heat" }
if ($NoPhototrophy) { $arguments += "--no-phototrophy" }
if ($Modifiers) { $arguments += "--modifiers" }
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
