# Project status and next steps

The [Geodesic migration roadmap](GEODESIC_MIGRATION_ROADMAP.md) tracks migration milestones. The [Geodesic performance roadmap](GEODESIC_PERFORMANCE_ROADMAP.md) tracks optimization baselines and acceptance.

## Current checkpoint · Configurable geodesic biological timestep

Startup offers five FixedDemand step presets from 1/30 s to 1 s. The default and rollback reference remain 1/30 s with the existing 8 ms work target and 100-step guard. The 12 existing startup files omit the timestep field and resolve to the reference in memory. All 12 startup files and 50 saved-world files matched their original SHA-256 hashes. The saved Hydrogen → Fermentation probability remains 0.02. [Timestep configuration and validation](GEODESIC_BIOLOGICAL_TIMESTEP.md)

Native integration validation passed in Unity 6000.3.29f1. EditMode passed 955 tests, ordinary PlayMode passed 120, targeted Null-device PlayMode passed 8 and the rendered Windows Player passed 6. The clean-checkout build no longer requires generated sources for the optional historical hydrology capture. [Regression coverage and remaining limits](GEODESIC_BIOLOGICAL_TIMESTEP.md#native-validation)

The E2 and E3 headless campaigns used a fixed 0.5 s step and retain their raw telemetry. The larger presets are opt-in. Ecological comparisons across presets, manual visual acceptance and formal rendered throughput at the larger steps remain open. [Ecological experiment results](GEODESIC_ECOLOGY_EXPERIMENTS.md)

The next major development phase is the biological simulation performance overhaul on a separate branch. Use the integrated 1/30 s configuration for baseline comparisons with matched workloads and settings.

## Geodesic scheduling closeout

P2.1 demonstrated that changing the number of fixed-h biology steps in a render frame changes the inputs and state organisms experience. P2.2 selected combined step-time sunlight and authoritative environment publication, with resources before thermal on ties. P2.3 integrates that selection as an internal geodesic startup option. The Null Editor and rendered Windows Player each passed exact fixed-step grouping checks. P2.4 matched the archived Null Editor scientific traces with a demand-paced 1/30 s step and reproduced the long-age movement and solar failures. The project requires exact replay within a supported execution context at identical scientific inputs. Cross-context exact comparison remains a diagnostic for analyzing first divergent operands. [Scheduling contract](GEODESIC_SIMULATION_SCHEDULING.md)

The approved `FixedDemand` policy is the default for newly initialized geodesic worlds. It uses demand-paced 1/30 s steps, an 8 ms step-block target, a 100-step count guard, double passive deadlines and reduced physical solar phase. Both native contexts passed exact same-context replay. The documented cross-context rounding, indivisible-step latency, legacy float solar quantization and long-run ordinal limit are accepted operating limitations. Activation, owner restoration and legacy rollback passed in the Null-device Editor and rendered Windows Player. All 12 startup files retained their original hashes. [P2.5 report](../Research/P2-Scheduling/P2.5-REPORT.md) · [Activation receipt](../Research/P2-Scheduling/activation.json)

For an internal rollback, return to the menu and select `GeodesicSchedulingMode.LegacyFrame` through `SelectGeodesicScheduling` before initializing a new world. `AuthoritativeStep` remains the P2.3 reference. Repository rollback can revert the activation commit while retaining the scheduler integration and reference selections. [Scheduler contract](GEODESIC_SIMULATION_SCHEDULING.md)

Native Unity acceptance of methanogenesis remains on the biogeochemical migration roadmap. [Methanogenesis acceptance](GeodesicMethanogenesis.md) · [Migration roadmap](GEODESIC_MIGRATION_ROADMAP.md)

## Hydrology closeout

H3.1 lake outlet and river presentation corrections are accepted. H4.1 completed the four-arm, five-seed Unity comparison and selected Recommendation A, retain native production terrain generation. Interpolation and bounded refinement remain Editor research controls. Remaining shoreline gaps, fitted grades, sediment crossings, unresolved flow components and basin storage sensitivity are documented and deferred. Hydrology-aware terrain generation remains a research direction, with static lithospheric plates as a separate optional concept. [H3.1 evidence](RIVER_PRESENTATION_CONTINUITY_H3_1.md) · [H4.1 decision](HYDROLOGY_MULTIRESOLUTION_REPORT_H4_1.md)

The independent P2.0 performance audit followed hydrology closeout and led to the scheduling investigation. [Performance roadmap](GEODESIC_PERFORMANCE_ROADMAP.md)

## December 8 performance integration

The performance cycle is complete. `codex/implement-geodesic-planet-prototype-mode` carries the verified performance stack under Decision B, with documented limitations. P1/P1b thermal, P2/P2b passive movement, P6a visual preparation and P4a HUD preparation are the production stack. P3a and P5 remain opt-in. The P3b, P4b and P6b follow-ups are deferred. The rendered D2 33000 baseline measured **21.57 FPS and 0.719× actual speed**, and the accelerated D2 1100 headless baseline measured **22.96 simulated seconds per wall second**. The report records the known river test failure and the offline recovery of the rendered reporting step. The 30 FPS, 0.95× and P95 goals remain open. [Final branch verification](GEODESIC_PERFORMANCE_INTEGRATION_READINESS.md)

## December 4 performance checkpoint

P2 passive horizontal movement is provisionally accepted. Burst Parallel is the production default with native minimum **0** and batch size **64**. Editor and Windows Mono Player correctness passed, and the formal Editor campaign met the timing gates for six tested workloads. P2 multi-seed ecology, systematic performance below 1,000 organisms and standalone performance remain open. [Formal timing baseline](GEODESIC_PERFORMANCE_BENCHMARKS.md#p2-formal-editor-campaign) · [Correctness evidence and limitations](GeodesicPassiveHorizontalExperiment.md#latest-user-run-evidence)

P2b is provisionally accepted. **Optimized Managed** radial/pose is the production default after user-run exact parity in the Editor and Windows Mono Player and formal performance validation in the Editor. A10000 Basic radial/pose CPU fell **45.03%** and whole-step CPU fell **7.20%** across three matched pairs. D2 33000 now records **23.340 ms/step** in the production baseline, with lifecycle accounting for **51.5%**. Allocation differences in D2 33000 and C10000 are inconclusive. The river visible-grade hydrology failure and ComputeBuffer shutdown warning remain open. [P2b acceptance](GeodesicPassiveRadialPoseExperiment.md#user-run-acceptance-and-promotion) · [Production baseline and evidence limits](GEODESIC_PERFORMANCE_BENCHMARKS.md#p2b-formal-editor-campaign)

The next investigation at this checkpoint was **P3 active movement and chemotaxis**, followed by lifecycle profiling in **P3b**. [Performance roadmap](GEODESIC_PERFORMANCE_ROADMAP.md#phases-and-decision-gates)

## November 20 migration checkpoint

The following migration snapshot was reviewed against `f0b4b01` on **2026-11-20**.

The geodesic environment has terrain/bathymetry, layered ocean chemistry/temperature, global atmosphere and greenhouse forcing, TIN rivers/static lakes, mineral settling and generation caches. Hydrogenotrophy, sulfur chemosynthesis and fermentation are normally reachable, with recorded execution evidence at earlier checkpoints. Active locomotion/taxis, reserve-based growth/division visuals, gradual founders and position-dependent vent temperature are wired; acceptance of the latest thermal/coverage behavior, visuals and ecological balance remains pending. Source and fixtures do not establish a fully validated world.

B2.2 adds Geodesic oxygenic photosynthesis evolution and optional photosynthetic founders. B2.3 adds aerobic saprotrophic feeding, evolution, and optional founders at suitable death-recycling sites. User-run Unity validation is pending. Methane reaction branches remain unreachable, and predatory feeding remains deferred. Temperature-dependent geodesic land snow/ice and sea-ice visuals are missing. Full geodesic simulation save/load is explicitly rejected by the current service. Reaction-backed execution remains a future consolidation beyond existing scaffold/resource bindings. [B2.2 restoration](GeodesicOxygenicPhotosynthesis.md) · [B2.3 restoration](GeodesicAerobicSaprotrophy.md)

For the implementation sequence, choose a milestone in the roadmap. It covers stabilization and early independent ice visuals, remaining biological parity, integrated ecology/conservation/performance, full persistence and safe retirement/merge gates. Expanded ecology, climate and alternative planetary environments are separate post-migration sections there.

- [Documentation inventory and audit](README.md): every Markdown file, supersession decisions, evidence limits and cleanup record.
- [Geodesic development record](GEODESIC_PLANET_IMPLEMENTATION_PLAN.md): architectural contracts and historical implementation reports, not a competing roadmap.
- [Archived June status](Archive/PROJECT_STATUS_AND_NEXT_STEPS_2026-06-28.md): complete previous overview, legacy persistence/refactor analysis and old task sequence.

This documentation review ran no Unity, builds, tests, simulations or benchmarks. It changed no settings; preserve saved values, including Hydrogen → Fermentation **0.02**. Historical tests/results remain scoped to their documented checkpoints.
