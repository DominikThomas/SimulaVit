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
Write-Output "Result parser checks passed. Fixtures $directory"
