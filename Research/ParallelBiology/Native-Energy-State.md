# Native Energy in the packed population

The lifecycle restoration commit `cebb3d3` returns the production scripts to `5f6fe5a`, including P2.5. It retains the P1.4 and P1.5 evidence and the applicable lifecycle tests. The storage change uses the restored thermal and maintenance job.

## Readers, writers and ownership

| Phase | Energy and OrganicCStore access |
|---|---|
| RequestBuild | The Burst job reads Energy by original slot from a read-only view of the population allocation. Photo, saprotrophy, methanogenesis and methanotrophy use that value in their existing request gates. The scalar path reads the same allocation through the indexed Energy span and calls the same formulas. OrganicCStore still stages where needed. [Burst request builder](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.ReactionDemand.cs) · [Scalar request builder](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs#L668) |
| Reaction commit and predation | The request job completes before ordered request publication, competition and commit. Reaction transactions still read the current store and energy and apply the same deltas. Predation still uses energy to test prey viability and credits predator energy only after the resource transaction succeeds. The consumed prey's carbon transfers once. [Commit code](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs#L801) · [Predation](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.Predation.cs) |
| Lifecycle, birth and removal | The reverse loop subtracts the thermal job's charge directly from native Energy. Color receives the resulting value, and mortality and eligibility still read energy at their original points. Birth charges and splits parent energy before appending the daughter. Division also splits OrganicCStore when enabled. Death recycling uses stored carbon, and the callback still runs before removal. Swap-back copies the moved slot's energy and clears the old tail. The job and callbacks hold no native view across structural changes. [Lifecycle](../../Assets/Scripts/Biology/Replicators/GeodesicBiologyRuntime.cs#L938) |
| Growth, reset and disposal | Population growth copies the live Energy prefix into a larger native allocation. Reset retains capacity and clears the live count. Initialization overwrites the reused entries. The manager and test fixtures dispose their owned populations. Companion energy still serves existing creation, load and explicit snapshot paths. Legacy respiration writes by slot after resource updates, without holding an energy reference across those calls. [Population ownership](../../Assets/Scripts/Biology/Replicators/ReplicatorPopulationState.cs) · [Legacy respiration](../../Assets/Scripts/Biology/Replicators/ReplicatorMetabolismSystem.cs#L1667) |

Energy and OrganicCStore share slot identity and transaction order. Their storage can remain independent. OrganicCStore stays in its existing managed array.

## Cost and verification

RequestBuild no longer reads and packs an Energy field on the main thread for energy-sensitive agents. Its native input record also loses that float. The worker reads Energy in place. Lifecycle already avoided Energy scratch on the restored path and still publishes maintenance, color, births and deaths serially. No pass copies Energy between storage types. Capacity growth, insertion, removal and explicit snapshots retain their existing copy points.

Unity 6000.3.29f1 passed all **18 focused EditMode cases** in the existing validation copy. They covered capacity growth, swap-back, reset, disposal, negative-energy Photo demand, dissolved reaction parity, exact-zero mortality, cap and closed-trial behavior, subsequent RNG, callback reentry and predation. [Launcher summary](../../work/P25RequestBuildValidation/work/LocalTesting/20261230-154125-EditMode-88902b53/summary.json)

No matched rendered comparison was available. Actual simulated seconds per wall-clock second at requested 100×, inclusive RequestBuild and MaintenanceAndLifecycle time, and staging time remain unmeasured.
