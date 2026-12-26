# H1 numerical evidence

[Audit and H2 decision](../../Docs/INDEPENDENT_TERRAIN_HYDROLOGY_AUDIT.md)

This directory is independent of Unity. The extract requires the **audited branch** at `1eec5bdb7c883bf59a8e831cb0d92be1af524695`. The workspace's initial checkout matches outdated main. Copying these files onto that checkout does not provide the audited C# sources.

## Replay

Run Bash in this directory with .NET SDK 8.0.408, Python 3.12.14 and the four packages below. H1 ran on Linux x86-64 with a two-CPU quota and 8 GiB cgroup memory. Results include JIT and GC variability. Use a fresh, writable, ignored directory outside Assets. No Unity, GPU, license, Git commit or saved settings are needed. If the matching checkout already exists, set SRC to its absolute path and omit the fetch and worktree steps.

```bash
SHA=1eec5bdb7c883bf59a8e831cb0d92be1af524695
D=$(mktemp -d)
git fetch --no-tags origin codex/implement-geodesic-planet-prototype-mode
git worktree add --detach "$D/source" "$SHA"
SRC="$D/source"
test "$(git -C "$SRC" rev-parse HEAD)" = "$SHA" || exit 1
git -C "$SRC" status --short
python3 -m venv "$D/venv"
source "$D/venv/bin/activate"
python -m pip install numpy==2.3.5 scipy==1.17.0 pandas==2.2.3 matplotlib==3.10.8
curl -fsSL https://api.nuget.org/v3-flatcontainer/nunit/3.14.0/nunit.3.14.0.nupkg -o "$D/nunit.zip"
echo "0ae3ffab91e8bcf59f016dc2b72fd0c518bb5698f2909dd30cbab94c4348e8a6  $D/nunit.zip" | sha256sum -c -
unzip "$D/nunit.zip" lib/netstandard2.0/nunit.framework.dll -d "$D"
mkdir "$D/out"
python prepare.py "$SRC" "$D/build" "$D/lib/netstandard2.0/nunit.framework.dll"
dotnet build "$D/build" -c Release
APP="$D/build/bin/Release/net8.0/Audit.dll"
dotnet "$APP" > "$D/out/tests.txt" || echo "Check test failures in $D/out/tests.txt"
SEEDS=(123456 283 42 987654 20261209)
dotnet "$APP" "$D/grid" "${SEEDS[@]}" 2>"$D/grid.log"
dotnet "$APP" --downstream "$D/chain" "${SEEDS[@]}" 2>"$D/chain.log"
python -B analyze.py "$D/grid" "$D/out" > "$D/out/failures.txt"
python -B attribution.py "$D/grid" "$D/out"
python -B downstream.py "$D/chain" "$D/out" "$D/grid"
cp figure.py "$D/out/"
python "$D/out/figure.py"
echo "$D/out"
```

Check exit status at each step. The no-argument runner exits with the failure count, two here. The other invocations should exit zero. The first run of the study stopped at an outlet exception. The final harness catches specifically that exception, records the first failure per affected world and continues with raw metrics. It never accepts a fabricated outlet. Failed worlds have blank lake and delivery statistics in the CSV. Their temporary JSON delivery fields and progress log use the raw graph only. Preserve stderr for troubleshooting. The downstream run exercised no such exception.

## Boundaries

* `prepare.py` copies named C# files to a disposable project. It removes Unity mesh construction, truncates unused helper tails, copies the positive interior target-coverage block of PlanetGenerator with constants for 70%, radius 8 and version 2, and selects the independent parts of the ocean tests. It uses no source rewriting inside sampler, TIN, basin, carving, logical lake routing, corridor planning or delivery algorithms.
* `Compat.cs` approximates Unity float vector and scalar math and supplies attributes, colors and limited error-log matching. `Program.cs` calls selected synchronous NUnit tests and test cases in isolated assertion contexts, then probes both failures. This excludes Unity lifecycle, editor-only code, native rendering, engine serialization, PlayMode and four ocean fixture methods needing additional integration types. Other suites are outside this harness. `tests.txt` lists the exact cases.
* `Study.cs` wires the stages, sets scene spectrum and experimental constants, implements the alternatives and writes temporary arrays. Configuration and omissions are detailed in the report. Raw records use little-endian arrays, with field order in Study and readers in `analyze.py`. The retained evidence is compact CSV and text. Temporary dumps are hundreds of MB. The final test runner adds probes and the downstream mode adds carving and corridor measurements to the original study. Repeated L7 base and lift arrays, path text and basin records were byte-compared by `downstream.py`. No equivalence to Unity or other CPUs follows from this.
* Compare CSV files by seed, level and variant. Ignore timing fields when checking replay. The scripts verify manifold adjacency, 12 pentagons, sphere area, runoff input area, junction ordering and case counts. `figure.py` reads downstream.csv next to itself. It renders a data plot.

## Metric key

Lengths use planet units. Area, volume and unit-density runoff use corresponding powers or area equivalents. Each row represents one world. Quantiles are within-world. Names refer to raw, pre-lake data unless indicated.

| Fields | Interpretation |
| --- | --- |
| seed, terrainSeed, level, sea, q | Master and derived seeds, render subdivision, sea radius, extraction discharge threshold. Simulation L6 throughout. |
| setup, tin_s, lake_s, total | Wall seconds from per-case sampling through lake delivery, excluding shared topology/mapping, diagnostic export and corridor step. setup includes terrain and masks. tin_s is final BuildAdaptive. lake_s includes basin inventory, lake geometry/routing and delivery. A failed arm times the attempt and raw fallback analysis. The initial lift plan is derived from the paired baseline after timing. |
| simArea, simMin/Max, simSeas, simExcluded, simFlips | Unit sphere simulation cell area sum and range, component counts and fraction of simulation cell IDs changing retained status against same-level base. |
| wet, wetFlips, above, edited, rmse, highOverlap, h50/99 | Reference area fractions for retained render water and its change, absolute above-sea area, visible changed vertex count, area-weighted radius error, retained fraction of baseline highest 5% vertex set by area, unweighted sea-relative visible vertex percentiles. Vertex areas lump a third of each incident spherical triangle. |
| min/maxEdge, slope50/95, rough, dropVsSlope, strictMin, pentMin | Arc length range, absolute routing drop per arc and mean absolute drop on edges with both visible endpoints above sea. Area disagreement between two hypothetical vertex selectors over above-sea vertices having a lower neighbor. Strict routing minima above visible sea and subset at the original 12 vertices. |
| reversal, revAmplitude | Sign reversal against L7 interpolated baseline on jointly above-sea edges with reference drop over 2e-6 and median absolute new drop there. |
| basins, leaf, high, sub, shelves, smallHighInland/Coast, subNear, smallSubNear | First-spill hierarchy counts, including overlapping parents. Routing floor more than 2e-6 above or below sea. Small means clipped equivalent diameter below .02R. Inland means angular separation above .04 radians from nearest primary-labelled render vertex. |
| p50/90depth, p90area/volume, spill90 | Above-sea basin quantiles. Each member facet is clipped to positive depth under linear interpolation and scaled by spherical reference area. One positive corner contributes its two crossing fractions multiplied, times facet area, with mean depth one third the positive depth. Two positive corners use full integral less the negative tip. Spill is sea-relative. Closed roots have no spill. |
| bigRef, bigSame | Baseline records of area ≥.1 and depth ≥.005 and number still clearing both at the same floor vertex. Screening proxy sensitive to floor shifts. |
| isolated, isolatedArea, largestIslandWater | Count, combined and maximum lumped area of connected visibly submerged non-retained vertex components. These include legitimate inland waters. |
| rawOcean/Closed/Tiny/Flat/Failure, rawQSmallHighInland, rawQSubNear, catch90/Max, highFlowSmall | Independent centroid source area grouped by TIN termination, direct area mapped by Basins.Find for the two specified groups, quantiles of positive direct assignments and count of small high floors exceeding or meeting q. No parent propagation. A99/Amax use exposed facet accumulations including transit. |
| endpointShift, active, uncovered, ambiguities, rejected, radial, uphill | Common exposed area whose terminal facet centroid moves over .16 units (chord approximation with mean vectors), active and uncovered triangle counts, unresolved extraction components, rejected visible steps, material completed-radius rises and interpolated uphill segments. |
| networks, joins, n*, length, L50/90, density, longArcs, tree90/Max | Extracted arcs and termination counts, length sum, arc percentiles, sum per exposed area, arcs ≥.4, and total lengths per joined tree. Sum each tributary once. No rendered width or lake clipping. |
| sinu50, turn90, turns, sharp | Median arc length / endpoint great-circle distance for arcs ≥.2 with separation >.001. Resample those length-qualified polylines every .1, compare successive great-circle normals, report 90th percentile degrees, turn count and number over 60°. Few long samples in some worlds. |
| lakeFailed, lakes, blocked, flowErrors, TotalRunoff through InvalidMemberships | Logical lake build status, node counts and disjoint delivery accounting before corridors. Residual includes unresolved water as a separate bin. |
| attribution.csv | Before and after direct TIN parcel assignments to the exact lifted floor IDs, exposure to each terminal label, depth, area and edited volume. Volume uses linear vertex differences over reference area. |
| downstream.csv | Same raw fields, with post_ fields for accepted cuts per pass, timings, clipped lake geometry area, primary corridor selection/verification and final delivery. pair* and sameSpill compare with pairedRef. pairExposureDiff is absolute area changing centroid wetness. pairVolLoss10 counts matched floors losing >10% volume, excluding absent floors. lakeFlip and corridorFlip are fractions of common exposed area changing binary confirmed-ocean status, irrespective of component and path. |
