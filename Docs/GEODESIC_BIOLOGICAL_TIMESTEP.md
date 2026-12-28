# Geodesic biological timestep investigation

**Keep 1/30 s as the default and performance comparison reference.** The larger steps are opt-in. E2 and E3 demonstrate long-running headless experimentation at a fixed 0.5 s. Ecological comparisons across presets and formal rendered throughput comparisons remain open. The 1 s preset is experimental. [Ecological experiments](GEODESIC_ECOLOGY_EXPERIMENTS.md)

The implementation is based on the FixedDemand activation at `e45201b`. The historical subdivision-6 Windows Player stress capture reached 1.05 simulated s/wall s and 50.6 ms frame P95 with 30,000 organisms and 100× requested. It measured the activated reference under a short stress window. [P2.5 report](../Research/P2-Scheduling/P2.5-REPORT.md)

## Presets and budget

| Preset | Authoritative steps per simulated second | Internal slices per step | Simulated seconds admitted by the 100-step count guard per frame |
| --- | ---: | ---: | ---: |
| 1/30 s | ≈30 | 1 | ≈3.33 |
| 0.1 s | 10 | 1 | 10 |
| 0.2 s | 5 | 2 | 20 |
| 0.5 s | 2 | 5 | 50 |
| 1 s | 1 | 10 | 100 |

The count guard admits fewer frames' worth of whole steps at small h. At requested 100×, the reference can reach 100 steps from about 33.3 ms of wall demand, with fractional carry. The corresponding thresholds for 0.1, 0.2, 0.5 and 1 s are approximately 100, 200, 500 and 1,000 ms. The 8 ms target still checks only after a complete authoritative step. A larger step can spend more than 8 ms processing biological slices and several environmental epochs before yielding. The table represents arithmetic limits. Actual throughput and frame tails require native measurement.

## Startup, migration and rollback

Select **Advanced → Environment timing → Biological simulation step (sim s)**. The value is latched at world initialization and logged as `biologicalStepSeconds`. Startup settings and named profiles carry the optional `geodesicBiologicalStepSeconds` field. Older files missing it load the original reference in memory. An invalid saved value also resolves to the reference. Direct FixedDemand initialization rejects unsupported values. Loading a profile leaves its file intact. The existing Save commands persist the field, and Reset Advanced restores the default. The cube-sphere path has no biological timestep control.

To roll back, return to Startup, select **1/30 s**, and initialize a new geodesic world. Save the selection into a profile if desired. Full geodesic world save and resume remains outside this change. [Scheduling contract](GEODESIC_SIMULATION_SCHEDULING.md)

## Dependency audit

| Work | Time basis and candidate behavior |
| --- | --- |
| Demand, completed step reporting, and guard accounting | Use the latched step. The reference keeps its original promoted float. The decimal presets use a double clock with compensated accumulation. Fractional demand and existing reset behavior carry forward. Historic named headless benchmarks remain pinned to their declared 1/30 s workload in the resolved benchmark copy. |
| Maintenance, age, decline, direct temperature exposure, recovery, starvation, lifespan, and visual division transitions | Integrate elapsed time on each slice. Larger steps use 0.1 s slices to retain prompt mortality, recycling and thermal sampling before later biological work. |
| Metabolic consumption, production, energy and biomass | The separate 0.25 s reaction accumulator retains its remainder and feeds the same resource transactions. Configured recipe quantities are scaled against the existing 0.5 s recipe reference. With 0.1 s slices, reaction commits can lag the due time by up to 0.05 s in a steadily populated world. Habitat and sunlight are sampled at slice end. |
| Active locomotion, passive drift and chemotaxis | The 0.1 s kinematics interval and movement kernels remain in use. Sensing, steering memory, energy costs and vertical exploration use existing elapsed-time counters. Passive drift keeps precise deadline arrays and processes wander and vertical deadlines on the slice clock. |
| Predation | Encounters still run on reaction ticks. Cooldowns decrement by reaction elapsed time. Capture probability remains per encounter. Captured prey are removed before the next slice. |
| Division and mutation | Division evaluates the existing energy, carbon, temperature and population gates at the authoritative boundary. For coarse presets, the probability of at least one success over h is `1 − (1 − p)^(h / h_ref)`, with the reference trial `p = clamp01(rate × h_ref × performance)`. Mutation and trait inheritance retain the existing per-birth draws and habitat gates. A newly eligible parent can receive a full boundary trial, transient eligibility can be missed, and a parent can divide at most once per boundary. Compare these effects at matched ages before promotion. |
| Founder emergence | Deferred and gradual schedules retain their absolute simulated deadlines and configured intervals. They are checked after each slice and keep the existing bounded catch-up work. |
| Environment and sunlight | Each slice publishes crossed resource and thermal epochs in deadline order, with resource first on ties. The environmental catch-up limits are shared across the full authoritative step. Transport, chemistry and thermal use their existing interval and tick bodies. The coupled sun uses slice ends for biology and epoch midpoints for thermal forcing. |

The retained 1/30 s literals in the adaptive legacy cap, the legacy speed forecast and reference test fixtures still describe those reference paths. FixedDemand live planning, completed-frame accounting and fixed-work stepping use the configured step. Larger presets reduce authoritative step and division-trial counts. The movement, reaction and environmental work that remains on its own cadence limits how much speedup this can provide. Measure cost per simulated second and cost per environmental epoch alongside per-step averages.

## Native validation

The December 28 integration run used Unity 6000.3.29f1 in an isolated Windows checkout. EditMode passed 955 tests, with 9 skipped and 5 explicit cases unselected. The 109 startup configuration and profile tests passed. Null-device PlayMode passed all 8 selected tests, covering FixedDemand activation and rollback, owner restoration, demand lifecycle, preset replay and environmental epochs, maintenance and passive travel, solar presentation, population logging and the headless ecology runner. The rendered Windows Player passed all 6 selected tests, covering activation and rollback, owner restoration, preset replay and epochs, maintenance and passive travel, solar presentation and population logging. Full NUnit XML, logs and summaries are retained locally under `work/TI/work/LocalTesting`.

The full ordinary PlayMode suite passed 120 tests, with 16 skipped and 33 explicit cases unselected. No test failed in any of the four integration runs. The clean checkout compiles without generated historical hydrology sources. The optional Editor capture resolves those sources when invoked and reports the preparation command if they are absent.

Run on Windows with Unity 6000.3.29f1 and the Windows Player module. The replay check exercises both thermal models, grouped demand, changed requested speed and presentation, pause and focus transitions, coincident epochs, conservation and finite state. The independent movement fixture checks basal cost, age and passive displacement. The existing startup EditMode tests cover migration, reset, invalid inputs and profile round-tripping.

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite EditMode -Filter 'SimulationStartup(Config|Profiles)Tests'
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite PlayMode -NullGraphics -Filter 'GeodesicStepSchedulingTests\.BiologicalTimestep(ReplayAndEpochs|IntegratesMaintenanceAndPassiveTravel)$' -TimeoutSeconds 500
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite WindowsPlayer -Filter 'GeodesicStepSchedulingTests\.BiologicalTimestep(ReplayAndEpochs|IntegratesMaintenanceAndPassiveTravel)$' -TimeoutSeconds 700

$env:SIMULAVIT_TIMESTEP_ECOLOGY = '1'
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite PlayMode -NullGraphics -Filter 'GeodesicStepSchedulingTests\.BiologicalTimestepEcology$' -TimeoutSeconds 1200
Remove-Item Env:SIMULAVIT_TIMESTEP_ECOLOGY

$env:SIMULAVIT_TIMESTEP_BENCHMARK = '1'
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite WindowsPlayer -Filter 'GeodesicStepSchedulingTests\.BiologicalTimestepSubdivisionSix$' -TimeoutSeconds 4000
Remove-Item Env:SIMULAVIT_TIMESTEP_BENCHMARK
```

The ecology fixture uses three seeds and samples 20, 240, 480 and 960 simulated seconds, covering two configured day/night cycles. It combines staged hydrogenotrophs, carbon-limited division and a fermentation mutation stream with photosynthesis, fermentation, methanogenesis in a low-oxygen habitat, predation, founder emergence and active and passive movement. Its CSV tracks population by metabolism and layer, births and deaths per simulated second, successful metabolism changes, capture and emergence counts, movement, ocean inventories, biological reaction extent, measured inputs and products, and carbon, iron and sulfur residuals. The gross transfer fields separate measured attribution from planned exchanges at mixed node/resource pairs. Use the existing single-process metabolism fixtures for isolated stoichiometry and habitat gates. The CSV campaign supplies matched-age observations for cross-preset comparison. It does not impose an ecological-equivalence tolerance or certify evolution rates.

The subdivision-6 fixture stages 0, 1,000, 5,000, 10,000 and 30,000 organisms on identical seeded initial worlds. Each preset gets a 10 simulated second matched-work window and fresh 180-frame windows at requested 1×, 10× and 100×. It checks actual camera callbacks in a graphical Player. The capture records completed steps, throughput, demand loss, frame tails, GC allocations and the simulation, lifecycle, reaction, movement, chemistry, transport and thermal markers. Profiler counters unavailable in the current device are written as `-1`. Markers can be nested. Use per-epoch costs and epoch counts to assess environment work. Live windows measure completed work under the production 8 ms and 100-step policy. Matched windows use the explicit fixed-work override.

Locate the `biological-timestep` CSV directory in the Unity test output or the temporary cache location printed by the fixtures. Before changing the default, compare the rendered Windows live windows for throughput and frame tails, repeat any noisy or representative captures, and review the matched-age ecological trajectories and controlled fixtures. No threshold or balance parameter has been adjusted to favor a candidate.

## Solar presentation at larger timesteps

In PlanetScene the apparent rotation comes from the orbiting directional sun and the skybox. The planet root, colliders and organism coordinates use the same stationary world basis. The sun disc, its horizon occultation and color, and skybox material `_Rotation` previously advanced on completed clock steps. The directional Light followed the disc. Geodesic terrain, ocean and lake shaders and atmospheric scattering use the URP main light for the terminator, shadows and scattering. Temperature and inventory overlays still display their own simulation data at their existing cadences.

FixedDemand supplies the solar renderer with the last completed time minus one step plus the scheduler's retained fractional demand. The sample stays between the clock's initialization or restoration time and the completed age. The first interval primes this buffer. At steady speed the display can lag authority by up to one step. The fractional demand advances presentation across render frames with zero completed steps. Pause and focus loss hold the sample, and resume uses the next accepted delta. With several completed steps in one frame, presentation uses the latest completed interval. Abandoned whole-step demand does not contribute, and an overloaded frame can still leave a visible gap. Fixed-work benchmark mode displays its explicit completed age.

The sun evaluates the existing double-precision day and year ephemeris at the presentation sample each rendered frame. The disc, Directional Light and skybox share that sample. Physical light queries, clock and sun snapshots, photosynthesis, thermal epoch forcing and ecology use authoritatively indexed solar time. The planet and collider transforms remain shared with picking, placement and overlays.

### Windows validation

```powershell
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite PlayMode -NullGraphics -Filter 'GeodesicStepSchedulingTests\.(SolarPresentationBetweenCompletedSteps|BiologicalTimestepReplayAndEpochs)$' -TimeoutSeconds 500
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite WindowsPlayer -Filter 'GeodesicStepSchedulingTests\.(SolarPresentationBetweenCompletedSteps|BiologicalTimestepReplayAndEpochs)$' -TimeoutSeconds 700

$env:SIMULAVIT_SOLAR_TIMING = '1'
.\Tools\Testing\Run-SimulaVitTests.ps1 -Suite WindowsPlayer -Filter 'GeodesicStepSchedulingTests\.SolarPresentationNativeTiming$' -TimeoutSeconds 720
Remove-Item Env:SIMULAVIT_SOLAR_TIMING
```

The timing fixture writes `solar-frame-timing.csv` with frame wall time, synchronous simulation-call time, completed age and steps, discarded demand, presented age, and sun direction change. It covers 1/30, 0.2, 0.5 and 1 s at 1×, 10× and 100× with the solar component active and disabled. At 1× after priming, check that short frames with unchanged authoritative age still advance the presented angle. Compare frame P50, P95 and maximum durations with simulation-call time and demand loss. Compare simulated age gained per wall second between the two runs while accounting for the different completed work during overload. Repeat representative performance runs on the target machine before treating small differences as measured regressions.

In an interactive rendered Player, start at 0.5 s and 1× and watch a moving shadow or terminator with the planet limb and sun disc both visible. Check terrain, ocean and atmosphere together, then pan the camera across the limb and pick cells and organisms near the coast. Repeat at 1/30, 0.2 and 1 s. Pause, change speed to 10× and 100×, lose and regain focus, and return to Startup and start another world. Manual visual acceptance and formal measurements of frame timing and throughput remain open.
