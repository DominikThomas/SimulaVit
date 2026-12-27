# H4.1 native reproduction

The experiment uses the current geodesic branch and H3.1 presentation. Start with Unity 6000.3.29f1, the existing `Terrain_Audit_NoInfill` profile, and the project closed in other Editors. The run freezes a copy of the input profile and writes per-job settings and results under `work/H41`. All 20 jobs run in one Editor with persistent generation snapshots bypassed.

```powershell
pwsh -NoLogo -NoProfile -File Research/H41/Run-H41.ps1
python Research/H41/summarize.py <campaign-directory> <analysis-directory>
pwsh -NoLogo -NoProfile -File Research/H41/Join-ViewComparison.ps1 -Campaign <campaign-directory> -OutputDirectory <comparison-directory>
```

The campaign directory is the child of the printed run directory that contains `campaign.json`. The summarizer writes `metrics.csv`, `paired.csv` and `summary.json` and identifies incomplete jobs in the status totals. The preview uses camera, light and materials from the existing scene. `view-sites.json` fixes the seed-123456 camera positions, distances and diagnostic marks. Each photographed job stores its screenshots under `experiments/<seed>-<variant>/views`. Normal images show the scene materials. Audit images add the existing coastal overlays. Pass `-Kind audit` to the comparison script to assemble the diagnostic images. [Report](../../Docs/HYDROLOGY_MULTIRESOLUTION_REPORT_H4_1.md) · [Completed metrics](results.csv) · [Paired results](paired.csv)

| Arm | Campaign name | Simulation / render | Input to native terrain pipeline |
| --- | --- | --- | --- |
| A | `T0` | 6 / 7 | Native displaced L7 |
| B | `T_RENDER_DOWN` | 6 / 6 | Native displaced L6 |
| C | `T_H4_C` | 6 / 7 | L6 displacement with altitude interpolated at L7 edge midpoints |
| D | `T_H4_D` | 6 / 7 | C plus bounded residual from the native L7 sample |

Use the fixed seeds 123456, 42, 283, 987654 and 20261209 for the matched screen. Climate and ocean classification remain on the L6 simulation grid. Verify that each same-seed comparison shares the resolved sea level, retained simulation ocean fingerprint and physical extraction threshold. At radius 8, the profile's multiplier of 2 on L6 mean simulation cell area is about 0.03927 square planet units. The major multiplier is 4. All four arms still apply the normal carving, routing, storage, corridor and presentation stages to their resulting terrain.

## Reading the evidence

- Raw measures use the production TIN network after normal terrain carving, before lake integration and ribbon fitting. Emission lengths use spherical centerline arcs grouped by renderer. A reach is an extracted piece of a river system, so its length quantiles are reach quantiles.
- Contact requires the existing geometric check on the masked ocean shell or expected receiver. Grade counts use material interpolated rises. The pre/post subset covers ordinary fitted coastal routes recorded by H3.1 instrumentation. The raw TIN reports its own failure triangles, broken networks and material rises.
- Pairing uses B as the reference. Parcel changes compare the L6 facets with the central child L7 facets at approximately the same locations. Count only common sampled starts in the switch denominator. This is a sample-location comparison. Changes in local-area weighting remain in the full native runoff totals.
- The high-flow cohort uses at most 20 B sources per seed and a minimum of twice the extraction threshold. A deterministic spatial spread avoids counting adjacent starts as independent evidence. Matching uses the nearest available high-flow start within 0.009 unit-sphere chord distance. Check the resulting paths and receivers before attributing a near-neighbor match to the same river.
- Significant basin matching uses 0.1% of sphere area and depth at least 0.005 planet units at radius 8 for spilling basins. It pairs floor directions within 0.018 unit-sphere chord distance and records area, storage volume and spill differences at displaced and solved stages. A match with substantial storage or spill changes needs review. The inventory includes below-sea basins.
- Engine memory is sampled at generation yield boundaries and includes preview diagnostics and process state. The Unity allocation delta is an end-minus-start observation. The managed heap delta depends on GC timing. Generation times exclude the separately timed coastal audit and subsequent PNG writing and are single observations per job. Immutable caches can warm up across jobs.
- The `raw-noise` and `after-bathymetry` audit rows still describe what native sampling would produce at the requested render level. For C and D, start terrain morphology comparisons at `displaced`, where the experimental surface first enters the pipeline.
