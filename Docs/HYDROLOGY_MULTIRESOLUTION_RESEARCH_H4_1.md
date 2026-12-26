# H4.1 · Hydrology-preserving multiresolution terrain generation

H4.1 investigates whether adding fine relief around inherited drainage produces more coherent valleys. H1 measured about three times as many strict above-sea minima when procedural terrain was sampled afresh at L7 instead of interpolated from L6. H3.0 found the same direction in native Unity and measured a 45.7% drop in raw network length across the paired L7 generations at the saved threshold. The H4.1 Editor prototype applies the current H3.1 presentation path to four matched terrain variants. [H1](INDEPENDENT_TERRAIN_HYDROLOGY_AUDIT.md) · [H3.0](NATIVE_HYDROLOGY_VALIDATION_H3.md) · [H4.1 report](HYDROLOGY_MULTIRESOLUTION_REPORT_H4_1.md)

## Experiment

Use fixed seeds 123456, 42, 283, 987654 and 20261209 with the same L6 simulation, radius, profile, runoff density, physical extraction thresholds, sea and retained-ocean policy. Define the protected coarse inventory before viewing the candidate. Include major drainage relationships, significant divides and saddles, first spills, lake and closed-basin storage, and component-specific coastal outlets. Track changes to classified marine geometry or storage explicitly.

| Arm | Terrain input | Purpose |
| --- | --- | --- |
| A | Current native L7 | Measure present relief, connectivity and cost. |
| B | Current native L6 | Measure coarse terrain, drainage and presentation through the native pipeline. |
| C | L6 displaced terrain interpolated to L7 | Separate mesh refinement and finer runoff parcels from procedural detail. |
| D | C plus bounded high-frequency detail | Test whether protected coarse structure can coexist with visible fine relief. |

Use the same fine grid for A, C and D and the same production pipeline for all arms. Solve fresh drainage on each resulting surface. Use the coarse graph and basin inventory to constrain D's altitude changes. Permit new local tributaries and compare actual terminal geometry and catchments across resolutions. [Reproduction and metric definitions](../Research/H41/README.md)

Test smooth spatial attenuation near important valleys and explicit protections around significant saddles, spills and coastal outlets. Use local slope and elevation clearance to bound differences between downstream vertex heights. Distance from a river alone gives no constraint on the grade to an adjacent point or on the location of a divide. If fine elevations require local correction, bound its area, amplitude and volume and attribute any change in flow to the responsible operation.

## Evidence and decision gate

- Preserve intended major receiving bodies and catchment transfers within defined tolerances. Match protected storage footprints, depths, spill elevations and closed terminal identities. Retain legitimate below-sea endorheic basins.
- Measure downstream grades, new saddles and minima, runoff conservation, high-flow continuity and verified junctions. Keep drainage, ribbon contact and visual quality as independent outcomes. Ocean drainage fraction carries no improvement target.
- Compare cross-valley form, visible terrain detail and river naturalness using matched native camera views. Inspect representative mountain, coast and inland storage cases. Check artifacts at the boundaries of protection zones and in unprotected catchments.
- Record native startup time, memory, deterministic regeneration and snapshot dependencies. Keep ocean inventories, temperature and ecosystem placement frozen or account for any unavoidable changes explicitly before considering an experiment for production.

Open design questions include how to choose the inherited river scale, how to handle changed high-flow corridors and spill boundaries, how much fine detail can fit within local relief margins, whether a second routing solve is affordable, and where the coarse and fine models should own future runoff and freshwater storage. Potential gains include coherent valleys and fewer geometric compensations. Risks include loss of plausible new divides, flattened protection bands, changes to coastal habitats and storage, extra generation costs and dependence on a second set of drainage rules.

## H4.1 findings

The five-seed Unity screen completed all 20 jobs. C preserved 95.6% of B's pooled raw network length and matched 42 of 43 significant basin inventories by footprint and position. Both L7 prototypes lost most of one below-sea basin's measured storage before carving and exposed substantially more uncovered active TIN components. D recovered about a quarter of the native midpoint relief amplitude on eligible land and added little visible benefit in the matched views. Its corridor plans rolled back on three seeds, amplifying receiving-water changes after otherwise similar raw drainage.

**Decision A · Retain the current production generator.** Keep coarse interpolation available in the Editor as a control for tracing the changed subsea spill and the uncovered components. The same matched views and physical extraction threshold provide the reference for that investigation. [Research report](HYDROLOGY_MULTIRESOLUTION_REPORT_H4_1.md) · [Five-seed results](../Research/H41/results.csv) · [Paired drainage changes](../Research/H41/paired.csv)
