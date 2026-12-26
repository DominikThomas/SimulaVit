# H2 reproduction and local validation

[Report](../../Docs/GUARDED_POST_CARVE_EXPERIMENT.md) · [Prespecified design](PROTOCOL.md) · [H1 setup](../H1/README.md)

All paths here are relative to `Research/H2`. H2 requires its H1 sibling and the **geodesic** sources. The supplied archive contains both studies, without a Unity project or SDK. No files need to be installed in Assets for the standalone study.

## Managed runs

Use Linux x86-64, .NET SDK 8.0.408, Python 3.12.14, NumPy 2.3.5, SciPy 1.17.0, NUnit 3.14.0 netstandard2.0. The cloud instance had two CPU equivalents and 8 GiB. Use a fresh temporary directory with at least 3 GB free. Follow [H1 replay](../H1/README.md#replay) through the NUnit unzip step, preserving the activated environment and `D` and `SRC` shell variables. Change into this directory. `SRC` must be a clean checkout at 1eec5bdb7c883bf59a8e831cb0d92be1af524695. The generators read Assets, create temporary copies and never write to SRC. Use Python without optimization so verification assertions run.

```bash
set -eu
W=$(mktemp -d)
NUNIT="$D/lib/netstandard2.0/nunit.framework.dll"
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export PYTHONDONTWRITEBYTECODE=1
sha256sum -c results/freeze.sha256
python build.py "$SRC" "$W/build" "$NUNIT"
dotnet build "$W/build" -c Release
APP="$W/build/bin/Release/net8.0/Audit.dll"
dotnet "$APP" >"$W/core-tests.txt" || test "$?" = 2
diff -u results/tests.txt "$W/core-tests.txt"
dotnet "$APP" "$W/dev" dev 123456 283
python measure.py "$W/dev" >"$W/calibration.json"
diff -u results/calibration.json "$W/calibration.json"
dotnet "$APP" "$W/final" 8 42 123456 283
sha256sum -c results/freeze.sha256
dotnet "$APP" "$W/final" 8 987654 20261209
python report.py "$W/final" "$W/tables"
python handoff.py "$W/final" "$W/tables"
```

The two test failures are recorded in the report. Investigate any different failures. Do not copy historical results into a new run. Development calibration originally preceded the added source-count and outlet round-trip logging. The final reruns reproduced development A and B paths, links, heights and parcel exports byte for byte. H1 data are unnecessary for H2 except the H1 source files. To independently check H1 parity, compare each L7 A `.height` with the first 655,368 bytes of the corresponding H1 `<seed>_7_carve.bin`.

Run the timing screen alone, then the additional post-fit inspection. The latter is a separate instrumented build, with no B policy changes.

```bash
python probe.py "$SRC" "$W/perf" "$NUNIT"
dotnet build "$W/perf" -c Release -p:UseSharedCompilation=false
(
  echo arm,start,carve_s,guard_s,screen_s,total_s,allocatedBytes,peakRSS
  for arm in A B; do
    dotnet "$W/perf/bin/Release/net8.0/Audit.dll" "$W/profile" "$arm"
  done
) > "$W/tables/probe.csv"
python diagnose.py "$SRC" "$W/check" "$NUNIT"
dotnet build "$W/check" -c Release
EX="$W/check/bin/Release/net8.0/Audit.dll"
dotnet "$EX" >"$W/extended.txt" || test "$?" = 2
diff -u results/extended.txt "$W/extended.txt"
dotnet "$EX" "$W/coasts" 283 42 20261209 123456 987654
python verify.py "$W" "$W/tables"
for name in guards metrics handoff membership receivers issues matched traces spatial mouths; do
  diff -u "results/$name.csv" "$W/tables/$name.csv"
done
for name in paths parcels; do
  diff -q <(gzip -dc "results/$name.csv.gz") <(gzip -dc "$W/tables/$name.csv.gz")
done
cut -d, -f1-3,7- results/stages.csv >"$W/expected"
cut -d, -f1-3,7- "$W/tables/stages.csv" | diff -u "$W/expected" -
```

`figure.py` redraws the shipped SVG from the adjacent results tables. Timing, allocations and RSS vary. Cross-platform floating point, compiler and shim differences can move a saddle or contact. Establish repeat parity within a platform before drawing conclusions. A thrown build error, any `.failure`, absent output, changed hash or failed assertion invalidates that comparison. Do not substitute an unverified corridor plan. Preserve the logs and start new output directories after a change.

## What the files measure

* `build.py` reuses H1's project, selected tests, sampler settings and adapters. It takes actual C# geometry and outlet methods from the pinned revision. `Geometry.cs` supplies lightweight vectors and CPU mesh storage. No color, normals or UV equivalence is inferred. `Study2.cs` freezes inputs and applies the policy. `Screen.cs` assembles dependencies, logs records and checks the actual outlet proof serializer. It skips unrelated debug and presentation bookkeeping. We compared the same physical and routing heights before sediment composition. Level beds and corridor edits remain the project's separate final representation.
* `results/stages.csv` contains per-case time from the final solve through export, allocated bytes, process high-water RSS and SHA-256 values. File hashes include raw dumps and metadata. Array hashes cover simulation raw radii and areas, retained and potential water, components, masked shell, mapped labels, frozen positions, trial positions, TIN heights and accumulation and receivers, corridor positions, composed positions/indices, ribbon positions/indices and outlet snapshot. Little-endian, same ordered arrays and pinned lengths. Timings exclude creation of the pair and guard. `probe.csv` separately covers the whole diagnostic path with no prior process for the cold observation and shared geometry/JIT for warm. No Unity snapshot loads.
* `results/metrics.csv` reports A, attempted B, C. Raw length uses the TIN field. Emitted distances use 2R·asin(chord/2) on normalized directions from `OutletAudit.Centerlines`. Bed paths are diagnostic centerlines, with terrain contact checked against actual emitted triangles by the C# audit. `measure.py` follows certified links, advances along the nearest joined segment within 0.000016 in xyz and follows bed branches toward earlier trunks. It stops on gaps, ambiguous extraction, missing geometry or cycles. The additional centerline requirement can be stricter than bank overlap. It does not add a direct link between the two shores of a logical lake. Closed storage is valid. Paths sharing geometry are not independent samples. Where a reach is missing, we assign zero continuity credit and omit it from the emitted p90.
* `paths.csv.gz` records each ordinary source, receiving lake, adjusted path and certified downstream chain. IDs of networks are case-local. Match using the source facet within a fixed subdivision. Peak raw facet Q can include a confluence sample. A source change is ambiguous without spatial matching. `matched.csv` fixes the common cohorts. `handoff.csv` follows clipped sources' lake outlets separately, without granting credit for missing sections. It counts contacts by immediate link, unlike the project summary which follows network chains. `issues.csv` includes inherited defects and failed contact distances. `Gaps` in metrics is the bed router's own counter.
* `orders` uses Strahler order for directly joined ordinary paths, adding tributaries by downstream station. Each source starts at one. Isolated means no verified ordinary tributary and no ordinary receiving network, even if a lake or corridor is present. The short threshold is 0.16. Density divides by all emitted length. Great-circle turn angles use 0.08 arc steps within ordinary reaches. Relief averages both flanks at ±0.01 radians minus the center using inverse squared distance to three TIN vertices. It is a proxy for valley shape on the underlying terrain.
* `guards.csv` gives the first failed eligibility rule and whole-batch flags. Blank counts are zero. `protectedFlow` compares downstream lake ID, terminal state, discharge and contributing set. A changed receiver alone is a precautionary veto. `receivers.csv` separates these cases. `membership.csv` identifies exact contributors gained/lost, verified against sorted int32 parcel hashes. `traces.csv` records every attempted vertex, physical heights and terminal witness. `regression.json` stores floor 90742. Its basin array is parent, floor height, spill, downstream vertex and triangle, spill triangle and barycentrics, conservative member area, footprint hash. The lake array is next lake, terminal, discharge, contributing hash, join ID, termination, point count.
* `parcels.csv.gz` exports changed positive-runoff parcels at both stages. `first` is direct lake ownership, `terminal` is the canonical delivery witness, `lake` indicates terminal storage, `sea` is retained component and `body` resolves that final category. Directions x,y,z are unit facet centroids. `spatial.csv` measures each changed source's nearest edited vertex distance on the sphere. `before` excludes corridor connections. `final` uses the verified plan, reverting to before on rollback. The unverified proposal remains in the temporary `.proposed` file. `errors`, `oceanError`, `inlandError`, `tol`, selection and failure fields in metrics expose verification predicates.
* `mouths.csv` is an A-only exploratory replay. `shell` and `wetMargin` re-query water for the correct component after emission. `fittedHere` means an in-place replacement inside FitOceanOutlet. A supplemental route can arrive pre-fitted. `preMax` is the largest interpolated step on the original path draped with offset, `postMax` uses actual emitted centers. The reference sampler is the pre-corridor terrain. Only ordinary network grades are used for the material-climb finding. Raised beds and modified corridor geometry require separate grade references.
* `tests.txt` and `extended.txt` are overlapping runs, not additive. The H1 reflection driver runs selected NUnit cases and returns the failure count. The extended harness adds shoreline, corridor and lake sediment suites, including managed normals for attribute fixtures. Neither harness emulates the Unity test runner.

## Unity validation

The optional `native.py` **only generates and checks a patch**. It never writes to the analyzed checkout. Use a disposable clean worktree, outside the user's active project, with Unity 6000.3.29f1, PowerShell 7 and Python 3.12. Keep the saved startup profile and caches untouched. The patch targets the existing preview campaign, adds an Editor-only signed surface update in P and an Editor-only pre-rebuild hook in R. It rejects different frozen inputs. The H2 experiments are distinct from the existing coastal A–E variants. Use only T0 and T_RENDER_DOWN. Preview results are experimental even if the Editor reports completion. No persistent world or production installer is supplied.

From the H2 directory, with all files in this archive present and the pinned commit available to Git, use the following in a fresh shell. Use a unique ignored work directory. Existing exports are intentionally never overwritten by the preview hook.

```powershell
$h2 = (Get-Location).Path
$base = Join-Path ([IO.Path]::GetTempPath()) ("H2-" + [guid]::NewGuid().ToString("N"))
$src = Join-Path $base "project"
$session = Join-Path $base "capture"
New-Item -ItemType Directory -Path $session -Force | Out-Null
git worktree add --detach $src 1eec5bdb7c883bf59a8e831cb0d92be1af524695
if ($LASTEXITCODE) { throw "Worktree creation failed" }
python native.py $src "$base/H2.patch"
if ($LASTEXITCODE) { throw "Patch validation failed" }
git -C $src apply "$base/H2.patch"
if ($LASTEXITCODE) { throw "Patch application failed" }
$unity = "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe"
$seeds = "123456,283,42,987654,20261209"
function Invoke-HydrologyPreview([string]$arm) {
  $env:SIMULAVIT_H2 = $session
  $env:SIMULAVIT_H2_ARM = $arm
  try {
    & $unity -batchmode -projectPath $src -executeMethod CoastalAuditCampaign.RunBatch `
      -coastalProfile Terrain_Audit_NoInfill -coastalSeeds $seeds `
      -coastalVariants "T0,T_RENDER_DOWN" -coastalOutput "$base/$arm" -logFile "$base/$arm.log"
    if ($LASTEXITCODE) { throw "Preview failed for $arm" }
  } finally {
    Remove-Item Env:SIMULAVIT_H2, Env:SIMULAVIT_H2_ARM -ErrorAction SilentlyContinue
  }
}
Invoke-HydrologyPreview A
Invoke-HydrologyPreview repeat
Invoke-HydrologyPreview C
```

Use a quoted string for the variant list if your PowerShell wrapper splits the comma. Omit `-quit`. Confirm profile/scene fingerprints, effective no-infill, visible hydrology, zero filter, L6 simulation/L7 render, carving enabled, Q = 8, logical lakes, 5% lake area visibility, both corridor stages, masks, and identical thresholds and seeds. If the profile differs, record that before comparing results. Stop on compilation error, missing profile, missing `.review`, failed job or restoration from an incompatible cache. The existing coastal preview bypasses persistent snapshots. C is an independently regenerated A under the frozen calibration. A full profile may warrant a **new** development calibration before any independent threshold claim.

Before B, inspect A's `<seed>_<level>_A.floors` (floor ID, parent, floor elevation, spill, downstream vertex, conservative area, xyz, member facet IDs). Locate seed 42 by direction (−0.772575, −0.035544, −0.633928), overlapping member triangles and spill geography. If absent, record unmatched. For each of the ten worlds create `<seed>_<level>_locks.txt` in the session directory with reviewed local vertex IDs to protect, one integer per line. Include designated footprints, rims and receiver corridors. Use an empty file only after review finds no extra locks. Never import numeric IDs from a different world. This is the one local geographic decision that cannot be recovered from repository data.

```powershell
Invoke-HydrologyPreview B
python -B "$h2/preview_check.py" $session 123456 283 42 987654 20261209
```

Review `screen.csv`, `.storage`, `.before.changes`, `.final.changes`, global terrain report and manifest per experiment. The partial checker rejects changed storage, protected footprints, lost verified network sources, new active issues or new unresolved deliveries. It cannot grant acceptance. The native export uses a smaller schema than the .NET study. Check every changed parcel spatially, compare exact spills, contact, grade and storage, and reject on any unexplained difference. The diagnostic patch applied cleanly in a Git check and the R helper compiled against managed stubs. The native project, E and P integration have **not** been compiled or run with Unity.

1. For a rendered check use campaign replay in fresh output sessions with the corresponding frozen A and peer files, a new arm output prefix or directory, and the same locked vertices. Ensure the hook is active in the replay process and the world matches the measurement. Capture identical camera transform, FOV, scale, lighting and resolution, first with overlays disabled, then with contact, grade and basin overlays. Blind the pair labels. Check actual bed fan and collider intersection, cross-section height and stopping point. A daylight visual preference cannot override a failed transport or safety gate.
2. Run the existing EditMode and PlayMode suites on an unmodified disposable checkout via `Tools/Testing/Run-SimulaVitTests.ps1 -Suite EditMode` and `-Suite PlayMode`. Focus on the two recorded failures, `GeodesicRiverShorelineTests`, `GeodesicTinLakeSedimentTests` and `GeodesicTinSedimentCorridorTests`. Follow `Docs/AUTOMATED_LOCAL_TESTING.md`. Verify original cold generation against restored snapshots and a copy of a known saved world. Exercise a separately keyed diagnostic snapshot only in isolation. Never feed B data to the existing A cache.
3. The preview runner is Edit Mode only. A separate local PlayMode fixture is required before promotion. Feed the frozen surfaces through an isolated test-only startup path, not through a user save. Hold config, initial populations, random streams, accepted backends and step size constant. Compare A twice then A/B at initialization and steps 1, 16 and 64. Hash per-cell class, layer volumes and water inventories, nutrients, temperature, vent and founder suitability and placements, biological state, deaths, births and RNG. Require identical deterministic state and no extra tick operations. Check any changed anchor or collision result. Reject divergence. Preserve Hydrogen → Fermentation at 0.02 and all other saved choices.
4. Measure isolated Editor cold and warm generation, allocation and peak memory separately from qualified headless CPU steps and rendered responsiveness. Disable heavy export during timing. Follow the existing geodesic performance readiness and benchmark documents for accepted backends, pairing, validity and variability. A single managed probe cannot satisfy those criteria. No formal campaign is justified by this failed screen.
