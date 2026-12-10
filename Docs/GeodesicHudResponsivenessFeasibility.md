# P4a HUD preparation and responsiveness feasibility

P4a is accepted and promoted. The same-frame population snapshot is the ordinary HUD path. The historical captures below record the feasibility and acceptance decisions at the time. P4b requires separate approval. The scheduler, movement, reaction and environmental publication contracts are unchanged.

## Predeclared screen

Run one continuous D2 33000 world using seed 283, requested 1×, capped adaptive scheduling, Basic recording, Optimized Managed visual preparation and the normal fixed benchmark camera. Use the existing PC graphics quality and 1024×768 Direct3D 11 Windows test Player setup. The entry also accepts interactive graphical Editor PlayMode and records that context separately.

After simulated age 315, start when at least 4,800 flagellars participate or at age 350. Switch only HUD preparation in ABBA BAAB order. Eight 258-frame blocks exclude their first eight frames, giving 1,000 retained frames per mode and 250 per block. Use completed, consecutive frame samples. Require 32,000–34,000 mean population, 4,500–7,500 mean flagellars, at least two dominant metabolisms at 5% each, positive lifecycle, reaction and motion work, active Burst batches, and exact due/processed passive accounting with no unexpected fallback. Compare active integrations and flagellar means within 15% for each adjacent unlike block and 5% pooled. Require ≤2 transport or chemistry ticks and ≤4 integrated thermal seconds difference between modes. Keep all due-tick and allocation spikes in the primary distribution. Classify movement/reaction overlaps and transport/thermal ticks in secondary summaries.

Queue ten synthetic temperature-unit requests in each block, beginning at offset 24 and then every 24 frames through offset 240. Require the same request count in each mode and a first completed HUD Repaint in the same measurement block. Each request uses the manager's existing cycle command, through a benchmark-only handoff at entry to the next visible HUD event. Record request, processing entry, published unit and completed Repaint separately. This is a main-thread command-to-HUD Repaint proxy with checked game-camera participation. It bypasses physical input, native event delivery and button hit testing, and does not observe display presentation. Both modes use the same path and schedule.

The sidecar contains aligned recorder and HUD frames, mode/event totals, response samples, timer frequency and process memory observations outside measurement. The stopwatch brackets are nested within the existing HUD marker. Frame statistics preparation includes the cache lookup or recount. Formatting includes environmental readout retrieval and text construction. Layout includes rectangle preparation and the initial text height calculations. The final scope includes actual GUI calls, additional portrait/menu layout and control processing. Counts and bytes are bracketed for visible events and grouped by their entry event type. Whole-frame allocation comes from the existing recorder.

## HUD architecture and candidate

The manager brackets its visible IMGUI presenter in `ReplicatorManager.Hud`. Every visible event refreshes GUI scale and style sizes, reads the latest temperature and cached ocean or atmosphere diagnostics, formats text, computes control rectangles, and calls the same boxes, labels and buttons. Layout, Repaint and input events each have distinct roles. IMGUI uses their shared control order to handle input, so the candidate preserves every GUI call and its event order. The existing legacy temperature fallback samples at most twice per real second. The Geodesic environment readouts consume already-published values and cached volume-weighted dissolved means.

The original presenter clears nine existing four-entry arrays and scans the companion organism list on every visible event. It derives totals by locomotion and the metabolism-by-locomotion breakdown. The manager's per-simulation-frame telemetry independently counts metabolism totals from packed state. It already supplies the totals used for row percentages, sorting and zero-row filtering, and cannot supply the breakdown. Packed locomotion and metabolism are available, but substituting them would change the reference data source and would need publication and exceptional-state parity. Existing metabolism telemetry is therefore retained directly.

**A, evaluated.** Reuse the exact companion-object tally across compatible GUI events in the same frame. Preparation can rerun after explicit invalidation, including a same-size population change. The manager invalidates when simulation-derived counts are published, when a world is cleared, after load via its count refresh, and on an explicit selected-organism locomotion override. Count and owner identity also guard refresh. A paused or zero-step frame takes its own fresh sample at the first visible event. On re-show, a new frame or any intervening population invalidation refreshes the snapshot. A same-frame hide and re-show of the same population can reuse it. Presentation controls, temperature formatting, layout and drawing run on their original events.

**B, assessed.** Existing telemetry cannot eliminate the traversal. Adding a cross-tab to every telemetry invocation would insert new work during hidden-HUD operation and would need legacy/Geodesic publication parity. **C, assessed.** A 5–10 Hz display refresh would reduce further visits, with approximately 100–200 ms information age before frame quantization. It trades away the reference's event-time freshness. P4a keeps the frame's latest counts.

The selected-organism diagnostic reads packed state explicitly by index or ID and uses its own temperature lookup. The cell picker and its UI panel use separate selected-cell snapshots. Neither shares the population tally. The camera controller receives Input System actions in Update and applies an orbit pose in LateUpdate during play. The benchmark fixes the normal benchmark camera pose, so the input comparison uses display units and leaves camera input, pose and biological work alone. Startup, speed slider and cell picker have separate IMGUI/event paths. Their costs are outside the manager marker.

The legacy text path creates the eight-row list, a filtered list, formatted strings and GUIContent for height and drawing on every compatible event. The candidate leaves those visible text and interaction semantics intact and adds only cache metadata to the presenter. Nine tally arrays and GUI styles are reused in both modes. The separate benchmark buffers have fixed capacity and exist only within the explicit capture. The event bracket can measure managed bytes when the runtime exposes a validated counter. Native IMGUI allocations and physical display presentation are outside that measurement.

## Implications for P4b

The archived P6a trace shows that movement-and-reaction overlap drives much of P95 while due transport dominates the rarest stalls. Cheaper kernels would reduce CPU work. Running pure preparation early is feasible only when inputs and versions are provably identical to those visible at the original call site. Jobs within an authoritative step could shorten its main-thread critical path if staging and synchronization cost less than the saved work. Deferred environment publication would shift what biology reads and requires a different simulation policy. Chunking work across display frames would need a fully staged step, an atomic commit and replay of the original order and RNG. At requested 1×, merely moving an indivisible step to another rendered frame shifts the stall or gives up throughput. Changing step size, tick offset or biological phase order is a separate numerical decision. P5 remains the environment-kernel phase.

## Windows Player result

The single capture qualified in Unity 6000.3.29f1 Mono on Ryzen 7 5700X and Radeon R9 380, with PC quality, Direct3D 11 and 1024×768. It retained 1,000 frames per mode and verified 2,064 game-camera callbacks. All retained frames ran one capped 1/30 s authoritative step, produced real instancing work and exercised the assigned HUD path. Population averaged about 33,000 in each mode. Mean flagellar count was 5,311 → 5,336 and active integrations were 3.291 → 3.304 million. Each mode executed 332 Burst batches, with about 7.57 / 7.56 million due and processed passive inputs and zero unexpected fallback. Births and deaths were 2,419 / 2,419 → 2,241 / 2,241, predation searches 6,616 → 6,603 and captures 227 → 243. Chemistry and transport publications numbered 6 → 7 and integrated thermal time was 34 → 32 seconds. All predeclared qualification checks passed. The mode windows are interleaved within an evolving world.

| Observed metric | Reference | Same-frame snapshot |
| --- | ---: | ---: |
| Whole HUD CPU, ms/frame | 5.687 | 4.541 |
| Statistics preparation CPU, ms/frame | 4.758 | 3.651 |
| Formatting and readout retrieval, ms/frame | 0.082 | 0.078 |
| Initial layout calculations, ms/frame | 0.416 | 0.394 |
| GUI calls, controls and remaining layout, ms/frame | 0.425 | 0.413 |
| Other timed HUD event work, ms/frame | 0.004 | 0.003 |
| HUD executions, counts | 2,000 reference | 2,000 candidate |
| Recounts, counts | 2,000 | 1,000 |
| Organism visits, counts | 65,999,972 | 32,999,991 |
| Mean frame, ms | 49.383 | 48.372 |
| Frame P50 / P95 / P99, ms | 39.992 / 80.697 / 84.332 | 38.687 / 79.552 / 83.890 |
| FPS | 20.25 | 20.67 |
| Actual simulation speed | 0.675× | 0.689× |
| Simulation CPU, ms/step | 25.967 | 26.060 |
| Simulation CPU, ms/simulated second | 779.0 | 781.8 |
| Whole-frame managed allocation, B/frame mean | 57,069 | 55,501 |

The whole marker saved **1.147 ms/frame (20.2%)**. Adjacent unlike pairs saved **1.07–1.25 ms/frame**. Exactly one Layout and one Repaint occurred on every retained frame. Layout's inclusive event cost was **4.021 → 4.087 ms/frame** with a recount on every Layout in both modes. Repaint cost **1.664 → 0.451 ms/frame**. Its statistics work fell from **1.191 ms/frame** to about **0.00007 ms/frame** with zero candidate recounts. The inclusive event timings and their nested stages must not be added together. The typical frame improved, with pooled P95 down **1.42%** and P99 down **0.52%**. The distributions include all tick overlaps. Each mode had 67 movement/reaction overlap frames and their median was **81.277 → 79.979 ms**. Transport medians were **133.169 → 133.029 ms** across six and seven occurrences. Simulation work per simulated second was broadly similar and the measured improvement was in presentation.

Each mode returned 40 valid first-Repaint observations, all in the request frame. The proxy improved from **7.56 → 6.46 ms P50** and **8.93 → 7.03 ms P95**. Request-to-processing P95 was **1.30 → 1.34 ms**, processing-to-state-change P95 **0.029 → 0.027 ms**, and state-change-to-Repaint P95 **7.70 → 5.78 ms**. Every request sampled the same movement phase, including eight reaction overlaps per mode. The shared cadence supports comparison within that phase and limits latency generalization. The fixed camera and synthetic command leave physical input, camera manipulation and display latency unmeasured.

The Mono per-thread bytes counter returned zero throughout the HUD event and formatting brackets despite explicit list and string allocations in source. HUD-specific allocation is unavailable from this run. The whole-frame recorder had 1,000 allocation samples per mode. The means include one large reference sample. A modest whole-frame change does not establish a HUD allocation reduction. The Mono heap remained about **583.0 MB** and used memory changed **551.9 → 544.6 MB** between the ends of the mixed-mode block interval. These are process observations. The candidate adds no tally arrays and retains only its owner reference and frame/count metadata. The fixed benchmark HUD arrays add about **174 kB** of payload on this Player, separate from the existing trace.

### Execution and verification

- The Player build took **19.421 s**, the timed block interval **100.957 s**, the capture including world startup and cleanup **598.474 s**, and the launcher **635.13 s**. Startup took **12.467 s**. The saved source profile and last-used file passed preservation checks. The resolved fermentation mutation probability remained **0.02**. [Launch summary](../work/LocalTesting/20261207-234056-Rendered-RunP4a_Hud-653513ff/summary.json) · [Manifest](../work/LocalTesting/20261207-234056-Rendered-RunP4a_Hud-653513ff/campaigns/Rendered_42df7fce/campaign-manifest.json) · [Player log](../work/LocalTesting/20261207-234056-Rendered-RunP4a_Hud-653513ff/rendered-Player.log)
- The raw sidecar retains all 2,064 frames, GUI event totals and 80 requests. Qualification and aggregation are reproducible from the archived script. [Raw frame and event trace](../work/LocalTesting/20261207-234056-Rendered-RunP4a_Hud-653513ff/campaigns/Rendered_42df7fce/hud-feasibility.json) · [Analysis](../work/LocalTesting/20261207-234056-Rendered-RunP4a_Hud-653513ff/campaigns/Rendered_42df7fce/hud-analysis.json) · [Analysis script](../work/LocalTesting/20261207-234056-Rendered-RunP4a_Hud-653513ff/analyze-p4a.py)
- Focused validation passed **14 EditMode tests in 21.46 s**, **46 PlayMode recorder tests in 19.75 s**, and **one selected-organism snapshot and lifecycle RNG parity test in 15.80 s**. The result parser self-check passed. EditMode covers all supported count categories, same-frame changes and invalidation, empty/zero-step/paused/hidden presentation cases, accelerated-step invalidations and replacement populations. Player Repaint verifies the temperature-unit command. Mouse hit testing, save/load UI interactions and an interactive Editor performance capture were outside this screen. [EditMode](../work/LocalTesting/20261207-233822-EditMode-78eee590/summary.json) · [Recorder](../work/LocalTesting/20261207-234018-PlayMode-9938e3c2/summary.json) · [Selected organism](../work/LocalTesting/20261207-235209-EditMode-77e35758/summary.json)

The known river visible-grade failure and final terrain coverage issue remain separate. The unidentified ComputeBuffer warning recurred after successful Player cleanup.

### Changed files and disposition

- HUD implementation and integration in [ReplicatorHudPresenter](../Assets/Scripts/UI/ReplicatorHudPresenter.cs), [ReplicatorHudMeasurement](../Assets/Scripts/UI/ReplicatorHudMeasurement.cs) and [ReplicatorManager](../Assets/Scripts/Biology/Replicators/ReplicatorManager.cs).
- Completed HUD timing and benchmark reporting in [SimulationPerformanceAnalyzer](../Assets/Scripts/Debugging/SimulationPerformanceAnalyzer.cs), [benchmark entry](../Assets/Tests/PlayMode/GeodesicPerformanceBenchmarkTests.cs), [campaign report](../Assets/Tests/PlayMode/GeodesicBenchmarkReport.cs) and [result parser](../Tools/Testing/SimulaVitResults.psm1).
- Checks in [HUD preparation tests](../Assets/Tests/EditMode/ReplicatorHudPreparationTests.cs), [selected-organism parity](../Assets/Tests/EditMode/GeodesicHydrogenotrophyIntegrationTests.cs) and [recorder tests](../Assets/Tests/PlayMode/SimulationPerformanceRecorderTests.cs). The [roadmap](GEODESIC_PERFORMANCE_ROADMAP.md), [benchmark guide](GEODESIC_PERFORMANCE_BENCHMARKS.md) and [local testing guide](AUTOMATED_LOCAL_TESTING.md) record the new entry.

Recommend separately approved repeatability and acceptance work for the same-frame HUD snapshot. Include representative input phases and a usable allocation observation before promotion. Phase A retained the reference default. P4b awaits its own approval.

## Phase B repeatability protocol

Reuse RunP4a_Hud in one D2 33000 world with the original warm-up gates, workload bands, accepted production stack, resolution, camera and capped 1× scheduler. Reverse the eight 258-frame blocks to **BAAB ABBA**. Exclude the first eight frames per block and retain the other 2,000 consecutive block frames, including spikes. Apply the same work, renderer, lifecycle, chemistry and cleanup qualification as the screen. Use the provisional 5% regression guard on pooled frame and throughput metrics, and inspect each adjacent comparison.

Request the same display-unit command at block offsets 16, 32, …, 240 for even zero-based blocks, and one frame later for odd blocks. Each block covers all 15 phases of the capped movement-and-reaction cycle. Each mode gets two even blocks and two odd blocks, for 60 requests per mode. Require ordered timestamps and Repaint in the same retained block. Join each request and Repaint to actual integration work, recorded reaction work and transport/thermal cursor changes. Expect both modes to sample movement-only, reaction-only, overlap and neither. Report any observed environment tick participation and small phase groups separately. Preserve the same request, processing entry, published state and completed Repaint contract.

Before warm-up completes, bracket an explicit 1 MiB allocation with the Mono per-thread bytes API and Unity's existing GC Allocated In Frame recorder. Preserve the baseline-frame and completed control-frame readings. Use a synchronous counter for HUD attribution only if it detects the control payload within 4 KiB of the expected delta. A Unity immediate reading, if qualified, includes process-wide concurrent activity during the bracket. Otherwise treat HUD event bytes as unavailable and evaluate allocation risk with source review and the qualified completed-frame recorder. Observe completed managed collection counts without injecting collections or attributing collection pauses. The control frame stays outside measurement. [Unity Profiler counters](https://docs.unity.com/en-us/engine/6000.0/manual/analysis/profiler/counters-reference)

## Phase B result and acceptance decision

**Hold promotion.** The reverse-order Windows Player run completed and again saved about **1.15 ms/frame** in the HUD. The investigation did not qualify for acceptance because blocks 1–5 fell below the original **4,500 mean flagellar organisms per block** floor. The original age-350 fallback started measurement before the population reached that floor. The 250 retained frames per block and total population checks passed. The retained ecology is a real D2 run under byte-identical original and resolved profiles. The lower flagellar workload limits the repeatability claim to HUD CPU in this run. All frames, including those from the five below-band blocks, remain in the distributions.

| Observed metric | Initial reference → snapshot | Phase B reference → snapshot |
| --- | ---: | ---: |
| Whole HUD CPU, ms/frame | 5.687 → 4.541 | 5.661 → 4.507 |
| Statistics preparation CPU, ms/frame | 4.758 → 3.651 | 4.595 → 3.407 |
| Recounts/frame | 2 → 1 | 2 → 1 |
| Mean wall time, ms | 49.383 → 48.372 | 47.803 → 46.537 |
| Wall P50, ms | 39.992 → 38.687 | 39.125 → 38.023 |
| Wall P95, ms | 80.697 → 79.552 | 76.988 → 75.610 |
| Wall P99, ms | 84.332 → 83.890 | 79.980 → 79.576 |
| Max wall time, ms | 151.551 → 146.094 | 145.081 → 131.617 |
| FPS | 20.25 → 20.67 | 20.92 → 21.49 |
| Actual simulation speed | 0.675× → 0.689× | 0.697× → 0.716× |
| Simulation CPU, ms/step | 25.967 → 26.060 | 25.316 → 25.271 |
| Simulation CPU, ms/simulated second | 779.0 → 781.8 | 759.5 → 758.1 |
| Application request-to-Repaint P95, ms | 8.93 → 7.03 | 8.19 → 6.80 |
| Whole-frame managed allocation, mean B/frame | 57,069 → 55,501 | 77,354 → 78,696 |

Fit within the predeclared pooled 5% guard was observed for mean frame time, P95, P99, FPS, throughput and request-to-Repaint P95. The snapshot's block 6 had a higher individual-frame P99 than reference block 5, **87.179 versus 79.980 ms**. Pooled P99 improved **0.50%**. The different workload from the initial capture precludes an absolute cross-capture FPS or tail comparison. Adjacent pairs in one evolving world share history.

| Phase B blocks, in capture order | Mean flagellars in block order | HUD reference → snapshot, ms/frame | Saving, ms/frame |
| --- | ---: | ---: | ---: |
| 1 B / 2 A | 3,924 / 4,076 | 5.610 → 4.517 | 1.093 |
| 3 A / 4 B | 4,191 / 4,276 | 5.578 → 4.358 | 1.220 |
| 5 A / 6 B | 4,365 / 4,507 | 5.595 → 4.548 | 1.047 |
| 7 B / 8 A | 4,654 / 4,825 | 5.861 → 4.605 | 1.256 |

The original screen's four saves were 1.07–1.25 ms/frame. Phase B again logged 1,000 Layout and 1,000 Repaint executions per mode, with no other events in the retained interval. Layout retained all 1,000 recounts per mode and took **3.877 → 3.953 ms/frame**. Repaint did 1,000 → 0 recounts and took **1.782 → 0.551 ms/frame**, including **1.243 → 0.000094 ms/frame** in statistics preparation. The actual HUD paths recorded 2,000 reference events in A and 2,000 candidate events in B, with **65,999,970 → 32,999,987** organism visits. These are inclusive event brackets with nested statistics and formatting scopes.

Every retained frame ran one capped 1/30 s step. Mean population was 33,000 in both modes. Actual active integrations were **2.856 → 2.846 million**, mean flagellars **4,364 → 4,340**, and each mode had **332** Burst batches with exact due/processed accounting and zero unexpected fallback. Births and deaths were **2,504 → 2,783** each, predation searches **5,834 → 5,785**, and captures **155 → 161**. Transport and chemistry each published **7 → 6** times, and thermal integration was **32 → 34 simulated seconds**. The predeclared adjacent and pooled relative work guards passed.

### Responsiveness coverage

All 120 requests repainted in their request frame, with 60 per mode and correct timestamp order. Request-to-processing P95 was **1.41 → 1.39 ms**, processing-to-state-change P95 **0.030 → 0.033 ms**, and state-change-to-Repaint P95 **7.18 → 5.62 ms**. The pooled request-to-Repaint P50 was **7.41 → 5.98 ms** and P95 **8.19 → 6.80 ms**. The four biological groups below were identified by recorded active integrations and reaction CPU. There were two reference requests on transport frames, zero candidate requests on transport frames and no requests on thermal frames. The proxy does not support a mode comparison for those environment-tick phases. The reaction-only and overlap groups are descriptive because each has four samples per mode. Actual input, display presentation and camera motion are outside this proxy.

| Actual phase at request and Repaint | Requests per mode | Request-to-Repaint P50, ms | Request-to-Repaint P95, ms |
| --- | ---: | ---: | ---: |
| Neither movement nor reaction | 36 | 7.34 → 5.98 | 10.89 → 6.82 |
| Movement only | 16 | 7.60 → 5.92 | 8.21 → 6.80 |
| Reaction only | 4 | 7.36 → 6.16 | 7.85 → 6.47 |
| Movement and reaction | 4 | 7.33 → 5.67 | 7.61 → 6.60 |

### Allocation and memory

The 1,048,576-byte positive control yielded a **1,048,608-byte immediate delta** in Unity's GC Allocated In Frame recorder and an unavailable reading from Mono's per-thread API. The completed baseline and control frames registered **19,968** and **1,236,396 B**. Phase B therefore uses the validated Unity counter during the HUD event brackets. It counts managed allocations during those brackets, with potential concurrent activity from other threads. This bounds attribution to the HUD interval without exclusive thread or call-stack ownership.

HUD-bracketed allocation averaged **71,755 → 73,387 B/frame** and its formatting sub-bracket **21,711 → 21,701 B/frame**. Whole-frame allocation rose **1.7%** in Phase B after falling **2.7%** in the initial screen. Phase B whole-frame allocation P95 was **138,052 B** in both modes and P99 was **298,450 → 299,232 B**. Counts over 100 kB were **60 → 64**, with **one → zero** over 500 kB. The trace observed **one → four** completed collections in the retained windows, with no collection pause timing or allocation ownership. This and the opposite initial mean direction do not establish a material allocation regression. The census cache adds no arrays and retains only its existing population owner reference, frame/count stamps and mode flag. Shared benchmark trace payload is about **176 kB** beyond the existing frame trace. Aggregate process Mono heap stayed at **579.5 MB** and used memory changed **552.7 → 560.8 MB** across the mixed-mode interval. Those process figures do not isolate candidate retention.

### Verification and artifacts

- The focused EditMode run passed **5/5 in 18.49 s**, including all count categories, snapshot invalidation, a same-frame production load replacing one organism without changing the count, selected-organism parity and lifecycle RNG. Focused PlayMode passed **5/5 in 18.49 s**, covering reversed scheduling, allocation/collection frame bookkeeping, request and event completion, render pins, and trace alignment. Source review confirms that telemetry publication, clear, load and selected-locomotion override invalidate the existing cache, and that both modes use the same presentation control order and companion-object statistics. No Editor performance capture was run. [EditMode](../work/LocalTesting/20261208-001551-EditMode-fef8d5e4/summary.json) · [PlayMode](../work/LocalTesting/20261208-001610-PlayMode-877d3980/summary.json)
- The Windows Player build took **16.881 s**, startup **12.436 s**, timed blocks **97.472 s**, capture including startup and cleanup **580.101 s**, and launcher **614.53 s**. It verified **2,064** camera callbacks and Optimized Managed visual preparation. Cleanup and saved source profile and last-used file checks passed. The resolved Hydrogen → Fermentation probability remained **0.02**. [Launch](../work/LocalTesting/20261208-001648-Rendered-RunP4a_Hud-50901b2d/summary.json) · [Manifest](../work/LocalTesting/20261208-001648-Rendered-RunP4a_Hud-50901b2d/campaigns/Rendered_df641b19/campaign-manifest.json) · [Player log](../work/LocalTesting/20261208-001648-Rendered-RunP4a_Hud-50901b2d/rendered-Player.log)
- [Phase B raw trace](../work/LocalTesting/20261208-001648-Rendered-RunP4a_Hud-50901b2d/campaigns/Rendered_df641b19/hud-feasibility.json) · [Qualification and analysis](../work/LocalTesting/20261208-001648-Rendered-RunP4a_Hud-50901b2d/campaigns/Rendered_df641b19/hud-analysis.json) · [Reprocessing script](../work/LocalTesting/20261208-001648-Rendered-RunP4a_Hud-50901b2d/analyze-p4a-repeat.py)
- Phase B changes are confined to [HUD measurement](../Assets/Scripts/UI/ReplicatorHudMeasurement.cs), its [presenter measurement hook](../Assets/Scripts/UI/ReplicatorHudPresenter.cs), the [existing benchmark](../Assets/Tests/PlayMode/GeodesicPerformanceBenchmarkTests.cs), the [HUD tests](../Assets/Tests/EditMode/ReplicatorHudPreparationTests.cs), the [recorder tests](../Assets/Tests/PlayMode/SimulationPerformanceRecorderTests.cs) and the [roadmap](GEODESIC_PERFORMANCE_ROADMAP.md), [benchmark guide](GEODESIC_PERFORMANCE_BENCHMARKS.md), [test guide](AUTOMATED_LOCAL_TESTING.md) and this report.

The unidentified ComputeBuffer warning recurred after cleanup. The river visible-grade failure and final terrain coverage remain separate. Phase B retained the reference default. Phase C addressed the start rule while retaining the same qualification thresholds.

## Phase C predeclared start and limits

Keep the Phase B reverse order, exclusions, responsiveness schedule, allocation recorder and every workload and acceptance threshold. Start after simulated age 315 only after 90 consecutive rendered frames with recorded flagellar participation between 4,800 and 7,000 inclusive. A frame outside this start band resets the streak. At requested 1× this is about three simulated seconds, and the 7,000 start ceiling provides headroom below the 7,500 block gate. Stop warmup at the first frame beyond simulated age 470 or at 900 seconds of warmup wall time. Use a separate 180-second block deadline and the 1,250-second launcher timeout. Expiry before qualification is an unqualified attempt. Keep all measured blocks after start and report any subsequent drift outside the original 4,500–7,500 block band. Only the warmup and completion infrastructure changes.

## Phase C result and promotion recommendation

**Recommend promotion with separate approval.** The one authorized Windows test Player capture passed all workload gates. At age **356.979 simulated seconds**, the benchmark completed 90 consecutive frames with **4,800–4,865** flagellars. Warmup from age zero took **480.419 s**. All eight blocks subsequently stayed inside the original mean workload band. The pooled 5% regression guard passed for frame timing, throughput, simulation CPU and the application response proxy. HUD savings were positive in all four adjacent comparisons. Phase C retained the reference default pending the separate Phase D decision.

| Observation | Phase A, qualified | Phase B, below flagellar floor | Phase C, qualified |
| --- | ---: | ---: | ---: |
| HUD saving, ms/frame | 1.147 | 1.154 | **1.276** |
| Adjacent HUD savings, ms/frame | 1.07–1.25 | 1.047–1.256 | **1.230–1.324** |
| Recounts/frame | 2 → 1 | 2 → 1 | 2 → 1 |
| Mean wall time, ms | 49.383 → 48.372 | 47.803 → 46.537 | 48.176 → 47.065 |
| Frame P50, ms | 39.992 → 38.687 | 39.125 → 38.023 | 39.530 → 37.975 |
| Frame P95, ms | 80.697 → 79.552 | 76.988 → 75.610 | 77.721 → 76.626 |
| Frame P99, ms | 84.332 → 83.890 | 79.980 → 79.576 | 82.439 → 81.361 |
| FPS | 20.25 → 20.67 | 20.92 → 21.49 | 20.76 → 21.25 |
| Actual simulation speed | 0.675× → 0.689× | 0.697× → 0.716× | 0.692× → 0.708× |
| Simulation CPU, ms per simulated second | 779.0 → 781.8 | 759.5 → 758.1 | 756.9 → 761.4 |
| Request-to-Repaint P95, ms | 8.93 → 7.03 | 8.19 → 6.80 | 8.81 → 7.34 |
| Whole-frame GC allocation, mean B/frame | 57,069 → 55,501 | 77,354 → 78,696 | 75,913 → 76,698 |

### Block qualification and timing

Every block had 250 consecutive retained frames, mean population about 33,000, and passed the original ecology, rendering, movement and HUD execution checks. The eight transition frames per block were the only exclusions. Relative workload and due-tick guards passed. All frames ran one capped 1/30 s step. Mean flagellars were **5,421 → 5,412** and active integrations **3,147,355 → 3,142,359**. Each mode executed 332 Burst batches, with **7,722,008 → 7,727,462** due inputs all processed and zero unexpected fallback. Births and deaths were **2,400 → 2,679** each, predation searches **5,445 → 5,528**, and captures **177 → 186**. Transport and chemistry each published **6 → 7** times. Integrated thermal seconds were **34 → 32**.

| Block | Mode | Retained age, s | Mean flagellars | HUD ms/frame | Mean / P95 / P99 wall, ms | Qualification |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| 1 | Snapshot | 357.25–365.55 | 4,952 | 4.468 | 46.873 / 75.650 / 82.735 | Pass |
| 2 | Reference | 365.85–374.15 | 5,091 | 5.698 | 47.621 / 77.232 / 78.949 | Pass |
| 3 | Reference | 374.45–382.75 | 5,194 | 5.738 | 48.252 / 78.194 / 83.958 | Pass |
| 4 | Snapshot | 383.05–391.35 | 5,300 | 4.455 | 46.868 / 76.482 / 81.361 | Pass |
| 5 | Reference | 391.65–399.95 | 5,435 | 5.908 | 48.126 / 77.731 / 82.439 | Pass |
| 6 | Snapshot | 400.25–408.55 | 5,606 | 4.584 | 46.912 / 76.990 / 78.610 | Pass |
| 7 | Snapshot | 408.85–417.15 | 5,792 | 4.747 | 47.609 / 77.024 / 84.005 | Pass |
| 8 | Reference | 417.45–425.75 | 5,964 | 6.015 | 48.705 / 78.603 / 88.856 | Pass |

Adjacent reference-minus-snapshot HUD savings were **1.230, 1.283, 1.324 and 1.268 ms/frame**. These blocks share an evolving world. Pooled frame P95 fell **1.41%** and P99 fell **1.31%**. Snapshot block 1 had a higher P99 than reference block 2. Pooled maximum wall time was **148.949 → 152.497 ms**, with rare stalls retained. Simulation CPU was **25.229 → 25.380 ms/step**. P4's longer-term responsiveness target remains open.

The whole HUD marker went from **5.840 to 4.563 ms/frame**, a **21.9%** saving. Statistics preparation went from **4.764 to 3.474 ms/frame**. Each mode executed 1,000 Layout and 1,000 Repaint events. Both recounted during every Layout, and the snapshot eliminated all 1,000 Repaint recounts. Inclusive Layout took **3.961 → 4.016 ms/frame** and inclusive Repaint **1.875 → 0.544 ms/frame**. Actual visits fell **65,999,970 → 32,999,984**.

### Responsiveness and allocation

Both modes completed all 60 synthetic requests in their request frame. Pooled request-to-Repaint P50 was **7.31 → 6.11 ms** and P95 **8.81 → 7.34 ms**. P95 for request-to-processing was **1.224 → 1.306 ms**, processing-to-state-change **0.032 → 0.030 ms**, and state-change-to-Repaint **7.479 → 6.217 ms**. The proxy measures application-side processing through completed HUD Repaint.

| Observed phase | Requests per mode | Request-to-Repaint P50, ms | Request-to-Repaint P95, ms |
| --- | ---: | ---: | ---: |
| Neither | 36 | 7.25 → 6.14 | 9.17 → 7.56 |
| Movement only | 16 | 7.70 → 5.96 | 9.15 → 6.84 |
| Reaction only | 4 | 6.95 → 6.11 | 8.58 → 6.81 |
| Movement and reaction | 4 | 6.75 → 5.96 | 8.81 → 9.31 |

The overlap tail is descriptive at four samples per mode. Thermal frames contributed two requests per mode. Only one reference request and no candidate request landed on a transport frame. The sample supports the pooled HUD responsiveness result, with limited evidence for individual rare phases or physical input and display latency.

The Unity counter measured **1,048,608 B** on the 1 MiB positive-control allocation. Mono's per-thread counter remained unavailable. Allocation during HUD event brackets averaged **70,403 → 71,507 B/frame**, with formatting **21,707 → 21,696 B/frame**. The Unity counter can include concurrent activity inside a bracket. Whole-frame mean rose **1.03%**, P95 was **136,118 B** in both modes, and P99 was **298,274 → 297,554 B**. Frames over 100 kB numbered **61 → 68**, and frames over 500 kB **one → zero**. Completed collections were **four → one**, with no pause duration attributed. Mono heap reservation stayed at **584.4 MB**, and process used memory was **550.0 → 554.3 MB** across the mixed-mode interval. Phase C adds no snapshot retention or sample buffers. The allocation and memory observations across the three captures do not establish a material regression.

### Execution and artifacts

- **12 focused PlayMode checks passed in 19.41 s**, including start-band boundaries, the age-350 low-count case, request scheduling, event alignment and render pins. The Phase A and B snapshot and selected-organism correctness evidence still applies because the candidate code is unchanged in Phase C. The rendered entry retains interactive graphical Editor compatibility. This acceptance evidence comes from the Windows test Player. [Focused tests](../work/LocalTesting/20261208-073331-PlayMode-edf99841/summary.json)
- The Player build took **16.027 s**, startup **12.190 s**, warmup **480.419 s**, timed blocks **98.402 s**, world capture including cleanup **591.044 s**, and launcher **624.22 s**. The camera rendered for all **2,064** block frames. Cleanup and saved-file preservation passed, including Hydrogen → Fermentation at **0.02**. [Launch](../work/LocalTesting/20261208-073401-Rendered-RunP4a_Hud-8db212cf/summary.json) · [Manifest](../work/LocalTesting/20261208-073401-Rendered-RunP4a_Hud-8db212cf/campaigns/Rendered_590fc8e5/campaign-manifest.json) · [Player log](../work/LocalTesting/20261208-073401-Rendered-RunP4a_Hud-8db212cf/rendered-Player.log)
- [Phase C raw trace](../work/LocalTesting/20261208-073401-Rendered-RunP4a_Hud-8db212cf/campaigns/Rendered_590fc8e5/hud-feasibility.json) · [Qualification analysis](../work/LocalTesting/20261208-073401-Rendered-RunP4a_Hud-8db212cf/campaigns/Rendered_590fc8e5/hud-analysis.json) · [Reprocessing script](../work/LocalTesting/20261208-073401-Rendered-RunP4a_Hud-8db212cf/analyze-p4a-acceptance.py)
- Phase C changed the [benchmark warmup and completion logic](../Assets/Tests/PlayMode/GeodesicPerformanceBenchmarkTests.cs), the [focused recorder tests](../Assets/Tests/PlayMode/SimulationPerformanceRecorderTests.cs), this report and the roadmap, benchmark and testing guides.

The river visible-grade failure and final terrain coverage issue remain separate. The unidentified ComputeBuffer shutdown warning recurred after cleanup.

## Phase D production promotion

P4a is **accepted and promoted** by user approval. The same-frame companion-object statistics snapshot is the default when the HUD presenter is constructed. World initialization and return to the startup menu restore that default, detach any diagnostic measurement and invalidate the snapshot. Population clear, load, telemetry publication and selected-organism locomotion changes keep their existing invalidation behavior. The HUD still processes Layout, Repaint and input events in their original order.

Reference mode remains available through the internal diagnostic configuration. `RunP4a_Hud` explicitly uses reference warmup and the existing A/reference and B/snapshot block pins. Completed and interrupted benchmark cleanup restore the production snapshot. Other rendered sessions using ordinary HUD preparation now inherit the snapshot. Startup screens and saved profiles use their existing schema. Phases A and C remain the two qualified captures. Phase B supports CPU repeatability and retains its unqualified workload disposition.

Unity compiled the affected assemblies. The focused EditMode run passed **6/6 in 19.35 s**, covering default selection, explicit mode switches, initialization and menu reset, load and world replacement, count parity, selected-organism state and lifecycle RNG. The recorder PlayMode fixture passed **54/54 in 18.26 s**, including benchmark block scheduling, explicit render pins, and event and frame alignment. These are correctness runs. The accepted Windows Player captures supply the performance evidence. [EditMode summary](../work/LocalTesting/20261208-100327-EditMode-27c5e195/summary.json) · [PlayMode summary](../work/LocalTesting/20261208-100346-PlayMode-ab77e48d/summary.json)

The promotion changed the [HUD presenter](../Assets/Scripts/UI/ReplicatorHudPresenter.cs), [manager lifecycle and reset](../Assets/Scripts/Biology/Replicators/ReplicatorManager.cs), [benchmark pins and cleanup](../Assets/Tests/PlayMode/GeodesicPerformanceBenchmarkTests.cs), [HUD correctness tests](../Assets/Tests/EditMode/ReplicatorHudPreparationTests.cs) and [selected-organism test](../Assets/Tests/EditMode/GeodesicHydrogenotrophyIntegrationTests.cs), along with this report and the roadmap, benchmark and testing guides.

For a brief manual gameplay smoke test, start a normal Geodesic world, check the population breakdown while running and paused, change a HUD display control, then return to the menu and start a fresh world. Confirm that the counts refresh and the controls respond in both worlds. The full P4 responsiveness objective remains open. The river visible-grade failure, final terrain coverage issue and unidentified ComputeBuffer shutdown warning remain separate.
