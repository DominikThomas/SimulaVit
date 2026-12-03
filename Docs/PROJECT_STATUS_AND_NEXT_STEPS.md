# Project status and next steps

The [Geodesic migration roadmap](GEODESIC_MIGRATION_ROADMAP.md) tracks migration milestones. The [Geodesic performance roadmap](GEODESIC_PERFORMANCE_ROADMAP.md) tracks optimization baselines and acceptance.

## December 3 performance status

P2 passive horizontal movement is provisionally accepted. Burst Parallel is the production default with native minimum **0** and batch size **64**. Editor and Windows Mono Player correctness passed, and the formal Editor campaign met the timing gates for six tested workloads. P2 multi-seed ecology, systematic performance below 1,000 organisms and standalone performance remain open. [Formal timing baseline](GEODESIC_PERFORMANCE_BENCHMARKS.md#p2-formal-editor-campaign) · [Correctness evidence and limitations](GeodesicPassiveHorizontalExperiment.md#latest-user-run-evidence)

P2b's managed radial/pose experiment is implemented with Reference Managed as its default and Optimized Managed available as a session setting. Exact parity and timing await user-run checks. The existing river visible-grade hydrology failure and ComputeBuffer shutdown warning remain open. [P2b verification sequence](GeodesicPassiveRadialPoseExperiment.md#user-run-verification) · [ComputeBuffer investigation](GeodesicTestSuiteMaintenance.md)

## November 20 migration checkpoint

The following migration snapshot was reviewed against `f0b4b01` on **2026-11-20**.

The geodesic environment has terrain/bathymetry, layered ocean chemistry/temperature, global atmosphere and greenhouse forcing, TIN rivers/static lakes, mineral settling and generation caches. Hydrogenotrophy, sulfur chemosynthesis and fermentation are normally reachable, with recorded execution evidence at earlier checkpoints. Active locomotion/taxis, reserve-based growth/division visuals, gradual founders and position-dependent vent temperature are wired; acceptance of the latest thermal/coverage behavior, visuals and ecological balance remains pending. Source and fixtures do not establish a fully validated world.

B2.2 adds Geodesic oxygenic photosynthesis evolution and optional photosynthetic founders. B2.3 adds aerobic saprotrophic feeding, evolution, and optional founders at suitable death-recycling sites. User-run Unity validation is pending. Methane reaction branches remain unreachable, and predatory feeding remains deferred. Temperature-dependent geodesic land snow/ice and sea-ice visuals are missing. Full geodesic simulation save/load is explicitly rejected by the current service. Reaction-backed execution remains a future consolidation beyond existing scaffold/resource bindings. [B2.2 restoration](GeodesicOxygenicPhotosynthesis.md) · [B2.3 restoration](GeodesicAerobicSaprotrophy.md)

For the implementation sequence, choose a milestone in the roadmap. It covers stabilization and early independent ice visuals, remaining biological parity, integrated ecology/conservation/performance, full persistence and safe retirement/merge gates. Expanded ecology, climate and alternative planetary environments are separate post-migration sections there.

- [Documentation inventory and audit](README.md): every Markdown file, supersession decisions, evidence limits and cleanup record.
- [Geodesic development record](GEODESIC_PLANET_IMPLEMENTATION_PLAN.md): architectural contracts and historical implementation reports, not a competing roadmap.
- [Archived June status](Archive/PROJECT_STATUS_AND_NEXT_STEPS_2026-06-28.md): complete previous overview, legacy persistence/refactor analysis and old task sequence.

This documentation review ran no Unity, builds, tests, simulations or benchmarks. It changed no settings; preserve saved values, including Hydrogen → Fermentation **0.02**. Historical tests/results remain scoped to their documented checkpoints.
