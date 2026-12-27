# Lifecycle CPU regression audit

The optimized D2 33000 P2b repeat measured **0.847 ms/step more lifecycle CPU (+7.05%)** than the archived acceptance capture. That is about **26 ns per visit** at 33,000 visits per step. The difference persists within a common simulated-age range. P3b attribution left recurring branches and a disabled color scope in the lifecycle loop. They are credible contributors, but the archived recordings do not establish how much each one costs or isolate their effect from differences in work and the Editor environment.

## Archived graphical Editor evidence

Inspected the campaign manifests, paired CSVs, per-capture summaries, raw CSVs and companion configurations under `%USERPROFILE%/AppData/LocalLow/DominikThomas/SimulaVit/BenchmarkResults`.

| Campaign directory | Completed captures | Qualified comparisons |
| --- | ---: | ---: |
| `20261203_213009_RunP2b_FormalAcceptanceCampaign_b0c7e5e4c78a428a99672e650babf681` | 16 | 8 |
| `20261206_154509_RunP2b_FormalAcceptanceCampaign_7bb93743757847f896cfa98f7a5b273e` | 16 | 8 |
| `20261206_151444_RunP6a_Preparation_D2_33000_Basic_07a20b17c86646d29093132f6a28b971` | 2 | 1 |

| Basic D2 capture | Matched CSV windows | Steps | Lifecycle plus founders ms/step | Loop only ms/step | Passive ms/step | Active ms/step | Simulation ms/step | VisualSync ms/frame |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Historical P2b reference radial/pose | 12–102 | 9,217 | 12.182 | 12.181 | 5.513 | 3.987 | 25.341 | 16.160 |
| Historical P2b optimized radial/pose | 11–97 | 9,265 | 12.017 | 12.017 | 3.900 | 3.805 | 23.340 | 15.981 |
| Latest P2b reference radial/pose | 12–102 | 9,202 | 12.806 | 12.806 | 5.496 | 3.898 | 25.786 | 16.128 |
| Latest P2b optimized radial/pose | 11–98 | 9,248 | 12.864 | 12.864 | 3.908 | 3.716 | 24.108 | 15.984 |
| Latest P6a reference visual preparation | 12–100 | 9,193 | 12.814 | 12.814 | 3.938 | 3.829 | 24.237 | 16.281 |
| Latest P6a optimized visual preparation | 11–95 | 9,214 | 12.816 | 12.816 | 3.968 | 3.535 | 23.962 | 14.255 |

The latest P2b optimized side still reduced D2 radial/pose CPU from **3.694 to 2.096 ms/step** and whole-step CPU by **6.51%** versus its paired reference. The historical optimized case and latest optimized repeat differ by **0.768 ms/step** in total simulation CPU. Their direct loop difference is **0.847 ms/step**, so the combined lifecycle value is effectively the loop for this window. These results use the paired window IDs. To reproduce the raw CSV aggregation, multiply each window's average marker CPU by its frame count and divide the sum by the total steps, or by total frames for VisualSync. Keeping only complete windows contained in the common **50.663–354.631** simulated-second envelope gives optimized P2b loop costs of **12.016 and 12.853 ms/step**. P6a's two loop costs are **12.820 and 12.812 ms/step** under the same restriction. Each adaptive capture retains its own window boundaries and steps.

The six companion snapshots agree on the resolved startup configuration, including **0.02** Hydrogen → Fermentation, and generated geometry. All six were Basic on Ryzen 7 5700X, Unity 6000.3.29f1 Mono Editor PlayMode, Direct3D 11, PC quality, 1357×634, seed 283 and requested 1×. Both optimized P2b sides used Optimized thermal sampling, OptimizedManaged thermal execution, BurstParallel passive horizontal with minimum 0 and batch 64, and OptimizedManaged radial/pose. The latest P2b configuration pins ReferenceManaged active movement and visual preparation. The historical capture predates those switches. Both P6a sides use the same common execution settings and differ on visual preparation alone. P6a recorded 9,294 and 9,319 measured camera frames. P2b archives predate camera-evidence collection for that manual comparison. All six captures record completed cleanup. The recent captures also record unchanged startup files.

### Revision provenance

Git records P2b implementation in `7bf66f8f3088926e040740c956c8488025999058` and acceptance and default promotion in `f737ba23b58537f1f3e6f06a54ff0cd3b0688984`. The latter names and documents the December 3 formal campaign and is the **accepted committed source reference** used for the diff. The historical archive reports a December 3 UTC capture, before either commit. Its revision field is blank, and contemporaneous feasibility notes identify a working tree with local changes. The accepted revision therefore gives the reference implementation, with the exact captured source left unverified. The recent archives also leave their revision fields blank. The current comparison uses checkout HEAD `3ecace87be67a452bb6bb9fbaa9c7d5bc5c85b72` before this task's benchmark changes. Git inspection and historical compilation used read-only source retrieval. [Acceptance record](GEODESIC_PERFORMANCE_BENCHMARKS.md#p2b-formal-editor-campaign) · [Contemporaneous source reference](GeodesicActiveMovementFeasibility.md#executive-summary-and-decision)

## Hot-path differences

`Step` runs movement, then cadence-driven reactions and predation, then times the reverse `RunLifecycle` pass. The timed loop retains the existing relative order of observer work, captured-prey bypass, age and division clocks, position-dependent temperature, exposure and eligibility, maintenance, color callback, death, and reproduction and mutation. The parent stage and this ordering are present at the P2b reference. Predation and active movement run outside the directly timed loop. [Biology step and lifecycle](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs#L537)

| Change | Source finding |
| --- | --- |
| P3a and launcher, `0887475` | The reference active path gained entry and pose scopes, dispatch and actual path counters, plus a changed validity/repair sequence. It still runs before the lifecycle marker. It can affect cache residency and the habitat or position entering lifecycle for exceptional paths. The fixed 1/30 s route is selected only by benchmark startup. The rendered scheduler still takes the minimum of frame delta and the step cap for advancing frames. |
| P3b Phase A and A2, `c412658` | The committed history combines both phases. Phase A supplied profiling baselines and counters. A2 added attribution branches to the hot loop and enlarged temperature and exposure helpers. There is no separate committed snapshot for the initial A2 disabled-scope experiment. |
| P6a instrumentation and benchmark integration, `fcbafd3` through `3ecace8` | Render work and recorder changes sit outside the loop. P6a visual profiles enable common qualification work and, for Detailed, render-batch timing. The visual-preparation production promotion does not affect the ReferenceManaged pin in P2b. The lifecycle division-clock helper stays the same. Render and recorder activity can still affect later memory or frame conditions. |

| Lifecycle site | Added work and scope behavior |
| --- | --- |
| Selection and observers | Both revisions use the existing rotating slot mask and an offset of `-1` when Detailed is off. A2 adds a per-pass lazy allocation check and a conditional attribution reference per visit. Observer timing is sampled. Evolution, reaction accounting and chemotaxis observer work keep their separate pre-existing switches. |
| Temperature range, slot and coarse cache | The same cell, layer, node and position determine prepared vent candidates and cache keys. A2 adds sampled begin/end checks for input gathering, empty-range background, slot probe and slot miss. The coarse reader now takes an extra reference even on ordinary calls. A hit checks it for attribution. A miss checks it around the existing read and stamp update. Existing ocean read counters and slot epoch, node and position checks remain. Vent transform and influence each have paired guards. Invalid inputs and generic paths may perform additional null checks where attribution is absent. |
| Exposure and eligibility | The optimized evaluator takes one extra reference, gated by sampling. The optimum branch has a nullable counter call. The evaluator checks the reference before grouping timer-state and stress/recovery diagnostics. The original thermal settings version check and refresh are still in place, with a new counter on refresh. The existing `in LifecycleSettings` parameter, result fields and packed reproduction/exposure stores retain their shape. Sampled checks bracket evaluation and publication. |
| Maintenance and age | The arithmetic, age and division-clock writes, energy debit and ordered maintenance sum are unchanged. The additional timing leaves check sampling before and after the existing work. The original temperature, exposure, maintenance, growth, reproduction and death `Measure(sample)` scopes already existed at P2b and still run their managed scope machinery with timers disabled. |
| Color and division | The new color `using` still enters a `try/finally` with a default `Scope` on unsampled callback visits. It avoids `Measure` on these visits but still has a disposal path. The sampled path reads the existing packed color before and after the callback assignment. The new division timing checks bracket the original eligibility and cap decisions. The trial counter adds a nullable check only where the existing RNG draw is reached. The observed paths retain the same RNG and packed-state order. |
| Work counters | Thermal evaluated and bypassed totals are updated once per step when enabled. Predation counters update at search, attempt and successful capture sites outside the direct lifecycle marker. The manager adds a per-step benchmark-counter check. P3a's actual active-slot and vertical arrival counters run inside movement even without recording. CSV aggregation, file I/O and window publication occur outside the direct lifecycle marker. |

The A2 correction removed the new default-scope construction and disposal from ordinary non-callback attribution sites. It covers the age, observers, temperature range and caches, vent transform and influence, exposure evaluation and publication, maintenance arithmetic and pre-trial gate. Their sampling conditionals still execute. **The color callback is the remaining added disabled-scope case.** Separately, P3a's added active entry and pose `Measure(sample)` scopes still construct and dispose with sampling off, outside the lifecycle loop. The original predation scopes also remain. [A2 correction and matched headless controls](GeodesicLifecycleOptimizationFeasibility.md#phase-a2-targeted-lifecycle-attribution)

Using identical Editor compiler flags and package references, inspected managed IL for the accepted reference, the P3a/launcher commit, the P3b commit and the current checkout. The byte counts cover the complete method bodies.

| Method | Accepted P2b | P3a / launcher | P3b | Current |
| --- | ---: | ---: | ---: | ---: |
| `RunLifecycle` | 3,189 | 3,189 | 3,625 | 3,625 |
| `GetBiologicalTemperature` | 522 | 522 | 733 | 733 |
| `GetHabitatTemperatureAtNode` | 75 | 75 | 117 | 117 |
| `EvaluateLifecycle` | 621 | 621 | 888 | 888 |
| Prepared `SampleTemperature` | 314 | 314 | 371 | 371 |
| `MaintenanceMultiplier` | 36 | 36 | 36 | 36 |
| `AdvanceDivision` | 42 | 42 | 42 | 42 |

`RunLifecycle` gained one exception-handling region, from eight to nine. The small coarse-cache helper is a particular inlining candidate given its changed body and extra argument. The larger helpers also have more branch and register/stack pressure potential. The added default color scope and conditional `Color` initialization can increase local-state handling. The thermal work struct is used as accumulated fields and read for recorder snapshots. There is no new unconditional per-organism state struct copy or packed-color read in the source. These IL findings establish where code grew. Mono inlining, spills, native instructions and CPU cost were unmeasured. [IL sizes and exception regions](../work/P3V-8366fe/Compile/lifecycle-il-sizes.csv)

## Recording contexts

| Context | Executes | Inactive or conditional |
| --- | --- | --- |
| Ordinary gameplay, recorder off | Existing parent markers, sample-offset and slot-mask checks, new null and sample branches, default color scope and disposal path, old disabled scopes, ordinary packed reads/writes and simulation diagnostics controls. P3a movement dispatch and actual path increments also remain. | No sampled attribution object creation, sampled packed color reads, sampled counters or benchmark qualification updates. No analyzer aggregation. |
| Basic gameplay or rendered P2b/P3a | Same per-visit lifecycle path as recording off. Parent timing, Basic recorder aggregation and rendered preparation counters are active. | No sampled leaves or attribution increments. Ordinary rendered Basic and P2b/P3a leave P3b common qualification counters off. |
| Basic with benchmark work enabled | Same per-visit sample-off path. Headless, P6a rendered profiling and the new rendered P3b counterparts also collect evaluated/bypassed, predation and environmental publication totals. | Sampled leaves remain off. P3b leaves P6a render-batch profiling off. |
| Detailed | Existing and new leaves on the rotating 1-in-64 sample, lazy attribution creation, sampled arrays and counters, and the full thermal and predation work totals. Unselected visits take the same disabled branches and color disposal path. Qualification-enabled runs also export common work and publication totals. | Exceptions or rare branches such as policy refresh update sampled counters only when reached. P6a alone enables its separate batch profiling in this comparison. |

## Interpretation and follow-up

- **Attribution is the strongest code-local lead.** The Basic P2b rise is present with the qualification counters absent from both archives. Basic P6a shows a similar increase with those counters present and nearly equal lifecycle costs under both visual preparation modes. Detailed sampling work itself therefore cannot explain these Basic measurements. The recurring guards, extra method arguments and default color scope remain credible, especially given the hot helper growth.
- **The adaptive work differed.** The historical and recent optimized P2b sides both average 0.033333 simulated seconds per step and record 62 chemistry ticks, but active organism steps fell from **71.98 to 68.11 million**. Mean flagellated count fell from **2,572 to 1,884** and passive count rose from **24,473 to 25,127**. Births fell from **41,320 to 40,594** and deaths from **40,625 to 40,341**. These changes can shift vent candidates, cache locality, exposure classes and division/death paths. The Basic archives lack thermal branch attribution. The P6a pair itself varies in predation workload and has about **33,000** evaluations/step on both sides. A difference in visit count alone has little support at the nearly identical average populations.
- **Editor and measurement conditions also differed.** The historical manifest reports the application unfocused and Windows build 26200. The recent archives report focused and build 26300. Historical worker count is unrecorded, while the latest manifests show 15. Wall-clock frame cadence and resource/thermal publication alignment can vary even at the same capped mean timestep. Equal VisualSync in the optimized P2b repeat and nearly equal passive and reaction costs constrain a broad slowdown explanation. They do not measure CPU clocks, operating-system scheduling or cache state.
- **Recovery sizing is conditional.** A net **5, 10 or 15 ns** saved per visit would save approximately **0.17, 0.33 or 0.50 ms/step** at 33,000 visits. These are sensitivity estimates with no measured lower bound. Explaining the whole **0.85 ms/step** would require about **26 ns** per visit net of any workload and machine differences. A2 previously measured **1.865 ms/step** less in its corrected fixed-step Basic control compared with its initial disabled-scope implementation. That prior correction is already present. The archived Basic/Detailed difference on the corrected headless source measured **0.505 ms/step** and cannot price the remaining sample-off overhead or predict rendered savings.
- **Correction selected from the audit.** Move exception-safe color timing and the pre/post color observer into the sampled branch. Keep the existing assignment evaluation order, callback count, packed destination and exception behavior. Measure the effect in the fixed-step Basic pair below.

## Benchmark compatibility

| Interactive Editor and graphical Windows Player | Existing fixed-step Headless launcher |
| --- | --- |
| `RunP3a_C10000_Basic` | `RunP3a_C10000_Basic` |
| `RunP3a_C10000_Detailed` | `RunP3a_C10000_Detailed` |
| `RunP3b_Rendered_A10000_Detailed` | `RunP3b_Profile_A10000_Detailed` |
| `RunP3b_Rendered_D2_33000_Basic` | `RunP3b_Profile_D2_33000_Basic` |
| `RunP3b_Rendered_D2_33000_Detailed` | `RunP3b_Profile_D2_33000_Detailed` |

P3a runs the explicitly pinned ReferenceManaged and OptimizedManaged active movement pair. P3b runs one lifecycle baseline with ReferenceManaged active movement. Both pin ReferenceManaged visual preparation for comparison with the historical P3 stack. Rendered entries use the frame-capped adaptive scheduler and verify actual camera and organism rendering. Fixed-step entries retain 150-frame windows, the authoritative 1/30 s step, common workload and environmental publication checks, and existing headless minima and pair qualification. Benchmark startup still clones profiles and verifies saved files and cleanup. The rendered P3b recorder enables common workload counters without selecting headless scheduling or P6a render-batch telemetry. [Manual Editor and Windows Player steps and headless commands](AUTOMATED_LOCAL_TESTING.md#p3-manual-graphical-editor-playmode)

## Verification and changed files

- **Compilation.** Unity 6000.3.29f1's Roslyn compiler completed `SimulaVit` and `SimulaVit.PlayModeTests` using the checkout's Unity-generated Editor and development Windows Player response files. The historical source snapshots also compiled for IL inspection.
- **Focused correctness.** The isolated launcher run of `-Suite PlayMode -Filter SimulationPerformanceRecorderTests` passed **43 of 43** in Unity 6000.3.29f1. An independent run of 23 pure C# assertions also passed. The PowerShell parser self-check passed for legacy headless, current rendered Editor/Player, and incompatible result fixtures. Reprocessing the three graphical archives and the historical headless P3b Basic control preserved their completed outcomes. [Unity test result](../work/P3V-8366fe/work/LocalTesting/20261206-223940-PlayMode-9af19811/summary.json) · [Independent C# assertion results](../work/P3V-8366fe/Compile/offline-tests/result.log)
- **Execution and performance.** The main project was locked. The first launch in the disposable `work/P3V-8366fe` project exited 199 after failing to connect to the Licensing Client. The licensed retry succeeded. Rendered campaign startup, camera participation over full captures and Windows Player runtime execution remain to be verified with the requested manual performance runs. No new benchmarks or production correction were performed. [Initial isolated Unity result](../work/P3V-8366fe/work/LocalTesting/20261206-223529-PlayMode-df47f253/summary.json)
- **Files.** Benchmark environment, entries, measurements, report and focused recorder coverage changed under [PlayMode tests](../Assets/Tests/PlayMode). Benchmark-only counter selection passes through [startup](../Assets/Scripts/Core/Startup/SimulationStartupController.Benchmark.cs), the [startup capture call](../Assets/Scripts/Core/Startup/SimulationStartupController.cs) and the [recorder](../Assets/Scripts/Debugging/SimulationPerformanceAnalyzer.cs). Result parsing and fixtures changed in [Tools/Testing](../Tools/Testing). This audit, the [roadmap](GEODESIC_PERFORMANCE_ROADMAP.md) and [launcher documentation](AUTOMATED_LOCAL_TESTING.md) record the scope and limits.

## Bounded color-scope correction · December 7, 2026

The color assignment now runs directly on unselected visits. Both branches evaluate the same packed destination and companion receiver before invoking the resolver, then publish to the companion and packed array in the original order. Only the sampled branch enters the `using` scope and compares the packed color before and after the callback. That comparison continues to use the array captured before a reentrant callback can replace it. The timing scope still encloses the same assignment and closes on exceptions. Exceptions propagate with the same write behavior. [Lifecycle implementation](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs)

| Recording context | Before | After |
| --- | --- | --- |
| Recorder off | Initialized default scope and entered its exception-handling and disposal path | Direct callback and writes |
| Basic | Same disabled scope; parent timing and any benchmark counters were independent | Direct callback and writes; same parent timing and counters |
| Detailed, unselected visit | Same disabled scope | Direct callback and writes |
| Detailed, selected visit | Timed assignment, pre/post packed color reads, unchanged-color counter | Same marker, timing boundary, reads and counter |

Temperature lookups and thermal evaluation already guard the additional A2 `Begin` and `End` calls with sampling or attribution checks. Their remaining false/null guards, extra argument and potential inlining effects are candidates for separate measurement. The pre-existing parent `Measure(sample)` scopes also remain. This correction leaves all temperature paths and lifecycle algorithms intact.

### Fixed-step Basic result

Ran one fresh baseline before changing production source and one corrected capture with `RunP3b_Profile_D2_33000_Basic -Environment Headless`. Both ran the existing D2 profile at seed 283 and the fixed 1/30 s step. The snapshot configurations and recorded environments match. The benchmark pins ReferenceManaged visual preparation even though ordinary gameplay defaults to OptimizedManaged. Both captures kept lifecycle, predation and environment qualification counters active because the existing qualification and work comparison use them. The recent graphical P2b Basic campaign ran without those counters. Both launches used HEAD `3ecace87be67a452bb6bb9fbaa9c7d5bc5c85b72` plus the existing working-tree changes. The evidence includes each launch's dirty-path list, working-tree patch and lifecycle source SHA-256, along with the isolated correction diff. [Source provenance and correction diff](../work/P3ColorScope-db17cb)

| Metric across qualified windows | Before | Corrected |
| --- | ---: | ---: |
| Inclusive lifecycle CPU, ms/step | 12.725631 | 12.430095 |
| Direct lifecycle loop CPU, ms/step | 12.725479 | 12.429908 |
| Direct lifecycle loop CPU, ns/visit | 385.793 | 376.833 |
| Direct lifecycle loop CPU, ms/simulated second | 381.764 | 372.897 |
| Total simulation CPU, ms/step | 24.083908 | 23.946318 |
| Total simulation CPU, ms/simulated second | 722.517 | 718.390 |
| Achieved simulated seconds / wall second | 1.34985 | 1.35161 |
| Managed allocation, bytes/sampled frame | 13,113.46 | 13,193.52 |
| SimulaVit capture elapsed, s | 251.44 | 251.01 |
| Qualified measurement elapsed, s | 229.65 | 229.36 |
| Launcher elapsed, s | 273.61 | 268.43 |

Inclusive lifecycle CPU fell **0.296 ms/step (2.32%)**, corresponding to **8.96 ns per visit** in the direct loop. Whole-step CPU fell **0.138 ms/step (0.57%)**. Passive, active and reaction timings were each slightly higher in the corrected capture, and achieved speed changed by about 0.13%. The result is one controlled headless pair. The measured saving is about **35%** of the **0.847 ms/step** historical rendered gap in magnitude. A comparable rendered test would be needed to estimate how much of that gap the correction actually explains.

Both captures qualified windows **10–71** and **9,300** authoritative steps over simulated age **44.97–354.97 s**. Per-window recorded work matched, including population and metabolic/locomotion composition, **306,762,498 visits**, **44,232 births**, **40,149 deaths**, **23,763 predation searches**, **2,265 attempts**, and **2,264 captures and prey bypasses**. Each processed **75,995,948** due passive inputs in **3,100** BurstParallel batches without fallback, recorded **71,899,542** active organism steps and **23,967,480** active integration steps, and advanced **62** chemistry ticks, **62** transport publications, and **310** simulated seconds of thermal integration. Cleanup and saved-file preservation passed, and the saved D2 profile hashes match. This compares recorded work; focused replay supplies the separate exact packed-state and RNG checks. [Machine-readable comparison](../work/P3ColorScope-db17cb/comparison.json)

The GC sample was **80.06 B/frame higher (+0.61%)** on the corrected run. The change adds no allocation or retained storage to the lifecycle source. Peak recorded passive staging, slot-map and world-mirror storage remained **3,145,728**, **131,072** and **1,556,556 bytes** respectively. The recorder provides process allocation samples and these retained capacity counters. Whole-process retained memory was outside the capture.

### Verification and decision

- **Correctness and compile.** Unity compiled the affected runtime, EditMode and PlayMode assemblies. The same **18 focused EditMode cases passed before and after** the production change. They include original packed-array and companion writes under a reentrant callback, exception propagation, selected and unselected visits, recorder-off and Basic behavior, sampled attribution, exact packed-state and RNG replay, thermal-cache parity, and reentrant thermal settings. The first test draft looked up a companion by slot after permitted removal and failed four cases. Holding the original companion reference corrected the fixture before the passing runs. **43 focused PlayMode recorder cases passed** after the change. The unrelated river visible-grade failure remains outstanding. [Before EditMode](../work/LocalTesting/20261207-170648-EditMode-c55a4ab6/summary.json) · [Corrected EditMode](../work/LocalTesting/20261207-170733-EditMode-4f80e92c/summary.json) · [Corrected PlayMode](../work/LocalTesting/20261207-171219-PlayMode-cac33df6/summary.json)
- **Capture artifacts.** The licensed baseline and corrected launches each passed one benchmark test. The initial sandboxed launch failed at Unity licensing before it captured any benchmark data. Each successful run directory contains the launch, manifest, raw CSV and companion configuration. [Baseline](../work/LocalTesting/20261207-170122-Headless-RunP3b_Profile_D2_33000_Basic-c2e50268/summary.json) · [Corrected](../work/LocalTesting/20261207-170750-Headless-RunP3b_Profile_D2_33000_Basic-9813ddc1/summary.json)
- **Decision.** Retain the correction. The single pair recorded a measurable lifecycle reduction and preserved the checked behavior. The remaining temperature and exposure guards merit attention only if matched rendered evidence shows a material residual and a further investigation is approved. P3b remains deferred.
- **Minimum manual graphical check.** Select `RunP3b_Rendered_D2_33000_Basic` in interactive Editor PlayMode. With Direct3D 11, a visible fixed 1357×634 Game View and Deep Profiling off, check that the corrected run qualifies and record its actual speed, lifecycle cost and work. Estimating the rendered correction's effect would require one pre-correction capture using the same P3b entry and settings. The December P2b captures remain historical context. [Manual procedure](AUTOMATED_LOCAL_TESTING.md#p3-manual-graphical-editor-playmode)
- **Changed files for the correction.** The [lifecycle loop](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs) and [focused integration tests](../Assets/Tests/EditMode/GeodesicHydrogenotrophyIntegrationTests.cs), plus this audit, the [roadmap](GEODESIC_PERFORMANCE_ROADMAP.md) and [benchmark documentation](GEODESIC_PERFORMANCE_BENCHMARKS.md).
