#requires -Version 7.0
param(
    [Parameter(Mandatory)]
    [ValidateSet('ActivationNull','ActivationPlayer','IntegrationNull','IntegrationPlayer','EditMode','PlayMode')]
    [string]$Stage
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$launcher = Join-Path $root 'Tools/Testing/Run-SimulaVitTests.ps1'
$prior23 = $env:SIMULAVIT_P23_MODE
$prior25 = $env:SIMULAVIT_P25
try {
    $env:SIMULAVIT_P23_MODE = $null
    $env:SIMULAVIT_P25 = $null
    $arguments = @{ Suite = 'PlayMode'; TimeoutSeconds = 520 }
    if ($Stage -eq 'EditMode') {
        $arguments.Suite = 'EditMode'
    } elseif ($Stage -ne 'PlayMode') {
        $env:SIMULAVIT_P25 = '1'
        if ($Stage.StartsWith('Activation')) {
            $env:SIMULAVIT_P23_MODE = 'matrix'
            $arguments.Filter = '^GeodesicStepSchedulingTests\.(ActivatedDefaultAndLegacyRollback|IntegratedOwnerAndSupportedLegacyRestore|OwnershipPauseBacklogAndSupportedClockRestore)$'
            $arguments.TimeoutSeconds = 340
        } else {
            $arguments.Filter = '^GeodesicStepSchedulingTests\.Integrated'
            $arguments.TimeoutSeconds = 1320
        }

        if ($Stage.EndsWith('Player')) { $arguments.Suite = 'WindowsPlayer' }
        else { $arguments.NullGraphics = $true }
    }
    & $launcher @arguments
    $code = $LASTEXITCODE
} finally {
    $env:SIMULAVIT_P23_MODE = $prior23
    $env:SIMULAVIT_P25 = $prior25
}
exit $code
