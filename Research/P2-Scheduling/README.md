# Geodesic clock evidence

P2.1 through P2.5 established and validated the geodesic scheduling contract. `FixedDemand` is the approved default after activation. The [P2.5 report](P2.5-REPORT.md) records the pre-activation gate. The [activation receipt](activation.json) records the ordinary startup and rollback checks after promotion.

| Evidence | Contents |
| --- | --- |
| [Historical results](history/) | P2.1 grouping divergence, P2.2 correction selection, P2.3 native comparisons and precision operands, P2.4 long-age and overload decisions |
| [P2.5 exact replay](same-context.csv) and [precision diagnostics](cross-context.json) | Native matched-step receipts and Editor–Player first differences |
| [Matched work](performance-summary.csv) and [responsiveness](responsiveness-summary.csv) | Bounded Null Editor and rendered Player measurements |
| [Matched age](matched-age.csv), [solar restore](solar-restore.csv), and [solar query cost](solar-evaluation-cost.csv) | Adaptive and fixed-step assessment, old and new restore, and the size of the ephemeris calculation |
| [Test summary](test-summary.csv) and [excluded cases](non-passing-cases.csv) | P2.5 focused and complete native suite outcomes |
| [Configuration](configuration.json) and [activation receipt](activation.json) | Unity pin, source receipts, approved policy and aggregate startup file check |

## Reproduce

Run from the checkout in PowerShell 7 with Unity `6000.3.29f1`. Close any Editor already using this project.

```powershell
.\Research\P2-Scheduling\reproduce.ps1 -Stage ActivationNull
.\Research\P2-Scheduling\reproduce.ps1 -Stage ActivationPlayer
.\Research\P2-Scheduling\reproduce.ps1 -Stage PlayMode
```

The activation fixtures use the production PlanetScene startup controller, native callbacks and the ordinary fixed-demand clock. The default arm leaves the mode unselected at startup, and the rollback arm explicitly selects `LegacyFrame` between worlds. The two ownership checks exercise supported clock and legacy-save restoration in `FixedDemand` and `AuthoritativeStep`.

`IntegrationNull` and `IntegrationPlayer` reproduce the previously accepted P2.5 replay, long-age and bounded performance checks. `EditMode` and `PlayMode` select the ordinary suites. The underlying [Unity launcher](../../Docs/AUTOMATED_LOCAL_TESTING.md) writes raw results under the ignored `work/LocalTesting` directory. Run the contexts separately.

Curated results travel with the source. Full Unity logs, NUnit XML, test Player builds, raw traces, user-profile manifests and temporary research overlays stay local. The [scheduler contract](../../Docs/GEODESIC_SIMULATION_SCHEDULING.md) defines the operating limits.
