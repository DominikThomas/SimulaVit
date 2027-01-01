# Parallel ocean chemistry in the Windows Player

Against the [HorizontalMixing baseline](Ocean-Transport-Hitches.md) at `ed2932c`, parallel chemistry saved **12.82 ms per scan and 11.65 ms per full transport tick**. Recording-off whole-frame P95 fell in both pairs. Aggregate throughput fell 1.12%, with opposite signs in the two pairs. The hitch improvement reproduced. These runs do not establish throughput parity.

## What runs in parallel

[Resource writeback](../../Assets/Scripts/Planet/Environment/ResourceSimulation/GeodesicOceanResourceField.cs) visits each active node once, appending nodes with complete reactant pairs to a packed list in their original order. DenseFallbackTicks counts ticks where every active node qualified. Both dense and sparse ticks use the same list. All 46 measured ticks per run were dense, including the 10 recording-off ticks. Every tick processed 101,169 candidates and all 101,169 reacted.

[Chemistry.Scan](../../Assets/Scripts/Planet/Environment/ResourceSimulation/GeodesicAbioticChemistry.cs) partitions the list into contiguous ranges of 2,048 candidates, giving 50 ranges in this world. The managed Parallel.For used by horizontal mixing also dispatches chemistry. A single range runs serially, as do WebGL Player scans. The range size is a scheduling heuristic. Workers read four dissolved concentrations and physical volume, perform the original double-precision oxidation then FeS precipitation, and write the four concentrations and three [suspended mineral inventories](../../Assets/Scripts/Planet/Environment/ResourceSimulation/GeodesicOceanSuspendedField.cs) only at their assigned nodes. No reaction reads another node. Each range owns its integer counters and variation flags.

After the join the main thread combines counts and sets the sticky resource variation flags. It adds suspended production, cumulative reaction inventories and visual iron memory in exact candidate order. A column can span two ranges. Per-range floating-point sums would change rounding. The reusable five-double result buffer occupies about 3.86 MiB at 101,169 candidates, plus a small array of range counters. Scratch grows with demand and resets with the world. The managed dispatch can allocate.

The five-second transport cadence, candidate predicate, visual decay, mixing, settling and publication sequence are unchanged. Existing particles move before chemistry. Fresh precipitates wait for the next tick. Biology at the deadline sees the preceding publication. Resources publish before thermal forcing on ties. The next biological slice sees the new chemistry state.

## Correctness

* [Candidate EditMode](../../work/LocalTesting/20270101-190813-EditMode-61b1ccd6/summary.json) passed 90/90, including sulfur metabolism and suspended mineral checks. [Candidate PlayMode](../../work/LocalTesting/20270101-190839-PlayMode-5ed53b02/summary.json) passed 3/3 including clock ownership and thermal ordering.
* The [extended transport replay](../../Assets/Tests/EditMode/GeodesicEnvironmentalCpuParityTests.cs) matched [baseline](../../work/LocalTesting/20270101-190615-EditMode-80b7a5e3/test-results.xml) and [candidate](../../work/LocalTesting/20270101-190813-EditMode-61b1ccd6/test-results.xml) hashes at all six ticks. It uses 28,728 dense candidates, 9,576 sparse candidates, 14,364 anoxic candidates with precipitation disabled, zero, one and a return to dense. This covers stale scratch, oxygen limitation, shared columns, flags, counts and iron/sulfur conservation. The hashes include dissolved, suspended, deposited and sediment inventories, chemistry totals and column memory.
* The [mixed-world baseline](../../work/LocalTesting/20270101-190640-PlayMode-eee8a941/test-results.xml) and [candidate](../../work/LocalTesting/20270101-190839-PlayMode-5ed53b02/test-results.xml) matched all 80 post-publication hashes across five biological steps, two thermal models, two frame groupings and four deadlines.
* All four Players matched at 5,555, 5,560 and 5,565 s after timing. The [authority digest](../../Assets/Scripts/Core/Simulation/GeodesicAuthorityDigest.cs) covers live agents, requests, random streams, atmospheric, thermal and resource state. A second digest covered chemistry totals, recent iron memory, variation flags, dense ticks and processed nodes.

## Matched rendered runs

Unity 6000.3.29f1, Direct3D 11, Radeon R9 380, 1920 × 1009, VSync off. All four runs used startup hash `320465908c6c685df584ff4bb14ff91b`, seed 123456, FixedDemand, a 0.5 s biological step, requested 100× and Hydrogen → Fermentation 0.02. Camera counts matched frame counts. Every measured frame advanced one step.

| Execution order and XML | Sim s/wall s off | P95 off, ms | Scan ms/tick | Transport ms/tick | Transport frame mean, ms | Transport frame P95, ms |
|---|---:|---:|---:|---:|---:|---:|
| [Baseline 1](../../work/LocalTesting/20270101-190929-WindowsPlayer-70837fb2/test-results.xml) | 8.5550 | 125.70 | 16.60 | 67.11 | 121.21 | 140.05 |
| [Candidate 1](../../work/LocalTesting/20270101-191348-WindowsPlayer-04d7f07e/test-results.xml) | 8.3093 | 115.01 | 4.19 | 56.22 | 114.07 | 128.97 |
| [Candidate 2](../../work/LocalTesting/20270101-191901-WindowsPlayer-73d0735d/test-results.xml) | 8.6104 | 114.43 | 4.21 | 55.97 | 110.12 | 122.77 |
| [Baseline 2](../../work/LocalTesting/20270101-192243-WindowsPlayer-cdaeb154/test-results.xml) | 8.5503 | 126.66 | 17.44 | 68.38 | 122.95 | 138.46 |

With recording off, 4,953–5,001 s covered 96 frames per run. Mean population was 29,999.98 with 29,521.41 Photo, 12,341 births and deaths each, 102 active and 14,325,315 passive slices. Summed simulated time divided by total wall time gave **8.5526 → 8.4572 sim s/wall s** (−2.87% then +0.70%). Mean per-run P95, following the prior benchmark, was **126.18 → 114.72 ms**. Pooled nearest-rank P95 across 192 frames per version was 125.70 → 114.69 ms. The 20 transport frames averaged 125.12 → 114.08 ms. The other 172 averaged 50.71 → 52.73 ms, offsetting the savings. The cause of the latter difference is unresolved.

Separate marker captures used 5,001.5–5,031.5 s and 5,401.5–5,551.5 s. Both windows held 30,000 agents with 29,598.82 and 29,593.85 mean Photo, respectively. All versions matched 6,751 and 32,072 births and equal deaths, movement counts, 1,768,002 horizontal evaluations per tick and 1,041,422 and 5,199,359 chemistry reactions per window. Each version recorded **72 transport frames in 720 frames**. Completed tick counts agreed with scan and transport marker calls.

| Pooled capture, ms | n per version | Mean | P50 | P95 | P99 / max |
|---|---:|---:|---:|---:|---:|
| Chemistry.Scan | 72 | 17.02 → 4.20 | 16.87 → 4.18 | 17.58 → 4.45 | 19.11 → 5.14 |
| Transport | 72 | 67.745 → 56.096 | 67.71 → 55.97 | 69.11 → 57.69 | 69.93 → 59.61 |
| Whole transport frame | 72 | 122.08 → 112.10 | 121.05 → 110.59 | 138.46 → 128.31 | 143.35 → 138.49 |

The inclusive candidate scan contains 2.51 ms for node ranges including dispatch, result staging and synchronous completion, and 1.68 ms for the ordered merge. Wait alone was not isolated. The Transport marker includes the whole scan. Recurring diagnostics follow that marker and count toward frame time. All 72 slowest frames in each capture contained transport. With 72 ticks, nearest-rank P99 equals the maximum. Replaying a single seed twice gives limited evidence about rarer spikes.

The existing ignored project `work/P25RequestBuildValidation` hosted the [Player fixture](../../work/P25RequestBuildValidation/work/ParallelChemistryWindows.cs.txt) and [mixed-world replay](../../work/P25RequestBuildValidation/work/TransportReplay.cs.txt). Its source files were restored. The launcher reports outer repository status. Both baselines used chemistry and suspended field blobs `a2d7570` and `280f7d2`, both candidates `b4fdabe` and `42e3b43`. Read each test case output once. Negative FRAMES values denote transport and their magnitude is ms. SAMPLES values are inclusive ns per tick.
