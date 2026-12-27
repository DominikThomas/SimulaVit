using System;
using System.Diagnostics;
using UnityEngine;
using Unity.Profiling;

// Owned by the explicit HUD benchmark. The ordinary presenter has no recorder or sample buffers.
internal sealed class ReplicatorHudMeasurement
{
    internal const int EventTypeCapacity = 32;

    internal enum AllocationSource
    {
        Unavailable,
        ManagedThread,
        UnityFrameCounter
    }

    [Serializable]
    internal struct Frame
    {
        public int referenceEvents, candidateEvents, recounts, managedCollections;
        public long visits, totalTicks, statisticsTicks, formattingTicks, layoutTicks, controlsTicks, eventBytes, formattingBytes;
    }

    [Serializable]
    internal struct EventTotals
    {
        public int count, recounts;
        public long visits, totalTicks, statisticsTicks, formattingTicks, layoutTicks, controlsTicks, eventBytes, formattingBytes;
    }

    [Serializable]
    internal struct Request
    {
        public int block, requestedFrame, processedFrame, repaintFrame, unit;
        public double requestedAt, processedAt, changedAt, repaintAt;
    }

    internal readonly Frame[] Frames;
    internal readonly EventTotals[] Events = new EventTotals[2 * EventTypeCapacity];
    internal readonly Request[] Requests;
    internal readonly int FirstFrame;
    internal int RequestCount { get; private set; }

    private readonly int blockSize, transitions;
    private readonly AllocationSource allocationSource;
    private readonly ProfilerRecorder allocationCounter;
    private int requestIndex = -1;
    private int frameIndex, frame;
    private int eventIndex;
    private long eventStart, eventBytes;
    private EventType eventType;
    private bool eventActive;

    internal ReplicatorHudMeasurement(int firstFrame, int capacity, int blockSize, int transitions, int requestCapacity,
        AllocationSource allocationSource = AllocationSource.Unavailable, ProfilerRecorder allocationCounter = default)
    {
        FirstFrame = firstFrame;
        this.allocationSource = allocationSource;
        this.allocationCounter = allocationCounter;
        this.blockSize = blockSize;
        this.transitions = transitions;
        Frames = new Frame[capacity];
        Requests = new Request[requestCapacity];
    }

    internal long ReadAllocatedBytes() => allocationSource switch
    {
        AllocationSource.ManagedThread => GC.GetAllocatedBytesForCurrentThread(),
        AllocationSource.UnityFrameCounter => allocationCounter.CurrentValue,
        _ => 0
    };

    internal void RecordCompletedCollections(int completedFrame, int count)
    {
        int index = completedFrame - FirstFrame;
        if ((uint)index < (uint)Frames.Length)
            Frames[index].managedCollections += count;
    }

    internal bool TryRequest(int atFrame, int block)
    {
        if (requestIndex >= 0 || RequestCount == Requests.Length) return false;
        requestIndex = RequestCount++;
        Requests[requestIndex] = new Request
        {
            block = block, requestedFrame = atFrame, requestedAt = Time.realtimeSinceStartupAsDouble
        };
        return true;
    }

    internal bool BeginEvent(int currentFrame, EventType type, bool candidate)
    {
        frame = currentFrame;
        frameIndex = frame - FirstFrame;
        eventActive = (uint)frameIndex < (uint)Frames.Length;
        if (!eventActive) return false;
        eventType = type;
        eventIndex = frameIndex % blockSize >= transitions
            ? (candidate ? EventTypeCapacity : 0) + Mathf.Clamp((int)type, 0, EventTypeCapacity - 1)
            : -1;
        if (candidate) Frames[frameIndex].candidateEvents++;
        else Frames[frameIndex].referenceEvents++;
        eventBytes = ReadAllocatedBytes();
        eventStart = Stopwatch.GetTimestamp();
        if (requestIndex < 0 || Requests[requestIndex].processedAt != 0) return false;
        Requests[requestIndex].processedFrame = frame;
        Requests[requestIndex].processedAt = Time.realtimeSinceStartupAsDouble;
        return true;
    }

    internal void RecordStateChange(TemperatureDisplayUnit unit)
    {
        Requests[requestIndex].unit = (int)unit;
        Requests[requestIndex].changedAt = Time.realtimeSinceStartupAsDouble;
    }

    internal void RecordStatistics(long start, bool recounted, int population)
    {
        if (!eventActive) return;
        long ticks = Stopwatch.GetTimestamp() - start;
        ref Frame sample = ref Frames[frameIndex];
        sample.statisticsTicks += ticks;
        if (recounted)
        {
            sample.recounts++;
            sample.visits += population;
        }
        if (eventIndex < 0) return;
        ref EventTotals bucket = ref Events[eventIndex];
        bucket.statisticsTicks += ticks;
        if (recounted)
        {
            bucket.recounts++;
            bucket.visits += population;
        }
    }

    internal void RecordFormatting(long start, long bytes)
    {
        if (!eventActive) return;
        long ticks = Stopwatch.GetTimestamp() - start;
        long allocated = ReadAllocatedBytes() - bytes;
        Frames[frameIndex].formattingTicks += ticks;
        Frames[frameIndex].formattingBytes += allocated;
        if (eventIndex < 0) return;
        Events[eventIndex].formattingTicks += ticks;
        Events[eventIndex].formattingBytes += allocated;
    }

    internal void RecordLayout(long start)
    {
        if (!eventActive) return;
        long ticks = Stopwatch.GetTimestamp() - start;
        Frames[frameIndex].layoutTicks += ticks;
        if (eventIndex >= 0) Events[eventIndex].layoutTicks += ticks;
    }

    internal void RecordControls(long start)
    {
        if (!eventActive) return;
        long ticks = Stopwatch.GetTimestamp() - start;
        Frames[frameIndex].controlsTicks += ticks;
        if (eventIndex >= 0) Events[eventIndex].controlsTicks += ticks;
    }

    internal void EndEvent(TemperatureDisplayUnit displayedUnit)
    {
        if (!eventActive) return;
        long ticks = Stopwatch.GetTimestamp() - eventStart;
        long bytes = ReadAllocatedBytes() - eventBytes;
        Frames[frameIndex].totalTicks += ticks;
        Frames[frameIndex].eventBytes += bytes;
        if (eventIndex >= 0)
        {
            Events[eventIndex].count++;
            Events[eventIndex].totalTicks += ticks;
            Events[eventIndex].eventBytes += bytes;
        }
        eventActive = false;
        if (requestIndex < 0 || eventType != EventType.Repaint || Requests[requestIndex].changedAt == 0
            || Requests[requestIndex].unit != (int)displayedUnit) return;

        Requests[requestIndex].repaintFrame = frame;
        Requests[requestIndex].repaintAt = Time.realtimeSinceStartupAsDouble;
        requestIndex = -1;
    }
}
