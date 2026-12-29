using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

/// <summary>
/// Do not call this while holding an Account lock: an evaluation takes those locks under the gate. The
/// sink also runs under the gate and must not wait for a thread that needs this module.
/// </summary>
public sealed class NotificationDelivery
{
    private readonly INotificationSink _sink;
    private readonly TimeProvider _timeProvider;
    private readonly Func<IReadOnlyList<QuotaAccountId>> _accountIds;
    private readonly TryReadQuotaState _tryReadQuota;
    private readonly long _monotonicOrigin;
    private readonly NotificationPublications _publications = new(NotificationPreferences.Default);
    private readonly NotificationPolicy _policy;
    private readonly object _gate = new();
    private long? _lastAttemptTicks;
    private int _rotation;
    private bool _stopped;

    public NotificationDelivery(
        INotificationSink sink,
        TimeProvider timeProvider,
        ProviderCatalog providers,
        Func<IReadOnlyList<QuotaAccountId>> accountIds,
        TryReadQuotaState tryReadQuota)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(accountIds);
        ArgumentNullException.ThrowIfNull(tryReadQuota);

        _sink = sink;
        _timeProvider = timeProvider;
        _accountIds = accountIds;
        _tryReadQuota = tryReadQuota;
        _policy = new NotificationPolicy(NotificationPreferences.Default, providers);
        _monotonicOrigin = timeProvider.GetTimestamp();
    }

    public void PublishCpu(CpuUtilizationReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (!_stopped)
            {
                _publications.PublishCpu(reading);
            }
        }
    }

    public void PublishRam(RamUsageReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (!_stopped)
            {
                _publications.PublishRam(reading);
            }
        }
    }

    public void PublishGpu(GpuMetricsReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (!_stopped)
            {
                _publications.PublishGpu(reading);
            }
        }
    }

    public void ApplyPreferences(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        lock (_gate)
        {
            if (!_stopped)
            {
                _publications.ApplyPreferences(preferences);
                _policy.ApplyPreferences(preferences);
            }
        }
    }

    /// <summary>
    /// Call this on the thread that owns the sink. The other operations may come from any thread.
    /// </summary>
    public void Evaluate()
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            // A quota read can wait for the Account, so the time is taken after it.
            var quotas = ReadQuotas(_accountIds());
            var snapshot = _publications.CreateEvaluationSnapshot(
                _timeProvider.GetUtcNow(),
                CurrentMonotonicTicks(),
                quotas);
            var allowSubmission = IsGlobalIntervalElapsed(snapshot.MonotonicTicks);
            var candidates = _policy.Evaluate(snapshot, allowSubmission);
            if (_stopped || !allowSubmission || candidates.Count == 0)
            {
                return;
            }

            if (SelectAdmissible(candidates) is { } candidate)
            {
                Submit(candidate);
            }
        }
    }

    /// <summary>
    /// After a call from another thread returns, no sink call is running and none will start. A call
    /// from inside the sink returns at once and only prevents further submissions.
    /// </summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            _publications.Clear();
        }
    }

    /// <summary>
    /// The state is read again for each candidate: an **Account** can change on another thread, and
    /// reading the clock can let this thread publish, apply preferences, or stop.
    /// </summary>
    private NotificationCandidate? SelectAdmissible(IReadOnlyList<NotificationCandidate> candidates)
    {
        var ordered = candidates
            .OrderBy(candidate => candidate.Key.SortKey, StringComparer.Ordinal)
            .ToArray();
        var start = _rotation % ordered.Length;
        _rotation = _rotation == int.MaxValue ? 0 : _rotation + 1;

        for (var offset = 0; offset < ordered.Length; offset++)
        {
            var candidate = ordered[(start + offset) % ordered.Length];
            var quotas = ReadQuotas(candidate.Key.AccountId is { } accountId ? [new QuotaAccountId(accountId)] : []);
            var current = _publications.CreateCurrentSnapshot(
                _timeProvider.GetUtcNow(),
                CurrentMonotonicTicks(),
                quotas);
            if (_stopped)
            {
                return null;
            }

            if (_policy.Validate(candidate, current))
            {
                _lastAttemptTicks = current.MonotonicTicks;
                _policy.Accept(candidate, current.Now, current.MonotonicTicks);
                return candidate;
            }
        }

        return null;
    }

    private List<NotificationQuotaSource> ReadQuotas(IReadOnlyList<QuotaAccountId> accountIds) =>
    [
        .. accountIds.Select(accountId => new NotificationQuotaSource(
            accountId,
            _tryReadQuota(accountId, out var state) ? state : null)),
    ];

    private void Submit(NotificationCandidate candidate)
    {
        try
        {
            _ = _sink.Publish(new NotificationMessage(
                candidate.Title,
                candidate.Body,
                candidate.Severity));
        }
        catch (Exception exception) when (IsExpectedSinkFailure(exception))
        {
            // A delivery failure is an attempt, not a monitoring or provider failure.
        }
    }

    private static bool IsExpectedSinkFailure(Exception exception) =>
        exception is System.Runtime.InteropServices.ExternalException or
            DllNotFoundException or
            EntryPointNotFoundException or
            InvalidOperationException or
            ObjectDisposedException or
            System.Security.SecurityException;

    private bool IsGlobalIntervalElapsed(long monotonicTicks)
    {
        if (_lastAttemptTicks is not { } last)
        {
            return true;
        }

        var elapsed = monotonicTicks - last;
        return elapsed >= 0 && elapsed >= NotificationPolicyOptions.Default.GlobalMinimumInterval.Ticks;
    }

    private long CurrentMonotonicTicks() =>
        _timeProvider.GetElapsedTime(_monotonicOrigin).Ticks;
}
