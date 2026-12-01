# P1b Phase B1: Managed thermal lifecycle experiment

P1b is **implemented, user-tested, provisionally accepted and promoted to production default by explicit user decision**. **Optimized Managed** is the production default, and **Reference Managed** remains selectable for diagnosis and comparison. The Ryzen 7 5700X Optimized Managed captures form the provisional active software baseline for P2. The user-run results cover the implementation before this default change. The new default and profile handling have had static source review. [Phase A audit](GeodesicLifecycleThermalFeasibility.md) · [Active baseline](GEODESIC_PERFORMANCE_BENCHMARKS.md#active-simulation-baseline)

## Implementation and parity

`GeodesicBiologyRuntime.RunLifecycle` still visits the original packed prefix in reverse. It removes captured prey before the thermal read. The ordinary visit samples its temperature after advancing age and visual division state. Within the existing `ThermalExposureAndEligibility` scope, Reference Managed uses the original three calls and original packed writes. Optimized Managed calls `GeodesicBiologyTemperaturePolicy.EvaluateLifecycle` with the sampled temperature, individual traits and old timers. The value result contains performance, readiness, the next exposure values and the proposed exposure death. The same slot receives the result before the existing maintenance debit. An invalid exposure update leaves the packed timers untouched.

The optimized call loads each trait once and shares the finite and ordered-band checks. `LifecycleSettings` prepares the two clamped settings, enabled-timer checks, positive-duration check, and the same `Mathf.Max(0f, recoveryRate) * dt` once per pass. Settings are a runtime-owned value supplied by `Step`. The optimized scope checks the settings version at the original observation point. If a callback reenters `Step` and replaces the configuration, the current pass prepares the live values again using its original `dt`. The evaluator keeps its scratch in local values. The only packed writes are performed by the lifecycle caller.

Both paths use the same inclusive optimum, divide-based shoulders, positive-only dormancy floor, finite readiness check, and strict stress edges. Disabled damage clears timers even for invalid inputs. With damage enabled, invalid traits or nonpositive duration leave timers alone while performance and readiness can still be evaluated for valid thermal traits. A positive infinite duration still follows the reference exposure rule. The formulas retain the same `Mathf` clamps, operation order and cold-before-heat cause preference. Old age, starvation, carbon recycling, reproduction admission and RNG retain their original positions in the pass. Daughters still sample their separated position and mutated traits when created. Sampling, movement, reactions, predation and their caches stay on their existing paths. [Temperature policy](../Assets/Scripts/Biology/Replicators/GeodesicBiologyTemperaturePolicy.cs) · [Lifecycle](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs)

The expected source of savings is fewer repeated reads, checks and scalar operations. Managed dispatch and a settings version check also have a cost. The implementation uses local values and the original traversal. The user measured the combined lifecycle effect in the captures below. Maintenance and growth-gate preparation, reaction result reuse, and movement optimizations were left for separate comparisons.

## Selection and recording

Open **New Game → Advanced → Performance recording → Lifecycle thermal execution** in a Geodesic setup. The selector is available with recording off. Fresh sessions and **Reset Advanced to Defaults** select **Optimized Managed** execution, **Optimized** sampling, and Detailed profiling off. The sampling control remains independent. Named profiles can round-trip either explicit execution mode when experiments are included at save and applied at load. With opt-in off, a profile that has saved experiments leaves the session choices in effect. A profile without experiments restores all three defaults. Applying older experiment metadata with a missing, null, or empty execution field uses Optimized Managed while retaining its saved sampling and profiling settings. An unrecognized nonempty execution value or invalid runtime enum resolves to Reference Managed. Ordinary last-used configuration omits session experiment values and profile schema version 1 is retained.

| Added field | Meaning and aggregation |
| --- | --- |
| CSV `lifecycle_thermal_execution_mode` | Effective runtime mode, `ReferenceManaged` or `OptimizedManaged`, as text on each Basic or Detailed row. `n/a` without a Geodesic biology runtime. |
| CSV `lifecycle_thermal_evaluated` | Exact integer count of ordinary thermal lifecycle visits in the recorder window. Counts invalid-temperature visits and excludes captured-prey skips and one-off daughter/founder reads. Available in Detailed Geodesic captures. |
| CSV `lifecycle_thermal_captured_prey_bypassed` | Exact integer count of captured-prey removals that bypassed ordinary thermal work in the same window. Available in Detailed Geodesic captures. |
| JSON `experimentSettings.lifecycleThermalExecutionMode` | Effective mode at the start of the companion capture, taken from the initialized runtime. Uses the same text values as CSV. |

The two count columns contain `n/a` in Basic or without Geodesic biology. Their totals come from the original loop count and the existing prey bypass. Sum counts across selected windows or divide by executed steps for visits per step. The sampled timing still measures the evaluation **and** its packed writes, at the established deterministic stride of 64 in Detailed. Temperature sampling has its own scope, and both timings are children of the inclusive lifecycle. The exposure estimate cannot isolate the arithmetic replaceable by a native kernel. A later fixed-input, opt-in comparison can time that arithmetic and staging independently if the Basic results justify it. [Recorder](../Assets/Scripts/Debugging/SimulationPerformanceAnalyzer.cs) · [Timing conventions](GEODESIC_PERFORMANCE_BENCHMARKS.md#reading-attribution)

## User-run correctness verification

In Unity's Test Runner, run the **EditMode** fixtures `GeodesicLifecycleThermalExecutionTests`, `GeodesicHydrogenotrophyIntegrationTests`, `GeodesicPredationTests` and `SimulationStartupProfilesTests`, then the **PlayMode** fixture `SimulationPerformanceRecorderTests`. Save the test results. The added source covers finite float bits, nonfinite classification, all eight metabolism ranges, inherited traits, thresholds, exposure sequences, reentrant settings, movement and vent/cache reads, death precedence and ordered birth, swap-back, predation, conserved resource transfers, profile defaults and CSV/JSON parity. Run the focused fixtures independently of the known river visible-grade failure.

For a manual UI check, start with recording off and confirm both selectors are available in Geodesic setup. Change the three controls and invoke **Reset Advanced to Defaults**. Before timing, start a recorded run in each execution mode and confirm the expected CSV mode and matching companion JSON field. Ensure the JSON retains the intended seed, source profile, thermal sampling choice and biological parameters.

## User-run results and promotion

The results below are for the user-tested B1 implementation before promotion. The current task updated the default and profile test source. Runtime verification of those changes remains pending.

| Full EditMode suite | Total | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: | ---: |
| Before P1b | 824 | 814 | 1 | 9 |
| After P1b | 845 | 835 | 1 | 9 |

| Targeted fixture | Passed |
| --- | ---: |
| `GeodesicLifecycleThermalExecutionTests` | 12/12 |
| `GeodesicHydrogenotrophyIntegrationTests` | 21/21 |
| `GeodesicPredationTests` | 12/12 |
| `SimulationStartupProfilesTests` | 26/26 |
| `SimulationPerformanceRecorderTests`, Editor | 6/6 |
| `SimulationPerformanceRecorderTests`, Windows Player | 6/6 |

The local PlayMode `TestResults.xml` records a 6/6 recorder result. The full-suite and other targeted counts are user-reported. The existing failure is `GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius`. The previously observed ComputeBuffer shutdown warning remains, and its source is unresolved.

The user approved promotion based on successful parity fixtures, consistent lifecycle CPU reductions, the small managed change, and the absence of a demonstrated material end-to-end regression. A10000 sampled exposure cost fell 8.81% (9.80% in the later window), and Basic whole-simulation cost fell 2.14% across the selected full windows or 1.87% in the closer age match. The provisional targets were approximately reached. Formal repeated-run acceptance remains incomplete. There was one pair per configuration, GC varied across captures, no full matched late D2 window was available, and the replaceable arithmetic was not isolated from packed writes. [Full measurements and capture provenance](GEODESIC_PERFORMANCE_BENCHMARKS.md#active-simulation-baseline)

Thermal Burst and parallel Jobs are deferred. The measured managed gains and anticipated staging costs make passive movement the higher-priority candidate for the first native execution experiment. Thermal native execution has no implementation or benchmark result. P2 is the next active phase. [P2 acceptance gates](GEODESIC_PERFORMANCE_ROADMAP.md#phases-and-decision-gates)

## User-run benchmarks

Use the existing profiles on the Ryzen 7 5700X. In **New Game → Profiles**, turn off **Save last-used configuration automatically** and **Apply saved session-only experiment settings on Load**. Load the same named profile before each fresh run. Under **Advanced → Performance recording**, enable recording, CSV and timestamped filenames, keep periodic Console summaries off, use the same 5–10 real-second reporting interval, set **Lifecycle thermal sampling → Optimized** and choose the execution mode for the run. Leave Detailed off for Basic. In both worlds retain seed 283, camera, resolution, rendering and diagnostics settings, including a chemistry telemetry interval of 0. Preserve the existing biological settings including Hydrogen → Fermentation **0.02**. Select **Start Paused**, then set the requested speed from the runtime selector at the same warm-up or simulated-age boundary. [Common setup and matched-window rules](GEODESIC_PERFORMANCE_BENCHMARKS.md#common-reference-setup)

| Order | Saved case | Requested speed | Execution |
| ---: | --- | ---: | --- |
| 1 | A10000 Basic | 10× | Reference Managed |
| 2 | A10000 Basic | 10× | Optimized Managed |
| 3 | A1000 Basic | 10× | Reference Managed |
| 4 | A1000 Basic | 10× | Optimized Managed |

At A10000 target comparable post-founder rows around **40–350 simulated seconds**. At A1000 match windows by simulated age and workload and explicitly compare CPU ms per simulated second alongside CPU ms/step, because frame timing also changes adaptive `dt`. If screening is promising or inconclusive, repeat the A10000 pair with Detailed enabled in both. After screening, load **D2 30000 Mixed** (33,000 cap) and make a fresh Basic pair at **1×** in the 33,000-organism band. Compare early (~56–338 simulated seconds) and mature (~895–988 simulated seconds) windows separately when comparable. Use the earlier Detailed stress capture for attribution context.

Return to the main menu to flush each CSV and retain its `.config.json`. Search the Console for `[SimulationPerformanceAnalyzer] CSV:` to locate it and `[StartupLifecycle] Simulation started.` to identify startup completion. With optional periodic summaries enabled in a separate diagnostic capture, search for `lifecycle_thermal_execution_mode=`. Compare CPU ms/step and ms/simulated second, achieved speed, FPS, mean and P95 frame time, average step duration and count, inclusive lifecycle and sampled exposure time where available, population mix and turnover, work counters and GC bytes. Report selected windows and use the established weighted aggregation. Keep diagnostic-only runs separate. [Window selection and aggregation](GEODESIC_PERFORMANCE_BENCHMARKS.md#capture-matrix-and-comparable-windows)

The original formal acceptance criteria remain three matched pairs for the relevant cases, exact parity, approximately **10% or greater** reduction in the sampled thermal stage at 10,000, and at least **2%** Basic whole-simulation improvement in a loaded case. Gains must exceed observed variability, with no meaningful A1000 regression or stress throughput/tail regression and no additional steady-state allocations.
