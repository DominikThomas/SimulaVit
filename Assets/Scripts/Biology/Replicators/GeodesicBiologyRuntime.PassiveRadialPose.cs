using UnityEngine;
using static GeodesicPerformanceMarkers;

internal enum PassiveRadialPoseExecutionMode
{
    ReferenceManaged,
    OptimizedManaged
}

public sealed partial class GeodesicBiologyRuntime
{
    internal const PassiveRadialPoseExecutionMode DefaultPassiveRadialPoseMode = PassiveRadialPoseExecutionMode.OptimizedManaged;

    internal PassiveRadialPoseExecutionMode PassiveRadialPoseMode { get; private set; } = DefaultPassiveRadialPoseMode;

    internal void SetPassiveRadialPoseMode(PassiveRadialPoseExecutionMode mode) =>
        PassiveRadialPoseMode = mode is PassiveRadialPoseExecutionMode.ReferenceManaged or PassiveRadialPoseExecutionMode.OptimizedManaged
            ? mode : DefaultPassiveRadialPoseMode;

    private void RunReferencePassiveRadialPose(float dt, ReplicatorPopulationState state,
        Matrix4x4 worldToLocal, Matrix4x4 localToWorld, int sampleOffset)
    {
        int fullPaths = 0, repairs = 0;
        for (int i = 0; i < state.Count; i++)
        {
            if (state.Locomotion[i] != LocomotionType.PassiveDrift) continue;
            bool sample = IsPerformanceSample(i, sampleOffset);
            // A newborn can arrive before its first horizontal tick. Repair against its inherited position.
            bool repaired;
            using (PassiveRadialValidation.Measure(sample))
                repaired = EnsurePassiveKinematicState(i, state, worldToLocal);
            using (PassiveRadialWritePose.Measure(sample))
            {
                int cell = state.GeodesicCellIndex[i];
                int layer = state.CurrentOceanLayerIndex[i];
                float targetRadius = grid.LayerCenterRadius[grid.GetNodeIndex(cell, layer)];
                float visualRadius = state.PassiveVisualRadius[i];
                if (!(visualRadius > 0f)) visualRadius = targetRadius;
                visualRadius = Mathf.MoveTowards(visualRadius, targetRadius, Mathf.Max(0.01f, grid.MaximumOceanDepth) * dt * 2f);
                state.PassiveVisualRadius[i] = visualRadius;
                Vector3 localDirection = state.PassiveDriftDirection[i];
                state.Position[i] = localToWorld.MultiplyPoint3x4(localDirection * visualRadius);
            }
            if (sampleOffset < 0) continue;
            fullPaths++;
            if (repaired) repairs++;
        }
        movementPerformance.PassiveRadialFullPaths += fullPaths;
        movementPerformance.PassiveRadialRepairs += repairs;
    }

    private void RunOptimizedPassiveRadialPose(float dt, ReplicatorPopulationState state,
        Matrix4x4 worldToLocal, Matrix4x4 localToWorld, int sampleOffset)
    {
        var directions = state.PassiveDriftDirection;
        var tangents = state.PassiveDriftTangent;
        var radii = state.PassiveVisualRadius;
        var layerRadii = grid.LayerCenterRadius;
        float radialSpeedBase = Mathf.Max(0.01f, grid.MaximumOceanDepth);
        bool canSkipSettledRadius = radialSpeedBase > 0f; // dt is positive at the movement entry.
        int fastPaths = 0, fullPaths = 0, repairs = 0;
        for (int i = 0; i < state.Count; i++)
        {
            if (state.Locomotion[i] != LocomotionType.PassiveDrift) continue;
            bool sample = IsPerformanceSample(i, sampleOffset);
            Vector3 direction;
            float radius;
            bool valid, repaired = false;
            using (PassiveRadialValidation.Measure(sample))
            {
                direction = directions[i];
                radius = radii[i];
                valid = IsPassiveRadialPoseValid(direction, tangents[i], radius);
                if (!valid)
                {
                    repaired = EnsurePassiveKinematicState(i, state, worldToLocal);
                    direction = directions[i];
                    radius = radii[i];
                }
            }
            using (PassiveRadialWritePose.Measure(sample))
            {
                float target = layerRadii[grid.GetNodeIndex(state.GeodesicCellIndex[i], state.CurrentOceanLayerIndex[i])];
                // Equal positive finite floats have identical bits. MoveTowards returns the target
                // for this zero difference and nonnegative delta. World position still needs writing.
                if (!(valid && canSkipSettledRadius && radius == target))
                {
                    if (!(radius > 0f)) radius = target;
                    radius = Mathf.MoveTowards(radius, target, radialSpeedBase * dt * 2f);
                    radii[i] = radius;
                }
                state.Position[i] = localToWorld.MultiplyPoint3x4(direction * radius);
            }
            if (sampleOffset < 0) continue;
            if (valid) fastPaths++;
            else fullPaths++;
            if (repaired) repairs++;
        }
        movementPerformance.PassiveRadialFastPaths += fastPaths;
        movementPerformance.PassiveRadialFullPaths += fullPaths;
        movementPerformance.PassiveRadialRepairs += repairs;
    }

    private static bool IsPassiveRadialPoseValid(Vector3 direction, Vector3 tangent, float radius)
    {
        // A squared length near one implies finite direction components and length squared > 0.9.
        // With a finite direction, a nonfinite tangent component makes the dot NaN or infinite.
        // Exceptional values and the original normalization/projection stay in the shared repair.
        return Mathf.Abs(direction.sqrMagnitude - 1f) <= 1e-4f
            && Mathf.Abs(Vector3.Dot(direction, tangent)) <= 1e-4f
            && tangent.sqrMagnitude > 0.9f
            && radius > 0f && radius < float.PositiveInfinity;
    }
}
