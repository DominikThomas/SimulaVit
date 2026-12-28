# E3 multi-seed confirmation

## Protocol and eligibility

E3 uses mutation chances 0.1 and 0.5 crossed with upgrade chances 0.5 and 1.0, plus the PassiveDrift-only diagnostic paired to 0.1 × 0.5. The same validated standalone Player and configured production controls as E2 are used. Each arm has 3,600 simulated seconds after the 60-second prebiotic warmup, subdivision 6, 1,000 founders, a 0.5-second biological timestep, 15-second snapshots and a 30,000 cap. All non-treatment configuration fields are checked against the five matching E2 arms. Unity job workers are pinned to one. Random streams are initialized per process, with the biology seed derived from its planet seed and held equal across the five treatments on that world.

The initial seed manifest fixed 283, 6079 and 90217 before observation. Seed 283 failed the production 1,000-founder release check before treatment outcomes could arise. Three attempts confirmed the same startup failure. The first reserve, 418903, passed using the same founder placement rules and 60-second warmup. The scientific comparison uses 6079, 90217 and 418903 plus the five matched archived arms at E2 seed 123456. The failed seed and all partial artifacts are retained. The inference applies to worlds on which the fixed founder procedure can establish the full starting population. [Initial manifest](../work/E3/matrix.json) · [Effective manifest](../work/E3/effective-matrix.json) · [E2 protocol and results](GEODESIC_E2_RESULTS.md)

The admission limit started at eight. The scheduler reduced it to six, then four, then two as the seed-283 checks failed. The five healthy live Players were handed to a five-slot continuation queue with their PIDs, directories and original simulations intact. A separate three-slot queue handled the reserve. When the first adopted arm finished, a missing receipt directory caused the continuation supervisor to exit. Its validated result was retained. The other four Players exited cooperatively, and their replacement attempts restarted from the original seeds with the same requests. The queue now creates the receipt directories before adopting Players. Aggregate admission stayed at eight or fewer. The per-arm deadline was 90 wall minutes, based on the near-cap E2 workload. [Supervisor handoff](../work/E3/run/handoff.json)

## Analysis definitions

- An origin is one successful Hydrogenotrophy → Photosynthesis birth. The first origin is recorded within a 15-second interval. Origin supply is measured separately in the initial 0–600 s, middle 600–1,200 s and late 1,200–3,600 s phases. Initial and late paired gaps are also compared per 600 simulated seconds to avoid confounding interval length. Origin counts per million photo-eligible hydrogenotroph organism-seconds use integrated sampled exposure. This is a population-level rate. It depends on birth opportunities, mutation selection, habitat and sampling.
- Aggregate establishment is indicated by the first sample with at least 100 photosynths and by persistence on the sample grid. Growth is summarized using time-weighted abundance, peaks, final abundance and births that retained the photosynthetic parent metabolism. Inherited births and new origins are counted separately. The ratio of final abundance to cumulative origins has no lineage-survival interpretation.
- Per-metabolism births are reconstructed from the population change plus observed deaths. The reconstructed totals are checked against cumulative birth counts at every interval. Subtracting final-newborn metabolism transitions yields births retaining their parent's metabolism. Births and deaths cannot be assigned exhaustively to locomotion type from this Player's telemetry. The locomotion transition counters cover births that changed locomotion. Population snapshots provide abundance, persistence and habitat exposure by type.
- Layers 0 and 1 can receive light and are counted as photic-capable layers, including during darkness. The sampled photosynthesis-eligible hydrogenotroph measure includes actual light and the other habitat gates. Passive arrivals count dark-to-lit movement. Per-organism residence time and lineage histories are unavailable. Exact vent-bottom outlet occupancy is an exact-site sample proxy for retention. It does not measure nearby residence.
- Cap exposure uses trapezoidal integration of the sampled cap indicator. Cap-time brackets and pre-cap comparisons use the first observed cap sample. Brief visits between snapshots may be missed. Paired comparisons also use the common prefix through the first observed cap in either arm. Chemistry interpretation pairs ocean and atmosphere inventories with vent-bottom concentration proxies. Occupied cells and abundances indicate co-location at sample times. They cannot reconstruct local resource competition.
- Geographic origins describe birth sites. Occupied-cell counts are separate full-population measurements. An excess of occupied cells over all recorded origin cells gives a lower bound on occupied cells beyond recorded origin sites. It cannot identify which lineages spread there. Coordinates describe each generated world, with geographic comparisons made within a world.

Paired differences are computed within each seed. The summary gives raw differences, medians, ranges and counts of positive, negative and zero signs for E3 alone and for E3 combined with matched E2 cases. No outcome is pooled over seed before its pairing is evaluated.


## Individual results

The five matched E2 arms are shown alongside the 15 E3 arms. First-origin time is the end of the enclosing 15-second interval after founder release. Mean abundance is the time integral of sampled abundance divided by 3,600 seconds. Arrivals are normalized per million passive hydrogenotroph organism-seconds.

| Seed | Mutation × upgrade | First origin by s | Origins by 600 s | Full origins | Normalized arrivals | Mean photosynths | Peak / final photosynths | Sample-grid cap fraction |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 123456 · E2 | 0.1 × 0.5 | 225 | 6 | 2,463 | 493.6 | 1,350.7 | 13,343 / 1,018 | 44.8% |
| 123456 · E2 | 0.1 × 1.0 | 210 | 6 | 1,022 | 98.1 | 649.3 | 7,753 / 1,497 | 27.3% |
| 123456 · E2 | 0.5 × 0.5 | 270 | 8 | 223 | 111.4 | 158.9 | 1,509 / 185 | 0.0% |
| 123456 · E2 | 0.5 × 1.0 | 255 | 8 | 178 | 113.0 | 108.4 | 1,304 / 91 | 0.0% |
| 123456 · E2 | Passive only | 405 | 4 | 2,265 | 268.2 | 1,554.2 | 15,719 / 4,155 | 67.3% |
| 6079 | 0.1 × 0.5 | 225 | 17 | 3,604 | 381.7 | 1,608.4 | 9,713 / 2,109 | 74.4% |
| 90217 | 0.1 × 0.5 | 135 | 49 | 3,538 | 573.8 | 2,147.1 | 13,294 / 1,747 | 69.0% |
| 6079 | 0.1 × 1.0 | 240 | 15 | 2,222 | 200.8 | 1,057.5 | 5,689 / 1,106 | 49.4% |
| 90217 | 0.1 × 1.0 | 135 | 50 | 3,856 | 529.7 | 1,707.1 | 6,515 / 1,752 | 70.2% |
| 6079 | 0.5 × 0.5 | 180 | 18 | 3,339 | 372.9 | 1,364.4 | 8,095 / 2,223 | 69.4% |
| 90217 | 0.5 × 0.5 | 135 | 60 | 2,814 | 287.1 | 1,473.5 | 11,360 / 1,558 | 66.9% |
| 6079 | 0.5 × 1.0 | 240 | 20 | 1,986 | 202.0 | 981.2 | 2,921 / 1,393 | 56.0% |
| 90217 | 0.5 × 1.0 | 135 | 64 | 3,631 | 365.5 | 1,062.9 | 6,378 / 1,583 | 57.3% |
| 6079 | Passive only | 225 | 14 | 3,507 | 502.7 | 1,909.1 | 11,279 / 2,192 | 76.9% |
| 90217 | Passive only | 135 | 36 | 3,854 | 529.6 | 3,248.1 | 15,090 / 1,984 | 70.2% |
| 418903 | 0.1 × 0.5 | 180 | 4 | 1,902 | 301.2 | 1,081.3 | 13,029 / 1,818 | 29.8% |
| 418903 | 0.1 × 1.0 | 315 | 3 | 1,771 | 377.6 | 1,707.7 | 16,171 / 1,483 | 52.7% |
| 418903 | 0.5 × 0.5 | 240 | 3 | 2,276 | 364.6 | 700.3 | 7,779 / 823 | 35.6% |
| 418903 | 0.5 × 1.0 | 225 | 5 | 3,640 | 447.8 | 1,063.7 | 8,043 / 872 | 59.8% |
| 418903 | Passive only | 180 | 5 | 1,270 | 294.1 | 1,439.9 | 19,555 / 880 | 49.8% |


## Paired world differences

Differences use higher upgrade minus lower upgrade at fixed mutation and passive-only minus the matched active-enabled control. Late gap change is the absolute late origin difference per 600 simulated seconds minus the absolute initial origin difference. Positive values indicate more divergence later.

| Seed | Contrast | Δ normalized arrivals | Δ initial origins | Δ full origins | Late gap change | Δ mean photosynths | Δ origins through common cap prefix |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 123456 · E2 | Higher upgrade at mutation 0.1 | -395.5 | +0 | -1,441 | +363.5 | -701.4 | -301 |
| 6079 | Higher upgrade at mutation 0.1 | -180.9 | -2 | -1,382 | +204.2 | -550.9 | -323 |
| 90217 | Higher upgrade at mutation 0.1 | -44.1 | +1 | +318 | +19.8 | -439.9 | +429 |
| 418903 | Higher upgrade at mutation 0.1 | +76.4 | -1 | -131 | +31.2 | +626.4 | +266 |
| 123456 · E2 | Higher upgrade at mutation 0.5 | +1.6 | +0 | -45 | +9.2 | -50.4 | -45 |
| 6079 | Higher upgrade at mutation 0.5 | -170.9 | +2 | -1,353 | +176.2 | -383.2 | -535 |
| 90217 | Higher upgrade at mutation 0.5 | +78.4 | +4 | +817 | +327.8 | -410.7 | -510 |
| 418903 | Higher upgrade at mutation 0.5 | +83.2 | +2 | +1,364 | +325.0 | +363.4 | +653 |
| 123456 · E2 | Passive minus matched active | -225.4 | -2 | -198 | +121.0 | +203.5 | +288 |
| 6079 | Passive minus matched active | +121.1 | -3 | -97 | +64.5 | +300.7 | +542 |
| 90217 | Passive minus matched active | -44.2 | -13 | +316 | +49.0 | +1,101.0 | +304 |
| 418903 | Passive minus matched active | -7.1 | +1 | -632 | +157.0 | +358.5 | +185 |


The median and range below are calculated from the paired seed differences. Direction counts are negative, zero and positive in that order. The E3 column excludes the archived E2 world.

| Contrast | Metric | E3 median (range), signs | E2 + E3 median (range), signs |
| --- | --- | --- | --- |
| Higher upgrade at mutation 0.1 | Normalized arrivals | -44.1 (-180.9 to +76.4), 2/0/1 | -112.5 (-395.5 to +76.4), 3/0/1 |
| Higher upgrade at mutation 0.1 | Full origins | -131.0 (-1,382.0 to +318.0), 2/0/1 | -756.5 (-1,441.0 to +318.0), 3/0/1 |
| Higher upgrade at mutation 0.1 | Mean photosynths | -439.9 (-550.9 to +626.4), 2/0/1 | -495.4 (-701.4 to +626.4), 3/0/1 |
| Higher upgrade at mutation 0.1 | Late gap change | +31.2 (+19.8 to +204.2), 0/0/3 | +117.8 (+19.8 to +363.5), 0/0/4 |
| Higher upgrade at mutation 0.5 | Normalized arrivals | +78.4 (-170.9 to +83.2), 1/0/2 | +40.0 (-170.9 to +83.2), 1/0/3 |
| Higher upgrade at mutation 0.5 | Full origins | +817.0 (-1,353.0 to +1,364.0), 1/0/2 | +386.0 (-1,353.0 to +1,364.0), 2/0/2 |
| Higher upgrade at mutation 0.5 | Mean photosynths | -383.2 (-410.7 to +363.4), 2/0/1 | -216.8 (-410.7 to +363.4), 3/0/1 |
| Higher upgrade at mutation 0.5 | Late gap change | +325.0 (+176.2 to +327.8), 0/0/3 | +250.6 (+9.2 to +327.8), 0/0/4 |
| Passive minus matched active | Normalized arrivals | -7.1 (-44.2 to +121.1), 2/0/1 | -25.7 (-225.4 to +121.1), 3/0/1 |
| Passive minus matched active | Full origins | -97.0 (-632.0 to +316.0), 2/0/1 | -147.5 (-632.0 to +316.0), 3/0/1 |
| Passive minus matched active | Mean photosynths | +358.5 (+300.7 to +1,101.0), 0/0/3 | +329.6 (+203.5 to +1,101.0), 0/0/4 |
| Passive minus matched active | Late gap change | +64.5 (+49.0 to +157.0), 0/0/3 | +92.8 (+49.0 to +157.0), 0/0/4 |


[Combined 20-arm summary](../work/E3/analysis/arm-summary.json) · [Paired differences CSV](../work/E3/analysis/paired-differences.csv) · [Paired and treatment summary JSON](../work/E3/analysis/paired-and-treatment-summary.json) · [Exact outlet occupancy](../work/E3/analysis/exact-outlet-occupancy.csv)

[Photosynthetic trajectories](../work/E3/analysis/photosynthesis-trajectories.png) · [Paired effects](../work/E3/analysis/paired-effects.png) · [Mutation geography](../work/E3/analysis/mutation-geography.png) · [Mutation site rows](../work/E3/analysis/mutation-origins.csv) · [Expanded time series](../work/E3/analysis/time-series.csv) · [Metabolism births and deaths](../work/E3/analysis/metabolism-birth-and-death-intervals.csv)

## Findings and interpretation

1. **Higher upgrade did not consistently reduce normalized passive arrivals.** At mutation 0.1, arrivals fell in two of three E3 seeds, with differences of −180.9, −44.1 and +76.4 per million passive hydrogenotroph organism-seconds. Including E2 gives three declines in four worlds. At mutation 0.5, the E3 differences were −170.9, +78.4 and +83.2. E2 also increased slightly at this setting, giving three increases in four worlds. Across the two mutation settings, the six E3 comparisons split evenly between declines and increases. These are matched effects of the configured upgrade probability in the full model. They leave the contributions of subtype turnover, anchoring, movement costs and steering unresolved.

2. **Origin divergence reproduced as a late phenomenon over the sampled windows.** For both fixed-mutation upgrade contrasts, every E3 comparison had a larger absolute difference per 600 simulated seconds during 1,200–3,600 s than during 0–600 s. This also held in both matched E2 comparisons. Initial upgrade differences were at most four origins per E3 pair. Full-window differences ranged from −1,382 to +1,364. The sign of late divergence varied by world. All 15 E3 arms were sampled at the 30,000 cap, and common-prefix comparisons sometimes reversed the full-window result. The timing pattern therefore reproduces, while the independent roles of changing habitat, demography and cap-limited mutation opportunity remain unresolved.

3. **Passive-only increased average and peak photosynthetic abundance in all three E3 worlds and the matched E2 world.** The E3 median gain in time-weighted abundance was **358.5 organisms**, range **300.7–1,101.0**. Origin supply was lower in two of the three E3 worlds and in three of four worlds after adding E2. On seed 90217, the passive arm produced 316 more origins. It also produced 14,962 more photosynthetic births that retained the parent metabolism and 15,041 more photosynthetic deaths. On 418903, passive-only exceeded the 100-photosynth threshold earlier and had a higher mean and peak, yet finished with 938 fewer photosynths. Across the four worlds the passive control produced more origins through the common first-cap prefix, then finished with fewer origins in three worlds. Abundance, turnover and timing explain more of this pattern than any terminal snapshot.

4. **Lower active occupancy at exact vent-bottom outlets reproduced.** The integrated active fraction was lower than the passive fraction in **12 of 12 E3 active-enabled arms**, and in **16 of 16** across E2 and E3. The E3 median within-arm difference was **−0.71 percentage points**, with a range from **−2.36 to −0.09**. This supports a difference in the exact-site occupancy proxy. The original hypothesis about retention in the surrounding vent neighborhood and the independent effect of chemotaxis remain inconclusive.

Increasing mutation from 0.1 to 0.5 reduced time-weighted photosynthetic abundance at each fixed upgrade level in every E3 world and in E2. Full-window origin counts changed direction across worlds. This common abundance result is distinct from a consistent mutation-supply effect. The mutation setting also changes anchoring, which makes the observed response a combined effect of several locomotion pathways.

**Exposure and resource context.** The passive arm had lower mean sampled hydrogenotrophs per occupied ocean cell in all four worlds, with a median difference of −2.04 organisms per occupied cell. Its sampled vent-bottom H₂ concentration was slightly higher in each of the four pairs. These patterns are consistent with differences in local crowding and habitat use. They do not identify organism-level competition or reaction rates. Passive-only had lower origins per million photo-eligible hydrogenotroph organism-seconds in three of four worlds. At mutation 0.1, higher upgrade lowered total origins in three of four worlds, while origins per eligible organism-second rose in three. Eligibility exposure and the rate of realized origins conditional on that exposure can move separately. Eligible organism-seconds are also influenced by sun, temperature, growth and cap exposure.

**Establishment and spread.** The 15 E3 arms recorded 43,210 birth-site origin events. Six arms had final photosynthetic cell occupancy exceeding the total number of recorded origin cells. This establishes some spread beyond origin sites, with full geography shown separately for each world. Sampled photosynthetic abundance by locomotion type and photic-layer exposure are in the arm summary. Direct origin-lineage persistence and individual residence histories remain unobserved, and no ratio of final abundance to cumulative origins was used as a survival measure.

## Execution evidence

All 15 E3 arms produced 241 scientific snapshots through 3,600 seconds after founder release. Five matched E2 arms bring the combined analysis to 20 arms on four worlds. The three E3 planet and derived biology seed pairs were **6079 / 1623835960**, **90217 / 601675868** and **418903 / 874626346**. The E2 pair was **123456 / 2032106315**. All five arms in each seed block matched at the founder-release scientific snapshot. All 772 retained snapshots from four interrupted runs matched their completed same-seed replays, including chemistry. The final profile check matched 62 production startup and saved-world files and the production PlayerPrefs values.

The E3 campaign completed 54,000 successful simulated seconds in **74.7 wall minutes** including the handoff and restarts, for **12.05 aggregate simulated seconds per wall second**. Peak monitored concurrency was eight. Peak sampled combined Player working set was **6.18 GiB**, and the lowest available physical RAM was **4.15 GiB**. Mean sampled whole-machine CPU during monitored occupied-world windows was **54.7%**. Pooled individual throughput across the below-5,000, 5,000–9,999, 10,000–19,999 and 20,000–30,000 population bands was **17.79×, 6.55×, 4.00× and 1.77×** respectively. The band data include the interrupted work, and the successful-seconds rate excludes partial simulation progress. The successful continuation and reserve phases had no physics or deadline failures.

[Performance summary](../work/E3/analysis/performance.json) · [Population-band performance](../work/E3/analysis/performance-by-population.csv) · [Replay equivalence](../work/E3/analysis/replay-prefix-equivalence.json) · [Final production isolation](../work/E3/final-isolation.json) · [Original attempts](../work/E3/run/) · [Continuation and confirmations](../work/E3/continuation/) · [Reserve runs](../work/E3/reserve/)

## Subsequent experiments

Prioritize a matched steering-enabled versus steering-disabled experiment at fixed locomotion mutation and upgrade settings on several already feasible seeds. Prespecify near-vent neighborhoods and measure entry, exit and accumulated exposure alongside the existing exact-outlet proxy. Add lightweight counters for eligible division trials by parent metabolism, locomotion and habitat. If measuring the fate of independent origins, add lineage labels at successful mutations and count descendant births, deaths and occupied cells by lineage. Use both a common window through the first observed cap in either arm and the full observation horizon. These subsequent experiments remain proposals.
