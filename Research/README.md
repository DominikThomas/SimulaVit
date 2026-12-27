# Hydrology research evidence

The [migration roadmap](../Docs/GEODESIC_MIGRATION_ROADMAP.md) records the current decision. H1 and H2 preserve the original extracted studies, including the compressed parcel and path tables used by H2's verification. The supplied ZIPs duplicate those files.

| Study | Reproduction and retained evidence |
| --- | --- |
| H1 | [Setup and source](H1/README.md), with compact results and focused tests |
| H2 | [Replay and verification](H2/README.md), with the original protocol, results and integrity manifest |
| H3.0 | [Native campaign report and command](../Docs/NATIVE_HYDROLOGY_VALIDATION_H3.md), [manifest](H3/evidence/campaign.json), [summary](H3/evidence/summary.json) |
| H3.1 | [Continuity report](../Docs/RIVER_PRESENTATION_CONTINUITY_H3_1.md), [paired results](H31/results.csv), [authority and route comparison](H31/evidence/matched-summary.json), [replay checks](H31/evidence/closure-verification.json) |
| H4.1 | [Reproduction](H41/README.md), [results](H41/results.csv), [paired results](H41/paired.csv), [manifest](H41/evidence/campaign.json), [detailed summary](H41/evidence/summary.json), [matched native views](H41/evidence/views/) |

Historical manifests identify the source and scene used for each native capture. The archived timings describe those runs. Use the same profile and campaign arguments for replay. The closeout used a focused 46-test EditMode run. [Test evidence](verification.json)

Full Unity logs, NUnit XML, per-job meshes and audits, raw screenshot sets, profile hash checks and incomplete attempts remain local under the ignored `work/` directory. Links to those files in the reports are local references. The retained tables and image comparisons are available from a fresh checkout. Unity project caches, builds, recovery scenes, user settings and original ZIPs are outside the evidence archive.

## Geodesic scheduling

The [P2 scheduling archive](P2-Scheduling/README.md) preserves the decision and reproduction evidence through default activation, including the native rollback smoke.
