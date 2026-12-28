using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

namespace BaboJUPulse.Core.Tests;

public sealed class GpuMetricsTrackerTests
{
    [Fact]
    public void BaselineAndMemoryHaveIndependentAvailability()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(
            engineStatus: GpuCounterReadStatus.Baseline,
            dedicated: [GpuTestSupport.Memory(0)],
            shared: [GpuTestSupport.Memory(500)]));

        GpuTestSupport.AssertLabel(reading, GpuTestSupport.Hardware.Description);
        GpuTestSupport.AssertWarmingUp(reading);
        GpuTestSupport.AssertDedicated(reading, 0, 128 * GpuTestSupport.Mebibyte, 0.0);
        GpuTestSupport.AssertShared(reading, 500);
    }

    [Fact]
    public void NextSampleProvidesBusiestEngineAndExactMemoryBytes()
    {
        var tracker = new GpuMetricsTracker();
        tracker.Observe(GpuTestSupport.Success(engineStatus: GpuCounterReadStatus.Baseline));

        var reading = tracker.Observe(GpuTestSupport.Success(
            engine:
            [
                GpuTestSupport.Engine(1, 0, 0, "3D", 40),
                GpuTestSupport.Engine(2, 0, 0, "3D", 35),
                GpuTestSupport.Engine(3, 0, 1, "Copy", 20),
            ],
            dedicated: [GpuTestSupport.Memory((long)(64 * GpuTestSupport.Mebibyte))],
            shared: [GpuTestSupport.Memory(600)],
            observedAt: GpuTestSupport.Time.AddSeconds(2)));

        GpuTestSupport.AssertUtilization(reading, 75.0, saturated: false);
        GpuTestSupport.AssertDedicated(reading, 64 * GpuTestSupport.Mebibyte, 128 * GpuTestSupport.Mebibyte, 50.0);
        GpuTestSupport.AssertShared(reading, 600);
        GpuTestSupport.AssertUtilizationObservedAt(reading, GpuTestSupport.Time.AddSeconds(2));
    }

    [Fact]
    public void TemporaryQueryFailureRetainsSamplesWithOriginalObservationTimes()
    {
        var tracker = new GpuMetricsTracker();
        var available = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 42)],
            dedicated: [GpuTestSupport.Memory(12)],
            shared: [GpuTestSupport.Memory(34)]));

        var failed = GpuTestSupport.FailQuery(tracker, GpuTestSupport.Time.AddSeconds(2));

        GpuTestSupport.AssertQueryFailed(failed);
        GpuTestSupport.AssertRetainedSame(failed, available);
        GpuTestSupport.AssertUtilizationRetainedAt(failed, GpuTestSupport.Time);

        var recovered = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 50)],
            dedicated: [GpuTestSupport.Memory(56)],
            shared: [GpuTestSupport.Memory(78)],
            observedAt: GpuTestSupport.Time.AddSeconds(4)));

        GpuTestSupport.AssertUtilization(recovered, 50.0, saturated: false);
        GpuTestSupport.AssertDedicatedUsedBytes(recovered, 56);
        GpuTestSupport.AssertShared(recovered, 78);
    }

    [Fact]
    public void NoHardwareAdapterIsExplicitAndCarriesNoAdapterLabel()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(adapters: [GpuTestSupport.Software]));

        GpuTestSupport.AssertLabel(reading, null);
        GpuTestSupport.AssertNoHardware(reading);
    }

    [Fact]
    public void SoftwareOnlyEnvironmentIsNoHardwareAdapter()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(adapters: []));

        GpuTestSupport.AssertLabel(reading, null);
        GpuTestSupport.AssertNoHardware(reading);
    }

    [Fact]
    public void MultipleHardwareAdaptersAreUnsupportedWithoutMerging()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(
            engine:
            [
                GpuTestSupport.Engine(1, 0, 0, "3D", 90),
                GpuTestSupport.Engine(2, 0, 0, "3D", 70, luid: GpuTestSupport.OtherHardwareLuid),
            ],
            adapters: [GpuTestSupport.Hardware, GpuTestSupport.OtherHardware, GpuTestSupport.Software]));

        GpuTestSupport.AssertLabel(reading, null);
        GpuTestSupport.AssertMultipleHardware(reading);
    }

    [Fact]
    public void AdapterLuidChangeInvalidatesTheSnapshot()
    {
        var tracker = new GpuMetricsTracker();
        var first = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)],
            dedicated: [GpuTestSupport.Memory(10)],
            shared: [GpuTestSupport.Memory(20)]));

        var changed = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 60, luid: GpuTestSupport.OtherHardwareLuid)],
            dedicated: [GpuTestSupport.Memory(30, luid: GpuTestSupport.OtherHardwareLuid)],
            shared: [GpuTestSupport.Memory(40, luid: GpuTestSupport.OtherHardwareLuid)],
            adapters: [GpuTestSupport.OtherHardware, GpuTestSupport.Software]));

        GpuTestSupport.AssertLabel(changed, GpuTestSupport.Hardware.Description);
        GpuTestSupport.AssertSnapshotInvalidated(changed);
        GpuTestSupport.AssertRetainedSame(changed, first);
    }

    [Fact]
    public void AdapterCapacityChangeInvalidatesTheSnapshot()
    {
        var tracker = new GpuMetricsTracker();
        tracker.Observe(GpuTestSupport.Success(engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)]));
        var changedAdapter = new GpuAdapterDescriptor(
            GpuTestSupport.Hardware.Description,
            GpuTestSupport.HardwareLuid,
            256 * GpuTestSupport.Mebibyte,
            isSoftware: false);

        var changed = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)],
            adapters: [changedAdapter, GpuTestSupport.Software]));

        GpuTestSupport.AssertSnapshotInvalidated(changed);
    }

    [Fact]
    public void PhysicalNodeChangeInvalidatesTheMapping()
    {
        var tracker = new GpuMetricsTracker();
        tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)],
            dedicated: [GpuTestSupport.Memory(10, physicalNode: 0)],
            shared: [GpuTestSupport.Memory(20, physicalNode: 0)]));

        var changed = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 1, 0, "3D", 40)],
            dedicated: [GpuTestSupport.Memory(10, physicalNode: 1)],
            shared: [GpuTestSupport.Memory(20, physicalNode: 1)]));

        GpuTestSupport.AssertSnapshotInvalidated(changed);
    }

    [Fact]
    public void InconsistentNodesAcrossMetricsInvalidateTheMapping()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)],
            dedicated: [GpuTestSupport.Memory(10, physicalNode: 1)],
            shared: [GpuTestSupport.Memory(20, physicalNode: 0)]));

        GpuTestSupport.AssertMappingUnavailable(reading);
    }

    [Fact]
    public void MissingMemoryCountersDoNotInvalidateUtilization()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)],
            dedicatedStatus: GpuCounterReadStatus.CounterUnavailable,
            sharedStatus: GpuCounterReadStatus.CounterUnavailable));

        GpuTestSupport.AssertUtilization(reading, 40.0, saturated: false);
        GpuTestSupport.AssertDedicatedCounterUnavailable(reading);
        GpuTestSupport.AssertSharedCounterUnavailable(reading);

        var recovered = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 45)],
            dedicated: [GpuTestSupport.Memory(100, physicalNode: 0)],
            shared: [GpuTestSupport.Memory(200, physicalNode: 0)],
            observedAt: GpuTestSupport.Time.AddSeconds(2)));

        GpuTestSupport.AssertAllAvailable(recovered);
    }

    [Fact]
    public void MissingEngineCounterDoesNotInvalidateMemory()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(
            engineStatus: GpuCounterReadStatus.CounterUnavailable,
            dedicated: [GpuTestSupport.Memory(100, physicalNode: 0)],
            shared: [GpuTestSupport.Memory(200, physicalNode: 0)]));

        GpuTestSupport.AssertUtilizationCounterUnavailable(reading);
        GpuTestSupport.AssertDedicatedUsedBytes(reading, 100);
        GpuTestSupport.AssertShared(reading, 200);

        var recovered = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 45)],
            dedicated: [GpuTestSupport.Memory(100, physicalNode: 0)],
            shared: [GpuTestSupport.Memory(200, physicalNode: 0)],
            observedAt: GpuTestSupport.Time.AddSeconds(2)));

        GpuTestSupport.AssertUtilization(recovered, 45.0, saturated: false);
    }

    [Fact]
    public void DedicatedOnlyFailureKeepsSharedMemoryAndUtilization()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)],
            dedicated: [GpuTestSupport.Memory(100, status: GpuCounterItemStatus.InvalidData)],
            shared: [GpuTestSupport.Memory(200)]));

        GpuTestSupport.AssertUtilization(reading, 40.0, saturated: false);
        GpuTestSupport.AssertDedicatedInvalidStatus(reading);
        GpuTestSupport.AssertShared(reading, 200);
    }

    [Fact]
    public void SharedOnlyFailureKeepsDedicatedMemoryAndUtilization()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)],
            dedicated: [GpuTestSupport.Memory(100)],
            shared: [GpuTestSupport.Memory(200, status: GpuCounterItemStatus.NoInstance)]));

        GpuTestSupport.AssertUtilization(reading, 40.0, saturated: false);
        GpuTestSupport.AssertDedicatedUsedBytes(reading, 100);
        GpuTestSupport.AssertSharedInvalidStatus(reading);
    }

    [Fact]
    public void MalformedEngineInstanceDoesNotSuppressMemory()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.NamedEngine("malformed", 50)],
            dedicated: [GpuTestSupport.Memory(100)],
            shared: [GpuTestSupport.Memory(200)]));

        GpuTestSupport.AssertUtilizationMalformed(reading);
        GpuTestSupport.AssertDedicatedUsedBytes(reading, 100);
        GpuTestSupport.AssertShared(reading, 200);
    }

    [Fact]
    public void SoftwareRowsDoNotSupplyValuesOrNodesForAnyMetric()
    {
        var tracker = new GpuMetricsTracker();

        var reading = tracker.Observe(GpuTestSupport.Success(
            engine:
            [
                GpuTestSupport.Engine(2, 5, 0, "3D", -1, luid: GpuTestSupport.SoftwareLuid),
                GpuTestSupport.Engine(1, 0, 0, "3D", 25),
            ],
            dedicated:
            [
                GpuTestSupport.Memory(-1, physicalNode: 5, luid: GpuTestSupport.SoftwareLuid),
                GpuTestSupport.Memory(100),
            ],
            shared:
            [
                GpuTestSupport.Memory(-1, physicalNode: 5, luid: GpuTestSupport.SoftwareLuid),
                GpuTestSupport.Memory(200),
            ]));

        GpuTestSupport.AssertUtilization(reading, 25.0, saturated: false);
        GpuTestSupport.AssertDedicatedUsedBytes(reading, 100);
        GpuTestSupport.AssertShared(reading, 200);
    }

    [Fact]
    public void AFailedCounterOnAnotherNodeWithholdsItsValidSiblings()
    {
        var tracker = new GpuMetricsTracker();
        var available = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 2, 0, "3D", 40)],
            dedicated: [GpuTestSupport.Memory(100, physicalNode: 2)],
            shared: [GpuTestSupport.Memory(200, physicalNode: 2)]));

        var conflicting = tracker.Observe(GpuTestSupport.Success(
            engine:
            [
                GpuTestSupport.NamedEngine("malformed", 50),
                GpuTestSupport.Engine(1, 7, 0, "3D", 40),
            ],
            dedicated: [GpuTestSupport.Memory(300, physicalNode: 2)],
            shared: [GpuTestSupport.Memory(400, physicalNode: 2)]));
        var failedAfterwards = GpuTestSupport.FailQuery(tracker);

        GpuTestSupport.AssertMappingUnavailable(conflicting);
        GpuTestSupport.AssertRetainedSame(conflicting, available);
        GpuTestSupport.AssertSnapshotInvalidated(failedAfterwards);
        GpuTestSupport.AssertRetainedSame(failedAfterwards, available);
    }

    [Fact]
    public void ANodeSeenOnlyByAFailedCounterStillPinsTheMapping()
    {
        var tracker = new GpuMetricsTracker();
        var pinning = tracker.Observe(GpuTestSupport.Success(
            dedicated: [GpuTestSupport.Memory(100, physicalNode: 7, GpuCounterItemStatus.InvalidData)]));
        _ = tracker.Observe(GpuTestSupport.Success());

        var otherNode = tracker.Observe(GpuTestSupport.Success(
            dedicated: [GpuTestSupport.Memory(100, physicalNode: 2)]));

        GpuTestSupport.AssertDedicatedInvalidStatus(pinning);
        GpuTestSupport.AssertSnapshotInvalidated(otherNode);
    }

    [Fact]
    public void DedicatedBytesSurviveZeroCapacityAndUsageAboveCapacity()
    {
        var zeroCapacityAdapter = new GpuAdapterDescriptor(
            GpuTestSupport.Hardware.Description,
            GpuTestSupport.HardwareLuid,
            0,
            isSoftware: false);
        var zeroTracker = new GpuMetricsTracker();
        var zero = zeroTracker.Observe(GpuTestSupport.Success(
            dedicated: [GpuTestSupport.Memory(0)],
            adapters: [zeroCapacityAdapter, GpuTestSupport.Software]));

        GpuTestSupport.AssertDedicated(zero, 0, 0, null);

        var tracker = new GpuMetricsTracker();
        var above = tracker.Observe(GpuTestSupport.Success(
            dedicated: [GpuTestSupport.Memory((long)(129 * GpuTestSupport.Mebibyte))]));

        GpuTestSupport.AssertDedicatedUsedBytes(above, 129 * GpuTestSupport.Mebibyte);
        GpuTestSupport.AssertDedicatedPercentNull(above);
    }

    [Fact]
    public void BaselineAfterAvailableRetainsThePreviousUtilizationAsStale()
    {
        var tracker = new GpuMetricsTracker();
        var available = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)]));

        var baseline = tracker.Observe(GpuTestSupport.Success(
            engineStatus: GpuCounterReadStatus.Baseline,
            observedAt: GpuTestSupport.Time.AddSeconds(2)));

        GpuTestSupport.AssertWarmingUp(baseline);
        GpuTestSupport.AssertUtilizationRetainedSame(baseline, available);
    }

    [Fact]
    public void UnexpectedFailureReadingRetainsLastSuccessfulSamples()
    {
        var tracker = new GpuMetricsTracker();
        var available = tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)],
            dedicated: [GpuTestSupport.Memory(100)],
            shared: [GpuTestSupport.Memory(200)]));

        var failed = tracker.CreateUnexpectedFailureReading();

        GpuTestSupport.AssertLabel(failed, GpuTestSupport.Hardware.Description);
        GpuTestSupport.AssertUnexpectedFailure(failed);
        GpuTestSupport.AssertRetainedSame(failed, available);
    }

    [Fact]
    public void UnsupportedAcquisitionIsExplicitAndRetainsLastLabel()
    {
        var tracker = new GpuMetricsTracker();
        tracker.Observe(GpuTestSupport.Success(engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 40)]));

        var unsupported = GpuTestSupport.UnsupportedEnvironment(tracker, GpuTestSupport.Time.AddSeconds(2));

        GpuTestSupport.AssertLabel(unsupported, GpuTestSupport.Hardware.Description);
        GpuTestSupport.AssertUnsupportedEnvironment(unsupported);
    }
}
