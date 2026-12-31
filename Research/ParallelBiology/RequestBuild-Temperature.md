# Geodesic RequestBuild temperature sampling

## Which state does biology see?

[FixedDemand](../../Assets/Scripts/Core/Simulation/ReplicatorSimulationPipeline.cs) advances a 0.5 s step in five 0.1 s slices. The 0.25 s reaction accumulator normally fires on slices three and five. At the start of each slice [biology](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs) checks the last completed ocean tick. All consumers in that slice see the same published field.

| Consumer | Position and habitat |
| --- | --- |
| Active movement | Steering samples at the start of integration. A vertical arrival observes the new habitat with the prior world position before the final pose is written. |
| RequestBuild | The completed movement position, cell and layer, before withdrawals and products. |
| Lifecycle | The completed movement pose, after reactions and due predation. Consumed prey bypass sampling. Ordered births and removals can subsequently change slot ownership. |

[Publication](../../Assets/Scripts/Core/Simulation/GeodesicStepPublication.cs) follows biology on each slice. At a shared environmental deadline resources publish first. The surface swaps buffers and invokes the ocean update synchronously. In this scenario both have a 2.0 s interval. The reaction and lifecycle ending at 2.0 s still see the initial field. The next slice sees the new field, including the next reaction at 2.3 s.

## What remains serial?

The [demand job](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.ReactionDemand.cs) and lifecycle share the [native field mirror and sampler](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.Thermal.cs). They resample independently. The mirror follows temperature generation and backing array identity, and the candidate ranges follow vent lookup replacement. Each job reads surface by cell or subsurface by node and evaluates vent distance at the exact position.

The ordinary dispatch borrows native positions, cells, layers, metabolism, thermal traits, carbon and energy. It no longer packs a per-agent input array or probes the managed temperature cache per agent. A scan still identifies supported occupied node/metabolism pairs, stages oxygen and organic carbon and resolves light and oxygen recipes once per pair. The preceding occupied-habitat pass retains its coarse cache read. Transformed planets stage Unity inverse transforms only for vent candidates. Reference or unavailable native fields use managed samples. These exceptions reuse lifecycle scratch. The ordered pass, competition, commits and random draws retain their original order.

## Correctness

The first candidate differed by one passive agent slice in the marker window. Comparing the old and new jobs on identical slots exposed a one-ULP vent temperature difference in the Windows test Player. Its unoptimized Mono code rounds the smootherstep result to float before multiplying by strength. The optimized Editor retained a wider intermediate. A managed probe at startup distinguishes these cases. RequestBuild uses the matching rounding in its copy of the shared sampler settings. Lifecycle retains its original arithmetic.

The corrected [Windows Player comparison](../../work/LocalTesting/20261231-184655-WindowsPlayer-0bcae7a5/test-results.xml) ran both jobs on the same live slots before ordered publication through 5,019.5 s. All 15,077,350 prepared requests matched on the compared fields, including temperature, performance, oxygen efficiency, resource identities, needs and desired extent. Only candidate results were committed to the simulation. The comparison code was confined to the ignored validation project and removed before timing. This check covers the request outputs and does not establish a whole-world replay digest.

The [223 EditMode tests](../../work/LocalTesting/20261231-185047-EditMode-e9a71ff8/summary.json) include movement across layers, 4,100 vent samples across publications, transformed planets, scalar fallback and mixed competition across seven dissolved metabolisms. The two scheduler and vent rounding tests passed in [Editor PlayMode](../../work/LocalTesting/20261231-185106-PlayMode-a252ca4a/summary.json) and [Windows Player](../../work/LocalTesting/20261231-185124-WindowsPlayer-664efcdd/summary.json).

## Rendered Windows Player screen

One pair against `0d7d657` used Unity 6000.3.29f1, Direct3D 11, Radeon R9 380, 1920 × 1009, VSync off, seed 123456, FixedDemand, 0.5 s, requested 100×. Both Players reported settings hash `320465908c6c685df584ff4bb14ff91b`, Hydrogen → Fermentation 0.02 and camera rendering on every measured frame. The existing ignored validation workspace used the same measurement fixture with additional reaction recorder labels on both arms.

With recording off, ages 4,953–5,001 s covered 96 frames, mean population 29,999.98, mean Photo 29,521.41, 12,341 births and 12,341 deaths on each side. Both recorded 14,325,315 passive and 102 active agent slices.

| Recording off | Baseline | Candidate |
| --- | ---: | ---: |
| Wall seconds for 48 simulated seconds | 8.669983 | 5.899151 |
| Simulated seconds per wall second | 5.5363 | 8.1368 |
| Frame p50 / p95 / p99, ms | 79.42 / 164.26 / 179.11 | 50.58 / 137.25 / 150.88 |

Separate marker captures covered 5,001.5–5,019.5 s, 36 frames and 72 reaction passes each. Mean population was 30,000, mean Photo 29,604.47 and births and deaths were 3,219 each. Both recorded zero active slices and 5,372,713 passive slices. The baseline had large frame outliers. This short capture cannot isolate their cause or establish a repeatable tail benefit. P99 equals the maximum for both window sizes.

| Marker capture, ms per frame | Baseline | Candidate |
| --- | ---: | ---: |
| ReactionEvaluation inclusive | 55.522 | 20.637 |
| RequestBuild inclusive | 41.502 | 9.039 |
| InputStaging | 30.343 | 0.884 |
| JobSchedule | 0.015 | 0.003 |
| JobComplete | 0.630 | 0.501 |
| OrderedPass | 10.507 | 7.647 |
| Frame p50 / p95 / p99 | 114.32 / 480.76 / 590.28 | 49.88 / 133.86 / 144.47 |

Parent scopes already include children. JobComplete includes waiting and work performed by the calling thread. Pure idle wait is unavailable. The ReactionEvaluation marker ends after request commit, before predation and lifecycle.

[Baseline XML](../../work/LocalTesting/20261231-182956-WindowsPlayer-47772cca/test-results.xml) · [Corrected candidate XML](../../work/LocalTesting/20261231-185209-WindowsPlayer-fbf4f392/test-results.xml) · [Local measurement fixture](../../work/P25RequestBuildValidation/work/RequestThermalScreen.cs.txt)
