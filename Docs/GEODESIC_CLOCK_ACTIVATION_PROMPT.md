# Activate and close out the geodesic simulation clock

Start with the P2.5 decision record and source receipts in `work/P2_5/seed283`. Proceed with activation only after explicit user approval and a passing P2.5 gate. Verify the branch, Unity version and hashes of the 12 startup files.

- Change the default selection for newly initialized geodesic worlds to the validated `FixedDemand` policy. Retain the internal `LegacyFrame` and `AuthoritativeStep` reference selections for rollback and diagnostics. Keep the 100-step guard and the validated 8 ms complete-step work target.
- Keep the resource-first tie order, steady 1/30 s h, fractional demand carry, precise passive deadlines and clock-coupled solar phase. Preserve startup profiles and existing scientific parameters.
- Run a short activation smoke on the ordinary startup and teardown path, confirm the selected mode and both scheduler and profile receipts, and exercise the legacy rollback selection. Preserve the supported solar snapshot behavior and the documented clock-coupling and world persistence limits.
- Record the activation and rollback instructions in the project status. Obtain separate authorization for commits, pushes or merges if required by the workspace policy. Exclude generated Unity artifacts.

After closeout, return to Unity acceptance of methanogenesis and the remaining pre-geodesic biogeochemical evolution work.
