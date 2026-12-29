using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Popup.Metrics;

public sealed class LatestMetricPublicationBuffer
{
    private readonly object _gate = new();
    private CpuUtilizationReading? _cpu;
    private RamUsageReading? _ram;
    private GpuMetricsReading? _gpu;
    private readonly Dictionary<Guid, QuotaAccountId> _dirtyQuotaAccounts = [];
    private bool _drainPending;
    private bool _stopped;

    /// <summary>Returns true only when the caller must schedule a drain.</summary>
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

    /// <summary>Returns true only when the caller must schedule a drain.</summary>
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

    /// <summary>Returns true only when the caller must schedule a drain.</summary>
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

    /// <summary>Only ids: the drain reads the current state of each account.</summary>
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

    /// <summary>Returns true only when the caller must schedule a drain.</summary>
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

    /// <summary>Returns an empty batch once stopped.</summary>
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
