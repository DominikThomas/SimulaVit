# H3.0 · Native hydrology validation and architecture reassessment

## Decision

Native Unity reproduced the finer terrain's proliferation of small minima, missing ocean and converted-bed contacts, and material climbs introduced by shoreline fitting. The native L7 ordinary share was **29.1%** of emitted length with the saved profile, compared with H2's **4.9%** at its extraction threshold. Composed paths still supplied most of the length. The strongest next step is **H3.1, a narrowly scoped contact and continuity correction** that jointly tests fit, grade and contact on frozen authority data. H2's lift experiment remains rejected. Its edited arm was outside the native campaign.

## Revision and evidence

The active authoritative branch was `codex/implement-geodesic-planet-prototype-mode` at `1eec5bdb7c883bf59a8e831cb0d92be1af524695`, the exact H1/H2 revision. The initially clean checkout had no subsequent changes to compare. Unity Editor 6000.3.29f1 (`96d2fe17529c`), the version pinned by the project, ran the tests and the terrain campaign. The campaign opened a fresh unsaved `PlanetScene` preview per job and used normal configured planet generation. It bypassed persistent generation snapshots and reused immutable caches within the process. The preview scope covers native world setup, terrain, water and ribbon mesh creation. Live gameplay, ecology and frame-time performance were outside the run.

Both archives passed ZIP integrity checks. H1 has 17 files, all present and byte-identical in the 54-file H2 archive. The import preserves the reports, source, tables, compressed evidence and figures verbatim. There were no path conflicts. The imported archive scripts were inspected as historical research. H3 used the repository's native tooling. [H1 report](INDEPENDENT_TERRAIN_HYDROLOGY_AUDIT.md) · [H1 evidence](../Research/H1/README.md) · [H2 report](GUARDED_POST_CARVE_EXPERIMENT.md) · [H2 protocol and evidence](../Research/H2/README.md)

| Original attachment | SHA-256 |
| --- | --- |
| `SimulaVit-H1.zip` | `d0ffb4c1f8ad70e2956c2cdd07304f9a6d57d7cd96a118fe77ec5ac74fd74297` |
| `SimulaVit-H2.zip` | `73d82bc6a3fd0bf8d8df0853f1ff81d5ff45dd6be5770bbe842c3c20820aa2be` |

## Effective configuration

The original named `Terrain_Audit_NoInfill` profile was present. The current last-used `startup_config.json` is a separate file with the same values across all 179 saved fields. Its seed is fixed at 283, with an initial spawn count and population cap of 1,000. The named profile has no saved session experiment overrides. Current-session experiment controls are outside this saved-field comparison. The preview resolves the named profile through the scene defaults and uses explicit fixed seeds for each job. It enables the coastal audit with overlays off. The last-used configuration and named profiles were checked by file hash before and after the runs. Hydrogen → Fermentation remains 0.02 in both configurations.

| Setting | Native H3.0 | H1/H2 managed baseline |
| --- | --- | --- |
| Grid and radius | Geodesic simulation L6, render L7 (`T0`) or L6 (`T_RENDER_DOWN`), collider requested L6, ocean requested L5 and built at least L6, radius 8 | Simulation L6, paired render L7/L6, radius 8. H2 built the masked water geometry with the same L5 request and L6 minimum. |
| Sea and ocean authority | Target 70% coverage, resolved on simulation samples. Exclude disconnected water below 1% of total area. The retained simulation mask is mapped to render topology. Manual offset 0.181 is saved but inactive in target mode. Minimum ocean-world depth 0.06. | Same target and component cutoff, on the managed reconstruction's simulation terrain. |
| Terrain spectrum | Continent amplitude / frequency / bias 0.30 / 0.85 / −0.08. Ridge amplitude / frequency / threshold / softness / sharpness 0.45 / 12 / 0.059 / 0.08 / 2. Warp strength / frequency 0.28 / 1.35. Fine amplitude / frequency 0.018 / 18. Seven octaves, persistence 0.48, lacunarity 2, contrast 4, offsets 0–0.941. | Same nominal noise settings, evaluated in the extraction. |
| Ocean relief and bathymetry | Native seamount density / amplitude 0.18 / 0.12, radius 1.5°, chain probability 0.35. Bathymetry strength 1, two smoothing passes at 0.35, shelf width 5°, shelf depth 0.06, maximum depth 0.32. | The complete native relief and bathymetry pipeline was absent. |
| Terrain conditioning | Geological infill off, coastal correction off, inland uplift 0.10. Three incision passes, depth cap 0.10 per pass, runoff threshold 2 mean simulation cells, width 0.01. | Same nominal uplift and incision settings, using managed reconstruction. |
| TIN and extraction | Visible hydrology input, filter zero, uniform runoff per area 1, base uphill tolerance 0.000002 and bump fraction 0.001 of visible relief. River and major multipliers 2 and 4 mean simulation cell areas, about 0.039268 and 0.078536. | Q = 8, about 0.157072, with major multiplier 64 in H2. Threshold-dependent length, clipping and corridor eligibility can differ. |
| Storage and display | Logical lake geometry and integrated routing enabled. Logical area/depth minimum zero, with independent eligibility and hierarchy checks. Visible minimum depth zero, visible basin area minimum 5% of the total spherical TIN area. | Same visibility and depth rules. |
| Corridors and ribbons | Corridor planning enabled through integrated lake routing. Minimum runoff 2× river threshold, up to 32 primary plus 8 supplemental connections. Maximum length 0.22R, width 0.045R, cut 0.0225R, fill 0.04R. Native fit and mesh paths, ordinary ribbon offset 0.0003. | Both corridor stages reproduced in managed code. Q-dependent minimum was four times H3's. |
| Caching | Normal startup may read/write compatible staged snapshots. H3 bypasses their reads and writes for each preview. | Standalone runs had no production snapshots. |

The 5% threshold is about **40.21 square planet units** at radius 8. It applies to basin visibility using `TinDrainage.LocalArea.Sum()`, which spans the sphere. Escape, subsea eligibility, ocean clipping and nested-body suppression are separate geometry rules. Hidden logical bodies can be replaced by clipped spill-level bed fans, preserving the surrounding polygons and adding rim walls as needed. The resulting mesh feeds presentation and the collider. The sampled raised area below sums reference areas at raised original render vertices and approximates the footprint of the replacement. [Native terrain settings](GlobalTerrainQualityInvestigation.md) · [TIN lake geometry](TinLakes.md) · [Sediment presentation](SedimentRiverMeanders.md)

## Native correctness tests

`Run-SimulaVitTests.ps1 -Suite EditMode` ran a focused filter spanning uplifts, grade and debug integration, shoreline, TIN surface and hydrology, lake geometry/routing/sediment, corridors, ocean sediment visuals, hydrology input and snapshots. **164 passed, 1 failed, 0 skipped** in 63.92 s including Editor startup and shutdown. Full EditMode, PlayMode and Player suites were outside the executed filter. The first sandboxed launch exited at Unity licensing (199, no XML). The retry used normal host licensing. [Focused result](../work/LocalTesting/20261225-220401-EditMode-6311ac1a/summary.json) · [NUnit XML](../work/LocalTesting/20261225-220401-EditMode-6311ac1a/test-results.xml)

| Historical failure | Native outcome | Interpretation |
| --- | --- | --- |
| `GeodesicInlandUpliftTests.RenderSubdivisionKeepsSharedLocationsIdenticalAndTriangleInterpolationContinuous` | Passed | Shared directions and edge continuity passed with Unity math. The managed failure has limited applicability to production and remains unexplained at the exact arithmetic level. |
| `GeodesicRiverVisibleGradeAuditTests.AuditFindsInteriorRiseWhenBothEndpointsHaveEqualRadius` | Failed at line 39, `Expected: True` / `But was: False` | The sample count passed and the first expected downhill classification failed. The fixture samples a constant nominal vertex-radius sphere along a chord. The audit classifies interpolated vertex altitude and records completed-facet radial sag independently. This points to a fixture expectation that predates the interpolation-based classifier. The assertion provides no evidence of a material climb in an emitted world. |

## Native terrain, flow and composition

The measurement campaign completed all four jobs with exit 0 in **260.91 s** including startup and shutdown. Raw `audit.json` and `native-hydrology.json` files stay in the ignored run folder. The manifest binds each job to its configuration and source fingerprint. The compact summary recomputes route counts and length by category. [Campaign manifest](../Research/H3/evidence/campaign.json) · [Baseline and scene inputs](../work/H3/20261225-210640-3a803406/) · [Compact summary](../Research/H3/evidence/summary.json) · [Summarizer](../Research/H3/summarize.py)

### Terrain and routing stages

| Seed / render | Sea radius | Raw-noise strict minima, interpolated → sampled | Displaced above-sea basin floors | Post-carve routing minima, interpolated → sampled | Raw TIN reaches / length | Generation / with audit |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 123456 / L7 | 8.0085554 | 496 → 1,582 | 2,085 | 688 → 2,032 | 1,863 / 264.19 | 80.14 / 86.31 s |
| 123456 / L6 | 8.0085554 | 495 sampled | 689 | 689 sampled | 2,052 / 490.20 | 42.42 / 43.90 s |
| 283 / L7 | 8.0037975 | 519 → 1,670 | 1,996 | 649 → 1,947 | 1,730 / 241.76 | 59.43 / 64.31 s |
| 283 / L6 | 8.0037975 | 525 sampled | 655 | 655 sampled | 1,874 / 441.04 | 42.03 / 43.39 s |

A strict minimum lies above the resolved sea level and below every one-ring neighbor. For the L7 interpolation measurement, native L6 directions are the common prefix of L7. Each newly added midpoint receives the mean of its two L6 endpoint heights on the field being measured. The counts compare samples at identical resolution and sea radius. They do not generate or route an interpolated planet. The paired L6 runs are separate native generations at the same simulation grid, sea and retained simulation mask, with their own render-level displacement, carving, TIN and presentation. The native L7 post-carve counts averaged about 669 interpolated and 1,990 freshly sampled minima. Native L7 raw-network length fell 45.7% relative to those L6 controls. This includes the effects of terrain resampling, carving and finer runoff parcels. H1's roughly threefold increase in minima survives native execution. Its exact counts and raw lengths depend on stage, threshold and sampling domain.

1. **Procedural terrain and displacement.** The raw and after-bathymetry stages had identical counts of strict above-sea minima at L7. Their full basin inventories changed from 2,655 to 2,664 on 123456 and 2,476 to 2,447 on 283. Full displacement, including uplift, brought those inventories to 2,687 and 2,489. Bathymetry can move underwater basins without changing the above-sea minimum count.
2. **Retained ocean.** At both render levels the simulation mask hash and sea radius matched within seed. 123456 retained one secondary sea, component 10, covering 734 cells and 14.63 square units. 283 retained only the primary ocean. The visual shell uses masked ocean geometry, which can disagree with where a ribbon endpoint lies. Dry cut-off spots and below-sea inland storage need distinct classification.
3. **Infill, correction and carving.** Infill and correction left the displaced field hashes unchanged. Carving reduced the L7 above-sea basin-floor counts by 53 and 49. The later terrain survey counted 2,037 and 1,947 above-sea floors after corridors, and just 7 and 3 after sediment geometry. Those final counts come from a resurvey of projected composed terrain. They measure the effect of filling the display surface.
4. **Raw TIN and extraction.** The L7 TIN reported 59 and 46 routing-failure triangles, and 2 and 11 flat-requiring-routing network termini. These categories differ from valid closed basins or small noise-depression terminations. Many other raw reaches were absorbed at lake boundaries before a standalone ribbon could be emitted. Native counters record 785 and 718 lake-boundary presentation breaks, with one additional nonemitted unresolved ordinary source on 283. Centreline and projection rejections were zero in the presentation break diagnostics for both L7 jobs. This locates most missing ordinary ribbons at lake clipping, with separate unresolved extraction cases.
5. **Logical lakes and corridors.** Lake routing assigns ownership, redistributes spill discharge and clips river reaches at entry. The 123456 L7 plan accepted 40 of 416 corridor candidates and its verified links added 100.22 runoff units to ocean delivery. On 283, the L7 plan rolled back after post-connection accounting failed, leaving 0 of 363 committed. Its accepted baseline delivery still conserved runoff. The L6 control committed 32 of 246 on that seed. H2's corridor checks did not reproduce this production rollback. This is a material difference in authority and explains why 283 L7 contributes no corridor length.
6. **Visibility and sediment.** Both L7 worlds converted every routed lake, with zero visible water bodies. Bed composition raised 11,042 and 10,038 original vertices, covering sampled footprints of 53.91 and 49.33 square units, around **19.8% and 19.1%** of surveyed land. The L6 controls were around 15.9% and 15.5%. Projected footprint and structural filling say little by themselves about channel continuity. The native bed router logged an unsupported interior crossing at basin 1271 on 283, the same basin flagged by H2. It also logged preserved logical delivery through downstream sediment composition. Contact checks independently observed failed bed handoffs.
7. **Ribbons, shoreline fit and contact.** Ordinary ribbons, lake outlets, bed ribbons and corridors have separate emitters. Final paths are sampled at actual generated ribbon centers, with bed centers available from the projected bed paths used alongside emitted triangles. The path lengths below sum spherical arcs at radius 8, counting each emitted reach once. Bed branching or overlapping reaches may share surface. Length gives neither rendered coverage nor discharge. Contact uses the existing masked water test and the emitted receiver geometry. Grade uses interpolated altitude along the completed ordinary path before and after the fit.

The earlier December 12 native `T_FINE_OFF` screen at `561beb9` changed combined raw basin inventory by 40 and raw TIN length by −0.65 units relative to T0 across these seeds. Its same-profile three-octave follow-up at `e8869e1` reduced above-sea routing basin floors from 2,032 to 1,464 and 1,947 to 1,399, and shifted the retained render mask. Those archived runs support H1's spectral ranking. H3 did not rerun those variants. [Prior fine-detail and mountain spectrum results](GlobalTerrainQualityInvestigation.md#9-mountain-spectrum-and-elevation-contrast-follow-up)

### Emitted composition

| Seed / render | Ordinary | Lake outlets | Bed crossings | Corridors | Ordinary share | Logical / visible / converted lakes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 123456 / L7 | 149.86 | 121.74 | 244.08 | 40.02 | 27.0% | 1,315 / 0 / 1,315 |
| 283 / L7 | 147.29 | 115.08 | 201.51 | 0.00 | 31.8% | 1,289 / 0 / 1,289 |
| L7 pooled | 297.16 | 236.82 | 445.58 | 40.02 | **29.1%** | 2,604 / 0 / 2,604 |
| 123456 / L6 | 297.71 | 91.73 | 273.09 | 41.02 | 42.3% | 520 / 0 / 520 |
| 283 / L6 | 280.56 | 87.10 | 241.77 | 29.25 | 43.9% | 487 / 0 / 487 |
| H2 managed L7, five seeds | 50.14 | 333.62 | 465.98 | 176.12 | 4.9% | 0 visible |

The measured ordinary share is sensitive to the extraction regime. Native L7 had 3,593 raw paths and 2,090 ordinary emitted reaches on two seeds, whereas H2 had 638 and 408 across five. Q is four times lower here. Native terrain and corridor delivery also differ. A single-variable native Q8 control would be needed to allocate the cross-study difference among these causes. Within native runs, ordinary length falls much more between L6 and L7 than combined bed/outlet length. Clipping and the greater number of routed bodies reduce the fraction of length supplied by ordinary paths. The 5% threshold explains where the clipped storage is represented and why bed crossings dominate the L7 length. It operates after logical lake routing and does not create the raw TIN fragmentation or the corridor eligibility decisions. The length total is useful for describing emitted geometry by role, while catchment accounting and the contact graph describe connectivity.

### Contact failures and grade

| Seed / render | Direct sea gaps / checks (ordinary, lake, corridor gaps) | Converted bed gaps / checks | Bed gaps >0.001 | New material ordinary rises / successfully fitted direct ordinary mouth routes |
| --- | ---: | ---: | ---: | ---: |
| 123456 / L7 | 18 / 175 (6, 5, 7) | 85 / 775 | 67 | 6 / 74 |
| 283 / L7 | 8 / 164 (4, 4, 0) | 50 / 624 | 32 | 9 / 86 |
| 123456 / L6 | 9 / 231 (9, 0, 0) | 97 / 819 | 52 | 0 / 143 |
| 283 / L6 | 0 / 230 | 81 / 718 | 55 | 0 / 154 |

L7 missed **26/339** direct ocean contacts. Every failed endpoint missed the corresponding water-shell query at its emitted direction, matching H2's mechanism. The native concentration differs. Only 7 misses were corridors, with no accepted L7 corridors on 283. Native L6 has 9 misses, while H2 L6 had none. The contact audit checks current expected position, which may coincide with the endpoint even if both miss the water domain. A recorded zero geometric distance therefore does not certify water contact. The diagnostic can distinguish same-component shell query failure from a covered approach. It cannot infer the nearest valid bank distance from the reported shell miss alone.

Converted-bed gaps were **135/1,399** at L7, and all failed checks in this cohort had emitted reaches on both sides of the comparison. **99** missed by more than 0.001 units, over 62× the 0.000016 contact margin. Smaller misses can require a review of triangle overlap and coordinate precision. The audit compares the upstream endpoint to the closest actual receiver geometry. For ordinary bank/receiver joins, a passing geometric handoff still needs a downstream chain check. The bed router's `remainingVisualGaps` field reports a different class of internal crossing failures. Separate emitters and valid storage explain many apparent breaks. The physical clipping footprint and receiving contact still need attention where the intended crossing is located and disconnected.

L7 had **15 ordinary fitted routes** whose largest interpolated uphill step changed from below to above the H2 material limit, the native visible-bump allowance (0.0004502 on 123456 and 0.0004119 on 283). These are route counts and can share a mouth. All reached the target shell by the outlet audit. Seed 123456 `network:1243` (source facet 92898) went from −0.0005325 to +0.010397, with positive wet margin 0.0000172. Seed 283 `network:224` (facet 267253) went from effectively 0 to +0.004933, with a second route `network:497` sharing its endpoint. The measurement compares interpolated altitude, avoiding pure chord sag as a false uphill indication. It does not evaluate corridor or bed grade on their composed surfaces. The fitting code validates the initial route, then resamples, trims or extends the shore tail. A final shell hit therefore needs a joint grade check. H2's particular facet IDs and absolute counts were outside the reproduction criterion.

### Representative downstream chains

* On 123456, `network:1648 → lake:33586 → lake:33895 → network:1576 → corridor:135066 → ocean` has verified local handoffs and a verified direct ocean contact. This is one route-level chain on production meshes. Each converted storage crossing is represented by its original logical lake and exposed bed geometry. The audit does not claim that every runoff parcel follows this representative path.
* On 123456, `network:375 → network:11 → expected ocean` and `network:16 → network:11 → expected ocean` have verified tributary junctions and share one failed terminal shell contact. The peak runoff on `network:11` is 1.0344, about 26× the extraction threshold. Treating every upstream route as an independent shoreline failure inflates the defect count. `lake:82680 → lake:20681` separately misses its bed receiver by 0.481 units.
* On 283, `network:113 → network:20 → basin:52479` verifies the join and ends in legitimate inland storage. Both sources reach peak runoff 1.3052. `network:1373 → lake:67889 → lake:4286` has a passing first handoff and a failed subsequent bed handoff (0.000112). `lake:60636 → lake:14996` has a much larger 0.705-unit receiver separation. The short and large gaps deserve different visual treatment.

Across L7, 1,029 emitted ordinary sources reached the high-flow criterion, peak sampled facet runoff at least twice the threshold. Existing directed checks terminate 187 at a verified ocean contact, 752 at closed storage, 88 at a gap and 2 unresolved. Another 539 high-flow sources lack a standalone ordinary ribbon. This local-link walk follows the intended receiver when certified and stops at the first failed contact or a closed terminal. It is not a continuous geometry length across ponded storage. No H2 treatment cohort, protected-basin matching on 42, holdouts, or blinded morphology assessment was run.

### Timing boundaries

Generation time excludes the existing measured coastal analysis and parcel-accounting overhead. The second timing column includes those portions, plus read-only observer work inside generation. Companion route serialization and screenshots sit outside those stage times. Persistent snapshots were bypassed in all four cases, and the XML test results and process timing are separate. The paired outcomes include native C# and mesh/presentation initialization, with no benchmark claim about sustained rendering, cache-hit starts or simulation ticks.

## Architecture reassessment

If designing the system today, retain the native physical surface and retained-ocean authority, continuous TIN routing, explicit basin hierarchy and first-spill links, conserved runoff parcel accounting and the provision for real retained lake geometry. These define terrain, storage and potential delivery independently of visual detail. Retained marine components also anchor the ocean shell and ocean transport. Endorheic storage, including legitimate below-sea depressions outside the retained mask, belongs in the model. Future dynamic freshwater requires independent water inventories, rainfall, transfers, spill criteria and time evolution. The uniform-runoff calculation supplies potential paths and contributing area for that work.

Simplify extraction and presentation around a shared directed reach graph with explicit stations for inlets, confluences, bed transitions and mouths. The current sequence validates ordinary centerlines, clips and rebuilds some of them for logical lakes, projects them for display, then fits shoreline ends. Downstream bed and corridor renderers each have their own construction rules. A shared contact contract could make each renderer prove that the rendered reach reaches its intended receiver on the appropriate surface and still satisfies the relevant grade criterion. TIN facet intersections, component-specific shell queries and reproducible presentation cache keys remain useful building blocks.

Split sediment responsibilities before considering removals. A hidden-basin bed fan changes visible terrain and the collider. Its crossing ribbon spans an authored storage footprint so visually emitted channels can reach the right outlets. A sediment corridor can change delivery for an entire terminal catchment by adding an edge, and its cut/fill can affect the visible/collider surface. Replacing bed composition would require preserving collision, inlets and outlets or making a deliberate product decision to display water or leave storage unbridged. Replacing corridors would require an explicit policy for their accepted drainage transfers and receiving-body accounting. Removing either as a render cleanup would conflate those responsibilities. A corridor rollback is a safety gate on logical accounting, distinct from a contact failure on an accepted corridor.

Geological infill, coastal correction and terminal carving are separate conditioning policies. The first two are already inactive on the saved configuration. Keep them out of the first contact experiment. The carving pipeline attempts to create valley continuity and supplies the production routing surface. Any eventual replacement needs terrain and catchment review against the same ocean classification and storage cases. H2's narrow lift rejection gives no test of multiscale terrain or stream-power shaping.

A rendering-first correction can freeze native terrain and collider vertices, retained components, extracted TIN, lake and corridor decisions, parcel ownership and receiving water bodies. Validate the output of the final fitting stage, including matching its source's pre-fit grade policy and its destination's actual shell or bed. Verify no per-tick workload change, ocean transport geometry or inventory change, temperature or vent/founder placement change. The runtime exposes fitted river mouths (including position and ocean cell), so audit their consumers and preserve gameplay-facing mouth records before changing visible endpoints. Keep contact generation and audit costs scoped to startup and retain compatible presentation cache semantics. [Native contact code](../Assets/Scripts/Planet/Geodesic/Hydrology/GeodesicRiverOutletAudit.cs) · [Presentation cache](GeodesicRiverPresentationCache.md)

## Native visual replay

The L7 seed 123456 sites are registered in the [exact camera and witness plan](../Research/H3/view-sites.json). They use planet-local coordinates and a fixed 35° camera FOV. Each pair uses the same camera pose, scene lighting and graphics settings. The white diagnostic diamond identifies the selected witness. Existing yellow contact diagnostics and cyan/orange edits mark other relevant sites. The initial graphical attempt rendered only sky and was excluded. The bounded retry assigned the Unity camera to the isolated preview scene and set its culling mask explicitly. [Unity scene culling mask API](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityeditor/scenemanagement/editorscenemanager/getscenecullingmask)

The retry completed in **105.41 s** and produced eight 640×480 PNG pairs. All 11 terrain-stage field and mask hashes matched the numerical `123456-T0` measurement. The visible ribbons show the tributary junction, the route meeting the masked water shell, a different route ending abruptly at the missing shore contact and crossings through converted beds. The close shore-gap view shows the stopped ribbon without an adjacent water patch. The bed-gap view shows separated or narrow approaches, with the exact receiving point identified by the marker and the 0.481-unit receiver comparison. The fitted uphill mouth looks connected from above, so the climb diagnosis rests on the interpolated grade samples. These batch views are dark on many land surfaces and have limited terrain shading. They verify the rendered ribbon and water geometry at diagnostic zoom. Normal gameplay salience and the visibility of the smaller bed gaps remain open, particularly at production lighting and camera distance. [Eight native pairs](../work/H3/visual/20261225-211505-bb104923/experiments/123456-T0/views/) · [Direct3D 11 run log](../work/H3/visual/unity-campaign.log)

[Verified ocean receiver](../work/H3/visual/20261225-211505-bb104923/experiments/123456-T0/views/03-ocean-receiver-normal.png) · [Shore gap with overlay](../work/H3/visual/20261225-211505-bb104923/experiments/123456-T0/views/04-shore-gap-audit.png) · [Bed gap with overlay](../work/H3/visual/20261225-211505-bb104923/experiments/123456-T0/views/06-bed-gap-audit.png) · [Fitted uphill mouth](../work/H3/visual/20261225-211505-bb104923/experiments/123456-T0/views/08-post-fit-climb-audit.png)

| View | Numeric witness | L7 replay floor vertex |
| --- | --- | ---: |
| 01 Mountain river | Middle of ordinary `network:375`, source 10517 | 19711 |
| 02 Tributary junction | `network:16 → network:11`, verified local contact | 78683 |
| 03 Ocean receiver | `corridor:135066`, verified endpoint of the `network:1648` chain | 33810 |
| 04 Shore gap | `network:11`, expected ocean and missing same-component shell | 79257 |
| 05 Bed crossing | `network:1648 → lake:33586`, converted-bed contact | 133687 |
| 06 Bed gap | `lake:82680 → lake:20681`, receiver separation 0.481 | 20678 |
| 07 Closed storage | `network:36`, valid closed inland terminal | 83598 |
| 08 Uphill mouth | `network:1243`, source 92898, 0.010397 maximum post-fit rise | 19068 |

For an interactive check, in Unity Edit Mode open **Tools → Hydrology → Coastal Audit Campaign**, choose the L7 seed 123456 campaign folder created with the active code fingerprint and select `123456-T0`. Enter the replay floor vertex. Capture **None**, then replay with **MissingContact**, **Carving**, **Corridors** and **Isolated** selected. Keep the Scene View orientation, zoom and lighting the same. Use the same positions and camera from the view plan to reproduce the batch framing. For the fitted mouth, inspect the tail at the white witness and correlate with its native interpolated altitude. A top-down frame alone cannot prove the uphill sign. For the 283 storage check, `basin:22605` (floor vertex 22605) is below sea by 0.000784 and has an inland closed terminal with runoff 14.072. Replay a fresh `283-T0` at that vertex when checking that a visually isolated depression remains legitimate storage.

To regenerate the numerical evidence with the installed Editor, run the existing campaign from the project directory. Allow the runner to exit after its final checkpoint.

```powershell
& 'C:/Program Files/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe' -batchmode -nographics -projectPath "$PWD" -executeMethod CoastalAuditCampaign.RunBatch -coastalProfile Terrain_Audit_NoInfill -coastalSeeds '123456,283' -coastalVariants 'T0,T_RENDER_DOWN' -coastalNativeHydrology -coastalOutput work/H3-replay -logFile work/H3-replay.log
```

For the visual replay use `-force-d3d11` in place of `-nographics`, select seed `123456` and variant `T0`, and use `-coastalViewSites Research/H3/view-sites.json` in place of `-coastalNativeHydrology`. The plan requires the matching displaced, topology and retained-ocean hashes. Use a fresh output directory so attempt logs stay separate.

## Next stage prompt

Run **H3.1 · Native contact and continuity correction** on `codex/implement-geodesic-planet-prototype-mode`. Start from H3's report and the `123456` and `283` T0 cases. Use the existing coastal campaign and representative views. Establish unchanged checksums for physical, collider, retained-ocean and post-carve surfaces, TIN receiver order and thresholds, storage and corridor decisions, parcel ownership and ultimate destinations. Preserve the seed 283 corridor accounting rollback as a separate observation. Keep saved profiles, performance backends and Hydrogen → Fermentation 0.02.

Prototype the smallest presentation-only change needed to require verified same-component ocean/bed contact **and** valid grade after the final fit. Triage `network:11`, `network:1243`, `lake:82680`, and the 283 `lake:67889` and `network:224` examples. Reuse receiver station geometry and distinguish a valid closed terminal, absent clipped source, bed-path failure and actual receiver mismatch. Check mouth consumers before changing a mesh endpoint. Keep gameplay-facing mouth records and resource/temperature/founder/vent authority invariant. Compare identical normal and diagnostic camera views, and test obvious and subpixel separations separately.

Run targeted native tests for ocean and bed handoffs, fitted grade and presentation snapshots. Use the two L7 seeds for the candidate and a render L6 guard where it exposes a mechanism. Require reduced verified contact failures or post-fit rises, with no new gaps, steering of logical drainage, degraded valid storage connections, cache incompatibility, or measurable per-tick work. Report failed assumptions and stop if presentation alone cannot satisfy the invariant. Exclude terrain lifts, new erosion, threshold promotion and an architecture rewrite from H3.1.

## Scope and verification

Post-run hashes matched across all 11 named profiles and the last-used configuration. The report imports and verifies all 54 original files, with no rewrites. The numerical campaign's first attempt was stopped after the new diagnostic was found to reference a river component before the preview created it. The bounded rerun attached the observer to the preview's planet, generated all four jobs and saved complete evidence. No disposable project copy was created. Generated outputs, including incomplete attempts, are under ignored `work/H3` and `work/LocalTesting`.

### Changed files

[Complete changed-file list](../work/H3/changed-files.txt)

- `Docs/NATIVE_HYDROLOGY_VALIDATION_H3.md`, `Docs/README.md` and the two imported reports.
- `Research/H1/` and `Research/H2/`, preserved research material. `Research/H3/summarize.py` and `Research/H3/view-sites.json`, reproducible analysis and camera inputs.
- `Assets/Editor/HydrologyBaseline/CoastalAuditCampaign.cs`, `NativeHydrologyCapture.cs`, `NativeHydrologyViews.cs` and their new Unity `.meta` files. The added capture features require explicit batch flags.
- `Assets/Scripts/Planet/Common/Generation/PlanetGenerator.cs`, `Assets/Scripts/Planet/Geodesic/Hydrology/GeodesicRiverSystem.cs` and `GeodesicRiverOutletRuntime.cs`. Changes are confined to `UNITY_EDITOR` observers and diagnostics. Production thresholds, algorithms, resources, performance modes, saved worlds and snapshot policy were preserved.

Remaining limits are the known grade assertion, the native Q8 attribution control, scoped live-game visual acceptance, tests beyond the focused run and the unexecuted H2 intervention and holdouts. No production change or H3.1 implementation was made.
