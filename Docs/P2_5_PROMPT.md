# P2.5 — Integrate and validate the geodesic simulation clock

Start from the completed P2.3 checkout and the P2.4 decision and evidence in `work/P2_4/seed283`. Verify the branch, source receipts, pinned Unity version and hashes of the 12 startup files. Use the P2.4 patches as references and leave experimental selections out of saved profiles.

## Integration

- Integrate demand-paced 1/30 simulated second biology steps with double residual demand, at most 100 whole steps per rendered frame, and explicit accounting for unserved whole wall-time demand. Preserve the fractional residual during pause, focus and speed transitions. Reset it on startup and clock restoration. Test the maximum work budget at a representative production population and establish a bounded activation policy if responsiveness is insufficient.
- Keep the P2.3 step scheduler's post-biology and founder publication order. Serve due epochs chronologically and publish resources first on ties. Retain every unserved authoritative epoch. Preserve integration intervals, midpoint arithmetic, tick bodies, and resource transfers.
- Store the passive movement clock and wander and vertical deadlines with sufficient precision. Preserve chronological interval accumulation, seed and draw order, per-decision guards and the empty-world founder rebase. Review packed storage, swap-back, spawn initialization, teardown, transient allocations and diagnostics. Keep bounded active movement, lifecycle and exposure durations under their existing policies.
- Reduce daily and seasonal phase in double on the simulation-time ephemeris. Preserve configured tilt, orbital rate, offsets, coordinate conventions and year length. Keep physical forcing independent of visual callbacks. Retain and document the limitation for wall-clock-driven sunlight.
- Validate the existing clock and legacy save restoration contracts. If a supported solar restore path must round-trip new long-age phase, propose or implement the smallest backward-compatible phase representation within this task's approved scope. Prove what a legacy float snapshot can recover, record any quantization it already contains, and avoid full geodesic persistence.

## Acceptance

- Require exact same-context replay at equal seed, initial state, h sequence, event order and forcing. Reuse P2.3 and P2.4 tests in actual PlanetScene with both thermal models, grouped and demand-paced stepping, pause/focus/speed changes, empty and repopulated worlds, and long ages through 2²⁴ simulated seconds. Retain existing exact cross-context diagnostics and investigate the first divergence. Evaluate discrete outcomes, physical inputs, magnitude and propagation of floating-point deltas independently from the final hash.
- Retain current Fe/S conservation tolerances, nonnegative inventories, finite-resource competition, local gradients and anoxic habitats. Include founder selection/emergence, births, deaths and deterministic successful mutations without changing mutation probabilities.
- Compare adaptive and fixed integration as different numerical policies. Bound the acceptance work around decision frequency, stability, resource accounting and obvious ecological discontinuities. Record later long-horizon ecology questions.
- Run a bounded matched-work performance and responsiveness screen on Null-device and rendered Player where appropriate. Report achieved speed, frame/block tails, same-work costs, allocations and dropped wall-time demand. Keep a reversible scheduler selection for validation and rollback. Run the relevant EditMode and PlayMode suites and summarize failures, skips and unselected diagnostics.

## Scope and gate

Keep all 12 startup files byte-for-byte unchanged. Preserve biological, ecological, terrain, chemistry and population defaults. Defer methanogenesis, legacy oxygen control, broad ecology/performance campaigns, and a dedicated presentation-off mode.

Deliver the integration diff, correctness and bounded performance results, scheduler/restore contract, remaining limitations, and an activation and rollback recommendation. Use a separate approval to change the default geodesic scheduler or numerical policy. If approved and validated, return to methanogenesis acceptance and pre-geodesic biogeochemical evolution.
