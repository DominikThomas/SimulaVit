# H3.1 · River presentation continuity and grade correction

## Decision

The correction joins **36 lake outlet caps** to their actual receiving river strips and reduces ordinary post-fit grade violations from **15 to 12**. All previously verified ocean and bed contacts survived. The **26 direct ocean misses** remain. The evidence supports a focused follow-up on the interaction between the masked shoreline and the final descending approach. H4.1 remains a separate terrain research proposal.

## Baseline and evidence

The active branch is `codex/implement-geodesic-planet-prototype-mode` at `1eec5bdb7c883bf59a8e831cb0d92be1af524695`. The working tree began with the preserved H3.0 diagnostics, documentation and research imports. There were no intervening commits. The control is the H3.0 presentation path and the archived geometry. The candidate uses the same scene, startup profile `Terrain_Audit_NoInfill`, Unity 6000.3.29f1, seeds 123456 and 283, simulation L6, render L7, radius 8, river multiplier 2, visibility fraction 0.05, and disabled geological infill and coastal correction. Diagnostic previews bypass staged persistent snapshots in both arms. [H3.0 baseline](NATIVE_HYDROLOGY_VALIDATION_H3.md) · [H1](INDEPENDENT_TERRAIN_HYDROLOGY_AUDIT.md) · [H2](GUARDED_POST_CARVE_EXPERIMENT.md)

## Root causes and correction

**Ocean outlets.** H3.0 counted 26 shell misses in 339 direct L7 contact checks, split 10 ordinary, 9 lake and 7 corridor. At these endpoints the same-component water-fan query failed. This describes the observed shell mismatch. It does not show that the logical receiver is wrong or that a traversable path to that fan exists. The old fitter accepts the first retained-edge result or the nearest shallow mapped-cell result. A TIN coast can precede the L6 water fan on an exposed shelf, and the shell may be below the analytical radius. A seemingly viable candidate can also clip beneath the surface after its final projection or fail the exposed-approach test.

**Grade.** H3.0 recorded 15 ordinary routes that gained a material interpolated uphill step after fitting, among 160 fitted direct ordinary routes. The original validation runs before the fitter adds or trims a tail. The old search caps shelf relief without requiring a downhill tail. The candidate rebuilds the existing facet-sampled tail, reprojects its centreline, verifies the same rendered ocean component and an exposed approach, and checks interpolated grade on the drape surface and on the original completed surface when they differ. Rejected fits can try other retained-edge or mapped-cell witnesses and up to eight existing approach stations within half the original search distance. If it finds no valid replacement, the fitter retains the inherited path and reports a grade conflict separately from geometric contact. The earlier attempt to discard such fits lost valid shoreline contacts and was rejected. The supplementary shoreline fitter used by corridor selection and the legacy geometry used to publish ordinary mouth metadata remain independent of this presentation choice.

**Bed handoffs.** All 135 H3.0 L7 failures among 1,399 measured bed-receiver links were on lake outlet routes. Across those failures, 36 nearest points were within 0.00002 planet units laterally. Several exact join rays differed by about 0.0001 in radius. A lake outlet can now take its cap height from the already-emitted centerline of its authorized receiving river. The candidate must share the ray within contact tolerance, remain supported near the physical surface and satisfy the existing vertical allowance at the incoming approach. The cap keeps its routing direction and ribbon width. The bed footprint, collider and interior route remain intact.

Many larger misses are a different problem. `TinLakeFlowNode.JoinNetwork` records where the lake outlet actually connects to an existing channel, while `DownstreamLakeId` can be inherited through that channel. The former should identify the immediate geometric receiver. The outlet audit now follows this immediate river join while retaining the original storage/delivery graph and its snapshots. It still tests emitted receiver triangles. New contacts from this receiver correction are tabulated separately from repaired geometry. A failed audit is kept when the intervening river itself lacks a supporting contact.

**Cache.** The stage-6 river presentation algorithm identity advances with these mesh and contact semantics. The physical, terrain, lake routing and corridor snapshots retain their existing formats and keys. The completed audit verifies the geometric receiver against the same `JoinNetwork` data on restore.

## Matched native results

| Matched L7 seed | Direct ocean gaps / checks, A → B | Historical bed-labelled cohort gaps / checks, A → B | Immediate receiver only | Real cap repairs | Ordinary material rises, A → B |
| --- | ---: | ---: | ---: | ---: | ---: |
| 123456 | 18/175 → 18/175 | 85/775 → 0/775 | 67 | 18 | 6 → 5 |
| 283 | 8/164 → 8/164 | 50/624 → 1/624 | 31 | 18 | 9 → 7 |
| Total | **26/339 → 26/339** | **135/1,399 → 1/1,399** | **98** | **36** | **15 → 12** |

A and B use identical thresholds and matched route IDs. The historical bed-labelled cohort keeps H3.0's original selection of outlets whose logical link names a lake. The receiver-only control applied the corrected immediate receiver identity without moving the cap. The 98 links already touched the intervening river. They are diagnostic reclassifications. The 36 additional links still missed their corrected receiver until the cap height was aligned. The candidate kept all previously valid shoreline and bed contacts and the original emitted route cohort. The sole remaining true bed handoff in this cohort is `lake:79819 → lake:1271` on 283, with 0.07118 units of separation. The bed router independently reports that it found no interior path for basin 1271. A neighbouring ribbon is insufficient evidence to substitute a crossing.

The missing ocean contacts all remained outside the intended masked water query. On 123456, one lake outlet also recorded that a proposed supported contact failed the downhill gate. For the other 25 misses, absence of the expected shell at the emitted direction is established, while the feasibility of an approach beyond the bounded witness search remains open. The candidate approves alternatives only when the projected approach and existing material grade test both pass. It improved `network:1220` on 123456 from +0.0010204 to +0.00034665, and `network:324` and `network:844` on 283 from +0.0010856 and +0.0012083 to +0.00033851 and +0.00038353. All three kept contact under the same retained-shell and exposed-approach rule. This rule compares the shell with terrain at the cap direction, rather than proving a polygon intersection between the two displayed water surfaces. The seed 123456 repaired grade case has a wet margin of 0.000268 with a nominal ribbon offset of 0.000300. The material limits were 0.00045020 and 0.00041193. The large +0.010397 climb at `network:1243` remains flagged. Its earlier forced fallback to the unfitted line was rejected because it lost the rendered shoreline connection. Other inherited grade conflicts on lake and corridor outlets retain their own audit reason. Their measurements do not join the ordinary-route grade denominator.

### Representative downstream chains

- Seed 123456 `network:375` and `network:16` both join `network:11`. Each branch meets its receiver. The shared final water-shell contact still fails. Its peak sampled runoff is about 26 times the extraction threshold.
- Seed 123456 `network:1648 → lake:33586 → lake:33895 → network:1576 → corridor:135066 → ocean` provides a passing storage, river and corridor control. Where a physical river join intervenes, use the immediate emitted receiver for geometric traversal and keep the original logical lake for ownership.
- Seed 283 `network:1373` reaches the converted-bed inlet and eventually `lake:67889`. At the latter's discharge point the authorized first receiver is `network:855`. The former apparent miss persisted as a 0.000111-unit gap on that actual receiver until the cap correction. `network:113 → network:20 → basin:52479` remains a valid inland termination.

The emitted counts stayed at 2,663 reaches for 123456 and 2,396 for 283. Total arc length was 555.70 → 555.79 and 463.88 → 463.70 planet units, respectively. No discrete reach was removed. The small length changes come from alternate mouth tails, while junction cap adjustments preserve the centerline direction. High-flow starts use the same source facet and twice the extraction threshold. Centreline traversal follows only verified handoffs, trims the receiver at the actual entry, and stops at unresolved links. It credits no unrendered lake-water distance.

| Seed | Matched emitted high-flow sources | Also high-flow but without an ordinary ribbon in either arm | Verified sea / closed / gap / unresolved, A → B | 90th-percentile connected centerline length, A → B |
| --- | ---: | ---: | --- | ---: |
| 123456 | 525 | 286 | 145 / 302 / 78 / 0 → 178 / 324 / 23 / 0 | 2.013 → 4.829 |
| 283 | 504 | 253 | 42 / 450 / 10 / 2 → 42 / 460 / 0 / 2 | 1.091 → 1.172 |

These chain measures combine better receiver attribution with real seam repairs. Their increase describes more of the existing network becoming verifiable. The two added tables tally the new proof and geometric changes separately. [Compact results CSV](../Research/H31/results.csv) · [Matched route ledger](../Research/H31/evidence/matched-summary.json) · [Control archive](../work/H31/matched-before/20261225-225432-d101fe45/campaign.json) · [Candidate archive](../work/H31/matched-after/20261225-225135-e6c3186b/campaign.json) · [Receiver-only control for the bed comparison](../work/H31/after/20261225-224630-4d7b42e6/campaign.json)

## Representative views

Both arms used the same `PlanetScene` camera, site coordinates, FOV 35°, and the existing directional light set to a reproducible daylight angle for each site. Capture resolution was 640×480. Normal views use the game's terrain, ocean and ribbon materials. The diagnostic pairs add the existing coastal overlays and a white marker at the selected witness. Visual replay verifies the measured terrain, topology and ocean-mask fingerprints. [View plan](../Research/H31/view-sites.json)

- View 09 focuses on `lake:111433 → network:1405` on seed 123456. The 0.0001067-unit vertical separation measured after matching the proper receiver is zero after cap alignment. Both views look continuous at the same local station. The height change is smaller than the rasterized footprint at this zoom and adds no connector.
- View 06 focuses on `lake:82680`, which already meets `network:1348`. The old 0.481-unit gap referred to a different receiver across the composed bed. The route appears unchanged at the comparison camera.
- View 04 shows the existing gap on high-flow `network:11`, including the approaches from `network:375` and `network:16`. The shore miss remains visible. The fitting search found no supported descending route from its permitted witnesses.
- View 08 shows `network:1243`. It still looks connected in the normal daylight view, while the interpolated grade audit flags its inherited +0.010397 climb. This is a joint grade/contact exception. Its grade is not legible from a top-down frame alone.
- For a close interactive follow-up on a repaired grade case, replay `123456-T0` at `network:1220` (source facet 240425, original planet-local mouth `(7.9500, −0.4676, 0.8429)` and corrected mouth `(7.9522, −0.3736, 0.8709)`) and compare the reported pre-fit and post-fit tail samples at both cap endpoints. The final candidate stayed below the 0.0004502 material limit, at +0.00034665.

All nine normal views and their nine diagnostic partners matched byte-for-byte across the two arms. The inspected shoreline gap stays visible in daylight. Cap alignment is a geometric improvement below the resolution of these captures. Visibility during interactive gameplay remains unmeasured. [Before images](../work/H31/matched-before/20261225-225432-d101fe45/experiments/123456-T0/views/) · [After images](../work/H31/closure-after/20261225-230517-2b938a18/experiments/123456-T0/views/)

## Authority and performance

Both H3.1 control runs matched the original H3.0 emitted paths and contact statuses exactly for every recorded route. The two H3.1 arms used the same Unity build and source fingerprint. Hashes matched for displaced, post-carve, corridor and after-sediment terrain, retained simulation masks, actual ocean/terrain/collider triangle meshes, TIN receivers and accumulated runoff, replayed parcel destinations, basin and lake geometry, directly owned and contributing parcels, lake discharges, and the complete accepted corridor and delivery snapshot. Logical link identities, total runoff, catchment area and all source classifications matched independently. Ordinary gameplay-facing mouth records also matched exactly. The seed 283 corridor-verification rollback was preserved. The changes add no recurring simulation work. [Matched authority fields](../Research/H31/evidence/matched-summary.json)

| Seed | Uncached generation A → B | Shore fit A → B | Total presentation geometry A → B |
| --- | ---: | ---: | ---: |
| 123456 | 79.80 → 80.50 s | 15.77 → 305.03 ms | 50.60 → 51.13 s |
| 283 | 59.36 → 59.51 s | 13.69 → 127.08 ms | 36.52 → 36.58 s |

Each arm ran in one Direct3D 11 Editor process, one world per seed, in the same order. Total launch wall times were 174.98 s and 179.59 s. Generation excludes companion export and screenshots. The fit ran in startup presentation, adding about **0.29 s** and **0.11 s** in these captures. Scene generation varied by less than 1% in this single pair per seed. The Editor thread allocation API returned zero in both arms despite known managed path allocations, so it supplied no usable byte comparison. Player frame timing, peak memory and cache-hit startup were outside these captures. [Control timings](../work/H31/matched-before/unity-campaign.log) · [Candidate timings](../work/H31/matched-after/unity-campaign.log)

After separating cap fitting from the logging state, a final two-seed native replay reproduced all candidate route records, authority hashes, terrain stages and outlet summaries. All 18 candidate daylight PNGs also matched byte-for-byte. The final replay took 175.85 s, with generation at 80.50 s and 59.53 s. Final shoreline fitting measured 303.74 ms and 126.85 ms. [Final campaign](../Research/H31/evidence/campaign.json) · [Replay equality checks](../Research/H31/evidence/closure-verification.json)

## Correctness tests

Focused EditMode execution passed **187/187** tests in **60.74 s**. It covered shoreline and component selection, sediment geometry and corridors, lake routing, TIN hydrology, grade, inland uplift, ocean connectivity and integration, river development fixtures and hydrology snapshots. The new tests exercise a descending approach with an uphill fitted tail, a wrong-component rejection, a valid contact, deterministic replay, a search with no acceptable candidate, and the seam height/grade gate. Existing cases retain inland termination coverage. The formerly failing grade fixture now independently requires a completed-facet downhill interval and uphill interval while all interpolated samples remain flat. The separate positive-relief fixture still requires a genuine visible climb despite downhill routing. [NUnit results](../work/LocalTesting/20261225-234144-EditMode-7e217e7b/test-results.xml)

The initial full EditMode run exposed a logging dependency in the lake cap correction. Delivery logging made the diagnostic copy of river geometry available to the cap fitter on one arm only. The fitter now reads the same emitted vertex range directly from the presentation buffer in both modes. The full rerun passed the original exact mesh-equality assertion without changing it.

| Final Unity suite | Passed | Failed | Skipped | Explicit unselected | Launcher time |
| --- | ---: | ---: | ---: | ---: | ---: |
| EditMode | 936 | 0 | 9 | 5 | 154.25 s |
| PlayMode | 115 | 0 | 2 | 33 | 21.19 s |

Explicit tests were outside the ordinary test suites. [Final EditMode result](../work/LocalTesting/20261226-000210-EditMode-ee7126df/summary.json) · [Final PlayMode result](../work/LocalTesting/20261226-000445-PlayMode-bbdea031/summary.json) · [Initial failure evidence](../work/LocalTesting/20261225-235725-EditMode-d5547b3c/summary.json)

## Next stage

Continue with a focused shoreline follow-up. Start from the 26 matched shell misses and the flagged inherited grade cases, giving priority to `network:11` and `network:1243`. Record the authorized wet-side intervals and the first actual same-component fan intersection, then determine whether any contiguous, supported descending tail exists within the same neighborhood. Test overlap with the actual water shell at the emitted cap, including ribbon offset. Keep logical ownership, transport, selected corridors and every previously valid rendered contact fixed. Treat an absent bed crossing such as basin 1271 as a separate bed-route feasibility problem. The evidence does not justify another global terrain-conditioning or threshold screen for these defects.

Record H4.1 as a subsequent research option. It would compare current native L7, plain L6-to-L7 interpolation, and hydrology-aware fine detail with optional gradient-constrained refinement. Its gates preserve receiving bodies, significant storage, protected saddles, closed basins and ecosystem authority. [H4.1 research proposal](HYDROLOGY_MULTIRESOLUTION_RESEARCH_H4_1.md)

## Verification and files

The preliminary fit that discarded unsupported inherited shapes is retained as diagnostic evidence only. Its net shoreline regression is why the final candidate preserves the original approach when no replacement passes. An earlier capture attempt completed generation but failed to serialize parcel destinations that the ordinary preview had released. The fixed exporter replays those destinations before hashing them and releases its temporary copy. [Preliminary geometry and receiver control](../work/H31/after/20261225-224630-4d7b42e6/campaign.json)

All 11 named profiles and the last-used configuration matched by file hash before and after the task. This includes Hydrogen → Fermentation at 0.02. The changes are confined to river presentation, the presentation cache key, native diagnostics, their regression tests and research documentation. Large Unity artifacts remain in ignored output directories. No disposable project copy was created. H3.1 measured the two L7 seeds. The earlier L6 controls remain available as baseline evidence, with no new L6 runs, holdouts or Player performance campaign.

### Reproduce the comparison

Use `CoastalAuditCampaign.RunBatch` in Unity 6000.3.29f1 with `-batchmode -force-d3d11 -coastalProfile Terrain_Audit_NoInfill -coastalSeeds '123456,283' -coastalVariants T0 -coastalNativeHydrology -coastalViewSites Research/H31/view-sites.json`, the project path, a separate `-coastalOutput` and a `-logFile` for each arm. Add `-coastalOriginalRiverPresentation` for the diagnostic control. The batch campaign exits after its last checkpoint. Pass the two campaign directories, an output JSON path and `123456-T0 283-T0` to the comparison script. The optional `--receiver-control` accepts the recorded preliminary directory to split verified cap repairs from receiver-only reclassifications. [Comparison script](../Research/H31/compare.py)

### Changed files

- Presentation code in `GeodesicRiverShoreline.cs`, `GeodesicRiverOutletRuntime.cs`, `GeodesicRiverOutletAudit.cs`, `GeodesicRiverSystem.cs`, `GeodesicSedimentCorridorRuntime.cs` and `GeodesicRiverPresentationCache.cs`.
- Preview diagnostics in `CoastalAuditCampaign.cs`, `NativeHydrologyCapture.cs`, `NativeHydrologyViews.cs` and the Editor-only flag in `PlanetGenerator.cs`.
- Regressions in `GeodesicRiverShorelineTests.cs` and `GeodesicRiverVisibleGradeAuditTests.cs`.
- This report, `Docs/README.md`, `Docs/GEODESIC_MIGRATION_ROADMAP.md`, `Docs/HYDROLOGY_MULTIRESOLUTION_RESEARCH_H4_1.md`, `Research/H31/compare.py`, `Research/H31/results.csv` and `Research/H31/view-sites.json`.
