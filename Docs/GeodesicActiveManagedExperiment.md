# P3a managed active movement experiment

## Implementation

**Reference Managed** remains the default. **Optimized Managed** uses a valid-state check in the same ascending packed loop. It computes the local direction's squared magnitude once and reuses it for the direction length and unit-length checks. A successful check also covers the original tangent and radius preconditions. For such a slot, each substep uses a local copy of the cell's cached safe angle, including when that entry is initialized during the substep. This avoids rereading the same array element for the speed limit.

Both modes call the same habitat validation and repair at the same point. Invalid habitat, invalid kinematics or malformed active memory uses the reference path. The transform read and repair remain the same for an invalid layer. With the Editor steering override installed, all active entries use the reference path for that batch. The loop retains the existing substep sequence, resource cache, stored world-position observation, conditional random draws, energy debit, mapping, vertical arrival and pose publication. It shares the same arithmetic for integration and publication. Speed, turn and energy settings, thermal reads, radius conversion and vector arithmetic remain at their original use sites. The implementation adds aggregate diagnostics and a mode field, with no new persistent per-organism state, native allocation or staging. [Active loop and reference fallback](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.Locomotion.cs) · [Reference kinematic repair](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs#L1407)

Select **Active movement execution** under **New Game → Advanced → Performance recording**. Explicit named-profile experiment settings round-trip. Missing or unknown values and Reset Defaults resolve to Reference Managed. Ordinary auto-save still writes gameplay settings and omits the experiment. The selected mode appears in the startup snapshot and CSV. CSV also records actual reference/optimized slot counts and callback/exceptional fallback reasons. A mixed actual mode means both paths were used in the same window. [Startup profiles](StartupSetupTabs.md#configuration-profiles)

### Detailed attribution and work

The inclusive ActiveMovement, direct Sensing and Vertical, and existing sampled Integration and SpatialMapping markers keep their previous regions. The added **ActiveMovement.EntryValidation** sample includes the habitat check, reference or optimized kinematic validation, active-memory validation, repair and path accounting. The habitat check remains a child shared with the existing SpatialMapping estimate. Initialization, deadlines, cache setup and substep bookkeeping contribute elsewhere in the parent. **ActiveMovement.PosePublication** measures the final transform, direction, layer and rotation writes. The existing Integration sample includes energy/effort and heading/travel calculation. That estimate is an envelope for potentially replaceable horizontal arithmetic.

Detailed counts actual entry-repaired slots and zero, one or multiple substeps for slots that reach final pose. An invalid column can attempt reference entry and skip publication. Entry repair accounting covers invalid-layer, direction/tangent/radius and active-memory repair in the timed region. Later initialization and substep corrections are outside that count. Actual single-substep histories measure runtime work and place an upper bound on a hypothetical single-substep native batch. They do not prove eligibility before movement. Basic retains the inclusive scopes and exact execution path, sensing, observation, mapping, depth-rejection and arrival counters. It runs no fine-grained timing samples. [Marker registration](../Assets/Scripts/Debugging/GeodesicPerformanceMarkers.cs) · [Recorder columns](../Assets/Scripts/Debugging/SimulationPerformanceAnalyzer.cs)

## Verification and screening

The opt-in `RunP3a_C10000_Basic` and `RunP3a_C10000_Detailed` entries use the same runner. Both hold seed 283, the existing C10000 profile at 10×, Burst Parallel passive horizontal, minimum 0, batch 64, Optimized Managed radial/pose and both production thermal settings fixed. Each entry takes one comparison pair. Headless checks exact fixed-step ages, population and phenotype counts, movement, lifecycle, chemistry and environment counters, and requires positive reference and optimized work in their respective captures. At least 60% of the population must be active, including at least 10% each amoeboid and flagellated. Headless uses Null graphics and the existing 1/30 s production-step cap. Report the two timing levels separately. [Launcher](AUTOMATED_LOCAL_TESTING.md) · [Benchmark procedure](GEODESIC_PERFORMANCE_BENCHMARKS.md)

### Correctness results

| Launcher run | Total | Passed | Failed | Skipped | Explicit unselected | Wall time |
|---|---:|---:|---:|---:|---:|---:|
| [Focused EditMode](../work/LocalTesting/20261204-111300-EditMode-a012f373/summary.json) | 145 | 145 | 0 | 0 | 0 | 23.51 s |
| [Focused PlayMode](../work/LocalTesting/20261204-111335-PlayMode-3d024334/summary.json) | 16 | 16 | 0 | 0 | 0 | 16.60 s |
| [Ordinary EditMode](../work/LocalTesting/20261204-111406-EditMode-b27e8509/summary.json) | 915 | 901 | 1 | 8 | 5 | 147.64 s |
| [Ordinary PlayMode](../work/LocalTesting/20261204-111641-PlayMode-60a4004d/summary.json) | 87 | 68 | 0 | 1 | 18 | 20.24 s |

The only regression-suite failure was the previously documented `GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius`, **Expected: True / But was: False**. Focused EditMode confirmed bitwise state equality over zero, tiny and variable dt, all three movement histories, moving energy limits, coastline and depth rejections, crossings, layers, vent observation, both locomotion types and steering modes, and the callback's ordered reads and writes. The fixture asserts positive optimized work and exceptional fallback. It also confirms reference-only execution when the selected optimized mode meets an Editor callback. The mixed replay verified downstream reaction, swap-back, birth, ordered deaths and shared RNG continuation. The published-pose predation case captured active prey from its updated position. Existing policy and sampler fixtures cover local readiness decisions, noise/deadband behavior and source resource values. Focused PlayMode confirmed the experiment axis and the pinned settings.

The first focused invocation exited before running tests because the sandboxed Editor could not connect to the Unity Licensing Client (exit 199). The same launcher succeeded with local license service access. This required no source correction. [Initial launch summary](../work/LocalTesting/20261204-111011-EditMode-4297d7b7/summary.json)

### Headless workload qualification

Both campaigns completed and qualified. The captures used Unity 6000.3.29f1 Editor PlayMode, Mono, Ryzen 7 5700X, Null graphics, simulation subdivision 6, render subdivision 7 and request 10×. Launcher metadata records the working tree at `f737ba23b58537f1f3e6f06a54ff0cd3b0688984` with local changes. Companion configurations verified the production stack, the selected active mode, chemotaxis enabled and Hydrogen → Fermentation **0.02**. Each pair preserved its startup file and source profile and cleaned up both worlds successfully.

All four matched windows span **99.666674–499.666693 simulated seconds**, with **12,000 steps** at **1/30 s** and 1,200 Unity frames per capture. Mean population was **9,999.995**, all hydrogenotrophs, including **3,630 amoeboid**, **4,425 flagellated**, **1,945 passive** and zero anchored. Active share was **80.55%**. The table shows matching counts per capture across both pairs.

| Work | Count per capture |
|---|---:|
| Active organism-step exposures | 96,661,321 |
| Active integration substeps | 32,219,968 |
| Due senses / habitat observations | 9,719,831 / 9,727,804 |
| Boundary searches / neighbor evaluations | 32,418,822 / 194,512,448 |
| Cell crossings / depth rejections | 198,854 / 6,131 |
| Vertical trial starts / arrivals | 7,352 / 3,234 |
| Births / deaths | 5,087 / 5,087 |
| Horizontal due inputs / processed inputs | 7,780,022 / 7,780,022 |
| Actual Burst Parallel horizontal batches | 4,000 |
| Ocean transport / chemistry ticks | 80 / 80 |
| Chemistry candidates and nodes processed | 8,063,280 each |
| Thermal integration | 400 simulated s |

Both profiles ended at ocean transport tick 99 and 498 integrated thermal seconds. Detailed also matched **119,999,958** lifecycle thermal evaluations. The matched counters demonstrate equal recorded workload. State and RNG equivalence at fixed inputs comes from the parity fixtures. There was zero unexpected horizontal fallback, zero unprocessed horizontal work and zero active callback or exceptional fallback in the matched benchmark windows. The Reference and Optimized modes each recorded **32,219,968 slots on their selected path**, with zero slots recorded on the other path. Detailed counted **32,219,968 single-substep slots**, zero multi- or zero-substep slots and zero entry repairs. The fixture separately exercised those exceptions.

### Measured CPU, throughput and resource costs

| Matched-window metric | Basic reference → optimized | Detailed reference → optimized |
|---|---:|---:|
| Inclusive active CPU ms/step | 4.166276 → 4.095303 (**−1.70%**) | 4.138255 → 4.129304 (**−0.22%**) |
| Active CPU ms/simulated s | 124.988 → 122.859 | 124.148 → 123.879 |
| Active CPU µs/active organism-step | 0.51722 → 0.50841 | 0.51374 → 0.51263 |
| Active CPU µs/integration substep, inclusive | 1.55169 → 1.52525 | 1.54125 → 1.53792 |
| Total CPU ms/step | 10.516063 → 10.446563 (**−0.66%**) | 10.427575 → 10.424050 (**−0.03%**) |
| Total CPU ms/simulated s | 315.482 → 313.397 | 312.827 → 312.722 |
| Actual simulated seconds/wall-clock second | 3.154 → 3.174 | 3.181 → 3.181 |
| GC bytes/sampled frame (10 steps) | 7,089.67 → 7,091.19 | 7,087.07 → 7,089.41 |
| Wall time for whole launcher campaign | 325.73 s | 324.82 s |

Reference/candidate capture durations including startup were **157.73 / 151.52 s** Basic and **156.48 / 151.56 s** Detailed. Launch totals also include startup and cleanup overhead outside capture timing. Both benchmark entry points passed one explicit test each. GC changes were about **+0.15** and **+0.23 B per step**, respectively, relative to a whole-frame recorder. This screen establishes no material allocation effect. Existing passive staging, managed slot map and native world mirror stayed at **393,216**, **16,384** and **1,556,556 bytes** in both pairs. Active adds no scratch storage. The throughput metric describes the fixed-step Null-device run. Historical rendered timings remain a separate series.

- Basic evidence. [Compact summary](../work/LocalTesting/20261204-111710-Headless-RunP3a_C10000_Basic-beab10da/summary.json) · [Paired comparisons](../work/LocalTesting/20261204-111710-Headless-RunP3a_C10000_Basic-beab10da/campaigns/Headless_676f2e95/paired-comparisons.csv) · [Raw campaign directory](../work/LocalTesting/20261204-111710-Headless-RunP3a_C10000_Basic-beab10da/campaigns/Headless_676f2e95)
- Detailed evidence. [Compact summary](../work/LocalTesting/20261204-112255-Headless-RunP3a_C10000_Detailed-5bf83e73/summary.json) · [Paired comparisons](../work/LocalTesting/20261204-112255-Headless-RunP3a_C10000_Detailed-5bf83e73/campaigns/Headless_1b381ad2/paired-comparisons.csv) · [Raw campaign directory](../work/LocalTesting/20261204-112255-Headless-RunP3a_C10000_Detailed-5bf83e73/campaigns/Headless_1b381ad2)

### Detailed active movement attribution

| CPU ms/step | Reference | Optimized | Timing basis |
|---|---:|---:|---|
| Inclusive active movement | 4.138255 | 4.129304 | Direct parent |
| Sensing | 0.928678 | 0.930771 | Direct child |
| Vertical preparation and advance | 0.419028 | 0.418890 | Direct child |
| Parent minus the two direct children | 2.790549 | 2.779643 | Direct residual |
| Integration, including energy and effort | 1.285288 | 1.281636 | Sampled, 504,531 invocations each |
| Initial habitat check and spatial mapping | 0.420458 | 0.423226 | Sampled, 1,009,062 invocations each |
| Entry validation and repair | 0.594655 | 0.588150 | Sampled, 504,531 invocations each |
| World pose publication | 0.567871 | 0.569281 | Sampled, 504,531 invocations each |

The sampled habitat check overlaps Entry and Mapping. All sampled estimates carry profiler and extrapolation effects. Integration remains the largest sampled child. Entry decreased by about **0.0065 ms/step** in the Detailed pair. Basic active cost decreased by about **0.0710 ms/step**, of which about **0.0233 ms/step** also appears in the differently timed direct sensing and vertical scopes. Those functions were unchanged and their work counts matched. Timings of unchanged lifecycle/reaction regions also varied slightly. The recording levels use different marker sets, and a single pair per level cannot isolate observer cost from run-to-run variation or establish repeatability. Interpret Basic as the screen and Detailed as attribution.

## Assessment and next decision

**Correct, with a small screening result below the level that justifies formal acceptance.** Both timing levels show a small reduction. The Basic **1.70%** gain falls below the requested 3% guideline, and the Detailed whole-step change is effectively flat. Keep **Reference Managed** as the default. The current attribution supplies no evidence for another readily removable managed region at the size needed for P3's **15%** target.

For a future native screen, the Detailed optimized parent is **4.129 ms/step**. Replacing the complete sampled integration scope at hypothetical **2×** would recover **0.641 ms/step** before overhead. The 15% gate requires **0.619 ms/step**, leaving at most **0.021 ms/step** for all preparation, staging, dispatch and application, about **8 ns/eligible slot** at the observed due cadence and batch size. At **3×** the generous overhead ceiling is **0.235 ms/step**. Both ceilings overstate the replaceable kernel because the measurement includes managed energy and effort. Adding the entire Mapping estimate raises the generous **2×** ceiling to **0.233 ms/step**. That proxy still contains the original managed habitat check, and depth shells, reflection and result publication would increase staging cost. There is no measured end-to-end native margin. The one-substep counts justify the boundary as a possible design, subject to eligibility and fallback in other workloads. [Phase A overhead model](GeodesicActiveMovementFeasibility.md#performance-and-overhead-feasibility)

**Recommendation:** defer further active movement work. Keep P3a available as an opt-in comparison and consider P3b lifecycle optimization as the next separately approved investigation. Lifecycle accounts for **12.017 ms/step**, about **51.5%**, in the production D2 33000 rendered baseline. Formal P3a acceptance, native work and P3b implementation remain open decisions.

## Changed files

- Runtime and configuration. [Active locomotion](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.Locomotion.cs) · [Replicator manager](../Assets/Scripts/Biology/Replicators/ReplicatorManager.cs) · [Startup controller](../Assets/Scripts/Core/Startup/SimulationStartupController.cs) · [Startup benchmark](../Assets/Scripts/Core/Startup/SimulationStartupController.Benchmark.cs) · [Startup profile controls](../Assets/Scripts/Core/Startup/SimulationStartupController.Profiles.cs) · [Startup tabs](../Assets/Scripts/Core/Startup/SimulationStartupController.Tabs.cs) · [Startup profile schema](../Assets/Scripts/Core/Startup/SimulationStartupProfiles.cs)
- Recorder and tests. [Markers](../Assets/Scripts/Debugging/GeodesicPerformanceMarkers.cs) · [Recorder](../Assets/Scripts/Debugging/SimulationPerformanceAnalyzer.cs) · [Movement and lifecycle parity](../Assets/Tests/EditMode/GeodesicHydrogenotrophyIntegrationTests.cs) · [Predation](../Assets/Tests/EditMode/GeodesicPredationTests.cs) · [Profile tests](../Assets/Tests/EditMode/SimulationStartupProfilesTests.cs) · [Benchmark tests](../Assets/Tests/PlayMode/GeodesicPerformanceBenchmarkTests.cs) · [Benchmark settings](../Assets/Tests/PlayMode/GeodesicBenchmarkSettings.cs) · [Benchmark measurements](../Assets/Tests/PlayMode/GeodesicBenchmarkMeasurements.cs) · [Campaign report](../Assets/Tests/PlayMode/GeodesicBenchmarkReport.cs) · [Recorder and isolation tests](../Assets/Tests/PlayMode/SimulationPerformanceRecorderTests.cs)
- Launcher and documentation. [Test launcher](../Tools/Testing/Run-SimulaVitTests.ps1) · [Compact results module](../Tools/Testing/SimulaVitResults.psm1) · this report · [Phase A feasibility](GeodesicActiveMovementFeasibility.md) · [Performance roadmap](GEODESIC_PERFORMANCE_ROADMAP.md) · [Benchmark guide](GEODESIC_PERFORMANCE_BENCHMARKS.md) · [Startup guide](StartupSetupTabs.md) · [Automated local testing](AUTOMATED_LOCAL_TESTING.md)

## Limits carried forward

P2 multi-seed ecology and long active/passive boundary replay coverage remain open. Historical D2 33000 and C10000 allocation results and the historical radial/pose reference cost difference remain unresolved. The river visible-grade audit failure and ComputeBuffer shutdown warning remain tracked. Exact headless/rendered end-state and RNG parity is unestablished. Headless mixed-population qualification and rendered gameplay performance are outside this screen. P3b lifecycle optimization remains a high-priority subsequent candidate.
