# Geodesic performance baselines and benchmarks

The December 3, 2026 P2b Editor campaign supplies the provisional production baseline for subsequent performance phases. It uses **Burst Parallel** passive horizontal execution and **Optimized Managed** radial/pose execution. The P2, P1b and post-P1 results remain available as historical comparison baselines. [Performance roadmap](GEODESIC_PERFORMANCE_ROADMAP.md) · [Earlier P0 measurements](GEODESIC_PERFORMANCE_ROADMAP.md#preliminary-user-run-p0-measurements)

The [local launcher](AUTOMATED_LOCAL_TESTING.md) selects the same explicit methods by exact test name. Rendered runs keep the adaptive scheduler and historical measurement rules. Headless runs use a tagged fixed-step CPU screen with additional work qualification. Keep its absolute timings in a separate series.

The December 4 local A10000 Basic screen qualified in both the headless Editor and the graphical Windows test Player. Radial/pose CPU fell 46.06% and 46.11%, respectively. Whole-step CPU fell 8.97% and 7.27%. The headless pair matched exact step and recorded work counts. The Player pair qualified under the rendered age and ecology rules. [Local validation evidence](AUTOMATED_LOCAL_TESTING.md#local-validation--2026-12-04)

## Final production baselines

`RunFinalD2` captures one early D2 33000 Basic world at 1×, seed 283, with the ordinary adaptive capped scheduler and fixed benchmark camera. It explicitly applies the production execution modes, including Optimized Managed visual preparation and the same-frame HUD snapshot throughout warmup and measurement. It retains the early D2 qualification counters and records the existing camera callbacks and batch submission counts. Basic exports individual-window P95 values. Their largest value is the highest window P95. A pooled P95 requires raw frame samples.

`RunFinalFast` captures one Basic D2 1100 world with the archived P5 reference workload. It uses seed 283, fixed 1/30 s steps, ten steps per Unity frame, 60-frame windows and the original warmup, measurement and alignment rules. Its Reference Managed suspended mixing runs over the same D2 environmental geometry. The existing mineral checkpoints check conservation and are also part of the archived reference's wall time. Report its throughput as simulated seconds per headless wall second.

Use the qualified windows for baseline metrics. Frame-weight window marker averages before dividing by authoritative steps, simulated seconds or due ticks. Derive thermal tick counts from the change in integrated thermal time over a window span and its 2 s cadence. Transport publishes on its separate 5 s cadence. The final report carries full qualified results and common-age historical comparisons. [Final verification](GEODESIC_PERFORMANCE_INTEGRATION_READINESS.md) · [Launcher and interactive Editor instructions](AUTOMATED_LOCAL_TESTING.md#final-production-baselines)

## P3b headless lifecycle baselines

The December 4 A10000 and D2 33000 single-capture entries qualified in Null-device Editor PlayMode at the fixed 1/30-second step. The archived C10000 Detailed ReferenceManaged capture supplies the active-heavy comparison. All three use seed 283 and the accepted production optimization stack.

| Qualified Detailed headless baseline | Lifecycle / simulation CPU ms/step | Lifecycle share | Sampled temperature / exposure / maintenance / gate CPU ms/step |
| --- | ---: | ---: | --- |
| A10000 passive | 4.556 / 7.363 | 61.9% | 2.377 / 1.364 / 0.651 / 0.688 |
| C10000 active-heavy, archived | 4.476 / 10.428 | 42.9% | 2.422 / 1.282 / 0.650 / 0.734 |
| D2 33000 early mixed | 11.315 / 22.362 | 50.6% | 3.999 / 3.997 / 2.160 / 2.457 |

D2 qualified over 9,300 steps from simulated age 44.97–354.97 s. It recorded mixed metabolic and locomotion participation, 62 chemistry and transport ticks, 310 simulated seconds of thermal integration, 2,264 predation captures and 3,100 passive Burst Parallel batches. All due passive horizontal inputs were processed and there were zero unexpected fallbacks. Both new captures completed cleanup and startup file checks. Single-capture qualification establishes workload evidence for early mixed headless profiling. Paired equivalence and optimization acceptance require their own comparisons.

Lifecycle is the directly timed loop. The four Detailed child scopes use sampled extrapolation, and their sum can exceed the parent. Rendered early D2 remains a separate baseline at **12.017 lifecycle CPU ms/step**. Older mature D2 also remains separate given its different production stack and ecological composition. [Qualified windows, work counts and raw artifacts](GeodesicLifecycleOptimizationFeasibility.md#qualified-headless-profiles) · [Single-capture launcher entries](AUTOMATED_LOCAL_TESTING.md#p3b-single-capture-profiling)

The December 7 D2 33000 Basic correction comparison matched all 62 qualified fixed-step windows. Moving the disabled color timing scope off unselected visits reduced lifecycle CPU from **12.726 to 12.430 ms/step** and whole-step CPU from **24.084 to 23.946 ms/step** in the single headless pair. Both captures used common qualification counters. The historical graphical 0.847 ms/step gap remains a separate result. [Correction, work comparison and manual rendered check](GeodesicLifecycleRegressionAudit.md#bounded-color-scope-correction--december-7-2026)

### Phase A2 final attribution

The final early D2 Basic and Detailed single captures matched all compared work across 9,300 steps from simulated age 44.97–354.97 s. Basic recorded **12.027 lifecycle / 23.049 simulation CPU ms/step** and Detailed recorded **12.532 / 23.606**. The increase was **4.2%** in inclusive lifecycle and **2.4%** overall. Nested sampled parent estimates were about 1.8–2.6× the earlier same-work Phase A estimates. Treat them as instrumented envelopes.

The empty-range route accounted for **76.5%** of temperature samples. Only **0.33%** of accesses to the coarse cache reached an ocean field read. Vent influence and blending were the larger measured child of the prepared miss. Thermal response was optimal in **85.4%** of sampled evaluations. The built-in color callback produced an unchanged packed value in **77.9%** of its samples, which bounds the potential frequency of a shortcut and leaves exact eligibility unmeasured. [A2 branches, tests and raw data](GeodesicLifecycleOptimizationFeasibility.md#phase-a2-targeted-lifecycle-attribution)

## P4a rendered HUD acceptance and promotion

`RunP4a_Hud` uses one continuous early-to-active-heavy D2 33000 world at seed 283, requested 1× and the production stack. It compares the reference HUD census and a same-frame census snapshot in counterbalanced blocks. It retains a Basic recorder CSV for warm-up context and writes `hud-feasibility.json` for frame, HUD event, managed allocation and application-side Repaint latency measurements. Qualify per-mode execution and comparable biology from the sidecar. Ordinary rendered sessions use the promoted snapshot. This entry explicitly selects the reference for warmup and both modes for measured blocks, then restores the gameplay default and detaches its measurement. Archived capture modes remain as recorded. [Protocol and limitations](GeodesicHudResponsivenessFeasibility.md)

The qualified Windows Player screen saved **1.147 ms/frame** from the whole HUD marker and halved organism visits. Mean frame time was **49.383 → 48.372 ms**, individual-frame P95 **80.697 → 79.552 ms**, and application request-to-Repaint P95 **8.93 → 7.03 ms**. The reversed Phase B screen reproduced a **1.154 ms/frame** HUD saving with 60 application-side request samples per mode. Five Phase B blocks missed the original flagellar floor. Phase C required a sustained start band, qualified all eight blocks and saved **1.276 ms/frame**. Pooled frame P95 was **77.721 → 76.626 ms** and command-to-Repaint P95 **8.81 → 7.34 ms**. [Phase C acceptance](GeodesicHudResponsivenessFeasibility.md#phase-c-result-and-promotion-recommendation) [Initial screen](GeodesicHudResponsivenessFeasibility.md#windows-player-result) · [Phase B and raw artifacts](GeodesicHudResponsivenessFeasibility.md#phase-b-result-and-acceptance-decision)

## P5 Phase A suspended-mineral mixing

One matched headless pair used the saved `D2_1000_Mixed` profile at seed 283, requested 10× and a fixed 1/30-second step. The environment retained the D2 33000 geometry and tick cadence, with 100,791 active nodes, 292,890 horizontal links and 73,786 vertical links. All three suspended mineral species were positive throughout the active domain at the sampled checkpoints. Mixing fell **26.419 → 16.394 ms/tick** and transport fell **74.376 → 64.379 ms/tick** over 100 matched transport ticks. Whole simulation CPU fell **4.9% per simulated second**. Environmental checkpoint hashes and work counts matched. Complete transport improved **13.4%**, below the 15% gate. Phase A recommends deferral and retains the reference default. [Feasibility report and artifacts](GeodesicSuspendedMineralMixingFeasibility.md)

The opt-in `RunP5_Mix` entry reproduces this headless comparison through the local launcher. It records mode and inventory checkpoint sidecars and requires matched environment and biology work. The P4a run may be read independently. In `hud-feasibility.json`, `frames[].mode` identifies visual preparation and `hud[]` holds the measured HUD event counts. New sidecars include `frameModeMeaning`. [Local launcher](AUTOMATED_LOCAL_TESTING.md) · [Archived P4a reprocessing](GeodesicSuspendedMineralMixingFeasibility.md#archived-d2-33000-evidence)

## P6a rendered visual synchronization

The early seed-283 D2 33000 graphical Windows Player qualified one Basic and one Detailed capture under the production stack at requested 1×. Basic's complete measured range averaged **20.62 FPS**, **0.687×**, **48.51 ms/frame**, and **26.006 ms/step** of simulation CPU. The matched Basic/Detailed VisualSync timings were **16.305 / 16.285 ms/frame**. Detailed measured **15.685 ms/frame** in the renderer outside batch flush and **0.599 ms/frame** in flush including **0.551 ms/frame** at the draw API. The renderer submitted about 33,388 records with 33 C# draws and 99 color array calls per frame. The observed data favor one bounded exact managed preparation pilot. [Feasibility and workload evidence](GeodesicVisualSynchronizationFeasibility.md) · [Reprocessed compact summary](../work/LocalTesting/20261204-222354-Rendered-RunP6a_D2_33000-cfe0bc7d/summary.reprocessed.json)

The legacy `rendering_visual_sync_avg_ms` aggregate continues to include the organism, ocean Fe2/sediment and vent scopes. The P6a Detailed columns identify batch flush, property calls and draw submission separately. Unity owns GPU instancing storage and transfer. The whole-scene GPU estimate is **17.14 ms** from the plausible subset of Detailed timing windows. Three matched GPU windows had impossible timestamp averages and were excluded from that estimate. Use the paired CSV to recover work totals and the reprocessed summary for the screened GPU timing.

### Phase B exact managed preparation screen

One fresh rendered Windows Player Basic pair qualified at 1024×768 Direct3D 11. Reference Managed and Optimized Managed measured **16.505 / 14.716 ms/frame** VisualSync, a **1.789 ms/frame** saving and **10.84%** inclusive renderer reduction. FPS rose **20.43 → 21.04**, and actual simulation speed rose **0.681× → 0.701×**. The highest window P95 rose **78.23 → 84.14 ms** while the median of window P95 values fell **74.31 → 73.00 ms**. Whole-frame GC averaged **61.6 → 66.0 kB/frame**. The optimized path processed **229.6 million** passive visits in the matched windows. Retain the Reference Managed default and seek approval for a repeatability check with tail and allocation review. [Phase B metrics and limitations](GeodesicVisualPreparationExperiment.md#rendered-basic-ab-screen) · [Compact summary](../work/LocalTesting/20261205-235420-Rendered-RunP6a_Preparation_D2_33000_Basic-2a5d2ccc/summary.json)

### Phase C reverse-order repeatability

The optimized-first Basic pair qualified and saved **1.809 ms/frame** at **16.722 → 14.912 ms/frame** VisualSync. Mean saving across the two qualified pairs was **1.799 ms/frame**. Reverse-pair FPS rose **20.36 → 20.83** and speed **0.679× → 0.694×**. The worst window P95 rose in both pairs, while the median window P95 fell. Raw windows show a common allocation spike around simulated age 50 seconds that age trimming included asymmetrically. Full-capture and sensitivity evidence do not establish an allocation regression. Phase D subsequently checked the tail behavior before promotion. [Phase C analysis](GeodesicVisualPreparationExperiment.md#phase-c-repeatability-verification) · [Reverse compact summary](../work/LocalTesting/20261206-085508-Rendered-RunP6a_PreparationReverse-6ad056ed/summary.json)

### Phase D frame-tail guard

The one-world counterbalanced guard qualified 1,000 individual frames per mode. Optimized Managed reduced pooled P95 **81.835 → 80.288 ms** and lowered P95 in all four adjacent comparisons. Mean VisualSync fell **17.391 → 16.114 ms/frame**. Active integration and flagellar means differed by less than 0.1%, with comparable environmental publications. Phase E promoted Optimized Managed by explicit approval. [Phase D protocol, results and limits](GeodesicVisualPreparationExperiment.md#phase-d-frame-tail-guard)

### Phase E production default

New gameplay defaults to Optimized Managed visual preparation. The shared benchmark entry points retain explicit reference preparation for non-comparison axes, including older P2/P2b/P3 entries and the P6a Basic/Detailed profile. The preparation pairs explicitly select both modes, and the frame-tail guard starts in Reference Managed and switches per its original ABBA BAAB sequence. Historical artifacts retain their original modes and schemas.

## P6b rendered visibility feasibility

`RunP6b_Visibility` uses one early D2 33000 Basic capture with the corrected production stack, explicitly pinned OptimizedManaged visual preparation, seed 283, and the capped adaptive scheduler at requested 1×. It supports the established interactive graphical Editor and automated graphical Windows Player routes. Organism and instance participation come from sampled actual submission arguments for the fixed game camera. The raw artifact includes separate frustum, terrain, overlap, combined and fallback counts and scan cost. Every batch still reaches the original draw API. [Feasibility and evidence](GeodesicVisibilityFilteringFeasibility.md) · [Local commands](AUTOMATED_LOCAL_TESTING.md#p6b-single-rendered-visibility-diagnostic)

The qualified Direct3D 11 Windows test Player run used 1024×768 at PC quality. It measured **14.802 ms/frame** VisualSync, **47.533 ms/frame** mean duration, **21.04 FPS** and **0.701×** actual speed across 9,093 qualified frames. In 72 sampled frames, the fixed camera's frustum rejected **0 of 2,376,000** organism visits. The actual lake-sediment terrain mesh failed the base-topology occlusion audit, leaving all **2,418,456** sampled instance records in the submission path. The observer averaged **6.477 ms per sample**, or **0.051 ms/frame** at that cadence across the qualified range. These are absolute diagnostic results. The Player was the only measured context for P6b. [Compact launch summary](../work/LocalTesting/20261207-182718-Rendered-RunP6b_Visibility-67750920/summary.json) · [Result details](GeodesicVisibilityFilteringFeasibility.md#qualified-graphical-windows-player-capture)

## Automated P2 benchmarks

Open **Window → General → Test Runner → PlayMode**. Expand **SimulaVit.PlayModeTests → GeodesicPerformanceBenchmarkTests**, select one method by name, and click **Run Selected**. Start with **RunSmokeBenchmark**. It runs a short A1000 Reference/Parallel pair through generation, founder arrival, horizontal dispatch, CSV finalization and world unload. Use it to verify the workflow before launching a long campaign.

The benchmark methods are explicit and use the `SimulaVitPerformanceBenchmarks` category. Unity Test Framework **1.6.0** sends an exact method-name filter for a selected leaf and skips explicit tests on unfiltered **Run All**. Use the category to find the fixture and select the specific method to run. Campaign methods schedule every workload internally.

| Test Runner entry | Default source profile | Speed | Recording |
| --- | --- | ---: | --- |
| `RunP2_A10000_Basic` | `A_10000_Basic` | 10× | Basic |
| `RunP2_A10000_Detailed` | `A_10000_Basic` | 10× | Detailed |
| `RunP2_A1000` | `A_1000_Basic` | 10× | Basic |
| `RunP2_D2_11000` | `D2_10000_Mixed` | 10× | Basic |
| `RunP2_D2_33000` | `D2_30000_Mixed` | 1× | Basic |
| `RunP2_C10000` | `C_10000_Active_Chemotaxis` | 10× | Basic |

`RunP2_ScreeningCampaign` runs these six pairs in table order. `RunP2_FormalAcceptanceCampaign` runs eight pairs by default, with three A10000 Basic pairs in total. The harness explicitly selects Reference Managed and Burst Parallel horizontal execution and reverses the order on alternating repetitions. Both use Reference Managed radial/pose execution, Optimized thermal sampling, Optimized Managed lifecycle thermal execution, native minimum zero, parallel batch size 64 and fixed seed 283. Each capture generates a fresh `PlanetScene` world through New Game startup, with ordinary rendering, HUD, telemetry and generation caches. The main camera is fixed at pitch 15°, yaw 0° and distance 24 scene units by default. Orbit input is locked while the camera renders normally.

### Benchmark profile migration

The table gives the exact base filenames under `Application.persistentDataPath/StartupProfiles`. A10000 Basic and Detailed share the existing A10000 profile. Detailed is applied as a recording override. To install copies from another machine, copy the `.profile.json` files to the folder opened by **New Game → Profiles → Open Profiles Folder**. If the files are unavailable, use the common settings and workload definitions below to create them in New Game.

To save speed in an existing benchmark definition, turn off **Save last-used configuration automatically**, load the named benchmark profile, set **New Game → Planet → Simulation speed multiplier** to the table value, then use **Profiles → Save As** with a new name. Use **Save** only when deliberately updating a dedicated benchmark profile. A saved Detailed copy can include session experiment settings for manual use. When using copies with new names, map their names in `benchmark-settings.json`. Keep the biological values from the benchmark definitions, including Hydrogen → Fermentation **0.02**. The runner reads the original profiles without saving to them and applies the table speeds in memory even when older profiles omit the new field.

### Campaign settings and mature windows

Create `BenchmarkResults/benchmark-settings.json` under `Application.persistentDataPath` to override defaults. Fields omitted from the top-level object use the built-in values. A workload override can point to any compatible named Geodesic profile and can specify a supported positive `speedMultiplier`. An omitted or zero override speed uses the table speed. `includeBurstSequential` adds a third capture per pair and a separate comparison against Reference. Set `revision` to the Git SHA and working-tree description for the run.

For example, use the following file with **RunP2_D2_33000** for a mature campaign. Remove or change the file before returning to the early screening matrix. An example mapping is included for a separately saved A10000 Detailed profile. Omit the mapping unless that profile exists.

```json
{
  "seed": 283,
  "warmupSimulatedAge": 900,
  "warmupRealSeconds": 5,
  "targetSimulatedAge": 1100,
  "minimumMeasuredSimulatedSeconds": 100,
  "minimumMeasuredRealSeconds": 60,
  "maximumCaptureRealSeconds": 7200,
  "repetitions": 3,
  "includeBurstSequential": false,
  "cameraPitch": 15,
  "cameraYaw": 0,
  "cameraDistance": 24,
  "guardRegressionPercent": 5,
  "revision": "",
  "workloads": [
    { "id": "A10000_Detailed", "profile": "A_10000_Detailed", "speedMultiplier": 10 }
  ]
}
```

The workload IDs are `A10000_Basic`, `A10000_Detailed`, `A1000_Basic`, `D2_11000`, `D2_33000` and `C10000_Active`. Settings apply to the selected test. The default screen uses a warm-up of 40 simulated seconds and five real seconds, an end age of at least 350 simulated seconds, and at least three complete windows and 60 measured real seconds per capture. The default measured simulated-duration minimum is zero. Generation, warm-up and capture share a per-capture timeout of 3,600 unscaled real seconds. Allow longer for slow cache misses or mature stress captures. Each non-smoke capture records two additional full windows so that trimming to a shared age range can retain enough data. World cleanup has its own 120-second wait budget. A synchronous Unity generation stage must return before the runner can observe a timeout.

### Results, interruption and timing acceptance

Results are written under `Application.persistentDataPath/BenchmarkResults/<campaign-id>/`. On Windows the root is `%USERPROFILE%\AppData\LocalLow\DominikThomas\SimulaVit\BenchmarkResults`. Search the Console for `[SimulaVitBenchmark]` to find the directory and see startup, capture and cleanup progress for each backend. The campaign manifest records settings and capture status. The directory also holds original and resolved profiles, raw CSVs with companion configuration snapshots, per-capture summaries, `paired-comparisons.csv` and `campaign-summary.md`.

- **Completed** means the expected backend processed horizontal inputs, the recorder flushed the valid CSV and configuration, and the owned world was cleaned up. Native success requires actual compiled-backend counters and zero fallback. Regressions and ecological mismatches remain in the reports.
- **Incomplete** identifies interrupted runs, timeouts and infrastructure failures. The runner stops at the failure and checkpoints any available partial CSV and summary. In Editor, use **Cancel Run**. For a test Player, quit it normally. Unity shutdown can interrupt asynchronous cleanup, so check the cleanup field. After a forced process stop, a **running** manifest or **starting** capture indicates an interrupted run. Earlier files and flushed raw rows remain available.
- The raw CSV starts when the generated world is ready and includes warm-up and any flushed partial tail. The summary records the first and last eligible complete row numbers. Pairing uses full windows within the shared simulated-age interval, checks at least 90% span overlap, and requires the configured duration and age on both sides. Nominal population (±10%), paired population (5%), and paired locomotion and metabolic shares (5 percentage points) qualify comparisons. A workloads require at least 95% hydrogenotrophs and 95% passive locomotion. The C workload needs at least 60% active locomotion with sensing and integration, and each D2 workload needs at least two metabolisms at 5% each. Review the actual population bands when a target is unattained.
- `paired-comparisons.csv` includes both age ranges, weighted work and timing metrics, composition, and candidate percentage change. The summary shows cost savings with the opposite sign. Simulation CPU ms/step is step weighted, stage timings are reconstructed from frame-weighted elapsed time, and frame/GC metrics use their own sample counts. Frame-time tails are reported as the range of individual window P95 values. Raw CSVs are the primary evidence.
- Formal timing requires three qualified A10000 Basic pairs, at least 15% lower total passive cost on each, and a whole-step gain exceeding the spread of repeated Reference runs. The report screens small, active and mixed guards for step and passive cost regressions using `guardRegressionPercent`, with 5% as a provisional review threshold. Review frame tails, GC, retained memory and uncertain guards alongside independent numerical, conservation and ecological evidence. [P2 acceptance contract](GeodesicPassiveHorizontalExperiment.md#approved-numerical-contract)

Use a fixed Game View size, graphics API, Quality preset, VSync and frame-rate settings. Keep the Editor focused on the same view during both captures, and leave the in-game controls untouched. Keep Deep Profile and allocation call stacks off. The per-capture environment records the actual Unity version, Editor or Player context, graphics and display state, camera, quality, Burst state and hardware. For a standalone comparison, use the **Player** tab with the active standalone build target, select the same explicit method and click **Run Selected**. Use a graphical, Burst-enabled Development test Player with `PlanetScene` and the named profiles available in its persistent data path. Keep Editor and Player evidence in separate series.

Before interpreting automated timing against the prior manual baseline, make an A10000 Basic manual pair on the same revision and machine. Use the stored profile and match the frame cap, quality, viewport, telemetry, recorder interval, camera pose and speed. Compare the same post-warm-up simulated ages and population, then record the observed Test Runner overhead or difference. Review both sets of raw captures before combining evidence. Smoke timings are intended for workflow checks.

## Automated P2b benchmarks

Use the same explicit PlayMode fixture and select a P2b method directly. Both captures run **Burst Parallel** horizontal movement with native minimum **0** and batch size **64**, **Optimized** thermal sampling and **Optimized Managed** lifecycle thermal execution. The pair changes only **Passive radial/pose execution**, comparing **Reference Managed** and **Optimized Managed**.

| Test Runner entry | Workloads |
| --- | --- |
| `RunP2b_A10000_Basic` | A10000 at 10×, Basic |
| `RunP2b_A10000_Detailed` | A10000 at 10×, Detailed |
| `RunP2b_ScreeningCampaign` | A1000 Basic, A10000 Basic and Detailed, C10000 Basic and D2 11000 Basic at 10×, and D2 33000 Basic at 1× |
| `RunP2b_FormalAcceptanceCampaign` | Same workloads with three A10000 Basic pairs in total |

P2b uses the same profiles, warm-up, matched-age qualification, duration, seed, camera, environment checks, output preservation and cleanup as P2. Profile name overrides still apply. The radial/pose campaigns use the table speeds and two captures per pair. The existing extra Sequential capture and speed overrides apply to the horizontal campaigns. The formal P2b campaign fixes A10000 Basic at three repeats and uses the configured repetition count for the other workloads. It alternates capture order by repetition.

The manifest records `optimizationAxis` and both effective movement modes per capture. The paired CSV records `optimization_axis` and both radial mode values, alongside the horizontal candidate backend. The `radial_pose_ms_per_step` row includes `radial_pose_improvement_percent`, where positive means faster. Its source is the existing inclusive `GeodesicBiology.PassiveMovement.VisualTarget_avg_ms` marker. The raw CSV and companion configuration carry the effective radial/pose mode. Detailed adds sampled validation and combined radius/position timings and the aggregate fast-path, full-path and actual-repair counts.

The P2b gate is at least **20%** lower inclusive radial/pose CPU at A10000 Basic, with whole-step gains above the repeated reference spread. The report checks A1000, C10000 and both D2 workloads for regressions in whole-step and radial/pose cost against the existing guard threshold. Review GC, frame tails, memory and exact correctness independently. Each axis sets its own capture modes explicitly. A horizontal comparison with Optimized Managed radial/pose is a separate configuration from historical P2. [P2b acceptance evidence](#p2b-formal-editor-campaign)

## Automated P3a benchmarks

`RunP3a_C10000_Basic` and `RunP3a_C10000_Detailed` each run one explicit headless or rendered pair through the existing PlayMode fixture. P3a selects seed 283, `C_10000_Active_Chemotaxis`, requested 10×, Burst Parallel with minimum 0 and batch 64, Optimized Managed radial/pose and the production thermal modes. Only Active movement execution varies. The P3a entries pin the benchmark profile, speed, seed and comparison count independently of P2/P2b campaign overrides.

Headless P3a requires the existing 60% active share and positive sensing/integration, plus at least 10% of each active locomotion. The pair checks identical fixed-step ages and window work, actual mode selection, zero unexpected horizontal fallback, continuing environment publications and cleanup. Read Basic for screening and Detailed for attribution. [P3a implementation and results](GeodesicActiveManagedExperiment.md) · [Local test launcher](AUTOMATED_LOCAL_TESTING.md)

The December 4 headless screens both qualified at **99.67–499.67 sim s**, with **12,000 steps**, **80.55% active** and identical recorded work in each capture. Basic active CPU was **4.166 → 4.095 ms/step**, whole-step **10.516 → 10.447 ms/step**. Detailed active CPU was **4.138 → 4.129 ms/step** and measured **1.282 ms/step** sampled integration in the optimized capture. Each pair is a single screen. Reference Managed remains the default. [Matched timings and raw artifacts](GeodesicActiveManagedExperiment.md#measured-cpu-throughput-and-resource-costs)

## Hardware and project configuration

| Item | Previous Ryzen 7 2700 | Active Ryzen 7 5700X |
| --- | --- | --- |
| CPU | AMD Ryzen 7 2700, 8 cores / 16 threads | AMD Ryzen 7 5700X, 8 cores / 16 threads |
| Cooling | Original AMD boxed cooler | SilentiumPC/Endorfy Fera 5 tower cooler |
| Board and CPU settings | | ASUS Prime X470-Pro, BIOS 6251, stock CPU, 76 W PPT, no intentional PBO or Curve Optimizer tuning |
| Memory | 32 GB dual-channel DDR4-3466, 18-24-24-56, tRC 80, 1T | 32 GB dual-channel DDR4-3600 via DOCP, 16-20-20-39, tRC 83, 1T, memory controller approximately 1800 MHz |
| GPU | Radeon R9 380 | Radeon R9 380 |
| Cinebench R23 Single Core | 860 | 1514 (+76.0%) |
| Cinebench R23 Multi Core | 8022 | 12925 (+61.1%) |
| Maximum observed CPU package temperature | 84.3 °C | 70.5 °C |
| Maximum observed CPU package power | 84.35 W | 78.01 W |

This campaign measures the combined CPU, memory configuration, and cooling upgrade. Temperatures and powers are observed maxima. Long-term memory stability remains untested by this benchmark campaign.

- Unity **6.3 LTS, 6000.3.29f1 (96d2fe17529c)**. Graphics Settings and the current/Standalone quality level select the **Universal Render Pipeline** via `PC_RPAsset`. The mobile quality level points to `Mobile_RPAsset`. [Project version](../ProjectSettings/ProjectVersion.txt) · [Graphics Settings](../ProjectSettings/GraphicsSettings.asset) · [Quality Settings](../ProjectSettings/QualitySettings.asset)
- Resolved relevant packages are URP, Render Pipelines Core, and Shader Graph **17.3.0**, URP Config **17.0.3**, Profiling Core **1.0.3**, Profile Analyzer **1.4.2**, Burst **1.8.31**, Collections **2.7.1**, Test Framework **1.6.0**, and Performance Testing **3.7.0**. [Manifest](../Packages/manifest.json) · [Package lock](../Packages/packages-lock.json)
- The post-P1 consolidation started from a clean working tree on `codex/geodesic-performance` at `fcd1abb39a52bc17dd38b2861a3c259d6d426fe5`. It changed startup defaults, profile and capture metadata, test source, and documentation. The capture snapshots record effective setup and profile provenance without a source SHA or local diff. The precise measurement revisions, including any local changes at capture time, could not be reconstructed.

## Active simulation baseline

### P2b formal Editor campaign

The user ran `20261203_213009_RunP2b_FormalAcceptanceCampaign_b0c7e5e4c78a428a99672e650babf681` on a **Ryzen 7 5700X** with **Unity 6000.3.29f1 Editor PlayMode**, **Direct3D 11**, and seed **283**. The archive is under `Application.persistentDataPath/BenchmarkResults/`. All six workloads, eight matched pairs and sixteen captures completed, with successful cleanup of every world. Burst Parallel processed **516,282,715** horizontal inputs across the full measured windows, with zero unexpected fallback batches and zero unprocessed inputs. Windows Mono Player results cover correctness. Formal performance evidence is from the Editor.

| Workload | Radial/pose CPU reduction | Total passive CPU reduction | Total simulation CPU reduction |
| --- | ---: | ---: | ---: |
| A10000 Basic, mean of three pairs | 45.03% | 32.72% | 7.20% |
| A1000 Basic | 45.14% | 39.23% | 8.52% |
| A10000 Detailed | 44.01% | 32.05% | 8.72% |
| D2 11000 | 44.63% | 30.95% | 6.15% |
| D2 33000 | 43.68% | 29.26% | 7.90% |
| C10000 Active | 41.19% | 22.80% | 1.98% |

The three A10000 Basic radial/pose reductions were **45.46%, 44.62% and 45.01%**, exceeding the **20%** gate in each repeat. Whole-step reductions of **7.22%, 6.72% and 7.67%** exceeded the **1.06%** reference spread. Mean actual simulation speed improved **6.74%** and the workload guards passed. A1000 used mean steps of about **0.010126 s** and **0.009546 s** for Reference and Optimized respectively. Its CPU cost per simulated second decreased **2.97%**.

The Detailed A10000 matched windows counted **102,299,970** Optimized fast-path executions, zero full-path executions and zero exceptional repairs. Fast-path counts measure successful kinematic checks. Interpolation may still run when a valid radius differs from the target. Sampled kinematic validation cost fell about **32.4%** and sampled radius and position cost fell about **37.4%**. The extrapolated child timings are independent estimates under the inclusive radial/pose scope.

#### D2 33000 production baseline

| Metric | Optimized CPU ms/step |
| --- | ---: |
| Total simulation | 23.340 |
| Lifecycle | 12.017 |
| Active movement | 3.805 |
| Biological reactions | 2.231 |
| Passive radial/pose | 2.078 |
| Passive horizontal | 1.161 |

The matched window recorded **21.20 FPS** and **0.707× actual simulation speed** at requested **1×**. Lifecycle accounts for about **51.5%** of total simulation CPU. Use this baseline for mixed-workload comparisons in P3 and later phases.

#### Evidence limits

- D2 33000 GC bytes per frame increased **11.33%** in the matched window and **3.21%** across the full measurement captures.
- C10000 Active GC bytes per frame increased **27.46%** in the matched window and decreased **0.95%** across the full measurement captures. Both workloads' allocation effects remain inconclusive.
- A10000 Basic P2b Reference averaged about **1.472 ms/step** radial/pose versus **1.335 ms/step** in the earlier P2 Burst Parallel captures, about **10%** higher. The cause remains unverified. Use the paired P2b controls for the promotion result.
- Mixed-population comparisons use approximately age-matched windows with small differences in biological composition. Performance below 1,000 organisms remains insufficiently characterized. P2 multi-seed ecology, the known river visible-grade hydrology failure and the ComputeBuffer shutdown warning remain open. [Correctness evidence and promotion](GeodesicPassiveRadialPoseExperiment.md#user-run-acceptance-and-promotion)

### P2 formal Editor campaign

Campaign `20261203_073204_RunP2_FormalAcceptanceCampaign_354e4884354a4086825865e6c999cca4` is archived under `Application.persistentDataPath/BenchmarkResults/`. The user ran it in Unity **6000.3.29f1 Editor PlayMode**, on a **Ryzen 7 5700X** with **Direct3D 11**. It used seed **283**, simulation subdivision **6**, render subdivision **7**, Optimized thermal sampling and Optimized Managed thermal execution. Its shared simulated-age windows are approximately matched. The bounds for each side are recorded in `paired-comparisons.csv`. The Windows Mono Player results cover correctness. Standalone performance remains unmeasured by this campaign.

All six workloads, eight comparison pairs and sixteen captures completed. Every world cleaned up successfully. The campaign reported zero unexpected fallback batches and zero unprocessed due inputs. The three A10000 Basic pairs reduced total passive cost by **29.88%, 30.78% and 30.25%**, each exceeding the **15%** gate. Whole-step savings in those pairs were **8.33%, 9.97% and 9.32%**, above the **0.78%** Reference spread. The mean actual simulation speed improved by **8.97%**.

| Workload | Horizontal CPU reduction | Total passive CPU reduction | Simulation CPU reduction |
| --- | ---: | ---: | ---: |
| A10000 Basic, mean of three pairs | 63.58% | 30.30% | 9.21% |
| A1000 Basic | 58.0% | 12.8% | 1.5% |
| A10000 Detailed | 63.5% | 30.5% | 9.2% |
| D2 11000 | 62.8% | 28.7% | 6.8% |
| D2 33000 | 63.3% | 27.2% | 7.9% |
| C10000 Active | 59.1% | 23.5% | 0.8% |

D2 33000 total simulation cost fell from **26.986 to 24.857 ms/step**. C10000 matched-window GC rose from about **51,843 to 66,960 bytes/frame** in one pair. The allocation result remains inconclusive. The campaign satisfied P2 timing acceptance for the tested workloads. Its Burst Parallel captures are the historical P2 baseline, with Reference Managed radial/pose execution on both sides. [Numerical acceptance and evidence limits](GeodesicPassiveHorizontalExperiment.md#latest-user-run-evidence)

### A10000 Detailed attribution after P2

| Burst Parallel scope | CPU ms/step |
| --- | ---: |
| Remaining horizontal movement | 0.481 |
| Input preparation | 0.339 |
| Output application | 0.103 |
| Main-thread job waiting | 0.037 |
| Radial/pose update | 1.333 |

The horizontal total includes preparation, application and waiting. The larger radial/pose scope motivated the P2b experiment. [P2b design](GeodesicPassiveRadialPoseExperiment.md)

## P1b comparison baseline

The November 30 P1b campaign uses the Ryzen 7 5700X, seed **283**, Geodesic simulation subdivision **6**, render subdivision **7**, and **Optimized** lifecycle thermal sampling for both execution modes. The results are user-provided comparisons of selected windows. The Optimized Managed column was the thermal execution baseline for P2. Keep thermal settings matched when comparing passive movement backends.

| Benchmark | Reference Managed simulation ms/step | Optimized Managed simulation ms/step | Reference Managed lifecycle ms/step | Optimized Managed lifecycle ms/step |
| --- | ---: | ---: | ---: | ---: |
| A1000 Basic 10× | 0.7992 | 0.7807 | 0.4569 | 0.4420 |
| A10000 Basic 10× | 8.8776 | 8.6877 | 4.7513 | 4.5635 |
| A10000 Detailed 10× | 8.9424 | 8.8000 | 4.7707 | 4.6295 |
| D2 33,000 Basic 1×, early | 26.906 | 26.804 | 12.438 | 12.170 |

- **A1000 Basic.** CPU ms per simulated second moved from **75.54 to 75.05**, and actual speed from **9.667× to 9.673×**. Retain the per-simulated-second result when adaptive step duration differs.
- **A10000 Basic.** Actual speed moved from **3.4083× to 3.4760×** and FPS from **10.225 to 10.428**. Whole-simulation CPU cost fell **2.14%** over the selected full windows and **1.87%** over the more closely aligned age interval.
- **A10000 Detailed.** Sampled thermal exposure and eligibility moved from **1.509817 to 1.376739 ms/step** (−8.81%). At approximately **360–520 simulated seconds**, the thermal stage was **−9.80%**, lifecycle **−3.76%**, and whole-simulation CPU **−1.95%**. The thermal scope includes authoritative writes.

### P1b D2 33,000 Basic stress

| Simulated age | Whole-simulation CPU reduction | Lifecycle CPU reduction |
| --- | ---: | ---: |
| 56–338 s | 0.38% | 2.16% |
| 340–550 s | 0.23% | 3.48% |
| 550–700 s | −0.18% | 3.30% |
| 700–765 s | 0.35% | 3.51% |

Early actual speed was approximately **0.661× → 0.660×**, with **19.83 → 19.79 FPS**. At 550–700 s, lifecycle moved **10.98145 → 10.61876 ms/step**, passive movement **5.79046 → 5.31423 ms/step**, active movement **6.6882 → 7.5111 ms/step**, and average flagellar population from about **8,158 to 10,910**. The different composition confounds the comparison. The results establish neither the cause of the ecological divergence nor the gain at an identical workload.

The supplied analysis reported an optimized capture endpoint of approximately **783 simulated seconds**. The local CSV contains later Optimized Managed rows through **838.60 s** and a trailing row at **839.88 s** with mode `n/a`. The table retains the supplied analysis windows. The planned matched **895–988 s** mature interval was unavailable.

### P1b capture provenance

All eight named CSVs and their matching `.config.json` files were found in the local SimulaVit persistent-data directory. Static inspection confirmed seed 283, both subdivisions, Optimized sampling, the intended execution and profiling modes, and the saved **0.02** Hydrogen → Fermentation probability. CSV mode labels and strides agree with the snapshot metadata during the recorded runs. The metrics above come from the supplied analysis.

| Case | Reference Managed capture stem | Optimized Managed capture stem |
| --- | --- | --- |
| A10000 Basic 10× | `simulation_performance_20261130_145214_900` | `simulation_performance_20261130_145413_190` |
| A1000 Basic 10× | `simulation_performance_20261130_145621_916` | `simulation_performance_20261130_145732_716` |
| A10000 Detailed 10× | `simulation_performance_20261130_150305_823` | `simulation_performance_20261130_150556_401` |
| D2 33,000 Basic 1× | `simulation_performance_20261130_192007_407` | `simulation_performance_20261130_195922_295` |

One pair per configuration, variable GC, the age-alignment sensitivity and the incomplete mature D2 comparison limit the conclusions. The sampled thermal scope did not isolate the replaceable arithmetic. [User-run correctness and promotion decision](GeodesicLifecycleThermalManagedExperiment.md#user-run-results-and-promotion)

## Post-P1 simulation baseline

All rows use simulation subdivision **6**, render subdivision **7**, fixed seed **283**, and **Optimized**. Values are user-measured, externally analysed results from selected steady-state windows. Basic and Detailed are separate runs.

| Benchmark | Profiling | Requested speed | Population | CPU ms/step | FPS | Actual speed |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| A1000 | Basic | 10× | 1,000 | 0.808 | 90.57 | 9.607× |
| A10000 | Basic | 10× | 10,000 | 9.083 | 10.01 | 3.337× |
| A10000 | Detailed | 10× | 10,000 | 9.092 | 9.89 | 3.288× |
| C10000 Active | Detailed | 10× | 10,000 | 10.921 | 8.34 | 2.769× |
| D2 Mixed | Basic | 10× | 11,000 | 9.189 | 9.58 | 3.195× |
| D2 Mixed | Detailed | 10× | 11,000 | 9.185 | 9.58 | 3.193× |
| D2 Mixed | Basic | 1× | 11,000 | 7.110 | 57.91 | 0.982× |
| D2 Mixed Stress | Detailed | 1× | 33,000 | 27.071 | 19.80 | 0.660× |

| Benchmark | Ryzen 2700 CPU ms/step | Ryzen 5700X CPU ms/step | Approximate actual-speed improvement |
| --- | ---: | ---: | ---: |
| A10000 Basic | 14.343 | 9.083 | +58.6% |
| A10000 Detailed | 14.324 | 9.092 | +55.9% |
| C10000 Active | 17.472 | 10.921 | +59.3% |
| D2 11000 Basic 10× | 14.751 | 9.189 | +60.4% |
| D2 11000 Detailed | 14.992 | 9.185 | +65.4% |
| D2 33000 Detailed | 42.365 | 27.071 | +62.3% |

These are individual runs. C10000 used Basic on the 2700 and Detailed on the 5700X. The new C10000 comparison excludes one anomalous 95.058 real-second CSV window (end frame 65829, approximately 138.388–147.054 simulated seconds). The D2 Basic switch to 1× occurred at approximately 365 simulated seconds on the 2700 and 770 seconds on the 5700X. Population composition and spatial distribution can diverge even with the same seed. Compare CPU ms/step alongside mean simulation-step duration and CPU ms per simulated second.

### Local capture provenance

The files are in `%USERPROFILE%\AppData\LocalLow\DominikThomas\SimulaVit`. Each named stem below identifies both the exact CSV (`.csv`) and its configuration snapshot (`.config.json`). Profile names, fixed seed, sampling mode, profiling state, and speed segments identify the matching recordings. The CSVs do not store the externally selected row ranges. Only identifiable selected windows and the observed speed transitions are given below.

| Case | Ryzen 2700 capture stem | Ryzen 5700X capture stem | Window evidence |
| --- | --- | --- | --- |
| A1000 Basic 10× | `simulation_performance_20261127_161656_786` | `simulation_performance_20261129_081404_983` | New capture matches the supplied summary over ≈80.141–465.071 sim s (rows ending at frames 11794–14999). Old selection unavailable. |
| A10000 Basic 10× | `simulation_performance_20261127_161446_571` | `simulation_performance_20261129_081514_653` | Selected bounds unavailable. |
| A10000 Detailed 10× | `simulation_performance_20261127_191631_032` | `simulation_performance_20261128_075907_374` | Selected bounds unavailable. |
| C10000 Active 10× | `simulation_performance_20261127_190537_974` | `simulation_performance_20261128_091242_767` | Old Basic and new Detailed. Excluded new row identified above. Other selected bounds unavailable. |
| D2 11000 Basic 10× and 1× | `simulation_performance_20261127_190911_433` | `simulation_performance_20261129_081802_914` | Same capture per CPU for both speeds. Switch ages given above. Selected bounds unavailable. |
| D2 11000 Detailed 10× | `simulation_performance_20261127_191959_728` | `simulation_performance_20261128_082839_567` | Selected bounds unavailable. |
| D2 33000 Detailed 1× | `simulation_performance_20261127_192348_774` | `simulation_performance_20261128_084342_221` | New early ≈56–338 sim s and mature ≈895–988 sim s. Old selected bounds unavailable. |

### Adaptive timestep at A1000 Basic 10×

| Metric | Ryzen 2700 | Ryzen 5700X |
| --- | ---: | ---: |
| FPS | 45.95 | 90.57 |
| Actual simulation speed | 9.015× | 9.607× |
| Average simulation-step duration | 19.62 ms | 10.61 ms |
| CPU time per step | 1.511 ms | 0.808 ms |
| CPU time per simulated second | 77.01 ms | 76.13 ms |

The 5700X executes more, shorter steps. FPS nearly doubles and CPU time per step falls by about 47%, while CPU work per simulated second falls by about 1%. P4 should investigate the frame/step coupling. Any future decoupling must preserve numerical stability, biological event timing, resource conservation, and acceptable ecological behaviour.

## Detailed profiling budgets

All values are milliseconds per simulation step.

| Stage | A10000 Detailed | D2 11000 Detailed | D2 33000 Detailed |
| --- | ---: | ---: | ---: |
| Total simulation | 9.092 | 9.185 | 27.071 |
| Lifecycle total | 4.876 | 4.053 | 12.519 |
| Passive movement | 2.742 | 2.407 | 7.522 |
| Temperature sampling | 2.515 | 1.570 | 3.985 |
| Thermal exposure and eligibility | 1.558 | 1.538 | 4.530 |
| Active movement | — | 1.072 | 3.475 |
| Biological reactions | 1.066 | 0.891 | 2.189 |
| Growth/division eligibility | 0.684 | 0.754 | 2.277 |
| Maintenance | 0.648 | 0.705 | 2.105 |
| Environmental transport | 0.229 | 0.479 | 0.481 |

C10000 Active Detailed measured **10.921 ms/step** for total simulation, **4.844** for lifecycle, and **3.915** for active movement. Active movement includes sampled integration (**1.269**) and spatial mapping (**0.371**) estimates and directly timed sensing (**0.918**) and vertical movement (**0.407**) subscopes. Approximately **78.2%** of organisms were actively moving, with **15,708** neighbouring-cell evaluations per step.

Static profiler inspection establishes the following timing boundaries.

- Simulation is the inclusive sum of the biology/pipeline, ocean resource and surface-temperature roots. Lifecycle is an inclusive pass. Its temperature, exposure, growth/division eligibility, and maintenance columns estimate child scopes from one packed slot in 64. Active movement is inclusive. Its sensing and vertical timings are observed children, while integration and mapping are sampled children. Passive movement is the nonnegative Movement minus ActiveMovement residual, which also includes shared movement work.
- The dissolved-reaction aggregate includes competition and per-agent commits. Predation contributes through its separate pass to the simulation total. The direct ocean-transport marker is an inclusive transport scope within resource Update. The broader `ocean_transport_and_environment` CSV aggregate subtracts chemistry and designated diagnostics from the resource and temperature roots and covers more than transport alone. The supplied transport row does not identify which source column was used.
- Direct scopes include their children. Treat parent/child overlaps and sampled estimates accordingly, especially where sampled children together exceed an observed parent. [Profiler aggregation](../Assets/Scripts/Debugging/SimulationPerformanceAnalyzer.cs) · [Timing scopes](#reading-attribution)

### D2 33000 Detailed frame-time budget

| Category | User-reported ms/frame |
| --- | ---: |
| Simulation | 27.071 |
| Rendering and visual synchronization | 16.001 |
| Telemetry and diagnostics | 3.707 |
| Remaining frame time | 3.722 |
| Total | 50.501 |

The source is `simulation_performance_20261128_084342_221.csv` in the SimulaVit persistent data directory, complete data rows 14–98, frame weighted over 56.256–338.323 simulated seconds. The 16.001 ms aggregate includes **15.807 ms** in `ReplicatorManager.VisualSync` plus about **0.194 ms** from ocean Fe2, sediment and vent presentation. The renderer's **15.806 ms** is nested in VisualSync. These are inclusive CPU scopes. The recorder's simulation root includes embedded diagnostics, and its telemetry aggregate combines embedded and outside scopes. FPS reflects elapsed frame time and can include engine, GPU and wait work outside instrumented scopes. [P6a provenance and newer Player scope](GeodesicVisualSynchronizationFeasibility.md#legacy-metric-provenance)

At 30 FPS the mean frame budget is **33.33 ms**, requiring approximately **34%** less total frame time or **1.52×** overall throughput. Independently, target **at least 0.95× actual simulation speed at requested 1×** and **P95 frame time at or below 50 ms**. Mean FPS, simulation throughput, and frame-time consistency each need their own evidence.

### D2 33000 ecosystem age

| Workload | Early (≈56–338 sim s) | Mature (≈895–988 sim s) |
| --- | ---: | ---: |
| Active locomotion | ≈22% | 53.2% |
| Methanotroph share | | ≈73%, dominant |
| Active movement | 3.475 ms/step | ≈8.15 ms/step |
| Passive movement | 7.522 ms/step | ≈4.87 ms/step |
| Total simulation | ≈27–28 ms/step | ≈27–28 ms/step |

Use both early and mature windows for future stress benchmarks. Similar total simulation cost can cover substantially different movement and metabolic workloads.

## Planet initialization and cache

| Measurement | Ryzen 2700 | Ryzen 5700X |
| --- | ---: | ---: |
| Seed 283, partial cache miss | 153.344 s | |
| Seed 283, median cached initialization | 10.025 s | |
| Seed 283, first cached initialization | | 11.147 s |
| Seed 283, subsequent warm cached initialization | | 6.231 s |
| Seed 284, new-world generation | | 82.784 s |
| Seed 284, subsequent cached initialization | | 6.730 s |
| River presentation geometry generation | 112.350 s (seed 283) | 56.651 s (seed 284) |
| Meander containment | 69.874 s (seed 283) | 33.425 s (seed 284) |
| Meander collision checks | 28.446 s (seed 283) | 16.432 s (seed 284) |

The seed 284 cached startup was approximately **12.3× faster**. Containment and collision checks together used approximately **60.2%** of initial startup. These stages motivate a separate planet-generation optimization workstream. Seed 283 and seed 284 have different generated workloads and cache states.

Ryzen 2700 initialization values are user-provided. The 5700X seed 283 startup-ready timings appear in `%USERPROFILE%\AppData\Local\Unity\Editor\Editor-prev.log`, and the seed 284 timings appear in `Editor.log` in the same directory. For seed 284 the generated and cache-hit lines record the same river presentation geometry hash, `e20365935d44b7a5c0d13a3eb2fbfec0f18924bcc9ed02f3e921a8001c0fcc7c`, with the hit reporting `recordedUncachedGeometryMatch=true` and `liveRegenerationCompared=false`. This verifies restoration of the recorded geometry. Independent regeneration determinism remains outside this evidence.

## Historical EditMode suite

| Metric | Ryzen 2700 | Ryzen 5700X |
| --- | ---: | ---: |
| Total / passed / failed / skipped | 824 / 814 / 1 / 9 | 824 / 814 / 1 / 9 |
| Approximate elapsed time from individual test timestamps | 192 s | 132 s |
| Sum of individual test durations | 190.04 s | 130.53 s |

The one known failure is `GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius`. The November 28 `TestResults.xml` corroborated the counts and failing test when this historical result was recorded. Use individual test timestamps for elapsed time because the root XML duration covers only part of execution. The timing comparison and older suite result are user-provided historical verification. [P1b user-run results](GeodesicLifecycleThermalManagedExperiment.md#user-run-results-and-promotion)

## Manual benchmark procedure

The saved A, B, C, and D2 profiles and matched procedure below support both formal P1 acceptance and future Optimized comparisons. Local `StartupProfiles` contains A1000/A10000 Basic, A30000 Growth, B1000/B10000 Passive Photosynthesis, C1000/C10000 Active Chemotaxis, and D2 1000/10000/30000 Mixed. The files use fixed seed 283, simulation subdivision 6, and Hydrogen → Fermentation probability 0.02. The profile files omit experiment settings. D2 caps are 1,100, 11,000 and 33,000, respectively. [P1 manual acceptance](GeodesicLifecycleThermalOptimization.md#manual-acceptance)

For a P1b repeat, use **Optimized** thermal sampling in both runs and vary **Lifecycle thermal execution** between **Reference Managed** and **Optimized Managed**. For a historical P2 repeat, keep both thermal selections identical across variants and explicitly select **Reference Managed** radial/pose for both captures. Check the effective values in each configuration snapshot. [P1b settings and capture matrix](GeodesicLifecycleThermalManagedExperiment.md#user-run-benchmarks)

The pre-coastline P2 screen measured **1.2890 → 0.4751 ms/step** horizontal, **2.687 → 1.872 ms/step** total passive, and **8.809 → 7.980 ms/step** whole simulation. Actual speed went from **3.427× to 3.716×**. Keep this single pair and the earlier four-backend screen as historical evidence. [Pre-coastline screen](GeodesicPassiveHorizontalExperiment.md#a10000-basic-screen-after-the-accumulated-precision-corrections) · [Pre-correction captures](GeodesicPassiveHorizontalExperiment.md#pre-correction-evidence)

## Keep benchmark settings separate

1. In **New Game → Profiles**, turn off **Save last-used configuration automatically** before editing the benchmark setup. The default ordinary file on Windows is `%USERPROFILE%\AppData\LocalLow\DominikThomas\SimulaVit\startup_config.json`.
2. For a first reference run, use **Reset Defaults** and **Advanced → Reset Advanced to Defaults**, then apply the common settings and case overrides below. Use the checked-in scene controls for unlisted fields. From **Profiles**, use **Save As** to name the actual setup, for example **A — Passive hydrogenotrophs 1000**. For each repeat, select the case and click **Load** before generating a fresh world.
3. Return to the main menu to flush the CSV. Keep the companion `<csv stem>.config.json` with it and archive the named profile with the case. **Open Profiles Folder** opens the profile directory. [Configuration profiles](StartupSetupTabs.md#configuration-profiles) · [Recording and CSV behavior](GeodesicPerformanceBaseline.md#csv-output-location)

The historical Inspector alternative is available in Unity Play Mode. On **Simulation Startup**, disable **Save Startup Config On Start** and set **Saved Config File Name** to a separate ordinary-format JSON such as `p0_A_1000.json`. Use **Save Current Startup Config** and **Load Saved Startup Config** from the component's context menu. To bring an existing Inspector benchmark into the Profiles list, load it this way and then use **Save As** in New Game.

## Matched Reference and Optimized runs

1. Save a single profile for the case with **Use Random Seed** off and the intended fixed seed. Leave **Include session-only experiment settings when saving** off when setting up a case used by both modes.
2. Load that profile with **Apply saved session-only experiment settings on Load** off. In **Advanced → Performance recording**, select **Reference**, set the detailed-profiling toggle for the intended comparison and start a fresh world.
3. From the main menu, open **New Game**, load the same profile again and confirm **Optimized** in Advanced. Set the same detailed-profiling setting after loading, then use the same start mode and measurement conditions. Profiles without experiment settings restore the experiment defaults on Load.
4. Compare the companion JSON files for the effective settings and resolved seed. The source profile and modified flag provide context, and the experiment section records the active detailed setting, thermal sampling and thermal execution modes. Use Reference Managed for the P1 comparison. [Matched windows and repeat procedure](#capture-matrix-and-comparable-windows)

## Common reference setup

Use the committed `PlanetScene` and Unity **6000.3.29f1** for the reference. Select **Geodesic Icosphere**, turn **Use Random Seed** off, and enter `283` for A–D. The seed supplies the generated world and the existing derived biology streams. Set these values in the benchmark profile. [Project Unity version](../ProjectSettings/ProjectVersion.txt)

| Setup area | Reference values |
| --- | --- |
| Planet and geometry | Simulation subdivision **6**, scene render subdivision **7**, target area coverage **70%**, existing scene layer grid. Axis tilt **23.5°**, day **480 sim s**, year **100 days**. Retain the scene's terrain, rivers, lakes, and inland-sea controls in each repeat. Record resolved coverage, ocean nodes and layers, and the effective vent layout. |
| Ocean and temperature | Initial dissolved CO₂ **0.10**, O₂ **0.01**, CH₄ **0**, Fe²⁺ **0** before case overrides. Base **293.15 K**, insolation gain **10 K**, **ApproximateEcologicalProfiles** with **2 sim s** updates. Resource transport **5 sim s**. Keep the scene’s step cap of **1/30 sim s** and existing movement/reaction cadences. |
| Atmosphere and vents | Pressure **0.85 bar**, CO₂ fraction **0.05882353**, O₂/CH₄/H₂/H₂S fractions **0**, N₂ remainder, inventory/bar **1000**, air–sea exchange half-life **300 sim s**. Vent clustering **0.65**, terrestrial fraction **0.25**, global multiplier **1**. Physical H₂/H₂S/CO₂/Fe²⁺ rates **500/0/0/0** concentration·km³/s for A–C. D specifies its own rates. |
| Biology | **Founder batch**, initial emergence delay **30 sim s**, ongoing emergence off. Carbon-limited division on, reproduction **0.5/s**, maintenance **0.01/s**, initial biomass target **0.15**, division multiple **2**, energy cost **0.2**, daughter carbon fraction **0.5**, maximum store **6**. Keep the resolved scene's chemistry/thermal eligibility controls and reaction parameters. Set Hydrogen → Fermentation to **0.02** in the benchmark profiles. |
| Observation | Game view focused at a fixed resolution and quality, fixed camera, rendering on, no selected organism, same HUD, VSync, frame cap, vent effects and overlays. Turn river debug overlays off. Record Editor or Development Build, hardware and OS, Unity revision, Git SHA and local diff. Keep Deep Profile and allocation call stacks off for timing. |

The delayed vent batch lets the ocean receive vent inputs before hydrogenotroph placement checks local food and temperature. Photosynthetic founders are immediate and can start while the vent batch is pending. Use the resolved startup log, placed counts, and CSV composition to identify which cohorts actually entered the measurement. Keep any founder spike as a separate window. [Vent founder timing and eligibility](GeodesicFounderEmergence.md) · [Photosynthetic founding](GeodesicOxygenicPhotosynthesis.md)

## Four cases

`N` is the target live population. The startup UI limits each founder request to **10,000**. Lower measured population bands are valid results if growth or placement falls short.

| Case | Availability and settings | Founder requests and measurement qualification |
| --- | --- | --- |
| **A · Passive hydrogenotrophs** | Hydrogenotrophy and Passive drift only. Keep the common rates and division settings. Maximum population `N`. | Vent founders `min(N, 10,000)`, other counts `0`. Use post-batch steady windows with hydrogenotrophic and passive fractions near 100%. |
| **B · Passive photosynthesis** | Oxygenic photosynthesis and Passive drift only. Maximum population `N`. Keep scene full-light CO₂ demand **0.02** and energy per CO₂ **4**. | Vent founders `0`, photosynthetic founders `min(N, 10,000)`, other counts `0`. Verify the photic cohort was placed. Use matched daylight windows and label any night windows separately. |
| **C · Active chemotaxis** | Hydrogenotrophy only. Enable Passive drift, Amoeboid and Flagellar. In **Debug** enable geodesic chemotactic steering. Use locomotion mutation and upgrade probabilities **1**, anchoring probability **0**, anchored release off, Inspector mutation override off, initial biomass target **0.05**, and maximum population `N`. Retain scene movement speeds, sensing intervals, and propulsion costs. | Vent founders `ceil(N/4)`, other counts `0`. Founders begin passive. Allow births to establish the normal Passive → Amoeboid → Flagellar path. Start timing when combined Amoeboid/Flagellar share is at least **60%** and `active_senses` and `active_integration_steps` are positive. Report lower-active windows with their actual share. |
| **D · Mixed ecosystem** | Enable all eight metabolisms and all four locomotions. Use the scene’s ordinary mutation settings with Hydrogen → Fermentation **0.02**, chemotactic steering on, locomotion override off, initial ocean O₂ **0.02**, CH₄ **0.005**, Fe²⁺ **0.02**, vent rates **10/1/0/0** in common order, and maximum population `ceil(1.1 × N)`. Keep predation enabled, candidate budget **24**, probability **1**, range **0.25 planet units**, cooldown **1 sim s**, predation diagnostics off. | Vent founders `min(floor(0.7N), 10,000)`, photosynthetic founders `floor(0.05N)`, and `floor(N/50)` for each experimental Saprotroph, Methanogen, Methanotroph, and Predator batch. Those four routes depend on local eligibility and capacity. Select a window with at least two metabolisms at **5%** or more apiece and record the whole mix. For predation attribution use positive `predation_searches` and report candidates, attempts, and successful captures. |

A and C use extra vent H₂ to help establish their controlled cohorts. C uses accelerated locomotion acquisition and is a movement workload. Use D for ordinary mixed competition and turnover. At 30,000, let the population grow into the target band with the same case settings. Report a smaller measured band or skip the high-population case if it falls short.

## Capture matrix and comparable windows

| Target live organisms | Requested speeds | Initial priority |
| --- | --- | --- |
| **1,000** | **1×, 10×, 100×** | A–D at 1× first. Use A or B and D for the higher-speed rows as practical. |
| **10,000** | **1×, 10×** | A and D at 1×, plus C if active cost is competitive. Choose one established workload for 10×. |
| **30,000** | **1×** if practical | One D window at 1× is enough to establish the first scaling point. Record the closest achieved population range if lower. |

1. Start paused, confirm the effective profile, and choose a speed from the runtime selector. Use the same startup/warmup speed in each repeat. For an evolved case, grow up to the target band, then switch once to the requested measurement speed at a recorded simulated age. Exclude mixed-speed rows, startup, founding, and warmup. Read the interval from `end_simulated_seconds - simulated_seconds` through `end_simulated_seconds`.
2. Start with a 5–10 real-second summary interval. Aim for at least three full windows and roughly 60 real seconds per comparable run, with enough completed frames for a meaningful p95. At very low FPS use longer reporting intervals or report the limited frame count. Repeat the core comparisons three times and keep the individual results. If the ecosystem moves out of band, select a shorter comparable interval and report its length and sample limits.
3. Use windows within **±10% of N** for a named target. For a paired comparison, aim for means within **5%** of one another and comparable dominant metabolism and active/passive shares within **5 percentage points**. Match simulated age, light regime, vent locality where relevant, birth/death intensity, and the ecology’s growth stage. Record a steady population and a turnover burst separately. Compare the number of due environment ticks and simulated seconds advanced per step, since real-time frame pacing can change the step sequence and operator workload even with the same seed.
4. Save the raw CSV, companion configuration snapshot and named profile with the case, case overrides, startup and measurement speeds, simulated interval, repetition number, camera/build/hardware conditions, and toggles. Include population and all metabolism and locomotion shares, births/deaths, movement and predation work, active nodes, environment tick counts or backlog when available, GC, FPS/frame time, and relevant markers. Record unattained targets and absent pathways as observed.

Use `sum(simulated_seconds) / sum(real_seconds)` for actual throughput and `sum(frames) / sum(real_seconds)` for FPS across selected windows. Divide total stage CPU milliseconds by total executed steps for CPU ms/step, and by total simulated seconds for CPU ms per simulated second. Report mean simulation-step duration as simulated seconds divided by total steps. For `_avg_ms` columns, multiply by frame count before summing. Report mean frame time and per-window p95 ranges or compute a pooled p95 from frame-level timings. `simulation_cpu_ms_per_step` includes the existing biology/pipeline, resource Update and surface-temperature Update roots, averaged over biology steps. Main-thread frame timing also contains engine work and waits.

<a id="p2-remaining-performance-validation"></a>

## P2 performance repeats and follow-ups

The [formal Editor campaign](#p2-formal-editor-campaign) completed the initial matrix. Use the procedure below for repeat measurements, mature ecosystem windows and new environments. Preserve the Editor and Player results as separate series.

Pair **Reference Managed** and **Burst Parallel** horizontal modes in the same build and on the same hardware. Lock **Reference Managed** radial/pose, **Optimized** thermal sampling and **Optimized Managed** thermal execution. Use seed 283 for the performance series, with matched founder configuration, biology settings, simulation/render subdivisions, requested speed, camera, resolution and observers. Use the same steady simulated-age and population windows. Use 10× for the A10000 screen, native minimum zero, and parallel batch size 64. Exclude initialization and Burst warm-up from steady timing. Retain the CSV and its `.config.json`. [P2 setup and fields](GeodesicPassiveHorizontalExperiment.md#user-run-correctness-and-measurement)

| Order | Paired workload | Repeats and purpose |
| ---: | --- | --- |
| 1 | A10000 Basic | Screen the current revision, then complete **three matched pairs** for the formal 15% total-passive gate and whole-step benefit. |
| 2 | A10000 Detailed | One matched attribution pair for preparation, dispatch, wait, apply, and the total horizontal parent. Repeat if work or sampling is noisy. Keep Detailed timings separate from the Basic acceptance figures. |
| 3 | A1000 Basic | One dispatch-overhead guard pair. Repeat to three if the effect is near baseline variability or used to select a native crossover. |
| 4 | D2 mixed, approximately 11,000 | One screen, then **three matched Basic pairs** for a formal mixed-workload comparison. Match passive/active composition and age. |
| 5 | D2 stress, approximately 33,000 | Screen matched early and mature windows, then **three matched Basic pairs** for the formal stress comparison. Record any target population or speed the build cannot sustain. |
| 6 | C10000 active-heavy Basic | One active-work guard pair. Repeat to three if there is a material shift or the non-regression result is uncertain. |

Alternate or rotate the order of the paired runs. In Basic report horizontal and total passive CPU ms/step, whole-simulation CPU ms/step and per simulated second, actual speed, FPS, P95 frame time, work counts and composition, GC and retained native memory. Verify positive actual parallel batches and zero fallbacks in the measured window. Report world setup and first native dispatch separately. At A10000 require at least **15% lower total passive movement cost** under matched work, a whole-step gain beyond repeatability, and healthy tails and allocations. Consider the guard pairs when interpreting scaling and repeat any guard needed to substantiate a non-regression claim. A passing timing screen is one part of acceptance, alongside the bounded and exact-invariant tests, the long replay and multi-seed ecology. [Approved correctness gates](GeodesicPassiveHorizontalExperiment.md#approved-numerical-contract)

## Profiling modes and overhead

- **Baseline.** In **Advanced → Performance recording**, enable recording, CSV and timestamped names. Keep **Detailed Geodesic profiling (this session)** and periodic Console summaries off. Set **Chemistry telemetry interval** to **0** and leave biology logging/accounting, movement diagnostics, per-organism taxis, and explicit predation diagnostics off. The analyzer still records ordinary chemistry tick and work counters. Chemistry telemetry controls reporting.
- **Attribution.** In a matched fresh run, enable **Detailed Geodesic profiling (this session)** in the same Advanced section. Keep CSV, interval, and all other observers identical to baseline. Only enable chemistry telemetry or biological ledgers in a separate diagnostic capture when investigating state or conservation. Record their settings and exclude their overhead from baseline comparisons.
- **Overhead.** Repeat a representative passive case and a mixed or active case with recording disabled, then basic recording with CSV and Console off, then basic CSV, then detailed CSV. Set the same interval in recorded runs. If using the Unity Profiler, keep its connection and options the same everywhere. For recorder-off runs use real elapsed time and the pipeline’s **Simulation Time Seconds** or the speed display’s actual-speed reading. Compare frame time, throughput and GC with basic recording, and report the detailed-minus-basic delta as ms/frame and percent. Read the sample counts and report any difference inside baseline repeatability as unresolved.

Expected overhead comes from optional timing scopes, extra recorder reads/resets and wider formatted summaries and CSV rows. Fine timings touch one of 64 packed-slot residues per step, chosen deterministically from the step ordinal. Founder scopes use existing call boundaries. Predation counts search outcomes already available in the loop, independently of the biochemical ledger. Off mode makes no additional detailed timing calls or recorder reads. It still encounters lightweight slot checks and scope guards. The observer adds no population scan and no per-organism allocations. The prior passive inner-loop markers are consolidated into the sampled integration and per-mode mapping scopes. Their removal makes comparison with an older instrumentation revision a separate observer comparison. Overhead is unmeasured.

## Reading attribution

Detailed timings are appended to the existing CSV columns. Both recording modes use the same header. Startup opens a new CSV per capture, and a standalone capture targeting an older header creates a separate file. Each stage has a timing and a `_samples` column counting marker invocations. `detailed_slot_stride` is **0** for basic recording and **64** for detailed recording. Exact `_avg_ms` values sum observed invocations and divide by completed rendered frames. `_estimated_avg_ms` values scale the sampled timings by 64 before dividing by frames. Fine markers in the Unity timeline show the observed calls. Short windows, small groups, and clustered turnover yield noisy estimates. A sampled timing with zero hits is `n/a`, even if the corresponding stage ran. Exact registered stages with zero calls read zero. Use sample counts and longer matched windows when an estimate matters.

| Area | Timing boundaries and overlaps |
| --- | --- |
| Lifecycle | `LifecycleReproduction` is the inclusive existing lifecycle pass. `Lifecycle.TemperatureAndVents` samples the experienced-temperature lookup, including cache activity. `Lifecycle.ThermalExposureAndEligibility` covers performance arithmetic and exposure/eligibility writes. `Maintenance` covers the energy debit. `GrowthAndReproductionEligibility` covers carbon/energy/cap gates and the ordered reproduction roll. `ReproductionAndMutation` includes construction, inheritance, placement, credit/split, and newborn initialization. `DaughterPlacement` is a child of that timing. `DeathRecyclingAndCompaction` includes recycling and ordered removal, or removal alone for captured prey. Age, visual/color work, death classification, and housekeeping can remain in the lifecycle residual. |
| Founders | `FounderLifecycle` covers normal deferred and gradual work after the biology step. `FounderLifecycle.Experimental` covers due or pending methanogen, methanotroph, saprotroph and predator work at their existing step boundaries. It is disjoint from the normal founder/lifecycle aggregate. Immediate vent and photosynthetic startup batches occur before performance windows. |
| Passive movement | `PassiveMovement.KinematicsAndBoundary` includes the sampled `Integration` and `SpatialMapping` scopes. `VerticalEvents` covers scheduled layer changes. `VisualTarget` includes layer-center radius mapping and world-position refresh, which lifecycle also reads. Passive drift uses geometric ocean-node and layer data. Temperature, light, and chemical sensing are attributed at their other call sites. `Movement − ActiveMovement` also includes shared pending-time and population counting. |
| Active movement | `ActiveMovement.Sensing` and `ActiveMovement.Vertical` are existing exact children of the active pass. Sensing includes the countdown check, with actual observations identified by the work counters. Vertical includes its own habitat observations and depth work. The sampled `Integration` covers horizontal steering, propulsion/energy, and travel. `SpatialMapping` covers active habitat checks and boundary traversal. Active world-pose writeback and setup remain in the parent. |
| Dissolved reactions | `ReactionEvaluation.HabitatSampling` and `RequestBuild` cover request preparation. `DemandAggregation`, `AvailabilityResolution`, and `CompetitionResolution` are disjoint competition stages inside `ReactionEvaluation`. The historical `AgentEnergyAndStores` label covers the whole per-agent commit loop, including measured transactions. Sampled `Commit.<metabolism>` columns split that loop by strategy. `MeasuredTransaction` is their nested resource-field work, including attempted/rejected transfers. `ReactionCommit` is the existing staged-delta pass, separate from those per-agent transactions. Predator queuing still appears under `RequestBuild`. |
| Predation | `Predation.Capture` covers the whole predation pass after dissolved reactions. It contains exact `IndexBuild` and sampled `CandidateSearch` and `CaptureResolution`. The search timing covers each sampled search, including all candidates it examines. Resolution covers the ordered attempt, transfer, and bookkeeping once prey is found. `predation_searches`, `predation_candidates_examined`, `predation_capture_attempts`, and `predation_captures` are window totals. Captured prey removal is measured in lifecycle. |

Compare a parent with its children or subtract children when the sampling supports it. Add only disjoint scopes. `biology_reactions_including_competition` keeps its dissolved-reaction scope, and `biology_lifecycle_and_founders` retains lifecycle plus normal deferred/gradual founders. Both predation and experimental founders already contribute to the inclusive simulation root. In very fine scopes the timing calls themselves can be a material share of the estimate.

For the P1 decision, calculate lifecycle temperature and exposure cost per step and as a share of lifecycle in A and D. Compare that with maintenance, growth gates, placement and recycling, and with the stronger movement case in B or C. Use the basic captures to rank parent costs and quantify the detail pass’s observer effect. Keep result rows by profile, revision, population band, requested speed, simulated interval, and repetitions so changes and discarded attempts remain auditable.
