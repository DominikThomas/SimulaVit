#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName = 'Correctness')]
param(
    [Parameter(ParameterSetName = 'Correctness')]
    [ValidateSet('EditMode', 'PlayMode', 'WindowsPlayer')][string]$Suite = 'EditMode',
    [Parameter(ParameterSetName = 'Correctness')][string]$Filter,
    [Parameter(ParameterSetName = 'Correctness')][switch]$NullGraphics,
    [Parameter(ParameterSetName = 'Benchmark', Mandatory)]
    [ValidatePattern('^Run[A-Za-z0-9_]+$')][string]$Benchmark,
    [Parameter(ParameterSetName = 'Benchmark')]
    [ValidateSet('Rendered', 'Headless')][string]$Environment = 'Rendered',
    [Parameter(ParameterSetName = 'Benchmark')][switch]$UseWindowsPlayer,
    [Parameter(ParameterSetName = 'Process', Mandatory)][string]$Results,
    [string]$UnityEditor,
    [ValidateRange(1, 86400)][int]$TimeoutSeconds = 7800
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'SimulaVitResults.psm1') -Force

if ($PSCmdlet.ParameterSetName -eq 'Process') {
    $item = Get-Item -LiteralPath $Results
    $summary = if (!$item.PSIsContainer) { Read-SimulaVitTestXml $item.FullName }
    elseif (Test-Path -LiteralPath (Join-Path $item.FullName 'campaign-manifest.json')) { Read-SimulaVitCampaign $item.FullName }
    else {
        $metadata = Get-Content -LiteralPath (Join-Path $item.FullName 'launch.json') -Raw | ConvertFrom-Json -AsHashtable
        [ordered]@{
            launch = $metadata
            tests = Read-SimulaVitTestXml (Join-Path $item.FullName 'test-results.xml')
            campaigns = @(Get-ChildItem -LiteralPath (Join-Path $item.FullName 'campaigns') -Directory -ErrorAction SilentlyContinue |
                ForEach-Object { Read-SimulaVitCampaign $_.FullName })
        }
    }
    $summary | ConvertTo-Json -Depth 14
    return
}

$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$version = [regex]::Match((Get-Content -LiteralPath "$project/ProjectSettings/ProjectVersion.txt" -Raw), '(?m)^m_EditorVersion:\s*(\S+)').Groups[1].Value
if (!$version) { throw 'Could not read the pinned Unity version.' }
if (!$UnityEditor) {
    $UnityEditor = $env:SIMULAVIT_UNITY_EDITOR
    if (!$UnityEditor) {
        $UnityEditor = @($env:ProgramFiles, ${env:ProgramFiles(x86)} | Where-Object { $_ } |
            ForEach-Object { Join-Path $_ "Unity/Hub/Editor/$version/Editor/Unity.exe" } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1)[0]
        if (!$UnityEditor) { throw "Unity $version was not found in Unity Hub's default locations. Use -UnityEditor with its Unity.exe path." }
    }
}
$UnityEditor = (Get-Item -LiteralPath $UnityEditor).FullName
$editorFileVersion = (Get-Item -LiteralPath $UnityEditor).VersionInfo.ProductVersion
if ($editorFileVersion -and !$editorFileVersion.StartsWith($version) -and
    $editorFileVersion -notmatch ('^' + [regex]::Escape(($version -replace '[a-z].*$')) + '(\.|$)')) {
    throw "Unity executable reports '$editorFileVersion'. This project requires $version."
}

$isBenchmark = $PSCmdlet.ParameterSetName -eq 'Benchmark'
$isHeadless = $isBenchmark -and $Environment -eq 'Headless'
$platform = if ($Suite -eq 'WindowsPlayer' -or ($isBenchmark -and $UseWindowsPlayer)) { 'StandaloneWindows64' }
    elseif ($isBenchmark) { 'PlayMode' } else { $Suite }
if ($NullGraphics -and $platform -ne 'PlayMode') { throw '-NullGraphics requires Editor PlayMode.' }
if ($platform -eq 'StandaloneWindows64') {
    if ($isHeadless) { throw 'Headless benchmarks use Editor PlayMode with the Null graphics device.' }
    $playerSupport = Join-Path (Split-Path -Parent $UnityEditor) 'Data/PlaybackEngines/WindowsStandaloneSupport'
    if (!(Test-Path -LiteralPath $playerSupport -PathType Container)) { throw "Unity $version is missing Windows Standalone support." }
}
$label = if ($isBenchmark) { "$Environment-$Benchmark" } else { $Suite }
$runId = "$(Get-Date -Format 'yyyyMMdd-HHmmss')-$label-$([guid]::NewGuid().ToString('N').Substring(0,8))"
$directory = (New-Item -ItemType Directory -Path (Join-Path $project "work/LocalTesting/$runId")).FullName
$xmlPath = Join-Path $directory 'test-results.xml'
$logPath = Join-Path $directory 'unity.log'
$campaignRoot = Join-Path $directory 'campaigns'

$arguments = @('-batchmode', '-projectPath', $project, '-runTests', '-testPlatform', $platform,
    '-testResults', $xmlPath, '-logFile', $logPath)
if ($isHeadless -or $NullGraphics -or (!$isBenchmark -and $Suite -eq 'EditMode')) { $arguments += '-nographics' }
if ($isBenchmark) {
    $testName = "GeodesicPerformanceBenchmarkTests.$Benchmark"
    $arguments += @('-testFilter', ('^' + [regex]::Escape($testName) + '$'))
    New-Item -ItemType Directory -Path $campaignRoot | Out-Null
} else {
    # Unity Test Framework 1.6 treats a matching assembly filter as explicit selection.
    # A platform-only run keeps Explicit leaves in the NUnit results without executing them.
    if ($Filter) { $arguments += @('-testFilter', $Filter, '-testCategory', '!^SimulaVitPerformanceBenchmarks$') }
}
if ($platform -eq 'StandaloneWindows64') {
    $arguments += @('-buildPlayerPath', (Join-Path $directory 'Player'), '-deviceLogs', (Join-Path $directory 'player-logs'), '-playerHeartbeatTimeout', '300')
}

$head = $dirty = $null
$workingTree = @()
if (Get-Command git -ErrorAction SilentlyContinue) {
    $head = & git -C $project rev-parse HEAD 2>$null
    $workingTree = @(& git -C $project status --porcelain 2>$null)
    if ($LASTEXITCODE -eq 0) { $dirty = $workingTree.Count -gt 0 }
}
$metadata = [ordered]@{
    status = 'running'; suite = $platform; benchmark = $Benchmark; environment = $(if ($isBenchmark) { $Environment })
    filter = $Filter; unityVersion = $version; unityExecutable = $UnityEditor; unityExecutableVersion = $editorFileVersion
    gitHead = $head; dirty = $dirty; changedPaths = $workingTree
    startedUtc = [DateTime]::UtcNow.ToString('o'); timeoutSeconds = $TimeoutSeconds; arguments = $arguments
    output = $directory; unityLog = $logPath; exitCode = $null; durationSeconds = $null; issue = $null
}
$metadataPath = Join-Path $directory 'launch.json'
$metadata | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $metadataPath
Write-Host "Running $label. Output $directory"

$info = [Diagnostics.ProcessStartInfo]::new($UnityEditor)
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.WorkingDirectory = $project
$info.Environment['SIMULAVIT_TEST_OUTPUT'] = $directory
foreach ($arg in $arguments) { $info.ArgumentList.Add($arg) }
foreach ($variable in 'SIMULAVIT_BENCHMARK_ENVIRONMENT', 'SIMULAVIT_BENCHMARK_OUTPUT') { $info.Environment.Remove($variable) | Out-Null }
if ($isBenchmark) {
    $info.Environment['SIMULAVIT_BENCHMARK_ENVIRONMENT'] = if ($isHeadless) { 'Headless' } else { 'Rendered' }
    $info.Environment['SIMULAVIT_BENCHMARK_OUTPUT'] = $campaignRoot
}
$watch = [Diagnostics.Stopwatch]::StartNew()
$process = $null
try {
    $lock = Join-Path $project 'Temp/UnityLockfile'
    if (Test-Path -LiteralPath $lock) {
        try { [IO.File]::Open($lock, 'Open', 'Read', 'None').Dispose() }
        catch [IO.IOException] {
            $metadata.status = 'project-locked'
            $metadata.issue = 'Unity already has this project open. Save your work and close that Editor before running the launcher.'
        }
    }
    if ($metadata.status -eq 'running') {
        $process = [Diagnostics.Process]::Start($info)
        while (!$process.WaitForExit(1000)) {
            if ($watch.Elapsed.TotalSeconds -ge $TimeoutSeconds) {
                $metadata.status = 'timed-out'
                $metadata.issue = "Unity exceeded the launcher timeout of $TimeoutSeconds seconds."
                break
            }
        }
        if ($metadata.status -eq 'running') { $metadata.status = 'exited' }
    }
} catch {
    $metadata.status = 'process-error'
    $metadata.issue = $_.Exception.Message
} finally {
    if ($metadata.status -eq 'running') { $metadata.status = 'cancelled'; $metadata.issue = 'The launcher was cancelled.' }
    if ($null -ne $process) {
        try {
            if (!$process.HasExited) { $process.Kill($true); $process.WaitForExit(10000) | Out-Null }
            if ($process.HasExited) { $metadata.exitCode = $process.ExitCode }
        } catch { $metadata.issue = "$($metadata.issue) Cleanup of launched Unity process $($process.Id) failed. $($_.Exception.Message)" }
        finally { $process.Dispose() }
    }
    $metadata.durationSeconds = [Math]::Round($watch.Elapsed.TotalSeconds, 2)
    $metadata | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $metadataPath
}

$tests = Read-SimulaVitTestXml $xmlPath
if ((Test-Path -LiteralPath $xmlPath) -and (Get-Item -LiteralPath $xmlPath).LastWriteTimeUtc -lt [DateTime]::Parse($metadata.startedUtc).ToUniversalTime()) {
    $tests.status = 'incomplete'; $tests.issue = 'The XML predates this invocation.'
}
$campaigns = @(if ($isBenchmark) { Get-ChildItem -LiteralPath $campaignRoot -Directory | ForEach-Object { Read-SimulaVitCampaign $_.FullName } })
$benchmarkCompleted = !$isBenchmark -or (@($campaigns).Count -eq 1 -and $campaigns[0].status -eq 'completed' -and
    $campaigns[0].entry -ceq $Benchmark -and $campaigns[0].environment -eq $Environment -and $tests.passed -eq 1 -and $tests.total -eq 1)
$status = if ($metadata.status -ne 'exited') { $metadata.status }
    elseif ($tests.status -eq 'incomplete' -or !$benchmarkCompleted) { 'incomplete' }
    elseif ($tests.status -eq 'failed') { 'failed' }
    elseif ($metadata.exitCode -ne 0) { 'process-error' }
    else { $tests.status }
$summary = [ordered]@{ status = $status; launch = $metadata; tests = $tests; campaigns = @($campaigns | Where-Object { $_ }) }
$summaryPath = Join-Path $directory 'summary.json'
$summary | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath $summaryPath
Write-Host "$status after $($metadata.durationSeconds)s (Unity exit $($metadata.exitCode)). Total $($tests.total), passed $($tests.passed), failed $($tests.failed), skipped $($tests.skipped), explicit not selected $($tests.explicitNotSelected)."
if ($metadata.issue) { Write-Host $metadata.issue }
if ($tests.issue -and $metadata.status -ne 'project-locked') { Write-Host $tests.issue }
foreach ($failure in $tests.failures) { Write-Host "$($failure.name) [known=$($failure.knownIssue)] $($failure.message -replace '\s+', ' ')" }
foreach ($campaign in $summary.campaigns) {
    Write-Host "$($campaign.environment) $($campaign.status). $($campaign.completedCaptures)/$($campaign.expectedCaptures) captures. $($campaign.acceptance)"
    if ($campaign.issue) { Write-Host $campaign.issue }
    foreach ($pair in $campaign.comparisons) {
        if ($campaign.axis -in 'VisualProfile', 'VisualPreparation') {
            $visual = $pair.metrics['ReplicatorManager.VisualSync_avg_ms']
            $comparison = if ($campaign.axis -eq 'VisualPreparation') { 'Reference -> Optimized' } else { 'Basic -> Detailed' }
            Write-Host "$($pair.workload) [$($pair.qualification)] VisualSync $($visual.reference) -> $($visual.candidate) ms/frame ($comparison)"
            continue
        }
        $primary = if ($campaign.axis -eq 'SuspendedMixing') {
                "suspended mixing $($pair.metrics.suspended_mixing_ms_per_tick.changePercent)%, resource transport $($pair.metrics.resource_transport_ms_per_tick.changePercent)%"
            }
            elseif ($campaign.axis -eq 'ActiveMovement') { "active $($pair.metrics.active_ms_per_step.changePercent)%" }
            else { "radial/pose $($pair.metrics.radial_pose_ms_per_step.changePercent)%" }
        Write-Host "$($pair.workload) [$($pair.qualification)] $primary, whole-step $($pair.metrics.simulation_ms_per_step.changePercent)% candidate change"
    }
    Write-Host "Campaign $($campaign.directory)"
}
Write-Host "Summary $summaryPath"
if ($status -eq 'passed') { exit 0 }
if ($status -eq 'failed') { exit 2 }
if ($status -eq 'timed-out') { exit 124 }
exit 1
