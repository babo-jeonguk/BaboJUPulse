using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Popup.Metrics;

/// <summary>
/// Coalesces sampling results for delivery to the UI. Each metric keeps only its
/// latest reading, and at most one drain is pending at a time. A producer that
/// publishes after a drain has taken its values re-arms exactly one new drain, so
/// neither metric is lost while the dispatcher is blocked and only the latest value
/// is rendered when it resumes.
/// </summary>
public sealed class LatestMetricPublicationBuffer
{
    private readonly object _gate = new();
    private CpuUtilizationReading? _cpu;
    private RamUsageReading? _ram;
    private GpuMetricsReading? _gpu;
    private readonly Dictionary<Guid, QuotaAccountId> _dirtyQuotaAccounts = [];
    private bool _drainPending;
    private bool _stopped;

    /// <summary>
    /// Stores the latest CPU reading. Returns <see langword="true"/> only when the
    /// caller must schedule a drain; a second publication while a drain is pending
    /// returns <see langword="false"/>.
    /// </summary>
    public bool PublishCpu(CpuUtilizationReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }

            _cpu = reading;
            return TryArmDrain();
        }
    }

    /// <summary>
    /// Stores the latest RAM reading. Returns <see langword="true"/> only when the
    /// caller must schedule a drain.
    /// </summary>
    public bool PublishRam(RamUsageReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }

            _ram = reading;
            return TryArmDrain();
        }
    }

    /// <summary>
    /// Stores the latest GPU reading. Returns <see langword="true"/> only when the
    /// caller must schedule a drain.
    /// </summary>
    public bool PublishGpu(GpuMetricsReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }

            _gpu = reading;
            return TryArmDrain();
        }
    }

    /// <summary>
    /// The local Account ids waiting for a display reconciliation. The buffer caches no
    /// quota state; the drain resolves each id from the current authority.
    /// </summary>
    public IReadOnlyList<QuotaAccountId> DirtyQuotaAccounts
    {
        get
        {
            lock (_gate)
            {
                return [.. _dirtyQuotaAccounts.Values];
            }
        }
    }

    /// <summary>
    /// Marks one Account's displayed quota as needing reconciliation. Returns
    /// <see langword="true"/> only when the caller must schedule a drain; repeated
    /// invalidations while a drain is pending coalesce into the same id.
    /// </summary>
    public bool InvalidateQuota(QuotaAccountId accountId)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }

            _dirtyQuotaAccounts[accountId.Value] = accountId;
            return TryArmDrain();
        }
    }

    /// <summary>
    /// Takes the latest reading for each metric and the dirty quota ids and re-arms the
    /// buffer for a later publication. Once stopped, this returns an empty batch.
    /// </summary>
    public LatestMetricPublications Drain()
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return LatestMetricPublications.Empty;
            }

            var publications = new LatestMetricPublications(
                _cpu,
                _ram,
                _gpu,
                [.. _dirtyQuotaAccounts.Values]);
            _cpu = null;
            _ram = null;
            _gpu = null;
            _dirtyQuotaAccounts.Clear();
            _drainPending = false;
            return publications;
        }
    }

    /// <summary>
    /// Stops accepting and delivering results. A queued drain that runs after this
    /// call observes an empty batch and cannot touch a closed host.
    /// </summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            _cpu = null;
            _ram = null;
            _gpu = null;
            _dirtyQuotaAccounts.Clear();
            _drainPending = false;
        }
    }

    private bool TryArmDrain()
    {
        if (_drainPending)
        {
            return false;
        }

        _drainPending = true;
        return true;
    }
}

public readonly record struct LatestMetricPublications(
    CpuUtilizationReading? Cpu,
    RamUsageReading? Ram,
    GpuMetricsReading? Gpu,
    IReadOnlyList<QuotaAccountId> DirtyQuotaAccounts)
{
    public static LatestMetricPublications Empty => new(null, null, null, []);

    public bool HasQuotaUpdate => DirtyQuotaAccounts is { Count: > 0 };

    public bool IsEmpty => Cpu is null && Ram is null && Gpu is null && !HasQuotaUpdate;
}
