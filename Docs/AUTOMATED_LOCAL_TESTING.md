# Automated local testing

Run the launcher from PowerShell 7 on Windows. The project pins Unity **6000.3.29f1** and Test Framework **1.6.0**. The launcher reads `ProjectVersion.txt`, checks the Unity Hub installation and accepts `-UnityEditor 'C:\path\to\Unity.exe'` or `SIMULAVIT_UNITY_EDITOR` for custom locations. Windows Player runs require the matching Windows Standalone module. Save your work and close any Editor using this project before launching.

## Commands

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite EditMode
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite PlayMode
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite PlayMode -Filter GeodesicPassiveBurstParityTests
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite WindowsPlayer -Filter GeodesicPassiveBurstParityTests
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunSmokeBenchmark -Environment Headless -TimeoutSeconds 1500
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP2b_A10000_Basic -Environment Headless
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP3a_C10000_Basic -Environment Headless
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP3a_C10000_Detailed -Environment Headless
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP2b_A10000_Basic -Environment Rendered
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP2b_A10000_Basic -Environment Rendered -UseWindowsPlayer
.\Tools\Testing\Run-SimulaVitTests.ps1 -Results 'work\LocalTesting\<run>'
.\Tools\Testing\Test-SimulaVitResults.ps1
```

`-Results` also accepts an NUnit XML or the actual campaign directory, including historical campaigns. It reads the stored artifacts without launching Unity. The parser self-check writes small fixtures under the ignored results root.

EditMode runs use `-batchmode -nographics`. Ordinary PlayMode keeps a graphics device for rendering-dependent fixtures. Editor PlayMode accepts `-NullGraphics` for explicitly selected compatible correctness and fixed-work fixtures. Windows Player uses Unity Test Framework's `StandaloneWindows64` target and collects its test results. Leave the graphics window running and undisturbed for a rendered comparison. [Unity Editor command-line options](https://docs.unity.com/en-us/engine/6000.3/manual/unity-editor/command-line-arguments/editor)

Unfiltered suites select the test platform. An assembly-name filter can opt into explicit tests in Test Framework 1.6. The benchmark launcher instead sends a single anchored full-method filter, for example `^GeodesicPerformanceBenchmarkTests\.RunP2b_A10000_Basic$`. This exact leaf matches the explicit test in the installed framework. A fixture-level filter does not provide the same selection. The launcher omits `-quit` so the Test Framework owns exit and result writing.

## Measurement environments

| Environment | Simulation timing | Use |
| --- | --- | --- |
| Rendered (default) | Frame delta capped by the ordinary scheduler and grouped by the requested multiplier | Gameplay FPS, frame-time tails, rendered simulation throughput, rendering synchronization and responsiveness |
| Headless | 1/30 simulated second per production step, with the workload's requested steps per Unity frame | CPU cost per step, per simulated second and per recorded work unit |

The scene, camera pose, presentation and frame-dependent validity checks continue in rendered mode. The local rendered launcher also verifies actual camera rendering during capture. On the validation machine the batch Editor initialized graphics but failed the camera-rendering check. Use `-UseWindowsPlayer` there for the automated rendered workflow, or **Run Selected** in the interactive Editor for the Editor baseline. Record Editor and Player results as distinct contexts.

Headless mode requires Unity's `Null` graphics device. It disables the camera, orbit controls, agent draw submissions, music and simulation HUD. It also disables the scene's ocean tint presenters, vent VFX visibility updates, underwater camera effects, speed display and cell inspection after world initialization. Terrain, collider and river generation share data with physical geometry and caches. The runner retains their normal initialization, as well as ocean-layer construction, vent sources, thermal fields, sun motion and the usual generation and cleanup paths. Some presentation objects and CPU meshes are still composed during startup. The scene's GPU camera pipeline and agent draw calls are bypassed. The benchmark does not change Geodesic RNG streams, biology or the accepted execution modes.

## Final production baselines

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunFinalD2 -Environment Rendered -UseWindowsPlayer -TimeoutSeconds 1600
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunFinalFast -Environment Headless -TimeoutSeconds 600
```

Both entries remain explicit and produce one capture with zero pairs. For interactive graphical **Editor PlayMode**, select `GeodesicPerformanceBenchmarkTests.RunFinalD2` and click **Run Selected**. Keep the Game View visible at a fixed size, the application focused and Deep Profiling off. The test checks the graphics device, instancing, camera rendering, submission and stable environment. The graphical Windows test Player uses Direct3D 11 and 1024×768. The Editor records its actual device and Game View size. Keep Editor and Player results in separate contexts. [Workload and aggregation rules](GEODESIC_PERFORMANCE_BENCHMARKS.md#final-production-baselines)

Use the unfiltered `EditMode` and `PlayMode` commands for ordinary regression. Explicit cases remain listed in NUnit XML as unselected. The [final verification report](GEODESIC_PERFORMANCE_INTEGRATION_READINESS.md) records the current full-suite results and expected river failure signature.

## Geodesic scheduler activation

Run `./Research/P2-Scheduling/reproduce.ps1 -Stage ActivationNull` and `-Stage ActivationPlayer` for the default startup and rollback smoke. The tests cover the supported owner and legacy clock/solar restore paths. Run each context separately. [Commands and evidence](../Research/P2-Scheduling/README.md)

## Comparable work

The normal scheduler changes both authoritative delta and the simulated time separating environmental updates when frame timing changes. Headless mode selects the ordinary step cap as an explicit timestep. `ReplicatorManager.Update` invokes the production pipeline once each Unity frame, with the selected multiplier's steps in the same order. Unity continues running its regular component updates. Resource transport and surface temperature use their usual absolute-clock cursors, tick intervals and backlog rules. The production pipeline owns founder scheduling, movement accumulators and biology ordering. The recorder measures elapsed wall time independently of these steps.

Headless windows use 150 complete Unity frames, or 30 for smoke. The default headless screen requires the existing 40 simulated second and five wall-clock second warm-up, an end age of at least 350 simulated seconds, three complete windows and 20 measured real seconds. It keeps two additional alignment windows. The comparison reuses the established age and ecology qualification and also checks matching fixed-step spans, population, movement, lifecycle, chemistry and observed environmental publication counters available at the selected recording level. A completed pair can still be inconclusive. Use a qualified pair for the relative effect and retain both matched age ranges. The smoke uses the existing short startup and timing rules to verify real work, CSVs and cleanup. Formal acceptance retains the 60-second minimum and existing repeated-pair and workload guard rules.

Use the existing named profiles in `Application.persistentDataPath/StartupProfiles` and the existing optional `BenchmarkResults/benchmark-settings.json`. Benchmark startup applies a cloned configuration, reads the source profile and last-used file for preservation checks, and writes session evidence to the run directory. `RunP2b_A10000_Basic` uses `A_10000_Basic` by default, seed 283, Burst Parallel horizontal execution, Optimized thermal sampling, Optimized Managed lifecycle thermal execution, native minimum zero and batch size 64. Verify settings overrides before comparing against historical workloads. Keep the 0.02 Hydrogen → Fermentation setting. [Profile and campaign settings](GEODESIC_PERFORMANCE_BENCHMARKS.md#benchmark-profile-migration)

## Results and interruption

Each launch uses a unique `work/LocalTesting/<run>` directory in the real checkout. `launch.json` records the Editor, Git HEAD and dirty state, exact arguments, exit code and elapsed wall time. `test-results.xml` and `unity.log` preserve raw results. The launcher routes Fermentation Audit correctness reports under that run directory. Windows Player runs request `player-logs` and use a run-local build path. The Windows transport in the validation run wrote its Player log only under `Application.persistentDataPath`. A copy identified by the campaign ID is included with the evidence below. `summary.json` reports the test counts, individual failure messages and known-issue matches. In a benchmark run, `campaigns/<id>` contains the manifest, original and resolved profiles, raw CSVs and companion configurations, per-capture summaries, the established `paired-comparisons.csv` and `campaign-summary.md`.

Read `summary.json` first. Compare CPU per step and per simulated second, the age windows, work counts, modes, fallbacks and cleanup. The `candidate_change_percent` column uses negative values for reductions. Headless throughput describes that workload's clock advance per wall-clock second. Use rendered evidence for gameplay frame-time and throughput claims. Allocation samples and retained native capacity are available where recorded. Basic captures lack several Detailed counters. A single screen leaves formal optimization acceptance pending.

`-TimeoutSeconds` bounds the Unity process, including compilation and any Player build. Per-capture limits in the campaign settings also apply. Press Ctrl+C to cancel. The launcher attempts to stop only its own Unity process tree on cancellation or timeout. A forced stop can leave incomplete XML or a `running` manifest. The launcher preserves flushed artifacts and performs no automatic retries. Exit `0` indicates a passing run, `2` a correctness failure, `124` a timeout, and `1` an incomplete or other unsuccessful run. A normal process exit only counts as benchmark execution success when a fresh XML and the expected completed campaign and cleanup are present.

## Local validation · 2026-12-04

| Stage | Wall time | Outcome and evidence |
| --- | ---: | --- |
| EditMode | 150.57 s | 909 total, 895 passed, 1 failed, 8 skipped, 5 explicit and unselected. The failure was `GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius` with `Expected: True` and `But was: False`. [Reprocessed summary](../work/LocalTesting/20261204-101911-EditMode-0f63f960/summary.reprocessed.json) |
| PlayMode | 21.15 s | 84 total, 67 passed, 1 skipped, 16 explicit and unselected. [Reprocessed summary](../work/LocalTesting/20261204-102234-PlayMode-150aa114/summary.reprocessed.json) |
| Headless A1000 smoke | 27.57 s attempt, 41.44 s completed | The first attempt exceeded Unity's usable Windows file path length. Shortening campaign directory names resolved it. Both completed captures ran 1,800 matched steps at 1/30 s and processed 599,999 horizontal inputs each. The native capture recorded 600 Burst Parallel batches. [Completed summary](../work/LocalTesting/20261204-102415-Headless-RunSmokeBenchmark-69fcf68a/summary.json) · [Initial attempt](../work/LocalTesting/20261204-102317-Headless-RunSmokeBenchmark-fc769f44/summary.json) |
| Headless P2b A10000 Basic | 245.64 s | Both captures completed and qualified with matching work. [Summary](../work/LocalTesting/20261204-102520-Headless-RunP2b_A10000_Basic-c58d919f/summary.json) · [Paired CSV](../work/LocalTesting/20261204-102520-Headless-RunP2b_A10000_Basic-c58d919f/campaigns/Headless_b917f16a/paired-comparisons.csv) |
| Rendered P2b A10000 Basic | 33.35 s Editor attempt, 354.55 s completed Player run | The batch Editor camera check failed before measurement. The graphical Windows test Player completed both captures and qualified the pair. Wall time includes the Player build and both captures. [Player summary](../work/LocalTesting/20261204-103020-Rendered-RunP2b_A10000_Basic-37c048f9/summary.json) · [Paired CSV](../work/LocalTesting/20261204-103020-Rendered-RunP2b_A10000_Basic-37c048f9/campaigns/Rendered_7b4d7978/paired-comparisons.csv) · [Player log](../work/LocalTesting/20261204-103020-Rendered-RunP2b_A10000_Basic-37c048f9/rendered-Player.log) · [Editor attempt](../work/LocalTesting/20261204-102934-Rendered-RunP2b_A10000_Basic-cde76fa9/summary.json) |

The parser was corrected for Unity's `Failed(Child)` and `Skipped:Ignored` root outcomes. Reprocessing the original XML recovered the complete reports without rerunning either suite. The EditMode run generated a new Fermentation Audit timing sample. The sample was archived with the run and the tracked prior sample was restored.

| P2b matched-window metric | Headless Editor | Rendered Windows Player |
| --- | ---: | ---: |
| Radial/pose CPU savings | **46.06%** | **46.11%** |
| Total passive movement CPU savings | 33.23% | 33.55% |
| Whole-step CPU savings | **8.97%** | **7.27%** |
| CPU ms per simulated second, reference → optimized | 231.84 → 211.04 | 256.15 → 237.53 |
| Actual simulated seconds per wall-clock second | 4.27 → 4.69 | 3.58 → 3.84 |
| GC bytes per sampled frame | 7,926 → 7,915 | 26,687 → 26,244 |
| Simulated age range, reference / optimized | 49.67–499.67 / 49.67–499.67 | 69.67–394.67 / 54.34–383.01 |

Both pairs used Unity 6000.3.29f1, Mono, 15 job workers, seed 283, subdivision 6 simulation and 7 rendering, and the same A10000 settings at a requested 10×. Both sides used Burst Parallel horizontal execution, batch size 64, native minimum zero, Optimized thermal sampling and Optimized Managed lifecycle thermal execution. `ReferenceManaged` and `OptimizedManaged` radial/pose selection was verified in the capture configuration and recorder rows.

Headless measured 13,500 authoritative steps, 4,500 actual Burst Parallel batches, and 44,999,986 due and processed horizontal inputs per capture. The two captures also matched 6,028 births and deaths each, 90 ocean transport ticks, 90 chemistry ticks and 450 simulated seconds of 2-second thermal updates. Both ended the matched range at transport tick 99 and 498 integrated thermal seconds. These observations verify continued environment publications under the normal Unity update loop. The comparison establishes equality of the recorded work counters for this workload. Exact end-state and RNG parity across rendering environments remain unmeasured by these screens.

The rendered Player used Direct3D 11 at 1024×768. Its capped adaptive schedule averaged about 1/30 simulated second per step. The qualified windows contained 9,750 and 9,860 steps, 32,499,994 and 32,869,994 due horizontal inputs, and 65 and 66 chemistry ticks. It recorded 10.75 → 11.52 FPS. The highest window frame-time P95 decreased from 139.40 to 129.96 ms. Age and ecology met the rendered qualification even though the work totals differed. Retained horizontal staging, slot-map and world-mirror byte counts stayed identical within both pairs. The small GC differences are single-pair observations.

All six completed captures confirmed world cleanup and unchanged startup files. The P2b pairs had zero horizontal fallbacks and zero unprocessed inputs. Headless logged Unity's expected Null-device video-decoding notice and had no graphics exceptions. The Windows Player emitted the known `ComputeBuffer` disposal warning after the campaign reported completion. World and passive-movement cleanup completed through their normal paths. Graphics shutdown still carries that warning.

The headless and rendered pairs agree on the optimization direction and radial/pose effect. They support a headless CPU screen for this workload. The adaptive rendered windows, standalone Player context, and single-pair sampling limit absolute comparisons and allocation conclusions. The full formal campaign and acceptance gates remain separate.

## Verification discipline

Use a single launcher invocation per authorized stage. Let the script wait, collect evidence, and summarize the run. When using Codex, check the session sparingly and read logs only when the compact summary identifies an issue. Keep CPU-intensive work off the machine during capture. Record local wall time independently of AI usage. The [repository policy](../AGENTS.md#local-testing-policy) governs permissions for correctness, focused screens, formal campaigns and bounded reruns.

For P3a, start with focused exact parity. The two C10000 commands each run one pair using the accepted production stack. Check Basic workload qualification before interpreting savings or proceeding to Detailed. The P3a compact summary includes actual path counts, work-normalized active costs and Detailed sample counts. Use the rendered workflow for gameplay and formal milestones. Keep the environment and timestep policy attached to timing evidence. [P3a screening and qualification](GeodesicActiveManagedExperiment.md#verification-and-screening)

The December 4 C10000 Basic and Detailed pairs established matching fixed-step headless work for this active-heavy profile. Both captured actual optimized active work and completed cleanup. The later P3b profiles below extend the workload evidence to early mixed D2. Exact headless/rendered state equivalence remains open. [C10000 matched workload and timings](GeodesicActiveManagedExperiment.md#headless-workload-qualification)

## P6a rendered visual synchronization

### Manual graphical Editor PlayMode

Open the Unity Test Runner, select **PlayMode**, select one of the four explicit P6a methods listed below under `GeodesicPerformanceBenchmarkTests`, and click **Run Selected**. Keep the Game View visible at a fixed size for the entire capture, with Deep Profiling disabled. P6a requires an interactive Editor with an active graphics device and GPU instancing. Each capture verifies that the benchmark camera actually renders. Headless and batch Editor runs are rejected.

Editor runs write campaign artifacts under `Application.persistentDataPath/BenchmarkResults`. The manifest and Markdown summary label the execution context as **Editor PlayMode** or **Windows test Player**. Raw and paired CSVs carry the same value in `benchmark_context`. Qualify and interpret results within their own context. Keep Editor and Player timings in separate data sets and compare repeats using the same graphics API and dimensions.

### Automated graphical Windows Player

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite PlayMode -Filter SimulationPerformanceRecorderTests
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP6a_D2_33000 -Environment Rendered -UseWindowsPlayer -TimeoutSeconds 2400
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP6a_Preparation_D2_33000_Basic -Environment Rendered -UseWindowsPlayer -TimeoutSeconds 2400
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP6a_PreparationReverse -Environment Rendered -UseWindowsPlayer -TimeoutSeconds 2400
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP6a_FrameTail -Environment Rendered -UseWindowsPlayer -TimeoutSeconds 1200
```

### Workloads and qualification in both contexts

`RunP6a_D2_33000` captures one Basic baseline and one Detailed comparison. It pins the saved `D2_30000_Mixed` early workload, seed 283, requested 1× and Reference Managed visual preparation. Standard early-screen camera, limits and age windows apply. Compare matched rows in `paired-comparisons.csv`, then use each capture summary and raw CSV to check rendering participation, startup-file preservation, cleanup and actual biology work. Report adaptive work totals separately. Detailed CPU batch timings are required. Scene-level GPU timing stays unavailable when the graphics backend or Editor session does not provide usable samples. [P6a feasibility and metric definitions](GeodesicVisualSynchronizationFeasibility.md)

The Phase B entry uses the same workload controls with **Basic** recording on both sides and varies only visual preparation execution. `RunP6a_PreparationReverse` uses that same benchmark with Optimized Managed first and Reference Managed second. The paired CSV keeps Reference and Optimized as the comparison columns in either execution order. Both entries retain the age, ecology, instance and fallback checks. The Windows Player runs the preparation pairs and frame-tail guard at 1024×768 with Direct3D 11. The Editor records its actual graphics API and Game View dimensions. [P6a managed experiment and parity checks](GeodesicVisualPreparationExperiment.md)

The Phase D `RunP6a_FrameTail` guard uses one continuous rendered D2 world and switches modes in the fixed ABBA BAAB order. It uses complete Unity frame samples and requires actual camera rendering. It can collect those samples in either context. Its compact launch result reports execution and cleanup. The frame trace and predeclared workload checks determine the promotion recommendation independently of launcher success. [Frame-tail guard protocol](GeodesicVisualPreparationExperiment.md#phase-d-frame-tail-guard)

## P4a rendered HUD feasibility

Run **RunP4a_Hud** with **Run Selected** in interactive graphical Editor PlayMode, or use the graphical Windows test Player command. Keep the Game View visible and the active window focused. The Player validates Direct3D 11 and 1024×768. The scene uses the same fixed benchmark camera in both HUD modes.

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP4a_Hud -Environment Rendered -UseWindowsPlayer -TimeoutSeconds 1250
```

The compact summary verifies capture and cleanup. The current entry waits for the Phase C workload gate, then runs the reverse-order blocks with 15 temperature-unit requests per block. After age 315, the start requires 90 consecutive frames with 4,800–7,000 flagellars. Warmup ends unqualified beyond age 470 or at 900 wall seconds, and timed blocks have a separate 180-second ceiling. A premeasurement 1 MiB allocation probes the available counters. The single-world blocks, diagnostic hooks and synthetic requests are session-only. Reference is pinned for warmup and each A block, and snapshot for each B block. Cleanup restores the ordinary snapshot default and detaches HUD measurement. The raw `hud-feasibility.json` carries individual-frame evidence and the application-side response timestamps. See the [P4a feasibility protocol](GeodesicHudResponsivenessFeasibility.md) for qualification and metric definitions.

## P6b single rendered visibility diagnostic

Run **RunP6b_Visibility** with **Run Selected** in interactive graphical Editor PlayMode, or use the Windows test Player command below. The Editor and Player use the P6a graphical and instancing checks, record their actual camera environment, and verify camera callbacks. The Player uses Direct3D 11. The test settles to a 1024×768 window before loading the world and restores the starting window after cleanup. Keep the graphical window focused and undisturbed through completion. [Unity resolution changes](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Screen.SetResolution.html)

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite PlayMode -Filter 'GeodesicVisibilityTests|SimulationPerformanceRecorderTests'
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite EditMode -Filter ReplicatorVisualPreparationTests
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP6b_Visibility -Environment Rendered -UseWindowsPlayer -TimeoutSeconds 1600
```

The explicit test initializes one D2 33000 world with seed 283, requested 1×, the adaptive scheduler, Basic recording and OptimizedManaged visual preparation. Standard early-workload qualification applies. The fixed main camera supplies the visibility evidence. A sampled post-submission shadow scan reads matrices and packed locomotion and division data. The campaign has zero A/B pairs. It includes `visibility-shadow.json` with sampled frames, projection, terrain audit, counts and scan durations. The compact launch summary includes aggregate sample evidence. All original instances are drawn. Camera-scoped eligibility, scan overhead and projected savings have separate meanings. [Phase A feasibility study](GeodesicVisibilityFilteringFeasibility.md)

## P3 manual graphical Editor PlayMode

In Unity Test Runner, select **PlayMode**, expand `GeodesicPerformanceBenchmarkTests`, select one explicit test and click **Run Selected**. Keep the Game View visible at a fixed size with Deep Profiling disabled. P3 uses the same interactive graphics and GPU-instancing checks as P6a. Each rendered capture verifies actual camera rendering throughout the measured interval and records the actual graphics API and dimensions.

| Test | Capture |
| --- | --- |
| `RunP3a_C10000_Basic` | C10000 active movement, ReferenceManaged and OptimizedManaged, Basic |
| `RunP3a_C10000_Detailed` | The same C10000 pair, Detailed |
| `RunP3b_Rendered_A10000_Detailed` | One A10000 lifecycle baseline, Detailed |
| `RunP3b_Rendered_D2_33000_Basic` | One D2 33000 lifecycle baseline, Basic |
| `RunP3b_Rendered_D2_33000_Detailed` | One D2 33000 lifecycle baseline, Detailed |

Editor artifacts go to `Application.persistentDataPath/BenchmarkResults`. The graphical Windows test Player accepts the same entry names. This command runs the D2 Basic profile.

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP3b_Rendered_D2_33000_Basic -Environment Rendered -UseWindowsPlayer
```

Both graphical routes use `RenderedFrameCapped` with the ordinary adaptive scheduler. P3a retains its age and ecology qualification and requires both active execution paths to do work in their respective captures. P3b qualifies one continuous range of at least three complete windows, at least 60 measured wall-clock seconds and an end age of at least 350 simulated seconds. It checks the population and composition, actual execution, lifecycle and reaction work, continuing thermal and transport publications, saved startup files and cleanup. Detailed also checks sample accounting. It uses the same session-only workload pins as fixed-step P3b, including ReferenceManaged visual preparation for comparison with historical captures. The rendered P3b entries collect lifecycle qualification counters at both recording levels. P6a render-batch profiling is outside their scope.

The manifest, raw CSV and report identify the environment, execution context, timestep policy, recording level and modes. P3a also writes paired comparisons within the same campaign. Keep graphical Editor, Windows test Player and headless results separate. P3b writes a single-capture report and qualified range without a paired CSV. [Lifecycle regression audit](GeodesicLifecycleRegressionAudit.md)

## P3b single-capture profiling

The existing `RunP3b_Profile_*` entries remain headless fixed-step tests. Use the corresponding `RunP3b_Rendered_*` method above for a graphical capture.

The Phase A entries take one Detailed headless baseline each. They use seed 283, the production execution stack, the fixed 1/30-second scheduler and the saved A10000 Basic or D2 33000 mixed profile. They use the default headless screen settings and skip campaign overrides and pair alignment windows. The screen selects at least three complete measured windows with at least 20 real seconds and an end age of at least 350 simulated seconds. The per-capture timeout remains 3,600 seconds.

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP3b_Profile_A10000_Detailed -Environment Headless
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP3b_Profile_D2_33000_Detailed -Environment Headless
```

Qualification reuses the established population/composition bands and validates fixed-step windows, continuing thermal and transport publications, chemistry and reaction work, lifecycle evaluations and sampled temperature/exposure work, and actual passive Burst execution. D2 must also show active and passive participation, births and deaths, and predation searches when predators are present. Capture and bypass counts must agree. The runner checks every recorded window for the selected modes and unexpected passive horizontal fallback, and verifies cleanup and saved startup files before marking the capture complete. The manifest stores both the full measured range and the qualified range. The compact launcher result contains qualified profile metrics. A successful single capture has no paired comparison file or A/B qualification.

Both Phase A captures passed their explicit PlayMode test after the Editor closed on December 4. A10000 took **112.91 s** including startup and shutdown, with 10,500 qualified steps and 78.08 measured real seconds. Early D2 33000 took **249.85 s**, with 9,300 qualified steps and 213.21 measured real seconds. The D2 profile reached its population band, showed mixed metabolic and locomotion participation, and passed the environmental, capture, movement and cleanup checks. This establishes early one-seed mixed headless qualification for a single profiling baseline. The archived headless P3a C10000 Detailed ReferenceManaged capture supplies the active-heavy comparison. [A10000 run summary](../work/LocalTesting/20261204-171222-Headless-RunP3b_Profile_A10000_Detailed-6e09fda7/summary.json) · [D2 run summary](../work/LocalTesting/20261204-171429-Headless-RunP3b_Profile_D2_33000_Detailed-d460a4d4/summary.json) · [Feasibility and limitations](GeodesicLifecycleOptimizationFeasibility.md#phase-a-execution-and-outstanding-uncertainties)

### Phase A2 observer-overhead comparison

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP3b_Profile_D2_33000_Basic -Environment Headless
.\Tools\Testing\Run-SimulaVitTests.ps1 -Benchmark RunP3b_Profile_D2_33000_Detailed -Environment Headless
```

The Basic control adds common fixed-step benchmark work counters while leaving the leaf timings and sampled branch columns unavailable. Detailed supplies those timings and verifies sample partitioning. Both entries qualify individually, and the offline work comparison verifies the common recorded fields in their qualified windows. The final D2 controls matched all 62 windows and took **256.66 s** Basic and **262.33 s** Detailed. Inclusive lifecycle CPU rose **4.2%** with Detailed. The first Basic control exposed disabled-scope overhead and was repeated once after correction. The optional A10000 capture was unnecessary. [Scope definitions, data and overhead limits](GeodesicLifecycleOptimizationFeasibility.md#phase-a2-targeted-lifecycle-attribution)
