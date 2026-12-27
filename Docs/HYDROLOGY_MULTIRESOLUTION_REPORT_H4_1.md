# H4.1 · Native multiresolution terrain experiment

## Decision

**A · Retain the current production generator.** Coarse interpolation produced much longer ordinary networks and preserved more of the L6 geography at L7. It also exposed more unrouted active components and materially reduced one below-sea basin's storage. The bounded refinement recovered some visible relief, with little additional visual benefit at the matched sites and unstable logical delivery when corridor plans rolled back. Retain C as a diagnostic control for isolating what changes when the same coarse field is routed on finer triangles. The strongest next investigation is to trace the newly uncovered flow components and the changed basin spill before adding a more elaborate refinement method.

## Question and baseline

The experiment tests whether an L6 foundation supports longer, better connected rivers at L7 while retaining visible relief and legitimate inland storage. All work uses the active geodesic branch at `1eec5bdb7c883bf59a8e831cb0d92be1af524695` with the H3.1 working-tree presentation corrections. The current H4.1 implementation is confined to the Editor audit preview.

H1 found that freshly sampling L7 added about three times as many strict above-sea minima as interpolating the coarse field. The controlled H2 post-carve lifts failed to improve matched high-flow continuity and changed two protected catchments. In Unity H3.0, L7 yielded 264.19 and 241.76 units of raw network across 123456 and 283, versus 490.20 and 441.04 at L6. H3.1 repaired 36 physical lake outlet caps and attributed 98 apparent gaps to the wrong immediate receiver. It still found 26 direct ocean contact gaps and 12 ordinary routes with a material rise introduced by fitting. These results motivated testing physical terrain before fitting. [H1](INDEPENDENT_TERRAIN_HYDROLOGY_AUDIT.md) · [H2](GUARDED_POST_CARVE_EXPERIMENT.md) · [H3.0](NATIVE_HYDROLOGY_VALIDATION_H3.md) · [H3.1](RIVER_PRESENTATION_CONTINUITY_H3_1.md)

The two supplied archive hashes match the H3.0 inventory. Their scripts and notes were used as historical evidence. The H4.1 runs use the local geodesic branch and native Unity.

## Matched design

| Arm | Simulation / render | Terrain generation |
| --- | --- | --- |
| A | 6 / 7 | Current native L7 |
| B | 6 / 6 | Current native L6 |
| C | 6 / 7 | L6 displaced terrain, interpolated at the new L7 edge midpoints |
| D | 6 / 7 | C plus bounded displacement based on native L7 residuals |

Foundation sampling includes the same native bathymetry and inland uplift as B. C preserves the shared L6 vertex altitudes and linearly interpolates altitude at each edge midpoint. D starts from C and computes an L6 priority-flood graph to identify high-contributing-area routes, divides across distant flood outlets and coastal neighbors. A coarse physical TIN inventories significant closed basins and spilling depressions. D attenuates the native residual across those areas and pins the coarse vertices. Before applying the residual it limits its amplitude using local elevation and sea clearance. In land interiors a downhill neighbor on the interpolated field keeps a margin against paired edits on both vertices. The bound preserves some fine relief while allowing the final TIN to select its own routes.

The same native carving, TIN solve, storage, corridor and presentation stages run for each arm on its actual geometry. C and D can therefore differ from B through finer parcel sampling and later physical edits. The experiment keeps the saved climate and extraction settings, uses simulation L6 for all arms, and applies the same fixed-seed L6 sea selection and retained simulation ocean mask. [Commands and evidence definitions](../Research/H41/README.md)

## Execution and performance

All **20 of 20** jobs completed in **23 min 52 s** including startup, audit, rendering, report generation and Editor shutdown. Unity 6000.3.29f1 used Direct3D 11 on an AMD Radeon R9 380 Series. Persistent terrain and hydrology snapshots were bypassed. All same-seed jobs matched on stored startup fields, resolved sea level, retained simulation ocean fingerprint and physical extraction threshold of **0.039268 square planet units**. The pre-run and post-run hashes matched for the last-used startup settings and eleven named profiles. Hydrogen → Fermentation was **0.02** in the last-used settings and the audit profile. [Manifest](../Research/H41/evidence/campaign.json) · [Launch](../work/H41/run-20261226-151451/launch.json) · [Profile hash check](../work/H41/profiles-after.json)

| Arm | Mean generation, s | Median, s | Min–max, s | Mean sampled Unity allocation peak, MiB | Mean Unity allocation change, MiB |
| --- | ---: | ---: | ---: | ---: | ---: |
| A | 62.4 | 64.5 | 41.3–93.6 | 405 | 114 |
| B | 37.9 | 42.9 | 21.9–51.9 | 356 | 49 |
| C | 70.5 | 72.4 | 45.7–102.6 | 396 | 94 |
| D | 70.2 | 74.7 | 44.3–102.9 | 398 | 94 |

C and D averaged about 13% more startup generation time than A. The native L6 control was fastest. The generation timer excludes the separately timed audit and PNG capture. Memory peaks are samples at yield boundaries, and end-minus-start values include the diagnostics and reused Editor process. Transient allocations between yields, GC timing and cache warming limit the precision of memory and timing attribution. These are startup previews, with gameplay and frame-time performance outside the screen.

## Physical drainage and final presentation

Raw TIN length in planet units, before lake integration and ribbon fitting.

| Seed | A · L7 | B · L6 | C · interpolated L7 | D · refined L7 |
| --- | ---: | ---: | ---: | ---: |
| 123456 | 264.2 | 490.2 | 468.8 | 466.4 |
| 42 | 180.7 | 356.8 | 337.2 | 336.3 |
| 283 | 241.8 | 441.0 | 429.1 | 426.8 |
| 987654 | 185.6 | 358.6 | 352.8 | 352.6 |
| 20261209 | 210.7 | 407.1 | 375.9 | 374.5 |
| Mean | **216.6** | **410.7** | **392.8** | **391.3** |

C retained **95.6%** of B's pooled raw length and cut mean above-sea routing minima from 1,792 on A to 565. D retained **95.3%** of B's raw length with 562 mean minima. C and D made more raw reaches and more exact confluences than B, with shorter individual reaches at the 90th percentile. The final TIN extracted **3,716** and **3,668** confluences on C and D, compared with **1,956** on B and **1,322** on A. The extra branching came with more uncovered components in the active TIN. The extractor counted 329 on C and 340 on D, compared with 115 on A and 127 on B. In all four arms those unexpected breaks were uncovered active components. The extracted raw reaches recorded zero material uphill steps.

| Arm | Mean ordinary length | Lake outlet | Converted bed | Corridor | Mean all emitted length | Mean raw / ordinary 90th-percentile reach length |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| A | 147.5 | 110.6 | 160.8 | 27.1 | 446.0 | 0.275 / 0.290 |
| B | 281.4 | 80.3 | 194.9 | 32.2 | 588.8 | 0.422 / 0.408 |
| C | 270.1 | 72.6 | 176.4 | 26.8 | 545.9 | 0.362 / 0.358 |
| D | 267.7 | 73.5 | 170.5 | 14.4 | 526.2 | 0.360 / 0.359 |

| Arm | Raw coast / closed / incidental reaches | Verified direct shore contacts | Contacts into a lake or bed | Lake outlets touching receiving rivers | New material climbs on fitted ordinary mouths |
| --- | ---: | ---: | ---: | ---: | ---: |
| A | 474 / 5,322 / 823 | 877 / 950 | 2,483 / 2,486 | 1,245 / 1,245 | 8 / 97 |
| B | 837 / 6,147 / 258 | 1,209 / 1,230 | 2,685 / 2,688 | 1,063 / 1,115 | 0 / 61 |
| C | 778 / 5,619 / 674 | 1,087 / 1,116 | 2,324 / 2,326 | 1,108 / 1,108 | 4 / 107 |
| D | 796 / 5,540 / 808 | 1,028 / 1,057 | 2,270 / 2,273 | 1,138 / 1,138 | 4 / 110 |

The contact counts describe each arm's own emitted cohort. All recorded fit approaches started within the material ascent tolerance. The grade counts compare each fitted approach with its own pre-fit path. The improved contact rates in C and D coexist with more raw uncovered components. The runtime shoreline test checks the actual masked water shell and a supported approach. The bed and lake outlet checks use the immediate receiver geometry. [Per-seed metrics](../Research/H41/results.csv) · [Detailed route, catchment and basin evidence](../Research/H41/evidence/summary.json)

## Drainage stability and terrain relief

| Arm vs B | Common parcel sites | Changed raw ocean flag | Changed logical ocean flag | Changed logical closed flag | Significant basin matches | Below-sea matches | High-flow path matches / logical receiver changes among matches |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| A | 123,964 | 6.43% | 26.82% | 27.23% | 28 / 43 | 22 / 35 | 21 / 100 · 4 / 21 |
| C | 127,267 | 1.28% | 11.42% | 11.20% | 42 / 43 | 34 / 35 | 58 / 100 · 7 / 58 |
| D | 127,256 | 1.95% | 18.52% | 18.22% | 42 / 43 | 34 / 35 | 49 / 100 · 21 / 49 |

The parcel percentages count switches in either direction at common sampled sites. The matched high-flow paths use nearby extraction starts. The remaining starts lack a reliable high-flow match at the chosen tolerance. With approximate position matching, substantial inland receiving catchments matched 66 of 79 for A, 66 for C and 72 for D. Storage and receiving catchment measures tell different parts of the story. [Per-seed paired evidence](../Research/H41/paired.csv)

- **Below-sea storage regression.** On seed 20261209, B's significant basin at floor 10911 retained the same floor altitude on C and D. The displaced-surface spill fell from sea +0.00113 to sea −0.00370 in both L7 arms, and the reported footprint fell from 0.828 to 0.122–0.125 square units. Estimated volume fell about 98%. The change is already present in C before normal carving, on the same simulation ocean fingerprint. The evidence isolates the L7 interpolated surface, its finer mapping and its basin solve as the point of divergence. The exact escape facet remains unverified. Among the 42 matched significant basins, C preserved reported areas and volumes to the displayed precision. D's median absolute area and volume changes were 1.1% and 2.3%.
- **Delivery sensitivity.** D's corridor plans rolled back on 42, 283 and 987654. C rolled back on 20261209 and A on 283. B committed its plan on all five seeds. The existing post-connection accounting gate restored each affected world's pre-corridor delivery. On 42 and 283, D changed the logical ocean flag at 21.78% and 41.32% of common starts, while the raw ocean flag changed at 1.81% and 2.90%. The corresponding loss of the corridor flag affected 4,914 and 10,119 starts. The exact accounting predicate behind each rollback was outside the capture.
- **Visible relief.** Average native L7 roughness was 0.00931 planet units. C and D measured 0.00671 and 0.00685 on the same L7 mesh. D retained 22.5–26.3% of the native midpoint residual RMS over eligible land midpoints. The relief gain over C was small in the matched views. It produced little return for an extra coarse routing and basin analysis with stricter terrain bounds.

## Automated correctness

Unity 6000.3.29f1 ran 42 focused EditMode tests with 42 passes and no failures or skips. The two H4.1 tests cover midpoint inputs, shared coarse heights, retained relief, sea-side preservation and the selected local descent. The other tests cover the existing TIN, topology, shoreline and visible grade code. [Test summary](../work/LocalTesting/20261226-161153-EditMode-4e0c8bb8/summary.json)

## Destination witness

The matched camera plan includes the 123456 catchment of H3.0 L6 basin 35620. Its reported catchment was 11.33 square planet units. Eight of its evaluated emitted network source locations had inland-closed parcel delivery at L6 and logical ocean delivery at the corresponding L7 central child. At source facet 67312, the L7 child 269251 recorded delivery via lake and corridor, with no raw TIN ocean flag. In this example the delivery difference includes downstream storage and corridor decisions. It cannot be attributed solely to the direction of a native river reach. The displayed route, initiating parcel and ultimate receiving body have separate identities. [Historical native evidence](../work/H3/20261225-210640-3a803406/campaign.json)

H4.1 reproduced the same destination switch between A and B at that source. C and D both kept the inland destination. The four camera views show the center-right drainage lines rendered blue on A and red on B, C and D, consistent with the direction of the logical delivery comparison. D changes one of the tributary junctions inside the same retained inland system. The native evidence locates the switch between raw tracing and final delivery through a lake and corridor. The triggering local terrain edge remains unverified.

## Visual review · 123456

The four arms use identical camera transforms and directional light for each location. Unity's actual scene drew the terrain, masked ocean and ribbons at 640×480. The 72 verified PNGs cover nine locations with normal and diagnostic images for each arm. The diagnostic images mark native coastal audit observations and selected sites. Watershed evidence is tabulated from matched storage and receiving locations.

| View | Observation |
| --- | --- |
| Planet and continent | The interpolated arms produce more pronounced branching than A in parts of the continent. Several of the strongest channels remain angular even where visibly longer. |
| Mountain terrain | C and D retain the general alignment of B's central network at this site. D adds small bends and closely spaced parallel pieces at the slope break. The terrain reads slightly more varied than C in this view. |
| Close tributary | C and D both show more curved approach geometry than B. D reconnects a right-hand branch at this location, but the main reach still reads as a broad, straight strip with cross-channel stubs. |
| Coast | The representative main mouth reaches the rendered shell in each view. D introduces a near-right-angle branch at the shoreline. At the hard shore-gap site, all four arms show an abrupt stop on the visible terrain. |
| Inland storage and lake–river junction | The captures cover the closed storage and converted-bed sites. The campaign uses the saved lake visibility rule. No visible freshwater lake was emitted in the seed-123456 quartet, so these images establish sediment-bed and inland-channel appearance only. |
| Changed destination | C and D preserve the inland color and much of B's drainage alignment, with different tributary connections. In A the ocean-delivering line has a visible break near the center of the image. |

The saved visibility settings yielded zero visible freshwater bodies across all 20 jobs. The campaign therefore validates closed basin and converted-bed presentation, with standing freshwater seam quality still open for this terrain experiment.

[Planet](../Research/H41/evidence/views/00-planet-normal.png) · [Continent](../Research/H41/evidence/views/01-continental-normal.png) · [Mountains](../Research/H41/evidence/views/01-mountain-river-normal.png) · [Close tributary](../Research/H41/evidence/views/02-tributary-normal.png) · [Ocean mouth](../Research/H41/evidence/views/03-ocean-receiver-normal.png) · [Shore gap diagnostic](../Research/H41/evidence/views/04-shore-gap-audit.png) · [Inland storage](../Research/H41/evidence/views/07-closed-storage-normal.png) · [Lake–river junction](../Research/H41/evidence/views/09-lake-river-junction-normal.png) · [Destination shift](../Research/H41/evidence/views/10-destination-shift-normal.png)

## Architecture for future research

Generate macrogeography first, then mountain systems and regional relief. Estimate long-term precipitation over that surface, including possible orographic effects, and solve for potential drainage from terrain and runoff. Shape valleys where the physical gradients justify it. Add terrain detail around the major drainage structure and solve final drainage and precipitation again. Keep the potential drainage and storage topology distinct from discharge so a precipitation change can strengthen, weaken or dry channels without regenerating the landscape.

A separate optional direction is a static lithospheric plate model that could guide mountain ranges, volcanism and hydrothermal vent placement.
