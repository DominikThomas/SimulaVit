# Geodesic simulation scheduling

The manager selects the scheduler before world initialization. The scheduler mode is internal and independent of saved profiles. FixedDemand separately takes a biological step preset from startup configuration. Both values are fixed for the world.

| Selection | Behavior |
| --- | --- |
| `LegacyFrame` | Rollback reference. Adaptive biology and Unity callback-owned environmental publication. |
| `AuthoritativeStep` | P2.3 reference. Step-end sunlight and chronological publication after biology and founders. Ordinary rendered frames still use adaptive h. |
| `FixedDemand` | Production geodesic default. P2.3 publication with demand-paced fixed h, precise passive movement deadlines and reduced solar phase. |

## Fixed biological clock

The candidate accepts positive finite unscaled wall delta at the current requested speed and accumulates the demand in double. The default is the validated float `1f / 30f`, promoted to double. Startup also offers 0.1, 0.2, 0.5 and experimental 1 s presets. The decimal presets use compensated double clock accumulation. They run 0.1 s biological slices with a division opportunity at the complete step boundary. Movement and reactions keep their independent intervals. Each frame has a 100-step count limit and an 8 ms main-thread work target. The pipeline checks elapsed block time after a complete authoritative step, so an indivisible step can run past the target. Unity rendering, telemetry, transport outside the block and the frame wait also contribute to interactive frame duration.

The pipeline carries fractional demand and tallies abandoned whole-step demand. Neither discarded frame deltas nor abandoned demand advance the authoritative clock. Pause, focus loss and speed changes preserve fractional carry. The speed applies to the next valid delta, and the first advancing delta after a pause or focus reset is discarded. Initialization, teardown and clock snapshot application reset demand accounting. The headless fixed-work override uses a deliberate h and step count for comparisons.

## Environmental authority and order

The manager binds the publication owner after geodesic fields initialize and before startup photosynthetic founders. Each advancing step sets the double authority time, runs biology using step-end sunlight, runs founder processing, and publishes environmental epochs. Earlier deadlines publish first. On ties, resource transport, chemistry and air–sea exchange publish before surface thermal response. Ocean thermal work remains the synchronous surface tick callback. The thermal midpoint and scientific tick bodies are shared with the legacy path.

The resource and surface Unity Updates yield integration authority while this owner is attached. Due checks run after biology and founders at each reference step or internal slice, including in an initialized empty world. Slices share the full step’s per-kind guard, which leaves the oldest unserved epoch and later epochs queued. Paused and discarded frames leave them queued, and budget exhaustion stops at the next step boundary. A backward clock snapshot rebases the environment cursors. A forward jump retains the due backlog. The legacy save load path can replace a geodesic world and releases its owner before applying the legacy population.

## Movement and solar phase

The fixed mode allocates two double deadline arrays in the packed population. Newborn and founder schedules use the precise world movement clock while keeping interval samples and RNG draws. Swap-back copies the parallel slots, capacity growth retains them, and population reset releases the arrays. The geodesic passive jobs still consume movement inputs prepared by managed code. Active timers, exposure and life durations keep their existing local representations.

For clock-coupled sunlight, the physical ephemeris reduces the daily and year phase in double. It keeps configured tilt, orbit rate, basis, offsets and layer attenuation. Biology samples the direction lazily at the step end, startup founders sample the startup time, and thermal epochs sample their midpoints. The physical query does not require rendering updates, a Light or a sun disc. Uncoupled wall-clock-driven sunlight uses the existing published-direction input for biology and remains presentation dependent.

A precise SunSky snapshot stores an optional double orbit offset alongside the legacy float angle. With the paired authoritative clock, the offset reconstructs both daily and seasonal phase. Old snapshots continue through the float-angle fallback and retain their original phase quantization. Clock snapshots restore the clock, resetting transient wall demand and applying the existing cursor rebase rules. Full geodesic world saves remain unsupported.

## Acceptance and operating limits

Require exact same-context replay at identical initial conditions, h sequence, physical forcing, event order and step count. Retain the Editor–Player exact comparison as a diagnostic and investigate first differing operands independently of the final hash. Cross-context rounding and adaptive-versus-fixed integration are distinct comparisons.

The signed 32-bit simulation ordinal has an operating limit of 2,147,483,647 completed authoritative steps, about 71.58 million simulated seconds at the 30 Hz reference. The step clock and environmental and founder deadlines use double. Review the ordinal and its persistence, telemetry and legacy-cache consumers before running to that limit. Extreme custom lifespans, long uninterrupted local durations and long unattended wall-time display clocks are separate from the tested world-age range.

## Validation

The activation smoke exercises the unselected default through ordinary PlanetScene startup, teardown, resource-first publication and precise solar restoration. It then selects `LegacyFrame` before initializing another world and verifies Unity callback ownership. The integrated P2.5 fixtures cover both thermal models, replay, conservation and responsiveness. Run the Null-device Editor and rendered Windows Player contexts independently. [Reproduction and retained evidence](../Research/P2-Scheduling/README.md) · [Automated local testing](AUTOMATED_LOCAL_TESTING.md)

The timestep presets have a separate ecological and performance validation plan. The default stays at the validated reference while candidate evidence is pending. [Timestep investigation](GEODESIC_BIOLOGICAL_TIMESTEP.md)
