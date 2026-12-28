# E2 ecological parameter sweep

## Design and measurement

E2 is the 16-arm Cartesian product of locomotion mutation and upgrade chances 0.01, 0.1, 0.5 and 1.0, plus the PassiveDrift-only diagnostic arm. The diagnostic uses the same underlying mutation and upgrade rolls as the 0.1 Ä‚â€” 0.5 arm. Its availability mask rejects Amoeboid, Flagellum and Anchored destinations. Planet seed 123456 and biology seed 2032106315 are shared across arms. All arms use the validated Windows Player with one job worker, subdivision 6, unrestricted FixedDemand batching, the 0.5 s biological boundary, 60 s of ordinary prebiotic vent and transport warmup, and 3,600 simulated seconds after the release of 1,000 hydrogenotrophic founders. Ecological telemetry is sampled every 15 simulated seconds. Those sample boundaries split the configured 128-step batches after at most 30 biological boundaries during observation. The configured cap is 30,000 in every arm.

Hydrogenotrophy energy is 4 per reference reaction tick. Photosynthesis energy per COĂ˘â€šâ€š is 0.5, the Hydrogen Ă˘â€ â€™ Photosynthesis inner chance is 0.5, and the Hydrogen Ă˘â€ â€™ Fermentation chance is 0.02. The outer metabolism mutation chance remains 0.2. The controlled baseline enables hydrogenotrophy, photosynthesis, sulfur chemosynthesis and fermentation with zero non-hydrogenotrophic founders. Those settings are common to all arms. [E1 audit and mechanism definitions](GEODESIC_ECOLOGY_EXPERIMENTS.md) Ă‚Â· [Raw E2 matrix](../work/E2/matrix.json)

A successful Hydrogenotrophy Ă˘â€ â€™ Photosynthesis gate event is one independent mutation origin. The analysis verifies that the site counts, cumulative gate successes and final newborn transition counter agree. Site rows are 15-second interval totals tied to the daughterĂ˘â‚¬â„˘s birth cell and layer. The first event is therefore interval-censored. Organism count and occupied cells are separate trajectories. They cannot assign descendants to a unique lineage, but a final occupied-cell count higher than the number of all observed origin cells establishes a lower bound on occupied cells beyond recorded origin cells.

Time-to-cap uses the first sample at 30,000 and its preceding sample. Earlier brief cap visits can go undetected. The estimated time at the cap is trapezoidal integration of the binary sampled-cap indicator. The output also records intervals with both endpoints at the cap and the number of cap samples. These are sample summaries. They cannot verify continuous cap occupancy between samples. Positive photosynthetic population spans are also reported on the sample grid.

The resource monitor samples about once per wall second. Player CPU and working set are associated with the latest emitted population. Host CPU, combined working set and available RAM describe the shared host when that band was present, so multiple bands can share the same host observation. Throughput uses adjacent 15-second scientific samples with both endpoints in the same band. A process could briefly cross a band between sample endpoints. Aggregated individual throughput divides summed simulated time by summed Player runtime. End-to-end throughput includes startup, monitoring and the tail while the last arms finish.

The two manipulated probabilities have distinct meanings. Increasing upgrade chance raises active upgrades conditional on the mutation attempt and the preceding anchor branch. Increasing mutation chance also scales anchoring and any anchored release. Active types already use production chemotactic feedback, consume energy and have different movement and survival dynamics. The PassiveDrift-only arm therefore compares the entire locomotion package with passive inheritance. Exact vent-bottom occupancy is a retention proxy. It excludes nearby cells and reflects movement, births and survival. These comparisons cannot independently identify chemotactic feedback.

## Results by arm

All 17 arms produced natural photosynthetic mutations and had living photosynths at the final sample. Fifteen arms were observed at the population cap. Across all arms there were **22,712 independent origins** in 4,097 scientific samples. Of the origins, 17,023 were in layer 0 and 5,689 in layer 1. Light blocked 75,932 selected candidates and other habitat conditions blocked 850. The first natural origin was detected by 210–495 seconds depending on the arm. In 13 arms, the final occupied-cell count establishes spread beyond the number of cells that ever recorded an origin. This spread statistic cannot assign descendants to source lineages.

All times below are simulated seconds after founder release. First detections are upper ends of 15-second sampling intervals. Cap time is the sample-grid estimate. Horizontal and vertical counts are cumulative dark-to-lit passive hydrogenotroph moves.

| Mutation | Upgrade | First origin by | Independent origins | Origin cells | Passive arrivals H / V | Photo blocks light / other | Photosynth peak / final | First cap by | Estimated cap time |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 0.01 | 0.01 | 405 | 1,917 | 455 | 8,284 / 301 | 3,581 / 14 | 11,564 / 1,263 | 2,010 | 1,597.5 |
| 0.01 | 0.1 | 480 | 814 | 159 | 3,795 / 246 | 4,196 / 17 | 8,251 / 741 | 2,415 | 1,192.5 |
| 0.01 | 0.5 | 495 | 1,360 | 251 | 8,126 / 237 | 4,157 / 22 | 13,796 / 379 | 2,025 | 1,582.5 |
| 0.01 | 1 | 480 | 1,822 | 404 | 5,564 / 285 | 4,099 / 19 | 13,742 / 3,268 | 1,590 | 2,017.5 |
| 0.1 | 0.01 | 285 | 625 | 149 | 2,802 / 282 | 4,534 / 26 | 9,980 / 2,177 | 3,270 | 337.5 |
| 0.1 | 0.1 | 225 | 1,573 | 303 | 1,631 / 171 | 4,200 / 32 | 5,650 / 1,678 | 2,505 | 1,102.5 |
| 0.1 | 0.5 | 225 | 2,463 | 327 | 7,877 / 195 | 4,031 / 13 | 13,343 / 1,018 | 1,995 | 1,612.5 |
| 0.1 | 1 | 210 | 1,022 | 118 | 283 / 49 | 4,538 / 275 | 7,753 / 1,497 | 2,625 | 982.5 |
| 0.5 | 0.01 | 255 | 1,510 | 394 | 6,515 / 293 | 5,406 / 14 | 9,345 / 2,186 | 1,575 | 2,032.5 |
| 0.5 | 0.1 | 255 | 2,036 | 308 | 1,637 / 119 | 4,549 / 26 | 12,990 / 1,497 | 1,605 | 2,002.5 |
| 0.5 | 0.5 | 270 | 223 | 59 | 140 / 14 | 4,808 / 60 | 1,509 / 185 | — | 0 |
| 0.5 | 1 | 255 | 178 | 54 | 78 / 8 | 4,737 / 52 | 1,304 / 91 | — | 0 |
| 1 | 0.01 | 255 | 1,553 | 365 | 4,812 / 386 | 4,578 / 46 | 15,367 / 1,431 | 1,560 | 2,032.5 |
| 1 | 0.1 | 210 | 2,410 | 208 | 186 / 33 | 5,344 / 78 | 6,205 / 2,667 | 2,175 | 1,417.5 |
| 1 | 0.5 | 255 | 397 | 93 | 62 / 9 | 4,837 / 87 | 5,079 / 1,716 | 3,585 | 22.5 |
| 1 | 1 | 315 | 544 | 143 | 39 / 4 | 4,620 / 52 | 4,198 / 1,914 | 3,465 | 142.5 |
| Passive only | — | 405 | 2,265 | 467 | 6,784 / 469 | 3,717 / 17 | 15,719 / 4,155 | 1,170 | 2,422.5 |

[Consolidated arm summary](../work/E2/analysis/arm-summary.json) · [Population, depth and chemistry series](../work/E2/analysis/time-series.csv) · [Mutation origins by age, cell and layer](../work/E2/analysis/mutation-origins.csv)

[Population plots](../work/E2/analysis/population-trajectories.png) · [Hydrogenotroph depth](../work/E2/analysis/hydrogenotroph-depth.png) · [Ocean chemistry](../work/E2/analysis/environmental-trajectories.png) · [Atmospheric inventories](../work/E2/analysis/atmospheric-trajectories.png) · [Origin geography](../work/E2/analysis/mutation-geography.png) · [Origin timing and spread](../work/E2/analysis/origins-and-spread.png)

## Sustained parallel performance

E2 completed **61,200 simulated seconds** across successful arms in **44.3 wall minutes**, including the retry, for **23.0 aggregate simulated seconds per wall second**. The admission limit began at 10 and the peak observed count was 10. The full first pass averaged 70.8% whole-machine CPU. Its peak combined Player working set was 6.75 GiB, with 5.13 GiB of physical RAM available at the lowest sample. Across the aggregated population-tagged host samples, including the later single-Player tail, mean CPU was 60.0%. The overlap of population bands and the natural drop in concurrency during the tail limit comparisons of host CPU by band.

| Population | Arms with speed samples | Pooled individual sim s/wall s | Mean host CPU while present | Median Player working set | Peak Player working set | Median active Players |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Below 5,000 | 17 | 13.77 | 80.7% | 539 MiB | 576 MiB | 10 |
| 5,000–9,999 | 17 | 5.87 | 78.6% | 546 MiB | 622 MiB | 10 |
| 10,000–19,999 | 17 | 4.05 | 74.8% | 616 MiB | 746 MiB | 10 |
| 20,000–30,000 | 15 | 2.08 | 58.6% | 650 MiB | 879 MiB | 7 |

The 20,000–30,000 band was about 6.6× slower per Player than the below-5,000 band under these observed conditions. Mean CPU per Player stayed close to one logical core across bands. The data show heavier per-step work and lower aggregate throughput at high population, with scheduling and workload composition also varying. Seventy intervals with endpoints in different bands were excluded from band throughput estimates. Both attempts contribute performance samples. Each arm contributes one completed scientific trajectory.

One arm, mutation 0.5 and upgrade 0.1, reached the original 25-minute deadline and exited cooperatively. Its last complete sample was at world age 3,465. The failure policy lowered admission from 10 to 8. The queue already had no arms pending. The arm restarted from the original seed in one available slot with a 60-minute deadline and finished. All 228 scientific snapshots in the original prefix, including chemistry, matched the retry. There were no other failed attempts or RAM-pressure reductions. Use a longer per-arm deadline for future near-cap runs on this host.

All original and retry telemetry are retained. The campaign used the validated Player build fingerprint. Post-campaign checks matched 62 production startup and saved-world file hashes and the production PlayerPrefs values. Production defaults were preserved.

[Performance report JSON](../work/E2/analysis/performance.json) · [Population bands CSV](../work/E2/analysis/performance-by-population.csv) · [Process samples](../work/E2/analysis/performance-process-samples.csv) · [Retry prefix check](../work/E2/analysis/retry-prefix-equivalence.json) · [Production isolation check](../work/E2/final-isolation.json) · [Original queue artifacts](../work/E2/run/) · [Retry artifacts](../work/E2/recovery/)

## Scientific interpretation

**Matched passive comparison.** Relative to the active-enabled 0.1 Ä‚â€” 0.5 arm, the passive control had its first recorded origin in (390, 405] seconds versus (210, 225]. By 1,200 seconds the passive control had produced 305 origins and reached the population cap. The active-enabled arm had 11 origins and 5,302 organisms at the same age. Across the full window the active-enabled arm produced 2,463 origins versus 2,265 for the passive control. The passive control produced the larger photosynthetic peak and terminal population (15,719 and 4,155 versus 13,343 and 1,018). The active-enabled arm had 7,877 horizontal and 195 vertical passive arrivals, while the passive control had 6,784 horizontal and 469 vertical arrivals. Passive arrival rates normalized by passive hydrogenotroph exposure were 494 and 268 per million organism-seconds, respectively. These different time courses show an early passive expansion pulse and a later active-enabled origin pulse.

**Upgrade chance at fixed mutation.** At mutation 0.1, increasing upgrade from 0.5 to 1.0 reduced passive arrivals per unit of passive hydrogenotroph exposure from 494 to 98 per million organism-seconds and reduced full-window origins from 2,463 to 1,022. The first origin was observed slightly earlier at upgrade 1.0, and both arms had six origins at 600 seconds. The geography changed too. At upgrade 1.0, 826 of 1,022 origins were in layer 1, compared with 394 of 2,463 at upgrade 0.5. The corresponding peak photosynthetic populations were 7,753 and 13,343. Along the mutation-0.01 row, origin counts were 1,917, 814, 1,360 and 1,822 in ascending upgrade order, so the upgrade effect was non-monotone. The median full-window origin counts by upgrade level across the four mutation settings were 1,532, 1,805, 879 and 783.

**Mutation chance at fixed upgrade.** At upgrade 0.5, increasing mutation from 0.1 to 0.5 reduced full-window origins from 2,463 to 223 and normalized passive arrivals from 494 to 111 per million organism-seconds, even though origin counts by 600 seconds were six and eight. The higher mutation setting also increased mean anchored fraction from 6.7% to 43.8%. Its final hydrogenotroph population was about 69% in layers 3 and 4, compared with 1.8% in the lower-mutation arm. At upgrade 0.01, the full-window origin counts were 1,917, 625, 1,510 and 1,553 as mutation increased from 0.01 to 1.0. Median origins by mutation level across the four upgrade settings were 1,591, 1,298, 867 and 1,049. Changes in passive dispersal, depth, anchoring and population growth travelled together.

**Mechanism and geography.** Reduced passive arrivals and deeper habitat occupancy are consistent with a dispersal bottleneck in some high-motility arms. The matched passive comparison and early landmarks show that this is conditional rather than universal. In the 0.1 Ä‚â€” 0.5 arm, active hydrogenotrophs spent 0.22% of integrated sampled organism time in exact vent-bottom outlet cells, compared with 0.56% for passive hydrogenotrophs. At 0.1 Ä‚â€” 1.0 the proxies were 0.41% and 2.65%. Across all 16 active-enabled arms, the exact-outlet comparisons showed a smaller sampled fraction for active hydrogenotrophs than for passive hydrogenotrophs. Nearby retention and the independent effect of chemotactic steering remain unresolved. Spatial outcomes were also distinct. The matched active-enabled and passive arms used 327 and 467 unique origin cells, with only 11 cells in common on the same planet.

**Chemistry and competition.** Oxygen fell from 397.4 million dissolved inventory units at release to about 294.3 million across arms. Dissolved CO₂ fell from 1.894 billion to about 969.6 million. These common trajectories reflect the shared reservoirs, exchange, chemistry and biology. Final dissolved H₂ varied from 349 to 2,306 inventory units, and dissolved organic carbon varied from 2,139 to 19,532, using concentration × km³ throughout. Methane remained zero in both compartments. Hydrogenotrophy, photosynthesis and fermentation were the only metabolisms with observed living populations. Fermentation reached a sampled peak of 20,435 across the matrix. A single terminal snapshot of a rotating day-night world can also miss exposure. For example, the 0.1 Ä‚â€” 0.5 arm finished with zero currently photo-eligible hydrogenotrophs after recording the strongest completed origin pulse in that comparison. The cap suppresses reproduction trials and therefore changes the opportunities to mutate. Fermentation also changes the composition of a capped population. Interpretation uses common-age landmarks, observed cap exposure, and the full chemistry and population trajectories together.

## E3 confirmation proposal

Use a matched 2 Ä‚â€” 2 slice with mutation chances 0.1 and 0.5 and upgrade chances 0.5 and 1.0, plus the PassiveDrift-only diagnostic paired to 0.1 Ä‚â€” 0.5. Run the five configurations on three new preregistered planet seeds, for 15 arms. Keep every seed common across its five arms and retain the same 3,600-second observation and environmental baseline. The slice directly compares upgrade chance at fixed mutation and mutation chance at fixed upgrade, with the matched passive reference. It targets the strong late divergence in photo origin counts within the active range.

Prespecify time to first natural origin and independent origin counts by 600 and 1,200 seconds, along with full-window origin counts, sample-based persistence and cap exposure. Report both absolute passive arrivals and arrivals per passive hydrogenotroph organism-second. Use within-seed contrasts and show their spread across seeds. Label origin counts measured after a cap visit. The current seeding scheme derives biology RNG from the planet seed, so between-seed variation includes both geography and biological stochasticity.

The stronger mechanistic test for chemotactic retention would pair otherwise identical active arms with steering enabled and disabled, then measure residence near vents and transitions out of vent neighborhoods. That addresses an intervention absent from E2 and distinct from restricting locomotion to PassiveDrift. The 15-arm confirmation was subsequently approved and completed. A separate steering intervention remains a proposal. [E3 confirmation results](GEODESIC_E3_RESULTS.md)

