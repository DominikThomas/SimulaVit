Set-StrictMode -Version Latest

function Read-SimulaVitTestXml([string]$Path) {
    $result = [ordered]@{
        path = $Path; status = 'incomplete'; total = 0; passed = 0; failed = 0
        skipped = 0; explicitNotSelected = 0; failures = @(); issue = $null
    }
    try {
        [xml]$xml = Get-Content -LiteralPath $Path -Raw -ErrorAction Stop
        $root = $xml.DocumentElement
        if ($root.Name -ne 'test-run') { throw 'Expected an NUnit test-run document.' }
        $cases = $root.SelectNodes('.//test-case')
        $result.total = $cases.Count
        $result.passed = $root.SelectNodes('.//test-case[@result="Passed"]').Count
        $result.failed = $root.SelectNodes('.//test-case[@result="Failed"]').Count
        $result.explicitNotSelected = $root.SelectNodes('.//test-case[@result="Skipped" and (@label="Explicit" or @runstate="Explicit" and not(@label="Ignored"))]').Count
        $result.skipped = $root.SelectNodes('.//test-case[@result="Skipped"]').Count - $result.explicitNotSelected
        $result.failures = @($root.SelectNodes('.//test-case[@result="Failed"] | .//test-suite[failure and not(descendant::test-case[@result="Failed"])]') | ForEach-Object {
            $name = $_.GetAttribute('fullname')
            $messageNode = $_.SelectSingleNode('failure/message')
            $message = if ($messageNode) { $messageNode.InnerText.Trim() } else { 'NUnit reported failure without a message.' }
            $stack = $_.SelectSingleNode('failure/stack-trace')
            $known = $name -ceq 'GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius' -and
                $message -match 'Expected:\s*True\s+But was:\s*False' -and
                $stack -and $stack.InnerText -match 'AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius'
            [ordered]@{ name = $name; message = $message; knownIssue = $known }
        })
        $classified = $result.passed + $result.failed + $result.skipped + $result.explicitNotSelected
        $rootResult, $rootReason = $root.GetAttribute('result') -split '[:()]', 3
        if ($result.total -eq 0) { throw 'Unity returned no matching test cases.' }
        if ($classified -ne $result.total -or $root.SelectNodes('.//test-case[@label="Cancelled"]').Count -gt 0 -or
            $root.GetAttribute('label') -eq 'Cancelled' -or $rootReason -eq 'Cancelled' -or
            $rootResult -notin @('Passed', 'Failed', 'Skipped')) {
            throw 'The test run contains unfinished cases or an incomplete root result.'
        }
        $result.status = if ($result.failures.Count -or $rootResult -eq 'Failed') { 'failed' } elseif ($result.passed) { 'passed' } else { 'skipped' }
    } catch { $result.issue = $_.Exception.Message }
    $result
}

function Read-SimulaVitGpuWindows([string]$Csv, [int]$First, [int]$Last) {
    if ($First -lt 1 -or $Last -lt $First) { return }
    $weighted = 0.0
    $samples = $excludedSamples = 0L
    $excluded = [System.Collections.Generic.List[int]]::new()
    $window = 0
    foreach ($row in (Import-Csv -LiteralPath $Csv)) {
        $window++
        if ($window -lt $First -or $window -gt $Last -or !$row.frame_timing_gpu_avg_ms -or $row.frame_timing_gpu_avg_ms -eq 'n/a') { continue }
        $mean = [double]$row.frame_timing_gpu_avg_ms
        $count = [long]$row.frame_timing_gpu_samples
        # Older captures contain aggregated driver timestamp outliers. Preserve the raw CSV
        # and exclude a whole window when its per-frame mean exceeds the window's elapsed time.
        if (![double]::IsFinite($mean) -or $mean -le 0 -or $mean -gt [double]$row.real_seconds * 1000) {
            $excluded.Add($window)
            $excludedSamples += $count
            continue
        }
        $samples += $count
        $weighted += $mean * $count
    }
    [ordered]@{
        meanMs = if ($samples) { $weighted / $samples } else { $null }
        samples = $samples; excludedWindows = @($excluded.ToArray()); excludedReportedSamples = $excludedSamples
    }
}

function Read-SimulaVitCampaign([string]$Directory) {
    $manifestPath = Join-Path $Directory 'campaign-manifest.json'
    $pairPath = Join-Path $Directory 'paired-comparisons.csv'
    $result = [ordered]@{ directory = $Directory; manifest = $manifestPath; pairedCsv = $pairPath
        summary = (Join-Path $Directory 'campaign-summary.md'); status = 'incomplete'; issue = $null; acceptance = $null
        comparisons = @(); captures = @() }
    try {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json -AsHashtable
        $result.entry = $manifest.entry
        $result.environment = $manifest['measurementEnvironment'] ?? 'Rendered'
        $result.context = $manifest['context']
        $result.timestepPolicy = $manifest['timestepPolicy'] ?? 'RenderedFrameCapped'
        $result.axis = $manifest['optimizationAxis']
        $production = $result.axis -ceq 'ProductionBaseline'
        $profile = $result.axis -ceq 'LifecycleProfile' -or $production
        $visibility = $result.axis -ceq 'VisibilityProfile'
        $tail = $result.axis -ceq 'VisualTailGuard'
        $hud = $result.axis -ceq 'HudFeasibility'
        $suspendedMixing = $result.axis -ceq 'SuspendedMixing'
        $result.expectedCaptures = $manifest['expectedCaptures']
        $result.completedCaptures = @($manifest.captures | Where-Object { $_.status -eq 'completed' -and $_.cleanup -eq 'completed' }).Count
        $result.issue = $manifest['failure']
        $missing = @($manifest.captures | Where-Object { $_.status -eq 'completed' } | ForEach-Object {
            $required = @($_.csvFile, $_.configFile)
            if ($hud) { $required += $_['hudFile'] }
            if ($suspendedMixing) { $required += $_['suspendedCheckpointFile'] }
            if ($production -and $result.environment -ceq 'Headless') { $required += $_['suspendedCheckpointFile'] }
            foreach ($file in $required) {
                if (!$file -or !(Test-Path -LiteralPath (Join-Path $Directory $file) -PathType Leaf)) { $file }
            }
        })
        $result.captures = @($manifest.captures | ForEach-Object { [pscustomobject]$_ } | Select-Object workload, recordingLevel, backend, radialPose, activeMovement, visualPreparation, visualPreparationActualMode, status, failure, cleanup, completeWindows,
            firstMeasuredWindow, lastMeasuredWindow, firstQualifiedWindow, lastQualifiedWindow, elapsedRealSeconds,
            csvFile, configFile, frameTraceFile, visibilityFile, hudFile, suspendedMixing, suspendedCheckpointFile,
            environment, renderedCameraFrames, startupFilesPreserved, hudPopulationStatistics,
            managedUsedBeforeWarmup, managedUsedAfterMeasurement, managedUsedAfterCleanup, resourceRuntimeBytes, transportCacheBytes)
        $pairs = @(if ((!$profile -and !$tail -and !$visibility -and !$hud) -or (Test-Path -LiteralPath $pairPath)) {
            $rows = @(Import-Csv -LiteralPath $pairPath)
            if ($result.context -and @($rows | Where-Object { $_.benchmark_context -cne $result.context }).Count) {
                throw 'Paired comparison rows do not match the campaign execution context.'
            }
            if (@($rows | Where-Object {
                ($_.PSObject.Properties['benchmark_environment'] -and $_.benchmark_environment -cne $result.environment) -or
                ($_.PSObject.Properties['benchmark_timestep_policy'] -and $_.benchmark_timestep_policy -cne $result.timestepPolicy)
            }).Count) {
                throw 'Paired comparison rows do not match the campaign environment or timestep policy.'
            }
            $rows | Group-Object reference_csv,candidate_csv
        })
        if ($profile -or $visibility) {
            if (!(Test-Path -LiteralPath $pairPath)) { $result.pairedCsv = $null }
            $capture = $manifest.captures | Select-Object -First 1
            $result.profileMetrics = [ordered]@{}
            foreach ($metric in $(if ($capture) { $capture['qualifiedMetrics'] })) {
                if ($production -or $metric.name -match '^(GeodesicBiology\.Lifecycle\.|lifecycle_|population_|simulation_ms_|simulated_seconds$|steps$|.*_avg$|active_(reference_slots|optimized_slots)$|predation_|chemistry_ticks$|end_(thermal|transport)|passive_horizontal_.*batches$)' -or
                    ($visibility -and $metric.name -match '^(Replicator|replicator_|fps$|actual_speed$|frame_|frames$|real_seconds$)')) {
                    $result.profileMetrics[$metric.name] = $metric.value
                }
            }
        }
        $result.comparisons = @($pairs | ForEach-Object {
            $first = $_.Group[0]
            $metrics = [ordered]@{}
            foreach ($row in $_.Group) {
                if ($row.metric -match '^(steps|actual_speed|mean_step_sim_seconds|radial_pose_ms_per_step|radial_pose_us_per_update|horizontal_us_per_due_input|passive_ms_per_step|simulation_ms_per_step|simulation_ms_per_simulated_second|population_avg|passive_avg|amoeboid_avg|flagellar_avg|anchored_avg|hydrogenotrophy_avg|fermentation_avg|gc_bytes_per_frame|passive_horizontal_(due_inputs|processed_inputs|.*batches|.*bytes_max)|lifecycle_(births|deaths|thermal_evaluated|ms_per_step)|chemistry_ticks|active_senses|active_vertical_trials|end_transport_ticks|end_thermal_integrated_seconds)$' -or
                    ($result.axis -eq 'ActiveMovement' -and $row.metric -match '^(active_|GeodesicBiology\.ActiveMovement\.|chemistry_(candidates|nodes)_processed$|reactions_ms_per_step$)') -or
                    ($suspendedMixing -and $row.metric -match '^(suspended_mixing_ms_per_tick|resource_(transport|update)_ms_per_tick|environment_update_ms_per_simulated_second|chemistry_nodes_processed|real_seconds|simulated_seconds)$') -or
                    ($result.axis -eq 'VisualProfile' -and $row.metric -ne 'frame_timing_gpu_avg_ms' -and $row.metric -match '^(Replicator|replicator_|frame_timing_|scene_|rendering_visual_sync_|frame_mean_ms$|cpu_main_thread_mean_ms$|frames$|real_seconds$|simulated_seconds$|reactions_ms_per_step$|.*predation.*$|active_integration_steps$|[a-z]+_avg$)') -or
                    ($result.axis -eq 'VisualPreparation' -and $row.metric -match '^(Replicator|visual_preparation_|rendering_visual_sync_|frame_mean_ms$|cpu_main_thread_mean_ms$|frames$|real_seconds$|simulated_seconds$|reactions_ms_per_step$|.*predation.*$|active_integration_steps$|[a-z_]+_avg$)') -or
                    ($result.environment -eq 'Rendered' -and $row.metric -match '^(fps|frame_p95_ms_window_(min|max))$')) {
                    $metrics[$row.metric] = [ordered]@{ reference = $row.reference; candidate = $row.candidate; changePercent = $row.candidate_change_percent }
                }
            }
            $pairResult = [ordered]@{ workload = $first.workload; qualification = $first.qualification
                context = $result.context; environment = $result.environment; timestepPolicy = $result.timestepPolicy
                referenceRecordingLevel = $(if ($first.PSObject.Properties['reference_recording_level']) { $first.reference_recording_level })
                candidateRecordingLevel = $(if ($first.PSObject.Properties['candidate_recording_level']) { $first.candidate_recording_level })
                referenceRadialPose = $first.reference_radial_pose; candidateRadialPose = $first.candidate_radial_pose
                referenceActiveMovement = $(if ($first.PSObject.Properties['reference_active_movement']) { $first.reference_active_movement })
                candidateActiveMovement = $(if ($first.PSObject.Properties['candidate_active_movement']) { $first.candidate_active_movement })
                candidateHorizontal = $first.candidate_backend; referenceCsv = $first.reference_csv; candidateCsv = $first.candidate_csv
                referenceAge = @($first.reference_sim_start, $first.reference_sim_end)
                candidateAge = @($first.candidate_sim_start, $first.candidate_sim_end); metrics = $metrics }
            if ($result.axis -eq 'VisualProfile') {
                $pairResult.detailedGpuTiming = Read-SimulaVitGpuWindows (Join-Path $Directory $first.candidate_csv) $first.candidate_first_window $first.candidate_last_window
            }
            if ($result.axis -eq 'VisualPreparation') {
                $pairResult.referenceVisualPreparation = $first.reference_visual_preparation
                $pairResult.candidateVisualPreparation = $first.candidate_visual_preparation
            }
            $pairResult
        })
        if (Test-Path -LiteralPath $result.summary) {
            $result.acceptance = Get-Content -LiteralPath $result.summary -TotalCount 10 |
                Where-Object { $_ -match '^(Smoke results|Timing |\*\*Timing |Profiling capture completed)' } | Select-Object -First 1
            if ($result.axis -eq 'VisualProfile' -and $result.acceptance) {
                $result.acceptance = 'Timing profile. One rendered early D2 33000 pair compares Basic and Detailed recording.'
            }
            if ($suspendedMixing -and $result.acceptance) {
                $result.acceptance = 'Timing screen. One headless D2 1100 pair compares suspended mixing at the D2 33000 ocean workload.'
            }
        }
        $expectedPairs = if ($profile -or $visibility) {
            $headlessProfile = $result.environment -ceq 'Headless' -and $result.timestepPolicy -ceq 'FixedStep1Over30' -and
                ($result.entry -clike 'RunP3b_Profile_*' -or ($production -and $result.entry -ceq 'RunFinalFast' -and
                    $manifest['framesPerWindow'] -eq 60 -and $capture['framesPerWindow'] -eq 60))
            $renderedProfile = $capture -and $capture['environment'] -and
                $result.environment -ceq 'Rendered' -and $result.timestepPolicy -ceq 'RenderedFrameCapped' -and
                ($result.entry -clike 'RunP3b_Rendered_*' -or ($visibility -and $result.entry -ceq 'RunP6b_Visibility') -or
                    ($production -and $result.entry -ceq 'RunFinalD2' -and $capture['hudPopulationStatistics'] -ceq 'SameFrameSnapshot' -and
                        $capture['visualPreparationActualMode'] -ceq 'OptimizedManaged')) -and
                $result.context -cin 'Editor PlayMode', 'Windows test Player' -and
                $capture['measurementEnvironment'] -ceq $result.environment -and $capture['timestepPolicy'] -ceq $result.timestepPolicy -and
                $capture['environment']['context'] -ceq $result.context -and $capture['renderedCameraFrames'] -gt 0 -and
                $capture['framesPerWindow'] -eq 0 -and $manifest['framesPerWindow'] -eq 0
            $visibilityValid = !$visibility
            if ($visibility -and $capture -and $capture['visibilityFile']) {
                $artifact = Join-Path $Directory $capture['visibilityFile']
                if (Test-Path -LiteralPath $artifact -PathType Leaf) {
                    $shadow = Get-Content -LiteralPath $artifact -Raw | ConvertFrom-Json -AsHashtable
                    $visibilityValid = $renderedProfile -and $shadow.context -ceq $result.context -and
                        $capture['visualPreparationActualMode'] -ceq 'OptimizedManaged' -and
                        $shadow.sampleFrames -ge 3 -and $shadow.sampleFrames -eq $shadow.samples.Count -and $shadow.all.records -gt 0
                    $shadow.Remove('samples')
                    $result.visibility = $shadow
                }
            }
            $capture -and $visibilityValid -and $manifest['expectedPairs'] -eq 0 -and $pairs.Count -eq 0 -and $result.expectedCaptures -eq 1 -and
                ($headlessProfile -or $renderedProfile) -and
                (!$production -or ($capture['recordingLevel'] -ceq 'Basic' -and $capture['suspendedMixing'] -ceq 'ReferenceManaged')) -and
                $capture['startupFilesPreserved'] -eq $true -and $capture['firstMeasuredWindow'] -gt 0 -and
                $capture['firstQualifiedWindow'] -ge $capture['firstMeasuredWindow'] -and
                $capture['lastQualifiedWindow'] -ge ($capture['firstQualifiedWindow'] + 2) -and
                $capture['lastQualifiedWindow'] -le $capture['lastMeasuredWindow'] -and
                ($result.profileMetrics['lifecycle_thermal_evaluated'] -gt 0 -or $result.profileMetrics['lifecycle_benchmark_evaluated'] -gt 0)
        } elseif ($hud) {
            $capture = $manifest.captures | Select-Object -First 1
            $result.pairedCsv = $null
            $capture -and $manifest['expectedPairs'] -eq 0 -and $pairs.Count -eq 0 -and $result.expectedCaptures -eq 1 -and
                $result.entry -ceq 'RunP4a_Hud' -and $result.environment -ceq 'Rendered' -and
                $result.timestepPolicy -ceq 'RenderedFrameCapped' -and $result.context -cin 'Editor PlayMode', 'Windows test Player' -and
                $capture['environment']['context'] -ceq $result.context -and $capture['renderedCameraFrames'] -ge 2000 -and
                $capture['startupFilesPreserved'] -eq $true -and $capture['visualPreparationActualMode'] -ceq 'OptimizedManaged' -and
                $capture['hudFile']
        } elseif ($tail) {
            $capture = $manifest.captures | Select-Object -First 1
            $result.pairedCsv = $null
            $manifest['expectedPairs'] -eq 0 -and $result.expectedCaptures -eq 1 -and $capture['startupFilesPreserved'] -and
                $capture['frameTraceFile'] -and (Test-Path -LiteralPath (Join-Path $Directory $capture['frameTraceFile']) -PathType Leaf)
        } else {
            $pairs.Count -gt 0 -and (!$manifest['expectedPairs'] -or $pairs.Count -eq $manifest['expectedPairs'])
        }
        if ($manifest.status -eq 'completed' -and $result.completedCaptures -gt 0 -and $result.completedCaptures -eq @($manifest.captures).Count -and
            (!$result.expectedCaptures -or $result.completedCaptures -eq $result.expectedCaptures) -and $expectedPairs -and
            !$missing.Count -and $result.acceptance) {
            $result.status = 'completed'
        } elseif (!$result.issue) { $result.issue = 'Campaign, captures, cleanup, or raw artifacts are incomplete.' }
    } catch { $result.issue = $_.Exception.Message }
    $result
}

Export-ModuleMember -Function Read-SimulaVitTestXml, Read-SimulaVitCampaign
