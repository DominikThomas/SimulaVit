# Ocean transport hitches in the rendered Windows Player

Against `4ac0d89` (AgentEnergyAndStores), parallel horizontal mixing saved **6.19 ms per full Transport tick**. Recording-off whole-frame P95 fell in both pairs. Actual throughput differed by +0.23% overall and changed direction between pairs. These runs show a hitch improvement with no clear throughput change.

## Critical path and ordering

[FixedDemand](../../Assets/Scripts/Core/Simulation/ReplicatorSimulationPipeline.cs) runs biology before [publication](../../Assets/Scripts/Core/Simulation/GeodesicStepPublication.cs) on each 0.1 s slice. At a shared deadline resources publish first, so thermal forcing sees the new atmosphere. Biology at the deadline sees the previous resource state. The next slice sees the committed state.

Every 5 simulated seconds [TickResources](../../Assets/Scripts/Planet/Environment/ResourceSimulation/GeodesicOceanResourceField.cs) injects vent sources, exchanges gases, clears deltas, prepares coefficients, mixes horizontally then vertically and applies the combined inventory change. This writeback also collects chemistry candidates. Existing particles mix and settle before local oxidation and FeS precipitation. New particles wait until the following tick. Recurring diagnostics sit outside the Transport marker and inside the measured frame.

* Horizontal mixing performed 1,768,002 link-channel evaluations per tick with seven channel tests inside the link loop. The candidate tests activity once per channel and uses synchronous managed `Parallel.For` for grids with at least 16,384 horizontal links and multiple active channels. Smaller workloads and WebGL Players run serially. The threshold is a dispatch heuristic. Each worker reads the existing managed topology, coefficients and concentrations and owns one disjoint delta range. Each pair still debits and credits the same amount in the original link order, retaining the float coefficient argument and double inventory arithmetic. There is no field copy, new application pass or concurrent update to a shared endpoint. Scheduling and joining are included in HorizontalMixing. There is no separate wait measurement. Managed task scheduling can allocate.
* Chemistry.Scan processed 101,169 packed candidates per tick. The scan does local chemistry, precipitate writes, column updates and ordered totals. Splitting it across workers would require handling these shared writes and preserving reductions.
* Suspended transport ran three mineral passes. Each collects signed link transfers and donor totals before staging incoming material scaled by donor availability. It subtracts once per donor and commits incoming material before bottom-first settling. Link-parallel writes would race at shared nodes. The experiment leaves these passes, grid boundaries, model parameters and scheduling unchanged.

## Simulation parity

The [link-order regression](../../Assets/Tests/EditMode/GeodesicEnvironmentalCpuParityTests.cs) checks every delta bit and unchanged source concentrations on subdivisions 2 and 5, with dense, sparse, single, inactive and zero-coefficient cases. An initial reference expression differed on both versions. Preserving the float method argument boundary fixed the reference, which then passed [against the baseline](../../work/LocalTesting/20270101-182457-EditMode-cd5d3618/summary.json) and candidate. [EditMode](../../work/LocalTesting/20270101-182518-EditMode-76ca4ee0/summary.json) passed 45 tests. One older scratch test requires a specific disposable workspace and was skipped. The suspended cache comparison including donor limiting, settling and chemistry passed.

[PlayMode](../../work/LocalTesting/20270101-182542-PlayMode-69588294/test-results.xml) passed all three candidate tests including clock ownership and thermal ordering. The [baseline replay](../../work/LocalTesting/20270101-181244-PlayMode-a482fddf/test-results.xml) and candidate produced 80 identical post-publication hashes at 5, 10, 15 and 20 s across five biological steps, two thermal models and two frame groupings. The baseline ownership test was gated. The large rendered world also matched at ticks 1111–1113 (5,555, 5,560 and 5,565 s) in all four runs after timing. The [digest](../../Assets/Scripts/Core/Simulation/GeodesicAuthorityDigest.cs) includes live agents, requests, random streams, dissolved resources, particles, sediment, atmosphere and thermal fields.

## Matched Player runs

Unity 6000.3.29f1, Direct3D 11, Radeon R9 380, 1920 × 1009, VSync off. All runs used seed 123456, startup hash `320465908c6c685df584ff4bb14ff91b`, FixedDemand, 0.5 s biological step, requested 100× and Hydrogen → Fermentation 0.02. Camera counts matched frame counts. Every measured frame advanced one step. The table follows execution order.

| Run and XML | Sim s/wall s, off | P95 off, ms | Max off, ms | Mean Transport, ms/tick | Mean HorizontalMixing, ms/tick | Transport frame P95, ms |
|---|---:|---:|---:|---:|---:|---:|
| [Baseline 1](../../work/LocalTesting/20270101-181911-WindowsPlayer-89aa62e4/test-results.xml) | 8.5700 | 131.02 | 147.89 | 75.53 | 10.98 | 143.13 |
| [Candidate 1](../../work/LocalTesting/20270101-182615-WindowsPlayer-3207b47e/test-results.xml) | 8.4397 | 127.31 | 143.56 | 70.04 | 2.99 | 143.81 |
| [Candidate 2](../../work/LocalTesting/20270101-183025-WindowsPlayer-c8a0caf3/test-results.xml) | 8.5950 | 125.26 | 140.84 | 68.19 | 2.95 | 136.73 |
| [Baseline 2](../../work/LocalTesting/20270101-183423-WindowsPlayer-5412a87e/test-results.xml) | 8.4260 | 133.22 | 147.15 | 75.06 | 11.66 | 141.37 |

Recording off covered 4,953–5,001 s, 96 frames and 10 ticks per run. Mean population was 29,999.98 with 29,521.41 Photo, 12,341 births and deaths each, 102 active and 14,325,315 passive agent slices. Dividing 96 simulated seconds per version by summed wall time gives **8.4974 → 8.5166 sim s/wall s**. Pair changes were −1.52% and +2.01%. The earlier 8.3560 and 132.35 ms were historical context. Using that report’s mean of per-run P95 gives **132.12 → 126.28 ms** here.

The separate marker captures covered 5,001.5–5,031.5 s and 5,401.5–5,551.5 s. An [initial continuous capture](../../work/LocalTesting/20270101-181423-WindowsPlayer-9b3e0528/summary.json) crossed a population collapse and recovery and was excluded in full. Both selected windows maintained 30,000 agents with mean Photo counts of 29,598.82 and 29,593.85. Births and deaths were each 6,751 and 32,072 respectively. Active/passive slices, horizontal evaluations, chemistry candidates and reactions also matched exactly across versions for each window. Each version had 72 transport frames in 720 frames (10%). The completed tick counter classified frames, and marker calls agreed.

### Pooled distributions in milliseconds

Nearest rank over individual samples. Each cell gives baseline → candidate. The marker rows include all children.

| Sample | n per version | Mean | P50 | P95 | P99 | Max |
|---|---:|---:|---:|---:|---:|---:|
| All frames, recording off | 192 | 58.84 → 58.71 | 47.80 → 48.73 | 131.02 → 125.26 | 147.15 → 140.84 | 147.89 → 143.56 |
| All frames, capture | 720 | 57.52 → 57.29 | 47.58 → 47.96 | 128.49 → 123.25 | 135.88 → 130.40 | 146.79 → 145.41 |
| Transport frames, capture | 72 | 129.03 → 123.46 | 128.49 → 123.25 | 141.37 → 136.73 | 146.79 → 145.41 | 146.79 → 145.41 |
| Other frames, capture | 648 | 49.57 → 49.94 | 46.52 → 47.03 | 63.69 → 64.40 | 76.56 → 76.00 | 87.05 → 80.16 |
| Transport marker | 72 | 75.30 → 69.11 | 75.33 → 69.25 | 76.33 → 71.14 | 76.87 → 71.21 | 76.87 → 71.21 |
| HorizontalMixing marker | 72 | 11.32 → 2.97 | 11.32 → 2.88 | 11.97 → 3.70 | 12.93 → 3.79 | 12.93 → 3.79 |

The phase saved 8.35 ms/tick. Other phases offset part of that saving. Chemistry.Scan averaged 16.62 → 17.46 ms/tick, Suspended.CollectOutgoing 13.21 → 13.66 and StageIncoming 10.58 → 10.58 summed over three calls per tick. Every transport frame was slower than every other frame in each capture. The 10 slowest recording-off frames per run also all contained transport. Transport-frame P95 rose slightly in pair one and fell in pair two. With 72 ticks per version P99 equals the maximum. Replaying the same seed twice provides little evidence about rarer spikes.

The existing ignored project `work/P25RequestBuildValidation` hosted the [Player fixture](../../work/P25RequestBuildValidation/work/TransportWindows.cs.txt) and [replay instrumentation](../../work/P25RequestBuildValidation/work/TransportReplay.cs.txt). Its source files were restored after validation. The launcher reports outer repository status. Both baseline builds used resource blob `3b4a3da` and both candidates used `1620f4a`. In the test XML read the test case output once. Negative FRAMES values mark transport, with absolute value in ms. SAMPLES values are inclusive nanoseconds per tick.
