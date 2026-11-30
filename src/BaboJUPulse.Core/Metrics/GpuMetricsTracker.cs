namespace BaboJUPulse.Core.Metrics;

/// <summary>
/// Owns the selected GPU adapter snapshot, physical-node mapping, and retained last
/// successful samples. A temporary failure retains stale values; an unsupported
/// environment is explicit. A changed adapter or mapping invalidates the snapshot and
/// withholds values until the source is recreated.
/// </summary>
public sealed class GpuMetricsTracker
{
    private GpuAdapterDescriptor? _selectedAdapter;
    private uint? _physicalNode;
    private bool _snapshotInvalidated;
    private string? _lastLabel;
    private GpuUtilizationSample? _lastUtilization;
    private GpuDedicatedMemorySample? _lastDedicated;
    private GpuSharedMemorySample? _lastShared;

    public GpuMetricsReading Observe(GpuAcquisitionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (_snapshotInvalidated)
        {
            return UnsupportedAll(GpuUnavailableReason.SnapshotInvalidated);
        }

        return result.Status switch
        {
            GpuAcquisitionStatus.Failed => UnavailableAll(result.Reason),
            GpuAcquisitionStatus.Unsupported => UnsupportedAll(result.Reason),
            GpuAcquisitionStatus.Success => ObserveSuccess(result),
            _ => throw new ArgumentOutOfRangeException(nameof(result), result.Status, "Unknown GPU acquisition status."),
        };
    }

    public GpuMetricsReading CreateUnexpectedFailureReading() =>
        new(
            _lastLabel,
            GpuUtilizationReading.Unavailable(GpuUnavailableReason.UnexpectedFailure, _lastUtilization),
            GpuDedicatedMemoryReading.Unavailable(GpuUnavailableReason.UnexpectedFailure, _lastDedicated),
            GpuSharedMemoryReading.Unavailable(GpuUnavailableReason.UnexpectedFailure, _lastShared));

    private GpuMetricsReading ObserveSuccess(GpuAcquisitionResult result)
    {
        var selection = GpuAdapterSelector.Select(result.Adapters);
        if (selection.Status != GpuAdapterSelectionStatus.Selected)
        {
            var reason = selection.Status == GpuAdapterSelectionStatus.NoHardwareAdapter
                ? GpuUnavailableReason.NoHardwareAdapter
                : GpuUnavailableReason.MultipleHardwareAdapters;
            return UnsupportedAll(reason);
        }

        var adapter = selection.Adapter ??
            throw new InvalidOperationException("A selected GPU adapter must be present.");

        if (_selectedAdapter is null)
        {
            _selectedAdapter = adapter;
        }
        else if (!SameAdapter(_selectedAdapter, adapter))
        {
            _snapshotInvalidated = true;
            return UnsupportedAll(GpuUnavailableReason.SnapshotInvalidated);
        }

        return ObserveSelected(selection, adapter, result);
    }

    private GpuMetricsReading ObserveSelected(
        GpuAdapterSelection selection,
        GpuAdapterDescriptor adapter,
        GpuAcquisitionResult result)
    {
        var evaluations = new GpuEvaluations(
            GpuEngineEvaluator.Evaluate(selection, result.Adapters, result.Engine),
            GpuMemoryEvaluator.Evaluate(selection, result.Adapters, result.Dedicated),
            GpuMemoryEvaluator.Evaluate(selection, result.Adapters, result.Shared));

        var mappingFailure = ResolvePhysicalNode(evaluations);
        if (mappingFailure is not null)
        {
            _snapshotInvalidated = true;
            return UnsupportedAll(mappingFailure.Value);
        }

        return BuildReading(adapter, evaluations, result.ObservedAt);
    }

    private GpuMetricsReading BuildReading(
        GpuAdapterDescriptor adapter,
        GpuEvaluations evaluations,
        DateTimeOffset observedAt)
    {
        var utilization = BuildUtilization(evaluations.Engine, observedAt);
        var dedicated = BuildDedicated(evaluations.Dedicated, adapter, observedAt);
        var shared = BuildShared(evaluations.Shared, observedAt);

        if (HasCurrent(utilization, dedicated, shared))
        {
            _lastLabel = adapter.Description;
        }

        return new GpuMetricsReading(_lastLabel ?? adapter.Description, utilization, dedicated, shared);
    }

    private GpuUnavailableReason? ResolvePhysicalNode(GpuEvaluations evaluations)
    {
        var nodes = new SortedSet<uint>();
        AddNodes(nodes, evaluations.Engine.PhysicalNodes);
        AddNodes(nodes, evaluations.Dedicated.PhysicalNodes);
        AddNodes(nodes, evaluations.Shared.PhysicalNodes);

        if (nodes.Count > 1)
        {
            return GpuUnavailableReason.MappingUnavailable;
        }

        if (nodes.Count == 0)
        {
            return null;
        }

        var node = nodes.Min;
        if (_physicalNode is null)
        {
            _physicalNode = node;
            return null;
        }

        return _physicalNode.Value == node ? null : GpuUnavailableReason.SnapshotInvalidated;
    }

    private GpuUtilizationReading BuildUtilization(GpuEngineEvaluation evaluation, DateTimeOffset observedAt)
    {
        if (evaluation.Aggregation is not null)
        {
            var sample = new GpuUtilizationSample(evaluation.Aggregation.Percent, observedAt);
            _lastUtilization = sample;
            return GpuUtilizationReading.Available(sample);
        }

        if (evaluation.IsBaseline)
        {
            return GpuUtilizationReading.WarmingUp(_lastUtilization);
        }

        return GpuUtilizationReading.Unavailable(
            evaluation.Reason ?? GpuUnavailableReason.UnexpectedFailure,
            _lastUtilization);
    }

    private GpuDedicatedMemoryReading BuildDedicated(
        GpuMemoryEvaluation evaluation,
        GpuAdapterDescriptor adapter,
        DateTimeOffset observedAt)
    {
        if (evaluation.UsedBytes is ulong usedBytes)
        {
            var sample = new GpuDedicatedMemorySample(usedBytes, adapter.DedicatedVideoMemoryBytes, observedAt);
            _lastDedicated = sample;
            return GpuDedicatedMemoryReading.Available(sample);
        }

        return GpuDedicatedMemoryReading.Unavailable(
            evaluation.Reason ?? GpuUnavailableReason.UnexpectedFailure,
            _lastDedicated);
    }

    private GpuSharedMemoryReading BuildShared(GpuMemoryEvaluation evaluation, DateTimeOffset observedAt)
    {
        if (evaluation.UsedBytes is ulong usedBytes)
        {
            var sample = new GpuSharedMemorySample(usedBytes, observedAt);
            _lastShared = sample;
            return GpuSharedMemoryReading.Available(sample);
        }

        return GpuSharedMemoryReading.Unavailable(
            evaluation.Reason ?? GpuUnavailableReason.UnexpectedFailure,
            _lastShared);
    }

    private GpuMetricsReading UnavailableAll(GpuUnavailableReason reason)
    {
        var label = LabelForFailure(reason);
        return new GpuMetricsReading(
            label,
            GpuUtilizationReading.Unavailable(reason, _lastUtilization),
            GpuDedicatedMemoryReading.Unavailable(reason, _lastDedicated),
            GpuSharedMemoryReading.Unavailable(reason, _lastShared));
    }

    private GpuMetricsReading UnsupportedAll(GpuUnavailableReason reason)
    {
        var label = LabelForFailure(reason);
        return new GpuMetricsReading(
            label,
            GpuUtilizationReading.Unsupported(reason, _lastUtilization),
            GpuDedicatedMemoryReading.Unsupported(reason, _lastDedicated),
            GpuSharedMemoryReading.Unsupported(reason, _lastShared));
    }

    private string? LabelForFailure(GpuUnavailableReason reason) =>
        reason is GpuUnavailableReason.NoHardwareAdapter or GpuUnavailableReason.MultipleHardwareAdapters
            ? null
            : _lastLabel ?? _selectedAdapter?.Description;

    private static bool SameAdapter(GpuAdapterDescriptor left, GpuAdapterDescriptor right) =>
        left.Luid == right.Luid &&
        string.Equals(left.Description, right.Description, StringComparison.Ordinal) &&
        left.DedicatedVideoMemoryBytes == right.DedicatedVideoMemoryBytes &&
        left.IsSoftware == right.IsSoftware;

    private static bool HasCurrent(
        GpuUtilizationReading utilization,
        GpuDedicatedMemoryReading dedicated,
        GpuSharedMemoryReading shared) =>
        utilization.Current is not null || dedicated.Current is not null || shared.Current is not null;

    private static void AddNodes(SortedSet<uint> target, IReadOnlyList<uint> nodes)
    {
        foreach (var node in nodes)
        {
            _ = target.Add(node);
        }
    }

    private sealed record GpuEvaluations(
        GpuEngineEvaluation Engine,
        GpuMemoryEvaluation Dedicated,
        GpuMemoryEvaluation Shared);
}
