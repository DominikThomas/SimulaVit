# Continuous TIN river drainage: implementation and validation

> **Foundation implementation record, not a current license/test-status report.** The October license failure and original visual gate below are historical. Later [lake surfaces/live results](TinLakes.md), [routing](TinLakeRouting.md), [drainage planning](OceanDirectedDrainagePlanning.md), [sediment channels](SedimentRiverMeanders.md) and [presentation cache](GeodesicRiverPresentationCache.md) extend this foundation. Complete current hydrology visual acceptance still is not established by those individual reports. Current migration gates: [roadmap](GEODESIC_MIGRATION_ROADMAP.md).


2026-10-11. Branch: `codex/implement-geodesic-river-drainage`.

**VISUAL ACCEPTANCE PENDING.** The Unity Editor started but exited with “No valid Unity Editor license found” and missing `com.unity.editor.headless` entitlement. No licensed seed-123456 screenshot was produced or inspected. Native Unity integration tests and actual ribbon rendering remain unverified. The managed results below establish algorithm behavior; they do not establish the requested planet appearance.

## Active routing and preserved references

`GeodesicRiverSystem.Initialize` now invokes continuous TIN hydrology. The former active L7 path used `GeodesicDrainageGraph` priority-filled **vertex receivers**, a half-strength vertex filter, and `GeodesicVisibleHydrology.InteriorPath` to alter the appearance of already-selected receiver edges. It also rendered reaches with visible uphill diagnostics. Those receivers and interior-point adjustments no longer choose active river paths.

The old files, inactive L6 reference initializer, existing lake geometry implementation, inland-sea/ocean mapping, and historical commits remain available. Commit `1a2b73a` is the previous L7 method; a local reference branch `reference/l7-vertex-rivers-1a2b73a` preserves it. Historical `6f48085` remains in the branch history. No lake basin rendering code was changed.

Simulation remains L6 and rendering remains L7. The new tracer shares the existing render geometry's vertex and triangle arrays. It builds three-neighbor triangle adjacency and an incident triangle fan for each vertex. The existing lightweight vertex adjacency is used for retained-ocean mapping, never to select geometric river receivers. It does not build an additional full `GeodesicGridTopology`.

## Authoritative height and terrain agreement

The source is the completed `surfaceMesh.vertices`, after the planet's terrain and inland-sea/bathymetry processing. Visible vertex heights are their radial magnitudes. The authoritative `HydrologyHeight` is a separate array, with linear interpolation inside each render facet.

### Experimental coastal depression correction

**Advanced → Coastal depression correction** defaults to **Off**. The correction runs
after terrain displacement and optional geological basin infill, before environment
initialization and TIN construction. It works with geological infill disabled.
When both are on, the correction protects the earlier infill edits and their immediate
neighbors. It requires a retained primary ocean and Visible hydrology with zero TIN
filtering. Incompatible configurations are reported and skipped.

In the archived campaign `20261209-133539-79809908`, all 15 experiments completed
and all same-seed initial fingerprints matched. The final A/B totals were 1,944/869
isolated components. Using a diameter of at most 2% of radius and at most four
render edges to the primary ocean, counts were 471/411, network terminals were
95/84, and modeled runoff was 27.46/70.71. B had 341 render-only components in
that window. Missing rendered contacts increased from 73 to 107. B/C had identical
reported terrain and drainage outcomes. Seed 123456's matched inland footprints
near original floors 79068 and 81567 fell from 1.222019 to 0.121132 and from
0.650402 to 0.005537, respectively. These are counts and estimates from the
archived vertex-resolution survey. They cannot establish that every screened
pocket is an artefact or that a rendered mouth gap is a routing failure. Some
final pockets appeared after the proposed correction's insertion point. For
example seed 283 floor 16696 was present after B's geological infill and absent
from A's displaced-stage component list under that floor ID.

The simulation mask samples a coarser topology than the terrain TIN. Fine terrain
sampling, interpolation, and mapped bathymetry can leave a low render pocket
without a corresponding coarse submerged component. Facet sag can also carry a
submerged passage between nominally dry vertices. The planner floods from exposed
geometry in all retained seas and measures distance and minimax barriers to the
primary ocean separately. Coarse/render disagreement and render-only membership
alone never justify edits. The targeted component must have a witnessed local
closed floor, a dry facet rim clear of the sea sphere, and sufficient depth to
separate it from numerical and facet-scale ambiguity. Retained water, its
immediate margin, coarse components above the size limit, and neighboring
submerged pockets are protected. A high-relief rim also disqualifies a proposal.

**Fill only** grows a descending profile from a low, already downhill coastward
approach back into the enclosed floor. It blends the resulting relief over the
nearby shoulders. It does not lift the downstream approach to create an outlet.
**Fill and limited breach** tries that procedure first. It can then lower a local
dry saddle within its own cut budget. The cut is tapered into the adjacent dry
terrain and the planner restores as much of the original saddle as the descending
profile permits. Edits are checked for lift, cut, transition grade and spherical facet
footprint. No candidate can add wet geometry or change retained marine occupancy.

Each proposal uses a bounded compact copy of the real spherical TIN with boundary
outflow disabled. The production facet tracer must reach a primary-ocean witness
from the corrected floor and from nearby source facets that previously fed the
pocket. It checks completed-surface radial grade as well as TIN grade. Nearby
probes reject new or relocated sinks, broken ocean routes, and changes away from
a known receiving sea. Edited facets must remain entirely above sea level,
including their exact interior and edge minima. Accepted batches reserve their
verified paths and do a final submerged component check before mesh assignment.
The bounded search can reject pockets with feasible outlets elsewhere. It is not
a second planet-wide hydrology model. The subsequent authoritative TIN, lake and
corridor graph and the independent rendered outlet audit remain the final evidence.

| Startup control | Experimental default | Meaning |
|---|---:|---|
| Maximum equivalent diameter | 2% | Diameter of a disk with the sampled footprint, divided by base planet radius |
| Maximum render edges to primary ocean | 4 | Fewest render-mesh edges to an exposed primary-water witness |
| Maximum coastal distance | 0% | Additional shortest graph distance limit as a share of radius. Zero disables this extra screen |
| Maximum depression depth and barrier | 0.1% each | Floor depth and minimax primary-ocean crest above sea level, divided by base radius |
| Maximum lift and cut | 0.2% / 0.05% | Per-vertex radius changes, divided by base radius. Cuts apply only in the breach mode |
| Transition width | 2 edges | Maximum local shoulder search rings, with a smooth distance taper |
| Maximum route length | 8 | Graph edge budget for the approach and a length cap of that count times the mean area-derived render spacing, also checked on the verified floor trace |
| Maximum transition grade | 8% | Absolute edge rise divided by surface edge length. Existing steeper edges cannot be steepened |
| Maximum affected area | 0.2% | Combined area of incident edited facets divided by full planet area |

Render edges get shorter as subdivision rises. An L7 mean spacing estimated as
`radius × sqrt(4π / renderVertexCount)` is about 0.00876 times radius. Four edges
are therefore roughly 3.5% of radius at L7, with local variation and graph sampling.
The fixed upper budgets are 192 candidate patches, 1,400 surveyed neighborhood
vertices per patch, and 192 tracer steps per probe. These conservative experimental
limits and the numerical guards can yield zero accepted proposals.

The corrected render positions supply subsequent height queries, TIN generation,
and matching collider geometry. The physical snapshot remains an upstream
pre-correction record. The correction is re-evaluated from that surface on each
generation when enabled. Normalized settings and an algorithm tag enter the
downstream carving and TIN keys, and dependent lake, delivery and presentation
snapshots inherit the new authority. The Off path retains its existing key layout.
Later valley carving and sediment stages keep their existing behavior. Final
production evidence can differ from the local proof and is reported as such.

Search the log for `[GeodesicCoastalAudit]`. The audit includes
`after-coastal-correction`, separate **mint fill** and **violet breach cut**
overlays, signed edit totals, site decisions and final production floor/source
results. The campaign writes `coastal-corrections.csv` and
`coastal-correction-summary.csv` alongside the existing paired reports.
Retained sea counts and protection checks are separate from runoff. A raw TIN
drainage gain, a corridor or lake delivery link, and rendered mouth contact are
different evidence.

#### Archived A/D/E campaign

Campaign `20261209-152712-3b9f9363` used profile `A_1000_Basic`. All six jobs
completed, and the same-seed initial height, topology and ocean-mask fingerprints
matched. D and E each accepted two of 63 eligible candidates, both on seed 123456.
Each applied the same fill volume of approximately 0.00003126 planet units³ and
zero cut. The two corrected floors gained production primary-ocean traces.

The final 2%-diameter, four-render-edge window contained 156 pockets in A and 154
in D and E. All three variants had 32 associated network terminals. Stranded runoff
was 9.784207 in A and 9.689030 in D and E. Across the 54 unique sampled network
source triangles from those baseline terminals, neither correction gained a raw
TIN ocean route or logical ocean delivery. Missing rendered contacts stayed at 26,
and accepted sediment corridors stayed at 40. The paired reports recorded zero
new isolated components and retained-water connectivity changes. Mean correction
time over the four D/E jobs was 501 ms.

| Seed | Baseline floor | D / E outcome | Baseline pocket runoff | Evidence |
|---|---:|---|---:|---|
| 123456 | 133387 | No bounded dry route / transition grade | 0.533 | Render-only pocket with a network terminal. The E proposal reached the edit grade gate. |
| 123456 | 155204 | No bounded dry route / transition grade | 0.331 | Network terminal and coarse component 334. The E proposal reached the edit grade gate. |
| 123456 | 109023 | Depth-or-barrier / depth-or-barrier | 0.420 | Barrier 0.014419 exceeded the 0.008 cap. Depth 0.001829 passed. Also maps to excluded coarse component 67, which a looser barrier would leave subject to protection. |
| 123456 | 123483 | Accepted / accepted | 0.060 | Render-only pocket with no baseline network terminal. |
| 123456 | 113279 | Accepted / accepted | 0.035 | Render-only pocket with no baseline network terminal. |
| 283 | 80447 | No bounded dry route / no bounded dry route | 0.431 | Render-only pocket with a network terminal. The archive has no search counters. |
| 283 | 108160 | Protected or overlapping / protected or overlapping | 0.224 | Network terminal and excluded coarse component 170. The archive cannot identify the triggering protection. |
| 283 | 7826 | Local floor routing failure / transition grade | 0.201 | Network terminal and coarse component 173. D reached facet verification. E records the last rejection. |
| 283 | 63713 | Local floor OceanCoast / local floor OceanCoast | 0.066 | Render-only pocket with a network terminal. Endpoint witness details were absent from the archive. |
| 283 | 949 | Protected or overlapping / protected or overlapping | 0.012 | Excluded coarse component 39 and no baseline network terminal. The triggering protection is unknown. |

D recorded 32 failed bounded-route searches and two final transition-grade
rejections. E recorded 13 and 26 respectively. E retained only the final outcome
per pocket, so that shift describes which gate was exposed by the last attempt.
It does not establish how many distinct viable profiles were considered.

#### Rejection diagnostics

| Archived reason | What the code tested |
|---|---|
| `local-floor:OceanCoast` | The compact TIN reached a coast. Its `OceanCoast` result alone can use a facet with a single frozen retained-water corner. The correction additionally requires two path samples, an exact retained boundary at the terminal point, an unambiguous primary coarse component among retained corners, and an exposed primary-water witness on that facet. The new trace export distinguishes missing retained contact, non-primary attribution, mixed or unmapped corners, missing exposed primary witness, and a trace without a segment. |
| `local-floor:RoutingFailure` | The production facet tracer rejected a step or stopped at its step budget. Capture records its specific failure kind and the failed transition's global facets. |
| `local-floor:TrueClosedBasin` | The proposed continuous facet profile still ended in a closed minimum. The dry graph approach alone did not establish an outlet for the floor. |
| `no-bounded-dry-route` | The search grows paths inland from frozen exposed primary-ocean roots. It can exhaust the local patch, edge or physical arc budget, encounter wet or protected terrain, or fail to maintain required downhill head under the crest and cut limits. It retains one lowest-height label per vertex. Search counters show observed blockers and may overlap when multiple terms bind. |
| `transition-grade` | The first failing edited edge exceeded the greater of its original grade and the configured cap, plus the numerical tolerance divided by arc length. The attempt export includes both vertices, all grades as rise over arc length, the excess, and whether the edge belongs to the planned approach, blend or core neighborhood. |
| `protected-or-overlapping` | The original pocket touched a protected vertex, its one-ring margin, or an earlier accepted correction's reserved facets or path. The current report separates direct and adjacent protection for the primary ocean, other retained seas, connected wet terrain, large coarse basins, and geological edits. Edit and route failures can separately identify adjacent isolated pockets and prior correction witnesses. |
| `no-witnessed-closed-floor:FlatRequiringRouting` | The original floor trace found an unresolved flat face or level gutter before any proposal. The planner requires a confirmed closed minimum and skips this site at every route, grade, blend, barrier and cut setting. |

Compact patches disable boundary outflow. A trace can still end on or near a patch
edge, which is recorded separately as context. The verified arc-length budget
is checked after primary contact and has its own rejection code. Neither is
itself the cause of the archived `local-floor:OceanCoast` code.

#### Launching parameter sensitivity runs

Open **Tools → Hydrology → Coastal Audit Campaign**, select `A_1000_Basic`
or another compatible profile, and select **Use first sensitivity selection**
to run `A,E,G15,R12,M` on seeds `123456,283`. Edit **Fixed seeds** and
**Variants** to select a subset. Press **Start campaign**. Hybrid selections
automatically include a fresh A for the same seeds. E and its derivatives use
the fixed reference settings above, while D uses the selected profile's coastal
numeric settings. A, D and the hybrid variants disable geological infill.
B and C retain their existing campaign roles.

| Variant | Changes from E |
|---|---|
| G15 / G25 | Transition grade 15% / 25% |
| R12 / R16 | Route budget 12 / 16 edges |
| W3 | Blend width 3 edges |
| B03 | Maximum barrier 0.3% of base radius |
| C01 | Maximum cut 0.1% of base radius |
| M | Grade 15%, route 12 edges |
| H | Grade 25%, route 16 edges, blend 3 edges, barrier 0.3%, cut 0.1% |

Use **Custom sensitivity definitions** to add one named variant per line, for
example `GRADE12_ROUTE10: grade=12 route=10`, then include that name in
**Variants**. Grade, barrier and cut use percentage values. Route and blend use
integer render-edge counts. Every definition inherits E and can override only
these five controls.

For batch mode, run from the project directory, substituting the Unity executable
path. The same custom definitions can be passed in a file with
`-coastalVariantFile`.

```powershell
& 'C:\path\to\Unity.exe' -batchmode -projectPath "$PWD" -executeMethod CoastalAuditCampaign.RunBatch -coastalProfile A_1000_Basic -coastalSeeds '123456,283' -coastalVariants 'A,E,G15,R12,M' -logFile coastal-sensitivity.log
```

In the Editor, **Cancel** checkpoints after the current stage returns. Use
**Open campaign folder** and **Resume incomplete campaign** on the same source
and configuration. Batch mode accepts `-coastalResume <campaign-directory>`
in place of new-campaign flags and exits at completion. Omit `-quit` for the
update-driven runner. For visual inspection, select the experiment and enter its
**Replay floor vertex**, then choose **Replay selected experiment**. To rebuild
reports from stored data, use **Save limits and rebuild reports** or the batch
flag `-coastalReportOnly <campaign-directory>`.

The new reports include `coastal-correction-attempts.csv` and
`coastal-correction-traces.csv`. The `coastal-network-*.csv` reports use a fixed
2%-diameter, four-edge window even if general post-processing filters differ.
They match pockets by shared render vertices and compare the same sampled
baseline network source triangles. They identify accepted pockets with and
without attributable baseline terminals, independently record raw TIN routes,
lake and corridor delivery, and report stranded runoff. Terminal gain counts
indicate evidence from at least one sampled source. Runoff attributed to the
affected baseline terminals represents their original runoff. The fraction
newly delivered cannot be inferred from those counts. The existing paired
reports contain the fingerprint checks, inland footprints, sediment changes
and rendered mouth evidence.

Start with the individual grade and route changes and use M to assess their
interaction. Use B03 on seed 123456 to isolate the crest screen at floor 109023.
The same barrier setting also affects the rim-relief ceiling and permitted
approach crest. Consider W3 if grade failures concentrate on the blend. The
route and blend settings also change patch extent and may exhaust the fixed
1,400-vertex cap. H is best interpreted after the individual experiments.
If the broader variants still fail on network-associated pockets, examine the
single-label, first-approach search and single tapered profile per cut budget.
A bounded set of distinct approach profiles, graded to minimize terrain edits
and evaluated with the existing facet and water protections, would test whether
the current proposal search is the limiting factor. No sensitivity results are
available yet.

The default filter strength is **zero**, so the initial debug field is the completed terrain. An optional single neighbor pass is capped at 0.1 strength. Its mean and maximum changes are measured. If tracing or joining encounters a material visible rise, the entire filtered field, accumulation, and networks are recomputed with half the filtering strength, eventually returning to raw heights. Epsilon is never increased during this retry.

Hydrological epsilon is capped at `min(2e-6, planetRadius * 2.5e-7)` local units, and may be configured smaller. A separate visible micro bump allowance is `completedTerrainRelief * visibleMicroBumpFraction`, with a default fraction of 0.001 and maximum 0.002. Logical tracing uses the hydrology and visible vertex elevation fields. Both are affine with the same barycentric weights, so their extrema on each facet segment are at its endpoints. The visible field still rejects real elevation obstacles when hydrology uses a filtered field.

Every accepted logical step checks the start, endpoint, and running minima. This enforces `H(next) <= H(current) + epsilon` and also prevents an epsilon staircase across a plateau. The exact ray/triangle radius is a separate physical profile. Its analytic interior minimum still governs exposed overflow checks and incision proposal traces. Presentation uses that plane for intersection and surface clearance and grades the scalar elevation along it. For a level spherical edge, the chord has a lower midpoint and unchanged vertex elevation. A genuine visible elevation rise still fails the grade check at its original tolerance. Tiny depressions can stop as classified sinks. The lower-star lake sweep and its independent qualification thresholds are described separately. [Lake routing and spill diagnostics](TinLakeRouting.md)

## Gradients, tracing, and flats

For each triangle, the two local edge vectors define the facet plane. Solving their 2-by-2 Gram system fits the linear height plane and yields `-gradient(height)` and its three barycentric rates. On the sphere this is the local chord plane of the existing TIN. Normalization maps its path to the same spherical facet and preserves the interpolated height ordering.

The tracer follows that gradient from the entry point to the exact edge intersection. It transfers the same point into a incident facet and recalculates the feasible direction. It does not nudge across an uphill boundary. When both facets slope toward a valley edge, it follows the constrained downhill edge direction. At a vertex, it examines the incident fan for a feasible interior descent. Ordinary triangle interiors are crossed directly; centroid-to-centroid lines are never drawn.

Flat facets use deterministic breadth-first distance to a real downhill or coast exit. A witnessed lake departure applies its facet and footprint predicate to the candidate start and end before ranking flat exits. If an ordinary plateau has no outlet, it stops as `FlatRequiringRouting`. A level valley gutter between non-flat facets is also an unresolved flat. Other minima are classified as `TrueClosedBasin` or `TinyNoiseDepression` using the material one-ring barrier. This classification uses local relief. Numerical and logical grade failures remain explicit `RoutingFailure` cases.

## Triangle drainage, runoff, and whole networks

Each land facet contributes its physical spherical area, with uniform runoff per unit area. The configured threshold retains the L6 mean-cell-area conversion. At radius 8 and configured threshold 8, it is **0.157071963 local area units**, approximately 64 mean L7 triangle areas, equivalent to the previous 8 mean L6 cells. Increasing hydrology resolution therefore does not lower the physical threshold.

A triangle's entry position can change its exit edge. For that reason, accumulation traces each triangle's area parcel through the continuous field and counts its contribution once in each visited facet. Parcels stop exactly where their accepted route stops. `TriangleReceiver` records a representative first transfer for threshold-source connectivity and diagnostics; it is not used to draw the path or force all incoming water through the centroid's exit.

Visible sources initiate whole downstream traces. Visibility continues to their termination rather than being suppressed reach by reach. Ribbon width retains the maximum encountered discharge downstream. A tributary joins an existing channel only when a continuous accepted downhill connector can be built inside their common facet, with an exact existing junction sample. The entire downstream trunk is revalidated against the tributary's minimum before accepting the join. Rejected joins retain the gradient route.

An active representative-connectivity component without a valid visible source remains undrawn and is recorded by triangle id as a routing failure. This avoids restarting an independent downstream reach to conceal a break. The managed fixture has six such ambiguities, which need inspection.

## Ocean authority and post-processing

The original retained L6 OceanMask, inland-sea exclusions, and L7 submerged connectivity remain authoritative for ocean identity. Shoreline termination intersects the actual completed facet with the sea sphere. If ocean authority is acquired at an already-submerged shared edge, the same continuous path is clipped back to its exact shoreline crossing. The mask is not expanded into an excluded inland basin. Mouth metadata references retained L6 ocean cells.

Raw float centrelines, optional interpolation, and projected centrelines are checked at **every crossed facet** for elevation extrema and completed-plane intersections. The raw path retains its facet handoffs. Drape samples use the existing surface offset, so a segment between intersections on the same face follows its planar geometry. Rejected interpolation falls back to the raw path. Actual presentation failures leave the logical network and confluence available to delivery. `[GeodesicRiverContinuity]` reports logical breaks, radial rises, radial-only rises and presentation rejections at the effective hydrology subdivision. `visibleMaterialUphillSegments` and `visibleRidgeCrossings` measure visible vertex elevation. The opt-in grade diagnostics can also inspect the radial profiles of accepted paths.

Thin raw gradient lines are the default output (`drawRawTrianglePaths = true`). Ribbons use three columns: independently projected banks plus explicit vertices on the checked centreline. Projecting banks cannot shift the centreline to a new route. All drainage work occurs during initialization or explicit rebuild/runoff calls; there is no per-frame drainage callback.

## Verification results

The Linux managed runner compiled the actual hydrology sources against the installed Unity assemblies and executed **84 tests: 84 passed, 0 failed**. These comprise 19 new TIN tests and 65 preserved algorithm tests. The river component also passed a compilation-only owner-API contract check; this is not a full native Unity project compilation.

All required terrain fixtures pass: analytic plane, V valley, ridge, saddle, winding valley, closed bowl, and tiny numerical flat. Additional checks cover flat-to-gradient continuity, unresolved gutter classification, visible hill rejection before adding a segment, no runoff propagation across a rejected continuation, exact confluence samples, spherical area conservation, coast intersection, projection, rejected smoothing fallback, and reduction of filtering without changing epsilon.

The winding-valley invariance test uses a refined 96-by-96 grid, flipped diagonals, and a 0.47-radian rotation in world coordinates. Maximum measured path deviations are **0.0294628** for diagonal flips and **0.0365568** for rotation, below the 0.14 fixture-unit limit. The coarser representation produced actual local minima; the tracer stopped at those minima rather than crossing their barriers.

Reproduce the managed checks:

```sh
python3 Tools/ValidateTinHydrology.py --unity-data /path/to/Unity/Editor/Data --benchmark 7
```

The seed-123456 benchmark is an explicitly **reconstructed managed fixture**: radius 8, Earthlike deterministic sampler with direct seed 123456, retained ocean components, L7 render geometry, and L6 threshold conversion. It does not reproduce every serialized scene setting, derived seed, bathymetry edit, or the final native Unity scene.

| Fixture measurement | Result |
| --- | ---: |
| Render vertices / hydrology triangles | 163842 / 327680 |
| Active river triangles | 1009 |
| Networks / sources | 424 / 424 |
| Confluences | 65 |
| Ocean terminations | 23 |
| Closed-minimum terminations | 315 |
| Tiny noise depression / unresolved flat terminations | 19 / 2 |
| Unexpected connectivity components / rendered inland breaks | 6 / 0 |
| Hydrology downhill / flat / uphill segments | 1574 / 13 / **0** |
| Completed-visible downhill / minor bump / material uphill segments | 1287 / 300 / **0** |
| Visible ridge crossings | **0** |
| Raw / projected paths passing all guards | 424 / 424 |
| Maximum hydrological uphill excursion after float conversion | 1.34558649e-8 |
| Maximum completed-visible micro excursion | 0.00010956173 |
| Mean / maximum network length, local units | 0.135187 / 0.962988 |
| Additional full simulation topology builds | **0** |

The fixture is heavily basin-terminated and its mean network length is short. It does **not** establish the requested long, recognizable, continuous drainage trees, fewer fragments than the historical implementations, or their visual absence of geodesic patterns. Those remain acceptance criteria for the actual licensed capture. Closed minima were not bridged to improve these numbers.

Measured managed costs on this run: height filtering **8.61 ms**, adjacency **62.44 ms**, triangle gradients/visible planes **188.06 ms**, flat topology **1.65 ms**, parcel accumulation **7330.46 ms**, network extraction/tracing **74.59 ms**, total reconstructed generation and validation **11857.39 ms**. Representative receiver discovery occurs during parcel tracing. Native ribbon generation was not executed; its benchmark time is zero, not a native performance measurement. Runtime capture logs will record actual ribbon and total generation cost.

## Licensed seed-123456 acceptance

Generate the actual scene with simulation L6, render L7, rivers on, and lakes off, using the same settings and camera for all views.

1. Capture the old vertex result from preserved commit `1a2b73a` as comparison A.
2. On the new branch, keep raw triangle paths enabled and refresh river visuals. Use **Tools > Hydrology > Capture Raw TIN Rivers (seed 123456)** for B. Inspect slope agreement, closed minima, the six connectivity ambiguities, tributary joins, and path continuity.
3. Only after inspecting and accepting B, disable raw paths and refresh visuals. Use **Tools > Hydrology > Capture TIN Ribbons After Raw Acceptance (seed 123456)** for C.

The new capture menus save the actual camera image, settings, complete diagnostics, classified terminations, and unrouted triangle ids under `Artifacts/TinHydrology/`. No A, B, or C licensed image was captured here. **VISUAL ACCEPTANCE PENDING. Lakes remain OFF.**
