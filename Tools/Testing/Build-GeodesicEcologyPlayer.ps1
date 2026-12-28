#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Output,
    [string]$UnityEditor = $env:SIMULAVIT_UNITY_EDITOR
)

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$version = [regex]::Match((Get-Content -LiteralPath "$project/ProjectSettings/ProjectVersion.txt" -Raw), '(?m)^m_EditorVersion:\s*(\S+)').Groups[1].Value
if (!$UnityEditor) {
    $UnityEditor = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$version/Editor/Unity.exe"
}
$editor = Get-Item -LiteralPath $UnityEditor
if (!$editor.VersionInfo.ProductVersion.StartsWith($version)) {
    throw "Use the project's Unity $version Editor."
}
$directory = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $directory) {
    throw 'Build into a fresh output directory.'
}
New-Item -ItemType Directory -Path $directory | Out-Null
$destination = Join-Path $directory 'Ecology.exe'
$log = Join-Path $directory 'build.log'

$info = [Diagnostics.ProcessStartInfo]::new($editor.FullName)
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
foreach ($value in '-batchmode', '-nographics', '-quit', '-projectPath', $project,
    '-executeMethod', 'GeodesicEcologyPlayerBuild.BuildWindows', '-logFile', $log) {
    $info.ArgumentList.Add($value)
}
$info.Environment['SIMULAVIT_ECOLOGY_PLAYER_BUILD'] = $destination
$process = [Diagnostics.Process]::Start($info)
try {
    $process.WaitForExit()
    if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $destination)) {
        throw "Ecology Player build failed. See $log"
    }
    Write-Output $destination
} finally {
    $process.Dispose()
}
