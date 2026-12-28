using System.Globalization;
using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

namespace BaboJUPulse.Core.Tests;

internal static class GpuTestSupport
{
    internal static TrayPopupViewModel Popup(
        ManualTimeProvider time,
        TimeSpan freshnessExpiry,
        TimeSpan gpuFreshnessExpiry) =>
        TestProviders.Popup(time, freshnessExpiry, gpuFreshnessExpiry);

    internal const ulong Mebibyte = 1024UL * 1024;
    internal const ulong Gibibyte = 1024UL * Mebibyte;

    internal static readonly DateTimeOffset Time = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    internal static readonly GpuLuid HardwareLuid = new(0x89ABCDEF, 0x00000003);
    internal static readonly GpuLuid OtherHardwareLuid = new(0x11223344, 0x00000004);
    internal static readonly GpuLuid SoftwareLuid = new(0x00000002, 0);
    internal static readonly GpuAdapterDescriptor Hardware =
        new("Intel UHD Graphics", HardwareLuid, 128 * Mebibyte, isSoftware: false);
    internal static readonly GpuAdapterDescriptor OtherHardware =
        new("Discrete GPU", OtherHardwareLuid, 8 * Gibibyte, isSoftware: false);
    internal static readonly GpuAdapterDescriptor Software =
        new("Microsoft Basic Render Driver", SoftwareLuid, 0, isSoftware: true);

    internal static GpuAdapterSelection Selection(params GpuAdapterDescriptor[] adapters) =>
        GpuAdapterSelector.Select(adapters.Length == 0 ? [Hardware, Software] : adapters);

    internal static GpuEngineCounterItem Engine(
        uint processId,
        uint physicalNode,
        uint engineIndex,
        string engineType,
        double percent,
        GpuCounterItemStatus status = GpuCounterItemStatus.ValidData,
        GpuLuid? luid = null)
    {
        var adapterLuid = luid ?? HardwareLuid;
        var name = string.Create(
            CultureInfo.InvariantCulture,
            $"pid_{processId}_luid_0x{unchecked((uint)adapterLuid.HighPart):X8}_0x{adapterLuid.LowPart:X8}_phys_{physicalNode}_eng_{engineIndex}_engtype_{engineType}");
        return new GpuEngineCounterItem(name, status, percent);
    }

    internal static GpuMemoryCounterItem Memory(
        long bytes,
        uint physicalNode = 0,
        GpuCounterItemStatus status = GpuCounterItemStatus.ValidData,
        GpuLuid? luid = null)
    {
        var adapterLuid = luid ?? HardwareLuid;
        var name = string.Create(
            CultureInfo.InvariantCulture,
            $"luid_0x{unchecked((uint)adapterLuid.HighPart):X8}_0x{adapterLuid.LowPart:X8}_phys_{physicalNode}");
        return new GpuMemoryCounterItem(name, status, bytes);
    }

    internal static GpuEngineCounterItem NamedEngine(
        string instanceName,
        double percent,
        GpuCounterItemStatus status = GpuCounterItemStatus.ValidData) =>
        new(instanceName, status, percent);

    internal static GpuMemoryCounterItem NamedMemory(
        string instanceName,
        long bytes,
        GpuCounterItemStatus status = GpuCounterItemStatus.ValidData) =>
        new(instanceName, status, bytes);

    internal static GpuCounterRead<T> Read<T>(GpuCounterReadStatus status, IReadOnlyList<T> items) =>
        status switch
        {
            GpuCounterReadStatus.Available => GpuCounterRead.Available(items),
            GpuCounterReadStatus.Baseline => GpuCounterRead.Baseline<T>(),
            GpuCounterReadStatus.CounterUnavailable => GpuCounterRead.CounterUnavailable<T>(),
            GpuCounterReadStatus.CollectionFailed => GpuCounterRead.CollectionFailed<T>(),
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    internal static GpuMetricsReading GpuAvailable(
        double utilizationPercent,
        ulong? dedicatedUsed = null,
        ulong? dedicatedCapacity = null,
        ulong? sharedUsed = null,
        DateTimeOffset? observedAt = null,
        string label = "Intel UHD Graphics")
    {
        var time = observedAt ?? Time;
        var utilization = GpuUtilizationReading.Available(new GpuUtilizationSample(utilizationPercent, time));
        var dedicated = dedicatedUsed is ulong used && dedicatedCapacity is ulong capacity
            ? GpuDedicatedMemoryReading.Available(new GpuDedicatedMemorySample(used, capacity, time))
            : GpuDedicatedMemoryReading.Unavailable(GpuUnavailableReason.CounterUnavailable, null);
        var sharedReading = sharedUsed is ulong sharedBytes
            ? GpuSharedMemoryReading.Available(new GpuSharedMemorySample(sharedBytes, time))
            : GpuSharedMemoryReading.Unavailable(GpuUnavailableReason.CounterUnavailable, null);
        return new GpuMetricsReading(label, utilization, dedicated, sharedReading);
    }

    internal static GpuMetricsReading GpuUnsupported(GpuUnavailableReason reason, string? label = null) =>
        new(
            label,
            GpuUtilizationReading.Unsupported(reason, null),
            GpuDedicatedMemoryReading.Unsupported(reason, null),
            GpuSharedMemoryReading.Unsupported(reason, null));

    internal static GpuAcquisitionResult Success(
        IReadOnlyList<GpuEngineCounterItem>? engine = null,
        IReadOnlyList<GpuMemoryCounterItem>? dedicated = null,
        IReadOnlyList<GpuMemoryCounterItem>? shared = null,
        GpuCounterReadStatus engineStatus = GpuCounterReadStatus.Available,
        GpuCounterReadStatus dedicatedStatus = GpuCounterReadStatus.Available,
        GpuCounterReadStatus sharedStatus = GpuCounterReadStatus.Available,
        IReadOnlyList<GpuAdapterDescriptor>? adapters = null,
        DateTimeOffset? observedAt = null) =>
        GpuAcquisitionResult.Success(
            adapters ?? [Hardware, Software],
            Read(engineStatus, engine ?? []),
            Read(dedicatedStatus, dedicated ?? []),
            Read(sharedStatus, shared ?? []),
            observedAt ?? Time);

    internal static GpuMetricsReading FailQuery(GpuMetricsTracker tracker, DateTimeOffset? observedAt = null) =>
        tracker.Observe(GpuAcquisitionResult.Failed(
            GpuUnavailableReason.QueryFailed,
            observedAt ?? Time));

    internal static GpuMetricsReading UnsupportedEnvironment(
        GpuMetricsTracker tracker,
        DateTimeOffset? observedAt = null) =>
        tracker.Observe(GpuAcquisitionResult.Unsupported(
            GpuUnavailableReason.UnsupportedEnvironment,
            observedAt ?? Time));

    internal static void AssertLabel(GpuMetricsReading reading, string? expected) =>
        Assert.Equal(expected, reading.AdapterLabel);

    internal static void AssertQueryFailed(GpuMetricsReading reading) =>
        AssertAll(reading, GpuMetricAvailability.Unavailable, GpuUnavailableReason.QueryFailed);

    internal static void AssertNoHardware(GpuMetricsReading reading) =>
        AssertAll(reading, GpuMetricAvailability.Unsupported, GpuUnavailableReason.NoHardwareAdapter);

    internal static void AssertMultipleHardware(GpuMetricsReading reading) =>
        AssertAll(reading, GpuMetricAvailability.Unsupported, GpuUnavailableReason.MultipleHardwareAdapters);

    internal static void AssertSnapshotInvalidated(GpuMetricsReading reading) =>
        AssertAll(reading, GpuMetricAvailability.Unsupported, GpuUnavailableReason.SnapshotInvalidated);

    internal static void AssertMappingUnavailable(GpuMetricsReading reading) =>
        AssertAll(reading, GpuMetricAvailability.Unsupported, GpuUnavailableReason.MappingUnavailable);

    internal static void AssertUnexpectedFailure(GpuMetricsReading reading) =>
        AssertAll(reading, GpuMetricAvailability.Unavailable, GpuUnavailableReason.UnexpectedFailure);

    internal static void AssertUnsupportedEnvironment(GpuMetricsReading reading) =>
        AssertAll(reading, GpuMetricAvailability.Unsupported, GpuUnavailableReason.UnsupportedEnvironment);

    internal static void AssertAllAvailable(GpuMetricsReading reading)
    {
        Assert.Equal(GpuMetricAvailability.Available, reading.Utilization.Availability);
        Assert.Equal(GpuMetricAvailability.Available, reading.Dedicated.Availability);
        Assert.Equal(GpuMetricAvailability.Available, reading.Shared.Availability);
    }

    internal static void AssertDedicatedCounterUnavailable(GpuMetricsReading reading)
    {
        Assert.Equal(GpuMetricAvailability.Unavailable, reading.Dedicated.Availability);
        Assert.Equal(GpuUnavailableReason.CounterUnavailable, reading.Dedicated.Reason);
    }

    internal static void AssertSharedCounterUnavailable(GpuMetricsReading reading)
    {
        Assert.Equal(GpuMetricAvailability.Unavailable, reading.Shared.Availability);
        Assert.Equal(GpuUnavailableReason.CounterUnavailable, reading.Shared.Reason);
    }

    internal static void AssertUtilizationCounterUnavailable(GpuMetricsReading reading)
    {
        Assert.Equal(GpuMetricAvailability.Unavailable, reading.Utilization.Availability);
        Assert.Equal(GpuUnavailableReason.CounterUnavailable, reading.Utilization.Reason);
    }

    internal static void AssertDedicatedInvalidStatus(GpuMetricsReading reading)
    {
        Assert.Equal(GpuMetricAvailability.Unavailable, reading.Dedicated.Availability);
        Assert.Equal(GpuUnavailableReason.InvalidStatus, reading.Dedicated.Reason);
    }

    internal static void AssertSharedInvalidStatus(GpuMetricsReading reading)
    {
        Assert.Equal(GpuMetricAvailability.Unavailable, reading.Shared.Availability);
        Assert.Equal(GpuUnavailableReason.InvalidStatus, reading.Shared.Reason);
    }

    internal static void AssertUtilizationMalformed(GpuMetricsReading reading)
    {
        Assert.Equal(GpuMetricAvailability.Unavailable, reading.Utilization.Availability);
        Assert.Equal(GpuUnavailableReason.MalformedInstance, reading.Utilization.Reason);
    }

    internal static void AssertWarmingUp(GpuMetricsReading reading)
    {
        Assert.Equal(GpuMetricAvailability.WarmingUp, reading.Utilization.Availability);
        Assert.Null(reading.Utilization.Current);
        Assert.Null(reading.Utilization.Reason);
    }

    internal static void AssertUtilizationObservedAt(GpuMetricsReading reading, DateTimeOffset expected)
    {
        var sample = reading.Utilization.Current ??
            throw new InvalidOperationException("expected an available utilization sample");
        Assert.Equal(expected, sample.ObservedAt);
    }

    internal static void AssertUtilizationRetainedAt(GpuMetricsReading reading, DateTimeOffset expected)
    {
        var sample = reading.Utilization.Retained ??
            throw new InvalidOperationException("expected a retained utilization sample");
        Assert.Equal(expected, sample.ObservedAt);
        Assert.True(reading.Utilization.IsStale);
    }

    internal static void AssertAll(
        GpuMetricsReading reading,
        GpuMetricAvailability availability,
        GpuUnavailableReason reason)
    {
        Assert.Equal(availability, reading.Utilization.Availability);
        Assert.Equal(availability, reading.Dedicated.Availability);
        Assert.Equal(availability, reading.Shared.Availability);
        Assert.Equal(reason, reading.Utilization.Reason);
        Assert.Equal(reason, reading.Dedicated.Reason);
        Assert.Equal(reason, reading.Shared.Reason);
    }

    internal static void AssertUtilizationAvailability(
        GpuMetricsReading reading,
        GpuMetricAvailability availability,
        GpuUnavailableReason? reason)
    {
        Assert.Equal(availability, reading.Utilization.Availability);
        Assert.Equal(reason, reading.Utilization.Reason);
    }

    internal static void AssertDedicatedAvailability(
        GpuMetricsReading reading,
        GpuMetricAvailability availability,
        GpuUnavailableReason? reason)
    {
        Assert.Equal(availability, reading.Dedicated.Availability);
        Assert.Equal(reason, reading.Dedicated.Reason);
    }

    internal static void AssertSharedAvailability(
        GpuMetricsReading reading,
        GpuMetricAvailability availability,
        GpuUnavailableReason? reason)
    {
        Assert.Equal(availability, reading.Shared.Availability);
        Assert.Equal(reason, reading.Shared.Reason);
    }

    internal static void AssertUtilization(GpuMetricsReading reading, double percent, bool saturated)
    {
        Assert.Equal(GpuMetricAvailability.Available, reading.Utilization.Availability);
        var sample = reading.Utilization.Current ??
            throw new InvalidOperationException("expected an available utilization sample");
        Assert.Equal(percent, sample.Percent, 10);
        Assert.Equal(saturated, sample.IsSaturated);
    }

    internal static void AssertDedicated(
        GpuMetricsReading reading,
        ulong usedBytes,
        ulong capacityBytes,
        double? usedPercent)
    {
        Assert.Equal(GpuMetricAvailability.Available, reading.Dedicated.Availability);
        var sample = reading.Dedicated.Current ??
            throw new InvalidOperationException("expected an available dedicated memory sample");
        Assert.Equal(usedBytes, sample.UsedBytes);
        Assert.Equal(capacityBytes, sample.CapacityBytes);
        Assert.Equal(usedPercent, sample.UsedPercent);
    }

    internal static void AssertDedicatedUsedBytes(GpuMetricsReading reading, ulong usedBytes)
    {
        Assert.Equal(GpuMetricAvailability.Available, reading.Dedicated.Availability);
        var sample = reading.Dedicated.Current ??
            throw new InvalidOperationException("expected an available dedicated memory sample");
        Assert.Equal(usedBytes, sample.UsedBytes);
    }

    internal static void AssertDedicatedPercentNull(GpuMetricsReading reading)
    {
        Assert.Equal(GpuMetricAvailability.Available, reading.Dedicated.Availability);
        var sample = reading.Dedicated.Current ??
            throw new InvalidOperationException("expected an available dedicated memory sample");
        Assert.Null(sample.UsedPercent);
    }

    internal static void AssertShared(GpuMetricsReading reading, ulong usedBytes)
    {
        Assert.Equal(GpuMetricAvailability.Available, reading.Shared.Availability);
        var sample = reading.Shared.Current ??
            throw new InvalidOperationException("expected an available shared memory sample");
        Assert.Equal(usedBytes, sample.UsedBytes);
    }

    internal static void AssertRetainedSame(GpuMetricsReading reading, GpuMetricsReading original)
    {
        Assert.Same(original.Utilization.Current, reading.Utilization.Retained);
        Assert.Same(original.Dedicated.Current, reading.Dedicated.Retained);
        Assert.Same(original.Shared.Current, reading.Shared.Retained);
    }

    internal static void AssertUtilizationRetainedSame(GpuMetricsReading reading, GpuMetricsReading original)
    {
        Assert.Same(original.Utilization.Current, reading.Utilization.Retained);
        Assert.True(reading.Utilization.IsStale);
    }
}
