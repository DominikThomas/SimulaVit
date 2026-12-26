param(
    [string]$UnityEditor = 'C:/Program Files/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe',
    [string]$Seeds = '123456,42,283,987654,20261209',
    [string]$ViewSites = (Join-Path $PSScriptRoot 'view-sites.json'),
    [int]$TimeoutSeconds = 3600
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$output = Join-Path $project ('work/H41/run-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $output | Out-Null
$arguments = @(
    '-batchmode', '-force-d3d11', '-projectPath', $project,
    '-executeMethod', 'CoastalAuditCampaign.RunBatch', '-coastalProfile', 'Terrain_Audit_NoInfill',
    '-coastalSeeds', $Seeds, '-coastalVariants', 'T0,T_RENDER_DOWN,T_H4_C,T_H4_D',
    '-coastalNativeHydrology', '-coastalViewSites', (Resolve-Path -LiteralPath $ViewSites).Path,
    '-coastalOutput', $output, '-logFile', (Join-Path $output 'unity.log')
)
$info = [Diagnostics.ProcessStartInfo]::new($UnityEditor)
$info.WorkingDirectory = $project
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
foreach ($argument in $arguments) { $info.ArgumentList.Add($argument) }
$watch = [Diagnostics.Stopwatch]::StartNew()
$process = [Diagnostics.Process]::Start($info)
$exitCode = 1
try {
    if ($process.WaitForExit($TimeoutSeconds * 1000)) { $exitCode = $process.ExitCode }
    else { $exitCode = 124 }
} finally {
    if (!$process.HasExited) { $process.Kill($true); $process.WaitForExit() }
    [ordered]@{
        durationSeconds = $watch.Elapsed.TotalSeconds
        exitCode = $exitCode
        editor = $UnityEditor
        arguments = $arguments
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'launch.json')
    $process.Dispose()
}
Write-Output $output
exit $exitCode
