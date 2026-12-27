# Geodesic performance branch verification

Verified against the December 8, 2026 local checkout of `codex/geodesic-performance`. The integration target is `codex/implement-geodesic-planet-prototype-mode`.

**B. Ready for integration with explicitly documented known limitations.** The ordinary suites have one reproduced, known river failure and no unresolved unexpected failures. The headless production capture passed end to end. The rendered Basic measurement qualified and its raw results were verified offline after a post-capture reporting error. The reporting check was corrected and compiled in the final PlayMode run. The single rendered measurement was retained.

## Production settings and optimization decisions

| Setting | Production default |
| --- | --- |
| Lifecycle thermal sampling | `Optimized` |
| Lifecycle thermal execution | `OptimizedManaged` |
| Passive horizontal movement | `BurstParallel`, native minimum 0, batch size 64 |
| Passive radial/pose | `OptimizedManaged` |
| Active movement | `ReferenceManaged` |
| Visual preparation | `OptimizedManaged` |
| HUD population statistics | Same-frame snapshot |
| Suspended-mineral mixing | `ReferenceManaged` |
| Performance recording and Detailed diagnostics | Off in fresh ordinary startup. Existing saved ordinary recording preferences apply. |

P1, P1b, P2, P2b, P6a and P4a remain the accepted production optimizations, with the original acceptance qualifications. P3a managed active movement and P5 cached suspended mixing remain opt-in. P3b further lifecycle work, P4b scheduling/overlap and P6b visibility filtering remain deferred. The reference backends and the existing explicit comparisons remain available. [Performance roadmap](GEODESIC_PERFORMANCE_ROADMAP.md)

| Independent optimization evidence | Measured result and scope |
| --- | --- |
| P1 prepared thermal sampling | Optimized-path Ryzen 5700X baselines and prepared-sampler correctness evidence. The documented branch history leaves formal reference/candidate savings and repeatability open. [P1 results](GeodesicLifecycleThermalOptimization.md) |
| P1b managed thermal execution | A10000 Detailed sampled exposure and eligibility −8.81%, or −9.80% over the later aligned window. A10000 Basic whole-simulation CPU −1.87% in the closer age match. Early D2 lifecycle CPU −2.16%. [P1b captures](GEODESIC_PERFORMANCE_BENCHMARKS.md#p1b-comparison-baseline) |
| P2 Burst parallel horizontal | Three matched A10000 Basic Editor pairs averaged −63.58% horizontal, −30.30% passive total and −9.21% simulation CPU. The early D2 pair measured −7.9% simulation CPU. [Formal P2](GEODESIC_PERFORMANCE_BENCHMARKS.md#p2-formal-editor-campaign) |
| P2b optimized radial/pose | Three matched A10000 Basic Editor pairs averaged −45.03% radial/pose and −7.20% simulation CPU. The early D2 pair measured −43.68% radial/pose and −7.90% simulation CPU. [Formal P2b](GEODESIC_PERFORMANCE_BENCHMARKS.md#p2b-formal-editor-campaign) |
| Lifecycle instrumentation correction | D2 33000 Basic fixed-step headless pair measured −0.296 ms/step (−2.32%) inclusive lifecycle and −0.138 ms/step (−0.57%) simulation CPU. [Color-scope correction](GeodesicLifecycleRegressionAudit.md#bounded-color-scope-correction--december-7-2026) |
| P6a visual preparation | Opposite-order D2 Player pairs measured −1.79 to −1.81 ms/frame in VisualSync. The one-world guard measured −1.28 ms/frame and individual-frame P95 of 81.835 → 80.288 ms. [P6a results](GeodesicVisualPreparationExperiment.md) |
| P4a HUD preparation | Qualified Phase C Windows Player blocks measured 5.840 → 4.563 ms/frame HUD CPU, request-to-Repaint P95 of 8.81 → 7.34 ms and −1.41% pooled frame-time P95 in the late warm workload. Phase A independently measured −1.147 ms/frame. [P4a results](GeodesicHudResponsivenessFeasibility.md) |
| P3a and P5 feasibility | P3a measured −1.70% active CPU and −0.66% simulation CPU in matched C10000 Basic headless. P5 measured −37.9% suspended mixing and −13.4% whole transport against the 15% transport gate in a matched D2 1100 headless pair. [P3a evidence](GeodesicActiveManagedExperiment.md) · [P5 evidence](GeodesicSuspendedMineralMixingFeasibility.md) |

These independent controls describe their own workloads. FPS, simulation CPU and environmental CPU use different denominators. A simple illustrative 1.28 + 1.28 ms/frame from the P6a guard and P4a Phase C would remove about 2.56 ms from a hypothetical unchanged 50 ms frame, or 20.0 → 21.1 FPS. The two savings came from separate age, workload and instrumentation contexts and have no combined measurement.

## Ordinary regression verification

| Suite | Total | Passed | Failed | Skipped | Explicit unselected | Launcher wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| EditMode, Dec 4 documented | 909 | 895 | 1 | 8 | 5 | 150.57 s |
| PlayMode, Dec 4 documented | 84 | 67 | 0 | 1 | 16 | 21.15 s |
| EditMode, Dec 5 archived | 932 | 918 | 1 | 8 | 5 | 148.99 s |
| PlayMode, Dec 5 archived | 104 | 80 | 0 | 1 | 23 | 21.65 s |
| EditMode, final | 947 | 932 | 1 | 9 | 5 | 155.62 s |
| PlayMode, final | 150 | 115 | 0 | 2 | 33 | 21.89 s |

Unity 6000.3.29f1 compiled the affected assemblies. The executed NUnit leaf times span about 140 s for EditMode and 4 s for PlayMode, with individual durations totaling 139.42 s and 3.95 s respectively. The EditMode failure is still `GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius` with `Expected: True` and `But was: False`. The initial licensed PlayMode run (27.29 s) failed only `OtherBenchmarkAxesPinReferenceVisualPreparation`. The stale assertion expected Reference Managed for `SuspendedMixing` even though the established P5 method pins Optimized Managed. The correction verifies both P5 variants and the single final baseline variant against the complete Basic production stack, while retaining the Reference Managed assertions for historical axes. PlayMode then passed in 22.12 s and again in 21.89 s after the Basic reporting fix. The first sandboxed launch stalled at license IPC and returned no test results. [Initial PlayMode](../work/LocalTesting/20261208-200129-PlayMode-2d36341c/summary.json) · [Final EditMode](../work/LocalTesting/20261208-200232-EditMode-6d0374ef/summary.json) · [Final PlayMode](../work/LocalTesting/20261208-201659-PlayMode-e2488684/summary.json) · [Historical suite records](AUTOMATED_LOCAL_TESTING.md#local-validation--2026-12-04)

## Rendered production baseline

The Ryzen 7 5700X and Radeon R9 380 graphical Windows Mono test Player used Direct3D 11, 1024×768 windowed PC quality, 15 workers, the established fixed camera, seed 283 and the saved `D2_30000_Mixed` profile. Requested speed was 1×. The adaptive scheduler executed 9,324 steps at about 1/30 simulated second per step over 86 qualified windows. Basic recording used the early D2 qualification counters. The HUD remained in snapshot mode throughout, with no controlled request or visibility tracing. [Rendered manifest](../work/LocalTesting/20261208-200629-Rendered-RunFinalD2-31a88709/campaigns/Rendered_74228c72/campaign-manifest.json) · [Resolved startup and raw CSV](../work/LocalTesting/20261208-200629-Rendered-RunFinalD2-31a88709/campaigns/Rendered_74228c72)

| Metric | Qualified result |
| --- | ---: |
| Age and measured wall time | 47.39–358.19 simulated s, 432.17 wall s |
| Whole launch, including Player build and teardown | 531.66 s |
| Mean frame time and FPS | 46.35 ms, 21.57 FPS |
| Actual simulation speed | 0.719× |
| Frame-time P95 across individual windows, min / median / max | 68.95 / 72.74 / 91.53 ms |
| Simulation CPU | 25.954 ms/authoritative step, 778.63 ms/simulated s |
| Lifecycle incl. founders, direct loop per visit | 13.901 ms/step, 0.421 µs/visited slot |
| Passive horizontal and passive radial/pose | 1.170 and 2.202 ms/step |
| Active movement and cost per integration substep | 3.918 ms/step, 1.613 µs/substep |
| Biological reactions incl. competition | 2.503 ms/step |
| VisualSync and inclusive HUD marker | 14.694 and 3.787 ms/frame |
| Resource update, transport and suspended mixing | 83.519, 80.604 and 28.932 ms/transport due tick |
| Thermal update | 11.488 ms/thermal due tick |
| Resource plus thermal update | 22.427 ms/simulated s |
| Managed allocation | 68,099 B per sampled frame, 9,324 samples |

Mean population was 32,999.83. Locomotion averaged 25,110 passive, 603 anchored, 5,299 amoeboid and 1,988 flagellar. The largest metabolism groups were photosynthesis (17,000), hydrogenotrophy (8,379) and methanotrophy (7,341). There were 41,036 births, 40,553 deaths, 18,406 predation searches, 255,704 candidates examined and 2,088 attempts/captures. The loop visited 307,689,970 slots and active reference performed 22,648,799 substeps. There were 62 transport/chemistry and 156 thermal ticks, with 6,249,042 chemistry node visits. Burst Parallel ran 3,108 batches and processed all 78,040,038 due horizontal inputs. Native and active fallback counters were zero. Basic lacks the detailed radial/pose breakdown.

The benchmark recorded 9,324 camera frames, 313,313,528 submitted instance records and 307,692 submission calls. Optimized visual preparation processed 232,991,487 passive records, with 1,134,084 passive preparation fallbacks and the ordinary reference path for active organisms. The HUD figure includes the standard `OnGUI` marker's events. Basic supports a P95 per window. This capture has no pooled individual-frame percentile or input-to-Repaint measurement. It misses the average FPS and actual-speed goals, and every reported window P95 exceeds 50 ms.

Peak passive staging, slot map and world mirror payloads were 3,145,728, 131,072 and 1,556,556 B. Managed used-memory snapshots were 454.36 MB before warmup and 547.01 MB after measurement. These are point-in-time Mono heap observations. The post-cleanup snapshot is unavailable. The Player returned to menu and released the benchmark scene and owned world state. The ComputeBuffer shutdown warning recurred after cleanup. [Player log](../work/LocalTesting/20261208-200629-Rendered-RunFinalD2-31a88709/rendered-Player.log)

**Execution and recovery.** The original launcher and NUnit XML record a post-measurement failure, `Missing recorder CSV column replicator_draw_calls`. That column belongs to the per-batch render profiling schema. By then the runner had flushed all 96 windows, verified the environment and backend pins, selected qualified windows 11–96 and validated the standard Basic submission counters. Teardown succeeded through the failure path, which left the manifest's `startupFilesPreserved` field at its initial value. Offline validation checked the qualified data, camera participation, Basic submission and marker evidence, modes and saved-file hashes. It preserved the original failure result and produced a separate metrics file. The corrected entry uses the standard submission counters and existing render markers. Interactive Editor execution and end-to-end rerunning of the corrected rendered reporting path remain unverified in this task. [Original launcher result](../work/LocalTesting/20261208-200629-Rendered-RunFinalD2-31a88709/summary.json) · [Offline validation and metrics](../work/FinalPerformanceVerification/measurements.json)

## Accelerated headless production baseline

`RunFinalFast` passed in 59.01 wall s including launch, world load and cleanup. It used the P5 reference workload `D2_1000_Mixed` with 1,100 organisms, seed 283, requested 10×, fixed 1/30 s steps, 60-frame Basic windows and Reference Managed suspended mixing. Unity ran Editor PlayMode with the Null graphics device and 15 workers. The full D2 domain had 100,791 active nodes, 292,890 horizontal links and 73,786 vertical links. [Headless launch and raw evidence](../work/LocalTesting/20261208-201559-Headless-RunFinalFast-ee6a43b3/summary.json) · [Capture manifest](../work/LocalTesting/20261208-201559-Headless-RunFinalFast-ee6a43b3/campaigns/Headless_b55aa1e6/campaign-manifest.json)

| Metric | Qualified result |
| --- | ---: |
| Age, measurement and headless simulation throughput | 139.67–659.67 simulated s, 22.65 wall s, 22.96 simulated s/wall s |
| Whole simulation CPU | 40.214 ms/simulated s |
| Resource plus thermal CPU | 18.137 ms/simulated s |
| Resource transport, thermal update and suspended mixing | 72.781, 6.041 and 25.641 ms per respective due tick |
| Transport / chemistry / thermal ticks, chemistry node visits | 104 / 104 / 260, 10,482,264 visits |
| Organism work | 15,600 steps, 2,110,863 active integration substeps, 1,129 births and 1,129 deaths |
| Native participation | 5,200 Burst Parallel batches, all 3,566,255 due horizontal inputs processed, zero native or active fallbacks |
| Managed allocation | 86,107 B per sampled Unity frame, 1,560 samples |

Mean population was 1,099.996 with 686 passive, 8 anchored, 304 amoeboid and 102 flagellar organisms and no predator searches. Peak passive staging, slot map and world mirror payloads were 98,304, 4,096 and 1,556,556 B. The fully initialized transport cache held 4,400,168 B in the sampled reference state. Mono used-memory snapshots were 1,196.20 MB before warmup, 1,231.50 MB after measurement and 1,232.31 MB after cleanup. Those snapshots include the Editor and process state without a forced collection. They do not measure retained world ownership. The teardown checks verified released world state and cleared transport and suspended storage, and the launcher confirmed saved files were preserved.

Eight mineral checkpoints matched the archived P5 reference state hashes and mineral totals exactly. At tick 127 all three species had positive inventory at each of the 100,791 active nodes. Maximum absolute residuals for suspended plus sediment against production were 4.51 × 10⁻¹⁰ S0, 3.34 × 10⁻⁶ Fe3 and 7.32 × 10⁻¹⁰ FeS. The reference checkpoint scans are included in wall time. Report the 22.96 figure as headless throughput. [Mineral checkpoints](../work/LocalTesting/20261208-201559-Headless-RunFinalFast-ee6a43b3/campaigns/Headless_b55aa1e6/D2_1100_BurstParallel_r01_seed283_Basic.minerals.json)

## Historical comparison

The reprocessed rendered rows use complete Basic windows inside the common 60–350 s envelope. Aligning that envelope preserves each capture's adaptive window boundaries and the underlying work differences. All five captures in the table are Ryzen 7 5700X Direct3D 11 results. [Reprocessed windows and work](../work/FinalPerformanceVerification/measurements.json)

| D2 33000 capture | Context and dimensions | Age, simulated s | FPS / actual speed | Simulation / lifecycle ms per step | VisualSync ms/frame |
| --- | --- | --- | --- | --- | --- |
| November P1b optimized, historical early window | Editor, original schedule | 56–338 | 19.79 / 0.660× | 26.804 / 12.170 | — |
| P2 optimized | Editor, 1435×606 | 60.63–349.73 | 20.30 / 0.677× | 24.825 / 12.284 | 16.310 |
| P2b optimized | Editor, 1357×634 | 61.69–349.46 | 21.21 / 0.707× | 23.302 / 12.003 | 15.967 |
| P6a optimized, reverse-order control | Windows Player, 1024×768 | 61.37–347.77 | 20.84 / 0.695× | 26.577 / 14.321 | 14.896 |
| Final production | Windows Player, 1024×768 | 61.92–347.46 | 21.58 / 0.719× | 25.944 / 13.901 | 14.680 |

The original measurement record has a post-P1 D2 33000 Detailed result of 19.80 FPS at 0.660× and earlier P0 D2 evidence at 11,000 organisms. No pre-P1 D2 33000 control is available. The final Player aligns most closely with the P6a Player, with comparable resolution, Basic recording and early ages, but averages 1,920 flagellars versus 2,329, about 20.59 million active integration substeps versus 23.08 million, and 2.501 versus 2.484 ms of reactions per step. The final run also includes the promoted HUD, the lifecycle correction and a different qualification setup. The earlier Editor runs used different Game View sizes and lacked some later qualification evidence. The separately qualified P4a Phase C used similar Player graphics but 4,952–5,964 flagellars at ages 357–426 with HUD blocks and a request proxy. Use its independent gain for HUD attribution. [Original and post-P1 baselines](GEODESIC_PERFORMANCE_BENCHMARKS.md#post-p1-simulation-baseline) · [P1b provenance](GEODESIC_PERFORMANCE_BENCHMARKS.md#p1b-capture-provenance) · [P4a evidence](GeodesicHudResponsivenessFeasibility.md#phase-c-result-and-promotion-recommendation)

The headless P5 reference compares over windows 8–32, age 139.67–639.67. Both captures have 15,000 steps, 100 transport ticks, 250 thermal ticks, 1,994,869 active substeps and matching environmental checkpoints. Archived P5 reference → final production measured 22.433 → 23.109 simulated s/wall s, 41.389 → 40.143 simulation CPU ms/simulated s, 18.961 → 18.140 environment ms/simulated s, 74.376 → 72.802 transport ms/tick and 7.040 → 6.039 thermal ms/tick. This is a comparison of two reference runs on the same workload. Run-to-run variation remains unresolved. [Archived P5 evidence](GeodesicSuspendedMineralMixingFeasibility.md#coupled-headless-comparison)

## Scope and compatibility audit

- The local target and its local remote-tracking ref both resolve to `00c2482`. The starting performance HEAD was `c34b091`, 29 commits ahead of the target and one ahead of its own remote-tracking ref. The local target has no divergent commits. The initial working tree was clean. The target comparison covers 203 tracked files, including earlier independent river/lake maintenance, legacy test retirement and curated fermentation/sulfur evidence. This verification preserved those commits and made no hydrology or numerical policy changes.
- The branch adds runtime thermal, passive, active, visual, HUD and suspended-mixing routes with explicit reference modes, plus opt-in A/B and diagnostic entries, session snapshots, benchmark profiles, qualification counters, profiler markers, and the launcher/parser. Detailed lifecycle sampling, HUD event traces and P6b visibility scans remain tied to their existing opt-ins. The GPU-buffer lifetime diagnostic is a tracked opt-in for development Windows Players. Keep it disabled during production measurement. Keep Unity logs, generated Player builds, local profiles, scratch analyses and captures under ignored `work/` or the Unity user-data directory. The tracked `Artifacts/FermentationAudit` and `Artifacts/SulfurAudit` JSON files predate this verification. Review them as existing branch evidence. No generated result files were added to tracked source.
- Startup profiles wrap the existing versioned ordinary configuration and optional experiments. Ordinary last-used JSON omits session-only experiment choices. The existing profile opt-in applies explicit settings, omission of the experiment block restores defaults, and field-level fallback continues to follow the startup guide. The benchmark implementation clones the workload and now restores the pre-benchmark configuration, profile baseline, experiment choices, autosave, presentation, fixed-step switch and recorder session on teardown. The world owner clears the opt-in suspended mixing flag with derived transport and sediment state. Profiling starts only after the configured world has initialized. [Startup and fallback contract](StartupSetupTabs.md#configuration-profiles)
- The Geodesic biology runtime owns the persistent passive-horizontal staging arrays and topology mirrors. Staged Managed, Burst Sequential and Burst Parallel share those buffers. Parallel dispatch completes synchronously. Replacement, partial allocation failure, transition to reference, menu teardown, regeneration and destruction release the applicable buffers. Reference horizontal allocates no such native staging. Thermal sampling caches, radial/pose, active managed paths, HUD snapshots, render preparation arrays and the P5 cache are managed. Recorder handles are disposed when the capture ends. The pre-existing graphics shutdown warning has separate unresolved ownership.
- `Packages/manifest.json` and `Packages/packages-lock.json` are identical to the target. Runtime and PlayMode assembly definitions reference the already installed Burst package. Unity and Test Framework remain pinned to 6000.3.29f1 and 1.6.0. The branch also carries three iOS thermal FPS fields in `ProjectSettings/ProjectSettings.asset`. They are outside the Windows verification and should receive explicit review during integration.

## Persistence verification

SHA-256 hashes were identical for all ten saved startup profiles and `startup_config.json` before and after the task. All eleven configurations retain Hydrogen → Fermentation probability **0.02**. Ordinary startup and named-profile fallback tests passed, including explicit experiment opt-in and missing or unknown backend values. The HUD tests exercised menu reset and world replacement, the passive movement tests exercised regeneration and ownership, and the suspended cache fixture exercised conservation, cache release and reset of its session opt-in. The benchmark verified the original menu configuration and experiment settings on teardown of both worlds. [Before hashes](../work/FinalPerformanceVerification/settings-before.json) · [After hashes](../work/FinalPerformanceVerification/settings-after.json) · [EditMode evidence](../work/LocalTesting/20261208-200232-EditMode-6d0374ef/test-results.xml) · [PlayMode evidence](../work/LocalTesting/20261208-201659-PlayMode-e2488684/test-results.xml)

## Changed files and artifacts

- Runtime cleanup and its regression assertion. [Startup benchmark state](../Assets/Scripts/Core/Startup/SimulationStartupController.Benchmark.cs) · [Resource owner](../Assets/Scripts/Planet/Environment/ResourceSimulation/GeodesicOceanResourceField.cs) · [Resource parity tests](../Assets/Tests/EditMode/GeodesicEnvironmentalCpuParityTests.cs)
- Single production benchmark entries, report fields, standard submission validation and production pin tests. [Runner](../Assets/Tests/PlayMode/GeodesicPerformanceBenchmarkTests.cs) · [Benchmark statistics](../Assets/Tests/PlayMode/GeodesicBenchmarkMeasurements.cs) · [Manifest and summary](../Assets/Tests/PlayMode/GeodesicBenchmarkReport.cs) · [Recorder tests](../Assets/Tests/PlayMode/SimulationPerformanceRecorderTests.cs) · [Launcher parser](../Tools/Testing/SimulaVitResults.psm1)
- Consolidated documentation. [Roadmap](GEODESIC_PERFORMANCE_ROADMAP.md) · [Benchmark guide](GEODESIC_PERFORMANCE_BENCHMARKS.md) · [Testing guide](AUTOMATED_LOCAL_TESTING.md) · [Project status](PROJECT_STATUS_AND_NEXT_STEPS.md)
- Raw launches, manifest, CSV, configuration snapshots, checkpoint JSON and test XML remain under `work/LocalTesting`. The offline script, computed values and hashes are under `work/FinalPerformanceVerification`. Both launches used the primary checkout. No disposable project or duplicate Unity Library was created. [Rendered launch](../work/LocalTesting/20261208-200629-Rendered-RunFinalD2-31a88709) · [Headless launch](../work/LocalTesting/20261208-201559-Headless-RunFinalFast-ee6a43b3) · [Offline analysis](../work/FinalPerformanceVerification)

## Outstanding limits

- The known river visible-grade audit failure remains a hydrology issue. The final lake-sediment terrain coverage contract and transparent batch ordering still block P6b. The unidentified ComputeBuffer shutdown warning is a separate graphics cleanup issue. [River and test history](GeodesicTestSuiteMaintenance.md) · [Lake-sediment and ordering evidence](GeodesicVisibilityFilteringFeasibility.md#phase-a2--correctness-blockers)
- The long-term targets remain 30 FPS, 0.95× actual speed at requested 1× and frame P95 ≤50 ms at D2 33000. Input-to-visible response, later ecosystem ages, multi-seed ecology, and formal repeated production performance are outside the two final baselines.

## Integration decision

Decision B was accepted for fast-forward integration into `codex/implement-geodesic-planet-prototype-mode`. The integration preserves the verified tree and the full performance history. The accepted test and measurement evidence applies to that tree. See the [project status](PROJECT_STATUS_AND_NEXT_STEPS.md#december-8-performance-integration) for the production stack and open goals.
