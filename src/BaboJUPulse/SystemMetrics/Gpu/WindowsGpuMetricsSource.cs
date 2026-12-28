using System.Runtime.InteropServices;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

namespace BaboJUPulse.SystemMetrics.Gpu;

/// <summary>
/// Owns one PDH query with the GPU Engine and GPU Adapter Memory wildcard counters,
/// plus per-read DXGI adapter metadata. English counter paths and dynamic instances
/// are used; a missing counter is isolated from its siblings. The source is called
/// from the dedicated GPU sampling loop, which is not the WPF STA thread. DXGI COM
/// objects are created, used, and released synchronously within one read; only pure
/// metadata crosses the boundary, so no thread-affine COM object survives an await.
/// </summary>
internal sealed class WindowsGpuMetricsSource : IDisposable
{
    private const string EnginePath = @"\GPU Engine(*)\Utilization Percentage";
    private const string DedicatedPath = @"\GPU Adapter Memory(*)\Dedicated Usage";
    private const string SharedPath = @"\GPU Adapter Memory(*)\Shared Usage";

    private readonly TimeProvider _timeProvider;
    private readonly object _gate = new();
    private PdhQuery? _query;
    private IntPtr _engineCounter;
    private IntPtr _dedicatedCounter;
    private IntPtr _sharedCounter;
    private bool _engineBaselineEstablished;
    private bool _disposed;

    public WindowsGpuMetricsSource(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public GpuAcquisitionResult Read()
    {
        lock (_gate)
        {
            return ReadCore();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DisposeQuery();
        }
    }

    private GpuAcquisitionResult ReadCore()
    {
        var observedAt = _timeProvider.GetUtcNow();
        if (_disposed)
        {
            return GpuAcquisitionResult.Failed(GpuUnavailableReason.QueryFailed, observedAt);
        }

        if (!IsSupportedEnvironment())
        {
            return GpuAcquisitionResult.Unsupported(GpuUnavailableReason.UnsupportedEnvironment, observedAt);
        }

        var adapters = DxgiAdapterEnumerator.Enumerate();
        if (!adapters.IsSuccess)
        {
            return GpuAcquisitionResult.Failed(GpuUnavailableReason.AdapterEnumerationFailed, observedAt);
        }

        var counterFailure = EnsureCounters();
        if (counterFailure is not null)
        {
            return GpuAcquisitionResult.Failed(counterFailure.Value, observedAt);
        }

        var query = _query;
        if (query is null)
        {
            return GpuAcquisitionResult.Failed(GpuUnavailableReason.QueryFailed, observedAt);
        }

        if (query.Collect() != PdhStatus.Success)
        {
            return GpuAcquisitionResult.Failed(GpuUnavailableReason.QueryFailed, observedAt);
        }

        return GpuAcquisitionResult.Success(
            adapters.Adapters,
            ReadEngineCounter(),
            ReadMemoryCounter(_dedicatedCounter),
            ReadMemoryCounter(_sharedCounter),
            observedAt);
    }

    private static bool IsSupportedEnvironment() =>
        OperatingSystem.IsWindows() &&
        RuntimeInformation.ProcessArchitecture == Architecture.X64 &&
        Thread.CurrentThread.GetApartmentState() != ApartmentState.STA;

    private GpuUnavailableReason? EnsureCounters()
    {
        if (_query is null)
        {
            PdhQuery? opened = null;
            var status = PdhQuery.TryOpen(out opened);
            if (status != PdhStatus.Success || opened is null)
            {
                opened?.Dispose();
                return GpuUnavailableReason.QueryFailed;
            }

            _query = opened;
            opened = null;
        }

        _ = TryAddCounter(EnginePath, ref _engineCounter);
        _ = TryAddCounter(DedicatedPath, ref _dedicatedCounter);
        _ = TryAddCounter(SharedPath, ref _sharedCounter);

        if (_engineCounter != IntPtr.Zero || _dedicatedCounter != IntPtr.Zero || _sharedCounter != IntPtr.Zero)
        {
            return null;
        }

        DisposeQuery();
        return GpuUnavailableReason.CounterUnavailable;
    }

    private bool TryAddCounter(string path, ref IntPtr counter)
    {
        if (counter != IntPtr.Zero)
        {
            return true;
        }

        var query = _query;
        if (query is null)
        {
            return false;
        }

        var status = query.AddEnglishCounter(path, out var handle);
        if (status != PdhStatus.Success || handle == IntPtr.Zero)
        {
            return false;
        }

        counter = handle;
        return true;
    }

    private GpuCounterRead<GpuEngineCounterItem> ReadEngineCounter()
    {
        if (_engineCounter == IntPtr.Zero)
        {
            return GpuCounterRead.CounterUnavailable<GpuEngineCounterItem>();
        }

        if (!_engineBaselineEstablished)
        {
            _engineBaselineEstablished = true;
            return GpuCounterRead.Baseline<GpuEngineCounterItem>();
        }

        var array = PdhQuery.GetFormattedArray(_engineCounter, PdhFormats.Utilization);
        if (!array.IsSuccess)
        {
            return GpuCounterRead.CounterUnavailable<GpuEngineCounterItem>();
        }

        var items = new List<GpuEngineCounterItem>(array.Items.Count);
        foreach (var item in array.Items)
        {
            items.Add(new GpuEngineCounterItem(
                item.Name,
                PdhStatus.MapItemStatus(item.Status),
                item.DoubleValue));
        }

        return GpuCounterRead.Available<GpuEngineCounterItem>(items);
    }

    private static GpuCounterRead<GpuMemoryCounterItem> ReadMemoryCounter(IntPtr counter)
    {
        if (counter == IntPtr.Zero)
        {
            return GpuCounterRead.CounterUnavailable<GpuMemoryCounterItem>();
        }

        var array = PdhQuery.GetFormattedArray(counter, PdhFormats.Bytes);
        if (!array.IsSuccess)
        {
            return GpuCounterRead.CounterUnavailable<GpuMemoryCounterItem>();
        }

        var items = new List<GpuMemoryCounterItem>(array.Items.Count);
        foreach (var item in array.Items)
        {
            items.Add(new GpuMemoryCounterItem(
                item.Name,
                PdhStatus.MapItemStatus(item.Status),
                item.LargeValue));
        }

        return GpuCounterRead.Available<GpuMemoryCounterItem>(items);
    }

    private void DisposeQuery()
    {
        _query?.Dispose();
        _query = null;
        _engineCounter = IntPtr.Zero;
        _dedicatedCounter = IntPtr.Zero;
        _sharedCounter = IntPtr.Zero;
        _engineBaselineEstablished = false;
    }
}
