# P6a Phase A — Geodesic visual synchronization

The [P6a experiment](GeodesicVisualPreparationExperiment.md) implemented and verified the exact managed preparation pilot. Phase E promoted Optimized Managed to the Geodesic production default by explicit approval. This report preserves the Phase A baseline. P6b conservative visibility feasibility is the next recommended investigation.

## Summary

At early D2 33000, replicator visual synchronization took **16.30 ms/frame** and the Basic Player averaged **20.62 FPS at 0.687×**. In the matched Detailed windows, **15.69 ms/frame** was inside the renderer outside batch flushes. Batch flushes took **0.60 ms/frame**, including **0.55 ms/frame** for the draw API and **0.042 ms/frame** for setting color arrays. The CPU preparation remainder is the leading measured rendering cost. Scope the next approved task to one exact managed preparation candidate. Keep larger GPU, native and visibility changes deferred until they have independent end-to-end evidence.

## Ownership and execution order

The production pipeline advances the authoritative clock before each biology substep. Geodesic biology handles pending founders, runs movement, evaluates and commits due reactions, handles due predation, then runs the reverse lifecycle pass and any final founder publications. P2 horizontal jobs complete and apply their results before managed active movement, due passive vertical events and the P2b passive radial/pose publication. Lifecycle then updates age, physiology, color, division state, births and deaths. The renderer reads the resulting dense population after the last substep in the frame. The resource and thermal components retain their own ordinary Unity update schedule. [Pipeline](../Assets/Scripts/Core/Simulation/ReplicatorSimulationPipeline.cs) · [Biology runtime](../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs) · [Packed-state ownership audit](GEODESIC_BIOLOGY_HOT_STATE_AUDIT.md)

| Input or state | Owner and dependency |
| --- | --- |
| World pose and locomotion | Packed authoritative position, rotation, direction, locomotion and movement seed. Position, normal and heading also support habitat, movement and daughter placement. Passive pose publication already produces render-ready world position and a rotation. Active and anchored paths publish pose/heading for biology as well. |
| Energy, age, carbon, lifespan, target biomass and metabolism | Packed biological state. The renderer directly needs carbon and target biomass for visual growth. Color is precomputed by the manager callback in lifecycle and copied to both packed and companion color. Division inherits data from both representations. |
| Mature size and visual-growth state | Packed mature mesh scale is inherited by animated daughters and saved. Packed visual state carries the carbon baseline, deadband progress, diameter, division elapsed/duration, and local offsets. Lifecycle advances the clock and captures the pre-split visible position and diameter at division. Growth and size are copied on packed swap-back and serialized in world saves. |
| Companions | Stable identity, cold traits and creation/callback data. Geodesic drawing takes values from matched packed indices, passing the companion for optional passive movement diagnostics. No bulk packed-to-companion synchronization occurs on this rendering path. With a missing or mismatched packed state, the renderer uses the legacy companion fallback, including flagellar smoothing. |
| Scratch and shader | One reusable managed transform array and color array and one lazily created Unity property-block wrapper per renderer. The camera and render pipeline own group culling, GPU command execution and storage. The instanced shader transforms vertices and combines instance emission RGB with base alpha. |

[Population state](../Assets/Scripts/Biology/Replicators/ReplicatorPopulationState.cs) · [Manager and save bridge](../Assets/Scripts/Biology/Replicators/ReplicatorManager.cs) · [Growth policy](../Assets/Scripts/Biology/Replicators/ReplicatorVisualGrowth.cs) · [P2b](GeodesicPassiveRadialPoseExperiment.md)

| Stage | Cadence, side effects and boundary |
| --- | --- |
| Packed publication | Each due simulation substep. P2 stages only due passive horizontal inputs in retained native arrays. The job completes before packed apply. Post-horizontal active/passive pose and lifecycle use managed state. Newly appended or swapped slots are ready when this phase returns. |
| Render dispatch | Once following all substeps in an initialized ordinary frame, also on zero-step game-paused frames when presentation can run. Application pause and the discarded re-entry delta can bypass dispatch. Save restore has its own one-off render call. The legacy `ReplicatorManager.VisualSync` marker covers the pipeline's call to the manager renderer. |
| Packed read and growth | One main-thread pass over all organisms. Read packed pose, direction vectors, size, color, locomotion and seed. Sanitize visual settings and read the planet transform matrices once per call. For non-anchored Geodesic organisms, validate size, update visual state in place from carbon and threshold, and accumulate diameter statistics. Growth repair is persistent state work. |
| Division display | Only a non-anchored dividing instance goes through planet-local offset transport and world conversion. The radius is preserved while the relative offset decays. Lifecycle advances elapsed simulation time, so game pause freezes this transition. Basis validation and division-activity checks also occur on the ordinary path. |
| Instance construction | Passive passes packed world position through directly with packed rotation, scale and color. The active path resolves normal/tangent and derives orientation. Amoeboid scale and rotation add six time/seed sine evaluations. Anchored produces a stalk and body with different transforms and RGB. Each result writes one matrix and one color to the reused arrays. Optional passive position observation runs after appending the record. |
| Batch boundary | Full 1,023-record batches flush inside the loop, and the final partial batch flushes after it. Zero the color tail, obtain the property block, and issue three full-size `SetVectorArray` calls, then `DrawMeshInstanced` using the active matrix count, submesh 0, layer 0, all cameras, shadow casting off and probes off. The call requests receiving shadows. The actual shader is unlit. These are main-thread Unity calls. |
| Scene rendering | Later in the normal rendering pipeline, Unity culls/sorts whole instance batches and submits engine draw passes asynchronously. The instanced vertex shader uses its per-instance transform and the fragment shader emits RGB/alpha. CPU API time can include copying and waiting within the call. GPU frame timing covers the scene. The renderer has no explicit fence or transfer event. |
| Readouts and lifetime | The manager copies visual stats and invokes throttled movement diagnostics within VisualSync. Separate frame telemetry fills population counts and handles logging. The arrays and property block are reused on subsequent frames. Geodesic draws use no smoothing list entries. The manager resets diagnostics on cleanup and its scratch follows component lifetime. |

[Renderer](../Assets/Scripts/Biology/Replicators/ReplicatorRenderSystem.cs) · [Instanced shader](../Assets/Shaders/Biology/Replicators/InstancedReplicatorShader.shader) · [Unity direct instancing behavior](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Graphics.DrawMeshInstanced.html)

### State repair and redundant work

The renderer writes `Size[i] = 1` for invalid non-anchored Geodesic mature sizes. Animated daughters read that packed size during reproduction. `ReplicatorVisualGrowth.Update` also initializes or repairs its state, updates deadband progress and diameter, and clears inactive offsets. Lifecycle consumes the prior visual state for a consistent subsequent split. Growth state is derived presentation history with persistence and cross-stage dependencies. A whole-render skip changes when these writes happen, even in a run with no observed corrections. The existing `enableRendering` gate skips the whole renderer. P6a leaves that gate alone and omits the optional draw suppression capture.

P2b already publishes the continuous passive world position. Reading that pose and materializing the current frame's matrix are distinct operations. The active visual tangent/normal path overlaps in intent with published movement directions and rotation, but its fallbacks, division offset, normalization, platform math and amoeboid details require exact verification before substituting the packed quaternion. Growth sanitization and planet matrices are already shared within the frame. Potential redundancy remains in per-slot reads unused by passive bodies, repeated threshold and stable growth terms, inactive-transition checks, and repeated matrix construction when visual inputs match. An idle/paused frame still needs a submission, and `Time.time` drives amoeboid visuals independently of authoritative step cadence. Identity-preserving invalidation would have to cover changes in packed indices, pose, inherited visual state, settings, planet transforms and appearance clocks.

Lifecycle calls the metabolic color resolver after maintenance and before death/reproduction. It includes newborn and near-death ranges, optional energy intensity (enabled in the scene), the methane color clamp and metabolism-specific linear palette. A2 measured about **77.9%** unchanged packed outputs in sampled headless lifecycle color publications. The renderer does no second metabolic evaluation. Anchored stalk tint and the property-block arrays are separate presentation work. An exact unchanged CPU write guard would still pay evaluation, comparison and any observable callback. A built-in resolver fast path would need verified input plateaus, current settings and identical Color values. An arbitrary callback still executes. Companion color seeds daughters, packed color persists and feeds diagnostics, and unchanged color does not eliminate per-frame transforms or current API publication. Shader color would require authoritative CPU consumers to retain their values and shader output to match HDR clamps, alpha and transfer semantics. [A2 color evidence](GeodesicLifecycleOptimizationFeasibility.md#phase-a2-targeted-lifecycle-attribution)

## Legacy metric provenance

The historical **16.001 ms/frame** comes from `simulation_performance_20261128_084342_221.csv` in the SimulaVit persistent data directory, with its companion configuration. Frame weighting complete data rows **14–98** at **56.256–338.323 simulated seconds** reproduces **50.501 ms/frame**, **27.071 ms/frame** simulation, **16.001 ms/frame** rendering/visual sync and **3.707 ms/frame** telemetry. The companion identifies seed 283, `D2_30000_Mixed`, Detailed and Optimized lifecycle sampling. Later movement/backend settings and automated camera provenance are absent from this older snapshot.

`rendering_visual_sync_avg_ms` adds `ReplicatorManager.VisualSync`, ocean Fe2 and sediment visual updates and vent `LateUpdate`. The same archive yields **15.807 ms/frame** manager VisualSync and **15.806 ms/frame** renderer inclusive. About **0.194 ms/frame** comes from the ocean and vent scopes. This is measured CPU time including instance preparation and API calls. The archive has no breakdown inside the renderer.

The later P2b production **Editor PlayMode** D2 Basic candidate recorded **16.181 ms/frame** aggregate and **15.981 ms/frame** VisualSync in matched candidate rows 11–97, at **21.20 FPS**, **0.707×**, **23.340 ms/step** simulation and **12.017 ms/step** lifecycle. Its Game View was **1357×634**, Direct3D 11 and PC quality. The maximum measured window P95 was **77.118 ms**, and process GC averaged about **83,134 B/frame**. The P3b A2 headless Basic/Detailed figures of **23.049 / 23.606 ms/step** simulation and **12.027 / 12.532 ms/step** lifecycle come from separate fixed-step captures. [Recorder aggregate definitions](GeodesicPerformanceBaseline.md) · [P2b provenance](GEODESIC_PERFORMANCE_BENCHMARKS.md#p2b-formal-editor-campaign) · [A2 provenance](GeodesicLifecycleOptimizationFeasibility.md#phase-a2-targeted-lifecycle-attribution)

## Buffer, payload and lifetime

Each active instance writes a 64-byte `Matrix4x4` and 16-byte `Vector4` to scratch, **80 B/record**. One organism normally emits one record and an anchored organism emits two. Managed payload capacity is **81,840 B** plus array/object overhead. Capacity is fixed, with zero project-owned GPU buffer creations, resizes and explicit upload calls. Each flush passes its active matrix count and sends three 1,023-entry color arrays to the property block, **49,104 B of color arguments** including unused tail. `_BaseColor` and `_EmissionColor` duplicate the data and the shader consumes base alpha and emission RGB. `_Color` is absent from the source shader. Any Unity-generated matrix auxiliaries, property block copies, internal constant-buffer capacity and driver transfer sizes remain engine-owned.

| Organisms and records at one instance each | Draw API calls/frame | Color array calls/frame | Scratch written/frame | Active matrix plus full color API payload/frame |
| ---: | ---: | ---: | ---: | ---: |
| 1,000 | 1 | 3 | 80,000 B | 113,104 B |
| 10,000 | 10 | 30 | 800,000 B | 1,131,040 B |
| 33,000 | 33 | 99 | 2,640,000 B | 3,732,432 B |
| 100,000 (projection) | 98 | 294 | 8,000,000 B | 11,212,192 B |

These are source-derived logical byte counts. For a mixed profile use `records = organisms + anchored` and `batches = ceil(records / 1023)` per invocation. Both arrays' active values are rebuilt each invocation. There is no dirty range, persistent app-owned instance buffer, `SetData`, indirect argument buffer or explicit ring. Frame draws are rebuilt even with unchanged inputs. A large CPU API duration could contain driver or engine synchronization. This code exposes no particular same-buffer GPU hazard, resource ownership or transfer timeline from which to infer one.

The steady-state Geodesic loop has no explicit managed allocation per organism, and instances are value types written directly to reused arrays. The property block allocates lazily. Legacy flagellar smoothing can grow its retained list. The World and Player also allocate from lifecycle, telemetry, environment and Unity internals, so whole-frame GC is context rather than renderer-only allocation. Regeneration/menu teardown resets readouts and releases world-owned objects through the existing startup/world cleanup. The renderer retains fixed scratch for its manager lifetime and owns no explicit GPU buffer to release.

The known `ComputeBuffer` finalizer warning occurred after URP disposal started in the prior traced Windows Player. The earlier investigation had no allocation stack for the owning buffer and no repeated-world growth evidence. Source still has no project `ComputeBuffer` or `GraphicsBuffer` owner. Engine and package disposal remain the likely area to inspect, with exact ownership and the shutdown-order mechanism unresolved. [Prior shutdown and buffer audit](GeodesicTestSuiteMaintenance.md#gpu-buffer-ownership-audit)

## Visibility and workload

All packed organisms incur CPU array reads, growth where eligible, instance construction and submission, irrespective of camera distance, far-side location and alpha. The renderer performs no per-organism frustum, planet occlusion, distance, underwater or alpha filter. Batches follow packed order, so a group AABB can span distant regions and survive Unity's group test. If accepted by the group test, far-side instances can incur vertex work. The opaque planet can hide fragments through depth testing, depending on depth and draw order. Transparent blending, disabled depth writes and two-sided rendering affect overlap and cost. Underwater camera/planet effects and ocean rendering are separate scene logic. The material has no LOD or shadow-caster pass in this shader. Engine draw count can differ from C# calls because Unity controls batching and passes. The later camera pose and underwater conditions matter for assessing conservative visibility.

## Capture method

One explicit graphical Windows Player benchmark runs **Basic then Detailed**, with seed 283, the resolved `D2_30000_Mixed` profile, requested 1× and the existing capped adaptive scheduler. Default benchmark framing is pitch 15°, yaw 0°, radius 24, with the current Player resolution and quality. The saved mix starts with 10,000 configured initial organisms, uses a 33,000 cap and retains Hydrogen → Fermentation at **0.02**. Both sides pin Burst Parallel horizontal, Optimized Managed radial/pose, Reference Managed active, Optimized thermal sampling, Optimized Managed thermal execution, native minimum zero and batch size 64. The entry uses the standard early-screen limits, two alignment windows, camera callbacks, CSV configuration checks, population/composition rules and the existing rendered age matching. Absolute transport/thermal cursors and benchmark lifecycle/predation counters provide work checks in both levels.

Detailed runs three main-thread timers per flush, for the inclusive flush, three property calls together and draw API call. Whole-render minus flush is a preparation remainder covering packed reads, growth/offset, transform construction, scratch writes and loop/readout overhead. Growth/division counts come from the existing scan. These interleaved operations share one broad timing boundary. The recorder samples available Unity frame timing, scene draw count and graphics-memory counters. Unavailable timing remains blank in the compact summaries and `n/a` in CSV. FrameTimingManager returns delayed results, so timing averages cover the whole scene and can straddle measurement boundaries. CPU, render-thread and GPU intervals may overlap. [FrameTimingManager](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/FrameTimingManager.html) · [Unity profiler counters](https://docs.unity3d.com/6000.0/Documentation/Manual/profiler-counters-reference.html)

## Current D2 33000 rendered Basic baseline

Unity 6000.3.29f1 Mono development test Player used Direct3D 11 on the Radeon R9 380 with PC quality and `PC_RPAsset`. The 1024×768 Player used 60 Hz desktop refresh, VSync count zero and target frame rate −1. Camera position was (0, 6.212, −23.182), field of view 60°, near/far 0.3/1,000, with the benchmark rotation fixed. Profiler streaming was disabled. The captured mesh was Unity's Sphere asset with **515 vertices and 2,304 indices** (768 triangles in submesh 0), using `Custom/InstancedReplicator`. At 33,000 one-record organisms, the submitted index stream describes 25.34 million triangle instances before group culling, clipping and depth tests. This is a geometry inventory, with actual shader work subject to the backend and camera.

| Metric | Basic full measured range |
| --- | ---: |
| CSV windows and age | 10–100, 43.472–357.905 sim s |
| World startup / capture including cleanup | 11.69 / 514.38 s |
| Measured time / frames / authoritative steps | 457.56 s / 9,433 / 9,433 |
| FPS / elapsed mean frame / per-window P95 range | **20.62 / 48.51 ms / 68.47–78.52 ms** |
| Actual simulation speed at requested 1× | **0.687×** |
| Main-thread marker mean | 48.50 ms/frame |
| Simulation CPU | **26.006 ms/step / 780.18 ms/sim s** |
| Lifecycle / reactions / environment | 14.175 / 2.426 / 0.493 ms/step |
| VisualSync / inclusive renderer | **16.304 / 16.303 ms/frame** |
| Historical render aggregate / frame telemetry / recorder | 16.512 / 0.149 / 0.002 ms/frame |
| Whole-frame managed allocation | 65,807 B/frame |
| Mean population / active locomotion | 32,951 / 23.2% |

Hydrogenotrophs, photosynthetic organisms and methanotrophs averaged roughly 8,485, 16,575 and 7,611. Amoeboid, flagellar, anchored and passive averaged 5,495, 2,135, 689 and 24,632. The measured range recorded 48,201 births, 41,161 deaths, 26,916 predation searches, 3,047 captures and 63 chemistry ticks. Transport advanced from its first measured window endpoint at tick 9 to 71. Integrated thermal seconds advanced from 46 to 356. All **77,462,416** due horizontal inputs were processed across **3,145** Burst Parallel batches with zero unexpected fallbacks. Recorded camera participation, scene cleanup and the used profile and startup file preservation checks passed. The P95 range comes from complete recorder windows. A pooled P95 requires the underlying individual frame durations.

## Basic and Detailed matched windows

| Metric | Basic | Detailed |
| --- | ---: | ---: |
| Full duration including world startup and cleanup | 514.38 s | 513.48 s |
| Full measured time | 457.56 s | 462.23 s |
| Matched complete CSV windows | 11–99 | 12–101 |
| Matched simulated ages | 47.105–354.571 s | 50.350–356.850 s |
| Matched elapsed time | 447.47 s | 452.18 s |
| Frames and authoritative steps | 9,224 | 9,195 |
| FPS / achieved simulation speed | **20.61 / 0.687×** | **20.33 / 0.678×** |
| Mean elapsed frame / per-window P95 range | 48.51 / 71.23–78.26 ms | 49.18 / 72.54–79.99 ms |
| Mean main-thread marker | 48.50 ms/frame | 49.16 ms/frame |
| Simulation CPU | 26.013 ms/step | 26.706 ms/step |
| Simulation CPU per simulated second | 780.38 ms | 801.19 ms |
| Lifecycle / reaction CPU | 14.181 / 2.428 ms/step | 14.745 / 2.419 ms/step |
| Replicator inclusive VisualSync | 16.305 ms/frame | 16.285 ms/frame |
| Whole-frame GC | 65,488 B/frame | 59,619 B/frame |
| Mean population | 32,999.30 | 32,999.99 |
| Passive / amoeboid / flagellar / anchored | 24,679 / 5,513 / 2,115 / 693 | 25,009 / 5,292 / 2,311 / 388 |
| Hydrogenotrophy / photosynthesis / methanotrophy | 8,479 / 16,674 / 7,571 | 8,400 / 16,325 / 8,008 |
| Births / deaths | 41,289 / 40,336 | 40,607 / 40,608 |
| Active integration steps | 23,447,839 | 23,305,106 |
| Predation searches / captures | 25,808 / 2,956 | 34,207 / 3,178 |
| Passive inputs due and processed / actual Burst batches | 75,862,425 / 3,074 | 76,650,599 / 3,065 |
| Unexpected horizontal fallbacks / unprocessed inputs | 0 / 0 | 0 / 0 |
| Chemistry ticks / transport end tick / integrated thermal end age | 61 / 70 / 354 s | 61 / 71 / 356 s |

Both captures passed the graphical Player, configuration, workload, work-counter and cleanup assertions. Camera callbacks counted 9,324 Basic and 9,294 Detailed frames after the first measured-window boundary in each full capture. Both used the same saved profile and adaptive scheduler, with a matched scene/camera environment and generated geometry. Actual movement, reactions, predation, lifecycle, chemistry, thermal and transport participation are documented in the paired metrics. The adaptive runs matched age and ecological bands. Differences in events, locomotion composition and work totals remain, so the pair establishes neither exact end-state nor RNG parity. Detailed simulation CPU per step was **2.67% higher**, lifecycle CPU **3.98% higher**, FPS and speed **1.35% lower**, and inclusive VisualSync **0.12% lower**. These differences combine observer costs and run/work variation. The single-pair drop in GC is process-wide and cannot attribute allocation changes to the renderer or the recording level.

## Detailed CPU preparation and transfer attribution

| Metric in matched Detailed range | Per frame | Window totals or scope |
| --- | ---: | --- |
| Renderer inclusive | 16.284 ms | Inside 16.285 ms VisualSync |
| Packed reads, growth, matrix/scratch construction and remainder | **15.685 ms** | Renderer inclusive minus flush, about 96.3% of renderer CPU |
| Batch flush inclusive | **0.599 ms** | 303,435 timed calls |
| Three full color property calls within each flush | 0.042 ms | 303,435 grouped samples, 910,305 calls |
| Draw API within each flush | 0.551 ms | 303,435 timed C# calls |
| Organisms considered, prepared, and submitted | 33,000.0 at each stage | 303,434,875 visits |
| Instance records / draw batches | 33,388.0 / 33.0 | 307,002,838 records |
| Growth updates / dividing presentation visits | 32,612.0 / 172.1 | 299,866,912 / 1,582,077 |
| Active matrix argument / full color array arguments | 2,136,833 B / 1,620,432 B | 3.757 MB/frame combined, 76.4 MB per real second |
| Visual corrections / property blocks created | 0 / 0 | In the matched windows |

The average preparation remainder is about **470 ns per instance record**, covering the whole interleaved path. Roughly **0.52% of organisms** took the active division display branch. A change limited to offset interpolation has a small eligible share. Growth still ran on practically every non-anchored organism. The CPU scopes support prioritizing preparation ahead of the visible submission and property call costs. They leave the exact per-operation growth, guard, matrix and scratch shares unknown. The property arrays passed to Unity include duplicates and the final batch's unused tail. Total bytes count logical arguments and active matrices. The engine's physical transfer bytes, copy count, GPU allocation capacity and culling outcomes remain unmeasured.

## GPU, synchronization, and lifetime evidence

Detailed captured **2.247 ms** mean render-thread frame time and **0.005 ms** mean main-thread present wait from 9,195 FrameTimingManager samples. The development Player supplied timings with the project's release Frame Timing Stats option disabled. Unity reported about **343.2 scene draw calls/frame** and **211.6 MB estimated graphics used memory** for the whole scene. The raw GPU timing aggregate is contaminated. Matched Detailed rows **31, 37, and 80** report GPU means exceeding their respective wall-window durations, including two values above 30 billion milliseconds. Excluding those entire rows leaves **6,967 GPU samples across 87 matched windows** and a sample-weighted **17.14 ms** approximate scene GPU mean, with retained window means **16.39–18.22 ms**. The recorder received a fresh positive GPU sample for 7,206 of 9,195 frames before exclusion. This partial, asynchronously sampled result gives an order of magnitude and cannot establish GPU tails or per-pass cost. The recorder now rejects positive timings longer than Player uptime and counts rejected samples for future runs. The archived CSV and original pair retain the observed raw values. [FrameTimingManager development Player availability](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/FrameTimingManager.html)

Available CPU evidence favors a main-thread bottleneck for the captured scene. Draw submission and observed present wait are small next to CPU preparation. The GPU timings cover the full scene and do not resolve replicator pass cost, parallel GPU work, or an exact CPU/GPU frame partition. If a later capture needs that distinction, attach the Unity Profiler to the same development Player and inspect CPU Timeline `Gfx.WaitForPresentOnGfxThread`, `Gfx.PresentFrame`, and the transparent pass in the GPU module. Use Frame Debugger on the fixed view to check actual instance groups and pass count. The current benchmark recorded no explicit organism buffer stalls or fences.

The archived P6a Player log repeats the `ComputeBuffer` finalizer warning during shutdown after both captures, scene cleanup and campaign completion. It reports 598,567 remaining bytes across engine memory labels and no identification of the buffer owner. This adds shutdown timing evidence to the prior URP disposal trace. A recurring gameplay leak, deferred disposal mechanism and specific shutdown-order defect remain unconfirmed. [Player log](../work/LocalTesting/20261204-222354-Rendered-RunP6a_D2_33000-cfe0bc7d/rendered-Player.log)

## End-to-end frame sensitivity

The table starts at the **48.506 ms** Basic full-range mean and removes a hypothetical net cost from every frame on the critical path. For throughput it holds the measured mean step duration of approximately 1/30 simulated second and one step per frame. The actual scheduler uses the individual frame delta capped at 1/30. As more frames cross below the cap, actual speed depends on their distribution, other bottlenecks and changed ecosystem work. P95 must be measured again, since a mean saving does not establish a uniform tail reduction.

| Net saving (ms/frame) | Mean frame (ms) | Ideal FPS | Projected actual speed |
| ---: | ---: | ---: | ---: |
| 1 | 47.51 | 21.05 | 0.702× |
| 2 | 46.51 | 21.50 | 0.717× |
| 4 | 44.51 | 22.47 | 0.749× |
| 6 | 42.51 | 23.53 | 0.784× |
| 8 | 40.51 | 24.69 | 0.823× |
| 10 | 38.51 | 25.97 | 0.866× |

Twenty percent of Basic VisualSync is **3.26 ms/frame**. If it all reached the critical path, the projection would be about 22.10 FPS and 0.737×. The 30 FPS mean requires **15.17 ms/frame** of net improvement from this baseline. At the observed cap, 0.95× requires about **13.42 ms/frame**. A small exact managed improvement could help but achieving all gameplay objectives requires reducing other costs as well.

## Candidate boundaries and validation costs

| Candidate | Eligible work and plausible budget | Tradeoffs and validation |
| --- | --- | --- |
| A · Exact managed preparation | The main-thread remainder outside batch flush sets the upper bound. Reuse packed inputs, common threshold/curve terms, and ordinary inactive-transition results only when their outputs and side effects are identical. A passive/nondividing path covers many slots and leaves color publication, Unity draws and GPU load alone. | Low to medium complexity. Aim for no extra retained per-slot memory. Keep the existing repair and observer path, verify exact matrices, colors and packed writes with the independent current renderer, and compare complete frames. A managed structure split that merely shifts work within the loop lacks a benefit. |
| B · Reduce property-block publication overhead | The property group plus the eligible part of the draw API cost sets the CPU bound. Removing an unused color argument in the project material, or combining base alpha and emission RGB in one existing instanced property, would remove full-size duplicate calls. Partial updates, direct writable access, split cadence and ring buffers would need a different ownership model. | A controlled property experiment is smaller than changing the buffer API. Validate supported property overrides and fallback materials, gamma/HDR and transparency, actual GPU instancing and pass counts. A ring adds retained capacity and can shift wait time. Changing matrix or shader record formats increases backend and validation cost. With continuous motion, transform dirty sets can span most slots. |
| C · Native record preparation | Only independent arithmetic over immutable packed inputs qualifies. Growth/size repair, observer callbacks, world/Time API reads, order and anchor expansion need explicit handling. The preparation remainder is a gross ceiling before staging and synchronization. | High complexity. At 33k, a separate 80 B/record output alone holds 2.64 MB before input staging and anchor expansion. Include gather, scheduling, completion, exceptional handling and managed instancing handoff. Require exact numerical output and several ms of coupled savings. No approved change to ownership or jobs. |
| D · Shader-side presentation | Vertex-stage scale, orientation or display-only color could remove some managed math, with possible compact inputs. Biological pose and inherited size/color, growth repair and pre-split history remain CPU-owned. Rendering already reads CPU color, so shader-side metabolic resolution would duplicate CPU work unless its independent CPU consumers were addressed. | High cost and numerical risk. More shader math could run per vertex or fragment on the Radeon R9 380. Added per-instance attributes or GPU indirection can offset savings. Verify variant data, HDR/alpha, transitions, transforms and scene GPU time. Intentional approximation needs its own approval. |
| E · Conservative visibility | CPU can potentially avoid pure record work for proven invisible organisms after required repairs, and the engine can process fewer vertices/fragments. Geodesic horizon candidates must use conservative bounds for both anchored meshes and animation offsets. Current batch and GPU measurements bound the scene-wide opportunity rather than individual hidden agents. | A per-organism frustum/horizon test has its own cost. Supporting multiple camera views, underwater clipping, protruding coast/terrain, near-horizon transparency, moving observers, and diagnostic samples adds complexity. Validate exact visible coverage, stable near-horizon movement and no changed authoritative/diagnostic ordering. Spatial grouping can affect transparent batch sort order. |
| F · Reuse native movement data | P2 native outputs serve due horizontal passive work. P2b publishes final passive pose after active and vertical work. Later lifecycle compaction, births, active pose, color and growth can make raw job outputs stale or absent. The reusable render input is current packed pose. | Shared native rendering data would add lifetime and freshness obligations and likely incur staging for uncovered slots. Reuse packed values in A before adding memory or synchronization. Verify same-frame pose across all locomotion types, including swapped/newborn slots and exceptional repairs. |

### Future validation

An exact managed preparation candidate should first compare the old and new records on a deterministic, same-input packed fixture. Match every transform and color in order, active instance count, tail handling and Unity property publication. Compare the packed state before and after preparation with invalid sizes, uninitialized/corrupt growth, endpoint and deadband values, paused and active divisions, near-death and newborn colors, all locomotion types, planet transforms, births and swap-back. Include batches at 1,022/1,023/1,024 records, a two-record anchored organism across a batch boundary, and repeated world-menu-regeneration cleanup. Use exact replay/checks for authoritative state and callback traces. Check source and startup snapshots for save/profile preservation. Then verify gameplay on one same-configuration Basic pair with work/age qualification, throughput, frame-tail and GC comparisons, and use Detailed to attribute any change large enough to investigate. Formal acceptance uses the roadmap's existing repeatability and workload gates.

Visible review requires a real Player at seed 283 with the benchmark's pitch 15°, yaw 0°, radius 24 view, and stable snapshots of a close mixed-locomotion colony, the limb/horizon and an underwater camera in a fixture that supports it. Capture a dividing pair from onset through offset decay, near-death alpha, and anchored stalk and body with the exact same camera and simulation time. Compare movement during an orbit and after pause/resume and regeneration. For a shader or culling proposal, check Frame Debugger instance counts, sort order and passes at each view and inspect the GPU/CPU Timeline for the corresponding frame. The proposed checks are for a later implementation task.

## Recommendation

Seek approval for one reversible, exact managed preparation pilot (A). Start with invariant growth terms and the ordinary passive/nondividing path, keeping packed repair, progression, statistics, instance order and shader output equivalent. At 33,000 organisms, saving **1 ms/frame** needs roughly **30 ns per organism**, or about **6.4%** of the measured preparation remainder. That is a plausible pilot target for a combined change and remains a projection. Achieving the roadmap's 20% renderer goal would require about **3.26 ms/frame** on the Basic baseline. A property-only change faces a **0.042 ms/frame** whole color-call ceiling, and the full batch flush costs about **0.60 ms/frame** before any work is retained. The whole-scene GPU evidence leaves B, C, D, E and F without a supported several-millisecond end-to-end case at this point. If an exact A pilot fails to produce a repeatable gain near 1 ms/frame, return to P4 scheduling and responsiveness. The measured environment roots alone were about 0.49 ms/step in Basic, so P5 has less current headroom on this early workload. Keep P3b deferred.

## Execution and artifacts

The graphical launcher passed one explicit test and both captures in **1,059.33 wall seconds** including the Windows Player build. The initial focused-test launch from the restricted session exited with Unity licensing error 199 after **151.56 s**. It held the project lock while waiting for the local licensing service and exited on its own. The authorized launcher retry passed all 25 then-current recorder tests in **21.73 s**. The final focused run passed **26 of 26** in **19.60 s** after the GPU sanity guard and report formatting updates. The PowerShell parser self-check passed, and reprocessing preserved the qualified pair and identified the three timestamp windows. The GPU guard was unit-tested after the pair, with the original benchmark evidence preserved. The run reused the existing Unity project. The offline compile used the cached Player response files with outputs under ignored `work/P6aPhaseA/compile`.

[Reprocessed compact summary](../work/LocalTesting/20261204-222354-Rendered-RunP6a_D2_33000-cfe0bc7d/summary.reprocessed.json) · [Raw campaign manifest](../work/LocalTesting/20261204-222354-Rendered-RunP6a_D2_33000-cfe0bc7d/campaigns/Rendered_7a30dd82/campaign-manifest.json) · [Paired CSV](../work/LocalTesting/20261204-222354-Rendered-RunP6a_D2_33000-cfe0bc7d/campaigns/Rendered_7a30dd82/paired-comparisons.csv) · [Basic raw CSV](../work/LocalTesting/20261204-222354-Rendered-RunP6a_D2_33000-cfe0bc7d/campaigns/Rendered_7a30dd82/D2_33000_BurstParallel_r01_seed283_Basic.csv) · [Detailed raw CSV](../work/LocalTesting/20261204-222354-Rendered-RunP6a_D2_33000-cfe0bc7d/campaigns/Rendered_7a30dd82/D2_33000_BurstParallel_r01_seed283_Detailed.csv) · [Player build log](../work/LocalTesting/20261204-222354-Rendered-RunP6a_D2_33000-cfe0bc7d/unity.log) · [Final focused tests](../work/LocalTesting/20261204-224359-PlayMode-fb793c0d/summary.json) · [Focused-test retry](../work/LocalTesting/20261204-222210-PlayMode-d5c3fd6c/summary.json) · [Initial licensing attempt](../work/LocalTesting/20261204-221809-PlayMode-2936e947/summary.json)
