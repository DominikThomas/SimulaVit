# Geodesic parallel agent prototype

The rendered Windows Player screen reached **4.16 simulated seconds per wall second**, up **34.4%** from 3.10 at requested 100×. Frame p95 fell from 237.8 to 193.2 ms. Rendering is still slow at this scale. This is one matched pair.

## Revisions and measurement

| Revision | Role |
| --- | --- |
| `dd1db094d66497969fc2ac7fca055fcfbd67cf2e` | Baseline with the same test and a marker-only instrumentation patch |
| `7d1ebd220122cc2127656aa53724911287662626` | Lifecycle in native blocks, ordered events |
| `1ba2c0afaf614fba6209c8c96596204040b3ae34` | Measured combined prototype, clean checkout |

The follow-up protects the scalar color callback against native capacity growth. The rendered numbers apply to the combined revision above. The intermediate arm was unnecessary because the combined gain and phase timings were clear.

Two fresh worlds used Unity 6000.3.29f1 Windows test Players, Direct3D 11 on an AMD Radeon R9 380, 1920 × 1009, VSync off and target frame rate −1. The [fixture](../../Assets/Tests/PlayMode/GeodesicParallelAgentScreen.cs) clones startup settings, disables saving and performance recording, fixes seed 123456 and uses ordinary FixedDemand at 100× with the 8 ms budget and 0.5 s biological step. Each step ran five 0.1 s slices. The resolved configuration hash was `320465908c6c685df584ff4bb14ff91b` in both runs. Saved startup configuration SHA-256 stayed `080D4EAD28B1564B5231732FCD94787E91C44409D58E437E9B5EE7F6E9558294`. Hydrogen → Fermentation stayed 0.02.

The automated baseline Player initially lacked focus. The combined Player initially had focus. Both received the scheduler's focus and pause resume notifications once before warm-up. No time, step count or budget was injected into the frame loop. Camera callbacks confirmed every measured frame. The focus difference and single sample pair limit precision.

### Recording off

After reaching 29,900 total and 28,000 Photo agents, both worlds warmed for another five simulated seconds. Neither required a save or population injection. The 96 measured frames covered ages 4,953–5,001 s, with 29,999.98 mean population, 29,521.41 mean Photo, 12,341 births and 12,341 deaths (257.1 each per simulated second) on each side. Both recorded 14,325,315 passive agent slices, 102 active agent slices and 480 parallel horizontal batches.

| Metric | Baseline | Combined |
| --- | ---: | ---: |
| Wall seconds for 48 simulated seconds | 15.485 | 11.525 |
| Simulated seconds per wall second | 3.0999 | 4.1648 |
| Rendered frames per second | 6.200 | 8.330 |
| Frame median, ms | 150.55 | 108.79 |
| Frame p95, ms | 237.80 | 193.21 |
| Frame p99 and max, ms | 258.84 | 200.55 |

### Separate marker capture

Both captures covered 36 frames, ages 5,001.5–5,019.5 s, with 180 calls to each phase, mean population 30,000, mean Photo 29,604.47 and 3,219 births and deaths each. P50/p95/p99 were 144.98/242.00/246.77 ms on baseline and 102.71/188.23/195.95 ms combined. P99 is the maximum under nearest-rank sampling at both window sizes. There were zero active slices in this capture, so the movement result primarily describes passive movement.

Times are main-thread elapsed **ms per biological slice**, including waits. Child timings are already included in their phase. The baseline dispatch marker wraps schedule and completion together.

| Phase or child | Baseline | Combined |
| --- | ---: | ---: |
| **Lifecycle inclusive** | **11.421** | **7.205** |
| Input staging | 4.156 | 5.269 |
| Schedule and completion | 0.086 | 0.139 |
| Ordered application | 7.175 | 1.793 |
| **Movement inclusive** | **7.021** | **0.318** |
| Initial mode scan | 0.071 | fused |
| Horizontal staging / job setup | 3.244 | <0.001 |
| Horizontal publication / compact application | 0.834 | 0.015 |
| Vertical loop | 0.149 | fused |
| Radial validation and pose loop | 2.428 | fused |
| Combined slot dispatch and wait | — | 0.300 |

The two phases together fell from 18.44 to 7.52 ms per slice. The largest remaining measured cost here is lifecycle input staging, which increased 1.11 ms. It samples managed temperature caches and vent transforms and checks captured prey by slot and ID. This is the next place to investigate. The screen does not isolate a cause for that increase.

## Execution and behavior

- Persistent population arrays hold energy, age, lifespan, carbon, targets, thermal traits and exposure, readiness, metabolism, division animation, color, locomotion, motion clocks, transport vectors, radius, habitat, pose and active state. Jobs complete before any capacity changes. Growth copies only live native entries. Managed callers borrow indexed spans for the lifetime of the storage. The replay digest includes native fields.
- Lifecycle workers evaluate all metabolisms in blocks of 128, update the authoritative slot directly and compact deaths, eligible parents and changed manager colors into each block's own range. Captured prey bypass ordinary updates and recycling. The managed pass visits events in descending original slot order. Closed trials skip local growth gates. Each admitted trial still checks the live cap and uses the original probability and RNG streams. Carbon deposits, mutation habitat checks, daughter placement, splits, diagnostics and swap-back remain ordered. Removing all deaths first would change which parents get slots, which deposits are visible and which draws occur.
- Color publication assumes normal manager companions start synchronized and writes back only changes. Per-slot maintenance charges are unchanged. The diagnostic double total is summed by block and can differ at the last bits. Callback-driven settings changes, mutation subscribers, accounting, evolution and A/B observers and sampled Detailed profiling retain scalar lifecycle execution. The scalar callback guard reacquires the live color slot if the population grows while the callback is running.
- Movement uses independently scheduled blocks (64 by default) with the existing horizontal kernel, read-only topology and layer radii. One Burst job handles locomotion counts, pending swimmer time, passive schedules, horizontal travel, coast reflection, vertical transitions, radius and position. It replaces the population scan, input packing, full horizontal publication and separate vertical and radial passes. Only repair indices, swimmer indices and block totals return to managed processing.
- Swimmer preparation reads shared managed temperature, resource and sensing caches and performs steering decisions. For ordinary single steps, Unity worker jobs handle energy-limited propulsion, turning, cell and depth constraints, vertical motion and pose. These jobs retain Unity quaternion calls without Burst for replay. A vertical arrival samples the new habitat with the previous world position before publishing that slot's final position. Multi-step catch-up stays ordered because later sensing depends on earlier crossings. Callback and detailed diagnostic paths retain the previous execution.
- Workers never write a shared spatial index. The existing prey index builds lazily from completed poses after movement. Search, consumption and swap-back correction stay ordered. Following reactions, predation, temperature reads and daughter placement see the completed slice. No admission, mutation, RNG, transport or metabolism policy was changed. The manager selects the new paths from 1,024 agents with their usual mode and observer guards. Reference modes remain available.

## Correctness and local evidence

The final focused [EditMode run](../../work/LocalTesting/20261231-084032-EditMode-b4ed286b/summary.json) passed 213/213. The [PlayMode run](../../work/LocalTesting/20261231-083849-PlayMode-c13ea574/summary.json) passed 12/12 on the measured revision. Coverage includes cap contention across blocks, growth, swap-back, predation, ordered draws, color callback reentry, precise and float clocks, coast and depth rejection, layer and cell crossings, mixed motion, long-age deadlines and fixed-step replay. Two opt-in environmental comparison cases skipped in an earlier selection because they require separate saved reference fixtures. The matched counters and focused parity checks do not prove bit-identical whole-world replay across revisions.

[Baseline XML](../../work/LocalTesting/20261231-082936-WindowsPlayer-ecfe76a6/test-results.xml) and [combined XML](../../work/LocalTesting/20261231-083413-WindowsPlayer-29c2d61d/test-results.xml) contain the SCREEN, RESUME, WINDOW and MARKER records. Both Players logged the existing ComputeBuffer disposal warning on shutdown. No disposable project copy was created. The [measurement overlay](../../work/AgentPipeline-1e57e21/markers.patch), Player logs and run-local launcher are under the ignored `work/AgentPipeline-1e57e21` directory. The baseline launcher lists a Unity rewrite of ProjectSettings.asset whose Git content matched HEAD. The measurement overlay was removed after the baseline.

For local reproduction, use the same test source on both checkouts. Apply the marker patch only to the baseline when measuring its serial breakdown. The run-local copy of the test launcher omits the category exclusion that caused Unity to skip the explicit test. Run one arm at a time with the original saved configuration and verify the configuration hash, age, turnover and rendered frames.

```powershell
pwsh -NoProfile -File work/AgentPipeline-1e57e21/Screen.ps1 -Suite WindowsPlayer -Filter '^GeodesicStepSchedulingTests\.ParallelAgentRenderedWindow$' -TimeoutSeconds 950
```
