# P6a — Managed replicator visual preparation

Phase E promoted `OptimizedManaged` to the Geodesic production default by explicit approval on December 6, 2026. P6a correctness and performance verification is complete. B/C saved **1.799 ms/frame on average (10.83% VisualSync CPU)**. Phase D saved **1.277 ms/frame** under comparable flagellar-heavy work and found no systematic material frame-tail regression. Both modes use the same packed state, scratch storage, renderer, draw API, three color property submissions and 1,023-record batch boundary. The full P6 target remains open. [Phase A evidence](GeodesicVisualSynchronizationFeasibility.md)

## What the two paths execute

| Boundary | Reference Managed | Optimized Managed |
| --- | --- | --- |
| Frame inputs | Sanitizes growth settings and reads the two planet transform matrices once, as in Phase A. | Also calculates `Mathf.Max(1f, divisionBiomassMultiple)` and the sanitized maximum diameter cubed once. Multiplication order matches the original. |
| Eligible slot | Reads the complete packed presentation input set. | An initialized, nondividing packed Geodesic passive slot with valid positive size and valid growth fields, and a zero-valued offset in each component. Reads packed position and rotation directly and omits current direction, move direction and movement seed, which the passive shape does not consume. |
| Growth | Validates and repairs state, calculates progression and display diameter, then clears inactive offsets. | Checks the same valid domain up front. Bounded comparisons reject nonfinite values for bounded fields. The zero-offset guard guarantees a finite squared length, so the fast path needs no offset magnitude calculation. It preserves the original progress function, smoothstep and cube-root math, and writes the zero offset back even for signed-zero inputs. It reuses the already-bounded cycle start in place of a second clamp, skips the inactive division blend, and uses the prepared maximum volume. |
| Fallback | Runs the complete existing path. | Rejection leaves packed state untouched. Active division, nonzero offsets, malformed size or growth state, and uninitialized history run the existing packed path. Amoeboid, flagellar and anchored slots use it directly. Missing and mismatched packed state use the existing companion path. |
| Publication | Updates diameter statistics in traversal order. The passive submission builds the matrix and appends the matrix and color before notifying the observer. | Uses the same scale operations, statistics order, passive submission helper and observer position. The optimized loop tests a render-invocation flag before the passive guard. |

Carbon, target biomass, inherited size, elapsed time, smoothing and cycle history remain live inputs. The prepared multiplier still multiplies each slot's current target biomass. The pilot preserves `Progress` and its deadband, uses the same arithmetic for interior and exact endpoint diameters, and keeps the original `Time.time` reads for active appearance. It adds no per-organism storage and performs no additional scan. `Size` repair and visual-growth repair remain in the original path at the same population traversal point, including when a render occurs with zero simulation steps. The lifecycle still reads the same persisted fields and sets division timing. [Packed state](GEODESIC_BIOLOGY_HOT_STATE_AUDIT.md) · [Growth, division and persistence](GeodesicVisualGrowthAndDivision.md)

## Startup and recording

**New Game → Advanced → Performance recording → Replicator visual preparation execution** selects the mode for the next Geodesic world. Explicit named-profile selections in either mode continue to round-trip through the experiment save and load opt-ins. Missing or empty metadata, fresh startup, Reset Defaults and Reset Advanced to Defaults select Optimized Managed. Invalid nonempty metadata and invalid runtime enum values select Reference Managed. Ordinary auto-save stores the gameplay configuration through its existing schema. Effective capture JSON records the selected mode. Performance CSV rows record the selected and actual mode, either path's visits, optimized passive rejections, growth updates, divisions, instance records, and C# draw calls.

The actual mode identifies whether the optimized path ran during the window. `reference_organisms` includes the normal reference work for other locomotion types as well as passive rejections. `passive_fallbacks` is the subset that entered the optimized passive eligibility check and rejected it. The recorder consumes counts from the existing population pass and flushes. Ordinary gameplay with recording disabled does not collect the frame counts. Basic has no new per-slot timing or GPU collection. The Phase A Detailed batch and timestamp checks are still available in their existing entry.

## Parity checks

An Editor-only seam intercepts the call site after the actual renderer prepares the active matrix range and sets `_BaseColor`, `_Color` and `_EmissionColor` on its real property block. The test compares active matrix and full vector-array bits, record order, tail zeros and batch boundaries. The passive observer seam records the order of callbacks relative to batch flushes and reads the live packed values at each call. The same test compares packed mature size and every stored visual-growth field by bit pattern. Real rendering is exercised separately in the graphical Player.

The parity cases cover all locomotion and metabolic types, actual newborn/near-death color resolution, unusual sizes, packed pose under a translated/rotated/scaled planet, deadband-adjacent floats, thresholds, nonfinite inputs, active and expired division, offset repair and cleanup, swap-back, capacity growth, empty/partial/full batches and an anchored stalk/body straddling a boundary. Repeated presentation, reset/repopulation and the legacy fallback use the same test seam. The deterministic production lifecycle fixture compares both modes over frames with zero, one and two authoritative steps. It verifies an actual animated division, daughter size/history, ordered death and packed population, carbon and resource accounting, RNG continuation, and movement diagnostic observations. The tests require actual optimized visits and reference fallback coverage.

| Correctness stage | Result | Wall time |
| --- | --- | ---: |
| Focused visual preparation and lifecycle parity | 11 passed. The first attempt exposed an animation-disabled test fixture. It was corrected to use the normal duration and rerun. [Summary](../work/LocalTesting/20261205-234830-EditMode-144e77d2/summary.json) | 15.81 s |
| Packed state, lifecycle and startup | 235 passed, 4 skipped, 0 failed. [Summary](../work/LocalTesting/20261205-234859-EditMode-e5b24af8/summary.json) | 14.67 s |
| Recorder and benchmark qualification | 28 passed. The PowerShell parser self-check passed separately. [Summary](../work/LocalTesting/20261205-235008-PlayMode-c6cc6dc1/summary.json) | 17.50 s |
| Ordinary EditMode | 918 passed, 8 skipped, 5 explicit and unselected. The one failure was the known `GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius`, with `Expected: True` and `But was: False`. [Summary](../work/LocalTesting/20261205-235107-EditMode-415213e2/summary.json) | 148.99 s |
| Ordinary PlayMode | 80 passed, 1 skipped, 23 explicit and unselected, 0 failed. [Summary](../work/LocalTesting/20261205-235342-PlayMode-53835b38/summary.json) | 21.65 s |

## Rendered Basic A/B screen

The explicit test passed and both captures qualified. The Windows test Player used seed 283, the early mixed D2 33000 profile, requested 1× and the capped adaptive scheduler. Both captures used 1024×768 Direct3D 11 on the Radeon R9 380 with PC quality and the same camera and geometry. The effective capture files match apart from visual preparation mode. Both pin Burst Parallel horizontal, Optimized Managed radial/pose, Reference Managed active, Optimized thermal sampling, Optimized Managed thermal execution, native minimum zero and parallel batch size 64. Both used Basic recording.

| Metric | Reference | Optimized | Change |
| --- | ---: | ---: | ---: |
| Inclusive VisualSync CPU per frame | 16.505 ms | 14.716 ms | **−1.789 ms / −10.84%** |
| Inclusive renderer CPU per frame | 16.503 ms | 14.714 ms | **−1.789 ms / −10.84%** |
| Mean elapsed frame | 48.959 ms | 47.537 ms | −1.422 ms / −2.90% |
| Mean main-thread frame marker | 48.949 ms | 47.527 ms | −1.422 ms / −2.91% |
| FPS | 20.425 | 21.036 | +0.611 / +2.99% |
| Actual simulation speed | 0.68084× | 0.70121× | +0.02037× / +2.99% |
| Simulation CPU per step | 25.877 ms | 26.294 ms | +0.417 ms / +1.61% |
| Simulation CPU per simulated second | 776.30 ms | 788.82 ms | +12.52 ms / +1.61% |
| Window frame-time P95 range | 70.84–78.23 ms | 70.19–84.14 ms | Lower end −0.64 ms / −0.91%, upper end +5.91 ms / +7.55% |
| Median across window P95 values | 74.31 ms | 73.00 ms | −1.30 ms |
| Whole-frame GC | 61,575 B/frame | 66,041 B/frame | +4,466 B/frame / +7.25% |
| VisualSync per organism visit | 500.14 ns | 445.94 ns | −10.84% |
| VisualSync per instance record | 493.67 ns | 441.60 ns | −10.55% |

The saving cleared the 1 ms/frame screening target. The pair shows a mean-frame and throughput improvement of about 3%. The optimized capture also spent 0.417 ms more per simulation step. With one step per frame, that difference is close to the gap between the observed VisualSync and elapsed frame improvements. Candidate windows had a higher active locomotion share and 14.1% more active integrations across the matched range. This comparison cannot attribute the simulation difference to rendering or isolate the preparation improvement from every change in locomotion mix. The per-organism and per-record figures show that the small difference in total submissions did not explain the VisualSync change.

The median of the window P95s improved and the highest window P95 worsened. Two optimized windows exceeded 80 ms versus zero reference windows. The worst optimized window also had higher simulation CPU and VisualSync than its own full matched averages. This warrants repeatability and tail checks. The median of window allocation means was about 61.45 kB/frame on each side. The whole-frame allocation average increased, and neither Basic capture provides renderer-specific allocation attribution. The pilot has no new population arrays or per-entry storage. Fixed renderer matrix/color scratch remains 81,840 bytes before object overhead. Reported maxima for existing horizontal native staging, slot map and world mirror were identical at 3,145,728, 131,072 and 1,556,556 bytes. Basic has no new GPU, render-thread, driver memory or physical-transfer measurements.

## Workload qualification

| Matched metric | Reference | Optimized |
| --- | ---: | ---: |
| CSV windows | 12–100 | 11–98 |
| Simulated ages | 50.427–354.960 s | 47.218–357.151 s |
| Real measurement | 447.29 s | 442.00 s |
| Frames and simulation steps | 9,136 | 9,298 |
| Average population | 32,999.99 | 32,999.73 |
| Passive / amoeboid / flagellar / anchored | 25,562 / 5,421 / 1,585 / 432 | 24,818 / 5,352 / 2,505 / 324 |
| Active share | 21.23% | 23.81% |
| Hydrogenotrophy / photosynthesis / methanotrophy | 8,393 / 16,269 / 8,051 | 8,456 / 16,328 / 7,909 |
| Births / deaths | 43,386 / 43,386 | 42,384 / 41,785 |
| Predation searches / captures | 28,436 / 3,540 | 30,211 / 2,749 |
| Active integration steps | 21,335,762 | 24,350,407 |
| Horizontal inputs due and processed / actual Burst batches | 77,833,479 / 3,045 | 76,910,936 / 3,099 |
| Chemistry ticks / transport ending tick / integrated thermal end age | 60 / 70 / 354 s | 62 / 71 / 356 s |
| Instance records / draw calls per frame | 33,432 / 33 | 33,324 / 33 |
| Growth updates / dividing visits per frame | 32,568 / 185 | 32,675 / 181 |
| Optimized passive visits | 0 | **229,632,512** |
| Reference visits, including passive fallbacks | 301,487,869 | 77,198,934 |
| Passive fallbacks | 0 | 1,128,676 |

The fast path handled **74.84%** of optimized organism visits and ran in every matched window. About **24,697** organisms per frame used it and **121** passive visits per frame returned to the reference path. Both captures recorded zero visual corrections in the matched ranges. The fixture establishes repair parity for exceptional states. The qualification confirmed real scene generation and camera participation, selected and actual modes, growth, lifecycle, predation, and continuing environment publications. There were zero unexpected passive horizontal fallbacks and zero unprocessed inputs. Differences in events and locomotion are permitted by adaptive age and ecology qualification. Exact parity is the result of the same-input fixture.

Reference ran **519.81 s** including startup and teardown, with 462.40 s in the full measured range. Optimized ran **498.53 s** with 447.01 s measured. Launcher time including the Player build was **1,050.28 s**. Both completed camera, cleanup and startup-file preservation checks. Before and after hashes also matched for all ten saved profiles and the last-used configuration. The D2 profile retained the **0.02** Hydrogen → Fermentation probability. Unity repeated the known `ComputeBuffer` finalizer warning after the campaign, with ownership unresolved. The launcher reused the existing project.

[Compact launcher summary](../work/LocalTesting/20261205-235420-Rendered-RunP6a_Preparation_D2_33000_Basic-2a5d2ccc/summary.json) · [Manifest](../work/LocalTesting/20261205-235420-Rendered-RunP6a_Preparation_D2_33000_Basic-2a5d2ccc/campaigns/Rendered_51b98979/campaign-manifest.json) · [Paired CSV](../work/LocalTesting/20261205-235420-Rendered-RunP6a_Preparation_D2_33000_Basic-2a5d2ccc/campaigns/Rendered_51b98979/paired-comparisons.csv) · [Reference raw CSV](../work/LocalTesting/20261205-235420-Rendered-RunP6a_Preparation_D2_33000_Basic-2a5d2ccc/campaigns/Rendered_51b98979/D2_33000_ReferenceManaged_r01_seed283_Basic.csv) · [Optimized raw CSV](../work/LocalTesting/20261205-235420-Rendered-RunP6a_Preparation_D2_33000_Basic-2a5d2ccc/campaigns/Rendered_51b98979/D2_33000_OptimizedManaged_r01_seed283_Basic.csv) · [Player log](../work/LocalTesting/20261205-235420-Rendered-RunP6a_Preparation_D2_33000_Basic-2a5d2ccc/rendered-Player.log)

## Disposition

**A · Proceed toward repeatability verification, subject to approval.** The 1.79 ms/frame result is promising at D2 33000. The 10.84% renderer reduction falls short of the roadmap's 20% renderer goal. The whole-frame allocation mean and worst window tail require follow-up before any consideration of promotion. The current gameplay baseline still falls short of the FPS, speed and P95 goals. Phase B retained Reference Managed as the default. The planned repeat was to evaluate sensitivity to capture order, the spread in workload composition, timing tails and whole-frame allocations.

P3a remains opt-in and P3b deferred. The river visible-grade assertion and the shutdown warning remain open. Cross-environment end-state/RNG parity, multi-seed ecology, physical transfer volume and the individual costs inside Phase A's preparation remainder remain unestablished. [Performance roadmap](GEODESIC_PERFORMANCE_ROADMAP.md)

## Phase C repeatability verification

The reverse-order Windows Player entry ran Optimized Managed first and a fresh Reference Managed second. The older Phase B pair ran Reference first. The same seed 283 early D2 33000 profile, 1× requested speed, adaptive scheduler, Basic recording, 1024×768 Direct3D 11 setup, camera and quality were used. Both pairs qualified under the existing age and ecology rules. The two captures in each pair pin the same accepted movement and thermal stack. Reverse-order camera counts were 9,315 optimized and 9,307 reference after the first measured window boundary. Every matched window exercised its selected mode, both worlds cleaned up, and the ten saved profiles and last-used file retained identical hashes. The fermentation probability remained **0.02**.

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP6a_PreparationReverse -Environment Rendered -UseWindowsPlayer -TimeoutSeconds 2400
```

### Rendering and gameplay

Every cell below reads Reference → Optimized regardless of execution order. Each pair is summarized independently from its complete windows. Timing means are weighted by frames or steps as appropriate.

| Metric | B matched | C matched | B full measured | C full measured |
| --- | ---: | ---: | ---: | ---: |
| VisualSync ms/frame | 16.505 → 14.716 | 16.722 → 14.912 | 16.515 → 14.715 | 16.722 → 14.915 |
| VisualSync saving, ms/frame | 1.789 | 1.809 | 1.799 | 1.807 |
| VisualSync reduction | 10.84% | 10.82% | 10.90% | 10.81% |
| Inclusive renderer ms/frame | 16.503 → 14.714 | 16.720 → 14.911 | 16.513 → 14.714 | 16.721 → 14.913 |
| Inclusive renderer reduction | 10.84% | 10.82% | 10.90% | 10.81% |
| VisualSync ns/organism | 500.14 → 445.94 | 506.73 → 451.90 | 501.29 → 446.53 | 507.49 → 452.63 |
| VisualSync ns/record | 493.67 → 441.60 | 500.41 → 445.34 | 494.86 → 442.19 | 501.17 → 446.11 |
| Mean elapsed frame ms | 48.959 → 47.537 | 49.124 → 48.007 | 48.963 → 47.509 | 49.099 → 47.990 |
| Mean main-thread marker ms | 48.949 → 47.527 | 49.114 → 47.997 | 48.953 → 47.500 | 49.089 → 47.980 |
| FPS | 20.43 → 21.04 | 20.36 → 20.83 | 20.42 → 21.05 | 20.37 → 20.84 |
| Actual simulation speed | 0.68084× → 0.70121× | 0.67856× → 0.69434× | 0.68079× → 0.70162× | 0.67890× → 0.69459× |
| Simulation ms/step | 25.877 → 26.294 | 26.067 → 26.607 | 25.877 → 26.275 | 26.058 → 26.587 |
| Simulation ms/simulated second | 776.30 → 788.82 | 782.00 → 798.21 | 776.31 → 788.26 | 781.73 → 797.60 |
| Window P95 range, ms | 70.84–78.23 → 70.19–84.14 | 72.00–80.14 → 71.44–83.84 | 68.76–78.23 → 70.19–84.14 | 66.99–80.14 → 63.65–83.84 |
| Whole-frame GC kB/frame | 61.57 → 66.04 | 59.98 → 66.76 | 67.85 → 66.38 | 66.18 → 67.07 |

Mean paired matched saving was **1.799 ms/frame**, with **1.789–1.809 ms/frame** across the two campaigns. Frame duration fell 2.90% in B and 2.27% in C. FPS and achieved simulation speed rose about 2.99% and 2.33% respectively. The observed savings agree across both execution orders. Two adaptive pairs provide engineering repeatability evidence and do not support a precise confidence interval.

### Workload and simulation cost

| Matched metric | B Reference → Optimized | C Reference → Optimized |
| --- | ---: | ---: |
| Windows / age, simulated seconds | 12–100 / 50.427–354.960 → 11–98 / 47.218–357.151 | 12–101 / 50.421–357.321 → 11–98 / 47.273–354.440 |
| Frames and authoritative steps | 9,136 → 9,298 | 9,207 → 9,215 |
| Mean population | 32,999.99 → 32,999.73 | 32,999.99 → 32,999.66 |
| Passive / amoeboid / flagellar / anchored | 25,562 / 5,421 / 1,585 / 432 → 24,818 / 5,352 / 2,505 / 324 | 25,280 / 5,544 / 1,759 / 417 → 24,394 / 5,752 / 2,367 / 486 |
| Hydrogenotrophy / photosynthesis / methanotrophy | 8,393 / 16,269 / 8,051 → 8,456 / 16,328 / 7,909 | 8,409 / 16,316 / 7,983 → 8,470 / 15,986 / 8,218 |
| Active integration steps | 21,335,762 → 24,350,407 | 22,416,326 → 24,945,510 |
| Active movement ms/step | 3.767 → 4.183 | 3.881 → 4.273 |
| Active movement µs/integration | 1.613 → 1.597 | 1.594 → 1.579 |
| Passive movement ms/step | 4.168 → 4.099 | 4.182 → 4.085 |
| Lifecycle evaluations, millions / ms per step | 301.48 / 14.113 → 306.83 / 14.167 | 303.83 / 14.104 → 304.09 / 14.335 |
| Births / deaths | 43,386 / 43,386 → 42,384 / 41,785 | 39,828 / 39,828 → 45,541 / 44,878 |
| Predation searches / captures | 28,436 / 3,540 → 30,211 / 2,749 | 20,262 / 2,104 → 58,158 / 4,323 |
| Chemistry / transport ticks, integrated thermal seconds | 60 / 60 / 304 → 62 / 62 / 310 | 61 / 61 / 306 → 61 / 61 / 308 |
| Transport CPU ms/step | 0.506 → 0.510 | 0.519 → 0.526 |
| Processed horizontal inputs / Burst batches | 77,833,479 / 3,045 → 76,910,936 / 3,099 | 77,581,504 / 3,069 → 74,936,001 / 3,072 |
| Optimized / reference visits, millions | 0 / 301.49 → 229.63 / 77.20 | 0 / 303.83 → 223.59 / 80.51 |
| Optimized share / passive fallbacks per frame | 0% / 0 → 74.84% / 121.4 | 0% / 0 → 73.53% / 130.6 |
| C# draws per frame | 33 → 33 | 33 → 33 |

Both pairs had zero unexpected horizontal fallbacks and zero unprocessed inputs, with actual movement, reactions, predation, lifecycle and environmental publications. Optimized simulation CPU rose 0.417 ms/step in B and 0.540 ms/step in C. Active CPU rose 0.416 and 0.392 ms/step while CPU per active integration fell about 1% in both. The heavier active workload, especially more flagellar organisms, is consistent with the increase. In C, additional lifecycle time and more predation activity also matter. These are associations in the adaptive runs. The controlled Phase B parity tests establish exact same-input correctness.

### Tails and allocations

Window P95 min/median/90th percentile/max were **70.84/74.31/76.05/78.23 → 70.19/73.00/76.24/84.14 ms** in B and **72.00/76.01/77.11/80.14 → 71.44/75.43/77.68/83.84 ms** in C. For window means, the same statistics were **47.19/48.90/50.03/54.82 → 45.60/47.26/49.13/52.93 ms** in B and **47.71/49.23/49.85/50.74 → 46.05/47.87/49.28/56.38 ms** in C. Windows with P95 ≥80 ms numbered **0 → 2** of 89/88 windows in B and **1 → 2** of 90/88 in C. The higher optimized maximum recurred, alongside lower medians and a small rise in the 90th percentile of window P95s. The optimized tail windows were late in the range with approximately 5.25–5.81k flagellar organisms and higher active, simulation and visual costs than their own matched averages. Their environmental ticks and GC levels vary. This supports a workload contribution without isolating the cause of the long frames. Individual frame durations are unavailable, so these distributions cannot provide a pooled frame P95.

| Matched GC denominator | B Reference → Optimized | C Reference → Optimized |
| --- | ---: | ---: |
| kB/frame and kB/step | 61.57 → 66.04 | 59.98 → 66.76 |
| MB/simulated second | 1.847 → 1.981 | 1.799 → 2.003 |
| MB/wall second | 1.258 → 1.389 | 1.221 → 1.391 |

These are whole-process allocation estimates weighted by the recorded GC sample counts, which cover every analyzed frame. Each of the four captures had a spike at window 11 near age 50.4–50.7 s, about **586–619 kB/frame**. Existing age trimming excluded that window from both references and included it in both optimized captures. Keeping the original results and omitting only that window as a sensitivity check changes the matched per-frame comparisons to **61.57 → 60.16 kB** and **59.98 → 60.83 kB**. Full ranges include the spike on both sides and yield **67.85 → 66.38** and **66.18 → 67.07 kB/frame**. Both modes also show a comparable premeasurement spike near age 34.4 s. The exact allocation sites are unknown. Source inspection found value-type operations and reused arrays, with no fast-path object creation, closure, boxing or array allocation. Both Basic modes use the same recorder and shared submission path. Renderer scratch remains **81,840 bytes** of array payload and existing native movement capacity metrics match. Basic provides no per-renderer allocation attribution or GPU and render-thread timings.

### Execution and recommendation

Phase B capture durations were **519.81 s Reference / 498.53 s Optimized**, Unity build **15.545 s**, total launcher **1,050.28 s**. Phase C ran **509.77 s Optimized / 513.90 s Reference**, Unity build **15.364 s**, total launcher **1,055.97 s**. The build figures are Unity's PlayerBuildInfo durations. Phase C passed **29/29** focused recorder tests in **20.18 s**. Phase B's exact parity and ordinary regression evidence still applies. The known river visible-grade assertion remains outstanding. The Player repeated the known ComputeBuffer warning after campaign completion. Its owner remains unidentified.

**Recommendation A · Promote as an incremental optimization subject to a targeted tail guard and explicit approval.** The renderer and whole-frame gains repeat. Allocation sensitivity and full ranges show no established material allocation regression. The repeated maximum-window increase warrants checking late, flagellar-heavy tails before promotion. The smallest useful guard is a separately approved paired Player check from the same controlled late-early workload state with frame-level durations and matched active work, checking visual output and cleanup in that view. Another identical adaptive Basic A/B pair would leave the frame-level attribution gap, so this investigation stopped after the reverse pair. Phase C retained Reference Managed as the default. The formal P6 target of at least 20% on the selected overhead and its interactive visual, throughput and workload guards remain separate.

[Reverse compact summary](../work/LocalTesting/20261206-085508-Rendered-RunP6a_PreparationReverse-6ad056ed/summary.json) · [Reverse manifest and raw captures](../work/LocalTesting/20261206-085508-Rendered-RunP6a_PreparationReverse-6ad056ed/campaigns/Rendered_a7adf2a1/) · [Reverse paired CSV](../work/LocalTesting/20261206-085508-Rendered-RunP6a_PreparationReverse-6ad056ed/campaigns/Rendered_a7adf2a1/paired-comparisons.csv) · [Reverse Player log](../work/LocalTesting/20261206-085508-Rendered-RunP6a_PreparationReverse-6ad056ed/rendered-Player.log) · [Focused tests](../work/LocalTesting/20261206-085435-PlayMode-fd4c6139/summary.json) · [Raw-window reaggregation](../work/P6aPhaseC/comparison.json)

## Phase D frame-tail guard

Archived optimized windows with P95 above 80 ms ended at simulated ages 333.55, 350.35, 347.77 and 351.04 s. They averaged 5,249–5,812 flagellar organisms and 4.94–5.54 ms/frame of active movement CPU. Their transport windows contained zero or one publication, with 2–4 integrated thermal seconds. Full geodesic restore still lacks the environment and runtime fidelity needed to reconstruct such a state. The guard keeps the existing rendered adaptive scheduler and switches the already-tested execution selector between frames in one continuous world. No checkpoint is used.

**Predeclared protocol.** Use the same Basic Windows Player setup and pinned D2 profile as Phases B/C. From age 315 s, start when the latest step has at least 4,800 flagellar organisms, or at 350 s if that count has not arrived. Run ABBA BAAB, where A is Reference Managed. Each block contains 258 recorded frames, with its first eight excluded for transition. The remaining 250 frames per block yield 1,000 per mode. Stop by 900 real seconds after capture startup, and treat ages outside 315–420 s as unqualified. The other validated scene, graphics, camera, environment, startup and cleanup checks still apply.

**Predeclared qualification.** Require consecutive frame indices and one authoritative step per retained frame. Every retained frame must submit organisms, have the intended mode and show optimized visits exactly on B. Each block must average 32,000–34,000 organisms and 4,500–7,500 flagellar organisms, with at least two of the three dominant metabolisms averaging at least 5% each. Require positive movement, lifecycle, reaction and predation activity per mode, exact due/processed horizontal accounting, actual Burst batches and zero unexpected horizontal fallbacks. Compare adjacent unlike blocks 1/2, 3/4, 5/6 and 7/8. Require active integration and flagellar means within 15% in each adjacent comparison and 5% across modes. Compare retained-frame environmental work by differencing adjacent cumulative transport and thermal cursors, and allow at most two transport or chemistry ticks or four integrated thermal seconds difference across modes. Any qualification failure makes the guard inconclusive. Use a 5% individual-frame P95 regression review threshold with P99, expensive-frame frequency and comparison direction. Apply no expensive-frame exclusions.

Frame-level samples join completed profiler values and the early recorder Update-to-Update wall interval with the preceding frame's LateUpdate work. Mode switching occurs in the benchmark coroutine during the frame loop, and the eight discarded frames cover the handoff. The recorder uses a fixed-capacity array, suppresses aggregate window writes during the blocks, and exports after that array fills. This adds one bounded value copy and the harness checks per frame. Basic recording leaves GPU and render-thread timings unavailable.

### Phase D execution and qualification

The graphical Windows Player ran one world at 1024×768 on Direct3D 11 and PC quality. All eight blocks qualified. The trace contained 2,064 consecutive frames, including 64 predeclared transitions. No measured frames were dropped. The camera rendered throughout. Submission averaged 33 C# draws and about 33,589 instance records per frame in both modes. Actual optimization ran in every retained B frame, averaging 21,358 optimized visits/frame (64.72% of about 33,000 organisms). Reference executed no optimized visits. Both modes show actual reaction, lifecycle and predation activity, 332 Burst Parallel batches each, about 7.12 million horizontal inputs each, zero unprocessed inputs and zero unexpected horizontal fallbacks.

| Block | Mode | Retained age, sim s | Mean frame ms | P95 ms | P99 ms | Mean flagellar | Integrations/frame | VisualSync ms |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | Reference | 315.243–323.576 | 50.761 | 80.226 | 84.687 | 5,127 | 3,254 | 17.184 |
| 2 | Optimized | 323.843–332.176 | 50.013 | 79.187 | 84.224 | 5,469 | 3,394 | 15.887 |
| 3 | Optimized | 332.443–340.776 | 50.113 | 79.408 | 82.395 | 5,755 | 3,498 | 16.024 |
| 4 | Reference | 341.043–349.376 | 50.958 | 81.294 | 83.541 | 6,040 | 3,616 | 17.406 |
| 5 | Optimized | 349.643–357.976 | 50.460 | 81.979 | 96.077 | 6,304 | 3,728 | 16.158 |
| 6 | Reference | 358.243–366.576 | 51.934 | 82.205 | 102.244 | 6,489 | 3,812 | 17.435 |
| 7 | Reference | 366.843–375.176 | 52.163 | 82.748 | 88.728 | 6,659 | 3,889 | 17.538 |
| 8 | Optimized | 375.443–383.776 | 50.389 | 81.929 | 84.890 | 6,809 | 3,954 | 16.386 |

Across 1,000 retained frames per mode, the average flagellar counts were 6,079 → 6,084 and active integrations/frame 3,642.7 → 3,643.5. Passive/amoeboid/anchored means were 21,439/4,894/589 → 21,436/4,891/589. Population averaged about 33,000. Major metabolic counts (hydrogenotroph, photosynthetic, methanotroph) were 7,536/7,410/17,708 → 7,537/7,401/17,709. Chemistry and transport ticks were 6 → 7 each and integrated thermal seconds 32 → 34. Births and deaths were 3,602 each → 3,524 each. Predation searches/captures were 11,939/498 → 12,009/491. Adjacent pairs and aggregate modes met the predeclared comparability limits. The mode windows differ in simulated age and are interleaved within the same evolving world.

### Individual-frame distributions

| Marker and mode | Mean | Median | P90 | P95 | P99 | Max |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Wall ms, Reference | 51.454 | 42.284 | 64.695 | 81.835 | 86.423 | 130.972 |
| Wall ms, Optimized | 50.244 | 40.717 | 63.498 | 80.288 | 85.589 | 151.146 |
| VisualSync ms, Reference | 17.391 | 17.295 | 17.603 | 17.981 | 20.230 | 24.493 |
| VisualSync ms, Optimized | 16.114 | 16.048 | 16.376 | 16.636 | 18.438 | 23.018 |
| Simulation ms, Reference | 26.554 | 16.658 | 38.628 | 57.159 | 60.493 | 105.820 |
| Simulation ms, Optimized | 26.602 | 16.546 | 38.731 | 56.871 | 59.875 | 107.754 |

Mean VisualSync saved **1.277 ms/frame (7.34%)** and inclusive renderer moved **17.389 → 16.112 ms**. Mean main-thread frame marker moved **51.444 → 50.234 ms**. Pooled wall P95 fell **1.89%**, with adjacent P95 changes of **−1.30%, −2.32%, −0.27%, −0.99%**. Pooled P99 fell **0.97%**. Counts above 50/75/80 ms were **427/76/71 → 426/76/52**. The optimizer did have the longest frame, 151.146 ms. It included 96.863 ms simulation and 15.749 ms VisualSync, with the remaining interval unattributed by these scopes. The worst 5% averaged 88.98 → 89.75 ms wall with 63.40 → 64.43 ms simulation, 17.45 → 16.16 ms VisualSync, and 9,925 → 9,673 integrations. Those frames included all retained chemistry and transport publications in each mode, plus 6 → 8 integrated thermal seconds. They also averaged more predation and allocation work than the typical frame. The single longest frame and mean of the top 5% warrant noting, while P95, P99 and the threshold counts show no systematic material tail regression in this guard.

Whole-process GC averaged **62,884 → 62,480 B/frame** from all samples. The optimizer's 99th-percentile allocation was lower (94,534 vs 96,158 B), while the top-5%-wall subset averaged 73,041 vs 71,922 B. Allocation sites and individual GC pause durations are unavailable. Fixed renderer scratch remains **81,840 bytes** by source inspection. The guard adds bounded measurement-only storage. No separate observer-overhead comparison was run.

### Verification and decision

The focused recorder suite passed **31/31** in **21.39 s**, including live completed-frame marker alignment and capacity checks. The result parser self-check passed. The Player guard passed its explicit test and completed the world in **564.00 s** including startup and cleanup. Unity's build took **16.074 s** and total launcher time was **596.76 s**. All ten named profiles and the last-used configuration retained identical hashes, including the saved **0.02** Hydrogen → Fermentation probability. The prior ComputeBuffer shutdown warning recurred after successful completion. The known river visible-grade case remains outside this run.

**Phase D recommendation · Promote Optimized Managed as an accepted incremental rendering optimization.** The renderer saving holds under comparable active and environmental work, and the guard passed the provisional 5% P95 review threshold with a decrease in every adjacent comparison. Phase E implemented the approved promotion. The full P6 20% target and formal acceptance remain open.

[Compact launcher summary](../work/LocalTesting/20261206-114458-Rendered-RunP6a_FrameTail-fcb5f8d3/summary.json) · [Raw frame trace](../work/LocalTesting/20261206-114458-Rendered-RunP6a_FrameTail-fcb5f8d3/campaigns/Rendered_8dd09018/frame-tail.json) · [Block and mode analysis](../work/P6aPhaseD/summary.json) · [Focused tests](../work/LocalTesting/20261206-114408-PlayMode-9db70519/summary.json) · [Player log](../work/LocalTesting/20261206-114458-Rendered-RunP6a_FrameTail-fcb5f8d3/rendered-Player.log)

## Phase E promotion verification

Focused Unity EditMode startup, profile and renderer parity checks passed **103/103** in **19.75 s**. Focused PlayMode recorder checks passed **33/33** in **17.59 s**, including effective configuration reporting, benchmark mode isolation and frame trace alignment. Unity compiled the affected runtime and test assemblies. Existing rendered benchmarks retain their original explicit selections, including the Phase D block order. The promotion uses the existing P6a performance evidence. [EditMode summary](../work/LocalTesting/20261206-124824-EditMode-4c204aa8/summary.json) · [PlayMode summary](../work/LocalTesting/20261206-124850-PlayMode-b7982a23/summary.json)

For a manual check, open **New Game → Advanced → Performance recording** and confirm Optimized Managed. Select Reference Managed and click **Reset Defaults** to confirm restoration. To check a saved explicit override, load a named profile with **Apply saved session-only experiment settings on Load** enabled and inspect the selector before starting. P6b conservative visibility feasibility is the next recommended investigation. Distance-dependent mesh complexity, rendering allocations, responsiveness and native or GPU preparation remain future work.
