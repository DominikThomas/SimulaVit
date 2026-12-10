#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'SimulaVitResults.psm1') -Force

function Assert-Result($Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}

$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$directory = (New-Item -ItemType Directory -Path (Join-Path $project "work/LocalTesting/parser-$([guid]::NewGuid().ToString('N').Substring(0,8))")).FullName
$xml = Join-Path $directory 'test-results.xml'
@'
<test-run result="Failed(Child)"><test-suite>
  <test-case fullname="Fixture.Pass" result="Passed" />
  <test-case fullname="Fixture.Ignore" result="Skipped" label="Ignored" />
  <test-case fullname="Fixture.Benchmark" result="Skipped" label="Explicit" runstate="Explicit" />
  <test-case fullname="Fixture.SelectedBenchmark" result="Passed" runstate="Explicit" />
  <test-case fullname="Fixture.Fail" result="Failed"><failure><message>Expected: True
But was: False</message></failure></test-case>
  <test-case fullname="GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius" result="Failed"><failure><message>Expected: True
But was: False</message><stack-trace>at GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius()</stack-trace></failure></test-case>
</test-suite></test-run>
'@ | Set-Content -LiteralPath $xml
$result = Read-SimulaVitTestXml $xml
Assert-Result ($result.status -eq 'failed' -and $result.total -eq 6 -and $result.passed -eq 2 -and $result.failed -eq 2 -and
    $result.skipped -eq 1 -and $result.explicitNotSelected -eq 1) 'Incorrect NUnit results classification.'
Assert-Result (!$result.failures[0].knownIssue -and $result.failures[1].knownIssue) 'Incorrect known-failure recognition.'

$ignored = Join-Path $directory 'ignored-root.xml'
'<test-run result="Skipped:Ignored"><test-case fullname="Fixture.Pass" result="Passed" /><test-case fullname="Fixture.Ignore" result="Skipped" label="Ignored" /></test-run>' |
    Set-Content -LiteralPath $ignored
Assert-Result ((Read-SimulaVitTestXml $ignored).status -eq 'passed') 'An ignored case must not invalidate an otherwise passing run.'

$interrupted = Join-Path $directory 'interrupted.xml'
'<test-run result="Failed" label="Cancelled"><test-case fullname="Fixture.Cancelled" result="Failed" label="Cancelled" /></test-run>' |
    Set-Content -LiteralPath $interrupted
Assert-Result ((Read-SimulaVitTestXml $interrupted).status -eq 'incomplete') 'Cancelled NUnit results must be incomplete.'
$truncated = Join-Path $directory 'truncated.xml'
'<test-run result="Passed"><test-case' | Set-Content -LiteralPath $truncated
Assert-Result ((Read-SimulaVitTestXml $truncated).status -eq 'incomplete') 'Invalid or missing NUnit XML must be incomplete.'

$manifest = Join-Path $directory 'campaign-manifest.json'
@'
{"entry":"RunSmokeBenchmark","measurementEnvironment":"Headless","timestepPolicy":"FixedStep1Over30","status":"completed","expectedCaptures":2,"expectedPairs":1,"captures":[
  {"workload":"A1000_Basic","status":"completed","cleanup":"completed","csvFile":"reference.csv","configFile":"reference.config.json"},
  {"workload":"A1000_Basic","status":"completed","cleanup":"completed","csvFile":"candidate.csv","configFile":"candidate.config.json"}]}
'@ | Set-Content -LiteralPath $manifest
'Smoke results verify infrastructure only.' | Set-Content -LiteralPath (Join-Path $directory 'campaign-summary.md')
@'
workload,qualification,candidate_backend,reference_radial_pose,candidate_radial_pose,reference_csv,candidate_csv,reference_sim_start,reference_sim_end,candidate_sim_start,candidate_sim_end,metric,reference,candidate,candidate_change_percent
A1000_Basic,smoke only,BurstParallel,ReferenceManaged,ReferenceManaged,reference.csv,candidate.csv,40,60,40,60,simulation_ms_per_step,2,1,-50
'@ | Set-Content -LiteralPath (Join-Path $directory 'paired-comparisons.csv')
foreach ($file in 'reference.csv','reference.config.json','candidate.csv') { 'fixture' | Set-Content -LiteralPath (Join-Path $directory $file) }
Assert-Result ((Read-SimulaVitCampaign $directory).status -eq 'incomplete') 'A missing capture configuration must be reported.'
'fixture' | Set-Content -LiteralPath (Join-Path $directory 'candidate.config.json')
$campaign = Read-SimulaVitCampaign $directory
Assert-Result ($campaign.status -eq 'completed' -and $campaign.completedCaptures -eq 2 -and $campaign.environment -eq 'Headless' -and
    $campaign.captures[1].csvFile -eq 'candidate.csv' -and
    $campaign.comparisons[0].metrics.simulation_ms_per_step.changePercent -eq '-50') "The campaign summary did not preserve the paired result. $($campaign.issue)"
$contextManifest = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json -AsHashtable
$contextPairs = Join-Path $directory 'paired-comparisons.csv'
$pairLines = Get-Content -LiteralPath $contextPairs
foreach ($context in 'Editor PlayMode', 'Windows test Player') {
    $contextManifest.context = $context
    $contextManifest.measurementEnvironment = 'Rendered'
    $contextManifest.timestepPolicy = 'RenderedFrameCapped'
    $contextManifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifest
    @("$($pairLines[0]),benchmark_context,benchmark_environment,benchmark_timestep_policy,reference_recording_level,candidate_recording_level",
        "$($pairLines[1]),$context,Rendered,RenderedFrameCapped,Basic,Basic") | Set-Content -LiteralPath $contextPairs
    $campaign = Read-SimulaVitCampaign $directory
    Assert-Result ($campaign.status -eq 'completed' -and $campaign.context -ceq $context -and
        $campaign.comparisons[0].context -ceq $context -and $campaign.comparisons[0].timestepPolicy -ceq 'RenderedFrameCapped' -and
        $campaign.comparisons[0].candidateRecordingLevel -ceq 'Basic') "The paired result lost its execution or recording context. $($campaign.issue)"
}
$validPair = Get-Content -LiteralPath $contextPairs
Add-Content -LiteralPath $contextPairs -Value "$($pairLines[1]),Editor PlayMode,Rendered,RenderedFrameCapped,Basic,Basic"
$campaign = Read-SimulaVitCampaign $directory
Assert-Result ($campaign.status -eq 'incomplete' -and !$campaign.comparisons.Count) 'A mixed-context comparison must be rejected.'
$validPair -replace 'Windows test Player,Rendered,RenderedFrameCapped,Basic,Basic', 'Windows test Player,Headless,FixedStep1Over30,Basic,Basic' |
    Set-Content -LiteralPath $contextPairs
Assert-Result ((Read-SimulaVitCampaign $directory).status -eq 'incomplete') 'A mixed-scheduler comparison must be rejected.'
$profileDirectory = (New-Item -ItemType Directory -Path (Join-Path $directory 'profile')).FullName
$profileManifest = Join-Path $profileDirectory 'campaign-manifest.json'
$profile = [ordered]@{
    entry = 'RunP3b_Profile_A10000_Detailed'; measurementEnvironment = 'Headless'; timestepPolicy = 'FixedStep1Over30'
    optimizationAxis = 'LifecycleProfile'; status = 'completed'; expectedCaptures = 1; expectedPairs = 0
    captures = @([ordered]@{
        workload = 'A10000_Detailed'; status = 'completed'; cleanup = 'completed'; startupFilesPreserved = $true
        firstMeasuredWindow = 2; lastMeasuredWindow = 11; firstQualifiedWindow = 4; lastQualifiedWindow = 11
        csvFile = 'profile.csv'; configFile = 'profile.config.json'
        qualifiedMetrics = @(@{ name = 'lifecycle_thermal_evaluated'; value = 100000 })
    })
}
$profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
'Profiling capture completed and workload qualified.' | Set-Content -LiteralPath (Join-Path $profileDirectory 'campaign-summary.md')
foreach ($file in 'profile.csv','profile.config.json') { 'fixture' | Set-Content -LiteralPath (Join-Path $profileDirectory $file) }
$campaign = Read-SimulaVitCampaign $profileDirectory
Assert-Result ($campaign.status -eq 'completed' -and !$campaign.comparisons.Count -and !$campaign.pairedCsv -and
    $campaign.profileMetrics.lifecycle_thermal_evaluated -eq 100000) "The single profiling capture failed parsing. $($campaign.issue)"
$profile.entry = 'RunP3b_Profile_D2_33000_Basic'
$profile.captures[0].qualifiedMetrics = @(@{ name = 'lifecycle_benchmark_evaluated'; value = 100000 })
$profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
Assert-Result ((Read-SimulaVitCampaign $profileDirectory).status -eq 'completed') 'A Basic profile must qualify with benchmark work counters.'
$profile.captures[0].startupFilesPreserved = $false
$profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
Assert-Result ((Read-SimulaVitCampaign $profileDirectory).status -eq 'incomplete') 'A profile with changed startup files must be incomplete.'
$profile.entry = 'RunP3b_Rendered_D2_33000_Basic'
$profile.measurementEnvironment = $profile.captures[0].measurementEnvironment = 'Rendered'
$profile.timestepPolicy = $profile.captures[0].timestepPolicy = 'RenderedFrameCapped'
$profile.framesPerWindow = $profile.captures[0].framesPerWindow = 0
$profile.captures[0].startupFilesPreserved = $true
$profile.captures[0].renderedCameraFrames = 5000
$profile.captures[0].recordingLevel = 'Basic'
foreach ($context in 'Editor PlayMode', 'Windows test Player') {
    $profile.context = $context
    $profile.captures[0].environment = @{ context = $context }
    $profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
    $campaign = Read-SimulaVitCampaign $profileDirectory
    Assert-Result ($campaign.status -ceq 'completed' -and $campaign.context -ceq $context -and
        $campaign.captures[0].recordingLevel -ceq 'Basic' -and !$campaign.pairedCsv -and !$campaign.comparisons.Count) "Rendered profile lost its context or single-capture result. $($campaign.issue)"
}
$profile.captures[0].environment.context = 'Editor PlayMode'
$profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
Assert-Result ((Read-SimulaVitCampaign $profileDirectory).status -eq 'incomplete') 'A rendered profile with mismatched execution context must be incomplete.'
$profile.captures[0].environment.context = $profile.context
$profile.captures[0].renderedCameraFrames = 0
$profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
Assert-Result ((Read-SimulaVitCampaign $profileDirectory).status -eq 'incomplete') 'A rendered profile without camera evidence must be incomplete.'
$profile.captures[0].renderedCameraFrames = 5000
$profile.timestepPolicy = $profile.captures[0].timestepPolicy = 'FixedStep1Over30'
$profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
Assert-Result ((Read-SimulaVitCampaign $profileDirectory).status -eq 'incomplete') 'A rendered profile carrying fixed-step policy must be incomplete.'
$profile.entry = 'RunP6b_Visibility'
$profile.optimizationAxis = 'VisibilityProfile'
$profile.timestepPolicy = $profile.captures[0].timestepPolicy = 'RenderedFrameCapped'
$profile.captures[0].visualPreparationActualMode = 'OptimizedManaged'
$profile.captures[0].visibilityFile = 'visibility-shadow.json'
$shadowPath = Join-Path $profileDirectory $profile.captures[0].visibilityFile
foreach ($context in 'Editor PlayMode', 'Windows test Player') {
    $profile.context = $profile.captures[0].environment.context = $context
    $profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
    @{ context = $context; sampleFrames = 3; all = @{ records = 100 }; samples = @(1, 2, 3) } |
        ConvertTo-Json | Set-Content -LiteralPath $shadowPath
    $campaign = Read-SimulaVitCampaign $profileDirectory
    Assert-Result ($campaign.status -ceq 'completed' -and !$campaign.pairedCsv -and
        $campaign.visibility.all.records -eq 100 -and !$campaign.visibility.Contains('samples')) "Visibility profile failed in $context. $($campaign.issue)"
}
$profile.captures[0].visualPreparationActualMode = 'ReferenceManaged'
$profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
Assert-Result ((Read-SimulaVitCampaign $profileDirectory).status -eq 'incomplete') 'Visibility must verify the optimized path.'
$profile.captures[0].visualPreparationActualMode = 'OptimizedManaged'
$profile.captures[0].visibilityFile = 'missing-shadow.json'
$profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $profileManifest
Assert-Result ((Read-SimulaVitCampaign $profileDirectory).status -eq 'incomplete') 'Visibility must preserve the raw samples.'
Write-Output "Result parser checks passed for paired and single-capture campaigns. Fixtures $directory"
