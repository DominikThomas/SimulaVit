# Geodesic agent energy and stores

The local candidate reduced inclusive `AgentEnergyAndStores` time by 24.1% and improved rendered throughput by 3.3% over `20ebbb1` across two pairs. The 9.23 ms Play Mode self time identified the target. All comparisons below use fresh Windows Player measurements.

## What changed

[Competition](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs) converts Desired to CompetedActual. At entry to CommitRequests, Actual still holds that provisional extent. Each dissolved reaction then attempts a transaction against the current ocean concentrations in ascending slot order. Another agent may already have consumed or produced resources in this node. A transaction can shrink or fail even after competition.

[Photosynthesis](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.Photosynthesis.cs) multiplies the competed extent by the light-dependent CO₂ requirement. The [ocean transaction](../../Assets/Scripts/Planet/Environment/ResourceSimulation/GeodesicOceanResourceField.cs) bounds the representable store increment by available carbon and capacity, checks the measured CO₂ debit and O₂ credit, then limits the rounded energy award by measured O₂. Failure leaves the agent unchanged with zero Actual. Successful requests use measured CO₂ to determine Actual.

CommitRequests now borrows the authoritative native energy and carbon spans and read-only locomotion and metabolism views once inside the marker. It passes each request by reference and opens the per-metabolism profiler scope only for sampled slots. Hydrogen, sulfur and fermentation reuse the energy value read before their transaction. There is no population copy, additional job or completion wait. The existing Burst demand job finishes before competition. Parallel writes per agent would race on shared inventories. Deferring just the two slot writes would require another pass while leaving the ordered transactions in place.

Each agent has one dissolved request per reaction pass. Inventory effects from multiple agents accumulate in order. Predation follows committed reactions, then lifecycle charges maintenance and evaluates death and division. The second pass in a 0.5 s step sees the updated slots and inventories. No clamp, callback, division, removal or random draw was moved.

## Correctness

[277 EditMode tests](../../work/LocalTesting/20270101-173933-EditMode-4c9fe4c0/summary.json) and [4 PlayMode tests](../../work/LocalTesting/20270101-174004-PlayMode-1c9289ce/summary.json) passed. The [new tests](../../Assets/Tests/EditMode/GeodesicSulfurRuntimeTests.cs) replay two passes for 129 Photo agents against independent inventories, including accepted and precision-rejected allocations, with and without detailed profiling. A second case checks survival after credit, store capacity, maintenance and the next request.

The existing 20 s mixed-world replay emitted matching [baseline](../../work/LocalTesting/20270101-180331-PlayMode-944fc4fb/test-results.xml) and [candidate](../../work/LocalTesting/20270101-180404-PlayMode-70a91954/test-results.xml) digests for all 20 combinations of five step presets, two thermal models and two frame groupings. These include requests, native slot state, random streams, births, deaths and environmental inventories. The longer rendered runs checked work counters separately.

**Separate Photo question.** With zero light, geodesic Photo has zero demand and still pays maintenance. I found no geodesic equivalent of the dark respiration or anoxic fallback in [ReplicatorMetabolismSystem](../../Assets/Scripts/Biology/Replicators/ReplicatorMetabolismSystem.cs). Confirm whether that difference is intentional before changing the model. This change preserves the existing night behavior.

## Rendered Windows Player

Unity 6000.3.29f1, Direct3D 11, Radeon R9 380, 1920 × 1009, VSync off. All four runs used startup hash `320465908c6c685df584ff4bb14ff91b`, seed 123456, FixedDemand, a 0.5 s biological step, requested 100× and Hydrogen → Fermentation 0.02. Camera callbacks confirmed every measured frame. The first pair ran baseline then candidate. The repeat reversed the order.

| Run and XML | Sim s/wall s | P95 off, ms | AgentEnergyAndStores, ms/frame | ReactionEvaluation, ms/frame | P95 with markers, ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Baseline 1](../../work/LocalTesting/20270101-173513-WindowsPlayer-c6e169d8/test-results.xml) | 8.1976 | 135.824 | 8.663 | 20.357 | 130.687 |
| [Candidate 1](../../work/LocalTesting/20270101-174036-WindowsPlayer-e90b92de/test-results.xml) | 8.3810 | 132.562 | 6.686 | 18.366 | 125.485 |
| [Candidate 2](../../work/LocalTesting/20270101-175534-WindowsPlayer-6f2cd509/test-results.xml) | 8.3313 | 132.139 | 6.558 | 18.809 | 127.249 |
| [Baseline 2](../../work/LocalTesting/20270101-175916-WindowsPlayer-711146c3/test-results.xml) | 7.9838 | 138.814 | 8.776 | 20.510 | 133.282 |

Recording off covered 4,953–5,001 s, 96 frames per run. Mean population was 29,999.98 with 29,521.41 Photo, 12,341 births and 12,341 deaths. There were 14,325,315 passive and 102 active agent slices. Dividing the combined 96 simulated seconds per version by total wall time gives 8.0893 → 8.3560 sim s/wall s. Pair gains were 2.24% and 4.35%. Mean per-run P95 fell from 137.32 to 132.35 ms. The maximum increased in both pairs, from 143.07 to 160.30 ms and from 154.00 to 156.05 ms. P99 equals the maximum for 96 frames.

Separate captures covered 5,001.5–5,019.5 s, 36 frames each. All runs had 30,000 agents, mean Photo 29,604.47 and 3,219 births and deaths each. Movement and lifecycle ran 180 times each, five slices per frame. Both reaction markers ran 72 times, twice per frame. AgentEnergyAndStores took 4.360 → 3.311 ms per call and ReactionEvaluation took 10.217 → 9.294 ms per call. Inclusive parent time already contains the child. Mean per-run P95 with markers fell from 131.98 to 126.37 ms. Percentiles use nearest rank inside each run.

The existing ignored project `work/P25RequestBuildValidation` hosted both versions. The launcher reports the outer repository status, including candidate edits during the reverse-order baseline. The seven validation files for that baseline were verified against Git blobs at `20ebbb1`. The [first fixture](../../work/P25RequestBuildValidation/work/AgentEnergyScreen.cs.txt) added the missing agent marker. One [incomplete attempt](../../work/LocalTesting/20270101-174411-WindowsPlayer-38077755/summary.json) stopped advancing at 930 s and contributed no measurements. The [repeat fixture](../../work/P25RequestBuildValidation/work/AgentEnergyRepeat.cs.txt) allowed focus recovery during warm-up only. It resumed the candidate at 3,248 and 3,749 s. Both repeat captures started focused on both versions. Two short pairs provide a local estimate with limited evidence about rare frames.
