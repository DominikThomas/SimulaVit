# Headless geodesic ecology experiments

E1 uses the production PlanetScene startup, founder placement, packed biology, ocean, atmospheric, chemistry, thermal and solar authorities. A PlayMode fixture drives FixedDemand on a Null graphics device, with eight synthetic demand steps per Unity frame and a shorter group at sample boundaries. It disables the 8 ms per-block pacing limit for fixed-work throughput and leaves the benchmark fixed-step bypass off. Each 0.5 s biological boundary has five 0.1 s slices. The normal environment publication owner advances crossed epochs in production order.

The runner disables cameras, agent submissions, HUD, music and ocean and vent presentation updates. It keeps normal terrain, thermal and ocean initialization, including shared CPU geometry and presentation objects composed during startup. The timed loop includes Unity-frame yields. Reported ages are absolute world ages, measured runtime starts at founder release. The synchronous scheduler timer includes movement, reactions, division, environment publication and in-step event counters. It excludes periodic export, startup, final hashing and teardown.

## Run one arm

From the repository root in PowerShell 7, with the project closed in Unity:

```powershell
$env:SIMULAVIT_ECOLOGY_MODE = 'validate'
try {
    ./Tools/Testing/Run-SimulaVitTests.ps1 -Suite PlayMode -NullGraphics -Filter '^GeodesicStepSchedulingTests\.HeadlessEcologyExperiment$' -TimeoutSeconds 500
} finally {
    Remove-Item Env:SIMULAVIT_ECOLOGY_MODE
}
```

Validation runs one 120 simulated second observation after founder release at mutation 0.1 and upgrade 0.5 with samples every 15 s. It replays the workload without the observer using groups of three. It checks the resulting authority hash, including packed organism state, RNG streams, dissolved inventories, thermal fields, atmosphere, suspended particles and sediment. Both passes use the same headless authority. This comparison checks observer and grouping compatibility in the measured context.

For one approved research arm, set `SIMULAVIT_ECOLOGY_MODE=run` and set `SIMULAVIT_ECOLOGY_REQUEST` to an absolute path for a JSON file such as the following. Use the same launcher and method filter, with a timeout sized for the requested horizon.

```json
{
  "durationSeconds": 3600,
  "sampleSeconds": 30,
  "subdivision": 6,
  "locomotionMutation": 0.1,
  "locomotionUpgrade": 0.5,
  "passiveOnly": false
}
```

E2 has **17 arms**, the Cartesian product of mutation and upgrade probabilities `[0.01, 0.1, 0.5, 1.0]` and one PassiveDrift-only arm (use 0.1 and 0.5 for the underlying rolls and set `passiveOnly=true`). The passive control keeps mutation mechanics and independent random streams, with unavailable locomotion destinations rejected by the production mask. Arms share their starting world and RNG seeds. Draw consumption diverges as births, habitats and branches diverge.

Each arm clones PlanetScene's startup defaults. Session overrides select subdivision 6, planet seed 123456, 1,000 batch hydrogenotrophic passive founders, zero other founders, 60 s prebiotic vent and transport warmup before the batch release, no ongoing founder emergence, maximum population 30,000, Hydrogenotrophy Energy 4 per reference reaction tick, Photosynthesis Energy per CO2 0.5, Hydrogen → Photosynthesis inner chance 0.5, and timestep 0.5 s. Photosynthesis is explicitly enabled alongside the scene's core metabolisms. The effective scene startup outer metabolism mutation chance of 0.2, terrain, water, vent rates, thermal settings, life history and chemotactic steering remain the common baseline. Hydrogen → Fermentation is pinned at 0.02. The runner records the biology-domain seed derived from planet seed and generation version, and initializes Unity's setup RNG with the planet seed. Startup auto-save is suspended and named profile and last-used file hashes are checked after cleanup.

## Runtime semantics

- **Passive dispersal.** Seeded wander changes tangential drift. Wet horizontal crossings preserve the layer where possible and remap it to the deepest active layer when entering shallower columns. Coast crossings reflect. Passive vertical opportunities have an exponential mean of about 667 simulated seconds (0.0015/s). Each opportunity chooses adjacent up/down with equal probability before clamping. At a top or bottom boundary, an outward choice stays in place. The logical layer drives habitat immediately. Passive radial presentation interpolates toward the layer center. Layers 0 and 1 receive up to 100% and 55% of local daylight respectively. Deeper layers receive zero. Active Amoeboid and Flagellum use powered movement and vertical trials. Temporal environmental feedback can change tumbling and vertical persistence. Anchored stops exploration. [Active locomotion](GeodesicActiveLocomotion.md) · [Locomotion audit](GeodesicLocomotionEvolutionAudit.md)
- **Locomotion mutation.** Each successful division first rolls mutation chance on a separate seeded stream. A selected mutation rolls anchoring first. At a valid bottom node, a successful anchor roll takes precedence for non-anchored parents. If the branch leaves locomotion unchanged, the upgrade roll can select PassiveDrift → Amoeboid or Amoeboid → Flagellum. Off-bottom these upgrades have probability `m × u`. At bottom they have probability `m × (1 − a) × u`. Anchored release, when enabled, is nested within the anchor roll. An unavailable destination preserves inheritance without retrying another destination. [Mutation policy](../Assets/Scripts/Biology/Replicators/GeodesicLocomotionMutationPolicy.cs)
- **Metabolic mutation.** For Hydrogenotrophy, the general roll precedes the timed unlock and independent photo-specific roll. With both gates active in E1, reaching the photo habitat check has probability `0.2 × 0.5 = 0.1` per hydrogenotrophic birth. The check uses the placed daughter, a valid ocean node and volume, positive in-range light and CO2, and positive experienced thermal performance for photosynthetic traits. A photo gate pass takes priority over sulfur and fermentation. Otherwise the sulfur roll can select a branch gated by H2S, CO2, and valid habitat and traits. A selected sulfur branch suppresses fermentation even when blocked. If sulfur is skipped, fermentation can pass via local dissolved OrganicC or inherited carbon, with valid habitat and finite thermal traits. Oxygen inhibition applies during fermentation activity. Methanogenesis uses an outer plus inner roll from fermentation. Methanotrophy and saprotrophy have independent rolls and can supersede an earlier child result when enabled. Predation uses a saprotrophic parent and its own readiness and prey gates. [Startup biology controls](StartupBiologyEvolution.md) · [Photosynthesis implementation](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.Photosynthesis.cs) · [Fermentation implementation](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.Fermentation.cs)
- **Population limit.** Lifecycle continues to process deaths and recycle carbon at the cap. A qualified parent gets a division trial only while current population is below the cap. Each accepted daughter immediately uses a slot, so a later contender in the same traversal can be suppressed by a preceding birth or admitted after a preceding death. Suppressed divisions consume no birth or mutation draw. Batch founder placement also respects the cap. At 0.5 s, division and mutation run at boundary times while death and movement still run per slice. [Biological timestep investigation](GEODESIC_BIOLOGICAL_TIMESTEP.md)

## Data and interpretation

The local launcher writes `launch.json`, `summary.json` and `unity.log`. Under its run directory, `ecology/` contains the resolved startup configuration, metadata with scene-only gate and execution settings, `samples.jsonl`, and `photosynthesis-sites.csv`. Validation also records replay timing and the reference hash. Keep the report with its source revision and scene, including local changes recorded by the launcher.

- Sample arrays use metadata enum orders. The population cross-tab is row-major `[metabolism][locomotion][layer]` with the final layer bucket for invalid or non-ocean habitat. The death matrix is `[metabolism][cause]`, mutation matrices are `[parent][destination]`, and occupied cell counts deduplicate ocean columns across layers per metabolism. Deaths use the manager's existing cause counters. Geodesic starvation generally reports EnergyDepletion.
- Eligible-environment samples use the existing photo habitat checks at the current hydrogenotroph position, counted by locomotion. The timed unlock is separately reported. Mutation gating samples the daughter after placement, so parent eligibility describes exposure. Hydrogenotrophs occupying exact submarine vent outlet bottom nodes are also counted by locomotion.
- Arrival counts are cumulative dark-to-light moves by passive hydrogenotrophs, comparing the origin and destination with the same authoritative slice sun. Positive layer-attenuated daylight defines light here. Horizontal observation uses each kinematics update's endpoints, including shallower-column remaps. Vertical observation uses each committed adjacent move. Repeat arrivals count again. Stationary sunrise, founders and movement that ends back in a dark cell contribute zero.
- Final transitions count the child's metabolism after every mutation stage. Habitat blocks count selected attempts rejected by post-roll gates, with photo reasons broken out. Unavailable, locked-out, unselected, and cap-suppressed opportunities are outside this count. Photo gate successes and final photosynthetic births can differ if a later path supersedes the result. The site CSV records interval deltas by cell and layer with planet-local geographic coordinates.
- Ocean inventories reuse the existing weighted chemistry scan, which uses telemetry concentration precision. The original chemistry record is embedded in each JSONL sample, alongside numeric ocean and atmosphere totals. Chemistry record deltas follow the sample cadence. Startup and final performance timings are in seconds, and normal interval totals are cumulative. The scheduler allocation count is for the main thread.
- Headless fixed-work throughput describes this workload and device. Graphical FPS, sustained 30,000-agent throughput and long-duration ecological equivalence to the default 1/30 s configuration require separate measurements. A single planet and derived biology seed cannot establish robustness across seeds. With steering enabled across the matrix, the passive control changes anchoring, locomotion costs and movement together. This comparison alone cannot isolate chemotactic feedback from the other locomotion effects.



## E1 validation result

Unity 6000.3.29f1 Null-device Editor, Ryzen 7 5700X, Burst Parallel passive movement. The instrumented run completed nine samples from world age 60 to 180 and 240 FixedDemand steps after founder release. The uninstrumented replay with smaller groups produced the same final authority hash. Cross-tab marginals, population accounting, habitat counts, death totals, finite nonnegative inventories and environment ticks passed. The post-replay probe passed one successful surface mutation, one deep-water light rejection, the successful node counter and dark-to-lit vertical entry accounting. The saved startup and named-profile files retained their hashes.

The observed arm had 49 births and 116 deaths, ending with 933 hydrogenotrophs, including one Amoeboid. There were 16 horizontal passive illuminated arrivals, zero vertical illuminated arrivals, 27 hydrogenotrophs in photo-eligible habitats at the final sample, and three photo mutations blocked by light. No natural photo mutation succeeded during the sampled window, so the geographic CSV contains only its header. The probe exercised the success path outside both measured runs.

The observed trajectory took **2.81 s** of wall time for 120 simulated seconds (**42.7×**). Synchronous scheduler work took **2.66 s**, and exports took **0.12 s**. Startup took **8.08 s**, prebiotic stepping **0.63 s**, and the complete two-pass Unity launcher took **38.7 s**. At the observed rate, 17 serial arms of 3,600 simulated seconds each after founder release would take about **26 minutes**, including measured scene startup and prebiotic stepping per arm, plus launcher overhead. The 3,600 s horizon is an estimate basis. Workloads near the population cap or with more active organisms may take substantially longer.

[Unity validation result](../work/LocalTesting/20261228-093225-PlayMode-186e634b/summary.json) · [Run metadata](../work/LocalTesting/20261228-093225-PlayMode-186e634b/ecology/metadata.json) · [Resolved startup](../work/LocalTesting/20261228-093225-PlayMode-186e634b/ecology/resolved-startup.json) · [Samples](../work/LocalTesting/20261228-093225-PlayMode-186e634b/ecology/samples.jsonl) · [Mutation geography](../work/LocalTesting/20261228-093225-PlayMode-186e634b/ecology/photosynthesis-sites.csv)

## Windows standalone queue

Build one reusable desktop Player from a closed Unity checkout using the pinned Editor. The build uses a dedicated product identity and includes the production PlanetScene. Each invocation uses the Null graphics device, a private project-data and temporary directory, a dedicated log, and its own request and result files. Project PlayerPrefs are bypassed. The production paths are used only by the ordinary game and Editor. The Player initializes its Unity and biology random streams per request. Set `planetSeed` explicitly when assigning different starting worlds, or repeat it intentionally for matched arms.

```powershell
$player = ./Tools/Testing/Build-GeodesicEcologyPlayer.ps1 -Output work/EcologyPlayer
python Tools/Testing/Run-GeodesicEcology.py --player $player --output work/EcologyQueue --timeout 1200 queue work/ecology-jobs.json --concurrency 10 --workers 1
```

Save the queue as a JSON list of these entries. The example runs a single approved arm.

```json
[
  {
    "id": "arm-001",
    "request": {
      "planetSeed": 123456,
      "durationSeconds": 3600,
      "sampleSeconds": 30,
      "subdivision": 6,
      "locomotionMutation": 0.1,
      "locomotionUpgrade": 0.5,
      "passiveOnly": false,
      "pacing": "unrestricted",
      "chunkSteps": 128
    }
  }
]
```

Run the same queue again to resume. Completed attempts are revalidated against their scientific data and skipped. A new attempt directory preserves diagnostics from each previous failure. Concurrency may change on resume. The manifest, Player build, and job worker setting identify the queue and must match. Timeout and Ctrl+C request cooperative stop at a batch boundary. After the grace period the orchestrator terminates its remaining child processes. Each result records its termination reason and exit code. The queue checks the process exit, configuration, completed steps, expected sample ages, population and death accounting, and geographic totals before marking an arm complete. A stopped simulation restarts that arm from its original seed.

### FixedDemand pacing

All modes consume the same authoritative steps, including the 0.1 s internal slices and normal per-step environmental publication limits. Samples split batches at exact age boundaries. Standalone `unrestricted` supplies explicit step counts in batches of 128, which can run as fast as the hardware allows. The batch size controls yield and stop frequency. Interactive 100× wall pacing remains independent of this setting.

`budgeted` supplies synthetic demand and retains the production 8 ms target and 100-step frame guard. `demand` removes the budget and keeps the guard. `unrestricted` removes synthetic demand and both scheduling guards for the outer batch, while keeping production biology and environment ordering. These controls are only available for explicitly driven Null-device batch worlds. The interactive pipeline still uses its ordinary focus, timing, and rendering policies. The 8 ms policy may finish an indivisible authoritative step after its target. Under synthetic demand, discarded work indicates a shorter completed batch with a subsequent request for the remaining simulation age.

Use `benchmark --duration 600` with a **fresh output directory** to run the pacing, job-worker, and process scaling benchmark. The harness compares authority hashes plus scientific sample contents and geography with measurement timings removed. Aggregate speed covers launch through completion of each group. Individual speed is measured after founder release. Whole-machine CPU and working sets are sampled while Players are active. Combined working sets can count shared pages more than once. Unity's job worker count excludes other engine threads. [Unity Player command-line options](https://docs.unity3d.com/6000.3/Documentation/Manual/PlayerCommandLineArguments.html)


### Standalone benchmark on Ryzen 7 5700X

Every case used seed 123456, subdivision 6, a 0.5 s biological boundary, 1,000 founders released at age 60, and another 600 simulated seconds. The common trajectory reached 2,956 organisms, with 3,426 births, 1,470 deaths, 70 horizontal and 13 vertical passive entries into illuminated water, and six successful photosynthesis gate events. All 38 Players completed, with matching scientific telemetry, mutation geography and final authority hashes across pacing policies, job counts, and concurrency levels. Before and after hashes were identical for 62 production startup and saved-world files and the production PlayerPrefs registry values.

| Concurrent Players | Aggregate sim s/wall s | Median individual sim s/wall s after release | Median scene startup s | Whole-machine CPU | Peak combined Player working set |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 17.9 | 34.6 | 11.5 | 18.8% | 0.60 GiB |
| 2 | 34.1 | 33.0 | 12.0 | 26.0% | 1.10 GiB |
| 4 | 61.8 | 31.2 | 14.1 | 38.3% | 2.20 GiB |
| 6 | 90.5 | 28.3 | 12.9 | 48.9% | 3.39 GiB |
| 8 | 105.8 | 24.0 | 14.5 | 63.5% | 4.59 GiB |
| 10 | 117.2 | 22.0 | 15.9 | 71.6% | 5.55 GiB |

Each scaling case used one job worker per Player. Ten was the fastest measured configuration. It was 6.6× the serial aggregate rate and had at least 6.4 GiB available system RAM during the capture. Individual speed fell and startup took longer as concurrency rose. The screen certifies this one populated trajectory on the measured host. Other seeds can produce different founder eligibility and populations, and sustained near-capacity ecology may require fewer simultaneous Players.

The single-process timed trajectory achieved 33.0× with the 8 ms target and 100-step guard, 33.4× with just the guard, and 34.6× with explicit 128-step batches. Unity's automatic 15 workers achieved 34.5× in the single-process explicit-batch comparison. Two workers at four processes achieved 66.8 aggregate sim s/wall s versus 61.8 with one, in one group each. Ten Players with one worker each are the measured recommendation. Two workers were tested only at four processes.

[Scaling and equivalence data](../work/EcoParallel/bench/benchmark.json) · [Production isolation hashes](../work/EcoParallel/isolation.json)


The deliberately timed-out Player exited cooperatively with code 3. Resuming the queue completed the arm in a separate attempt. A second resume verified and reused the completed data without starting Unity. The shared Null-device Editor regression repeated the original short trajectory hash and passed the controlled habitat and mutation-geography probes. [Timeout receipt](../work/EcoParallel/timeout-receipt.json) · [Queue resume result](../work/EcoParallel/rec/summary.json) · [Editor regression](../work/LocalTesting/20261228-112958-PlayMode-b872cab7/summary.json)


## E2 completed

The 17 approved arms completed with the validated standalone Player. Each ran for 3,600 simulated seconds after founder release, with 15-second samples. The standalone campaign tested sustained populations up to 30,000, reached the full horizon after one controlled retry, and retained all raw data. The results report contains per-arm comparisons, plots, measured performance by population, and a 15-arm multi-seed E3 proposal. [E2 results and raw-data links](GEODESIC_E2_RESULTS.md)

## E3 completed

The 15 approved E3 arms completed on three new feasible worlds. The confirmation analysis includes the five genuinely matched E2 arms, with paired differences, directional consistency, phenotype and habitat summaries, and independent-origin geography. Operational failures and replay verification are documented alongside the preserved raw telemetry. [E3 report and raw data](GEODESIC_E3_RESULTS.md)
