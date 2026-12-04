# Project working preferences

- Preserve saved user settings. Do not reset configured values to source defaults. The user confirmed Hydrogen → Fermentation mutation probability of **0.02** for the fermentation milestone; preserve it unless they change it or instruct otherwise.

# Local testing policy

- Local compilation, relevant automated correctness tests, processing existing results, targeted fixes and bounded verification reruns are normally permitted. Benchmark screens must be explicitly included in the current task.
- Full formal performance campaigns, extended multi-seed ecological validation, long-running stress campaigns, repeated optimization and benchmark cycles, experimental default promotion, and Git commits, pushes or merges require explicit task authorization.
- Prefer the [local test launcher](Docs/AUTOMATED_LOCAL_TESTING.md). Use compact machine-readable results, poll sparingly, and avoid competing work during performance captures.
- Preserve benchmark isolation and reproducibility. Use validated headless CPU comparisons where appropriate. Use rendered benchmarks for rendering, gameplay responsiveness and major performance milestones.
- Preserve existing acceptance criteria. Report execution, correctness, performance and unresolved limitations separately. Follow any stricter instructions in the current task.

# Temporary validation workspaces

- Prefer reusing existing disposable validation workspaces rather than creating a new complete Unity project copy for every task.
- Place temporary validation projects and artifacts under /work/ or another explicitly ignored temporary directory.
- Never modify or delete a temporary workspace belonging to another active task.
- Clearly identify newly created disposable workspaces in the final report.
- Do not retain large duplicated Unity Library, Temp, or package caches unnecessarily.
- Before deleting a workspace, verify that it contains no unique source changes, valuable diagnostics, or user data.
- Never automatically delete existing workspaces without explicit permission.
